using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Phần "bầy đàn" của AI quái (cùng class TrainingDummy, chỉ tách file cho dễ đọc):
///
/// 1. GỌI ĐỒNG ĐỘI
///    - Con nào TỰ NHÌN THẤY người chơi -> hô to: mọi con trong Call Range (lớn) nghe thấy.
///    - Con nghe thấy (chưa tự thấy người chơi) -> thanh nghi ngờ gần đầy, CHẠY tới chỗ được báo
///      (vị trí người chơi lệch ngẫu nhiên vài mét, mỗi con một chỗ -> không bu vào 1 điểm),
///      và sau Relay Delay giây thì hô tiếp cho những con bên cạnh trong Relay Range (nhỏ).
///      Con được gọi tiếp lại hô tiếp trong Relay Range... (dây chuyền). Mỗi lần hô có 1 mã số,
///      con nào nghe mã đó rồi thì bỏ qua -> không gọi vòng vòng mãi.
///    - Tới nơi mà tự thấy người chơi -> phát hiện, lại hô to. Không thấy -> nguôi dần, về đi tuần.
///
/// 2. ĐÁNH HỘI ĐỒNG – XẾP THEO VÒNG
///    - TRUY ĐUỔI: đã phát hiện nhưng còn xa (hơn Battle Range) -> chạy thẳng tới người chơi.
///    - GIAO CHIẾN: tới gần và thấy người chơi -> vào đội hình:
///        + Max Attackers con (mặc định 2) có "lượt": áp sát và đánh.
///        + Các con còn lại xếp vào các VÒNG quanh người chơi, càng xa càng đông:
///            vòng 1 = 6m (5 con), vòng 2 = 9m (10 con), vòng 3 = 12m (15 con)...
///          Con gần người chơi hơn được vòng trong. Mỗi con đứng một góc ngẫu nhiên trên vòng của nó.
///        + Mỗi vòng là một VÀNH ĐAI (± Ring Band). Đã đứng trong vành đai thì đứng yên, chỉ xoay mặt;
///          người chơi đi xa quá thì tiến lại, người chơi tiến tới thì KHÔNG lùi.
///    - NGƯỜI CHƠI CHỌN ĐỐI THỦ: con đang bị khóa mục tiêu, hoặc con người chơi đi thẳng tới
///      (đứng trước mặt, trong Focus Range) được ưu tiên lượt đánh; con có lượt ở xa nhất nhường lại.
///    - Vòng được xếp lại khi: có con vào / ra trận, đổi người có lượt, hoặc mỗi Reposition Interval giây.
/// </summary>
public partial class TrainingDummy
{
    [Header("Gọi đồng đội")]
    [Tooltip("Tắt = con này không gọi ai, cũng không nghe ai gọi")]
    public bool callForHelp = true;
    [Tooltip("Tự nhìn thấy người chơi: hô gọi mọi đồng đội trong bán kính này (m)")]
    public float callRange = 18f;
    [Tooltip("Được gọi: hô tiếp cho đồng đội bên cạnh trong bán kính này (m). Nên nhỏ để không kéo cả bản đồ.")]
    public float relayRange = 9f;
    [Tooltip("Được gọi bao lâu (giây) thì mới hô tiếp")]
    public float relayDelay = 0.6f;
    [Tooltip("Đang thấy người chơi: bao lâu (giây) hô lại 1 lần để báo vị trí mới")]
    public float callCooldown = 5f;
    [Tooltip("Vị trí được báo lệch khỏi người chơi một khoảng ngẫu nhiên từ Min tới đây (m)")]
    public float reportSpread = 4f;
    public float reportSpreadMin = 1.5f;
    [Tooltip("Được gọi: thanh nghi ngờ nhảy lên ít nhất mức này")]
    [Range(0f, 1f)] public float calledSuspicion = 0.9f;

