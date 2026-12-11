using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// (partial) Người chơi đứng chỗ quái KHÔNG đi tới được (mái nhà, bục cao...):
///   1. Quái chạy tới điểm NavMesh gần người chơi nhất, đứng thủ thế ngước nhìn lên (không ra đòn).
///   2. Sau 'giveUpTime' giây vẫn không tới được thì bỏ cuộc, quay về đi tuần.
///   3. Bỏ cuộc rồi thì phớt lờ người chơi cho tới khi họ xuống chỗ đi tới được (không nhìn thấy là lại đuổi ngay).
/// "Tới được" = có điểm NavMesh sát chân người chơi (cùng độ cao) và có đường đi trọn vẹn tới đó.
/// </summary>
public partial class TrainingDummy
{
    [Header("Không tới được người chơi (mái nhà...)")]
    [Tooltip("Đứng ngước nhìn bao nhiêu giây thì bỏ cuộc, về đi tuần")]
    public float giveUpTime = 7f;

    [Tooltip("Người chơi cao hơn mặt NavMesh quá mức này (m) thì coi là không tới được (đứng trên mái / bục)")]
    public float unreachableHeight = 1.2f;

    bool playerUnreachable;       // lần kiểm tra gần nhất: không tới được người chơi
    float unreachableTimer;       // đã liên tục không tới được bao lâu (giây)
    float nextReachCheck;
    bool ignoreUnreachable;       // đã bỏ cuộc: phớt lờ người chơi cho tới khi họ tới được
    NavMeshPath reachPath;
    bool hasReachSpot;
    Vector3 reachSpot;            // chỗ đi được gần người chơi nhất (cuối đường đi dở dang)

    // Kiểm tra "tới được người chơi không" mỗi 0.4 giây (chỉ khi đang đuổi hoặc đang phớt lờ)
    void UpdateReachability()
    {
        if (!aggro && !ignoreUnreachable) { playerUnreachable = false; unreachableTimer = 0f; return; }

        if (Time.time >= nextReachCheck)
        {
            nextReachCheck = Time.time + 0.4f;
            playerUnreachable = !IsPlayerReachable();
        }
        if (playerUnreachable) unreachableTimer += Time.deltaTime;
        else unreachableTimer = 0f;
    }

    // Tới được thì trả về true. Không tới được thì ghi lại 'reachSpot' = chỗ đi được gần người chơi nhất.
    bool IsPlayerReachable()
    {
        Vector3 p = target.transform.position;
        if (reachPath == null) reachPath = new NavMeshPath();

        // Điểm NavMesh sát chân người chơi (có thể là NavMesh riêng trên mái, tách khỏi mặt đất)
        bool sampled = NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas);
        if (!sampled) sampled = NavMesh.SamplePosition(p, out hit, 8f, NavMesh.AllAreas);
        if (!sampled) { hasReachSpot = false; return false; }

        bool sameLevel = Mathf.Abs(hit.position.y - p.y) <= unreachableHeight;
        bool pathOk = agent.CalculatePath(hit.position, reachPath);
        if (sameLevel && pathOk && reachPath.status == NavMeshPathStatus.PathComplete) return true;

        // Không tới được: đường đi "dở dang" dừng ở đâu thì đó là chỗ đứng gần người chơi nhất (sát dưới mái)
        hasReachSpot = pathOk && reachPath.corners.Length > 0;
        if (hasReachSpot) reachSpot = reachPath.corners[reachPath.corners.Length - 1];
        return false;
    }

    /// <summary>
    /// Đã bỏ cuộc và người chơi vẫn đang ở chỗ không tới được: bỏ qua việc phát hiện (thanh nghi ngờ không tăng).
    /// Người chơi xuống chỗ tới được thì hết phớt lờ.
    /// </summary>
    bool IgnoringUnreachablePlayer()
    {
        if (!ignoreUnreachable) return false;
        if (playerUnreachable)
        {
            Suspicion = 0f;
            hasInvestigatePoint = false;
            goingToInvestigate = false;
            return true;
        }
        ignoreUnreachable = false;
        return false;
    }

    /// <summary>
    /// Đang truy đuổi mà không tới được người chơi: đứng dưới ngước nhìn rồi bỏ cuộc.
    /// Trả về true nếu frame này đã xử lý di chuyển (UpdateMovement thoát, không ra đòn).
    /// </summary>
    bool HandleUnreachable()
    {
        // Mới nhảy / mới leo tạm thời thì chưa coi là không tới được
        if (!playerUnreachable || unreachableTimer < 0.8f) return false;

        if (unreachableTimer >= giveUpTime)
        {
            aggro = false;
            hasAttackToken = false;
            slotReady = false;
            inBattle = false;
            Suspicion = 0f;
            hasInvestigatePoint = false;
            goingToInvestigate = false;
            hasPatrolPoint = false;
            patrolWait = 0f;
            tempHomeUntil = -999f;   // không lùng sục quanh đây, về nhà đi tuần
            ignoreUnreachable = true;
            unreachableTimer = 0f;
            return true;
        }

        // Nhả lượt đánh / vòng vây để con khác không phải chờ một con đứng dưới mái
        hasAttackToken = false;
        slotReady = false;
        inBattle = false;

        // Chạy tới chỗ đi được gần người chơi nhất (không có thì đứng tại chỗ ngước nhìn)
        Vector3 spot = hasReachSpot ? reachSpot : transform.position;
        Vector3 to = spot - transform.position; to.y = 0f;
        bool arrived = to.magnitude <= 1.0f;
        if (!arrived)
        {
            MoveTo(spot, runSpeed);
            SetLoco("Run");
            FaceMoveDirection();
        }
        else
        {
            StopMoving();
            SetLoco("Idle");   // thủ thế, ngước nhìn người chơi
            FaceTarget();
        }
        return true;
    }

    // Hồi sinh / về nhà: quên chuyện không tới được
    void ResetUnreachable()
    {
        playerUnreachable = false;
        unreachableTimer = 0f;
        ignoreUnreachable = false;
        hasReachSpot = false;
    }
}
