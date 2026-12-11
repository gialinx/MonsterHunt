using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Phép của nhân vật dùng trượng (Maze). Gắn cạnh PlayerCombat; mỗi phép gắn với 1 skill (PlayerCombat.skills).
/// PlayerCombat lo hoạt ảnh, mana, giữ để ngắm (AttackMove.holdTime); script này chỉ đọc
/// PlayerCombat.ActiveSkill / SkillTime / SkillReleased rồi làm hiệu ứng + sát thương:
///  - Sạc ở đầu trượng: chỉ dùng PHẦN ĐẦU hiệu ứng (các hệ hạt nổ trước giây chargeCut), lặp lại cho tới chargeTo.
///  - AimedBlast (nổ chỗ ngắm): tới castTime thì hiện "dấu ngắm" = phần gom năng lượng của hiệu ứng nổ ở chỗ
///    camera đang nhắm; còn giữ phím thì dừng ở giây markerPause (đi theo chỗ ngắm); thả phím -> chạy tiếp,
///    tới giây burstTime của hiệu ứng thì nổ thật (tính sát thương trong bán kính radius).
///    Bật meteorRain: thả phím thì viên đá KHÔNG rơi mà lơ lửng -> charge -> portal ngang -> mưa dropCount viên (xem Rain).
///  - FrontLine (đường phía trước): tới castTime sinh hiệu ứng trước mặt, sau damageDelay tính sát thương
///    trên một đường dài length, rộng 2 x radius.
/// Máy khác chỉ thấy hiệu ứng (NetworkPlayer chuyển FxEvent qua mạng), sát thương do máy người dùng phép tính
/// (khách chém quái = báo Host như nhát kiếm, xem PlayerCombat.SpellHit).
/// </summary>
public class SpellCaster : MonoBehaviour
{
    public enum Kind { AimedBlast, FrontLine }

    [Serializable]
    public class Spell
    {
        public string name;
        [Tooltip("Skill nào trong PlayerCombat.skills (0 = E, 1 = R)")]
        public int skillIndex;
        public Kind kind;

        [Header("Sạc ở đầu trượng")]
        public GameObject chargeEffect;
        public float chargeScale = 0.2f;
        [Tooltip("Tiếng lặp ở đầu trượng suốt lúc hiệu ứng sạc hiện (trống = không có)")]
        public AudioClip chargeSound;
        public float chargeVolume = 0.5f;
        [Tooltip("Chỉ dùng phần đầu hiệu ứng: giữ các hệ hạt nổ trước giây này và lặp lại mỗi bấy nhiêu giây")]
        public float chargeCut = 0.5f;
        [Tooltip("Giây CỦA CLIP bắt đầu / tắt hiệu ứng sạc")]
        public float chargeFrom, chargeTo = 1f;
        [Tooltip("Bật = đổi màu hiệu ứng sạc sang Charge Color (giữ độ sáng / tối của từng hạt). Tắt = màu gốc của prefab")]
        public bool recolorCharge;
        public Color chargeColor = new Color(1f, 0.55f, 0.1f);
        [Tooltip("Độ đậm màu sạc: 1 = như prefab gốc, lớn hơn = màu đậm hơn (dùng khi KHÔNG đổi màu)")]
        public float chargeSaturation = 1f;

        [Header("Phép")]
        public GameObject effect;
        public float effectScale = 1f;
        [Tooltip("Bật = đổi màu hiệu ứng phép (vụ nổ / pha lê) sang Effect Color. Tắt = màu gốc của prefab")]
        public bool recolorEffect;
        public Color effectColor = new Color(0.4f, 0.7f, 1f);
        [Tooltip("Giây của clip: AimedBlast = hiện dấu ngắm, FrontLine = tung phép")]
        public float castTime;
        public float damage = 30f;
        [Tooltip("AimedBlast: bán kính nổ (m). FrontLine: nửa bề rộng đường (m)")]
        public float radius = 3f;

        [Header("Trúng quái")]
        [Tooltip("Hiệu ứng hiện trên người mỗi con quái trúng phép (trống = không có)")]
        public GameObject hitEffect;
        public float hitEffectScale = 1f;

        [Header("AimedBlast")]
        [Tooltip("Tầm ngắm xa nhất (m)")]
        public float maxRange = 18f;
        [Tooltip("Dấu ngắm (phần đầu hiệu ứng nổ) dừng ở giây này khi còn giữ phím")]
        public float markerPause = 0.5f;
        [Tooltip("Giây của hiệu ứng lúc nổ thật (tính sát thương)")]
        public float burstTime = 1.0f;

        [Header("AimedBlast: mưa thiên thạch (bật thì viên đá KHÔNG rơi xuống nổ)")]
        [Tooltip("Thả phím: viên đá lơ lửng hoverTime giây -> charge to ở chỗ viên đá -> viên đá biến mất, hiện portal nằm ngang -> rơi dropCount viên quanh tâm portal")]
        public bool meteorRain;
        [Tooltip("Viên đá lơ lửng thêm bao lâu sau khi thả phím (giây)")]
        public float hoverTime = 1f;
        [Tooltip("Độ to hiệu ứng charge ở chỗ viên đá (dùng phần sạc của Charge Effect, sạc ở trượng là Charge Scale)")]
        public float burstChargeScale = 0.6f;
        [Tooltip("Charge bắt đầu được bao lâu thì viên đá biến mất + hiện portal (giây)")]
        public float portalDelay = 0.3f;
        public GameObject portal;
        public float portalScale = 1.5f;
        [Tooltip("Số viên rơi, cách nhau bao lâu (giây), rơi ngẫu nhiên trong bán kính bao nhiêu quanh tâm portal (m)")]
        public int dropCount = 5;
        public float dropInterval = 0.3f;
        public float dropRadius = 2f;
        [Tooltip("Sát thương MỖI viên rơi (bán kính nổ = Radius)")]
        public float dropDamage = 20f;
        [Tooltip("Rung màn hình mỗi viên chạm đất: độ rung (m), bao lâu (giây). Người chơi máy mình đứng cách ≤ dropShakeNear m rung đủ, xa dần tới dropShakeFar m thì hết rung")]
        public float dropShake = 0.2f;
        public float dropShakeTime = 0.35f;
        public float dropShakeNear = 12f, dropShakeFar = 45f;
        [Tooltip("Tiếng lúc phép tung ra: phép đường thẳng = lúc pha lê trồi lên; mưa thiên thạch = lúc cổng lửa mở")]
        public AudioClip castSound;
        public float castVolume = 1f;
        [Tooltip("Phép đường thẳng: phát Cast Sound NGAY LÚC BẤM, bấy nhiêu lần chồng lên nhau, rải dọc hướng mặt từ gần ra xa")]
        public int castRepeat = 1;
        [Tooltip("Khoảng cách (giây) giữa lần 1 và lần 2; các khoảng sau đổi dần tới Cast Repeat Interval End (nhỏ hơn = về sau dồn dập)")]
        public float castRepeatInterval = 0.12f;
        [Tooltip("Khoảng cách (giây) giữa 2 lần cuối")]
        public float castRepeatIntervalEnd = 0.12f;
        [Tooltip("Lần phát đầu to bằng ngần này x Cast Volume, các lần sau to dần tới đủ Cast Volume ở lần cuối")]
        [Range(0f, 1f)] public float castVolumeStart = 0.3f;
        [Tooltip("Mưa thiên thạch: tiếng lặp ở cổng lửa suốt lúc mưa rơi (trống = không có)")]
        public AudioClip flySound;
        public float flyVolume = 0.6f;
        [Tooltip("Mưa thiên thạch: tiếng rơi lúc mỗi viên xuất hiện")]
        public AudioClip fallSound;
        public float fallVolume = 1f;
        [Tooltip("Mưa thiên thạch: tiếng nổ mỗi viên chạm đất, chọn ngẫu nhiên 1 cái")]
        public AudioClip[] impactSounds;
        public float impactVolume = 1f;
        [Tooltip("Tiếng ở mỗi con quái bị trúng (cùng chỗ Hit Effect)")]
        public AudioClip hitSound;
        public float hitVolume = 1f;

