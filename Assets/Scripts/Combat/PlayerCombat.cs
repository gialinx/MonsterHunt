using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Hệ thống chiến đấu của người chơi: chém combo (chuột trái), né (Shift), đỡ / parry (chuột phải).
///
/// Luật chuột phải (giống Sekiro):
///   Bấm ──► [parryWindow giây đầu: bị chém = PARRY] ──► [sau đó: bị chém = BLOCK] ──► Thả ra: hạ khiên
/// Chỉ có 1 thao tác là "giơ khiên". Giơ khiên ĐÚNG LÚC kiếm sắp chạm thì được parry.
/// Muốn parry lần nữa thì thả ra rồi bấm lại.
/// </summary>
[RequireComponent(typeof(PlayerMovement))]
public class PlayerCombat : MonoBehaviour, IHittable
{
    // Phím bấm của nhân vật này (chỉ người chơi máy mình nhận phím, xem PlayerControls.cs)
    PlayerControls controls;
    PlayerControls Controls => controls ?? (controls = PlayerIdentity.ControlsOf(this));

    /// <summary>
    /// Bị đòn đánh chạm vào hurtbox (vùng nhận sát thương gắn trên xương của nhân vật).
    /// Hitbox của kẻ địch tìm ngược lên cha của collider hurtbox và gặp script này.
    /// </summary>
    public HitResult TakeHit(HitInfo info) => ReceiveAttack(info.attacker, info.point);

    /// <summary>Các trạng thái chiến đấu. Mỗi lúc chỉ ở đúng 1 trạng thái.</summary>
    public enum CombatState
    {
        Free,       // Bình thường, chạy nhảy tự do
        Guarding,   // Đang giơ khiên (giai đoạn đầu là cửa sổ parry)
        Dodging,    // Đang né
        HitStun,    // Vừa ăn đòn, bị khựng lại
        Attacking,  // Đang chém
        Stunned,    // Vỡ thế (posture về 0): choáng, đợi posture hồi đầy mới tỉnh
        Dead,       // Hết máu: nằm xuống, chờ hồi sinh
        Resting,    // Đang ngồi nghỉ ở tượng Phật: không điều khiển được
        Climbing    // Đang leo thang / treo gờ (Climbing.cs điều khiển): không chém / đỡ / dùng item
    }

    [Header("Kết liễu (phím F)")]
    [Tooltip("Kết liễu được kẻ địch đang vỡ thế trong phạm vi này (m)")]
    public float deathblowRange = 2.5f;
    [Tooltip("Animation của đòn kết liễu (không có hit window: kẻ địch chết đúng lúc Kill Time)")]
    public AttackMove deathblowMove = new AttackMove { stateName = "Attack1", length = 1.50f, hitWindows = new Vector2[0], chainTime = 99f, cancelTime = 99f };
    [Tooltip("Giây thứ mấy của animation kết liễu thì kẻ địch chết")]
    public float deathblowKillTime = 0.5f;

    [Header("Ám sát (phím F, khi kẻ địch chưa phát hiện mình)")]
    [Tooltip("Ám sát sau lưng: đứng gần hơn khoảng này (m) và kẻ địch không nhìn thấy mình")]
    public float stealthKillRange = 2f;
    [Tooltip("Ám sát từ trên cao: đang rơi / nhảy, cao hơn kẻ địch ít nhất ngần này (m)...")]
    public float plungeMinHeight = 0.8f;
    [Tooltip("...và cách kẻ địch theo chiều ngang không quá ngần này (m)")]
    public float plungeRange = 2.5f;
    [Tooltip("Tiếng ồn khi đánh nhau (chém trúng, đỡ, parry): quái trong bán kính này (m) nghe thấy và tới xem")]
    public float combatNoise = 10f;

    /// <summary>Đã chết chưa.</summary>
    // Ma (chơi chung: chết không ai cứu, đang chạy về tượng) cũng tính là "chết" với quái: không bị thấy, không bị đánh.
    public bool IsDead => State == CombatState.Dead || remoteDead || IsGhost;

    /// <summary>Chơi chung: đang là MA (đi lại được, không đánh / dùng đồ / tương tác, quái phớt lờ). NetworkPlayer đặt.</summary>
    public bool IsGhost { get; set; }
    /// <summary>Chơi chung: đang NGÃ chờ đồng đội cứu (không hiện màn hình DEATH). NetworkPlayer đặt.</summary>
    public bool AwaitingRevive { get; set; }
    /// <summary>Hiện màn hình DEATH + nút hồi sinh (chơi 1 mình, hoặc chơi chung mà không còn ai cứu).</summary>
    public bool ShowsDeathScreen => State == CombatState.Dead && !AwaitingRevive;
    /// <summary>Điểm hồi sinh hiện tại (ma phải chạy về đây).</summary>
    public Vector3 SpawnPosition => spawnPosition;
    public Quaternion SpawnRotation => spawnRotation;

    // Nhân vật của người chơi máy khác (con rối, script này bị tắt): NetworkPlayer báo đã chết theo số máu gửi tới
    bool remoteDead;
    public void SetRemoteDead(bool dead) => remoteDead = dead;
    /// <summary>Báo khi người chơi chết (để hiện màn hình DEATH).</summary>
    public event Action OnDied;

    TrainingDummy deathblowTarget;   // kẻ địch đang bị kết liễu (chết khi tới deathblowKillTime)
    Vector3 spawnPosition;
    Quaternion spawnRotation;

    /// <summary>
    /// Thông tin một nhát chém. [Serializable] để chỉnh được trong Inspector.
    /// Mọi mốc thời gian tính bằng giây, tính từ lúc bắt đầu nhát chém.
    /// </summary>
    [Serializable]
    public class AttackMove
    {
        [Tooltip("Tên state trong Animator")]
        public string stateName;
        [Tooltip("Độ dài animation")]
        public float length;
        [Tooltip("Nhát ĐẦU combo bắt đầu animation từ giây thứ mấy (bỏ bớt đoạn lấy đà). 0 = từ đầu. " +
                 "Các nhát nối combo thì chỉnh 'Transition Offset' ở mũi tên transition trong Animator.")]
        public float startTime;
        [Tooltip("Các cú chém trong animation: x = bắt đầu, y = kết thúc. Mỗi cú có danh sách trúng đòn riêng.")]
        public Vector2[] hitWindows;
        [Tooltip("Từ mốc này, nếu người chơi đã bấm chém tiếp thì nối sang nhát kế tiếp")]
        public float chainTime;
        [Tooltip("Từ mốc này được né / giơ khiên để hủy phần còn lại của nhát chém")]
        public float cancelTime;
        [Tooltip("Kỹ năng tốn bao nhiêu mana (0 = không tốn). Thiếu mana thì không ra chiêu.")]
        public float manaCost;
        [Tooltip("Vẽ vệt chém sáng theo lưỡi kiếm trong các cú chém (cần component SwordTrail trên Player)")]
        public bool trail;
        public Color trailColor = new Color(0.4f, 0.75f, 1f, 0.9f);
        [Tooltip("Hiệu ứng sinh ra một lần ở giây startEffectTime (vd luồng gió lúc bắt đầu lao tới)")]
        public GameObject startEffect;
        public float startEffectTime;
        [Tooltip("Hiệu ứng sinh ra lúc BẮT ĐẦU mỗi cú chém (vd tia sáng đâm tới, vòng sóng khi xoay chém)")]
        public GameObject windowEffect;
        [Tooltip("Sát thương (dùng khi có hệ thống máu)")]
        public float damage = 10f;
        [Tooltip("Skill GIỮ ĐỂ NGẮM: tới giây này (của clip) mà còn giữ phím skill thì dừng hoạt ảnh (đang ngắm), " +
                 "thả phím mới chạy tiếp. 0 hoặc âm = skill thường, không giữ.")]
        public float holdTime = -1f;
    }

    [Header("Đỡ / Parry (chuột phải)")]
    [Tooltip("Bị chém trong khoảng thời gian này kể từ lúc bấm chuột phải = parry (giây). Sau đó = block.")]
    public float parryWindow = 0.2f;
    [Tooltip("Góc phía trước đỡ/parry được (độ). 120 = trước mặt ±60 độ. Đòn từ sau lưng không đỡ được.")]
    public float guardAngle = 120f;
    [Tooltip("Tốc độ đi khi đang giơ khiên (m/s). Khớp với tốc độ bước chân trong animation đi khi đỡ (~0.9-1.2).")]
    public float guardMoveSpeed = 1.0f;
    [Tooltip("Khi đỡ mà dừng đi: giữ tư thế đứng của Maria bao lâu (giây) rồi mới về block idle của Paladin")]
    public float guardSettleTime = 0.1f;
    [Tooltip("Thời gian chuyển giữa tư thế đứng Paladin và tư thế đi (giây)")]
    public float guardStanceBlend = 0.2f;

