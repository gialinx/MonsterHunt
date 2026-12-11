using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Khóa mục tiêu (lock-on) kiểu Sekiro. Gắn lên Player.
///   Chuột giữa / bấm cần phải (R3): khóa vào kẻ địch gần tâm màn hình nhất / bấm lần nữa để bỏ khóa.
///   Đang khóa mà hất chuột / gạt cần phải sang trái/phải: chuyển sang kẻ địch bên trái/phải.
/// Khi khóa: camera tự nhìn về mục tiêu, nhân vật luôn quay mặt về mục tiêu và đi ngang / đi lùi (xem PlayerMovement),
/// chém / đỡ cũng hướng về mục tiêu.
/// Tự bỏ khóa khi mục tiêu chết, chạy quá xa, hoặc bị vật cản che quá lâu.
/// </summary>
public class LockOn : MonoBehaviour
{
    // Phím bấm của nhân vật này (chỉ người chơi máy mình nhận phím, xem PlayerControls.cs)
    PlayerControls controls;
    PlayerControls Controls => controls ?? (controls = PlayerIdentity.ControlsOf(this));

    [Header("Tìm mục tiêu")]
    [Tooltip("Chỉ khóa được kẻ địch trong khoảng này (m)")]
    public float lockRange = 20f;
    [Tooltip("Mục tiêu ra xa hơn khoảng này (m) thì tự bỏ khóa")]
    public float breakRange = 25f;
    [Tooltip("Mục tiêu bị vật cản che quá bao lâu (giây) thì tự bỏ khóa")]
    public float lostSightTime = 2f;
    [Tooltip("Những layer che tầm nhìn. Mặc định: tất cả trừ Hurtbox.")]
    public LayerMask sightBlockers = ~0;

    [Header("Chuyển mục tiêu (hất chuột)")]
    [Tooltip("Hất chuột ngang nhanh hơn ngần này (pixel trong 1 frame) thì chuyển mục tiêu")]
    public float switchFlick = 25f;
    [Tooltip("Chuyển xong phải chờ bao lâu (giây) mới chuyển tiếp được (tránh nhảy liền 2-3 mục tiêu)")]
    public float switchCooldown = 0.35f;

    /// <summary>Kẻ địch đang bị khóa (null = không khóa).</summary>
    public TrainingDummy Target { get; private set; }
    /// <summary>Đang khóa mục tiêu không?</summary>
    public bool IsLocked => Target != null;
    /// <summary>Điểm khóa trên người mục tiêu (giữa thân), camera nhìn vào và HUD vẽ dấu ở đây.</summary>
    public Vector3 TargetPoint => Target != null ? AimPointOf(Target) : transform.position;

    Camera cam;
    float lastSeenTime;
    float lastSwitchTime = -999f;
    float lastStickX;           // cần phải ở frame trước (để nhận biết cú gạt)

    void Awake()
    {
        int hurt = LayerMask.NameToLayer("Hurtbox");
        if (hurt >= 0) sightBlockers &= ~(1 << hurt);
    }

    void Update()
    {
        if (GameManager.IsPaused) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        // Cần phải tay cầm: chỉ tính lúc VỪA gạt ra (trước đó đang ở giữa), giữ nguyên thì không chuyển liên tục
        float stickX = Controls.StickLook.x;
        bool stickFlick = Mathf.Abs(stickX) > 0.7f && Mathf.Abs(lastStickX) < 0.5f;
        lastStickX = stickX;

        // Bấm chuột giữa / bấm cần phải: bật hoặc tắt khóa
        if (Controls.LockOnPressed)
        {
            if (IsLocked) Release();
            else SetTarget(FindBestTarget());
        }

        if (!IsLocked) return;

        // Mục tiêu chết / bị xóa / chạy quá xa -> bỏ khóa
        if (Target == null || Target.IsDead || Vector3.Distance(transform.position, Target.transform.position) > breakRange)
        {
            Release();
            return;
        }
        // Bị che quá lâu -> bỏ khóa
        if (CanSee(Target)) lastSeenTime = Time.time;
        else if (Time.time - lastSeenTime > lostSightTime) { Release(); return; }

        // Hất chuột ngang / gạt cần phải -> chuyển sang mục tiêu bên đó
        float dx = Controls.MouseLook.x;
        float side = Mathf.Abs(dx) > switchFlick ? Mathf.Sign(dx) : stickFlick ? Mathf.Sign(stickX) : 0f;
        if (side != 0f && Time.time - lastSwitchTime > switchCooldown)
        {
            var next = FindSideTarget(side);
            if (next != null) { SetTarget(next); lastSwitchTime = Time.time; }
        }
    }