    [Header("Đánh hội đồng – xếp theo vòng")]
    [Tooltip("Bật = xếp vòng + chia lượt đánh. Tắt = con nào cũng lao thẳng vào đánh như cũ.")]
    public bool crowdControl = true;
    // Số con thường được lao vào đánh MỘT người chơi cùng lúc =
    //   max(Min Attackers, làm tròn xuống(số con đang vây người đó × phần trăm)),
    //   phần trăm = Attacker Percent + Attacker Percent Per Player × (số người chơi − 1): 1 người 30%, 2 người 40%, 3 người 50%, 4 người 60%.
    // Dụ được càng nhiều quái thì càng nhiều con lao vào cùng lúc. Boss có lượt riêng, không tính.
    [Tooltip("Tối thiểu bao nhiêu con được lao vào đánh một người chơi cùng lúc")]
    [UnityEngine.Serialization.FormerlySerializedAs("maxAttackers")]
    public int minAttackers = 2;
    [Tooltip("Phần trăm số con đang vây một người được lao vào đánh cùng lúc (khi chơi 1 người). 0.3 = 30%")]
    [Range(0f, 1f)] public float attackerPercent = 0.3f;
    [Tooltip("Mỗi người chơi thêm trong phòng thì phần trăm trên tăng thêm ngần này. 0.1 = +10%")]
    [Range(0f, 0.5f)] public float attackerPercentPerPlayer = 0.1f;

    /// <summary>Bầy 'fighters' (đang vây 1 người) được bao nhiêu con thường lao vào đánh cùng lúc.</summary>
    static int AttackerLimit()
    {
        var cfg = fighters[0];
        int players = Mathf.Max(1, PlayerIdentity.All.Count);
        float pct = Mathf.Clamp01(cfg.attackerPercent + cfg.attackerPercentPerPlayer * (players - 1));
        int normal = 0;
        foreach (var e in fighters) if (!e.HasOwnAttackSlot) normal++;
        // Làm tròn XUỐNG (cộng 0.001 để 10 con x 30% = 3, không bị sai số tụt thành 2)
        return Mathf.Max(Mathf.Max(1, cfg.minAttackers), Mathf.FloorToInt(normal * pct + 0.001f));
    }
    [Tooltip("Cách người chơi gần hơn ngần này (m) và đang thấy người chơi -> GIAO CHIẾN (vào đội hình). " +
             "Xa hơn (vòng của mình + 3m đệm) -> quay lại TRUY ĐUỔI (chạy thẳng tới).")]
    public float battleRange = 10f;
    [Tooltip("Bán kính vòng 1 (m), vòng ngay sau những con đang đánh")]
    public float firstRingRadius = 6f;
    [Tooltip("Mỗi vòng sau xa hơn vòng trước ngần này (m): 6, 9, 12...")]
    public float ringSpacing = 3f;
    // Vòng 1 (6m) dành cho những con ĐANG CÓ LƯỢT ĐÁNH (không giới hạn, số con theo % ở trên).
    // Con chờ lượt xếp từ vòng 'waitStartRing' (vòng 2 = 9m) ra ngoài: 10, 17, 24... con.
    [Tooltip("Con chờ lượt bắt đầu xếp từ vòng mấy (vòng 1 để trống cho con đang đánh)")]
    [Min(1)] public int waitStartRing = 2;
    [Tooltip("Vòng chờ đầu tiên (vòng 2) chứa mấy con")]
    public int firstRingSize = 10;
    [Tooltip("Mỗi vòng chờ sau chứa thêm ngần này con: 10, 17, 24...")]
    public int ringSizeStep = 7;
    // Mỗi con chờ đứng ở một khoảng cách NGẪU NHIÊN trong dải của vòng nó (không đứng đúng trên vạch):
    //   vòng chờ đầu: Wait Min Distance (6m) .. bán kính vòng đó (9m); vòng sau: bán kính vòng trước .. bán kính vòng này (9-12m, 12-15m...).
    [Tooltip("Con chờ đứng gần người chơi nhất là bao nhiêu (m), mép trong của vòng chờ đầu. " +
             "Không gần hơn tầm đánh của chính con đó + 0.5m (đứng trong tầm là nó tự chém).")]
    public float waitMinDistance = 6f;
    [Tooltip("Vành đai: đứng lệch khỏi chỗ của mình không quá ngần này (m) thì coi như đúng chỗ, đứng yên")]
    public float ringBand = 1.5f;
    [Tooltip("Bao lâu (giây) thì xếp lại vòng theo khoảng cách hiện tại")]
    public float repositionInterval = 10f;
    [Tooltip("Người chơi đi thẳng tới con quái trong khoảng này (m) thì con đó được ưu tiên lượt đánh")]
    public float focusRange = 4f;
    [Tooltip("\"Đi thẳng tới\" = con quái lệch khỏi hướng mặt người chơi không quá ngần này (độ)")]
    public float focusAngle = 35f;
    [Tooltip("Hai con cùng vòng đứng cách nhau ít nhất ngần này (m)")]
    public float minSeparation = 2.5f;