        [Header("FrontLine")]
        [Tooltip("Chiều dài đường phép (m)")]
        public float length = 6.5f;
        [Tooltip("Pha lê xòe hình quạt: nửa góc quạt (độ). Trúng nếu trong quạt HOẶC cách đường giữa ≤ radius")]
        public float coneHalfAngle = 22f;
        [Tooltip("Sau khi tung bao lâu (giây) thì tính sát thương")]
        public float damageDelay = 0.15f;
        [Tooltip("Xoay thêm hiệu ứng (độ, quanh trục dọc) cho đường của hiệu ứng trùng hướng mặt")]
        public float effectYaw = -90f;
    }

    public Spell[] spells;
    [Tooltip("Đầu trượng (trống = tự tìm object tên 'StaffTip')")]
    public Transform staffTip;
    [Tooltip("Lớp tia ngắm / tìm mặt đất chạm được")]
    public LayerMask aimMask = ~0;
    [Tooltip("Lớp phép đánh trúng được")]
    public LayerMask hitMask = ~0;
    [Tooltip("Lúc ngắm: xoay người theo hướng ngắm nhanh cỡ nào")]
    public float aimTurnSpeed = 12f;

    [Header("Sạc nhát chém combo (giữ chuột trái / X)")]
    [Tooltip("Hiệu ứng ở đầu trượng lúc nhát chém đang dừng chờ thả phím (PlayerCombat.SkillHolding khi không phải skill). Trống = không có")]
    public GameObject comboChargeEffect;
    public float comboChargeScale = 0.2f;
    [Tooltip("Chỉ dùng phần đầu hiệu ứng: giữ các hệ hạt nổ trước giây này (Charge slash: 0.5 = phần sạc, sau đó là vụ chém) và lặp lại")]
    public float comboChargeCut = 0.5f;
    [Tooltip("Bật = đổi màu sang Combo Charge Color. Tắt = màu gốc của prefab")]
    public bool comboChargeRecolor;
    public Color comboChargeColor = new Color(0.05f, 0.75f, 1f);
    [Tooltip("Tiếng lặp ở đầu trượng suốt lúc sạc nhát chém (trống = không có)")]
    public AudioClip comboChargeSound;
    public float comboChargeVolume = 0.5f;

    [Header("Cầu lửa của đòn đánh thường (combo) - gói Real Spells Demo")]
    [Tooltip("Phép bắn ra ở mỗi nhát combo (Assets/RealSpellsDemo/Spells/fireball/fireball.asset). Trống = không bắn")]
    public RealSpellsDemo.SpellDefinition comboFireball;
    [Tooltip("Giây của clip mỗi nhát combo lúc BẮT ĐẦU niệm (cầu lửa gom trên đầu ~0.35s rồi mới bay). " +
             "Nhát có sạc thì đặt ≥ mốc sạc (holdTime) để thả phím mới bắn. Âm = nhát đó không bắn")]
    public float[] comboFireTimes = { 0.8f, 0.5f };
    [Tooltip("Sát thương: không sạc / sạc đầy")]
    public float comboFireDamage = 15f;
    public float comboFireDamageMax = 30f;
    [Tooltip("Bán kính trúng quanh chỗ cầu lửa chạm (m, lúc không sạc; nhân theo độ to)")]
    public float comboFireRadius = 1f;
    [Tooltip("Mana mỗi quả cầu lửa lúc không sạc; sạc đầy tốn gấp đôi. Thiếu mana: sạc bị cắt bớt cho vừa túi, không đủ cả mức không sạc thì không bắn (nhát gậy vẫn chém)")]
    public float comboFireMana = 5f;

    [Header("Cầu lửa: bay vòng cung (parabol) + sạc")]
    [Tooltip("Cầu lửa bắn ra từ điểm cao hơn đỉnh đầu ngần này (m)")]
    public float fireHeadHeight = 0.5f;
    [Tooltip("Chấm ngắm nằm ở độ cao này của màn hình (0 = đáy, 0.5 = giữa, 1 = đỉnh). Hướng bắn = hướng từ camera qua chấm đó")]
    [Range(0.5f, 0.9f)] public float fireAimScreenY = 0.6f;
    [Tooltip("Cầu lửa bay NGẨNG cao hơn hướng chấm ngắm ngần này (độ); chấm ngắm không dịch theo")]
    public float fireAimExtraRaise = 20f;
    [Tooltip("Tốc độ phóng (m/s): không sạc / sạc đầy. Nhanh = bay xa hơn (trọng lực như vật ném)")]
    public float fireSpeedMin = 12f;
    public float fireSpeedMax = 30f;
    [Tooltip("Độ to quả cầu (x lần): không sạc / sạc đầy")]
    public float fireSizeMax = 2f;
    [Tooltip("Giữ sạc bao lâu (giây, tính từ lúc tay dừng ở đỉnh) thì đầy")]
    public float fireChargeTime = 1.5f;
    [Tooltip("Bay tối đa bao lâu (giây) nếu không chạm gì (bắn lên trời / xuống vực)")]
    public float fireMaxFlight = 4f;
    [Tooltip("Hiệu ứng quả cầu nhỏ trên đầu lúc sạc (Charge slash red, chỉ phần sạc). Trống = không có")]
    public GameObject fireOrbEffect;
    [Tooltip("Độ to quả cầu trên đầu: lúc bắt đầu sạc / sạc đầy")]
    public float fireOrbScaleMin = 0.05f;
    public float fireOrbScaleMax = 0.15f;
    [Tooltip("Chấm ngắm: đường kính (pixel ở màn 1080p), còn hiện thêm ngần này giây sau nhát chém")]
    public float crosshairSize = 7f;
    public float crosshairHold = 0.5f;

    // ----- Gửi hiệu ứng cho máy khác (NetworkPlayer nghe) -----
    public const byte FxChargeStart = 1, FxChargeStop = 2, FxBlast = 3, FxLine = 4, FxHit = 5,
                      FxComboChargeStart = 6, FxComboChargeStop = 7, FxFireball = 8, FxCastSound = 9;
    /// <summary>(loại, skill, vị trí, hướng) vừa xảy ra trên máy chủ nhân vật.</summary>
    public event Action<byte, int, Vector3, Quaternion> FxEvent;