    public void Release() => Target = null;

    void SetTarget(TrainingDummy t)
    {
        Target = t;
        lastSeenTime = Time.time;
    }

    // Điểm giữa thân kẻ địch: tâm khối va chạm (Rake to cao, Maria nhỏ -> tự đúng cho từng con)
    static Vector3 AimPointOf(TrainingDummy e)
    {
        var col = e.GetComponent<Collider>();
        if (col != null && col.enabled) return col.bounds.center;
        return e.transform.position + Vector3.up * 1.2f;
    }

    // Từ camera nhìn tới mục tiêu có bị vật cản che không
    bool CanSee(TrainingDummy e)
    {
        Vector3 from = cam.transform.position;
        Vector3 to = AimPointOf(e);
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (!Physics.Raycast(from, dir / dist, out RaycastHit hit, dist, sightBlockers, QueryTriggerInteraction.Ignore)) return true;
        // Chạm chính mục tiêu hoặc chính người chơi (camera ở sau lưng) thì không tính là bị che
        return hit.transform.IsChildOf(e.transform) || hit.transform.IsChildOf(transform);
    }

    // Có khóa được kẻ địch này không: còn sống, trong tầm, đang ở trên màn hình, không bị che
    bool IsCandidate(TrainingDummy e, out Vector3 viewport)
    {
        viewport = Vector3.zero;
        if (e == null || e.IsDead) return false;
        if (Vector3.Distance(transform.position, e.transform.position) > lockRange) return false;
        viewport = cam.WorldToViewportPoint(AimPointOf(e));   // (0,0) = góc dưới trái, (1,1) = góc trên phải, z = ở trước camera bao xa
        if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) return false;
        return CanSee(e);
    }

    /// <summary>Kẻ địch gần tâm màn hình nhất (ưu tiên thêm con ở gần). null nếu không có.</summary>
    TrainingDummy FindBestTarget()
    {
        TrainingDummy best = null;
        float bestScore = float.MaxValue;
        foreach (var e in FindObjectsByType<TrainingDummy>())
        {
            if (!IsCandidate(e, out Vector3 vp)) continue;
            // Lệch khỏi tâm màn hình (0 = ngay giữa) + một chút theo khoảng cách
            float offCenter = new Vector2(vp.x - 0.5f, vp.y - 0.5f).magnitude;
            float score = offCenter + Vector3.Distance(transform.position, e.transform.position) / lockRange * 0.3f;
            if (score < bestScore) { bestScore = score; best = e; }
        }
        return best;
    }

    /// <summary>Kẻ địch gần nhất về phía side (+1 = bên phải màn hình, -1 = bên trái) so với mục tiêu hiện tại.</summary>
    TrainingDummy FindSideTarget(float side)
    {
        float currentX = cam.WorldToViewportPoint(TargetPoint).x;
        TrainingDummy best = null;
        float bestGap = float.MaxValue;
        foreach (var e in FindObjectsByType<TrainingDummy>())
        {
            if (e == Target || !IsCandidate(e, out Vector3 vp)) continue;
            float gap = (vp.x - currentX) * side;   // > 0 = nằm về phía muốn chuyển
            if (gap > 0.01f && gap < bestGap) { bestGap = gap; best = e; }
        }
        return best;
    }
}
