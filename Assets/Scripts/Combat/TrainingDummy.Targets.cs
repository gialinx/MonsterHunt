using UnityEngine;

/// <summary>
/// (partial) CHỌN MỤC TIÊU khi có nhiều người chơi (co-op).
/// Cả bộ AI (nhìn, nghe, đuổi, đánh, vòng vây...) vẫn làm việc với MỘT người chơi là 'target'.
/// File này chỉ quyết định 'target' là ai và đổi đúng lúc:
///   - CHƯA phát hiện: để mắt tới người "lộ" nhất (đang bị thấy > đang bị nghe). Không thấy / nghe ai thì giữ nguyên.
///   - ĐANG truy đuổi: GIỮ mục tiêu. Chỉ đổi khi:
///       + mục tiêu chết / chạy quá xa (loseRange) / đứng chỗ không tới được (mái nhà) mà có người khác đánh được;
///       + một người khác chém nó liên tiếp switchHitCount nhát trong switchHitWindow giây (bị đánh đau thì quay sang);
///       + đang CHẠY ĐUỔI mục tiêu (chưa vào tầm đánh) mà thấy / nghe một người khác GẦN HƠN (ít nhất switchCloserBy m)
///         và trong switchDistance (10m) -> quay sang người đó (tanker chặn đầu quái chạy nhanh).
///   - Bị chém khi chưa phát hiện ai: quay sang người vừa chém.
/// Chỉ có 1 người chơi thì không làm gì cả -> chơi một mình chạy y như cũ.
/// </summary>
public partial class TrainingDummy
{
    [Header("Nhiều người chơi (co-op)")]
    [Tooltip("Đang đánh người A mà người B chém liên tiếp ngần này nhát thì quay sang đánh B")]
    public int switchHitCount = 3;
    [Tooltip("... trong vòng ngần này giây")]
    public float switchHitWindow = 4f;
    [Tooltip("Đang chạy đuổi mục tiêu (chưa vào tầm đánh) mà thấy / nghe người chơi khác trong khoảng này (m) và gần hơn mục tiêu " +
             "thì quay sang người đó (tanker chặn đầu dụ quái). 0 = tắt")]
    public float switchDistance = 10f;
    [Tooltip("... người mới phải gần hơn mục tiêu cũ ít nhất ngần này (m), tránh quay qua quay lại khi 2 người xa ngang nhau")]
    public float switchCloserBy = 1f;
    [Tooltip("Luật 'đang chạy đuổi' ở trên: coi là đã vào tầm đánh khi mục tiêu cách gần hơn tầm đánh, nhưng tối đa ngần này (m). " +
             "Boss có đòn lao rất xa (WolfBoss 7m) nên nếu không giới hạn thì gần như lúc nào cũng 'trong tầm' và không bao giờ đổi")]
    public float switchChaseReachCap = 4f;
    [Tooltip("Bao lâu (giây) thì xem lại nên nhắm ai")]
    public float retargetInterval = 0.3f;

    float nextRetarget;
    PlayerCombat hitStreakFrom;   // người khác (không phải mục tiêu) đang chém mình
    int hitStreak;
    float hitStreakStart;

    /// <summary>Đổi mục tiêu sang người chơi p. Đang truy đuổi thì quên vị trí trong vòng vây / chuyện "không tới được" của người cũ.</summary>
    protected void SetTarget(PlayerCombat p)
    {
        if (p == null || p == target) return;
        bool hadTarget = target != null;
        target = p;
        var id = p.GetComponent<PlayerIdentity>();
        targetMovement = id != null ? id.Movement : p.GetComponent<PlayerMovement>();
        hitStreakFrom = null; hitStreak = 0;
        if (!hadTarget) return;

        // Đổi người: vòng vây / lượt đánh / "không tới được" là của người cũ -> làm lại từ đầu
        hasAttackToken = false;
        slotReady = false;
        inBattle = false;
        ResetUnreachable();
        if (aggro) { lastSeenPosition = p.transform.position; lastSeenTime = Time.time; }
    }