    /// <summary>Có con vừa hô gọi đồng đội: (vị trí con hô, bán kính, true = hô to vì tự thấy người chơi).</summary>
    public static event Action<Vector3, float, bool> OnCall;

    /// <summary>Con này đang có lượt lao vào đánh không.</summary>
    public bool HasAttackToken => hasAttackToken;
    /// <summary>Đang giao chiến (đã tới gần người chơi, vào đội hình).</summary>
    public bool IsInBattle => inBattle;
    /// <summary>Vòng đang đứng (0 = đang có lượt đánh / chưa vào đội hình, 1 = vòng trong cùng...).</summary>
    public int RingIndex => hasAttackToken ? 0 : ringIndex;
    /// <summary>Bán kính vòng thứ n (n >= 1).</summary>
    public float RingRadius(int n) => firstRingRadius + Mathf.Max(0, n - 1) * ringSpacing;

    // Danh sách mọi con quái đang bật (thêm / bớt ở OnEnable / OnDisable)
    static readonly List<TrainingDummy> all = new List<TrainingDummy>();
    static int callCounter;          // mã số lần hô (mỗi lần hô to tăng 1)
    static int formationFrame = -1;  // frame đã xếp đội hình (mỗi frame chỉ xếp 1 lần)
    // Theo từng người chơi đang bị đánh:
    static readonly Dictionary<PlayerCombat, float> nextFormationTime = new Dictionary<PlayerCombat, float>(); // lúc xếp lại vòng theo định kỳ
    static readonly Dictionary<PlayerCombat, int> lastBattleCount = new Dictionary<PlayerCombat, int>();       // số con trong trận lần xếp trước (đổi -> xếp lại)
    static readonly List<TrainingDummy> allFighters = new List<TrainingDummy>();   // mọi con đang giao chiến
    static readonly List<PlayerCombat> targetsInFight = new List<PlayerCombat>();  // những người chơi đang bị đánh
    static readonly List<PlayerCombat> staleTargets = new List<PlayerCombat>();    // (tạm) người chơi không còn ai đánh
    static readonly List<TrainingDummy> fighters = new List<TrainingDummy>();      // bầy đang đánh 1 người (đang xếp)
    static readonly List<TrainingDummy> waiters = new List<TrainingDummy>();

    // Project tắt Domain Reload -> tự dọn biến static mỗi lần bấm Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetGroupStatics()
    {
        all.Clear();
        callCounter = 0;
        formationFrame = -1;
        nextFormationTime.Clear();
        lastBattleCount.Clear();
        allFighters.Clear();
        targetsInFight.Clear();
        OnCall = null;
    }

