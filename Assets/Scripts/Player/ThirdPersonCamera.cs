using UnityEngine;                 // Thư viện cơ bản của Unity
using UnityEngine.InputSystem;     // Input System mới, dùng để đọc chuột/bàn phím

/// <summary>
/// Camera góc nhìn thứ ba: bám theo nhân vật, xoay bằng chuột.
/// Esc để pause (hiện chuột), click vào Game view để khóa chuột lại nếu bị nhả ra.
/// </summary>
// Script này gắn lên Main Camera.
//
// Ý tưởng chính: hình dung camera được gắn ở đầu một "cây gậy" dài (distance).
// Đầu kia của gậy cắm vào vai nhân vật. Di chuột = xoay cây gậy quanh vai.
//   - yaw   = góc xoay ngang (quay trái/phải quanh nhân vật)
//   - pitch = góc xoay dọc (nhìn từ trên cao xuống hay từ dưới thấp lên)
public class ThirdPersonCamera : MonoBehaviour
{
    // ===================== THÔNG SỐ HIỆN TRONG INSPECTOR =====================

    // Nhân vật mà camera bám theo (đã gán sẵn là Player)
    public Transform target;
    [Tooltip("Điểm nhìn cao hơn chân nhân vật (ngang vai)")]
    // Vị trí của nhân vật nằm ở chân. Cộng thêm 1.5m theo trục Y để camera nhìn vào vai.
    public Vector3 targetOffset = new Vector3(0, 1.5f, 0);
    // Khoảng cách từ camera tới điểm nhìn (độ dài "cây gậy"), đơn vị mét
    public float distance = 4f;

    [Header("Chuột")]
    // Độ nhạy chuột: lớn = xoay nhanh
    public float mouseSensitivity = 0.15f;

    [Header("Tay cầm (cần phải)")]
    [Tooltip("Tốc độ xoay ngang khi đẩy hết cần phải (độ/giây)")]
    public float stickYawSpeed = 180f;
    [Tooltip("Tốc độ xoay dọc khi đẩy hết cần phải (độ/giây)")]
    public float stickPitchSpeed = 110f;
    [Tooltip("Đảo chiều dọc của cần phải (đẩy lên = nhìn xuống)")]
    public bool invertStickY = false;
    // Giới hạn góc dọc, tránh camera lộn ngược qua đầu hoặc chui xuống đất.
    // -30 = nhìn từ dưới lên tối đa 30 độ, 70 = nhìn từ trên xuống tối đa 70 độ.
    public float minPitch = -30f;
    public float maxPitch = 70f;

    [Header("Va chạm")]
    [Tooltip("Kéo camera lại gần khi bị tường/vật cản che")]
    // Những layer mà camera coi là vật cản. "~0" = tất cả các layer.
    public LayerMask collisionMask = ~0;
    // Bán kính "quả cầu" dùng để dò vật cản (xem phần va chạm bên dưới)
    public float collisionRadius = 0.2f;

    [Header("Khóa mục tiêu (lock-on)")]
    [Tooltip("Tốc độ camera xoay theo mục tiêu (lớn = bám sát, nhỏ = trễ mềm hơn)")]
    public float lockFollowSpeed = 8f;
    [Tooltip("Khi khóa, camera luôn chúc xuống thêm ngần này độ so với hướng nhìn mục tiêu (để thấy cả nhân vật lẫn mục tiêu)")]
    public float lockPitchOffset = 12f;

    [Header("Ngắm ném item")]
    [Tooltip("Khi giữ nút để ngắm ném, camera dịch sang phải ngần này (m) để thấy rõ chỗ ngắm, không bị nhân vật che")]
    public float aimShoulderOffset = 0.5f;
    [Tooltip("Tốc độ dịch camera sang / về (lớn = nhanh)")]
    public float aimShoulderSpeed = 10f;
    [Tooltip("Khi ngắm, camera tiến lại gần vai nhân vật còn cách ngần này (m) (bình thường là 'distance' ở trên)")]
    public float aimDistance = 1f;

