using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

/// <summary>
/// Kẻ địch (Rake, Maria): đuổi theo người chơi, áp sát và chém. Bị parry / chém trúng thì khựng lại (stagger),
/// vỡ thế thì choáng, hết máu thì chết.
///
/// AI di chuyển (khi bật aiEnabled, cần NavMeshAgent + NavMesh đã bake):
///   Ở nhà, chưa thấy ai  -> đứng thư thái (CalmIdle)
///   Người chơi vào tầm phát hiện -> CHẠY tới (Run)
///   Tới gần (engageRange) -> ĐI chậm áp sát, thủ thế (Walk / Idle), vào tầm đánh thì chém
///   Người chơi chạy quá xa / chết -> ĐI về chỗ cũ (Walk)
/// Tắt aiEnabled = hình nộm đứng yên như cũ (chỉ xoay theo người chơi và chém khi ở gần).
///
/// ": IHittable" = cam kết có hàm TakeHit, nhờ vậy kiếm của người chơi chém được nó.
/// </summary>
// Chạy LateUpdate TRƯỚC SwordHitbox: phải dời thân quái xong rồi hitbox mới đo vị trí vũ khí
[DefaultExecutionOrder(-50)]
// "partial" = class này được viết ở nhiều file: phần gọi đồng đội + đánh hội đồng nằm ở TrainingDummy.Group.cs
public partial class TrainingDummy : MonoBehaviour, IHittable
{
    /// <summary>Bị chém trúng (kiếm của người chơi gọi). Đang chém dở cũng bị ngắt.</summary>
    public HitResult TakeHit(HitInfo info)
    {
        if (IsPuppet) return PuppetTakeHit(info);   // máy khách: báo Host tính đòn (TrainingDummy.Net.cs)
        if (state == DummyState.Dead) return HitResult.Dodged;   // đã chết: không tính gì nữa
        if (IsAsleep) SetAsleep(false);                           // bị đánh thì thức dậy ngay
        hitsTaken++;
        NoteHitFrom(info.attacker);   // nhiều người chơi: ai chém mình (có thể đổi mục tiêu, xem TrainingDummy.Targets.cs)
        // Đang choáng (vỡ thế) thì vẫn ăn đòn nhưng không bị "khựng" đè lên animation choáng.
        // Còn lại: khựng theo xác suất hitStaggerChance; không khựng thì vẫn đánh tiếp nhưng biết bị ai đánh.
        if (state != DummyState.Stunned)
        {
            if (UnityEngine.Random.value < hitStaggerChance) Stagger();
            else
            {
                if (!aggro && target != null) Alert();
                if (target != null) { lastSeenPosition = target.transform.position; lastSeenTime = Time.time; }
            }
        }
        if (WorldSync.Instance != null) WorldSync.Instance.OnEnemyHit(this, info);   // có khách: cho họ thấy tia máu / tiếng chém
        return HitResult.Hit;   // hình nộm không biết đỡ/né
    }

    [Tooltip("Xác suất bị khựng khi trúng đòn (0..1). Quái thường 0.6, boss 0 = chém không làm khựng (vẫn khựng khi bị gạt đòn).")]
    [Range(0f, 1f)] public float hitStaggerChance = 0.6f;

    /// <summary>Thanh posture (có thể null nếu chưa gắn component Posture).</summary>
    public Posture PostureBar { get; private set; }

    /// <summary>Đã chết chưa.</summary>
    public bool IsDead => state == DummyState.Dead;
    /// <summary>Đang vỡ thế và còn sống -> người chơi kết liễu được.</summary>
    public bool CanBeDeathblowed => state == DummyState.Stunned;

    /// <summary>
    /// Ám sát được không: quái đang rảnh (không đánh, không choáng), CHƯA phát hiện người chơi
    /// và frame này KHÔNG nhìn thấy người chơi (người chơi ở sau lưng / ngoài hình nón nhìn).
    /// </summary>
    public bool CanBeStealthKilled => state == DummyState.Idle && !aggro && !seesPlayer;

    /// <summary>Bị người chơi tóm để ám sát: đứng khựng, không phản kháng. Quá duration giây mà chưa chết
    /// (người chơi bị ngắt giữa chừng) thì giật mình và truy đuổi.</summary>
    public void GrabForStealthKill(float duration)
    {
        if (IsDead) return;
        if (IsPuppet) { PuppetGrab(duration); return; }   // máy khách: xin Host tóm (TrainingDummy.Net.cs)
        if (IsAsleep) SetAsleep(false);
        StopMoving();
        SetWeapons(false);
        locoState = "";
        state = DummyState.Grabbed;
        timer = 0f;
        grabDuration = duration;
        animator.CrossFadeInFixedTime("Stagger", 0.05f, 0, 0f);
    }
    float grabDuration;

    /// <summary>Mức nghi ngờ: 0 = không biết gì, 1 = phát hiện (truy đuổi). HUD dùng để vẽ dấu ? / !</summary>
    public float Suspicion { get; private set; }
    /// <summary>Đã phát hiện người chơi, đang truy đuổi.</summary>
    public bool IsAlerted => aggro;
    /// <summary>Thời điểm vừa phát hiện người chơi (để HUD nháy dấu ! một lúc).</summary>
    public float AlertedAt { get; private set; } = -999f;

    [Header("Boss chết hẳn")]
    [Tooltip("Mã riêng (vd L1_BossSoi). Có mã = giết rồi thì KHÔNG bao giờ sống lại (nghỉ tượng / hồi sinh), lưu vào file thế giới ở lần chạm tượng kế tiếp. Để trống = quái thường.")]
    public string persistentId = "";
    /// <summary>Đã bị giết hẳn (có persistentId và thế giới ghi là đã chết).</summary>
    public bool IsDefeatedForever => !string.IsNullOrEmpty(persistentId) && WorldState.IsBossDefeated(persistentId);

    [Header("Sát thương")]
    [Tooltip("Mỗi đòn trúng người chơi trừ bao nhiêu máu")]
    public float attackDamage = 10f;

    [Header("Chết")]
    [Tooltip("Chết xong bao lâu thì biến mất (giây)")]
    public float despawnDelay = 4f;

    /// <summary>Bị kết liễu: quái thường chết ngay. (Boss ghi đè: chỉ mất một lượng máu, xem BossEnemy.cs)</summary>
    public virtual void Deathblow()
    {
        if (IsDead || IsPuppet) return;
        var hp = GetComponent<Health>();
        if (hp == null) { Die(); return; }
        hp.Kill();
    }

    // ----- "Móc" cho lớp con (BossEnemy) ghi đè. Quái thường: không làm gì. -----
    /// <summary>Sắp chết: trả về true = chặn cái chết (vd boss sang giai đoạn 2).</summary>
    protected virtual bool InterceptDeath() => false;
    /// <summary>Quái được đưa về nhà (nghỉ tượng / người chơi chết).</summary>
    protected virtual void OnResetToHome() { }
    /// <summary>Đòn gầm vừa có hiệu lực.</summary>
    protected virtual void OnRoar() { }
    /// <summary>Một đòn / chuỗi đòn vừa đánh xong trọn vẹn.</summary>
    protected virtual void OnAttackFinished() { }
    /// <summary>Mỗi frame ở trạng thái Idle (đã có NavMesh). Trả về true = lớp con tự lo frame này, bỏ qua AI thường.</summary>
    protected virtual bool UpdateIdleOverride() => false;
    /// <summary>Hủy mọi kế hoạch tấn công đang dở (khựng, choáng, chết, reset, động tác đặc biệt).</summary>
    protected virtual void CancelAttackPlans() => CancelCombo();
    /// <summary>true = luôn giữ một lượt đánh riêng khi đánh hội đồng, không bị con khác giành (boss).</summary>
    protected virtual bool HasOwnAttackSlot => false;

    // Hết máu -> chết: tắt đòn đánh, tắt va chạm (người chơi đi xuyên qua được), phát animation chết, rồi biến mất.
    // "Biến mất" = ẩn đi (không xóa hẳn), để nghỉ ở tượng Phật / người chơi chết thì hồi sinh lại được.
    [Header("Rơi đồ (để test)")]
    [Tooltip("Xác suất rơi 1 món ngẫu nhiên khi chết (0..1). Món được chọn ngẫu nhiên trong Assets/Resources/Items, trừ vật phẩm chính.")]
    [Range(0f, 1f)] public float dropChance = 0.7f;

    // Chết thì có thể rơi 1 item ngẫu nhiên tại chỗ (nhặt bằng G / RT như item thường)
    void DropLoot()
    {
        if (UnityEngine.Random.value > dropChance) return;
        var pool = new System.Collections.Generic.List<ItemData>();
        foreach (var it in ItemDatabase.All) if (it.category != ItemCategory.KeyItem) pool.Add(it);
        if (pool.Count == 0) return;
        var item = pool[UnityEngine.Random.Range(0, pool.Count)];
        Vector2 r = UnityEngine.Random.insideUnitCircle * 0.6f;   // rơi lệch chút cho khỏi nằm ngay giữa xác
        ItemPickup.DropLoot(item, transform.position + new Vector3(r.x, 0f, r.y));
    }