    int heardCallId = -1;            // mã lần hô gần nhất đã nghe
    float nextCallTime;              // lúc được hô to lần kế tiếp
    float relayAt = -1f;             // lúc hô tiếp cho con bên cạnh (-1 = không có)
    Vector3 relayPlayerPos;          // vị trí người chơi được báo (để báo tiếp)
    int relayCallId;
    bool investigateRun;             // được gọi -> chạy tới chỗ được báo (thay vì đi bộ)
    Vector3 searchOffset;            // độ lệch riêng khi lùng sục chỗ thấy người chơi lần cuối
    bool hasAttackToken;             // đang có lượt lao vào đánh
    bool inBattle;                   // đang giao chiến
    bool slotReady;                  // đã được xếp vòng
    int ringIndex;                   // vòng được xếp (1, 2, 3...)
    float ringAngle;                 // góc đứng trên vòng (độ, quanh người chơi, theo hướng cố định trên bản đồ)
    float ringDist;                  // khoảng cách tới người chơi (ngẫu nhiên trong dải của vòng)
    bool ringMoveRequired;           // vừa được xếp chỗ mới -> phải đi tới tận chỗ (sau đó chỉ tiến lại khi người chơi đi xa)
    bool ringPathSet;                // đã ra lệnh tìm đường tới chỗ mới chưa (để không nhầm đường đi cũ là "kẹt")

    // ===================== GỌI ĐỒNG ĐỘI =====================

    // Gọi mỗi frame trong UpdateMovement (sau khi đã biết có thấy người chơi không)
    void UpdateCalls()
    {
        if (!callForHelp) { relayAt = -1f; return; }

        // Tự thấy người chơi -> hô to (và hô lại mỗi callCooldown giây để báo vị trí mới)
        if (aggro && seesPlayer && Time.time >= nextCallTime)
        {
            nextCallTime = Time.time + callCooldown;
            int id = ++callCounter;
            heardCallId = id;   // tiếng hô của chính mình thì không cần nghe lại
            CallAllies(target.transform.position, callRange, id, true);
        }

        // Được gọi một lúc rồi -> hô tiếp cho mấy con bên cạnh (nếu chưa tự phát hiện người chơi)
        if (relayAt > 0f && Time.time >= relayAt)
        {
            relayAt = -1f;
            if (!aggro) CallAllies(relayPlayerPos, relayRange, relayCallId, false);
        }
    }

    void CallAllies(Vector3 playerPos, float range, int id, bool loud)
    {
        OnCall?.Invoke(transform.position, range, loud);
        foreach (var other in all)
        {
            if (other == this || other.IsDead || other.IsAsleep || !other.aiEnabled) continue;
            if (Vector3.Distance(transform.position, other.transform.position) > range) continue;
            other.ReceiveCall(playerPos, id);
        }
    }

    // Nghe đồng đội hô: người chơi đang ở quanh 'playerPos'
    void ReceiveCall(Vector3 playerPos, int id)
    {
        if (!callForHelp || id == heardCallId) return;
        heardCallId = id;

        if (aggro)
        {
            // Đang truy đuổi mà mất dấu -> cập nhật chỗ cần lùng sục
            if (!seesPlayer) { lastSeenPosition = playerPos; lastSeenTime = Time.time; }
            return;
        }
        // Chưa phát hiện: nghi ngờ gần đầy, chạy tới chỗ được báo (lệch ngẫu nhiên, mỗi con một chỗ)
        Suspicion = Mathf.Max(Suspicion, calledSuspicion);
        NoticeSomething(playerPos + RandomSpread());
        goingToInvestigate = true;
        investigateRun = true;
        // Một lúc sau hô tiếp cho mấy con bên cạnh
        relayAt = Time.time + relayDelay;
        relayPlayerPos = playerPos;
        relayCallId = id;
    }

    // Một điểm lệch ngẫu nhiên theo chiều ngang, cách gốc từ reportSpreadMin tới reportSpread mét
    Vector3 RandomSpread()
    {
        float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        float r = UnityEngine.Random.Range(reportSpreadMin, Mathf.Max(reportSpreadMin, reportSpread));
        return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
    }

    // ===================== ĐÁNH HỘI ĐỒNG – XẾP THEO VÒNG =====================