    [Header("Khóa chân khi đổi thế đứng")]
    [Tooltip("Giữ một bàn chân đứng yên trên sàn trong lúc đổi thế đứng, để chân không bị trượt")]
    public bool lockFootOnStanceChange = false;
    [Tooltip("Chân nào được giữ cố định: Right Foot (chân phải) hoặc Left Foot (chân trái)")]
    public AvatarIKGoal lockedFoot = AvatarIKGoal.RightFoot;
    [Tooltip("Giữ chân bao lâu (giây). Nên dài hơn Guard Stance Blend một chút.")]
    public float footLockDuration = 0.25f;
    [Tooltip("Còn đứng yên thì giữ chân mãi, chỉ nhả khi bắt đầu đi/nhảy/né/bị đánh. " +
             "Tắt = luôn nhả sau Foot Lock Duration (chân sẽ trượt về vị trí mới lúc nhả).")]
    public bool footLockHoldWhileStill = true;
    [Tooltip("Sau đó nhả dần trong bao lâu (giây) để chân trở về đúng animation mà không bị giật")]
    public float footLockFadeOut = 0.15f;
    [Tooltip("Tự xoay lưng để khiên luôn chĩa thẳng về hướng camera khi đỡ (bù cho việc chân đứng/đi các hướng làm khiên bị lệch)")]
    public bool alignShieldToAim = true;

    [Header("Né (Shift) - dùng animation Roll")]
    // Cú né di chuyển theo đúng chuyển động trong animation lăn (root motion),
    // nên quãng đường luôn khớp với động tác, chân không bị trượt.
    [Tooltip("Tốc độ phát animation lăn (1 = gốc, 1.3 = nhanh hơn 30%)")]
    public float dodgeAnimSpeed = 1.3f;
    [Tooltip("Bỏ qua đoạn chạy đà ở đầu clip lăn (giây của clip)")]
    public float dodgeAnimSkip = 0.25f;
    [Tooltip("Thu/phóng quãng lăn so với animation gốc (gốc ~4.1m sau khi bỏ đoạn chạy đà; 0.8 = ~3.3m)")]
    public float dodgeDistanceScale = 0.8f;
    [Tooltip("Thời gian cú né (giây). Hết thời gian này mới điều khiển lại được. Lăn xong và đứng dậy mất ~0.7s.")]
    public float dodgeDuration = 0.7f;
    [Tooltip("Khoảng bất tử trong cú né, tính từ lúc bắt đầu né (giây). 0 = bất tử ngay khi bấm né.")]
    public float iFrameStart = 0f;
    public float iFrameEnd = 0.55f;
    [Tooltip("Thời gian chờ giữa 2 lần né (giây)")]
    public float dodgeCooldown = 0.2f;

    [Header("Trúng đòn")]
    [Tooltip("Thời gian bị khựng khi ăn đòn (giây)")]
    public float hitStunDuration = 0.6f;

    [Header("Chém chỉ thân trên (Maze)")]
    [Tooltip("Bật: nhát chém combo chạy ở layer AttackUpper (chỉ thân trên), chân vẫn đứng / đi theo cần điều khiển, không bước theo clip")]
    public bool upperBodyCombo = false;
    [Tooltip("Tốc độ đi tối đa (m/s) trong lúc chém thân trên")]
    public float upperComboMoveSpeed = 1.6f;
    [Tooltip("Chém thân trên xong vẫn nhìn theo hướng nhắm (chuột / camera) thêm bao nhiêu giây rồi mới quay mặt theo hướng đi")]
    public float upperComboFaceHold = 0.5f;
    float faceHoldUntil = -1f;   // mốc Time.time hết giữ hướng nhìn sau khi chém thân trên

    [Header("Chém (chuột trái) - combo: slash -> slash (3) -> slash (4)")]
    // Mốc thời gian đo từ tốc độ mũi kiếm trong animation (đoạn mũi kiếm vung nhanh = cú chém).
    // Mọi mốc tính theo giây CỦA CLIP (kể cả khi có startTime).
    public AttackMove[] comboAttacks =
    {
        new AttackMove { stateName = "Attack1", length = 1.50f, hitWindows = new[] { new Vector2(0.37f, 0.85f) }, chainTime = 0.85f, cancelTime = 0.85f },
        new AttackMove { stateName = "Attack2", length = 1.67f, hitWindows = new[] { new Vector2(0.55f, 1.07f) }, chainTime = 1.07f, cancelTime = 1.07f },
        new AttackMove { stateName = "Attack3", length = 2.43f, hitWindows = new[] { new Vector2(1.08f, 1.45f) }, chainTime = 99f,   cancelTime = 1.45f },
    };
    [Header("Skill (E / R)")]
    // Đòn đơn lẻ, không nối combo. Phần tử 0 = phím E, phần tử 1 = phím R.
    public AttackMove[] skills =
    {
        // "sword and shield attack": lao tới ~3.3m, cú chém chính 1.00-1.37s
        new AttackMove { stateName = "Skill1", length = 2.33f, hitWindows = new[] { new Vector2(1.00f, 1.37f) }, chainTime = 99f, cancelTime = 1.37f, damage = 20f },
        // "sword and shield attack (2)": xoay chém, một cú dài 0.10-1.12s
        new AttackMove { stateName = "Skill2", length = 1.30f, hitWindows = new[] { new Vector2(0.10f, 1.12f) }, chainTime = 99f, cancelTime = 1.12f, damage = 20f },
    };

    // Thời gian chuyển giữa các nhát và lúc về đứng yên: chỉnh ở các mũi tên transition trong cửa sổ Animator
    // (Attack1 -> Attack2 -> Attack3 có điều kiện "ComboNext", mỗi Attack -> Locomotion tự chuyển gần cuối clip).
    [Tooltip("Thu/phóng quãng bước tới khi chém so với animation gốc (1 = giữ nguyên)")]
    public float attackMoveScale = 1f;
    [Tooltip("Khi chém: bỏ phần animation lùi về (chỉ giữ bước tới). Clip Slash1 / Slash3 của Mixamo bước tới ~0.5m rồi lùi đúng về chỗ cũ, " +
             "nếu không bỏ thì chém như đứng tại chỗ.")]
    public bool attackNoBackStep = true;
    [Tooltip("Tốc độ chém (1 = như animation gốc, 1.3 = nhanh hơn 30%). " +
             "Mọi mốc thời gian của đòn chém (hit window, nối combo, hủy đòn) tự co lại theo.")]
    public float attackSpeed = 1.3f;
    static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    // Cường hóa (T / Y): nhân sát thương + tốc đánh, xem PlayerBuffs.cs
    PlayerBuffs buffs;
    PlayerBuffs Buffs => buffs != null ? buffs : (buffs = GetComponent<PlayerBuffs>());
    /// <summary>Tốc độ chém thật = attackSpeed x cường hóa tấn công (nếu có).</summary>
    float CurrentAttackSpeed => attackSpeed * (Buffs != null ? Buffs.AttackSpeedMultiplier : 1f);
    float DamageMultiplier => Buffs != null ? Buffs.DamageMultiplier : 1f;
    [Tooltip("Bật = chém và giơ khiên đỡ về hướng camera đang nhìn (tâm màn hình, hợp chuột). " +
             "Tắt = chém / đỡ về hướng đang gạt cần / bấm WASD, không gạt thì giữ hướng mặt (hợp tay cầm). " +
             "Đang khóa mục tiêu thì luôn hướng về mục tiêu.")]
    public bool attackTowardCamera = true;

    /// <summary>Trạng thái hiện tại (script khác chỉ đọc được, không gán được).</summary>
    public CombatState State { get; private set; } = CombatState.Free;

    /// <summary>Đang trong cửa sổ parry không? (vừa giơ khiên chưa quá parryWindow giây)</summary>
    public bool IsParryWindowOpen => State == CombatState.Guarding && stateTimer <= parryWindow;

    /// <summary>Báo cho script khác (ví dụ HUD) mỗi khi một đòn đánh được xử lý xong.</summary>
    public event Action<HitResult> OnAttackResolved;
    /// <summary>Báo khi kiếm của người chơi chém trúng một mục tiêu.</summary>
    public event Action<IHittable> OnHitLanded;

    // ----- Skill đang dùng (SpellCaster đọc để làm hiệu ứng / sát thương phép) -----
    int activeSkill = -1;     // skill đang ra (-1 = không phải skill)
    bool skillHolding;        // đang dừng hoạt ảnh để ngắm (giữ phím)
    bool skillReleased;       // đã thả phím skill (skill không giữ thì coi như đã thả ngay)
    /// <summary>Skill đang ra: 0 = E, 1 = R; -1 = không ra skill.</summary>
    public int ActiveSkill => State == CombatState.Attacking ? activeSkill : -1;
    /// <summary>Thời gian của clip skill đang ra (giây của clip, đứng yên khi đang giữ ngắm).</summary>
    public float SkillTime => stateTimer;
    /// <summary>Đang giữ phím ngắm (hoạt ảnh đang dừng).</summary>
    public bool SkillHolding => skillHolding;
    /// <summary>Đã thả phím skill (skill giữ để ngắm: thả ra = bắn).</summary>
    public bool SkillReleased => skillReleased;
    /// <summary>Tăng 1 mỗi lần ra skill (để nhận ra 2 lần dùng cùng 1 skill liên tiếp).</summary>
    public int SkillCastId { get; private set; }
    /// <summary>Nhát combo đang chém (0, 1...; -1 = không chém combo: skill / kết liễu / không đánh). SpellCaster bắn cầu lửa theo nhát.</summary>
    public int ComboIndex => State == CombatState.Attacking && activeSkill < 0 && comboIndex < comboAttacks.Length ? comboIndex : -1;
    /// <summary>Tăng 1 mỗi khi bắt đầu một đòn (nhát combo / skill / kết liễu) để nhận ra nhát mới.</summary>
    public int AttackMoveId { get; private set; }
    /// <summary>Đang ngắm skill (chưa thả phím) -> camera dịch qua vai như lúc ngắm ném.</summary>
    public bool IsSkillAiming => ActiveSkill >= 0 && currentAttack != null && currentAttack.holdTime > 0f && !skillReleased;