    class Blast
    {
        public Spell spell;
        public GameObject go;
        public ParticleSystem root;
        public float t;          // giây của hiệu ứng (tự đếm, dừng khi Pause)
        public bool paused, released, burst, remote;
        public bool rain;        // viên đá của mưa thiên thạch: dừng ở markerPause mãi, không tự nổ (coroutine Rain lo)
        public bool drop;        // 1 viên rơi của mưa thiên thạch: chạm đất thì rung màn hình
        public float damage;     // sát thương lúc nổ
    }

    // Viên đá trong "Red energy explosion" nằm cao 3m so với gốc hiệu ứng (nhân Effect Scale)
    const float OrbHeight = 3f;
    class Line { public Spell spell; public Vector3 origin, dir; public float timer; }

    PlayerCombat combat;
    Camera cam;
    int lastCastId = -1;
    Spell current;
    GameObject charge;
    GameObject comboCharge;     // hiệu ứng sạc của nhát chém combo ở đầu trượng (riêng với sạc phép)
    GameObject fireOrb;         // quả cầu nhỏ trên đầu lúc sạc nhát combo, to dần
    AudioSource chargeAudio, comboChargeAudio;   // tiếng lặp lúc sạc phép / sạc nhát combo
    Mana mana;
    bool comboCharging;         // đang sạc nhát combo
    float chargeBegin;          // lúc bắt đầu sạc (Time.time)
    float lastCharge;           // độ sạc 0..1 của lần sạc vừa thả (nhát hiện tại)
    int fireMoveId = -1;        // nhát combo đã xét bắn cầu lửa (PlayerCombat.AttackMoveId)
    bool fired;                 // nhát đó đã bắn chưa
    Transform head;             // xương đầu (Humanoid)
    Transform fireOrigin;       // điểm trên đầu: cầu lửa gom + bắn ra ở đây
    float crosshairUntil;       // còn vẽ chấm ngắm tới lúc này
    readonly Dictionary<RealSpellsDemo.SpellPlayer, float> fireballCharge = new Dictionary<RealSpellsDemo.SpellPlayer, float>();

    float ComboCharge01 => Mathf.Clamp01((Time.time - chargeBegin) / Mathf.Max(0.01f, fireChargeTime));
    bool chargeStarted, chargeStopped, cast;
    Blast marker;               // vụ nổ của lần dùng phép hiện tại (chưa thả phím = dấu ngắm)
    Vector3 aimPoint;
    readonly List<Blast> blasts = new List<Blast>();
    readonly List<Line> lines = new List<Line>();
    readonly RaycastHit[] rayHits = new RaycastHit[16];