    // Truy đuổi <-> giao chiến. Ra khỏi trận khi xa hơn vòng của mình + 3m (vòng ngoài có thể xa hơn Battle Range).
    void UpdateBattleState(float dist)
    {
        if (!inBattle && seesPlayer && dist <= battleRange)
        {
            inBattle = true;
            slotReady = false;   // chờ được xếp vòng
        }
        else if (inBattle && dist > Mathf.Max(battleRange, slotReady ? RingRadius(ringIndex) : 0f) + 3f)
        {
            inBattle = false;
            hasAttackToken = false;
            slotReady = false;
        }
    }

    bool CanHoldToken => state != DummyState.Stunned && state != DummyState.Grabbed;

    // Xếp đội hình cho cả bầy (chỉ chạy 1 lần mỗi frame, con nào gọi trước thì con đó xếp cho cả bầy).
    // Nhiều người chơi: chia bầy theo người chơi mà mỗi con đang nhắm, mỗi người chơi có lượt đánh + vòng chờ RIÊNG
    // (số con đánh cùng lúc tính theo từng người, xem AttackerLimit).
    static void UpdateFormation()
    {
        if (formationFrame == Time.frameCount) return;
        formationFrame = Time.frameCount;

        allFighters.Clear();
        targetsInFight.Clear();
        foreach (var e in all)
        {
            bool inFight = e.aggro && e.inBattle && e.crowdControl && !e.IsDead && !e.IsAsleep && e.target != null;
            if (inFight)
            {
                allFighters.Add(e);
                if (!targetsInFight.Contains(e.target)) targetsInFight.Add(e.target);
            }
            else { e.hasAttackToken = false; e.slotReady = false; }
        }

        // Người chơi không còn ai đánh -> quên số liệu của người đó
        staleTargets.Clear();
        foreach (var p in lastBattleCount.Keys) if (!targetsInFight.Contains(p)) staleTargets.Add(p);
        foreach (var p in staleTargets) { lastBattleCount.Remove(p); nextFormationTime.Remove(p); }

        foreach (var player in targetsInFight)
        {
            fighters.Clear();
            foreach (var e in allFighters) if (e.target == player) fighters.Add(e);
            UpdateGroup(player);
        }
    }

    // Chia lượt đánh + xếp vòng cho bầy đang đánh MỘT người chơi (danh sách 'fighters'):
    //   1. chia lượt đánh (ưu tiên con người chơi đang nhắm), 2. xếp các con còn lại vào vòng.
    static void UpdateGroup(PlayerCombat player)
    {
        fighters.Sort((a, b) => a.DistanceToTarget().CompareTo(b.DistanceToTarget()));
        int max = AttackerLimit();
        lastBattleCount.TryGetValue(player, out int lastCount);
        bool changed = fighters.Count != lastCount;
        lastBattleCount[player] = fighters.Count;

        // ----- 1. Lượt đánh -----
        int holders = 0;
        foreach (var e in fighters)
        {
            if (e.hasAttackToken && !e.CanHoldToken) { e.hasAttackToken = false; changed = true; }   // choáng / bị tóm thì nhả lượt
            // Boss: luôn có lượt riêng, KHÔNG tính vào giới hạn -> quái thường vẫn có đủ lượt
            if (e.HasOwnAttackSlot)
            {
                if (!e.hasAttackToken && e.CanHoldToken) { e.hasAttackToken = true; changed = true; }
                continue;
            }
            if (e.hasAttackToken) holders++;
        }
        // Con người chơi đang nhắm tới: chưa có lượt thì giành lượt của con có lượt xa nhất (không đang vung đòn)
        var focus = FindFocus(player);
        if (focus != null && !focus.HasOwnAttackSlot && !focus.hasAttackToken && focus.CanHoldToken)
        {
            if (holders >= max)
                for (int i = fighters.Count - 1; i >= 0; i--)
                {
                    var h = fighters[i];
                    if (h.hasAttackToken && h != focus && !h.HasOwnAttackSlot && h.state != DummyState.Attacking) { h.hasAttackToken = false; holders--; break; }
                }
            if (holders < max) { focus.hasAttackToken = true; holders++; changed = true; }
        }
        // Còn chỗ -> con gần nhất chưa có lượt
        foreach (var e in fighters)
        {
            if (holders >= max) break;
            if (!e.HasOwnAttackSlot && !e.hasAttackToken && e.CanHoldToken) { e.hasAttackToken = true; holders++; changed = true; }
        }
        // Thừa lượt (vừa giảm Max Attackers) -> con xa nhất trả lại
        for (int i = fighters.Count - 1; i >= 0 && holders > max; i--)
            if (fighters[i].hasAttackToken && fighters[i] != focus && !fighters[i].HasOwnAttackSlot) { fighters[i].hasAttackToken = false; holders--; changed = true; }

        // ----- 2. Xếp vòng -----
        waiters.Clear();
        bool someoneUnplaced = false;
        foreach (var e in fighters)
            if (!e.hasAttackToken) { waiters.Add(e); if (!e.slotReady) someoneUnplaced = true; }
        nextFormationTime.TryGetValue(player, out float nextTime);
        if (changed || someoneUnplaced || Time.time >= nextTime)
            AssignRings(player);
    }