    [Header("Ngắm phép (giữ skill, vd E của Maze)")]
    [Tooltip("Khi giữ skill để ngắm, camera LÙI ra cách nhân vật ngần này (m) để thấy chỗ nổ xa")]
    public float skillAimDistance = 8f;
    [Tooltip("Khi giữ skill để ngắm, điểm camera nhìn vào (và cả camera) NÂNG lên ngần này (m)")]
    public float skillAimHeight = 2f;
    [Tooltip("Tốc độ chuyển sang / về góc nhìn ngắm phép (1 / giây, 3 = mất ~0.33 giây)")]
    public float skillAimSpeed = 3f;

    // ===================== BIẾN NỘI BỘ =====================
    float yaw;           // Góc ngang hiện tại (độ)
    float pitch = 15f;   // Góc dọc hiện tại (độ), bắt đầu hơi chúc xuống 15 độ
    LockOn lockOn;       // Script khóa mục tiêu trên nhân vật (có thể không có)
    ItemUser itemUser;   // Biết lúc nào đang ngắm ném (có thể không có)
    PlayerCombat aimCombat;   // Biết lúc nào đang ngắm phép (skill giữ để ngắm)
    float shoulder;      // Độ dịch sang phải hiện tại (0 .. aimShoulderOffset), dịch mượt
    float skillBlend;    // 0 = góc nhìn thường, 1 = góc nhìn ngắm phép (lùi xa + cao), chuyển mượt

    // ----- Rung camera -----
    static float shakeAmount, shakeTimeLeft, shakeDuration;

    /// <summary>Rung camera: amount = độ lệch tối đa (m), duration = bao lâu (giây). Rung nhỏ dần về 0.</summary>
    public static void Shake(float amount, float duration)
    {
        // Đang rung mạnh hơn thì giữ cái mạnh hơn
        if (amount < shakeAmount * (shakeDuration > 0f ? shakeTimeLeft / shakeDuration : 0f)) return;
        shakeAmount = amount;
        shakeDuration = shakeTimeLeft = Mathf.Max(0.01f, duration);
    }

    Vector3 ShakeOffset()
    {
        if (shakeTimeLeft <= 0f) return Vector3.zero;
        shakeTimeLeft -= Time.unscaledDeltaTime;   // giờ thật: vẫn rung trong lúc hitstop
        return Random.insideUnitSphere * shakeAmount * Mathf.Clamp01(shakeTimeLeft / shakeDuration);
    }

    // Start() được Unity gọi 1 lần khi bắt đầu, sau Awake().
    void Start()
    {
        // Ban đầu đặt camera ở ngay sau lưng nhân vật (cùng góc quay ngang với nhân vật)
        if (target) yaw = target.eulerAngles.y;
        if (target) lockOn = target.GetComponent<LockOn>();
        if (target) itemUser = target.GetComponent<ItemUser>();
        if (target) aimCombat = target.GetComponent<PlayerCombat>();
        // Khóa và ẩn con trỏ chuột để di chuột chỉ dùng cho việc xoay camera
        LockCursor(true);
    }

    // LateUpdate() được gọi mỗi frame nhưng SAU tất cả các Update().
    // Camera phải cập nhật sau khi nhân vật đã di chuyển xong (trong PlayerMovement.Update),
    // nếu không camera sẽ luôn "chậm 1 frame" và hình bị rung.
    /// <summary>Đổi nhân vật camera bám theo.</summary>
    public void SetTarget(Transform t)
    {
        // Lần đầu có nhân vật (mạng sinh nhân vật sau khi camera đã chạy): đặt camera sau lưng nhân vật
        if (target == null && t != null) yaw = t.eulerAngles.y;
        target = t;
        lockOn = t != null ? t.GetComponent<LockOn>() : null;
        itemUser = t != null ? t.GetComponent<ItemUser>() : null;
        aimCombat = t != null ? t.GetComponent<PlayerCombat>() : null;
    }