    void SetSkillHolding(bool on)
    {
        skillHolding = on;
        if (animator) animator.SetFloat(AttackSpeedHash, on ? 0f : CurrentAttackSpeed);   // dừng / chạy tiếp hoạt ảnh skill
    }

    // Số thứ tự layer trong Animator: 0 = toàn thân, 1 = nửa thân trên (giơ khiên, parry)
    const int BaseLayer = 0;
    const int UpperLayer = 1;
    // Layer "AttackUpper" (chỉ thân trên, mask UpperBody): combo chém của nhân vật bật upperBodyCombo (Maze)
    const string AttackUpperLayerName = "AttackUpper";
    int attackUpperLayer = -2;           // -2 = chưa tìm, -1 = controller không có layer này
    int attackLayer = BaseLayer;         // layer của đòn đang chạy
    bool UpperAttack => attackLayer != BaseLayer;
    // Độ dài động tác gạt kiếm (giây). Diễn xong mà vẫn giữ chuột thì quay về tư thế giơ khiên.
    const float ParryAnimLength = 0.5f;
    static readonly int DodgeSpeedHash = Animator.StringToHash("DodgeSpeed");

    PlayerMovement movement;
    CharacterController controller;
    Animator animator;
    ItemUser itemUser;          // đang uống / ném item thì không chém / đỡ được (chỉ né được, né sẽ hủy động tác)

    float stateTimer;          // Đã ở trạng thái hiện tại bao lâu (giây)
    float parryAnimTimer;       // Thời gian còn lại của động tác gạt kiếm đang diễn
    float lastDodgeEnd = -999f;
    Vector3 dodgeDirection;

    // Chém
    SwordHitbox hitbox;
    int comboIndex;             // đang ở nhát thứ mấy (0, 1, 2)
    AttackMove currentAttack;   // đòn đang ra (nhát combo hoặc skill)
    bool attackBuffered;        // người chơi đã bấm chém tiếp trong lúc nhát hiện tại chưa xong
    int activeHitWindow = -1;   // cú chém nào đang bật hitbox (-1 = không)
    bool chainRequested;        // đã bật công tắc "ComboNext", đang chờ Animator chuyển sang nhát sau
    static readonly int ComboNextHash = Animator.StringToHash("ComboNext");

    // Tư thế thân dưới khi đỡ (xem UpdateGuardStance)
    const string GuardStandState = "GuardLocomotion";
    const string GuardMoveState = "GuardLocomotionGS";
    bool guardMovingStance;     // đang dùng bộ "đi" (true) hay bộ "đứng" (false)
    float guardStillTimer;      // đã đứng yên bao lâu

    // Khóa chân (xem StartFootLock / OnAnimatorIK)
    AvatarIKGoal lockedFootGoal = AvatarIKGoal.RightFoot;   // chân đang được khóa (chốt lúc bắt đầu khóa)
    float footLockTimer = -1f;  // < 0 = không khóa
    bool footLockCapture;       // frame IK tới cần ghi lại vị trí chân
    Vector3 lockedFootPos;
    Quaternion lockedFootRot;
    float lockedYaw;            // hướng nhân vật lúc bắt đầu khóa

    // Xoay lưng để khiên chĩa đúng hướng
    Transform spineBone, chestBone, shieldJoint;
    float shieldAimWeight;      // 0 = không chỉnh, 1 = chỉnh hoàn toàn (tăng/giảm dần cho mượt)

    void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        controller = GetComponent<CharacterController>();
        animator = GetComponentInChildren<Animator>();
        if (animator)
        {
            spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
            chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
        }
        // Xương gắn khiên trong model Paladin (tìm theo tên trong cây xương)
        foreach (var t in GetComponentsInChildren<Transform>())
            if (t.name == "mixamorig:Shield_joint") { shieldJoint = t; break; }

        hitbox = GetComponent<SwordHitbox>();
        if (hitbox) hitbox.OnHit += HandleWeaponHit;

        // Thanh posture: vỡ thế -> choáng; hồi đầy -> tỉnh lại
        posture = GetComponent<Posture>();
        if (posture)
        {
            posture.OnBroken += () => { if (!IsDead) EnterState(CombatState.Stunned); };
            posture.OnRecovered += () => { if (State == CombatState.Stunned) EnterState(CombatState.Free); };
        }

        // Hết máu -> chết
        var health = GetComponent<Health>();
        if (health) health.OnDied += () => { EnterState(CombatState.Dead); OnDied?.Invoke(); };