    // Con người chơi đang nhắm tới: con đang bị khóa mục tiêu, hoặc con đứng ngay trước mặt (gần nhất)
    static TrainingDummy FindFocus(PlayerCombat player)
    {
        var lockOn = player.GetComponent<LockOn>();
        if (lockOn != null && lockOn.Target != null && fighters.Contains(lockOn.Target)) return lockOn.Target;

        // "Đi thẳng tới" chỉ tính khi người chơi đang di chuyển hoặc đang chém (đứng yên quay mặt thì không giành lượt)
        var move = player.GetComponent<PlayerMovement>();
        bool acting = (move != null && move.HasMoveInput) || player.State == PlayerCombat.CombatState.Attacking;
        if (!acting) return null;

        TrainingDummy best = null;
        float bestDist = float.MaxValue;
        Vector3 facing = player.transform.forward; facing.y = 0f;
        foreach (var e in fighters)
        {
            Vector3 to = e.transform.position - player.transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d > e.focusRange || d >= bestDist) continue;
            if (Vector3.Angle(facing, to) > e.focusAngle) continue;
            best = e; bestDist = d;
        }
        return best;
    }

    // Xếp các con chờ vào vòng theo thứ tự gần -> xa: vòng 1 đủ chỗ thì sang vòng 2...
    // Con giữ nguyên vòng cũ thì giữ nguyên góc (không phải chạy); đổi vòng thì chọn góc ngẫu nhiên mới.
    static void AssignRings(PlayerCombat player)
    {
        if (waiters.Count == 0) return;
        Vector3 playerPos = player.transform.position;
        nextFormationTime[player] = Time.time + waiters[0].repositionInterval;

        int ring = Mathf.Max(1, waiters[0].waitStartRing), used = 0, capacity = Mathf.Max(1, waiters[0].firstRingSize);
        int step = Mathf.Max(0, waiters[0].ringSizeStep);
        for (int i = 0; i < waiters.Count; i++)
        {
            var e = waiters[i];
            if (used >= capacity) { ring++; used = 0; capacity += step; }
            used++;

            bool sameRing = e.slotReady && e.ringIndex == ring;
            e.ringIndex = ring;
            if (sameRing) continue;

            float outer = e.RingRadius(ring);
            float inner = Mathf.Min(e.RingBandInner(ring), outer - 0.5f);
            e.ringDist = UnityEngine.Random.Range(inner, outer);
            e.ringAngle = e.PickRingAngle(playerPos, ring);
            e.slotReady = true;
            e.ringMoveRequired = true;
            e.ringPathSet = false;
        }
    }

    // Mép trong của dải vòng 'ring': vòng chờ đầu = waitMinDistance (nhưng ngoài tầm đánh của mình), vòng sau = bán kính vòng trước
    float RingBandInner(int ring)
    {
        if (ring <= Mathf.Max(1, waitStartRing)) return Mathf.Max(waitMinDistance, attackRange + 0.5f);
        return RingRadius(ring - 1);
    }

    // Vị trí (trên mặt phẳng ngang, so với người chơi) của chỗ đứng theo góc + khoảng cách
    static Vector3 RingOffset(float angle, float dist)
    {
        float rad = angle * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad)) * dist;
    }

    // Chọn góc ngẫu nhiên (khoảng cách ringDist đã chọn trước), gần phía con quái đang đứng (đỡ phải chạy vòng qua người chơi),
    // và cách chỗ của các con chờ khác ít nhất minSeparation mét
    float PickRingAngle(Vector3 playerPos, int ring)
    {
        Vector3 me = transform.position - playerPos; me.y = 0f;
        float bearing = Mathf.Atan2(me.x, me.z) * Mathf.Rad2Deg;

        float pick = bearing;
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float spread = attempt < 6 ? 90f : 180f;   // thử gần chỗ đang đứng trước, không được thì nới ra
            pick = bearing + UnityEngine.Random.Range(-spread, spread);
            Vector3 mine = RingOffset(pick, ringDist);
            bool ok = true;
            // So với MỌI con chờ đã có chỗ (các dải sát nhau nên so cả con ở vòng khác)
            for (int j = 0; j < waiters.Count; j++)
            {
                var o = waiters[j];
                if (o == this || !o.slotReady) continue;
                if ((RingOffset(o.ringAngle, o.ringDist) - mine).sqrMagnitude < minSeparation * minSeparation) { ok = false; break; }
            }
            if (ok) break;
        }
        return pick;
    }

    // Hướng từ người chơi tới con quái này (trên mặt phẳng ngang)
    Vector3 DirFromPlayer()
    {
        Vector3 d = transform.position - target.transform.position; d.y = 0f;
        return d.sqrMagnitude > 0.001f ? d.normalized : -target.transform.forward;
    }

    // Chưa có lượt: giữ chỗ trên vòng của mình.
    //  - Vừa được xếp chỗ mới: đi tới tận chỗ.
    //  - Đã tới chỗ rồi: đứng yên trong vành đai, mặt nhìn người chơi. Người chơi đi XA quá vành đai -> tiến lại;
    //    người chơi tiến TỚI -> không lùi (nếu tới sát tầm chém thì Update tự cho chém).
    void HoldRing()
    {
        if (!slotReady) { StopMoving(); SetLoco("Idle"); FaceTarget(); return; }

        float radius = ringDist;   // khoảng cách riêng của con này (ngẫu nhiên trong dải vòng)
        Vector3 playerPos = target.transform.position;
        Vector3 spot = playerPos + RingOffset(ringAngle, radius);
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 2f, NavMesh.AllAreas)) spot = hit.position;

        Vector3 toSpot = spot - transform.position; toSpot.y = 0f;
        Vector3 fromPlayer = transform.position - playerPos; fromPlayer.y = 0f;
        float dist = fromPlayer.magnitude;

        if (ringMoveRequired && toSpot.magnitude <= 1f) ringMoveRequired = false;   // tới chỗ rồi
        bool tooFar = dist > radius + ringBand;
        // Đường tới chỗ bị chặn (chỗ nằm trên tường...): đi được tới đâu thì dừng ở đó
        bool stuck = ringMoveRequired && ringPathSet && !agent.pathPending && agent.remainingDistance < 0.3f && toSpot.magnitude > 1f;
        if (stuck) ringMoveRequired = false;

        if (ringMoveRequired || tooFar)
        {
            // Đi tới chỗ của mình (người chơi đi xa thì đi tới mép trong của vành đai)
            Vector3 dest = ringMoveRequired ? spot : playerPos + fromPlayer.normalized * radius;
            float travel = (dest - transform.position).magnitude;
            bool run = travel > engageRange;
            MoveTo(dest, run ? runSpeed : walkSpeed);
            if (ringMoveRequired) ringPathSet = true;
            SetLoco(run ? "Run" : "Walk");
            if (run) FaceMoveDirection(); else FaceTarget();
        }
        else
        {
            StopMoving();
            SetLoco("Idle");   // thủ thế chờ lượt
            FaceTarget();
        }
    }
}