    void LateUpdate()
    {
        // Luôn bám theo người chơi MÁY MÌNH (có nhiều người chơi trong scene thì không bám nhầm con khác)
        var local = PlayerIdentity.Local;
        if (local != null && target != local.transform) SetTarget(local.transform);

        if (target == null) return; // Chưa gán nhân vật thì không làm gì

        var mouse = Mouse.current;
        // (Phím Esc giờ dùng để mở menu Pause, xem PauseMenu.cs)
        // Chuột bị nhả ra (ví dụ do Alt+Tab) mà đang chơi -> click chuột trái để khóa lại
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && !GameManager.IsPaused) LockCursor(true);

        // ----- 1a. ĐANG KHÓA MỤC TIÊU: CAMERA TỰ XOAY VỀ MỤC TIÊU -----
        // (chuột lúc này dùng để hất chuyển mục tiêu, xem LockOn.cs)
        if (lockOn != null && lockOn.IsLocked)
        {
            // Hướng từ vai nhân vật tới mục tiêu -> đổi thành góc ngang (yaw) và góc dọc (pitch)
            Vector3 toTarget = lockOn.TargetPoint - (target.position + targetOffset);
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flat.sqrMagnitude > 0.01f)
            {
                // Atan2 cho góc của hướng trên mặt phẳng ngang (độ, 0 = hướng +Z)
                float wantYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                // Mục tiêu thấp hơn vai -> nhìn xuống (pitch dương); cộng thêm lockPitchOffset để thấy cả nhân vật
                float wantPitch = Mathf.Atan2(-toTarget.y, flat.magnitude) * Mathf.Rad2Deg + lockPitchOffset;
                // Xoay dần về góc mong muốn (LerpAngle tự xử lý chuyện 359° -> 1° không bị quay vòng dài)
                float k = 1f - Mathf.Exp(-lockFollowSpeed * Time.deltaTime);
                yaw = Mathf.LerpAngle(yaw, wantYaw, k);
                pitch = Mathf.Clamp(Mathf.LerpAngle(pitch, wantPitch, k), minPitch, maxPitch);
            }
        }
        // ----- 1b. ĐỌC CHUỘT ĐỂ XOAY -----
        // Chỉ xoay khi chuột đang bị khóa (tức đang "chơi game") và không pause
        else if (!GameManager.IsPaused)
        {
            // Chuột: delta = khoảng chuột di chuyển trong frame này (đơn vị pixel, chỉ có khi chuột đang bị khóa)
            Vector2 delta = GameInput.MouseLook;
            // Kéo chuột sang ngang -> xoay quanh nhân vật
            yaw += delta.x * mouseSensitivity;
            // Kéo chuột lên -> camera hạ xuống nhìn lên (dấu trừ để cảm giác tự nhiên)
            pitch -= delta.y * mouseSensitivity;

            // Cần phải tay cầm: đẩy bao nhiêu thì xoay nhanh bấy nhiêu (độ/giây x thời gian frame).
            // Dùng giờ thật (unscaled) để lúc khựng hình (hitstop) camera vẫn xoay bình thường như chuột.
            Vector2 stick = GameInput.StickLook;
            yaw += stick.x * stickYawSpeed * Time.unscaledDeltaTime;
            pitch -= stick.y * stickPitchSpeed * Time.unscaledDeltaTime * (invertStickY ? -1f : 1f);
            // Giữ pitch trong giới hạn min/max
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }

        // ----- 2. TÍNH VỊ TRÍ CAMERA -----
        // Đổi 2 góc yaw/pitch thành một phép xoay (Quaternion là cách Unity lưu góc xoay 3D)
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0);
        // Điểm camera nhìn vào: vai nhân vật
        Vector3 focus = target.position + targetOffset;

        // Đang ngắm ném: dịch cả điểm nhìn lẫn camera sang phải (theo hướng camera) -> nhân vật lệch sang trái màn hình,
        // đường ngắm không bị lưng nhân vật che. Dùng giờ thật để dịch mượt kể cả lúc khựng hình.
        bool aiming = itemUser != null && itemUser.IsAiming;
        float wantShoulder = aiming ? aimShoulderOffset : 0f;

        // Đang giữ skill để ngắm (phép E của Maze): nâng điểm nhìn lên cao, lát nữa kéo camera lùi xa
        bool skillAiming = aimCombat != null && aimCombat.IsSkillAiming;
        skillBlend = Mathf.MoveTowards(skillBlend, skillAiming ? 1f : 0f, skillAimSpeed * Time.unscaledDeltaTime);
        float sk = Mathf.SmoothStep(0f, 1f, skillBlend);   // bắt đầu / kết thúc êm
        if (sk > 0.001f)
        {
            float up = skillAimHeight * sk;
            // Trần nhà / mái thấp thì nâng ít lại
            if (Physics.SphereCast(focus, collisionRadius, Vector3.up, out RaycastHit upHit, up, collisionMask, QueryTriggerInteraction.Ignore)
                && !upHit.transform.IsChildOf(target))
                up = Mathf.Max(0f, upHit.distance);
            focus += Vector3.up * up;
        }
        shoulder = Mathf.MoveTowards(shoulder, wantShoulder, aimShoulderSpeed * Mathf.Max(0.01f, aimShoulderOffset) * Time.unscaledDeltaTime);
        if (shoulder > 0.001f)
        {
            Vector3 right = rot * Vector3.right;
            float side = shoulder;
            // Có tường sát bên phải nhân vật thì dịch ít lại, không chui vào tường
            if (Physics.SphereCast(focus, collisionRadius, right, out RaycastHit sideHit, side, collisionMask, QueryTriggerInteraction.Ignore)
                && !sideHit.transform.IsChildOf(target))
                side = Mathf.Max(0f, sideHit.distance);
            focus += right * side;
        }

        // Hướng từ vai đi ra phía sau camera.
        // Vector3.back = (0,0,-1) tức "phía sau"; xoay nó theo rot ra hướng thực tế.
        Vector3 dir = rot * Vector3.back;

        // ----- 3. TRÁNH BỊ TƯỜNG CHE -----
        // Bắn một quả cầu nhỏ từ vai nhân vật ra phía sau (về phía camera).
        // Nếu quả cầu đụng tường trước khi đi hết "distance" mét,
        // kéo camera lại gần, đặt ngay trước chỗ va chạm, để không nhìn xuyên tường.
        // Đang ngắm: camera tiến lại gần (cùng nhịp mượt với việc dịch sang phải: shoulder / aimShoulderOffset = 0..1)
        float aimBlend = aimShoulderOffset > 0.001f ? Mathf.Clamp01(shoulder / aimShoulderOffset) : 0f;
        float wantDistance = Mathf.Lerp(distance, Mathf.Min(distance, aimDistance), aimBlend);
        wantDistance = Mathf.Lerp(wantDistance, skillAimDistance, sk);   // ngắm phép: lùi ra xa
        float dist = wantDistance;
        if (Physics.SphereCast(focus, collisionRadius, dir, out RaycastHit hit, wantDistance, collisionMask, QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(target)) // Bỏ qua nếu thứ bị đụng là chính nhân vật
            dist = hit.distance;

        // Đặt camera: vị trí = vai + hướng ra sau * khoảng cách; góc xoay = rot (nhìn về vai)
        transform.SetPositionAndRotation(focus + dir * dist + ShakeOffset(), rot);
    }

    // Hàm phụ: khóa/mở khóa con trỏ chuột
    static void LockCursor(bool locked)
    {
        // Locked = chuột bị giữ ở giữa màn hình, chỉ trả về lượng di chuyển
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        // Khóa thì ẩn con trỏ, mở khóa thì hiện lại
        Cursor.visible = !locked;
    }
}