        // Nhớ chỗ xuất phát để hồi sinh
        spawnPosition = transform.position;
        spawnRotation = transform.rotation;
    }

    /// <summary>
    /// Hồi sinh ở điểm hồi sinh (tượng Phật nghỉ lần cuối, chưa nghỉ thì chỗ xuất phát): đầy máu, đầy posture.
    /// Chết thì quái cũng sống lại hết như lúc nghỉ ở tượng.
    /// </summary>
    public void Respawn()
    {
        TeleportTo(spawnPosition, spawnRotation);
        RestoreFull();
        if (Buffs != null) Buffs.ClearAll();   // chết thì mất cường hóa
        TrainingDummy.ResetAll();
        movement.SetCrouch(false, true);
        var lockOn = GetComponent<LockOn>();
        if (lockOn != null) lockOn.Release();   // hồi sinh thì bỏ khóa mục tiêu cũ
        EnterState(CombatState.Free);
        PlayBase("Locomotion", 0.1f);
    }

    /// <summary>
    /// Chơi chung: đứng dậy TẠI CHỖ (được đồng đội cứu, hoặc hết giờ chờ thì thành ma). Không dịch chuyển, quái KHÔNG sống lại.
    /// healthFraction = phần máu có lại (0..1).
    /// </summary>
    public void ReviveInPlace(float healthFraction)
    {
        RestoreFull();
        var health = GetComponent<Health>();
        if (health) health.Current = Mathf.Max(1f, health.maxHealth * Mathf.Clamp01(healthFraction));
        if (Buffs != null) Buffs.ClearAll();
        movement.SetCrouch(false, true);
        EnterState(CombatState.Free);
        PlayBase("Locomotion", 0.3f);
    }

    /// <summary>Đổi điểm hồi sinh (tượng Phật gọi khi nghỉ).</summary>
    public void SetSpawnPoint(Vector3 position, Quaternion rotation)
    {
        spawnPosition = position;
        spawnRotation = rotation;
    }

    /// <summary>Dịch chuyển tức thời tới chỗ khác.</summary>
    public void TeleportTo(Vector3 position, Quaternion rotation)
    {
        controller.enabled = false;   // tắt tạm vì CharacterController chặn việc gán vị trí trực tiếp
        transform.SetPositionAndRotation(position, rotation);
        controller.enabled = true;
        movement.ResetAirState();
    }

    /// <summary>Hồi đầy máu và posture.</summary>
    public void RestoreFull()
    {
        var health = GetComponent<Health>();
        if (health) health.ResetHealth();
        if (posture) posture.ResetPosture();
        var mana = GetComponent<Mana>();
        if (mana) mana.ResetMana();
    }

    /// <summary>Ngồi xuống nghỉ (tượng Phật gọi). Chỉ được khi đang tự do.</summary>
    public void BeginRest()
    {
        if (State != CombatState.Free) return;
        var lockOn = GetComponent<LockOn>();
        if (lockOn != null) lockOn.Release();
        EnterState(CombatState.Resting);
    }

    /// <summary>
    /// Đứng dậy sau khi nghỉ: nhảy tới đoạn đứng dậy của clip quỳ, phát xong mới cho điều khiển lại
    /// (xem case Resting trong Update).
    /// </summary>
    public void EndRest()
    {
        if (State != CombatState.Resting || restStandingUp) return;
        restStandingUp = true;
        stateTimer = 0f;
        if (animator) animator.CrossFadeInFixedTime("RestKneel", 0.15f, BaseLayer, restStandUpStart);
    }

    /// <summary>Bắt đầu leo (Climbing gọi). Chỉ được khi đang tự do. Trả về true nếu bắt đầu được.</summary>
    public bool BeginClimb()
    {
        if (State != CombatState.Free) return false;
        var lockOn = GetComponent<LockOn>();
        if (lockOn != null) lockOn.Release();
        EnterState(CombatState.Climbing);
        return true;
    }

    /// <summary>Thôi leo (Climbing gọi): về tự do. Animation tiếp theo do Climbing chọn.</summary>
    public void EndClimb()
    {
        if (State == CombatState.Climbing) EnterState(CombatState.Free);
    }

    [Header("Nghỉ ở tượng Phật")]
    [Tooltip("Giây thứ mấy của clip quỳ (Fixing_Kneeling) thì bắt đầu đoạn đứng dậy")]
    public float restStandUpStart = 4.15f;
    [Tooltip("Đoạn đứng dậy dài bao lâu (giây). Hết thời gian này thì điều khiển lại được.")]
    public float restStandUpTime = 0.75f;
    bool restStandingUp;

    /// <summary>Kẻ địch gần nhất đang vỡ thế, trong tầm kết liễu (null nếu không có). HUD dùng để hiện chữ.</summary>
    public TrainingDummy FindDeathblowTarget()
    {
        TrainingDummy best = null;
        float bestDist = deathblowRange;
        foreach (var e in FindObjectsByType<TrainingDummy>())
        {
            if (!e.CanBeDeathblowed) continue;
            Vector3 d = e.transform.position - transform.position; d.y = 0f;
            if (d.magnitude <= bestDist) { bestDist = d.magnitude; best = e; }
        }
        return best;
    }

    /// <summary>
    /// Kẻ địch gần nhất ám sát được (null nếu không có). Kẻ địch phải chưa phát hiện và không nhìn thấy mình.
    ///  - Trên cao: mình cao hơn kẻ địch ít nhất plungeMinHeight, cách theo chiều ngang không quá plungeRange
    ///    (đứng trên mái / thùng hay đang nhảy, rơi đều được = đúng hình trụ vẽ quanh quái).
    ///  - Dưới đất: đứng trên đất, chênh độ cao không quá 1m, trong stealthKillRange (= vòng tròn dưới chân quái).
    /// </summary>
    public TrainingDummy FindStealthKillTarget()
    {
        if (State != CombatState.Free) return null;
        bool airborne = movement.IsAirborne;
        TrainingDummy best = null;
        float bestDist = float.MaxValue;
        foreach (var e in FindObjectsByType<TrainingDummy>())
        {
            if (!e.CanBeStealthKilled) continue;
            Vector3 d = e.transform.position - transform.position;
            float range;
            if (IsPlungeHeight(e)) range = plungeRange;                          // ở trên cao
            else if (!airborne && Mathf.Abs(d.y) <= 1f) range = stealthKillRange; // dưới đất, cùng độ cao
            else continue;                                                        // nhảy lên ngang tầm quái: không tính
            d.y = 0f;
            float dist = d.magnitude;
            if (dist <= range && dist < bestDist) { bestDist = dist; best = e; }
        }
        return best;
    }

    // Mình có đang ở đủ cao phía trên kẻ địch để ám sát từ trên cao không
    bool IsPlungeHeight(TrainingDummy e) => transform.position.y - e.transform.position.y >= plungeMinHeight;

    void StartStealthKill(TrainingDummy target)
    {
        // Ám sát từ trên cao: lao xuống đứng sát bên kẻ địch (cách 0.9m, phía mình đang ở), ngang chân nó.
        // Cao bao nhiêu cũng vậy, để không bị chém lơ lửng giữa trời.
        if (IsPlungeHeight(target))
        {
            Vector3 away = transform.position - target.transform.position; away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : -target.transform.forward;
            Vector3 p = target.transform.position + away * 0.9f;
            controller.enabled = false;
            transform.position = p;
            controller.enabled = true;
            // Xóa trạng thái đang nhảy / rơi, để không bị tính thành tiếp đất nặng (khựng + tiếng động lớn)
            movement.ResetAirState();
        }
        // Giữ kẻ địch đứng yên trong lúc ra đòn (thời gian thật = thời gian clip / tốc độ chém, cộng dư)
        target.GrabForStealthKill(deathblowKillTime / CurrentAttackSpeed + 1f);
        StartDeathblow(target);
    }

    void StartDeathblow(TrainingDummy target)
    {
        BeginAttackMove(deathblowMove, comboAttacks.Length, true);   // không nối combo
        // Quay mặt về phía kẻ địch (thay vì hướng camera)
        Vector3 d = target.transform.position - transform.position; d.y = 0f;
        if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(d.normalized);
        deathblowTarget = target;
    }

    /// <summary>Thanh posture của người chơi (có thể null nếu chưa gắn).</summary>
    public Posture PostureBar => posture;
    Posture posture;
    Climbing climbing;   // leo thang / treo gờ (có thể không có)

    // LateUpdate chạy SAU khi Animator đã đặt tư thế cho frame này,
    // nên chỉnh xương ở đây sẽ "đè" lên animation.
    void LateUpdate()
    {
        float target = (State == CombatState.Guarding && alignShieldToAim) ? 1f : 0f;
        // Bật/tắt dần trong 0.15 giây để không bị giật khi giơ/hạ khiên
        shieldAimWeight = Mathf.MoveTowards(shieldAimWeight, target, Time.deltaTime / 0.15f);
        if (shieldAimWeight <= 0f || spineBone == null || chestBone == null || shieldJoint == null) return;

        // Mặt khiên của model này hướng theo trục "up" của xương khiên.
        // Bỏ thành phần dọc để chỉ so hướng trên mặt phẳng ngang.
        Vector3 shieldFacing = shieldJoint.up; shieldFacing.y = 0f;
        Vector3 aim = transform.forward;       aim.y = 0f;
        if (shieldFacing.sqrMagnitude < 0.001f) return;

        // Khiên đang lệch bao nhiêu độ so với hướng nhìn (giới hạn ±80 để không vặn người quá đà)
        float error = Mathf.Clamp(Vector3.SignedAngle(shieldFacing, aim, Vector3.up), -80f, 80f);
        float turn = error * shieldAimWeight;

        // Chia đều cho 2 đốt lưng (lưng dưới + ngực) để người vặn tự nhiên hơn là gập ở một chỗ.
        // Xoay quanh trục thẳng đứng của thế giới: cả phần trên (vai, tay, khiên) xoay theo.
        spineBone.rotation = Quaternion.AngleAxis(turn * 0.5f, Vector3.up) * spineBone.rotation;
        chestBone.rotation = Quaternion.AngleAxis(turn * 0.5f, Vector3.up) * chestBone.rotation;
    }

    void Update()
    {
        // Đang pause thì bỏ qua mọi phím bấm (bấm chuột trong menu không làm nhân vật giơ khiên)
        if (GameManager.IsPaused) return;

        // Hết thời gian giữ hướng nhìn sau khi chém thân trên (hoặc đã sang trạng thái khác)
        if (faceHoldUntil > 0f && State != CombatState.Attacking && (Time.time >= faceHoldUntil || State != CombatState.Free))
        {
            faceHoldUntil = -1f;
            movement.forceStrafe = false;
        }

        // Khi chém, đồng hồ chạy theo "thời gian của clip" (nhanh hơn thời gian thật nếu attackSpeed > 1),
        // nhờ vậy các mốc trong comboAttacks (tính bằng giây của clip) vẫn khớp với animation.
        stateTimer += HitFeedback.DeltaTime(transform) * (State == CombatState.Attacking ? (skillHolding ? 0f : CurrentAttackSpeed) : 1f);

        // Đọc nút bấm của frame này
        // (GameInput gộp bàn phím/chuột và tay cầm, xem bảng phím trong GameInput.cs)
        bool guardPressed = Controls.GuardPressed;   // vừa bấm xuống (chuột phải / LB)
        bool guardHeld = Controls.GuardHeld;         // đang giữ
        bool dodgePressed = Controls.DodgePressed;   // Shift / B
        bool canDodge = Time.time - lastDodgeEnd >= dodgeCooldown;
        bool attackPressed = Controls.AttackPressed;  // chuột trái / X
        // Skill: E / D-pad lên = skills[0], R / D-pad phải = skills[1], D-pad xuống / trái = skills[2] / [3] (-1 = không bấm)
        int skillPressed = Controls.SkillPressed;
        // Kết liễu: bấm F khi có kẻ địch vỡ thế ở gần
        bool fPressed = Controls.DeathblowPressed;    // F / X
        TrainingDummy deathblow = fPressed ? FindDeathblowTarget() : null;
        // Ám sát: bấm F khi ở sau lưng / phía trên kẻ địch chưa phát hiện mình
        TrainingDummy stealthKill = (fPressed && deathblow == null) ? FindStealthKillTarget() : null;
        // Tay cầm: X vừa là chém vừa là kết liễu / ám sát -> có mục tiêu thì X chỉ dùng để kết liễu / ám sát
        if ((deathblow != null || stealthKill != null) && Controls.DeathblowSharesAttack) attackPressed = false;

        // Ma: chỉ đi lại / nhảy / leo gờ, không đánh, không đỡ, không né, không kết liễu, không cường hóa
        if (IsGhost)
        {
            guardPressed = guardHeld = dodgePressed = attackPressed = false;
            skillPressed = -1;
            deathblow = stealthKill = null;
        }

        // Cường hóa tấn công / phòng thủ (T / Y, tay cầm D-pad xuống / trái): dùng ngay, không có động tác,
        // được khi đang đứng / chạy trên đất hoặc đang giơ khiên
        if (Buffs != null && !IsGhost && ((State == CombatState.Free && movement.IsGrounded) || State == CombatState.Guarding))
        {
            if (Controls.AttackBuffPressed) Buffs.TryAttackBuff();
            if (Controls.DefenseBuffPressed) Buffs.TryDefenseBuff();
        }

        // "switch" = chọn đoạn code chạy theo trạng thái hiện tại
        switch (State)
        {
            case CombatState.Free:
                // Ám sát được cả lúc đang rơi (nhảy từ trên cao xuống đầu kẻ địch)
                if (stealthKill != null) { StartStealthKill(stealthKill); break; }
                // Đang ở trên không (nhảy/rơi) thì không né, không đỡ, không chém được
                if (!movement.IsGrounded) break;
                if (itemUser == null) itemUser = GetComponent<ItemUser>();
                if (itemUser != null && itemUser.IsUsing)
                {
                    if (dodgePressed && canDodge) StartDodge();   // né hủy động tác dùng item (ItemUser tự thấy state đổi)
                    break;
                }
                if (deathblow != null) StartDeathblow(deathblow);
                else if (dodgePressed && canDodge) StartDodge();
                else if (guardPressed) EnterState(CombatState.Guarding);
                else if (attackPressed) StartAttack(0);
                else if (skillPressed >= 0) StartSkill(skillPressed);
                break;

            case CombatState.Guarding:
                if (deathblow != null) StartDeathblow(deathblow);
                else if (dodgePressed && canDodge) StartDodge();
                else if (attackPressed) StartAttack(0);              // đang giơ khiên vẫn chém được
                else if (skillPressed >= 0) StartSkill(skillPressed);
                else if (!guardHeld) EnterState(CombatState.Free);   // thả ra -> hạ khiên
                else { UpdateParryAnim(); UpdateGuardStance(); }
                break;

            case CombatState.Attacking:
                UpdateAttack(attackPressed, dodgePressed && canDodge, guardPressed);
                break;

            case CombatState.Dodging:
                UpdateDodge();
                break;

            case CombatState.HitStun:
                if (stateTimer >= hitStunDuration) EnterState(CombatState.Free);
                break;

            case CombatState.Resting:
                // Đang phát đoạn đứng dậy: xong thì cho điều khiển lại
                if (restStandingUp && stateTimer >= restStandUpTime) EnterState(CombatState.Free);
                break;
        }
    }

    /// <summary>
    /// Chuyển sang trạng thái mới, đồng thời bật animation và đặt luật di chuyển tương ứng.
    /// </summary>
    void EnterState(CombatState newState)
    {
        CombatState oldState = State;
        State = newState;
        stateTimer = 0f;          // Vào Guarding thì đồng hồ về 0 -> cửa sổ parry bắt đầu mở
        parryAnimTimer = 0f;
        // Chỉ được nhảy khi đang bình thường (không đỡ, không né, không bị khựng)
        movement.jumpLocked = newState != CombatState.Free;
        // Đỡ / né / chém / bị đánh... đều làm đứng dậy (animation của trạng thái mới tự lo phần hình)
        if (newState != CombatState.Free) movement.SetCrouch(false, true);
        // Đang đỡ thì quay mặt (và khiên) theo hướng camera.
        // (Khi chém thì quay về hướng camera một lần lúc bắt đầu mỗi nhát, xem StartAttack.)
        movement.faceCameraDirection = newState == CombatState.Guarding;
        // Rời trạng thái chém -> tắt hitbox, xóa danh sách trúng đòn
        if (oldState == CombatState.Attacking && newState != CombatState.Attacking)
        {
            if (hitbox) hitbox.EndSwing();
            activeHitWindow = -1;
            if (swordTrail != null) swordTrail.End();   // bị ngắt giữa đòn -> tắt vệt chém
            chainRequested = false;
            deathblowTarget = null;   // bị ngắt giữa đòn kết liễu (ví dụ bị đánh) thì kẻ địch không chết
            if (animator) animator.ResetTrigger(ComboNextHash);   // tránh công tắc cũ còn sót làm nhảy combo sau này
            if (skillHolding) SetSkillHolding(false);   // bị ngắt lúc đang ngắm -> trả tốc độ hoạt ảnh
            activeSkill = -1;
        }
        // Rời đòn chém thân trên: layer AttackUpper về "Empty" (nếu chưa tự về), chân vốn đã ở bộ chạy / đứng
        bool leftUpperAttack = oldState == CombatState.Attacking && newState != CombatState.Attacking && UpperAttack;
        if (leftUpperAttack)
        {
            if (animator && !IsAttackLayerTransitioningTo("Empty")) animator.CrossFadeInFixedTime("Empty", 0.15f, attackLayer, 0f);
            attackLayer = BaseLayer;
        }
        // Hết chém: chém thân trên xong mà về trạng thái thường thì còn nhìn theo hướng nhắm thêm upperComboFaceHold giây
        // (Update tự tắt khi hết giờ); trạng thái khác (né, bị đánh...) thì thôi ngay
        if (newState != CombatState.Attacking)
        {
            bool hold = leftUpperAttack && newState == CombatState.Free && upperComboFaceHold > 0f;
            faceHoldUntil = hold ? Time.time + upperComboFaceHold : -1f;
            movement.forceStrafe = hold;
        }
        // Giơ/hạ khiên lúc đứng yên cũng là đổi thế đứng (idle thường <-> block idle) -> khóa chân.
        // Né hoặc trúng đòn thì hủy khóa ngay để chân cử động tự do.
        if ((newState == CombatState.Guarding || (newState == CombatState.Free && oldState == CombatState.Guarding))
            && !movement.HasMoveInput)
            StartFootLock();
        else if (newState == CombatState.Dodging || newState == CombatState.HitStun || newState == CombatState.Attacking || newState == CombatState.Stunned)
            footLockTimer = -1f;

        switch (newState)
        {
            case CombatState.Free:
                PlayUpper("Empty");          // hạ tay, nửa thân trên theo lại animation chạy/đứng
                // Vừa hạ khiên / chém xong -> thân dưới quay về bộ chạy/đứng thường
                // (Đang khóa mục tiêu thì là bộ đi các hướng "LockLocomotion", xem PlayerMovement.LocomotionState)
                if (oldState == CombatState.Guarding) PlayBase(movement.LocomotionState, 0.2f);
                // (Chém xong thì Animator thường đã tự chuyển về Locomotion qua transition; chỉ tự chuyển nếu chưa)
                else if (oldState == CombatState.Attacking && !leftUpperAttack && !IsBaseTransitioningTo("Locomotion")) PlayBase(movement.LocomotionState, 0.3f);
                else if (oldState == CombatState.Resting) PlayBase(movement.LocomotionState, 0.25f);  // đứng dậy xong -> về chạy / đứng
                // Hết choáng (vỡ thế / bị boss gầm): animation choáng lặp mãi, phải tự chuyển về chạy / đứng,
                // không thì thân dưới kẹt ở tư thế choáng và nhân vật "lướt" khi di chuyển
                else if (oldState == CombatState.Stunned) PlayBase(movement.LocomotionState, 0.25f);
                SetMovement(false, -1f);     // di chuyển bình thường
                break;

            case CombatState.Attacking:
                PlayUpper("Empty");          // chém dùng toàn thân
                if (UpperAttack) SetMovement(false, upperComboMoveSpeed);   // chém thân trên: chân đi theo cần, chậm lại
                else SetMovement(true, -1f); // khóa WASD, bước chân do animation (root motion) lo
                break;

            case CombatState.Guarding:
                PlayUpper("Guard");
                // Thân dưới: đứng yên = block idle Paladin (chân vững), đang đi = bộ đi có tư thế Maria ở giữa.
                // Việc chuyển qua lại khi bắt đầu/dừng đi do UpdateGuardStance() lo.
                guardMovingStance = movement.HasMoveInput;
                guardStillTimer = 0f;
                PlayBase(guardMovingStance ? GuardMoveState : GuardStandState, 0.15f);
                SetMovement(false, guardMoveSpeed); // giơ khiên thì chỉ đi chậm được
                break;

            case CombatState.Dodging:
                PlayUpper("Empty");
                if (animator)
                {
                    // Tốc độ phát animation lăn lấy từ tham số "DodgeSpeed" trong Animator
                    animator.SetFloat(DodgeSpeedHash, dodgeAnimSpeed);
                    // Bắt đầu từ giây dodgeAnimSkip của clip (bỏ đoạn chạy đà)
                    animator.CrossFadeInFixedTime("Dodge", 0.08f, BaseLayer, dodgeAnimSkip);
                }
                SetMovement(true, -1f);      // khóa điều khiển, cú né tự di chuyển
                break;

            case CombatState.Resting:
                PlayUpper("Empty");
                PlayBase("RestKneel", 0.25f);   // quỳ một gối (clip Fixing_Kneeling): quỳ xuống rồi giữ tư thế quỳ
                SetMovement(true, -1f);         // ngồi yên
                footLockTimer = -1f;
                restStandingUp = false;
                break;

            case CombatState.Climbing:
                PlayUpper("Empty");             // animation leo do Climbing bật
                SetMovement(true, -1f);
                footLockTimer = -1f;
                break;

            case CombatState.Stunned:
                PlayUpper("Empty");
                PlayBase("Stunned", 0.1f);
                SetMovement(true, -1f);      // choáng: không di chuyển, không làm gì được tới khi posture hồi đầy
                break;

            case CombatState.HitStun:
                PlayUpper("Empty");
                PlayBase("Hit");
                SetMovement(true, -1f);
                break;

            case CombatState.Dead:
                PlayUpper("Empty");
                PlayBase("Death", 0.1f);
                SetMovement(true, -1f);
                footLockTimer = -1f;
                break;
        }
    }

    // Chuyển thân dưới giữa 2 bộ animation khi đang đỡ:
    //   Đứng yên  : "GuardLocomotion"   (giữa là block idle của Paladin: chân dang vững)
    //   Đang đi   : "GuardLocomotionGS" (giữa là idle của Maria: chân khớp với các clip đi)
    // Bắt đầu đi : Paladin -> Maria -> clip đi.  Dừng lại: clip đi -> Maria -> (chờ guardSettleTime) -> Paladin.
    // (Đổi hướng đi thì PlayerMovement tự cho animation đi qua tư thế Maria ở giữa.)
    void UpdateGuardStance()
    {
        bool moving = movement.HasMoveInput || movement.AnimMoveAmount > 0.05f;
        guardStillTimer = moving ? 0f : guardStillTimer + Time.deltaTime;

        if (moving && !guardMovingStance)
        {
            guardMovingStance = true;
            StartFootLock();
            PlayBase(GuardMoveState, guardStanceBlend);
        }
        else if (!moving && guardMovingStance && guardStillTimer >= guardSettleTime)
        {
            guardMovingStance = false;
            StartFootLock();
            PlayBase(GuardStandState, guardStanceBlend);
        }
    }

    // ===================== KHÓA CHÂN =====================

    /// <summary>Bắt đầu giữ bàn chân (lockedFoot) tại chỗ (vị trí sẽ được ghi lại ở frame IK kế tiếp).</summary>
    void StartFootLock()
    {
        if (!lockFootOnStanceChange) return;
        footLockTimer = 0f;
        footLockCapture = true;
    }

    // Unity gọi hàm này mỗi frame cho các layer có bật "IK Pass" trong Animator,
    // sau khi tính xong animation nhưng TRƯỚC khi áp tư thế lên xương.
    // Ở đây mình "ra lệnh" cho bàn chân được khóa phải nằm ở đâu, Unity tự tính gối và hông cho khớp.
    void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != BaseLayer || animator == null) return;

        float weight = 0f;
        if (footLockTimer >= 0f)
        {
            // Frame đầu tiên: ghi lại vị trí + góc bàn chân theo animation hiện tại
            if (footLockCapture)
            {
                lockedFootGoal = lockedFoot;
                lockedFootPos = animator.GetIKPosition(lockedFootGoal);
                lockedFootRot = animator.GetIKRotation(lockedFootGoal);
                lockedYaw = transform.eulerAngles.y;
                footLockCapture = false;
            }

            // Còn đứng yên (không bấm đi, không nhảy/rơi) thì dừng đồng hồ ở mốc "giữ chặt" -> chân giữ mãi.
            // Bắt đầu cử động thì đồng hồ chạy tiếp -> nhả dần, lẫn vào động tác bước chân.
            // (Xoay người quá 30° so với lúc khóa, ví dụ xoay chuột khi đang đỡ, cũng tính là cử động,
            //  nếu không chân bị khóa cứng sẽ bị vặn chéo.)
            bool still = movement.IsGrounded && !movement.HasMoveInput && movement.AnimMoveAmount < 0.05f &&
                         Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, lockedYaw)) < 30f;
            if (footLockHoldWhileStill && still)
                footLockTimer = Mathf.Min(footLockTimer + Time.deltaTime, footLockDuration);
            else
                footLockTimer += Time.deltaTime;
            // Giữ chặt trong footLockDuration giây, sau đó nhả dần về 0 trong footLockFadeOut giây
            weight = footLockTimer <= footLockDuration
                ? 1f
                : 1f - (footLockTimer - footLockDuration) / footLockFadeOut;
            // Người bắt đầu đi thì nhả chân dần theo mức độ đi,
            // nếu không chân bị khóa sẽ "kẹt" lại phía sau khi cơ thể đã di chuyển
            weight *= 1f - Mathf.Clamp01(movement.AnimMoveAmount / 0.4f);

            if (footLockTimer > footLockDuration + footLockFadeOut) footLockTimer = -1f;   // xong
        }

        weight = Mathf.Clamp01(weight);
        // Chân không được khóa: để animation điều khiển hoàn toàn (trọng số 0)
        var otherFoot = lockedFootGoal == AvatarIKGoal.LeftFoot ? AvatarIKGoal.RightFoot : AvatarIKGoal.LeftFoot;
        animator.SetIKPositionWeight(otherFoot, 0f);
        animator.SetIKRotationWeight(otherFoot, 0f);

        animator.SetIKPositionWeight(lockedFootGoal, weight);
        animator.SetIKRotationWeight(lockedFootGoal, weight);
        if (weight > 0f)
        {
            animator.SetIKPosition(lockedFootGoal, lockedFootPos);
            animator.SetIKRotation(lockedFootGoal, lockedFootRot);
        }
    }

    // Diễn xong động tác gạt kiếm mà vẫn đang giữ chuột thì quay lại tư thế giơ khiên
    void UpdateParryAnim()
    {
        if (parryAnimTimer <= 0f) return;
        parryAnimTimer -= Time.deltaTime;
        if (parryAnimTimer <= 0f) PlayUpper("Guard", 0.15f);
    }

    // ===================== CHÉM =====================

    /// <summary>
    /// Bắt đầu nhát chém thứ index (0 = nhát đầu combo).
    /// Nhát đầu: code tự chuyển animation. Các nhát nối combo: Animator đã tự chuyển (qua transition
    /// có điều kiện "ComboNext"), hàm này chỉ cập nhật trạng thái phía code cho khớp.
    /// </summary>
    void StartAttack(int index)
    {
        if (comboAttacks == null || comboAttacks.Length == 0) return;
        BeginAttackMove(comboAttacks[index], index, index == 0);
    }

    /// <summary>Dùng skill thứ index (0 = E, 1 = R). Skill không nối combo.</summary>
    void StartSkill(int index)
    {
        if (skills == null || index >= skills.Length) return;
        // Tốn mana: thiếu thì không ra chiêu (HUD nháy đỏ thanh mana)
        var mana = GetComponent<Mana>();
        if (mana != null && !mana.TrySpend(skills[index].manaCost)) { ItemHUD.Toast("Không đủ mana"); return; }
        // comboIndex = số nhát combo -> "nhát kế tiếp" không tồn tại, nên skill không bao giờ nối combo
        BeginAttackMove(skills[index], comboAttacks.Length, true);
        activeSkill = index;
        skillReleased = !(skills[index].holdTime > 0f);
        SkillCastId++;
    }

    // Phần chung của chém thường và skill. playAnimation = false khi Animator đã tự chuyển (nối combo).
    void BeginAttackMove(AttackMove move, int index, bool playAnimation)
    {
        AttackMoveId++;
        currentAttack = move;
        comboIndex = index;
        activeSkill = -1;            // StartSkill đặt lại ngay sau khi gọi hàm này
        if (skillHolding) SetSkillHolding(false);
        skillReleased = !(move.holdTime > 0f);   // nhát chém SẠC (holdTime > 0) chờ thả phím chém; StartSkill đặt lại cho skill
        attackBuffered = false;
        chainRequested = false;
        if (animator) animator.ResetTrigger(ComboNextHash);

        // Tắt hitbox của nhát trước (nếu đang nối combo)
        if (hitbox) hitbox.EndSwing();
        activeHitWindow = -1;
        fxWindow = -1;
        startFxDone = false;
        if (swordTrail == null) swordTrail = GetComponent<SwordTrail>();
        if (swordTrail != null) swordTrail.End();

        // Quay mặt về hướng chém: mục tiêu đang khóa; không khóa thì theo camera (tâm màn hình)
        // hoặc theo hướng đang gạt cần / hướng mặt, tùy cài đặt attackTowardCamera
        Vector3 attackDir = movement.AimDirection;
        if (!attackTowardCamera && !movement.IsLockedOn)
        {
            Vector3 input = movement.GetMoveDirection();
            attackDir = input.sqrMagnitude > 0.01f ? input.normalized : transform.forward;
        }
        transform.rotation = Quaternion.LookRotation(attackDir);

        // Chọn layer: combo chém của nhân vật bật upperBodyCombo -> layer thân trên; còn lại (skill, kết liễu) -> toàn thân
        bool isCombo = index < comboAttacks.Length && move == comboAttacks[index];
        int newLayer = (upperBodyCombo && isCombo && AttackUpperLayerIndex() >= 0) ? attackUpperLayer : BaseLayer;
        if (UpperAttack && newLayer == BaseLayer && animator)
            animator.CrossFadeInFixedTime("Empty", 0.1f, attackUpperLayer, 0f);   // đòn toàn thân chen vào -> trả thân trên
        attackLayer = newLayer;   // đặt TRƯỚC EnterState: Attacking cần biết có khóa chân không

        if (State != CombatState.Attacking) EnterState(CombatState.Attacking);
        // Chém thân trên: mặt luôn nhìn theo hướng nhắm (chuột / camera), chân đi các hướng -> không xoay vòng khi đi ngang
        movement.forceStrafe = UpperAttack;

        // Đồng hồ của nhát chém = thời gian của clip -> bắt đầu từ startTime (nếu bỏ bớt đoạn lấy đà)
        stateTimer = move.startTime;
        if (animator) animator.SetFloat(AttackSpeedHash, CurrentAttackSpeed);   // tốc độ phát animation chém (x2 khi cường hóa tấn công)
        if (playAnimation && animator)
            animator.CrossFadeInFixedTime(move.stateName, 0.1f, attackLayer, move.startTime);
    }

    // Số thứ tự layer "AttackUpper" trong Animator (-1 = không có)
    int AttackUpperLayerIndex()
    {
        if (attackUpperLayer == -2) attackUpperLayer = animator != null ? animator.GetLayerIndex(AttackUpperLayerName) : -1;
        return attackUpperLayer;
    }

    // Layer của đòn đang chạy có đang chuyển (transition) sang state tên stateName không?
    bool IsAttackLayerTransitioningTo(string stateName)
    {
        return animator != null && animator.IsInTransition(attackLayer) &&
               animator.GetNextAnimatorStateInfo(attackLayer).IsName(stateName);
    }

    // Animator có đang chuyển (transition) sang state tên stateName không?
    bool IsBaseTransitioningTo(string stateName)
    {
        return animator != null && animator.IsInTransition(BaseLayer) &&
               animator.GetNextAnimatorStateInfo(BaseLayer).IsName(stateName);
    }

    // ----- Hiệu ứng của đòn (vệt chém, hiệu ứng lúc bắt đầu / mỗi cú chém), dùng cho skill -----
    SwordTrail swordTrail;
    int fxWindow = -1;        // cú chém đã sinh hiệu ứng gần nhất
    bool startFxDone;

    /// <summary>
    /// Vừa sinh hiệu ứng của đòn: (mã đòn - xem MoveCode, true = hiệu ứng bắt đầu / false = hiệu ứng mỗi cú chém).
    /// NetworkPlayer nghe để các máy khác sinh y như vậy trên con rối của mình.
    /// </summary>
    public event System.Action<int, bool> AttackEffectSpawned;

    /// <summary>Mã của đòn: nhát combo = 0, 1, 2...; skill = 100, 101... (-1 = không tìm thấy).</summary>
    public int MoveCode(AttackMove m)
    {
        int i = System.Array.IndexOf(comboAttacks, m);
        if (i >= 0) return i;
        i = System.Array.IndexOf(skills, m);
        return i >= 0 ? 100 + i : -1;
    }

    AttackMove MoveByCode(int code)
    {
        if (code >= 100) return code - 100 < skills.Length ? skills[code - 100] : null;
        return code >= 0 && code < comboAttacks.Length ? comboAttacks[code] : null;
    }

    /// <summary>Con rối: sinh hiệu ứng đòn mà chủ nhân vật vừa sinh trên máy họ (PlayerCombat của con rối bị tắt nhưng vẫn gọi được).</summary>
    public void PlayRemoteAttackEffect(int code, bool start)
    {
        var m = MoveByCode(code);
        var prefab = m == null ? null : start ? m.startEffect : m.windowEffect;
        if (prefab != null) Instantiate(prefab, transform.position, transform.rotation);
    }

    void UpdateAttackEffects(AttackMove attack, float t, int window)
    {
        if (!startFxDone && attack.startEffect != null && t >= attack.startEffectTime)
        {
            startFxDone = true;
            Instantiate(attack.startEffect, transform.position, transform.rotation);
            AttackEffectSpawned?.Invoke(MoveCode(attack), true);
        }
        if (window == fxWindow) return;
        fxWindow = window;
        if (window >= 0)
        {
            if (attack.trail && swordTrail != null) swordTrail.Begin(attack.trailColor);
            if (attack.windowEffect != null)
            {
                Instantiate(attack.windowEffect, transform.position, transform.rotation);
                AttackEffectSpawned?.Invoke(MoveCode(attack), false);
            }
        }
        else if (swordTrail != null) swordTrail.End();
    }

    void UpdateAttack(bool attackPressed, bool dodgeRequested, bool guardPressed)
    {
        // 0. Đã bật công tắc nối combo -> chờ Animator thực sự chuyển sang nhát kế tiếp
        //    (thời gian chuyển và điểm bắt đầu do transition trong cửa sổ Animator quyết định)
        if (chainRequested && comboIndex + 1 < comboAttacks.Length)
        {
            AttackMove nextAttack = comboAttacks[comboIndex + 1];
            if (IsAttackLayerTransitioningTo(nextAttack.stateName))
            {
                // Vị trí hiện tại trong clip mới (đã tính cả "Transition Offset" nếu bạn chỉnh trong Animator)
                float clipTime = animator.GetNextAnimatorStateInfo(attackLayer).normalizedTime * nextAttack.length;
                StartAttack(comboIndex + 1);
                stateTimer = clipTime;
                return;
            }
        }

        AttackMove attack = currentAttack;
        float t = stateTimer;

        // Skill giữ để ngắm / nhát chém SẠC (combo Maze): tới mốc holdTime mà còn giữ phím -> dừng hoạt ảnh;
        // thả phím -> chạy tiếp. Skill thì xem phím skill, nhát combo thì xem phím chém (chuột trái / X).
        if (attack.holdTime > 0f && !skillReleased)
        {
            bool held = activeSkill >= 0 ? Controls.SkillHeld(activeSkill) : Controls.AttackHeld;
            if (!held) { skillReleased = true; if (skillHolding) SetSkillHolding(false); }
            else if (!skillHolding && t >= attack.holdTime) { stateTimer = t = attack.holdTime; SetSkillHolding(true); }
        }

        // Đòn kết liễu: tới lúc kiếm đâm vào thì kẻ địch chết
        if (deathblowTarget != null && t >= deathblowKillTime)
        {
            if (deathblowTarget)
            {
                deathblowTarget.ReceiveDeathblow(transform);   // máy khách: xin Host duyệt (TrainingDummy.Net.cs)
                HitFeedback.Play(HitFeedback.Kind.Deathblow, deathblowTarget.transform.position + Vector3.up * 1.3f, transform, deathblowTarget.transform);
            }
            deathblowTarget = null;
        }

        // 1. Bật/tắt hitbox theo từng cú chém trong animation.
        //    Sang cú chém mới -> EndSwing (xóa danh sách cú cũ) rồi BeginSwing (danh sách mới).
        int window = -1;
        for (int i = 0; i < attack.hitWindows.Length; i++)
            if (t >= attack.hitWindows[i].x && t <= attack.hitWindows[i].y) { window = i; break; }
        if (window != activeHitWindow && hitbox != null)
        {
            if (activeHitWindow >= 0) hitbox.EndSwing();
            if (window >= 0) hitbox.BeginSwing();
            activeHitWindow = window;
        }
        UpdateAttackEffects(attack, t, window);

        // 2. Ghi nhớ lệnh chém tiếp (bấm trước cũng được, không cần canh đúng khung hình)
        if (attackPressed) attackBuffered = true;

        // 3. Tới mốc nối combo và đã có lệnh -> bật công tắc "ComboNext" cho Animator chuyển sang nhát sau
        if (attackBuffered && !chainRequested && comboIndex + 1 < comboAttacks.Length && t >= attack.chainTime && animator)
        {
            animator.SetTrigger(ComboNextHash);
            chainRequested = true;
        }

        // 4. Đã qua phần chém -> được né / giơ khiên để hủy đòn
        if (t >= attack.cancelTime || skillHolding)   // đang giữ ngắm cũng né / giơ khiên được (hủy phép)
        {
            if (dodgeRequested) { StartDodge(); return; }
            if (guardPressed) { EnterState(CombatState.Guarding); return; }
        }

        // 5. Animator bắt đầu chuyển về đứng/chạy (transition cuối mỗi nhát chém) hoặc đã hết clip
        //    mà không nối combo -> về trạng thái bình thường (combo quay lại nhát 1)
        //    (Phòng hờ: đã bật công tắc mà Animator không chuyển được thì hết clip vẫn thoát ra, không bị kẹt.)
        // (Chém thân trên: transition cuối về state "Empty" của layer AttackUpper.)
        if ((!chainRequested && IsAttackLayerTransitioningTo(UpperAttack ? "Empty" : "Locomotion")) || t >= attack.length)
            EnterState(CombatState.Free);
    }

    // Kiếm chém trúng một mục tiêu (SwordHitbox gọi)
    void HandleWeaponHit(IHittable target, Collider col, Vector3 point)
    {
        if (State != CombatState.Attacking) return;
        if (target is PlayerCombat) return;   // co-op: không chém được đồng đội (chém xuyên qua, không tính gì)
        float damage = currentAttack.damage * DamageMultiplier;   // x1.5 khi cường hóa tấn công
        HitResult result = target.TakeHit(new HitInfo { attacker = transform, damage = damage, point = point });
        // Kiếm của mình chém trúng kẻ địch -> máu + khựng hình
        if (result == HitResult.Hit) HitFeedback.Play(HitFeedback.Kind.Hit, point, transform, (target as Component) != null ? ((Component)target).transform : null);
        Noise.Emit(point, combatNoise);   // tiếng đánh nhau làm quái xung quanh chú ý
        // Trừ posture theo kết quả (trúng / bị đỡ / bị parry)
        PostureRules.Apply(this, target as Component, result);
        Health.ApplyHit(target as Component, result, damage);   // trúng thì trừ máu
        Debug.Log("[Combat] Chém trúng " + col.name + " (nhát " + (comboIndex + 1) + ") -> " + result);
        OnHitLanded?.Invoke(target);
    }

    /// <summary>
    /// Phép (SpellCaster) trúng một mục tiêu: tính như kiếm chém trúng (máu, posture, tiếng động, qua mạng)
    /// nhưng không cần đang vung kiếm và không khựng hình người dùng phép.
    /// </summary>
    public void SpellHit(IHittable target, Vector3 point, float damage)
    {
        if (target == null || target is PlayerCombat) return;   // không trúng đồng đội
        damage *= DamageMultiplier;
        HitResult result = target.TakeHit(new HitInfo { attacker = transform, damage = damage, point = point });   // máy khách: tự báo Host
        var tt = (target as Component) != null ? ((Component)target).transform : null;
        if (result == HitResult.Hit) HitFeedback.Play(HitFeedback.Kind.Hit, point, null, tt);
        Noise.Emit(point, combatNoise);
        PostureRules.Apply(this, target as Component, result);
        Health.ApplyHit(target as Component, result, damage);
        Debug.Log("[Combat] Phép trúng " + (tt != null ? tt.name : "?") + " -> " + result + " (" + damage + ")");
        OnHitLanded?.Invoke(target);
    }

    // ===================== NÉ =====================

    void StartDodge()
    {
        // Né theo hướng đang bấm WASD. Không bấm gì thì lùi về sau (giống Sekiro).
        Vector3 dir = movement.GetMoveDirection();
        dodgeDirection = dir.sqrMagnitude > 0.01f ? dir.normalized : -transform.forward;
        // Animation là cú lăn về phía trước, nên quay mặt ngay về hướng né rồi lăn tới
        transform.rotation = Quaternion.LookRotation(dodgeDirection);
        EnterState(CombatState.Dodging);
        HitFeedback.PlaySound("dash", transform.position + Vector3.up, 0.8f, 0.08f);   // tiếng lướt / lăn
    }

    void UpdateDodge()
    {
        // Việc di chuyển do OnAnimatorMove lo (theo animation), ở đây chỉ đếm giờ kết thúc
        if (stateTimer >= dodgeDuration)
        {
            lastDodgeEnd = Time.time;
            EnterState(CombatState.Free);
        }
    }

    // Unity gọi hàm này mỗi frame, ngay sau khi Animator tính xong animation.
    // animator.deltaPosition = quãng đường animation "muốn" di chuyển nhân vật trong frame này (root motion).
    // Bình thường mình bỏ qua nó (code tự di chuyển nhân vật), chỉ dùng khi đang lăn và đang chém.
    void OnAnimatorMove()
    {
        if (animator == null) return;
        // Đang leo: chuyển chuyển động của animation cho Climbing (nó tự đặt vị trí)
        if (State == CombatState.Climbing)
        {
            if (climbing == null) climbing = GetComponent<Climbing>();
            if (climbing != null) climbing.OnRootMotion(animator.deltaPosition);
            return;
        }
        float scale;
        if (State == CombatState.Dodging) scale = dodgeDistanceScale;          // lăn
        else if (State == CombatState.Attacking)
        {
            if (UpperAttack) return;              // chém thân trên: PlayerMovement tự di chuyển theo cần
            scale = attackMoveScale;              // bước tới khi chém
        }
        else return;
        Vector3 delta = animator.deltaPosition;
        // Chém: bỏ phần lùi ra sau lưng (giữ bước tới + chuyển động sang ngang) -> mỗi nhát tiến thật, không bị kéo về chỗ cũ
        if (State == CombatState.Attacking && attackNoBackStep)
        {
            float back = Vector3.Dot(delta, transform.forward);
            if (back < 0f) delta -= transform.forward * back;
        }
        // Độ cao để PlayerMovement lo (trọng lực). Nhưng vẫn ấn nhẹ xuống 2cm: CharacterController chỉ biết
        // "đang chạm đất" khi lần Move cuối có đi xuống. Để 0 thì nó tưởng đang lơ lửng suốt đòn chém,
        // vận tốc rơi cộng dồn, chém xong bị tính thành tiếp đất nặng.
        delta.y = -0.02f;
        controller.Move(delta * scale);
    }

    /// <summary>Đang trong khung bất tử của cú né (né đúng lúc thì không dính đòn / tiếng gầm boss).</summary>
    public bool IsInvincible()
    {
        return State == CombatState.Dodging && stateTimer >= iFrameStart && stateTimer <= iFrameEnd;
    }

    // ===================== NHẬN ĐÒN =====================

    /// <summary>
    /// Kẻ địch gọi hàm này khi đòn chém của nó tới lúc trúng.
    /// Hàm tự quyết định kết quả (né / parry / đỡ / ăn đòn) và trả về cho kẻ địch biết.
    /// </summary>
    public HitResult ReceiveAttack(Transform attacker) => ReceiveAttack(attacker, null);

    /// <param name="point">Điểm va chạm (để đặt hiệu ứng). null = tự chọn: khiên khi đỡ, ngực khi trúng.</param>
    public HitResult ReceiveAttack(Transform attacker, Vector3? point)
    {
        if (IsDead) return HitResult.Dodged;   // đã chết: không tính đòn nữa
        HitResult result;

        // Kẻ địch có ở phía trước mặt không? Đỡ/parry chỉ có tác dụng với đòn từ phía trước.
        Vector3 toAttacker = attacker.position - transform.position;
        toAttacker.y = 0;
        bool fromFront = Vector3.Angle(transform.forward, toAttacker) <= guardAngle * 0.5f;

        if (IsInvincible())
        {
            result = HitResult.Dodged;
        }
        else if (IsParryWindowOpen && fromFront)
        {
            // Giơ khiên đúng lúc -> parry
            result = HitResult.Parried;
            PlayUpper("Parry", 0.05f);
            parryAnimTimer = ParryAnimLength;
        }
        else if (State == CombatState.Guarding && fromFront)
        {
            // Giơ khiên sớm quá (cửa sổ parry đã đóng) -> chỉ đỡ thường
            result = HitResult.Blocked;
            PlayUpper("BlockHit", 0.05f);
        }
        else
        {
            result = HitResult.Hit;
            // Đang choáng (vỡ thế) thì vẫn ăn đòn nhưng không bị "khựng" đè lên trạng thái choáng
            if (State != CombatState.Stunned) EnterState(CombatState.HitStun);
        }

        // Cảm giác đánh: tia lửa trên khiên khi đỡ/parry, máu khi trúng
        if (result == HitResult.Parried || result == HitResult.Blocked)
        {
            Vector3 at = shieldJoint != null ? shieldJoint.position : transform.position + Vector3.up * 1.3f;
            HitFeedback.Play(result == HitResult.Parried ? HitFeedback.Kind.Parry : HitFeedback.Kind.Block, at, transform, attacker);
        }
        else if (result == HitResult.Hit)
        {
            Vector3 at = point ?? (chestBone != null ? chestBone.position : transform.position + Vector3.up * 1.3f);
            HitFeedback.Play(HitFeedback.Kind.Hit, at, transform, attacker);
        }

        if (result != HitResult.Dodged) Noise.Emit(transform.position, combatNoise);   // tiếng kiếm va chạm

        Debug.Log("[Combat] " + result);
        OnAttackResolved?.Invoke(result);
        return result;
    }

    // ===================== HÀM PHỤ =====================

    void SetMovement(bool locked, float maxSpeed)
    {
        movement.movementLocked = locked;
        movement.maxSpeedOverride = maxSpeed;
    }

    // CrossFadeInFixedTime: chuyển mượt sang animation khác trong 'fade' giây
    void PlayUpper(string state, float fade = 0.1f)
    {
        if (animator) animator.CrossFadeInFixedTime(state, fade, UpperLayer, 0f);
    }

    void PlayBase(string state, float fade = 0.1f)
    {
        if (animator) animator.CrossFadeInFixedTime(state, fade, BaseLayer, 0f);
    }
}
