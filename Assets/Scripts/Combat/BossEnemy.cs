using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Boss: kế thừa TrainingDummy (dùng chung toàn bộ AI quái thường: nhìn, nghe, đuổi, chuỗi đòn...),
/// chỉ thêm các luật riêng của boss bằng cách ghi đè các "móc" (hàm virtual) của TrainingDummy:
///   1. Kết liễu chỉ trừ một lượng máu (deathblowDamage), còn máu thì posture đầy lại, khựng rồi đánh tiếp.
///   2. Chiến thuật SAU ĐÒN ĐÁNH:
///      - Đánh xong -> ĐỨNG NGHỈ recoverTime giây (chỉ xoay chậm theo người chơi) = cơ hội cho người chơi phản công.
///      - Hết nghỉ -> tung xúc xắc: lùi lại GIỮ KHOẢNG CÁCH (retreatChance) hoặc lao vào đánh tiếp ngay.
///      - Lùi xong -> đứng thủ thế một chút rồi quay lại áp sát đánh như bình thường.
///      Bị chém (khựng) / choáng / chết thì bỏ chiến thuật đang làm dở.
///   3. Đánh hội đồng (có quái nhỏ đi cùng): boss LUÔN giữ một lượt đánh riêng, quái nhỏ chia nhau lượt còn lại.
///   4. Nếu có gắn BossPhases (boss nhiều giai đoạn): chuyển lời gọi chết / reset / gầm sang cho BossPhases.
/// </summary>
public class BossEnemy : TrainingDummy
{
    [Header("Boss: kết liễu")]
    [Tooltip("Kết liễu gây bao nhiêu sát thương. 0 = chết ngay như quái thường. " +
             "Còn máu thì sống tiếp: hết choáng, posture đầy lại, khựng một chút rồi đánh tiếp.")]
    public float deathblowDamage = 200f;

    [Header("Boss: sau đòn đánh")]
    [Tooltip("Bật = đánh xong đứng nghỉ, rồi lùi giữ khoảng cách hoặc đánh tiếp. Tắt = đánh như quái thường.")]
    public bool postAttackTactics = true;
    [Tooltip("Đánh xong đứng nghỉ bao lâu (giây)")]
    public float recoverTime = 4f;
    [Tooltip("Lúc nghỉ vẫn xoay theo người chơi, nhưng chậm hơn bình thường bao nhiêu lần (0.3 = 30% tốc độ xoay) -> đi vòng ra sau được")]
    [Range(0f, 1f)] public float recoverTurnFactor = 0.3f;
    [Tooltip("Hết nghỉ: tỉ lệ lùi lại giữ khoảng cách (còn lại là lao vào đánh tiếp)")]
    [Range(0f, 1f)] public float retreatChance = 0.5f;
    [Tooltip("Lùi tới khi cách người chơi bao nhiêu mét")]
    public float keepDistance = 11f;
    [Tooltip("Tốc độ lùi (m/s)")]
    public float retreatSpeed = 1.6f;
    [Tooltip("Lùi tối đa bao lâu (giây), bị kẹt tường thì thôi")]
    public float retreatMaxTime = 3.5f;
    [Tooltip("Lùi xong đứng thủ thế ngẫu nhiên trong khoảng này (giây) rồi mới lao vào")]
    public float retreatHoldMin = 0.5f;
    public float retreatHoldMax = 1.5f;
    [Tooltip("State lùi trong Animator. Không có state này thì dùng 'Walk'.")]
    public string retreatState = "WalkBack";

    enum TacticPhase { None, Recover, Retreat, Hold }
    TacticPhase tactic = TacticPhase.None;
    float tacticTimer;

    // BossPhases (nếu có). Tìm lần đầu khi cần, không dùng Awake (Awake đã có ở TrainingDummy).
    BossPhases phases;
    bool phasesLooked;
    BossPhases Phases
    {
        get
        {
            if (!phasesLooked) { phases = GetComponent<BossPhases>(); phasesLooked = true; }
            return phases;
        }
    }

    // ===================== 1. Kết liễu =====================