    /// <summary>Gọi đầu mỗi Update: xem có nên đổi mục tiêu không.</summary>
    void UpdateTargetChoice()
    {
        var players = PlayerIdentity.All;
        if (players.Count == 0) return;                       // scene cũ không có PlayerIdentity: giữ target gán sẵn
        if (players.Count == 1)
        {
            // Một người chơi: luôn là người đó (vd người chơi được sinh ra sau quái khi vào mạng)
            if (target == null || target != players[0].Combat) SetTarget(players[0].Combat);
            return;
        }
        if (target == null) { SetTarget(Nearest(null)); return; }
        if (Time.time < nextRetarget) return;
        nextRetarget = Time.time + retargetInterval;

        // Đang ngủ (ở xa): chỉ cần biết người gần nhất để tỉnh dậy đúng lúc, không tốn công nhìn / nghe
        if (IsAsleep) { var n = Nearest(null); if (n != null) SetTarget(n); return; }

        if (!aggro)
        {
            // Chưa phát hiện: nhắm người đang bị thấy (ưu tiên) / bị nghe, gần nhất.
            // Đang phớt lờ người trên mái (ignoreUnreachable) thì không tính người đó.
            PlayerCombat best = null;
            int bestRank = 0; float bestDist = float.MaxValue;
            foreach (var id in players)
            {
                var p = id.Combat;
                if (p == null || p.IsDead) continue;
                if (p == target && ignoreUnreachable) continue;
                Probe(p, out bool sees, out bool hears);
                int rank = sees ? 2 : hears ? 1 : 0;
                if (rank == 0) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (rank > bestRank || (rank == bestRank && d < bestDist)) { best = p; bestRank = rank; bestDist = d; }
            }
            if (best != null) SetTarget(best);
            else if (target.IsDead) SetTarget(Nearest(target));
            return;
        }

        // Đang truy đuổi: giữ mục tiêu, trừ khi mục tiêu "hỏng"
        float dist = DistanceToTarget();

        // Đang CHẠY ĐUỔI mục tiêu (chưa vào tầm đánh, không đang vung đòn) mà thấy / nghe một người khác
        // gần hơn (ít nhất switchCloserBy m) và trong switchDistance -> quay sang người đó.
        // Dùng để người chơi "tanker" chặn đầu quái chạy nhanh, dụ nó khỏi đồng đội.
        float attackReach = Mathf.Min(UsesCombos ? ComboApproachDistance() : attackRange * approachFactor, switchChaseReachCap);
        if (switchDistance > 0f && state == DummyState.Idle && !target.IsDead && dist > attackReach + 0.5f)
        {
            PlayerCombat closer = null; float closerDist = Mathf.Min(switchDistance, dist - switchCloserBy);
            foreach (var id in players)
            {
                var p = id.Combat;
                if (p == null || p == target || p.IsDead) continue;
                float d = Vector3.Distance(transform.position, p.transform.position);
                if (d > closerDist) continue;
                Probe(p, out bool sees, out bool hears);   // phải "phát hiện" được người đó (thấy / nghe)
                if (sees || hears) { closer = p; closerDist = d; }
            }
            if (closer != null) { SetTarget(closer); return; }
        }

        bool bad = target.IsDead || dist > loseRange || (playerUnreachable && unreachableTimer >= 0.8f);
        if (!bad) return;

        // Tìm người khác đánh được: đang thấy / nghe được, hoặc ở gần (trong tầm giao chiến)
        PlayerCombat other = null; float otherDist = float.MaxValue;
        foreach (var id in players)
        {
            var p = id.Combat;
            if (p == null || p == target || p.IsDead) continue;
            float d = Vector3.Distance(transform.position, p.transform.position);
            if (d > loseRange || d >= otherDist) continue;
            Probe(p, out bool sees, out bool hears);
            if (sees || hears || d <= battleRange) { other = p; otherDist = d; }
        }
        if (other != null) SetTarget(other);
        // Không có ai khác -> để AI cũ xử lý (mất dấu / đứng dưới mái rồi bỏ cuộc)
    }

    /// <summary>Bị người chơi 'attacker' chém trúng: chưa phát hiện thì quay sang người đó; đang đánh người khác thì đếm nhát.</summary>
    void NoteHitFrom(Transform attacker)
    {
        if (attacker == null) return;
        var p = attacker.GetComponentInParent<PlayerCombat>();
        if (p == null || p == target) { hitStreakFrom = null; hitStreak = 0; return; }

        if (!aggro || target == null || target.IsDead) { SetTarget(p); return; }

        // Đang đánh người khác: đếm số nhát liên tiếp của người này
        if (hitStreakFrom != p || Time.time - hitStreakStart > switchHitWindow)
        {
            hitStreakFrom = p; hitStreak = 0; hitStreakStart = Time.time;
        }
        hitStreak++;
        if (hitStreak >= switchHitCount) SetTarget(p);
    }

    // Người chơi còn sống gần nhất (trừ 'except'); không có thì trả về null
    PlayerCombat Nearest(PlayerCombat except)
    {
        PlayerCombat best = null; float bestDist = float.MaxValue;
        foreach (var id in PlayerIdentity.All)
        {
            var p = id.Combat;
            if (p == null || p == except || p.IsDead) continue;
            float d = Vector3.Distance(transform.position, p.transform.position);
            if (d < bestDist) { best = p; bestDist = d; }
        }
        return best;
    }

    // Thử xem có thấy / nghe người chơi p không (mượn tạm CanSeePlayer / CanHearPlayer: đổi target trong chốc lát rồi trả lại)
    void Probe(PlayerCombat p, out bool sees, out bool hears)
    {
        var oldTarget = target; var oldMove = targetMovement;
        target = p;
        var id = p.GetComponent<PlayerIdentity>();
        targetMovement = id != null ? id.Movement : p.GetComponent<PlayerMovement>();
        sees = CanSeePlayer();
        hears = !sees && CanHearPlayer();
        target = oldTarget; targetMovement = oldMove;
    }
}