    void Die()
    {
        if (state == DummyState.Dead || IsPuppet) return;
        // Boss nhiều giai đoạn: "chết" lần đầu thì sang giai đoạn mới thay vì chết (xem BossEnemy.cs)
        if (InterceptDeath()) return;
        CancelAttackPlans();
        DropLoot();
        SetWeapons(false);
        StopMoving();
        if (agent != null) agent.enabled = false;
        state = DummyState.Dead;
        foreach (var c in GetComponents<Collider>()) c.enabled = false;
        if (!string.IsNullOrEmpty(persistentId)) WorldState.RaiseFlag(WorldState.FlagBoss, persistentId);   // boss: chết hẳn
        animator.CrossFadeInFixedTime("Die", 0.1f, 0, 0f);
        Invoke(nameof(Despawn), despawnDelay);
    }

    void Despawn() => gameObject.SetActive(false);

    /// <summary>Hồi sinh MỌI con quái (kể cả con đã chết và bị ẩn) về chỗ cũ, quên hết chuyện đã xảy ra.</summary>
    public static void ResetAll()
    {
        if (NetworkSession.IsGuest) return;   // quái là của Host: chỉ Host mới cho quái sống lại
        ItemPickup.ClearLoot();   // quái sống lại thì đồ chúng rơi lần trước biến mất
        foreach (var e in FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include))
            e.ResetToHome();
    }

    /// <summary>Đưa con quái này về đúng như lúc bắt đầu màn chơi: đứng ở nhà, đầy máu, chưa biết gì về người chơi.</summary>
    public void ResetToHome()
    {
        if (IsPuppet) return;
        CancelInvoke(nameof(Despawn));
        CancelAttackPlans();
        // Quái được boss gọi ra (Watcher...) không có "nhà": quái sống lại = biến mất luôn
        if (isSummon) { Destroy(gameObject); return; }
        // Boss đã giết hẳn: không sống lại, ẩn luôn (kể cả xác đang nằm)
        if (IsDefeatedForever) { OnResetToHome(); gameObject.SetActive(false); return; }
        OnResetToHome();
        if (!gameObject.activeSelf) gameObject.SetActive(true);

        // Máu, posture, va chạm
        var hp = GetComponent<Health>();
        if (hp != null) hp.ResetHealth();
        if (PostureBar != null) PostureBar.ResetPosture();
        foreach (var c in GetComponents<Collider>()) c.enabled = true;

        // Về nhà
        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh) { agent.Warp(homePosition); agent.ResetPath(); }
            else transform.position = homePosition;
        }
        else transform.position = homePosition;
        transform.rotation = homeRotation;

        // Quên hết: không truy đuổi, không nghi ngờ, không gọi đồng đội, không giao chiến
        state = DummyState.Idle;
        timer = maxInterval;
        aggro = false;
        seesPlayer = false;
        Suspicion = 0f;
        AlertedAt = -999f;
        lastSeenTime = -999f;
        lastStimulusTime = -999f;
        hasInvestigatePoint = goingToInvestigate = investigatePathSet = investigateArrived = false;
        investigateRun = false;
        hasPatrolPoint = false;
        patrolWait = 0f;
        tempHomeUntil = -999f;
        ResetUnreachable();
        inBattle = false;
        hasAttackToken = false;
        slotReady = false;
        relayAt = -1f;
        heardCallId = -1;

        // Đòn đánh, animation
        SetWeapons(false);
        activeWindow = -1;
        hitChecked = false;
        attackMotionStarted = false;
        if (IsAsleep) SetAsleep(false);
        locoState = "";
        animator.Rebind();      // về tư thế ban đầu (không còn nằm ở tư thế chết)
        animator.Update(0f);
    }

    /// <summary>Số lần bị chém trúng (để test)</summary>
    public int hitsTaken;

    /// <summary>Thông tin một đòn chém.</summary>
    [Serializable]
    public class AttackMove
    {
        public string stateName;   // Tên state trong Animator Controller
        public float hitTime;      // Giây thứ mấy của animation thì kiếm chém trúng (dùng khi không khai báo hitWindows)
        public float length;       // Độ dài animation (giây)
        [Tooltip("Các cú chém trong đòn này: x = bắt đầu, y = kết thúc (giây). Mỗi cú có danh sách trúng đòn riêng, " +
                 "nên đòn nhiều cú (ví dụ vuốt tay phải rồi tay trái) trúng được nhiều lần. " +
                 "Để trống = 1 cú quanh hitTime (hitTime - Hit Window Before .. hitTime + Hit Window After).")]
        public Vector2[] hitWindows;
        [Tooltip("Tầm với của đòn này (m, tính từ tâm quái, đã gồm quãng lao tới). 0 = dùng Attack Range. Dùng cho chuỗi đòn.")]
        public float reach;
        [Tooltip("Đòn GẦM: không dùng hitbox; tới Hit Time thì người chơi trong Roar Radius bị vỡ thế (né đúng lúc để tránh), có khói bụi.")]
        public bool roar;
        public float roarRadius = 6f;
    }

    [Tooltip("Hiệu ứng khói bụi khi gầm (đòn gầm + skill tru của boss)")]
    public GameObject roarEffect;
    [Tooltip("Hiệu ứng lóe sáng đỏ báo trước đòn KHÔNG ĐỠ ĐƯỢC (đòn gầm)")]
    public GameObject unblockableWarning;
    [Tooltip("Lóe sáng trước lúc đòn có hiệu lực bao lâu (giây)")]
    public float unblockableWarnLead = 0.7f;
    [Tooltip("Chỗ lóe sáng (thường là đầu). Để trống = tự tìm xương 'Bip01 Head', không có thì dùng mắt.")]
    public Transform warningPoint;

    bool warnedThisMove;

    /// <summary>Lóe sáng đỏ trên đầu: báo đòn sắp tới không đỡ / gạt được, phải né.</summary>
    public void ShowUnblockableWarning()
    {
        if (unblockableWarning == null) return;
        if (warningPoint == null)
            foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == "Bip01 Head") { warningPoint = t; break; }
        Transform at = warningPoint != null ? warningPoint : (eye != null ? eye : transform);
        // Gắn vào đầu để chớp sáng đi theo đầu khi con quái cử động
        // (đặt hơi trước mặt + cao lên để không bị chính cái đầu che mất)
        Instantiate(unblockableWarning, at.position + transform.forward * 0.9f + Vector3.up * 0.6f, Quaternion.identity, at);
        if (!IsPuppet && WorldSync.Instance != null) WorldSync.Instance.OnWarning(this);   // khách cũng thấy chớp đỏ
    }

    [Header("Bật/tắt")]
    [Tooltip("Tắt = Maria đứng yên không tấn công (vẫn quay mặt theo người chơi, vẫn bị chém được). Phím T để đổi nhanh khi đang chơi.")]
    public bool attacksEnabled = true;

    [Header("Mục tiêu")]
    public PlayerCombat target;

    [Header("Đòn đánh")]
    // Thời điểm chém trúng được đo bằng cách tìm lúc tay cầm kiếm di chuyển nhanh nhất.
    public AttackMove[] attacks =
    {
        new AttackMove { stateName = "Attack1", hitTime = 0.55f, length = 1.27f },
        new AttackMove { stateName = "Attack2", hitTime = 0.75f, length = 1.80f },
        new AttackMove { stateName = "Attack3", hitTime = 0.45f, length = 1.20f },
    };
    [Tooltip("Tầm chém (mét)")]
    public float attackRange = 3f;
    [Tooltip("Thời gian nghỉ ngẫu nhiên giữa 2 đòn (giây)")]
    public float minInterval = 1.0f;
    public float maxInterval = 2.5f;
    [Tooltip("Bị parry thì khựng bao lâu (giây)")]
    public float staggerDuration = 0.9f;
    public float turnSpeed = 300f;

    [Header("Hitbox vũ khí")]
    [Tooltip("Các vùng sát thương trên vũ khí (kiếm, vuốt tay trái, vuốt tay phải...). " +
             "Để trống thì tự lấy mọi SwordHitbox trên object này. " +
             "Không có cái nào thì dùng cách cũ: kiểm tra khoảng cách + góc đúng lúc hitTime.")]
    public SwordHitbox[] weapons;
    [Tooltip("TẮT: mỗi vũ khí tính trúng riêng (vuốt trúng cả 2 tay = trúng 2 lần, gấp đôi sát thương). " +
             "BẬT: cả đòn chỉ tính trúng 1 lần dù nhiều vũ khí cùng chạm.")]
    public bool shareHitsBetweenWeapons = false;
    [Tooltip("Bật hitbox trước thời điểm chém trúng bao lâu (giây)")]
    public float hitWindowBefore = 0.12f;
    [Tooltip("Tắt hitbox sau thời điểm chém trúng bao lâu (giây)")]
    public float hitWindowAfter = 0.10f;

    [Header("AI di chuyển")]
    [Tooltip("Tắt = đứng yên một chỗ như hình nộm")]
    public bool aiEnabled = true;
    [Tooltip("Tầm nhìn xa (m): người chơi trong hình nón nhìn và không bị che thì bị phát hiện")]
    public float detectRange = 24f;
    [Tooltip("Người chơi chạy xa hơn khoảng này (m) thì bỏ cuộc ngay, đi về chỗ cũ")]
    public float loseRange = 30f;

    [Header("Đi tuần (khi chưa phát hiện người chơi)")]
    [Tooltip("Bật = đi tới các điểm ngẫu nhiên quanh nhà. Tắt = đứng yên ở nhà.")]
    public bool patrolEnabled = true;
    [Tooltip("Bán kính vùng đi tuần quanh chỗ đứng ban đầu (m)")]
    public float patrolRadius = 6f;
    [Tooltip("Tới mỗi điểm thì đứng nghỉ ngẫu nhiên trong khoảng này (giây)")]
    public float patrolWaitMin = 2f;
    public float patrolWaitMax = 5f;
    [Tooltip("Mất dấu người chơi thì lấy chỗ thấy lần cuối làm NHÀ TẠM, đi tuần lùng sục quanh đó trong bao lâu (giây) " +
             "rồi mới về đi tuần quanh nhà chính. 0 = về nhà chính ngay.")]
    public float tempHomeDuration = 30f;

    [Header("Mắt (tầm nhìn)")]
    [Tooltip("Góc của hình nón nhìn (độ). 110 = trước mặt ±55 độ. Ngoài góc này (sau lưng, hai bên) thì không thấy.")]
    [Range(10f, 360f)] public float viewAngle = 150f;
    [Tooltip("Người chơi đang NGỒI thì tầm nhìn chỉ còn (tầm nhìn x hệ số này). Đã phát hiện rồi thì không giảm nữa.")]
    [Range(0.1f, 1f)] public float crouchSightFactor = 0.6f;
    [Tooltip("Đang đuổi mà mất dấu (người chơi núp sau vật cản / ra khỏi tầm nhìn) quá bao lâu (giây) thì bỏ cuộc")]
    public float loseSightTime = 5f;
    [Tooltip("Vị trí mắt (đầu quái). Để trống thì tự tìm xương đầu.")]
    public Transform eye;
    [Tooltip("Những layer che tầm nhìn (tường, bục...). Mặc định: tất cả trừ Hurtbox.")]
    public LayerMask sightBlockers = ~0;
    [Tooltip("Vẽ hình nón nhìn trong cửa sổ Scene (xanh = chưa thấy ai, vàng = nghi ngờ, đỏ = đang truy đuổi)")]
    public bool drawSightGizmo = true;

    [Header("Thanh nghi ngờ (phát hiện từ từ)")]
    [Tooltip("Thấy người chơi ở gần (<= Near Distance): mất bao lâu (giây) để thanh đầy -> phát hiện")]
    public float detectTimeNear = 0.27f;
    [Tooltip("Thấy người chơi ở mép tầm nhìn: mất bao lâu (giây) để thanh đầy")]
    public float detectTimeFar = 1.67f;
    [Tooltip("Gần hơn khoảng này (m) thì thanh đầy nhanh nhất")]
    public float nearDistance = 3f;
    [Tooltip("Nghe thấy tiếng bước chân liên tục (không nhìn thấy): mất bao lâu (giây) để thanh đầy")]
    public float hearDetectTime = 1.2f;
    [Tooltip("Tiếng động bất chợt (tiếp đất, đánh nhau): thanh nghi ngờ nhảy lên ít nhất mức này")]
    [Range(0f, 1f)] public float noiseSuspicion = 0.6f;
    [Tooltip("Nghi ngờ từ mức này trở lên thì đi tới chỗ khả nghi để xem (thấp hơn thì chỉ đứng quay đầu nhìn)")]
    [Range(0f, 1f)] public float investigateThreshold = 0.5f;
    [Tooltip("Không thấy / nghe gì thêm trong bao lâu (giây) thì thanh nghi ngờ bắt đầu tụt")]
    public float suspicionDecayDelay = 2f;
    [Tooltip("Tốc độ tụt của thanh nghi ngờ (phần / giây). 0.12 = từ đầy tụt hết trong ~8 giây")]
    public float suspicionDecayRate = 0.12f;
    [Tooltip("Gần hơn khoảng này (m) thì thôi chạy, chuyển sang đi chậm áp sát")]
    public float engageRange = 4f;
    [Tooltip("Tốc độ đi / chạy (m/s). Nên khớp tốc độ bước chân trong animation để chân không bị trượt.")]
    public float walkSpeed = 1.7f;
    public float runSpeed = 5f;
    [Tooltip("Dừng áp sát khi cách người chơi bằng (tầm đánh x hệ số này)")]
    [Range(0.3f, 1f)] public float approachFactor = 0.8f;

    [Header("Tối ưu: ngủ khi ở xa")]
    [Tooltip("Người chơi ở xa hơn khoảng này (m) thì quái NGỦ: tắt animation, AI, tìm đường, tầm nhìn. Lại gần thì thức dậy.")]
    public float activeRange = 40f;
    [Tooltip("Vùng đệm (m): thức ở activeRange nhưng phải xa hơn activeRange + đệm mới ngủ lại (tránh bật/tắt liên tục ở mép)")]
    public float sleepMargin = 5f;
    [Tooltip("Bao lâu kiểm tra khoảng cách một lần (giây)")]
    public float sleepCheckInterval = 0.5f;

    /// <summary>Quái đang ngủ (tắt hoạt động vì ở xa người chơi).</summary>
    public bool IsAsleep { get; private set; }
    float nextSleepCheck;

    [Header("Di chuyển khi ra đòn")]
    [Tooltip("Bật = quái lao tới / lùi lại thật theo động tác tấn công (cả thân, va chạm, hurtbox đều đi theo). " +
             "Tắt = đứng tại chỗ, chỉ cơ thể trong animation nhoài ra.")]
    public bool moveDuringAttack = true;
    [Tooltip("Thu/phóng quãng di chuyển khi ra đòn (1 = đúng như animation)")]
    public float attackMoveScale = 1f;
    [Tooltip("Xương gốc của thân (chỉ dùng cho bộ xương Generic như Rake). Để trống thì tự tìm 'Bip01'.")]
    public Transform bodyRoot;

    enum DummyState { Idle, Attacking, Staggered, Stunned, Grabbed, Dead, Scripted }

    // Chuyển động thân trong lúc đánh (bộ xương Generic)
    bool attackMotionStarted;
    Vector3 attackBodyStart;        // vị trí thân (trong hệ tọa độ của quái) lúc bắt đầu đòn
    Vector3 attackBodyLastOffset;   // độ lệch đã chuyển thành di chuyển ở frame trước

    NavMeshAgent agent;
    // (protected = lớp con như BossEnemy dùng được, bên ngoài vẫn không thấy)
    protected bool aggro;                     // đang truy đuổi người chơi
    protected bool seesPlayer;                // frame này có thấy người chơi không
    protected Vector3 lastSeenPosition;       // chỗ thấy người chơi lần cuối
    protected float lastSeenTime = -999f;
    // Đi tuần
    bool hasPatrolPoint;
    Vector3 patrolPoint;
    float patrolWait;               // > 0 = đang đứng nghỉ ở điểm tuần
    Vector3 tempHome;               // nhà tạm = chỗ thấy người chơi lần cuối
    float tempHomeUntil = -999f;    // nhà tạm còn hiệu lực tới lúc nào
    // Nghi ngờ
    PlayerMovement targetMovement;  // để biết người chơi đang ngồi / gây ồn cỡ nào
    bool hasInvestigatePoint;       // có chỗ khả nghi cần xem không
    Vector3 investigatePoint;       // chỗ khả nghi (chỗ thấy bóng / nghe tiếng)
    float lastStimulusTime = -999f; // lần cuối thấy / nghe thấy gì đó
    bool goingToInvestigate;        // đã quyết định đi tới xem -> đi tới tận nơi (nghi ngờ không tụt trên đường đi)
    bool investigatePathSet;        // đã ra lệnh tìm đường tới chỗ khả nghi hiện tại chưa
    bool investigateArrived;        // đã tới xem chỗ khả nghi hiện tại rồi (đứng nhìn quanh, chờ nguôi)

    bool HasTempHome => Time.time < tempHomeUntil;
    /// <summary>Tâm vùng đi tuần: nhà tạm (nếu còn hiệu lực) hoặc nhà chính.</summary>
    Vector3 PatrolCenter => HasTempHome ? tempHome : homePosition;
    Vector3 homePosition;
    Quaternion homeRotation;
    string locoState = "";          // animation di chuyển đang phát (Idle / CalmIdle / Walk / Run)

    protected Animator animator;
    DummyState state = DummyState.Idle;
    protected float timer;  // Idle: đếm ngược tới đòn kế tiếp. Attacking/Staggered: thời gian đã trôi qua.
    AttackMove current;
    bool hitChecked;        // Đòn hiện tại đã kiểm tra trúng chưa (mỗi đòn chỉ trúng 1 lần)
    bool weaponsActive;     // các hitbox vũ khí đang bật
    int activeWindow = -1;  // đang ở cú chém thứ mấy của đòn (-1 = không)
    // Danh sách CHUNG cho cả đòn đánh: tay nào chạm trước thì tính, tay kia chạm sau bị bỏ qua
    // (mỗi SwordHitbox có danh sách riêng, nên cần thêm danh sách chung khi có nhiều vũ khí)
    readonly System.Collections.Generic.HashSet<IHittable> hitThisAttack = new System.Collections.Generic.HashSet<IHittable>();

    bool HasWeapons => weapons != null && weapons.Length > 0;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (target == null) target = FindAnyObjectByType<PlayerCombat>();
        if (target != null) targetMovement = target.GetComponent<PlayerMovement>();
        if (!HasWeapons) weapons = GetComponents<SwordHitbox>();
        foreach (var w in weapons) w.OnHit += HandleWeaponHit;
        timer = maxInterval;

        // Vỡ thế -> choáng; posture hồi đầy -> tỉnh lại
        PostureBar = GetComponent<Posture>();
        if (PostureBar != null)
        {
            PostureBar.OnBroken += EnterStun;
            PostureBar.OnRecovered += () => { if (state == DummyState.Stunned) BackToIdle(); };
        }
        var hp = GetComponent<Health>();
        if (hp != null) hp.OnDied += Die;

        if (bodyRoot == null && animator != null && !animator.isHuman)
            foreach (var t in GetComponentsInChildren<Transform>())
                if (t.name == "Bip01") { bodyRoot = t; break; }

        // Mắt = xương đầu (Humanoid: Head; Rake: "Bip01 Head")
        if (eye == null && animator != null)
        {
            if (animator.isHuman) eye = animator.GetBoneTransform(HumanBodyBones.Head);
            else foreach (var t in GetComponentsInChildren<Transform>()) if (t.name == "Bip01 Head") { eye = t; break; }
        }
        // Tầm nhìn không bị chặn bởi hurtbox (chỉ là vùng nhận sát thương, không phải vật cản)
        int hurt = LayerMask.NameToLayer("Hurtbox");
        if (hurt >= 0) sightBlockers &= ~(1 << hurt);

        homePosition = transform.position;
        homeRotation = transform.rotation;
        agent = GetComponent<NavMeshAgent>();
        if (agent != null)
        {
            agent.updateRotation = false;   // tự xoay bằng code (lúc áp sát thì nhìn người chơi, lúc chạy thì nhìn hướng chạy)
            agent.stoppingDistance = 0f;
            agent.autoBraking = true;
        }
    }

    // Bản build: NavMeshAgent của quái có thể bật TRƯỚC khi NavMeshSurface nạp NavMesh của scene
    // ("Failed to create agent because there is no valid NavMesh") -> quái đứng im cả game.
    // Tới Start thì mọi thứ đã bật xong: tắt / bật lại agent để nó bám vào NavMesh.
    void Start()
    {
        // Boss đã bị giết ở lần chơi trước (đã lưu): không xuất hiện. (Máy khách: Host sẽ báo hiện / ẩn qua mạng.)
        if (IsDefeatedForever && !IsPuppet) { gameObject.SetActive(false); return; }
        if (agent != null && agent.enabled && !agent.isOnNavMesh)
        {
            agent.enabled = false;
            agent.enabled = true;
        }
    }

    // Đăng ký nghe tiếng động bất chợt (và nhớ hủy khi bị xóa, vì Noise là kênh dùng chung tồn tại mãi)
    // Đồng thời vào / ra khỏi danh sách quái (để gọi đồng đội, chia lượt đánh)
    void OnEnable() { Noise.OnNoise += HearNoise; all.Add(this); }
    void OnDisable() { Noise.OnNoise -= HearNoise; all.Remove(this); hasAttackToken = false; inBattle = false; }

    // ===================== NGỦ KHI Ở XA (TỐI ƯU) =====================

    void UpdateSleep()
    {
        if (Time.time < nextSleepCheck) return;
        nextSleepCheck = Time.time + sleepCheckInterval;

        float dist = Vector3.Distance(transform.position, target.transform.position);
        if (IsAsleep)
        {
            if (dist <= activeRange) SetAsleep(false);
        }
        else if (dist > activeRange + sleepMargin && CanSleep())
        {
            SetAsleep(true);
        }
    }

    // Chỉ ngủ khi đang rảnh (không đuổi, không đánh, không choáng, chưa chết) và đã về tới nhà
    // (đang đi bộ về mà ngủ thì sẽ đứng đơ giữa đường)
    bool CanSleep()
    {
        if (state != DummyState.Idle || aggro || Suspicion > 0f) return false;
        if (!aiEnabled) return true;
        if (patrolEnabled) return patrolWait > 0f;   // đi tuần: chỉ ngủ lúc đang đứng nghỉ ở điểm tuần
        Vector3 toHome = homePosition - transform.position; toHome.y = 0f;
        return toHome.magnitude <= 0.5f;
    }

    void SetAsleep(bool asleep)
    {
        IsAsleep = asleep;
        if (asleep)
        {
            StopMoving();
            SetWeapons(false);
        }
        else
        {
            locoState = "";   // thức dậy: chọn lại animation đứng/đi cho đúng
        }
        // Tắt Animator = không tính animation nữa (phần tốn nhất). Tư thế đứng yên ở frame cuối.
        if (animator) animator.enabled = !asleep;
    }

    // ===================== DI CHUYỂN KHI RA ĐÒN =====================

    void MoveBy(Vector3 delta)
    {
        if (IsPuppet) return;   // con rối: vị trí lấy từ Host, chỉ giữ thân đúng chỗ (PinBody)
        delta.y = 0f;
        if (agent != null && agent.enabled && agent.isOnNavMesh) agent.Move(delta);   // không lao xuyên tường / rơi khỏi bục
        else transform.position += delta;
    }

    // Humanoid (Maria): Unity tự tính chuyển động gốc của animation -> chỉ áp dụng khi đang ra đòn.
    // (Có hàm này thì Unity không tự di chuyển nữa; lúc đi/chạy AI đã tự di chuyển bằng NavMesh.)
    void OnAnimatorMove()
    {
        if (animator == null || !animator.isHuman) return;
        if (state == DummyState.Attacking && moveDuringAttack)
            MoveBy(animator.deltaPosition * attackMoveScale);
    }

    // Generic (Rake): bộ xương không trích được root motion chuẩn, nên tự làm:
    // đo xem thân (Bip01) nhoài đi bao xa so với lúc bắt đầu đòn, chuyển phần chênh lệch đó thành
    // di chuyển của cả con quái, rồi kéo thân về đúng chỗ -> thân và va chạm luôn đi cùng nhau.
    void LateUpdate()
    {
        if (!moveDuringAttack || bodyRoot == null || animator.isHuman) { attackMotionStarted = false; return; }

        // Ra đòn hoặc làm động tác đặc biệt (boss tru...) thì cả con quái đi theo thân
        bool moving = state == DummyState.Attacking || state == DummyState.Scripted;
        Vector3 local = transform.InverseTransformPoint(bodyRoot.position);

        if (!moving)
        {
            // Vừa ra đòn xong, animation đang hòa dần sang tư thế đứng: tư thế cuối đòn có thân nhoài tới trước,
            // thả ra lúc này thì thân trượt ngược về -> trông như nhảy lùi. Giữ thân tại chỗ tới khi hòa xong.
            if (attackMotionStarted && animator.IsInTransition(0)) { PinBody(local); return; }
            attackMotionStarted = false;
            return;
        }

        if (!attackMotionStarted)
        {
            attackMotionStarted = true;
            rebaseBody = false;
            attackBodyStart = local;
            attackBodyLastOffset = Vector3.zero;
        }
        else if (rebaseBody)
        {
            // Đòn nối tiếp trong chuỗi: lúc hòa từ cuối đòn trước sang đầu đòn sau, thân "trượt" giả -> không tính.
            // Hòa xong thì đo tiếp từ vị trí hiện tại.
            if (animator.IsInTransition(0)) { PinBody(local); return; }
            rebaseBody = false;
            attackBodyLastOffset = new Vector3(local.x - attackBodyStart.x, 0f, local.z - attackBodyStart.z);
        }
        Vector3 offset = new Vector3(local.x - attackBodyStart.x, 0f, local.z - attackBodyStart.z);
        Vector3 step = offset - attackBodyLastOffset;
        attackBodyLastOffset = offset;
        MoveBy(transform.TransformVector(step) * attackMoveScale);

        PinBody(local);
    }

    bool rebaseBody;   // đòn mới trong chuỗi vừa bắt đầu: chờ hòa animation xong rồi mới đo tiếp quãng lao tới

    // Kéo thân về chỗ cũ (theo chiều ngang) trong hệ tọa độ MỚI của quái, giữ nguyên độ cao động tác
    void PinBody(Vector3 local)
    {
        bodyRoot.position = transform.TransformPoint(new Vector3(attackBodyStart.x, local.y, attackBodyStart.z));
    }

    // ===================== AI DI CHUYỂN =====================

    protected bool AgentReady =>aiEnabled && agent != null && agent.enabled && agent.isOnNavMesh;

    protected void StopMoving()
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    protected void MoveTo(Vector3 destination, float speed)
    {
        agent.speed = speed;
        agent.isStopped = false;
        // KHÔNG gọi SetDestination mỗi frame: đích nằm ở chỗ không tới được (mái nhà có NavMesh riêng) thì
        // tính đường mất vài frame, gọi lại liên tục sẽ tính lại từ đầu mãi không xong -> quái đứng im.
        if (agent.pathPending) return;   // đang tính dở thì chờ
        if (!agent.hasPath || (agent.destination - destination).sqrMagnitude > 0.09f)
            agent.SetDestination(destination);
    }

    // Đổi animation di chuyển (chỉ khi khác cái đang phát, để không bị phát lại từ đầu mỗi frame)
    protected void SetLoco(string stateName)
    {
        if (locoState == stateName) return;
        locoState = stateName;
        animator.CrossFadeInFixedTime(stateName, 0.25f, 0, 0f);
    }

    // Xoay mặt về hướng đang đi (theo hướng NavMesh muốn đi, đã tính đường vòng qua vật cản)
    void FaceMoveDirection()
    {
        Vector3 v = agent.desiredVelocity; v.y = 0f;
        if (v.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(v), turnSpeed * Time.deltaTime);
    }

    // ===================== MẮT =====================

    Vector3 EyePosition => eye != null ? eye.position : transform.position + Vector3.up * 1.6f;

    // Điểm quái nhìn vào trên người chơi: ngực (khi ngồi thì ngực thấp hơn)
    Vector3 PlayerAimPoint => target.transform.position + Vector3.up * (PlayerCrouching ? 0.8f : 1.3f);
    bool PlayerCrouching => targetMovement != null && targetMovement.IsCrouching;

    /// <summary>
    /// Tầm nhìn hiện tại: chưa phát hiện mà người chơi đang ngồi thì ngắn lại (khó thấy).
    /// Đã phát hiện (đang truy đuổi) thì ngồi cũng không trốn được.
    /// </summary>
    float CurrentSightRange => (!aggro && PlayerCrouching) ? detectRange * crouchSightFactor : detectRange;

    /// <summary>
    /// Có thấy người chơi không (tính đủ 3 chiều, có cả chiều cao):
    ///   khoảng cách thật từ mắt tới người chơi &lt;= tầm nhìn
    ///   + nằm trong HÌNH NÓN 3D trước mặt (lệch trái/phải/trên/dưới không quá nửa góc nhìn)
    ///   + tia nhìn từ mắt tới người chơi không bị vật cản che
    /// (Sau lưng thì không thấy, chỉ có thể NGHE thấy, xem CanHearPlayer.)
    /// </summary>
    protected bool CanSeePlayer()
    {
        if (target.IsDead) return false;
        if (SmokeCloud.Covers(target.transform.position)) return false;   // người chơi đứng trong khói (bom khói)
        Vector3 from = EyePosition;
        Vector3 toPlayer = PlayerAimPoint - from;   // vector 3D từ mắt tới người chơi
        float dist3D = toPlayer.magnitude;           // = Vector3.Distance(from, PlayerAimPoint)

        if (dist3D > CurrentSightRange) return false;

        // Hình nón 3D: trục nón là hướng mặt của quái (nằm ngang).
        // Vector3.Angle đo góc thật trong không gian 3 chiều -> đứng cao sát trên đầu thì góc lớn -> ngoài nón.
        if (Vector3.Angle(transform.forward, toPlayer) > viewAngle * 0.5f) return false;

        // Tia nhìn: chạm vật gì trước khi tới người chơi thì bị che
        if (Physics.Raycast(from, toPlayer / dist3D, out RaycastHit hit, dist3D, sightBlockers, QueryTriggerInteraction.Ignore))
            // Chạm chính người chơi = thấy. Chạm thân con quái khác cũng coi như thấy
            // (đồng đội đứng chắn không làm mất dấu, nếu không cả bầy vây quanh sẽ liên tục tưởng mất dấu nhau).
            return hit.transform.IsChildOf(target.transform) || hit.collider.GetComponentInParent<TrainingDummy>() != null;
        return true;
    }

    /// <summary>
    /// Có nghe thấy tiếng bước chân của người chơi không: đứng trong bán kính tiếng động người chơi đang gây ra
    /// (chạy 5m, đi 2.5m, đứng yên 1.2m, NGỒI = 0 tức không bao giờ nghe thấy). Nghe xuyên tường, mọi hướng.
    /// </summary>
    protected bool CanHearPlayer()
    {
        if (target.IsDead || targetMovement == null) return false;
        if (SmokeCloud.Covers(target.transform.position)) return false;   // khói che cả tiếng bước chân
        float noise = targetMovement.NoiseRadius;
        return noise > 0f && Vector3.Distance(transform.position, target.transform.position) <= noise;
    }

    // ===================== NGHI NGỜ =====================

    // Có gì đó khả nghi ở vị trí 'at' (thấy bóng / nghe tiếng)
    void NoticeSomething(Vector3 at)
    {
        // Chỗ khả nghi mới (cách chỗ cũ hơn 0.5m) -> phải tìm đường mới, và chưa tới xem
        if (!hasInvestigatePoint || (at - investigatePoint).sqrMagnitude > 0.25f) { investigatePathSet = false; investigateArrived = false; }
        investigatePoint = at;
        hasInvestigatePoint = true;
        lastStimulusTime = Time.time;
        hasPatrolPoint = false;   // bỏ dở việc đi tuần
        patrolWait = 0f;
    }

    // Thanh nghi ngờ đầy -> PHÁT HIỆN: bắt đầu truy đuổi
    void Alert()
    {
        aggro = true;
        Suspicion = 1f;
        AlertedAt = Time.time;
        hasInvestigatePoint = false;
        goingToInvestigate = false;
        hasPatrolPoint = false;
        patrolWait = 0f;
        investigateRun = false;
        slotReady = false;                     // chọn lại chỗ đứng quanh người chơi
        inBattle = false;                      // mới phát hiện: truy đuổi trước, tới gần mới giao chiến
        searchOffset = RandomSpread() * 0.5f;  // mất dấu thì mỗi con lùng sục lệch đi một chút, không dồn 1 chỗ
        if (target != null) { lastSeenPosition = target.transform.position; lastSeenTime = Time.time; }
    }

    /// <summary>
    /// Bắt quái phát hiện người chơi ngay lập tức (không cần thấy / nghe), ví dụ người chơi bước vào phòng boss.
    /// Đã chết / đã đang truy đuổi thì bỏ qua.
    /// who = người chơi gây ra (vd người bước vào phòng boss) -> nhắm người đó; null = giữ mục tiêu hiện tại.
    /// </summary>
    public void ForceAlert(PlayerCombat who = null)
    {
        if (state == DummyState.Dead || aggro || IsPuppet) return;
        if (who != null) SetTarget(who);
        if (target == null) return;
        Alert();
    }

    // Mỗi frame khi CHƯA phát hiện: thấy / nghe thì thanh tăng, không thì (sau một lúc) tụt dần
    void UpdateSuspicion()
    {
        if (seesPlayer)
        {
            // Càng gần càng phát hiện nhanh: gần (<= nearDistance) mất detectTimeNear giây, ở mép tầm nhìn mất detectTimeFar giây
            float d = Vector3.Distance(EyePosition, PlayerAimPoint);
            float t = Mathf.Lerp(detectTimeNear, detectTimeFar, Mathf.InverseLerp(nearDistance, CurrentSightRange, d));
            Suspicion += Time.deltaTime / Mathf.Max(0.05f, t);
            NoticeSomething(target.transform.position);
        }
        else if (CanHearPlayer())
        {
            Suspicion += Time.deltaTime / Mathf.Max(0.05f, hearDetectTime);
            NoticeSomething(target.transform.position);
        }
        else if (!goingToInvestigate && Time.time - lastStimulusTime > suspicionDecayDelay)
        {
            // Không thấy / nghe gì thêm (và không đang trên đường đi xem) -> nguôi dần
            Suspicion -= suspicionDecayRate * Time.deltaTime;
        }

        Suspicion = Mathf.Clamp01(Suspicion);
        if (Suspicion >= 1f) Alert();
        else if (Suspicion <= 0f) { hasInvestigatePoint = false; goingToInvestigate = false; investigateRun = false; }   // hết nghi -> quay lại đi tuần
    }

    // Tiếng động bất chợt (Noise.Emit) ở 'position', nghe được trong 'radius' mét
    void HearNoise(Vector3 position, float radius)
    {
        if (IsDead || IsAsleep || !aiEnabled || IsPuppet) return;
        if (Vector3.Distance(transform.position, position) > radius) return;

        if (aggro)
        {
            // Đang truy đuổi mà mất dấu: nghe tiếng ở đâu thì lao tới đó
            if (!seesPlayer) { lastSeenPosition = position; lastSeenTime = Time.time; }
            return;
        }
        // Chưa phát hiện: giật mình, nghi ngờ tăng vọt, quay sang chỗ phát ra tiếng
        Suspicion = Mathf.Max(Suspicion, noiseSuspicion);
        NoticeSomething(position);
    }

    // Đang nghi ngờ: nghi ít thì đứng quay đầu nhìn về chỗ khả nghi, nghi nhiều thì đi tới xem.
    // Tới nơi thì đứng nhìn quanh tới khi thanh nghi ngờ tụt hết.
    void Investigate()
    {
        Vector3 to = investigatePoint - transform.position; to.y = 0f;
        if (Suspicion >= investigateThreshold && !investigateArrived) goingToInvestigate = true;
        // Chỗ khả nghi không tới được (trên tường, mái nhà): NavMesh đưa tới điểm gần nhất rồi dừng -> coi như tới nơi
        // (chỉ xét khi đường đi hiện tại đúng là đường tới chỗ khả nghi, không phải đường đi tuần cũ còn sót)
        bool stuck = investigatePathSet && !agent.pathPending && (!agent.hasPath || agent.remainingDistance < 0.3f);
        if (goingToInvestigate && to.magnitude > 1.2f && !stuck)
        {
            // Được đồng đội gọi thì chạy tới, tự nghi ngờ thì đi bộ tới
            MoveTo(investigatePoint, investigateRun ? runSpeed : walkSpeed);
            investigatePathSet = true;
            SetLoco(investigateRun ? "Run" : "Walk");
            FaceMoveDirection();
            return;
        }

        // Tới nơi (hoặc nghi ít, chỉ đứng nhìn): từ giờ thanh nghi ngờ được phép tụt
        if (goingToInvestigate) { goingToInvestigate = false; investigateArrived = true; lastStimulusTime = Time.time; }
        investigateRun = false;
        StopMoving();
        SetLoco("Idle");   // tư thế thủ thế, cảnh giác
        if (to.magnitude > 1.2f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to.normalized), turnSpeed * 0.6f * Time.deltaTime);
        else
            transform.Rotate(0f, 45f * Time.deltaTime, 0f);   // tới nơi rồi mà không thấy ai -> nhìn quanh
    }

    /// <summary>Quyết định đi đâu / đứng đâu khi không đánh. Trả về true nếu được phép ra đòn.</summary>
    bool UpdateMovement()
    {
        float dist = DistanceToTarget();
        bool playerAlive = !target.IsDead;

        // Phát hiện / bỏ cuộc
        seesPlayer = CanSeePlayer();
        UpdateReachability();   // người chơi trên mái nhà / chỗ không tới được? (xem TrainingDummy.Unreachable.cs)
        // Chưa phát hiện: thấy / nghe thì thanh nghi ngờ tăng dần, đầy mới truy đuổi
        // (đã bỏ cuộc vì không tới được người chơi thì phớt lờ cho tới khi họ xuống đất)
        if (!aggro && !IgnoringUnreachablePlayer()) UpdateSuspicion();
        // Đang truy đuổi: thấy HOẶC nghe tiếng chân đều biết người chơi ở đâu
        if (aggro && (seesPlayer || CanHearPlayer())) { lastSeenPosition = target.transform.position; lastSeenTime = Time.time; }
        // Thấy người chơi thì gọi đồng đội; được gọi thì một lúc sau gọi tiếp những con bên cạnh
        UpdateCalls();
        if (aggro && (!playerAlive || dist > loseRange || Time.time - lastSeenTime > loseSightTime))
        {
            aggro = false;
            hasAttackToken = false;
            slotReady = false;
            inBattle = false;
            Suspicion = 0f;
            hasInvestigatePoint = false;
            hasPatrolPoint = false;
            patrolWait = 0f;
            // Mất dấu lúc người chơi đang ở chỗ không tới được (trên mái) -> coi như bỏ cuộc: về nhà, phớt lờ người chơi
            if (playerAlive && playerUnreachable)
            {
                tempHomeUntil = -999f;
                ignoreUnreachable = true;
                unreachableTimer = 0f;
            }
            // Mất dấu (người chơi còn sống) -> lùng sục quanh chỗ thấy lần cuối một lúc rồi mới về nhà chính
            else if (playerAlive && tempHomeDuration > 0f)
            {
                tempHome = lastSeenPosition;
                tempHomeUntil = Time.time + tempHomeDuration;
            }
            else tempHomeUntil = -999f;
        }
        // Nhà tạm hết hạn -> bỏ điểm tuần hiện tại để chọn điểm mới quanh nhà chính
        if (!aggro && tempHomeUntil > 0f && !HasTempHome) { tempHomeUntil = -999f; hasPatrolPoint = false; }

        // Người chơi ở chỗ không tới được (mái nhà...): đứng dưới ngước nhìn, một lúc thì bỏ cuộc
        if (aggro && playerAlive && HandleUnreachable()) return false;

        // Đang truy đuổi nhưng mất dấu -> chạy tới chỗ thấy lần cuối, tới nơi thì đứng thủ thế nhìn quanh
        // (Con đang chờ trên vòng thì lỡ mất dấu một chút vẫn giữ vòng, không lao vào - xem nhánh aggro bên dưới)
        bool holdingRing = crowdControl && inBattle && !hasAttackToken && slotReady;
        if (aggro && !seesPlayer && !holdingRing)
        {
            Vector3 searchPoint = lastSeenPosition + searchOffset;   // mỗi con lệch một chút, không dồn vào 1 điểm
            Vector3 toLast = searchPoint - transform.position; toLast.y = 0f;
            if (toLast.magnitude > 0.8f)
            {
                MoveTo(searchPoint, runSpeed);
                SetLoco("Run");
                FaceMoveDirection();
            }
            else
            {
                StopMoving();
                SetLoco("Idle");
                transform.Rotate(0f, 60f * Time.deltaTime, 0f);   // xoay người tìm kiếm
            }
            return false;
        }

        if (aggro)
        {
            float stopAt = UsesCombos ? ComboApproachDistance() : attackRange * approachFactor;
            // Đánh hội đồng: chỉ vài con có "lượt" được lao vào đánh, các con khác đứng chờ trên các vòng
            // quanh người chơi (vòng trong ít con, vòng ngoài đông hơn), xem TrainingDummy.Group.cs.
            Vector3 approachPoint = target.transform.position;
            // Ở xa = TRUY ĐUỔI (chạy thẳng tới người chơi). Tới gần = GIAO CHIẾN (giữ chỗ đứng quanh người chơi).
            if (crowdControl) UpdateBattleState(dist);
            if (crowdControl && inBattle)
            {
                UpdateFormation();
                if (!hasAttackToken)
                {
                    HoldRing();    // đứng chờ trên vòng của mình
                    return true;   // vẫn chém được nếu người chơi tự lao tới sát (Update kiểm tra khoảng cách)
                }
                approachPoint += DirFromPlayer() * stopAt * 0.9f;   // áp sát từ phía mình đang đứng
            }
            if (dist > stopAt)
            {
                bool run = dist > engageRange;
                MoveTo(approachPoint, run ? runSpeed : walkSpeed);
                SetLoco(run ? "Run" : "Walk");
                // Chạy thì nhìn hướng chạy, áp sát thì nhìn thẳng vào người chơi (thủ thế)
                if (run) FaceMoveDirection(); else FaceTarget();
            }
            else
            {
                StopMoving();
                SetLoco("Idle");     // thủ thế chiến đấu
                FaceTarget();
            }
            return true;
        }

        // Đang nghi ngờ: quay nhìn / đi tới xem chỗ khả nghi
        if (hasInvestigatePoint && Suspicion > 0f) { Investigate(); return false; }

        // Không truy đuổi: đi tuần quanh nhà (hoặc đứng ở nhà nếu tắt đi tuần)
        if (patrolEnabled) Patrol();
        else StayHome();
        return false;
    }

    // Đứng yên ở nhà (về nhà trước nếu đang ở chỗ khác)
    void StayHome()
    {
        Vector3 toHome = homePosition - transform.position; toHome.y = 0f;
        if (toHome.magnitude > 0.5f)
        {
            MoveTo(homePosition, walkSpeed);
            SetLoco("Walk");
            FaceMoveDirection();
        }
        else
        {
            StopMoving();
            SetLoco("CalmIdle");
            transform.rotation = Quaternion.RotateTowards(transform.rotation, homeRotation, turnSpeed * 0.5f * Time.deltaTime);
        }
    }

    // Đi tuần: tới điểm ngẫu nhiên quanh nhà -> đứng nghỉ vài giây -> chọn điểm mới
    void Patrol()
    {
        // Đang đứng nghỉ ở điểm tuần
        if (patrolWait > 0f)
        {
            patrolWait -= Time.deltaTime;
            StopMoving();
            SetLoco("CalmIdle");
            return;
        }

        // Chưa có điểm đến -> chọn điểm mới (không chọn được thì đứng chờ 1 giây rồi thử lại)
        if (!hasPatrolPoint)
        {
            hasPatrolPoint = PickPatrolPoint(out patrolPoint);
            if (!hasPatrolPoint) { patrolWait = 1f; return; }
        }

        Vector3 to = patrolPoint - transform.position; to.y = 0f;
        if (to.magnitude > 0.5f)
        {
            MoveTo(patrolPoint, walkSpeed);
            SetLoco("Walk");
            FaceMoveDirection();
        }
        else
        {
            // Tới nơi -> nghỉ
            hasPatrolPoint = false;
            patrolWait = UnityEngine.Random.Range(patrolWaitMin, patrolWaitMax);
        }
    }

    // Chọn 1 điểm ngẫu nhiên trong vòng tròn quanh nhà, nằm trên NavMesh và có đường đi tới được
    bool PickPatrolPoint(out Vector3 point)
    {
        for (int i = 0; i < 8; i++)   // thử vài lần, phòng trường hợp rơi vào tường / chỗ không đi được
        {
            Vector2 r = UnityEngine.Random.insideUnitCircle * patrolRadius;
            Vector3 candidate = PatrolCenter + new Vector3(r.x, 0f, r.y);
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;
            // Điểm sau khi "bám" vào NavMesh vẫn phải nằm trong vòng tuần
            Vector3 fromCenter = hit.position - PatrolCenter; fromCenter.y = 0f;
            if (fromCenter.magnitude > patrolRadius) continue;
            // Bỏ điểm quá gần chỗ đang đứng (đi tuần mà nhích có chút xíu trông kỳ)
            if (Vector3.Distance(hit.position, transform.position) < patrolRadius * 0.3f) continue;
            var path = new NavMeshPath();
            if (agent.CalculatePath(hit.position, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                point = hit.position;
                return true;
            }
        }
        point = transform.position;
        return false;
    }

    void EnterStun()
    {
        if (state == DummyState.Dead || state == DummyState.Scripted || IsPuppet) return;
        CancelAttackPlans();
        StopMoving();
        locoState = "";
        SetWeapons(false);
        state = DummyState.Stunned;
        hitChecked = true;   // đòn đang vung bị hủy
        animator.CrossFadeInFixedTime("Stun", 0.1f, 0, 0f);
    }

    // Cú chém thứ i của đòn (x = bắt đầu, y = kết thúc). Không khai báo hitWindows thì là 1 cú quanh hitTime.
    Vector2 WindowOf(AttackMove move, int i)
    {
        if (move.hitWindows != null && move.hitWindows.Length > 0) return move.hitWindows[i];
        return new Vector2(move.hitTime - hitWindowBefore, move.hitTime + hitWindowAfter);
    }

    int WindowCount(AttackMove move) => (move.hitWindows != null && move.hitWindows.Length > 0) ? move.hitWindows.Length : 1;

    // Thời điểm t đang nằm trong cú chém nào (-1 = không cú nào)
    int WindowAt(AttackMove move, float t)
    {
        for (int i = 0; i < WindowCount(move); i++)
        {
            Vector2 w = WindowOf(move, i);
            if (t >= w.x && t <= w.y) return i;
        }
        return -1;
    }

    // Bật/tắt mọi hitbox vũ khí cùng lúc
    void SetWeapons(bool on)
    {
        if (!on) activeWindow = -1;
        if (!HasWeapons || weaponsActive == on) return;
        weaponsActive = on;
        if (on) hitThisAttack.Clear();
        foreach (var w in weapons)
        {
            if (on) w.BeginSwing();
            else w.EndSwing();
        }
    }

    /// <summary>Phím F7 (test): true = MỌI quái ngừng tấn công (kể cả quái sinh ra sau). Công tắc chung, khác ô attacksEnabled riêng từng con.</summary>
    public static bool AllAttacksOff { get; private set; }
    static int attackToggleFrame = -1;   // mỗi frame chỉ đảo 1 lần (mọi con đều đọc phím)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetAttackToggle() { AllAttacksOff = false; attackToggleFrame = -1; }

    void Update()
    {
        // Máy khách: quái không tự suy nghĩ, chỉ đi theo trạng thái Host gửi tới (TrainingDummy.Net.cs)
        if (IsPuppet) { PuppetUpdate(); return; }

        // Phím F7: bật/tắt tấn công của MỌI quái (tiện khi muốn đứng chém thử mà không bị đánh lại)
        // (T dành cho cường hóa tấn công, F8 dành cho tạo Watcher thử - xem CoopTestTools)
        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.f7Key.wasPressedThisFrame && !GameManager.IsPaused && attackToggleFrame != Time.frameCount)
        {
            attackToggleFrame = Time.frameCount;
            AllAttacksOff = !AllAttacksOff;
            Debug.Log("[Dummy] Mọi quái tấn công: " + (AllAttacksOff ? "TẮT" : "BẬT"));
        }

        // Nhiều người chơi: xem nên nhắm ai (xem TrainingDummy.Targets.cs)
        UpdateTargetChoice();
        if (target == null) return;

        // Tối ưu: ở xa thì ngủ, không tính gì cả
        UpdateSleep();
        if (IsAsleep) return;

        switch (state)
        {
            case DummyState.Idle:
                timer -= Time.deltaTime;
                // Boss: đang đứng nghỉ sau đòn / lùi giữ khoảng cách (xem BossEnemy.cs)
                if (AgentReady && UpdateIdleOverride()) break;
                bool canAttack;
                if (AgentReady)
                {
                    // AI: đuổi / áp sát / về nhà; chỉ chém khi đã áp sát xong (tới khoảng cách dừng),
                    // không chém từ mép tầm đánh (đòn ngắn sẽ trượt)
                    canAttack = UpdateMovement() && (UsesCombos
                        ? IntendedComboInRange(DistanceToTarget())                              // chuỗi đòn: vào tầm chuỗi đã định
                        : DistanceToTarget() <= attackRange * approachFactor + 0.15f);
                }
                else
                {
                    // Hình nộm đứng yên: xoay theo người chơi, chém khi ở gần
                    FaceTarget();
                    canAttack = DistanceToTarget() <= attackRange * 1.5f;
                }
                // Hết thời gian nghỉ, đang bật tấn công, người chơi còn sống thì chém
                if (attacksEnabled && !AllAttacksOff && !target.IsDead && timer <= 0f && canAttack)
                    StartAttack();
                break;

            case DummyState.Attacking:
                timer += HitFeedback.DeltaTime(transform);   // đang khựng hình (hitstop) thì đồng hồ đòn cũng dừng
                // Trong lúc vung kiếm (trước khi chém trúng) vẫn xoay theo người chơi một chút,
                // để người chơi không thể chỉ đi vòng ra sau là thoát.
                if (timer < WindowOf(current, 0).x * 0.7f) FaceTarget();

                if (current.roar)
                {
                    // Đòn gầm không đỡ được: lóe sáng đỏ báo trước
                    if (!warnedThisMove && timer >= current.hitTime - unblockableWarnLead)
                    {
                        warnedThisMove = true;
                        ShowUnblockableWarning();
                    }
                    // Không chém, tới hitTime thì gầm (choáng người chơi trong bán kính + khói)
                    if (!hitChecked && timer >= current.hitTime)
                    {
                        hitChecked = true;
                        Roar.Do(transform.position + transform.forward * 2f, current.roarRadius, roarEffect, this);
                        OnRoar();   // boss: mỗi lần gầm gọi thêm một đợt quái nhỏ
                    }
                }
                else if (HasWeapons)
                {
                    // Bật hitbox trong từng cú chém của đòn; trúng hay trượt do va chạm thật quyết định.
                    // Sang cú mới -> tắt rồi bật lại hitbox = xóa danh sách trúng đòn -> cú sau trúng lại được.
                    int window = hitChecked ? -1 : WindowAt(current, timer);
                    if (window != activeWindow)
                    {
                        if (activeWindow >= 0) SetWeapons(false);
                        if (window >= 0) SetWeapons(true);
                        activeWindow = window;
                    }
                }
                else if (!hitChecked && timer >= current.hitTime)
                {
                    // Không có hitbox: cách cũ (khoảng cách + góc)
                    hitChecked = true;
                    TryHitTarget();
                }
                if (state == DummyState.Attacking && timer >= current.length && !NextComboMove())
                {
                    BackToIdle();
                    OnAttackFinished();   // boss: đứng nghỉ rồi lùi / đánh tiếp
                }
                break;

            case DummyState.Staggered:
                timer += HitFeedback.DeltaTime(transform);   // đang khựng hình (hitstop) thì đồng hồ đòn cũng dừng
                if (timer >= staggerDuration) BackToIdle();
                break;

            case DummyState.Scripted:
                // Đang làm động tác đặc biệt (boss tru lên...): không di chuyển, không bị khựng, hết giờ thì đánh tiếp
                timer += HitFeedback.DeltaTime(transform);   // đang khựng hình (hitstop) thì đồng hồ đòn cũng dừng
                if (timer >= scriptedDuration) BackToIdle();
                break;

            case DummyState.Grabbed:
                // Đang bị ám sát. Quá thời gian mà chưa chết (người chơi bị ngắt) -> giật mình, truy đuổi
                timer += HitFeedback.DeltaTime(transform);   // đang khựng hình (hitstop) thì đồng hồ đòn cũng dừng
                if (timer >= grabDuration) Stagger();
                break;
        }
    }

    void StartAttack()
    {
        // Có chuỗi đòn thì đánh cả chuỗi (TrainingDummy.Combos.cs), không thì 1 đòn ngẫu nhiên
        if (UsesCombos && StartCombo()) return;
        StartMove(attacks[UnityEngine.Random.Range(0, attacks.Length)]);
    }

    // Ra một đòn (đòn lẻ hoặc một đòn trong chuỗi)
    void StartMove(AttackMove move)
    {
        string prev = state == DummyState.Attacking && current != null ? current.stateName : null;
        current = move;
        // Đòn nối tiếp trong chuỗi: giữ mốc thân cũ, chờ hòa animation xong rồi đo tiếp (xem LateUpdate)
        rebaseBody = prev != null && attackMotionStarted;
        StopMoving();
        locoState = "";   // sau đòn đánh phải chọn lại animation di chuyển
        state = DummyState.Attacking;
        timer = 0f;
        hitChecked = false;
        warnedThisMove = false;
        SetWeapons(false);   // đảm bảo bắt đầu đòn mới với hitbox tắt, chưa ở cú chém nào
        // Đòn nối tiếp giống hệt đòn vừa xong (a1 → a1): chuyển cảnh về chính nó có thể bị bỏ qua -> phát lại từ đầu
        if (prev == current.stateName) animator.Play(current.stateName, 0, 0f);
        else animator.CrossFadeInFixedTime(current.stateName, 0.1f, 0, 0f);
    }

    void TryHitTarget()
    {
        // Ngoài tầm hoặc người chơi không ở phía trước thì chém hụt
        Vector3 toTarget = target.transform.position - transform.position;
        toTarget.y = 0;
        if (toTarget.magnitude > attackRange) return;
        if (Vector3.Angle(transform.forward, toTarget) > 70f) return;

        HitResult result = target.ReceiveAttack(transform);
        // Bị gạt đòn -> khựng lại
        if (result == HitResult.Parried && parryStagger) Stagger();
    }

    [Tooltip("Bị người chơi gạt đòn (parry) thì khựng lại. Tắt (boss) = vẫn mất posture nhưng đánh tiếp, không khựng.")]
    public bool parryStagger = true;

    // Hitbox vũ khí chạm vào hurtbox của một mục tiêu
    void HandleWeaponHit(IHittable hitTarget, Collider col, Vector3 point)
    {
        if (state != DummyState.Attacking) return;
        if (hitTarget is TrainingDummy) return;   // quái không chém nhầm quái khác (vd vuốt boss quét trúng Watcher)
        // Co-op: nhân vật của người chơi MÁY KHÁC -> máy đó tự quyết đỡ / parry / né rồi báo lại (TrainingDummy.Net.cs).
        // (Máy Host: bỏ qua va chạm với nhân vật của khách. Máy khách: con rối chỉ đánh nhân vật của chính khách.)
        if (hitTarget is PlayerCombat pc && NetworkPlayer.IsRemote(pc)) return;
        // Chế độ "cả đòn chỉ tính 1 lần": mục tiêu đã bị vũ khí khác (tay kia) đánh trúng trong đòn này -> bỏ qua.
        // Chế độ mặc định: mỗi vũ khí tính riêng (mỗi SwordHitbox vẫn tự đảm bảo 1 vũ khí không trúng 2 lần).
        if (shareHitsBetweenWeapons && !hitThisAttack.Add(hitTarget)) return;
        HitResult result = hitTarget.TakeHit(new HitInfo { attacker = transform, damage = attackDamage, point = point });
        Debug.Log("[" + name + "] đánh trúng " + col.name + " -> " + result);
        // Trừ posture theo kết quả (có thể làm chính mình vỡ thế nếu bị parry)
        PostureRules.Apply(this, hitTarget as Component, result);
        Health.ApplyHit(hitTarget as Component, result, attackDamage);   // trúng thì trừ máu
        // Bị gạt đòn -> khựng lại (trừ khi vừa vỡ thế, lúc đó đã chuyển sang choáng)
        if (result == HitResult.Parried && parryStagger && state != DummyState.Stunned)
        {
            if (IsPuppet) PredictStagger();   // máy khách: khựng ngay cho đã mắt, Host sẽ khựng thật
            else Stagger();
        }
        if (IsPuppet) ReportHitOnLocalPlayer(result, point);   // máy khách: báo Host kết quả
    }

    // Khựng lại (bị parry hoặc bị chém). Đòn đang chém dở bị hủy.
    /// <summary>Quái do boss gọi ra: nghỉ tượng / người chơi chết thì bị xóa luôn thay vì về nhà.</summary>
    [HideInInspector] public bool isSummon;

    float scriptedDuration;

    /// <summary>
    /// Phát một động tác đặc biệt trong duration giây (boss tru lên...): đứng yên, chém không làm khựng được,
    /// xong thì quay lại đánh. Chưa phát hiện người chơi thì phát hiện luôn.
    /// </summary>
    public void PlayScripted(string stateName, float duration)
    {
        if (state == DummyState.Dead) return;
        CancelAttackPlans();
        StopMoving();
        SetWeapons(false);
        locoState = "";
        if (!aggro && target != null) Alert();
        state = DummyState.Scripted;
        timer = 0f;
        scriptedDuration = duration;
        hitChecked = true;
        animator.CrossFadeInFixedTime(stateName, 0.1f, 0, 0f);
    }

    protected void Stagger()
    {
        if (state == DummyState.Scripted) return;   // đang tru / làm động tác đặc biệt: không bị chém khựng
        CancelAttackPlans();
        StopMoving();
        locoState = "";
        // Bị đánh thì chắc chắn truy đuổi kẻ đánh mình (kể cả bị chém từ sau lưng)
        if (!aggro) Alert();
        if (target != null) { lastSeenPosition = target.transform.position; lastSeenTime = Time.time; }
        state = DummyState.Staggered;
        timer = 0f;
        hitChecked = true;   // đòn đang vung (nếu có) coi như đã xong, không chém trúng nữa
        SetWeapons(false);
        animator.CrossFadeInFixedTime("Stagger", 0.05f, 0, 0f);
    }

    void BackToIdle()
    {
        SetWeapons(false);
        state = DummyState.Idle;
        timer = UnityEngine.Random.Range(minInterval, maxInterval);
        locoState = "Idle";
        animator.CrossFadeInFixedTime("Idle", 0.2f, 0, 0f);
    }

    protected void FaceTarget()
    {
        Vector3 dir = target.transform.position - transform.position;
        dir.y = 0;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
    }