    public override void Deathblow()
    {
        if (IsDead) return;
        var hp = GetComponent<Health>();
        // Không đặt sát thương / đòn này đủ giết -> xử lý như quái thường (hết máu -> Die -> có thể sang giai đoạn 2)
        if (hp == null || deathblowDamage <= 0f || hp.Current <= deathblowDamage) { base.Deathblow(); return; }

        hp.TakeDamage(deathblowDamage);
        // Còn sống: thế đứng hồi đầy, hết choáng, khựng lại một chút (animation bị đánh) rồi đánh tiếp
        if (PostureBar != null) PostureBar.ResetPosture();
        Stagger();
    }

    // ===================== 2. Chiến thuật sau đòn =====================

    protected override void OnAttackFinished()
    {
        if (!postAttackTactics || !AgentReady) return;
        tactic = TacticPhase.Recover;
        tacticTimer = recoverTime;
    }

    protected override void CancelAttackPlans()
    {
        tactic = TacticPhase.None;
        base.CancelAttackPlans();   // hủy luôn phần còn lại của chuỗi đòn
    }

    /// <summary>Chạy mỗi frame ở trạng thái Idle. Trả về true = đang làm chiến thuật, AI thường nghỉ frame này.</summary>
    protected override bool UpdateIdleOverride()
    {
        if (tactic == TacticPhase.None) return false;
        if (!aggro || target.IsDead) { CancelAttackPlans(); return false; }

        // Vẫn để mắt tới người chơi, nếu không sẽ "mất dấu" sau loseSightTime giây đứng nghỉ
        seesPlayer = CanSeePlayer();
        if (seesPlayer || CanHearPlayer()) { lastSeenPosition = target.transform.position; lastSeenTime = Time.time; }
        float dist = DistanceToTarget();
        if (dist > loseRange) { CancelAttackPlans(); return false; }   // chạy quá xa -> để AI thường xử lý

        tacticTimer -= Time.deltaTime;
        switch (tactic)
        {
            case TacticPhase.Recover:
                StopMoving();
                SetLoco("Idle");
                FaceTargetSlow(recoverTurnFactor);
                if (tacticTimer <= 0f)
                {
                    if (Random.value < retreatChance && dist < keepDistance - 1f)
                    {
                        tactic = TacticPhase.Retreat;
                        tacticTimer = retreatMaxTime;
                    }
                    else EndPostAttack();   // đánh tiếp
                }
                return true;

            case TacticPhase.Retreat:
                // Lùi thẳng ra xa người chơi, mặt vẫn nhìn người chơi
                Vector3 away = transform.position - target.transform.position; away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = -transform.forward;
                Vector3 goal = target.transform.position + away.normalized * keepDistance;
                if (NavMesh.SamplePosition(goal, out NavMeshHit hit, 2f, NavMesh.AllAreas)) goal = hit.position;
                MoveTo(goal, retreatSpeed);
                SetLoco(HasState(retreatState) ? retreatState : "Walk");
                FaceTarget();
                Vector3 toGoal = goal - transform.position; toGoal.y = 0f;
                if (dist >= keepDistance - 0.3f || toGoal.magnitude < 0.4f || tacticTimer <= 0f)
                {
                    tactic = TacticPhase.Hold;
                    tacticTimer = Random.Range(retreatHoldMin, retreatHoldMax);
                }
                return true;

            case TacticPhase.Hold:
                StopMoving();
                SetLoco("Idle");
                FaceTarget();
                if (tacticTimer <= 0f) EndPostAttack();
                return true;
        }
        return false;
    }

    // Xong chiến thuật -> AI thường: áp sát rồi đánh ngay khi vào tầm (không chờ thêm khoảng nghỉ giữa 2 đòn)
    void EndPostAttack()
    {
        tactic = TacticPhase.None;
        timer = 0f;
    }

    void FaceTargetSlow(float factor)
    {
        Vector3 dir = target.transform.position - transform.position;
        dir.y = 0;
        if (dir.sqrMagnitude < 0.001f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * factor * Time.deltaTime);
    }

    bool HasState(string stateName) =>
        !string.IsNullOrEmpty(stateName) && animator.HasState(0, Animator.StringToHash(stateName));

    // ===================== 3. Lượt đánh riêng =====================

    protected override bool HasOwnAttackSlot => true;

    // ===================== 4. Nhiều giai đoạn (BossPhases) =====================

    protected override bool InterceptDeath() => Phases != null && Phases.InterceptDeath();

    protected override void OnResetToHome()
    {
        if (Phases != null) Phases.ResetPhases();
    }

    protected override void OnRoar()
    {
        if (Phases != null) Phases.SummonWave();
    }
}