    void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        if (staffTip == null)
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "StaffTip") { staffTip = t; break; }
        var anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman) head = anim.GetBoneTransform(HumanBodyBones.Head);
        fireOrigin = new GameObject("FireOrigin").transform;
        fireOrigin.SetParent(transform, false);
        PlaceFireOrigin();
    }

    // Điểm trên đỉnh đầu (theo xương đầu sau hoạt ảnh, luôn thẳng đứng phía trên)
    void PlaceFireOrigin()
    {
        if (fireOrigin == null) return;
        Vector3 top = head != null ? head.position + Vector3.up * 0.15f : transform.position + Vector3.up * 1.8f;
        fireOrigin.SetPositionAndRotation(top + Vector3.up * fireHeadHeight, transform.rotation);
    }

    // Chạy cả trên con rối: giữ điểm trên đầu theo hoạt ảnh, quả cầu sạc to dần
    void LateUpdate()
    {
        PlaceFireOrigin();
        if (fireOrb != null)
            fireOrb.transform.localScale = Vector3.one * Mathf.Lerp(fireOrbScaleMin, fireOrbScaleMax, ComboCharge01);
    }

    void OnDisable()
    {
        EndCurrent();
        StopComboCharge(false);
    }

    Spell SpellFor(int skill)
    {
        if (spells != null) foreach (var s in spells) if (s != null && s.skillIndex == skill) return s;
        return null;
    }

    void Update()
    {
        UpdateBlasts();
        UpdateLines();

        // Con rối (PlayerCombat tắt): chỉ chạy hiệu ứng nhận từ mạng ở trên
        if (combat == null || !combat.enabled) return;

        // Sạc nhát chém combo: nhát chém đang dừng ở đỉnh chờ thả phím -> hiệu ứng ở đầu trượng; thả / bị ngắt -> tắt dần
        // Cầu lửa của nhát combo: tới mốc comboFireTimes (và không còn đang sạc) thì niệm 1 quả theo hướng chấm ngắm
        int ci = combat.ComboIndex;
        if (ci >= 0)
        {
            crosshairUntil = Time.time + crosshairHold;
            if (combat.AttackMoveId != fireMoveId) { fireMoveId = combat.AttackMoveId; fired = false; lastCharge = 0f; }
        }

        bool comboHold = combat.ActiveSkill < 0 && combat.SkillHolding;
        if (comboHold && !comboCharging) StartComboCharge(true);
        else if (!comboHold && comboCharging) StopComboCharge(true);   // ghi lastCharge

        if (ci >= 0 && !fired && comboFireball != null && comboFireTimes != null && ci < comboFireTimes.Length
            && comboFireTimes[ci] >= 0f && combat.SkillTime >= comboFireTimes[ci] && !combat.SkillHolding)
        {
            fired = true;
            LaunchFireball(lastCharge);
        }

        int skill = combat.ActiveSkill;
        if (skill < 0) { if (current != null) EndCurrent(); return; }
        if (combat.SkillCastId != lastCastId)
        {
            EndCurrent();
            lastCastId = combat.SkillCastId;
            current = SpellFor(skill);
            chargeStarted = chargeStopped = cast = false;
            marker = null;
            if (current != null && current.kind == Kind.AimedBlast) aimPoint = ComputeAim(current);
            // Phép đường thẳng: tiếng băng trồi phát ngay lúc bấm (rải theo hướng mặt), máy khác cũng phát
            if (current != null && current.kind == Kind.FrontLine && current.castSound != null)
            {
                Vector3 f = transform.forward; f.y = 0f; f.Normalize();
                StartCoroutine(LineSounds(current, transform.position, f));
                FxEvent?.Invoke(FxCastSound, current.skillIndex, transform.position, Quaternion.LookRotation(f));
            }
        }
        if (current == null) return;

        float t = combat.SkillTime;
        bool released = combat.SkillReleased;

        // Sạc ở đầu trượng
        if (!chargeStarted && t >= current.chargeFrom) { chargeStarted = true; StartCharge(current, true); }
        if (chargeStarted && !chargeStopped && t >= current.chargeTo) { chargeStopped = true; StopCharge(true); }

        if (current.kind == Kind.AimedBlast)
        {
            if (!released)
            {
                // Đang ngắm: chỗ nổ theo camera, người xoay theo
                aimPoint = ComputeAim(current);
                Vector3 to = aimPoint - transform.position; to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(to), 1f - Mathf.Exp(-aimTurnSpeed * Time.deltaTime));
            }
            if (marker == null && !cast && t >= current.castTime)
            {
                cast = true;
                marker = SpawnBlast(current, aimPoint, false);
            }
            if (marker != null && !marker.released)
            {
                if (!released)
                {
                    marker.go.transform.position = aimPoint;
                    if (!marker.paused && marker.t >= current.markerPause) { marker.paused = true; marker.root.Pause(true); }
                }
                else Release(marker);
            }
        }
        else if (!cast && t >= current.castTime)
        {
            cast = true;
            Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
            Quaternion rot = Quaternion.LookRotation(fwd) * Quaternion.Euler(0f, current.effectYaw, 0f);
            SpawnLine(current, transform.position, rot);
            lines.Add(new Line { spell = current, origin = transform.position, dir = fwd, timer = current.damageDelay });
            FxEvent?.Invoke(FxLine, current.skillIndex, transform.position, rot);
        }
    }

    // Thả phím: vụ nổ chạy tiếp tới lúc nổ thật (mưa thiên thạch: viên đá đứng yên, chạy chuỗi Rain)
    void Release(Blast b)
    {
        b.released = true;
        if (b.rain) StartCoroutine(Rain(b));
        else if (b.paused) { b.paused = false; b.root.Play(true); }
        FxEvent?.Invoke(FxBlast, b.spell.skillIndex, b.go.transform.position, Quaternion.identity);
    }

    // Hết skill (xong / bị ngắt / skill mới): tắt sạc; dấu ngắm chưa bắn thì bỏ
    void EndCurrent()
    {
        if (charge != null) StopCharge(current != null && combat != null && combat.enabled);
        if (marker != null && !marker.released)
        {
            if (marker.go != null) Destroy(marker.go);
            blasts.Remove(marker);
        }
        marker = null;
        current = null;
    }

    // ===================== HIỆU ỨNG =====================

    static float FirstBurst(ParticleSystem ps)
    {
        var em = ps.emission;
        if (em.burstCount == 0) return 0f;
        var bursts = new ParticleSystem.Burst[em.burstCount];
        em.GetBursts(bursts);
        float min = float.MaxValue;
        foreach (var b in bursts) min = Mathf.Min(min, b.time);
        return min;
    }

    void StartCharge(Spell s, bool send)
    {
        if (charge != null) Destroy(charge);
        StopLoopSound(ref chargeAudio);
        charge = SpawnAtStaff(s.chargeEffect, s.chargeScale);
        if (charge == null) return;
        SetupCharge(charge, s, true);
        chargeAudio = LoopAtStaff(s.chargeSound, s.chargeVolume);
        if (send) FxEvent?.Invoke(FxChargeStart, s.skillIndex, Vector3.zero, Quaternion.identity);
    }

    // Sinh hiệu ứng gắn vào đầu trượng (đi theo trượng), cỡ scale. Thiếu prefab / đầu trượng = null
    GameObject SpawnAtStaff(GameObject prefab, float scale)
    {
        if (prefab == null || staffTip == null) return null;
        var go = Instantiate(prefab, staffTip.position, staffTip.rotation, staffTip);
        go.transform.localPosition = Vector3.zero;
        go.transform.localScale = Vector3.one * scale;
        return go;
    }

    // Tắt dần một hiệu ứng sạc: thôi sinh hạt, hạt đang bay tự tắt, 1.5s sau xóa
    static void FadeOut(GameObject go)
    {
        if (go == null) return;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        Destroy(go, 1.5f);
    }

    // Chỉ giữ phần sạc của hiệu ứng (các hệ hạt nổ trước chargeCut), lặp lại hoặc chạy 1 lần, đổi màu, rồi phát
    static void SetupCharge(GameObject go, Spell s, bool loop)
    {
        SetupCharge(go, s.chargeCut, loop, s.recolorCharge, s.chargeColor, s.chargeSaturation);
    }

    static void SetupCharge(GameObject go, float cut, bool loop, bool recolor, Color color, float saturation)
    {
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;   // để localScale thu nhỏ được cả hạt
            if (FirstBurst(ps) >= cut) { var em = ps.emission; em.enabled = false; continue; }   // bỏ phần sau (vụ chém)
            main.duration = Mathf.Max(0.05f, cut);
            main.loop = loop;
        }
        if (recolor) Recolor(go, color);
        else if (!Mathf.Approximately(saturation, 1f)) Saturate(go, saturation);
        var root = go.GetComponent<ParticleSystem>();
        if (root != null) root.Play(true);
    }

    // ===================== MƯA THIÊN THẠCH =====================
    // Viên đá lơ lửng hoverTime -> charge to ở chỗ viên đá -> sau portalDelay viên đá biến mất + portal nằm ngang
    // -> mỗi dropInterval rơi 1 viên quanh tâm portal (dropCount viên) -> portal tắt dần.
    // Máy khác chạy y hệt (chỉ hình): vị trí rơi ngẫu nhiên lấy "hạt giống" từ chỗ viên đá nên 2 máy rơi trùng chỗ.
    System.Collections.IEnumerator Rain(Blast m)
    {
        var s = m.spell;
        while (m.go != null && !m.paused) yield return null;   // thả phím sớm: chờ viên đá tới chỗ dừng
        if (m.go == null) yield break;
        yield return new WaitForSeconds(s.hoverTime);
        if (m.go == null) yield break;

        Vector3 ground = m.go.transform.position;
        Vector3 orb = ground + Vector3.up * OrbHeight * s.effectScale;

        if (s.chargeEffect != null)
        {
            var ch = Instantiate(s.chargeEffect, orb, Quaternion.identity);
            ch.transform.localScale = Vector3.one * s.burstChargeScale;
            SetupCharge(ch, s, false);
            Destroy(ch, s.chargeCut + 1.5f);
        }
        yield return new WaitForSeconds(s.portalDelay);

        if (m.go != null) Destroy(m.go);   // viên đá biến mất (UpdateBlasts tự bỏ khỏi danh sách)
        GameObject portal = null;
        if (s.portal != null)
        {
            portal = Instantiate(s.portal, orb, Quaternion.Euler(90f, 0f, 0f));   // prefab portal dựng đứng -> xoay nằm ngang
            portal.transform.localScale = Vector3.one * s.portalScale;
            foreach (var ps in portal.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            var pr = portal.GetComponent<ParticleSystem>();
            if (pr != null) pr.Play(true);
        }
        PlaySound(s.castSound, orb, s.castVolume, false);
        // Tiếng lửa bay suốt lúc mưa (gắn vào cổng: cổng bị xóa thì tiếng cũng mất; tự xóa sau thời gian an toàn)
        var fly = PlaySound(s.flySound, orb, s.flyVolume, true, portal != null ? portal.transform : null,
                            s.dropCount * s.dropInterval + 4f);

        var rng = new System.Random(Mathf.RoundToInt(ground.x * 10f) * 73856093 ^ Mathf.RoundToInt(ground.z * 10f) * 19349663);
        for (int i = 0; i < s.dropCount; i++)
        {
            yield return new WaitForSeconds(s.dropInterval);
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt((float)rng.NextDouble()) * s.dropRadius;   // căn bậc 2 = rải đều trong hình tròn
            Vector3 p = ground + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
            SpawnDrop(s, GroundBelow(new Vector3(p.x, orb.y, p.z), ground), m.remote);
        }

        yield return new WaitForSeconds(0.3f);
        if (fly != null) StartCoroutine(FadeSound(fly, 0.7f));
        yield return new WaitForSeconds(0.7f);
        if (portal != null)
        {
            foreach (var ps in portal.GetComponentsInChildren<ParticleSystem>(true)) ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            Destroy(portal, 2f);
        }
    }

    // 1 viên rơi: hiệu ứng nổ bắt đầu từ lúc viên đá lơ lửng (markerPause) -> rơi -> nổ ở burstTime
    void SpawnDrop(Spell s, Vector3 pos, bool remote)
    {
        if (s.effect == null) return;
        var go = Instantiate(s.effect, pos, Quaternion.identity);
        go.transform.localScale = Vector3.one * s.effectScale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        if (s.recolorEffect) Recolor(go, s.effectColor);
        PlaySound(s.fallSound, pos + Vector3.up * 3f, s.fallVolume, false);
        var b = new Blast { spell = s, go = go, root = go.GetComponent<ParticleSystem>(), remote = remote, released = true, damage = s.dropDamage, drop = true };
        if (b.root == null) b.root = go.GetComponentInChildren<ParticleSystem>();
        b.root.Simulate(s.markerPause, true, true);
        b.root.Play(true);
        b.t = s.markerPause;
        blasts.Add(b);
    }

    // Phát 1 âm thanh tại pos (nửa 3D: xa nhỏ dần nhưng vẫn nghe), lệch cao độ chút cho đỡ lặp.
    // Không lặp: tự xóa khi hết; lặp: xóa sau `life` giây (an toàn nếu không ai tắt)
    static AudioSource PlaySound(AudioClip clip, Vector3 pos, float volume, bool loop, Transform parent = null, float life = 10f)
    {
        if (clip == null || volume <= 0f) return null;
        var go = new GameObject("SFX " + clip.name);
        go.transform.position = pos;
        if (parent != null) go.transform.SetParent(parent, true);
        var a = go.AddComponent<AudioSource>();
        a.clip = clip;
        a.volume = volume;
        a.loop = loop;
        a.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
        a.spatialBlend = 0.7f;
        a.minDistance = 6f;
        a.maxDistance = 80f;
        a.Play();
        Destroy(go, loop ? life : clip.length / a.pitch + 0.1f);
        return a;
    }

    // Tiếng lặp gắn vào đầu trượng (đi theo trượng); tự xóa sau 30s nếu không ai tắt
    AudioSource LoopAtStaff(AudioClip clip, float volume)
    {
        if (staffTip == null) return null;
        return PlaySound(clip, staffTip.position, volume, true, staffTip, 30f);
    }

    // Tắt tiếng lặp: nhỏ dần 0.2s (object đang tắt thì không chạy coroutine được -> xóa luôn)
    void StopLoopSound(ref AudioSource a)
    {
        if (a == null) return;
        if (isActiveAndEnabled) StartCoroutine(FadeSound(a, 0.2f));
        else Destroy(a.gameObject);
        a = null;
    }

    System.Collections.IEnumerator FadeSound(AudioSource a, float time)
    {
        float v0 = a != null ? a.volume : 0f;
        for (float t = 0f; t < time && a != null; t += Time.deltaTime)
        {
            a.volume = v0 * (1f - t / time);
            yield return null;
        }
        if (a != null) Destroy(a.gameObject);
    }

    // Rung màn hình theo khoảng cách từ người chơi MÁY MÌNH tới chỗ viên đá chạm đất
    static void ShakeNear(Spell s, Vector3 at)
    {
        var local = PlayerIdentity.Local;
        if (local == null || s.dropShake <= 0f) return;
        float d = Vector3.Distance(local.transform.position, at);
        float k = 1f - Mathf.InverseLerp(s.dropShakeNear, Mathf.Max(s.dropShakeNear + 0.01f, s.dropShakeFar), d);
        if (k > 0.01f) ThirdPersonCamera.Shake(s.dropShake * k, s.dropShakeTime);
    }

    // Mặt đất ngay dưới điểm `top` (bỏ qua chính mình + quái); không thấy đất thì giữ độ cao `fallback`
    Vector3 GroundBelow(Vector3 top, Vector3 fallback)
    {
        int m = Physics.RaycastNonAlloc(top + Vector3.up, Vector3.down, rayHits, 40f, aimMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        Vector3 ground = new Vector3(top.x, fallback.y, top.z);
        for (int i = 0; i < m; i++)
        {
            var h = rayHits[i];
            if (h.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<IHittable>() != null) continue;
            if (h.distance < nearest) { nearest = h.distance; ground = h.point; }
        }
        return ground;
    }

    // ----- Đổi màu hiệu ứng -----
    // Màu cuối cùng của 1 hạt = màu lúc sinh x màu theo thời gian x màu vật liệu x ảnh.
    // Nếu nhuộm xanh CẢ 3 lớp thì xanh nhân 3 lần -> (0.1, 0.4, 1)^3 = xanh dương thuần đậm, nhìn ra TÍM.
    // Vì vậy: chỉ nhuộm màu ở 1 lớp (màu lúc sinh / đèn), các lớp còn lại đổi thành XÁM
    // (giữ độ sáng + độ trong suốt để hiệu ứng vẫn mờ dần như cũ, chỉ bỏ màu gốc).
    // Nhuộm: tông (hue) của màu chọn; độ đậm ít nhất bằng độ đậm màu chọn; độ sáng = độ sáng gốc x độ sáng màu chọn.
    static Color Tint(Color c, Color target)
    {
        Color.RGBToHSV(c, out _, out float s, out float v);
        Color.RGBToHSV(target, out float th, out float ts, out float tv);
        var o = Color.HSVToRGB(th, Mathf.Max(s, ts), v * tv, true);   // true = giữ được màu HDR (sáng hơn 1)
        o.a = c.a;
        return o;
    }

    // Bỏ màu, giữ độ sáng (kênh sáng nhất) và độ trong suốt
    static Color Gray(Color c)
    {
        float v = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
        return new Color(v, v, v, c.a);
    }

    static Gradient Map(Gradient g, Func<Color, Color> f)
    {
        if (g == null) return null;
        var keys = g.colorKeys;
        for (int i = 0; i < keys.Length; i++) keys[i].color = f(keys[i].color);
        var o = new Gradient { mode = g.mode };
        o.SetKeys(keys, g.alphaKeys);
        return o;
    }

    static ParticleSystem.MinMaxGradient Map(ParticleSystem.MinMaxGradient m, Func<Color, Color> f)
    {
        switch (m.mode)
        {
            case ParticleSystemGradientMode.Color: return new ParticleSystem.MinMaxGradient(f(m.color));
            case ParticleSystemGradientMode.TwoColors: return new ParticleSystem.MinMaxGradient(f(m.colorMin), f(m.colorMax));
            case ParticleSystemGradientMode.Gradient: return new ParticleSystem.MinMaxGradient(Map(m.gradient, f));
            case ParticleSystemGradientMode.TwoGradients: return new ParticleSystem.MinMaxGradient(Map(m.gradientMin, f), Map(m.gradientMax, f));
            case ParticleSystemGradientMode.RandomColor:
                var r = new ParticleSystem.MinMaxGradient(Map(m.gradient, f)); r.mode = ParticleSystemGradientMode.RandomColor; return r;
        }
        return m;
    }

    // Đổi màu cả hiệu ứng: màu hạt lúc sinh = màu chọn; màu theo thời gian, vật liệu = xám; đèn = màu chọn
    static void Recolor(GameObject go, Color target)
    {
        Func<Color, Color> tint = c => Tint(c, target);
        Func<Color, Color> gray = Gray;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.startColor = Map(main.startColor, tint);
            var col = ps.colorOverLifetime;
            if (col.enabled) col.color = Map(col.color, gray);
            var tr = ps.trails;
            // vệt lấy màu hạt thì vệt chỉ cần xám; không lấy màu hạt thì vệt tự nhuộm
            if (tr.enabled) tr.colorOverLifetime = Map(tr.colorOverLifetime, tr.inheritParticleColor ? gray : tint);
        }
        foreach (var r in go.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            var mats = r.materials;   // bản sao riêng của hiệu ứng này, không đụng vật liệu gốc
            foreach (var m in mats)
            {
                if (m == null) continue;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Gray(m.GetColor("_BaseColor")));
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Gray(m.GetColor("_EmissionColor")));
            }
            r.materials = mats;
        }
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.color = Tint(l.color, target);
    }

    // Làm đậm / nhạt màu cả hiệu ứng, giữ nguyên tông màu gốc: độ đậm (saturation) x k ở mọi lớp màu
    static void Saturate(GameObject go, float k)
    {
        Func<Color, Color> f = c =>
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            var o = Color.HSVToRGB(h, Mathf.Clamp01(s * k), v, true);
            o.a = c.a;
            return o;
        };
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            var main = ps.main;
            main.startColor = Map(main.startColor, f);
            var col = ps.colorOverLifetime;
            if (col.enabled) col.color = Map(col.color, f);
            var tr = ps.trails;
            if (tr.enabled) tr.colorOverLifetime = Map(tr.colorOverLifetime, f);
        }
        foreach (var r in go.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            var mats = r.materials;
            foreach (var m in mats)
            {
                if (m == null) continue;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", f(m.GetColor("_BaseColor")));
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", f(m.GetColor("_EmissionColor")));
            }
            r.materials = mats;
        }
        foreach (var l in go.GetComponentsInChildren<Light>(true)) l.color = f(l.color);
    }

    // ===================== CẦU LỬA (gói Real Spells Demo) =====================
    // Bắn theo hướng chấm ngắm, từ trên đầu, bay vòng cung như vật ném (trọng lực Physics.gravity).
    // Sạc càng lâu (0..1) thì phóng càng nhanh (bay xa), quả càng to, sát thương + vùng nổ càng lớn.
    // Mình tự tính đường bay trước (ThrowAim.Simulate) -> biết chỗ rơi + thời gian bay -> đưa cho SpellPlayer của gói
    // bay đúng đường parabol đó (đường của gói = dây cung + độ vồng arc·4u(1-u), bay đều theo dây cung: đúng là parabol
    // khi arc = g·T²/8 và tốc độ = dây cung / T). Gói lo hình: gom lửa ~0.35s -> bay -> nổ + đèn + âm thanh.
    // Sát thương do máy người bắn tính lúc chạm (Contacted); máy khác chỉ thấy hình.
    void LaunchFireball(float charge)
    {
        if (comboFireball == null || fireOrigin == null) return;

        // Mana: tốn comboFireMana x (1 + độ sạc) -> sạc đầy x2. Thiếu thì giảm độ sạc cho vừa; không đủ mức thường thì thôi bắn
        if (mana == null) mana = GetComponent<Mana>();
        if (mana != null && comboFireMana > 0f)
        {
            charge = Mathf.Min(charge, Mathf.Clamp01(mana.Current / comboFireMana - 1f));   // độ sạc trả nổi
            if (!mana.TrySpend(comboFireMana * (1f + charge))) return;   // không đủ cả mức thường: không bắn, thanh mana nháy đỏ
        }
        PlaceFireOrigin();
        Vector3 origin = fireOrigin.position;
        Vector3 vel = AimDirection() * Mathf.Lerp(fireSpeedMin, fireSpeedMax, charge);

        float dt = Time.fixedDeltaTime;
        var pts = new Vector3[Mathf.Clamp(Mathf.CeilToInt(fireMaxFlight / dt) + 1, 2, 1000)];
        int n = ThrowAim.Simulate(origin, vel, transform, pts, out _, out _, out _);
        Vector3 end = pts[n - 1];
        float flight = Mathf.Max(0.05f, (n - 1) * dt);

        CastFireball(end, flight, charge, true);
    }

    // Hướng bắn: từ camera qua chấm ngắm (giữa ngang, cao fireAimScreenY màn hình), rồi ngẩng thêm fireAimExtraRaise độ
    Vector3 AimDirection()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return Quaternion.AngleAxis(-fireAimExtraRaise, transform.right) * transform.forward;
        Vector3 dir = cam.ViewportPointToRay(new Vector3(0.5f, fireAimScreenY, 0f)).direction;
        return Quaternion.AngleAxis(-fireAimExtraRaise, cam.transform.right) * dir;   // quanh trục ngang camera, âm = ngẩng lên
    }

    // end = chỗ rơi, flight = thời gian bay (giây), charge = độ sạc 0..1
    void CastFireball(Vector3 end, float flight, float charge, bool local)
    {
        if (comboFireball == null || fireOrigin == null) return;
        var p = RealSpellsDemo.SpellPlayer.Cast(comboFireball, fireOrigin, end, transform);
        p.ignoreRoot = transform;   // bay xuyên qua người bắn
        float chord = Vector3.Distance(fireOrigin.position, end);
        p.speedOverride = Mathf.Max(0.5f, chord / flight);
        p.arcOverride = Physics.gravity.magnitude * flight * flight / 8f;
        // Độ to: nhân thêm vào cỡ gốc của prefab (pool dùng lại -> đặt lại mỗi lần)
        Vector3 baseScale = comboFireball.prefab != null ? comboFireball.prefab.transform.localScale : Vector3.one;
        p.transform.localScale = baseScale * Mathf.Lerp(1f, fireSizeMax, charge);
        if (local)
        {
            fireballCharge[p] = charge;
            p.Contacted += OnFireballContact;
            p.Finished += OnFireballFinished;
            // Gửi kèm độ sạc (%) + thời gian bay (ms) gộp vào 1 số: phần trăm * 10000 + ms
            int packed = Mathf.RoundToInt(charge * 100f) * 10000 + Mathf.Clamp(Mathf.RoundToInt(flight * 1000f), 0, 9999);
            FxEvent?.Invoke(FxFireball, packed, end, Quaternion.identity);
        }
    }

    void OnFireballContact(RealSpellsDemo.SpellPlayer p, Vector3 point)
    {
        p.Contacted -= OnFireballContact;   // phép dùng lại (pool) -> bỏ đăng ký
        fireballCharge.TryGetValue(p, out float c);
        fireballCharge.Remove(p);
        float radius = comboFireRadius * Mathf.Lerp(1f, fireSizeMax, c);
        Damage(Physics.OverlapSphere(point, radius, hitMask, QueryTriggerInteraction.Collide), null, point,
               Mathf.Lerp(comboFireDamage, comboFireDamageMax, c));
    }

    void OnFireballFinished(RealSpellsDemo.SpellPlayer p)
    {
        p.Contacted -= OnFireballContact;
        p.Finished -= OnFireballFinished;
        fireballCharge.Remove(p);
    }

    // Chấm ngắm trắng nhỏ: chỉ máy mình, chỉ lúc đang chém / sạc combo (+ crosshairHold giây sau)
    void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Time.time > crosshairUntil || GameManager.IsPaused) return;
        if (combat == null || !combat.enabled || !PlayerIdentity.IsLocalObject(combat) || comboFireball == null) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        float x = Screen.width * 0.5f, y = Screen.height * (1f - fireAimScreenY);   // GUI: y tính từ trên xuống
        float d = crosshairSize * Screen.height / 1080f;
        var tex = NetworkPlayer.SoftDotTexture();
        var old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.5f);   // viền tối mờ để thấy trên nền sáng
        GUI.DrawTexture(new Rect(x - d, y - d, d * 2f, d * 2f), tex);
        GUI.color = new Color(1f, 1f, 1f, 0.95f);
        GUI.DrawTexture(new Rect(x - d * 0.5f, y - d * 0.5f, d, d), tex);
        GUI.color = old;
    }

    // Sạc nhát chém combo: hiệu ứng lặp ở đầu trượng + quả cầu nhỏ trên đầu to dần (tới khi thả phím)
    void StartComboCharge(bool send)
    {
        StopComboCharge(false);
        comboCharging = true;
        chargeBegin = Time.time;
        comboCharge = SpawnAtStaff(comboChargeEffect, comboChargeScale);
        if (comboCharge != null) SetupCharge(comboCharge, comboChargeCut, true, comboChargeRecolor, comboChargeColor, 1f);
        comboChargeAudio = LoopAtStaff(comboChargeSound, comboChargeVolume);
        if (fireOrbEffect != null && fireOrigin != null)
        {
            fireOrb = Instantiate(fireOrbEffect, fireOrigin.position, fireOrigin.rotation, fireOrigin);
            fireOrb.transform.localScale = Vector3.one * fireOrbScaleMin;
            SetupCharge(fireOrb, comboChargeCut, true, false, Color.white, 1f);
        }
        if (send) FxEvent?.Invoke(FxComboChargeStart, -1, Vector3.zero, Quaternion.identity);
    }

    void StopComboCharge(bool send)
    {
        if (!comboCharging) return;
        comboCharging = false;
        lastCharge = ComboCharge01;
        FadeOut(comboCharge);
        FadeOut(fireOrb);
        comboCharge = fireOrb = null;
        StopLoopSound(ref comboChargeAudio);
        if (send) FxEvent?.Invoke(FxComboChargeStop, -1, Vector3.zero, Quaternion.identity);
    }

    void StopCharge(bool send)
    {
        if (charge == null) return;
        FadeOut(charge);
        charge = null;
        StopLoopSound(ref chargeAudio);
        if (send) FxEvent?.Invoke(FxChargeStop, -1, Vector3.zero, Quaternion.identity);
    }

    Blast SpawnBlast(Spell s, Vector3 pos, bool remote)
    {
        if (s.effect == null) return null;
        var go = Instantiate(s.effect, pos, Quaternion.identity);
        go.transform.localScale = Vector3.one * s.effectScale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        if (s.recolorEffect) Recolor(go, s.effectColor);
        var b = new Blast { spell = s, go = go, root = go.GetComponent<ParticleSystem>(), remote = remote, rain = s.meteorRain, damage = s.damage };
        if (b.root == null) b.root = go.GetComponentInChildren<ParticleSystem>();
        if (remote && s.meteorRain)
        {
            // Máy khác, mưa thiên thạch: viên đá hiện ngay ở chỗ dừng rồi chạy chuỗi Rain như máy chủ nhân vật
            b.root.Simulate(s.markerPause, true, true);
            b.root.Pause(true);
            b.t = s.markerPause;
            b.paused = b.released = true;
            StartCoroutine(Rain(b));
        }
        else if (remote)
        {
            // Máy khác: bắt đầu từ chỗ dấu ngắm dừng, chạy thẳng tới lúc nổ
            b.root.Simulate(s.markerPause, true, true);
            b.root.Play(true);
            b.t = s.markerPause;
            b.released = true;
        }
        else
        {
            b.root.Play(true);
            if (combat.SkillReleased) Release(b);   // thả phím trước khi dấu ngắm hiện -> bắn luôn
        }
        blasts.Add(b);
        return b;
    }

    void SpawnLine(Spell s, Vector3 pos, Quaternion rot)
    {
        if (s.effect == null) return;
        var go = Instantiate(s.effect, pos, rot);
        go.transform.localScale = Vector3.one * s.effectScale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        if (s.recolorEffect) Recolor(go, s.effectColor);
        var root = go.GetComponent<ParticleSystem>();
        if (root != null) root.Play(true);
        Destroy(go, 4f);
    }

    // Phát castSound castRepeat lần chồng lên nhau, mỗi lần cách castRepeatInterval, lần sau xa hơn dọc đường
    // và to hơn: từ castVolumeStart x castVolume lên đủ castVolume ở lần cuối
    System.Collections.IEnumerator LineSounds(Spell s, Vector3 pos, Vector3 fwd)
    {
        int n = Mathf.Max(1, s.castRepeat);
        for (int i = 0; i < n; i++)
        {
            if (i > 0)   // khoảng chờ đổi dần từ castRepeatInterval (đầu) tới castRepeatIntervalEnd (cuối)
                yield return new WaitForSeconds(Mathf.Lerp(s.castRepeatInterval, s.castRepeatIntervalEnd, n <= 2 ? 0f : (i - 1) / (float)(n - 2)));
            float k = n == 1 ? 1f : i / (float)(n - 1);
            float along = n == 1 ? 0.4f : Mathf.Lerp(0.15f, 0.9f, k);
            PlaySound(s.castSound, pos + fwd * (s.length * along), s.castVolume * Mathf.Lerp(s.castVolumeStart, 1f, k), false);
        }
    }

    void UpdateBlasts()
    {
        for (int i = blasts.Count - 1; i >= 0; i--)
        {
            var b = blasts[i];
            if (b.go == null) { blasts.RemoveAt(i); continue; }
            if (!b.paused) b.t += Time.deltaTime;
            if (b.rain)
            {
                // Viên đá mưa thiên thạch: luôn dừng ở chỗ lơ lửng, không tự rơi / nổ (Rain xóa nó)
                if (!b.paused && b.t >= b.spell.markerPause) { b.paused = true; b.root.Pause(true); }
                continue;
            }
            if (b.released && !b.burst && b.t >= b.spell.burstTime)
            {
                b.burst = true;
                if (!b.remote) DamageAround(b.spell, b.go.transform.position, b.damage);
                if (b.drop)
                {
                    ShakeNear(b.spell, b.go.transform.position);   // cả máy khác cũng rung nếu đứng gần
                    var snd = b.spell.impactSounds;
                    if (snd != null && snd.Length > 0)
                        PlaySound(snd[UnityEngine.Random.Range(0, snd.Length)], b.go.transform.position, b.spell.impactVolume, false);
                }
            }
            if (b.burst && b.t >= b.spell.burstTime + 3f) { Destroy(b.go); blasts.RemoveAt(i); }
        }
    }

    void UpdateLines()
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            var l = lines[i];
            l.timer -= Time.deltaTime;
            if (l.timer > 0f) continue;
            lines.RemoveAt(i);
            // Vùng trúng: hình quạt trước mặt (dài length, nửa góc coneHalfAngle) + dải rộng radius dọc đường giữa
            var inside = new List<Collider>();
            foreach (var c in Physics.OverlapSphere(l.origin, l.spell.length + 1f, hitMask, QueryTriggerInteraction.Collide))
            {
                Vector3 p = c.bounds.ClosestPoint(l.origin) - l.origin; p.y = 0f;
                float along = Vector3.Dot(p, l.dir);
                if (along < -0.3f || along > l.spell.length) continue;
                float side = (p - l.dir * along).magnitude;
                float angle = Vector3.Angle(l.dir, p);
                if (side <= l.spell.radius || angle <= l.spell.coneHalfAngle) inside.Add(c);
            }
            Damage(inside.ToArray(), l.spell, l.origin);
        }
    }

    // ===================== SÁT THƯƠNG =====================

    void DamageAround(Spell s, Vector3 center, float damage)
    {
        Damage(Physics.OverlapSphere(center + Vector3.up * 0.5f, s.radius, hitMask, QueryTriggerInteraction.Collide), s, center, damage);
    }

    // Trúng mọi quái trong cols (mỗi con 1 lần, bỏ qua mình + người chơi). s = null: không hiện hitEffect, phải truyền damage
    void Damage(Collider[] cols, Spell s, Vector3 from, float damage = -1f)
    {
        if (damage < 0f) damage = s.damage;
        if (combat == null) return;
        var done = new HashSet<IHittable>();
        foreach (var c in cols)
        {
            if (c == null || c.transform.IsChildOf(transform)) continue;
            var h = c.GetComponentInParent<IHittable>();
            if (h == null || h is PlayerCombat || done.Contains(h)) continue;   // mỗi mục tiêu trúng 1 lần, không trúng người chơi
            done.Add(h);
            combat.SpellHit(h, c.bounds.ClosestPoint(from), damage);
            if (s == null) continue;   // phép không có hiệu ứng trúng riêng (cầu lửa: gói tự có vụ nổ)
            // hiệu ứng trúng ở giữa thân con quái (tâm khối va chạm của nó)
            Vector3 at = c.bounds.center;
            SpawnHit(s, at);
            FxEvent?.Invoke(FxHit, s.skillIndex, at, Quaternion.identity);
        }
    }

    // Hiệu ứng trúng: chạy 1 lần (tắt lặp của prefab demo), tự xóa sau 3s
    void SpawnHit(Spell s, Vector3 pos)
    {
        PlaySound(s.hitSound, pos, s.hitVolume, false);
        if (s.hitEffect == null) return;
        var go = Instantiate(s.hitEffect, pos, Quaternion.identity);
        go.transform.localScale = Vector3.one * s.hitEffectScale;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
        {
            ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
        var root = go.GetComponent<ParticleSystem>();
        if (root != null) root.Play(true);
        else foreach (var ps in go.GetComponentsInChildren<ParticleSystem>()) ps.Play();
        Destroy(go, 3f);
    }

    // ===================== NGẮM =====================

    // Chỗ camera đang nhắm (trên mặt đất), không xa quá maxRange tính từ người
    Vector3 ComputeAim(Spell s)
    {
        Vector3 origin = transform.position;
        if (cam == null) cam = Camera.main;
        Vector3 point = origin + transform.forward * 8f;
        if (cam != null)
        {
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            float camDist = Vector3.Distance(cam.transform.position, origin);
            float maxDist = camDist + s.maxRange + 5f;
            point = ray.GetPoint(camDist + s.maxRange);
            int n = Physics.RaycastNonAlloc(ray, rayHits, maxDist, aimMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = rayHits[i];
                if (h.transform.IsChildOf(transform)) continue;   // bỏ qua chính mình
                if (h.distance < best) { best = h.distance; point = h.point; }
            }
        }
        Vector3 flat = point - origin; flat.y = 0f;
        if (flat.magnitude > s.maxRange) flat = flat.normalized * s.maxRange;
        if (flat.magnitude < 1.5f) { Vector3 f = transform.forward; f.y = 0f; flat = f.normalized * 1.5f; }
        Vector3 p = origin + flat;
        p.y = point.y;
        // hạ xuống mặt đất ngay dưới (nhắm vào tường / quái thì nổ dưới chân chỗ đó)
        Vector3 top = p + Vector3.up * 4f;
        int m = Physics.RaycastNonAlloc(top, Vector3.down, rayHits, 40f, aimMask, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        Vector3 ground = p;
        for (int i = 0; i < m; i++)
        {
            var h = rayHits[i];
            if (h.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<IHittable>() != null) continue;   // không đứng trên đầu quái
            if (h.distance < nearest) { nearest = h.distance; ground = h.point; }
        }
        return ground;
    }

    // ===================== MÁY KHÁC =====================

    /// <summary>Con rối: hiện hiệu ứng mà chủ nhân vật vừa làm trên máy họ (không tính sát thương).</summary>
    public void PlayRemoteFx(byte kind, int skill, Vector3 pos, Quaternion rot)
    {
        var s = SpellFor(skill);
        switch (kind)
        {
            case FxChargeStart: if (s != null) StartCharge(s, false); break;
            case FxChargeStop: StopCharge(false); break;
            case FxBlast: if (s != null) SpawnBlast(s, pos, true); break;
            case FxLine: if (s != null) SpawnLine(s, pos, rot); break;
            case FxHit: if (s != null) SpawnHit(s, pos); break;
            case FxCastSound: if (s != null && s.castSound != null) StartCoroutine(LineSounds(s, pos, rot * Vector3.forward)); break;
            case FxComboChargeStart: StartComboCharge(false); break;
            case FxComboChargeStop: StopComboCharge(false); break;
            case FxFireball:   // skill = độ sạc % * 10000 + thời gian bay ms (xem CastFireball)
                CastFireball(pos, Mathf.Max(0.05f, (skill % 10000) / 1000f), (skill / 10000) / 100f, false); break;
        }
    }
}