#if UNITY_EDITOR
    // Vẽ hình nón nhìn 3D trong cửa sổ Scene (đỉnh nón ở mắt quái) + quả cầu "nghe thấy"
    void OnDrawGizmos()
    {
        if (!drawSightGizmo) return;
        Color c = aggro ? new Color(1f, 0.2f, 0.15f) : Suspicion > 0f ? new Color(1f, 0.85f, 0.1f) : new Color(0.2f, 1f, 0.4f);
        Vector3 apex = EyePosition;
        Vector3 fwd = transform.forward;
        float half = Mathf.Min(viewAngle * 0.5f, 179f);

        // 2 lát cắt của nón: ngang (trái-phải) và dọc (trên-dưới), tô mờ
        Vector3 hStart = Quaternion.AngleAxis(-half, Vector3.up) * fwd;
        Vector3 vStart = Quaternion.AngleAxis(-half, transform.right) * fwd;
        UnityEditor.Handles.color = new Color(c.r, c.g, c.b, 0.06f);
        UnityEditor.Handles.DrawSolidArc(apex, Vector3.up, hStart, half * 2f, detectRange);
        UnityEditor.Handles.DrawSolidArc(apex, transform.right, vStart, half * 2f, detectRange);
        UnityEditor.Handles.color = new Color(c.r, c.g, c.b, 0.8f);
        UnityEditor.Handles.DrawWireArc(apex, Vector3.up, hStart, half * 2f, detectRange);
        UnityEditor.Handles.DrawWireArc(apex, transform.right, vStart, half * 2f, detectRange);

        // Vòng tròn miệng nón + 4 cạnh nón
        if (half < 90f)
        {
            float rad = half * Mathf.Deg2Rad;
            Vector3 mouthCenter = apex + fwd * (detectRange * Mathf.Cos(rad));
            UnityEditor.Handles.DrawWireDisc(mouthCenter, fwd, detectRange * Mathf.Sin(rad));
            foreach (var axis in new[] { Vector3.up, -Vector3.up, transform.right, -transform.right })
                UnityEditor.Handles.DrawLine(apex, apex + Quaternion.AngleAxis(half, axis) * fwd * detectRange);
        }

        // Vùng đi tuần quanh nhà (vòng tròn xanh dương trên mặt đất) + điểm tuần đang tới
        if (patrolEnabled)
        {
            Vector3 home = Application.isPlaying ? homePosition : transform.position;
            UnityEditor.Handles.color = new Color(0.3f, 0.6f, 1f, 0.6f);
            UnityEditor.Handles.DrawWireDisc(home + Vector3.up * 0.05f, Vector3.up, patrolRadius);
            // Nhà tạm (vòng cam) khi đang lùng sục
            if (Application.isPlaying && HasTempHome)
            {
                UnityEditor.Handles.color = new Color(1f, 0.6f, 0.1f, 0.7f);
                UnityEditor.Handles.DrawWireDisc(tempHome + Vector3.up * 0.05f, Vector3.up, patrolRadius);
                UnityEditor.Handles.color = new Color(0.3f, 0.6f, 1f, 0.6f);
            }
            if (Application.isPlaying && hasPatrolPoint && !aggro)
            {
                UnityEditor.Handles.DrawWireDisc(patrolPoint + Vector3.up * 0.05f, Vector3.up, 0.3f);
                UnityEditor.Handles.DrawDottedLine(transform.position + Vector3.up * 0.05f, patrolPoint + Vector3.up * 0.05f, 3f);
            }
        }

        // Đang chơi: vẽ tia nhìn tới người chơi (vàng = thấy, xám = bị che / ngoài tầm)
        if (Application.isPlaying && target != null)
        {
            UnityEditor.Handles.color = seesPlayer ? Color.yellow : new Color(0.5f, 0.5f, 0.5f, 0.5f);
            UnityEditor.Handles.DrawDottedLine(EyePosition, PlayerAimPoint, 4f);
            // Chỗ khả nghi đang để ý (vòng vàng)
            if (!aggro && hasInvestigatePoint)
            {
                UnityEditor.Handles.color = new Color(1f, 0.85f, 0.1f);
                UnityEditor.Handles.DrawWireDisc(investigatePoint + Vector3.up * 0.05f, Vector3.up, 0.5f);
            }
            if (aggro && !seesPlayer)
            {
                UnityEditor.Handles.color = new Color(1f, 0.6f, 0f);
                UnityEditor.Handles.DrawWireDisc(lastSeenPosition, Vector3.up, 0.4f);   // chỗ thấy lần cuối
            }
        }
    }
#endif

    protected float DistanceToTarget()
    {
        Vector3 d = target.transform.position - transform.position;
        d.y = 0;
        return d.magnitude;
    }
}
