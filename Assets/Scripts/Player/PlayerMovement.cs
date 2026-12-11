// "using" = khai báo các thư viện mà file này dùng tới.
using UnityEngine;                 // Thư viện cơ bản của Unity (Transform, Vector3, Animator...)
using UnityEngine.InputSystem;     // Input System mới của Unity, dùng để đọc bàn phím/chuột

/// <summary>
/// Di chuyển nhân vật bằng WASD theo hướng camera.
/// Mặc định là chạy, giữ Ctrl để đi chậm.
/// Script combat (PlayerCombat) có thể khóa di chuyển hoặc giới hạn tốc độ.
/// </summary>
// [RequireComponent] bắt buộc GameObject phải có CharacterController.
// Nếu bạn gắn script này vào object chưa có, Unity sẽ tự thêm vào.
[RequireComponent(typeof(CharacterController))]
// "MonoBehaviour" là lớp gốc của mọi script gắn được lên GameObject trong Unity.
public class PlayerMovement : MonoBehaviour
{
    // Phím bấm của nhân vật này (chỉ người chơi máy mình nhận phím, xem PlayerControls.cs)
    PlayerControls controls;
    PlayerControls Controls => controls ?? (controls = PlayerIdentity.ControlsOf(this));

    // ===================== THÔNG SỐ HIỆN TRONG INSPECTOR =====================
    // Các biến "public" sẽ hiện trong Inspector, bạn có thể chỉnh trực tiếp
    // trong Unity mà không cần sửa code. [Header] chỉ để tạo tiêu đề nhóm cho dễ nhìn.

    [Header("Tốc độ (m/s) - khớp với tốc độ thật của animation")]
    // Hai con số này được đo từ chính animation Run/Walk.
    // Nếu đổi lệch đi nhiều, chân nhân vật sẽ bị "trượt" trên mặt đất.
    public float runSpeed = 3.76f;
    public float walkSpeed = 1.38f;

    [Header("Độ mượt")]
    [Tooltip("Thời gian để tăng/giảm tốc độ (giây)")]
    // Nhỏ = tăng tốc/dừng gần như tức thì, lớn = có quán tính hơn.
    public float speedSmoothTime = 0.12f;
    [Tooltip("Tốc độ xoay người (độ/giây)")]
    // 720 độ/giây = xoay ngược 180 độ mất khoảng 0.25 giây.
    public float turnSpeed = 720f;

    [Header("Trọng lực")]
    // Số âm vì trọng lực kéo xuống (trục Y âm). Trái Đất thật là -9.81,
    // game thường để lớn hơn cho nhân vật rơi "đầm" hơn.
    public float gravity = -20f;

    [Header("Nhảy (Space)")]
    // Độ cao và thời gian trên không được đo từ chính animation nhảy,
    // để nhân vật chạm đất đúng lúc animation chạm đất.
    [Tooltip("Nhảy khi đang chạy: cao bao nhiêu mét")]
    public float runJumpHeight = 1.05f;
    [Tooltip("Nhảy khi đang chạy: ở trên không bao lâu (giây)")]
    public float runJumpAirTime = 0.75f;
    [Tooltip("Nhảy tại chỗ: cao bao nhiêu mét")]
    public float idleJumpHeight = 0.75f;
    [Tooltip("Nhảy tại chỗ: ở trên không bao lâu (giây)")]
    public float idleJumpAirTime = 0.65f;
    [Tooltip("Bỏ qua đoạn nhún đầu animation nhảy tại chỗ (giây) để bấm là bật lên ngay")]
    public float idleJumpAnimSkip = 0.13f;
    [Tooltip("Khả năng đổi hướng khi đang ở trên không (0 = không đổi được, 1 = như dưới đất)")]
    [Range(0f, 1f)] public float airTurnFactor = 1f;
    [Tooltip("Thời gian để tốc độ trên không đổi theo phím bấm (giây). Nhỏ = bám tay, lớn = nặng quán tính hơn.")]
    public float airSpeedSmoothTime = 0.25f;

    [Header("Rơi")]
    [Tooltip("Rời mặt đất bao lâu (giây) mới tính là đang rơi. Tránh bật animation rơi khi chỉ hẫng chân một chút (xuống dốc, bậc thấp).")]
    public float fallDelay = 0.15f;
    [Tooltip("Chạm đất nhanh hơn tốc độ này (m/s) thì tiếp đất nặng: khuỵu gối và khựng lại một chút. " +
             "Tham khảo: cú nhảy thường ~3.7 m/s, rơi từ 2m ~8.9 m/s, rơi từ 2.5m ~10 m/s, rơi từ 4m ~12.6 m/s.")]
    public float hardLandingSpeed = 10f;
    [Tooltip("Thời gian bị khựng khi tiếp đất nặng (giây). Clip HardLanding diễn trọn mất 1.38s; " +
             "đặt ngắn hơn thì hết khựng sẽ cắt ngang animation và chuyển về chạy/đứng.")]
    public float hardLandingLock = 0.8f;
    [Tooltip("Bắt đầu animation rơi (FallLoop) từ giây thứ mấy. Clip lặp vòng nên để 0.")]
    public float fallPoseTime = 0f;
    [Tooltip("Clip HardLanding bắt đầu từ lúc còn trên không, nên bỏ qua đoạn đầu: phát từ khoảnh khắc chân chạm đất (giây 0.57).")]
    public float landAnimStart = 0.57f;

    [Header("Ngồi / lén (phím C)")]
    [Tooltip("Tốc độ đi khi ngồi (m/s). Nên khớp với bước chân của animation đi khi ngồi.")]
    public float crouchSpeed = 1.1f;
    [Tooltip("Chiều cao va chạm khi ngồi (m). Đứng là 1.8.")]
    public float crouchHeight = 1.15f;
    [Tooltip("Thời gian chuyển giữa đứng và ngồi (giây)")]
    public float crouchBlendTime = 0.25f;
    [Tooltip("Lúc ngồi đi: thân trên giữ tư thế ngồi yên (layer CrouchUpper trong Animator), chỉ thân dưới bước theo animation đi.\n" +
             "Tắt = cả người theo animation đi.")]
    public bool crouchUpperFromIdle = true;
    [Tooltip("Góc của hông (so với hướng mặt nhân vật) trong animation ngồi yên. Lúc ngồi đi, lưng được xoay bù để " +
             "thân trên đứng đúng như lúc ngồi yên (không bị nghiêng / vặn theo hông của animation đi).")]
    public Vector3 crouchIdleHipsEuler = new Vector3(9f, 37.7f, 352.6f);
    int crouchUpperLayer = -2;   // số thứ tự layer "CrouchUpper" (-2 = chưa tìm, -1 = không có)
    Transform hipsBone, spineBone;

    [Header("Khóa mục tiêu (lock-on)")]
    [Tooltip("TẮT (mặc định): khóa mục tiêu chỉ làm camera nhìn về mục tiêu, nhân vật chạy / xoay như bình thường.\n" +
             "BẬT: khi khóa, nhân vật luôn quay mặt về mục tiêu và đi ngang / lùi với tốc độ Lock Move Speed.")]
    public bool strafeWhenLocked = false;
    [Tooltip("Tốc độ đi khi đang khóa mục tiêu (m/s): luôn mặt hướng về mục tiêu, đi ngang / lùi / tới")]
    public float lockMoveSpeed = 1.6f;
    [Tooltip("Khi khóa mục tiêu và đi tới / lùi: xoay bù thân trên để giữ đúng thế đứng nghiêng người (khiên ra trước) " +
             "như lúc đi ngang / đứng yên. (Clip đi tới / lùi của bộ Sword and Shield có thân trên nhìn thẳng, lệch so với các clip còn lại.)")]
    public bool lockKeepUpperStance = true;
    [Tooltip("Hướng thân trên (đường vai) so với hướng mặt nhân vật trong thế đứng nghiêng, đo từ clip đi ngang (độ)")]
    public float lockStanceChestYaw = 71f;
    Transform chestBone, leftArmBone, rightArmBone;
    float lockStanceWeight;   // bật / tắt dần khi vào / ra state LockLocomotion
    [Tooltip("Tốc độ bước chân gốc của bộ animation đi các hướng (m/s). Đi nhanh hơn thì animation tự phát nhanh hơn theo.")]
    public float strafeAnimBaseSpeed = 1.0f;

    [Header("Tiếng động (quái trong bán kính này nghe thấy, mét)")]
    [Tooltip("Đang chạy")]
    public float runNoise = 5f;
    [Tooltip("Đang đi bộ (giữ Ctrl) hoặc đi khi giơ khiên")]
    public float walkNoise = 2.5f;
    [Tooltip("Đứng yên (không ngồi): áo giáp, hơi thở... chỉ nghe thấy khi đứng sát")]
    public float idleNoise = 1.2f;
    [Tooltip("Tiếp đất sau cú nhảy bình thường")]
    public float landNoise = 4f;
    [Tooltip("Tiếp đất nặng (rơi từ cao)")]
    public float hardLandNoise = 8f;

    [Header("Animation đi các hướng (khi đỡ)")]
    [Tooltip("Tốc độ đổi tham số hướng của animation (đơn vị/giây). 7 = từ đứng sang đi mất ~0.15s.")]
    public float animDirBlendSpeed = 7f;
    [Tooltip("Đổi hướng đi lớn hơn góc này (độ) thì animation quay về tư thế đứng trước rồi mới sang hướng mới")]
    public float animDirTurnAngle = 45f;

    [Header("Tham chiếu")]
    // Camera dùng để xác định "phía trước" là hướng nào.
    // Bấm W = đi theo hướng camera đang nhìn, không phải hướng của thế giới.
    public Transform cameraTransform;

    // ===================== ĐIỀU KHIỂN TỪ SCRIPT KHÁC =====================
    // [HideInInspector] = biến public nhưng không hiện trong Inspector
    // (vì nó do code điều khiển, không phải để bạn chỉnh tay).

    /// <summary>true = không cho người chơi tự di chuyển/xoay (đang né, đang trúng đòn...).</summary>
    [HideInInspector] public bool movementLocked;
    /// <summary>Giới hạn tốc độ tối đa. Số âm = không giới hạn. Ví dụ khi đỡ đòn thì chỉ được đi bộ.</summary>
    [HideInInspector] public float maxSpeedOverride = -1f;
    /// <summary>true = không cho nhảy (đang đỡ đòn, đang né...).</summary>
    [HideInInspector] public bool jumpLocked;
    /// <summary>
    /// true = nhân vật luôn quay mặt theo hướng camera (tâm màn hình), WASD chỉ dịch chuyển chứ không xoay người.
    /// Dùng khi đỡ đòn (và sau này khi tấn công) để khiên/kiếm hướng theo chỗ người chơi đang nhìn.
    /// </summary>
    [HideInInspector] public bool faceCameraDirection;
    /// <summary>
    /// true = script khác (Climbing: leo thang / treo gờ) tự đặt vị trí nhân vật: script này tạm nghỉ hẳn
    /// (không trọng lực, không đọc phím, không đổi animation).
    /// </summary>
    [HideInInspector] public bool externalControl;
    PlayerCombat combat;   // để đọc cài đặt "chém / đỡ theo hướng camera"

    /// <summary>Đang đứng trên mặt đất (không nhảy, không rơi)? Script combat dùng để cấm né/đỡ trên không.</summary>
    public bool IsGrounded => controller.isGrounded && !isJumping && !isFalling;

    /// <summary>Có đang bấm phím di chuyển (WASD) không?</summary>
    public bool HasMoveInput => !movementLocked && GetMoveDirection().sqrMagnitude > 0.001f;
    /// <summary>Animation đang ở mức "đi" bao nhiêu (0 = đứng yên hẳn). Combat dùng để biết khi nào đã dừng hẳn.</summary>
    public float AnimMoveAmount => animDir.magnitude;

    /// <summary>Đang ngồi (lén) không?</summary>
    public bool IsCrouching { get; private set; }
    /// <summary>
    /// Đang khóa mục tiêu với chế độ đi ngang bật: mặt luôn hướng về mục tiêu, đi ngang / lùi.
    /// Đang ngồi cũng vậy (dùng bộ animation ngồi đi tới / trái / phải / lùi trong state "Crouch").
    /// </summary>
    public bool IsStrafing => forceStrafe || (strafeWhenLocked && lockOn != null && lockOn.IsLocked);
    /// <summary>PlayerCombat bật khi chém thân trên (Maze): nhìn theo hướng nhắm (chuột / camera), chân đi các hướng như lúc khóa mục tiêu.</summary>
    [HideInInspector] public bool forceStrafe;

    /// <summary>
    /// State animation di chuyển phù hợp lúc này: ngồi -> "Crouch", khóa mục tiêu -> "LockLocomotion", còn lại -> "Locomotion".
    /// Script khác (combat) dùng khi muốn quay về animation di chuyển.
    /// </summary>
    public string LocomotionState => IsCrouching ? "Crouch" : IsStrafing ? "LockLocomotion" : "Locomotion";

    /// <summary>Hướng nhân vật nên quay mặt khi chém / đỡ: về mục tiêu nếu đang khóa, không thì theo camera.</summary>
    public Vector3 AimDirection
    {
        get
        {
            Vector3 d = (lockOn != null && lockOn.IsLocked) ? lockOn.TargetPoint - transform.position
                      : cameraTransform != null ? cameraTransform.forward : transform.forward;
            d.y = 0f;
            return d.sqrMagnitude > 0.001f ? d.normalized : transform.forward;
        }
    }
    /// <summary>Đang khóa mục tiêu không.</summary>
    public bool IsLockedOn => lockOn != null && lockOn.IsLocked;
    /// <summary>Đang ở trên không (nhảy / rơi)?</summary>
    public bool IsAirborne => isJumping || isFalling || !controller.isGrounded;
    /// <summary>
    /// Tiếng động do di chuyển gây ra frame này (m): quái trong bán kính này nghe thấy người chơi.
    /// Ngồi = 0 (hoàn toàn im lặng), trên không = 0 (tiếng tiếp đất được phát riêng lúc chạm đất).
    /// </summary>
    // ===================== MA BAY (chơi chung) =====================
    [Header("Ma bay (chơi chung)")]
    public float ghostSpeed = 6f;
    public float ghostVerticalSpeed = 4f;
    [Tooltip("Ma bay cao tối đa bao nhiêu m so với mặt đất bên dưới")]
    public float ghostMaxHeight = 30f;
    bool ghostFlying;
    bool ghostAnimMoving;   // đang phát clip bay (true) hay idle (false)

    // Ma: WASD bay ngang theo camera, Space / A lên, Shift / B xuống. Tắt CharacterController = xuyên mọi vật,
    // chỉ không chui xuống dưới mặt đất (địa hình Terrain, hoặc mặt đất phẳng y = 0 ở khu đền).
    void GhostFly()
    {
        if (!ghostFlying) { ghostFlying = true; isJumping = isFalling = false; ghostAnimMoving = false; }   // vừa thành ma: đang ở dáng đứng (Locomotion)
        if (controller.enabled) controller.enabled = false;
        Vector3 dir = GetMoveDirection();
        // Bay ngang -> clip bay (Flying.fbx); đứng yên / chỉ lên xuống -> dáng idle (Locomotion, tốc độ 0)
        bool moving = dir.sqrMagnitude > 0.04f;
        if (moving != ghostAnimMoving && animator != null)
        {
            ghostAnimMoving = moving;
            animator.CrossFadeInFixedTime(moving ? "GhostFly" : "Locomotion", 0.3f, 0);
        }
        float up = (Controls.JumpHeld ? 1f : 0f) - (Controls.DodgeHeld ? 1f : 0f);
        Vector3 p = transform.position + (dir * ghostSpeed + Vector3.up * up * ghostVerticalSpeed) * Time.deltaTime;
        float floor = GhostFloor(p);
        p.y = Mathf.Clamp(p.y, floor, floor + ghostMaxHeight);
        transform.position = p;
        if (dir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.z)), turnSpeed * Time.deltaTime);
        currentSpeed = 0f;   // không tiếng bước chân
        if (animator != null) { animator.SetFloat(SpeedHash, 0f); animator.SetFloat(MoveXHash, 0f); animator.SetFloat(MoveZHash, 0f); }
    }

    // Mặt đất dưới điểm p: cao nhất trong các Terrain chứa p, không có Terrain thì y = 0
    static float GhostFloor(Vector3 p)
    {
        float floor = float.NegativeInfinity;
        foreach (var t in Terrain.activeTerrains)
        {
            Vector3 o = t.GetPosition(), size = t.terrainData.size;
            if (p.x < o.x || p.x > o.x + size.x || p.z < o.z || p.z > o.z + size.z) continue;
            floor = Mathf.Max(floor, o.y + t.SampleHeight(p));
        }
        return float.IsNegativeInfinity(floor) ? 0f : floor;
    }

    public float NoiseRadius
    {
        get
        {
            if (remoteSense) return remoteNoise;   // nhân vật của người khác: số do máy chủ nhân gửi
            if (IsCrouching || IsAirborne) return 0f;
            if (currentSpeed > walkSpeed + 0.3f) return runNoise;
            if (currentSpeed > 0.3f) return walkNoise;
            return idleNoise;
        }
    }

    // Nhân vật của NGƯỜI KHÁC (con rối, script này bị tắt): quái trên máy Host vẫn cần biết người đó
    // gây tiếng động bao nhiêu và có đang ngồi không -> NetworkPlayer nhận từ máy chủ nhân rồi đặt vào đây.
    bool remoteSense;
    float remoteNoise;
    public void SetRemoteSense(float noise, bool crouching)
    {
        remoteSense = true;
        remoteNoise = noise;
        IsCrouching = crouching;
    }

    // ===================== BIẾN NỘI BỘ (KHÔNG HIỆN TRONG INSPECTOR) =====================

    // Animator dùng tên tham số kiểu chuỗi "Speed". Đổi chuỗi sang số (hash) một lần
    // ở đây để mỗi frame không phải so sánh chuỗi -> nhanh hơn.
    // "static readonly" = hằng số dùng chung, tính 1 lần duy nhất.
    static readonly int SpeedHash = Animator.StringToHash("Speed");
    static readonly int MoveXHash = Animator.StringToHash("MoveX");
    static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    static readonly int StrafeSpeedHash = Animator.StringToHash("StrafeSpeed");
    LockOn lockOn;                  // Khóa mục tiêu (có thể không có)

    CharacterController controller; // Thành phần lo va chạm + di chuyển (không xuyên tường, đứng trên đất)
    Animator animator;              // Thành phần chạy animation
    float currentSpeed;             // Tốc độ hiện tại (đang tăng/giảm dần về tốc độ mục tiêu)
    float speedVelocity;            // Biến phụ cho SmoothDamp dùng, mình không cần đụng tới
    float verticalVelocity;         // Vận tốc theo chiều dọc (rơi xuống do trọng lực)
    bool isJumping;                 // Đang trong cú nhảy
    float jumpGravity;              // Trọng lực riêng của cú nhảy hiện tại (tính để khớp animation)
    float jumpTimer;                // Đã nhảy được bao lâu
    float jumpAirTime;              // Thời gian trên không dự kiến của cú nhảy hiện tại
    bool isFalling;                 // Đang rơi (đã bật animation rơi)
    float airTimer;                 // Đã hẫng chân bao lâu (để biết khi nào bắt đầu tính là rơi)
    float landLockTimer;            // Còn bị khựng sau khi tiếp đất nặng bao lâu
    Vector3 moveHeading = Vector3.forward; // Hướng đang di chuyển (khác hướng mặt khi nhìn theo camera)
    Vector2 animDir;                // Giá trị MoveX/MoveZ đang gửi cho Animator (đổi dần, không nhảy cóc)
    float standHeight;              // Chiều cao va chạm lúc đứng (đọc từ CharacterController lúc đầu)
    float standCenterY;
    float feetY;                    // Đáy va chạm (lòng bàn chân) so với gốc nhân vật: giữ nguyên khi đổi chiều cao

    // Awake() được Unity gọi 1 lần duy nhất khi object được tạo (trước Start).
    // Thường dùng để lấy tham chiếu tới các component.
    void Awake()
    {
        // Lấy CharacterController nằm trên cùng GameObject này
        controller = GetComponent<CharacterController>();
        standHeight = controller.height;
        standCenterY = controller.center.y;
        feetY = standCenterY - standHeight * 0.5f;
        lockOn = GetComponent<LockOn>();
        combat = GetComponent<PlayerCombat>();
        // Lấy Animator trên object này hoặc object con
        animator = GetComponentInChildren<Animator>();
        // Nếu chưa kéo camera vào Inspector thì tự tìm camera chính (tag "MainCamera")
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
    }

    /// <summary>
    /// Đọc WASD / cần trái tay cầm và đổi thành hướng đi trong thế giới, theo góc nhìn camera.
    /// Trả về vector độ dài 0 (không bấm) tới 1 (tay cầm đẩy nhẹ thì nhỏ hơn 1 -> đi chậm hơn).
    /// Script khác (như né) cũng dùng hàm này.
    /// </summary>
    public Vector3 GetMoveDirection()
    {
        // input là vector 2 chiều: x = trái/phải, y = tới/lui. Ví dụ: chỉ bấm W -> (0, 1).
        // (GameInput đã giới hạn độ dài tối đa là 1, để đi chéo W + D không bị nhanh hơn đi thẳng)
        Vector2 input = Controls.Move;

        // forward = hướng camera đang nhìn tới, right = hướng bên phải camera.
        Vector3 forward = cameraTransform ? cameraTransform.forward : Vector3.forward;
        Vector3 right = cameraTransform ? cameraTransform.right : Vector3.right;
        // Camera thường chúc xuống nhìn nhân vật, nên forward có phần hướng xuống đất.
        // Bỏ thành phần Y (dọc) để nhân vật chỉ đi trên mặt phẳng ngang,
        // rồi Normalize để độ dài về lại 1.
        forward.y = 0; right.y = 0;
        forward.Normalize(); right.Normalize();
        // Ghép lại: W/S đi theo forward, A/D đi theo right.
        return forward * input.y + right * input.x;
    }

    // Update() được Unity gọi MỖI FRAME (60 fps = 60 lần/giây).
    // Mọi xử lý điều khiển liên tục đều nằm ở đây.
    void Update()
    {
        // Đang pause thì đứng yên, không nhận phím. Đang leo thì Climbing lo hết.
        if (GameManager.IsPaused || externalControl) return;
        // Chơi chung: MA bay xuyên mọi thứ (PlayerCombat.IsGhost do NetworkPlayer đặt)
        if (combat != null && combat.IsGhost) { GhostFly(); return; }
        if (ghostFlying) { ghostFlying = false; controller.enabled = true; }   // hết làm ma (thường đã TeleportTo bật lại)

        // ----- 1 & 2. ĐỌC PHÍM, ĐỔI THÀNH HƯỚNG ĐI THEO CAMERA -----
        // Bị khóa (đang né/trúng đòn) thì coi như không bấm gì.
        // Vừa tiếp đất nặng (đang khuỵu gối) cũng không di chuyển được.
        bool landing = landLockTimer > 0f;
        Vector3 moveDir = (movementLocked || landing) ? Vector3.zero : GetMoveDirection();

        // Đang giữ Ctrl thì đi bộ (tay cầm: đẩy cần nhẹ là tự đi chậm, xem GetMoveDirection)
        bool walking = Controls.WalkHeld;

        // Đang ở trên không (đang nhảy hoặc đang rơi)?
        bool airborne = isJumping || isFalling || !controller.isGrounded;

        // Phím C / bấm cần trái: ngồi xuống / đứng dậy (chỉ khi đứng trên đất và đang tự do di chuyển)
        if (Controls.CrouchPressed && !airborne && !movementLocked && !landing && !faceCameraDirection)
            SetCrouch(!IsCrouching);

        // Nhớ hướng đang đi (dùng khi nhân vật quay mặt một hướng nhưng đi hướng khác)
        if (moveDir.sqrMagnitude > 0.001f) moveHeading = moveDir.normalized;

        // ----- 3. XOAY NGƯỜI -----
        // Đỡ đòn hoặc đang khóa mục tiêu: luôn quay mặt về hướng nhắm, WASD chỉ dịch chuyển
        // Đang đỡ mà cài đặt "theo hướng mặt" (attackTowardCamera tắt) và không khóa mục tiêu:
        // không bám camera, xoay người theo hướng gạt cần như lúc đi bình thường (không gạt thì giữ hướng mặt)
        bool guardFollowsCamera = combat == null || combat.attackTowardCamera || IsLockedOn;
        bool faceAim = (faceCameraDirection && guardFollowsCamera) || IsStrafing;
        if (faceAim && !movementLocked)
        {
            // Chế độ "nhìn theo hướng nhắm": quay mặt về mục tiêu đang khóa (hoặc theo camera nếu không khóa),
            // bất kể đang bấm WASD hướng nào.
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(AimDirection), turnSpeed * Time.deltaTime);
        }
        // Chế độ bình thường: quay mặt về hướng di chuyển.
        // sqrMagnitude > 0.001 nghĩa là "có bấm phím". Không bấm thì giữ nguyên hướng.
        else if (moveDir.sqrMagnitude > 0.001f)
        {
            // Góc xoay mà nhân vật cần đạt tới để nhìn theo moveDir
            Quaternion target = Quaternion.LookRotation(moveDir);
            // Xoay dần về góc đó, mỗi frame tối đa (turnSpeed * thời gian 1 frame) độ.
            // Time.deltaTime = thời gian của frame vừa rồi (giây), nhân vào để
            // tốc độ xoay như nhau dù máy chạy 30 fps hay 144 fps.
            // Trên không thì xoay chậm hơn (khó đổi hướng giữa chừng cú nhảy).
            float turn = turnSpeed * (airborne ? airTurnFactor : 1f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turn * Time.deltaTime);
        }

        // ----- 4. TÍNH TỐC ĐỘ -----
        // Không bấm phím -> độ dài moveDir = 0 -> tốc độ mục tiêu = 0 (đứng yên).
        // Bấm phím -> chạy hoặc đi tùy có giữ Ctrl không.
        // Đang ngồi thì chỉ đi chậm (lén). Đang khóa mục tiêu thì đi các hướng với tốc độ riêng.
        float speedLimit = IsCrouching ? crouchSpeed
                         : IsStrafing ? (walking ? strafeAnimBaseSpeed : lockMoveSpeed)
                         : walking ? walkSpeed : runSpeed;
        float targetSpeed = moveDir.magnitude * speedLimit;
        // Script combat có thể giới hạn tốc độ (ví dụ đang giơ khiên thì chỉ được đi bộ)
        if (maxSpeedOverride >= 0f) targetSpeed = Mathf.Min(targetSpeed, maxSpeedOverride);

        if (movementLocked || landing)
            // Bị khóa thì dừng ngay, không trượt theo quán tính
            currentSpeed = speedVelocity = 0f;
        else
            // SmoothDamp: thay đổi currentSpeed từ từ về targetSpeed,
            // giúp nhân vật tăng tốc/dừng lại mượt thay vì giật cục.
            // Trên không vẫn điều khiển được, chỉ đổi tốc độ chậm hơn một chút (có cảm giác quán tính).
            currentSpeed = Mathf.SmoothDamp(currentSpeed, targetSpeed, ref speedVelocity,
                                            airborne ? airSpeedSmoothTime : speedSmoothTime);

        // ----- 5. NHẢY -----
        // Đang ngồi mà bấm Space thì đứng dậy trước (bấm lần nữa mới nhảy)
        if (Controls.JumpPressed && !airborne && !movementLocked && !jumpLocked && !landing)
        {
            if (IsCrouching) SetCrouch(false);
            else StartJump();
        }

        // ----- 6. TRỌNG LỰC, RƠI VÀ CHẠM ĐẤT -----
        if (landLockTimer > 0f)
        {
            landLockTimer -= Time.deltaTime;
            // Vừa hết khựng mà animation chống tay vẫn đang diễn -> cắt ngang, chuyển mượt về chạy/đứng
            if (landLockTimer <= 0f && animator && animator.GetCurrentAnimatorStateInfo(0).IsName("Land"))
                animator.CrossFadeInFixedTime(LocomotionState, 0.25f, 0, 0f);
        }
        if (isJumping) jumpTimer += Time.deltaTime;
        if (!controller.isGrounded) airTimer += Time.deltaTime;

        // Bắt đầu rơi khi:
        //  - Không nhảy mà hẫng chân quá fallDelay giây (ví dụ đi ra khỏi mép bục)
        //  - Hoặc đã nhảy mà quá thời gian dự kiến (+0.1s dung sai) vẫn chưa chạm đất (nhảy từ chỗ cao xuống)
        if (!isFalling && !controller.isGrounded &&
            ((!isJumping && airTimer > fallDelay) || (isJumping && jumpTimer > jumpAirTime + 0.1f)))
            StartFall();

        // Đang đứng trên đất (và vận tốc đang hướng xuống)
        if (controller.isGrounded && verticalVelocity < 0)
        {
            // Đang rơi mà chạm đất -> tiếp đất. Chạm đất càng nhanh (rơi càng cao) thì càng nặng.
            // verticalVelocity đang là số âm (hướng xuống), nên lấy dấu trừ để ra tốc độ.
            if (isFalling) Land(-verticalVelocity > hardLandingSpeed);
            // Vừa đáp đất sau cú nhảy (đợi 0.1s để chắc chắn không phải frame vừa bật lên)
            else if (isJumping && jumpTimer > 0.1f) Land(false);
            airTimer = 0f;
            // Giữ vận tốc rơi ở mức nhỏ (-2) để nhân vật luôn "dính" đất,
            // nhất là khi đi xuống dốc. Nếu không reset, vận tốc rơi sẽ cộng dồn mãi.
            verticalVelocity = -2f;
        }
        // Mỗi frame trọng lực làm vận tốc rơi tăng thêm.
        // Trong cú nhảy dùng trọng lực riêng (để khớp animation), còn lại dùng trọng lực thường.
        verticalVelocity += (isJumping ? -jumpGravity : gravity) * Time.deltaTime;

        // ----- 7. DI CHUYỂN -----
        // Bình thường: đi về phía mặt mình đang hướng tới (transform.forward).
        // Chế độ nhìn theo camera: mặt hướng camera nhưng đi theo hướng WASD (đi ngang, đi lùi được).
        // Cộng thêm vận tốc rơi theo trục Y.
        Vector3 heading = faceAim ? moveHeading : transform.forward;
        Vector3 velocity = heading * currentSpeed + Vector3.up * verticalVelocity;
        // controller.Move tự xử lý va chạm: gặp tường thì dừng, gặp bậc thấp thì bước lên.
        // Nhân với Time.deltaTime để đổi "mét/giây" thành "số mét đi trong frame này".
        controller.Move(velocity * Time.deltaTime);

        // ----- 8. BÁO TỐC ĐỘ CHO ANIMATOR -----
        // Animator Controller dùng tham số "Speed" để chọn animation:
        // 0 = Idle, 1.38 = Walk, 3.76 = Run, ở giữa thì tự trộn 2 animation gần nhất.
        if (animator)
        {
            animator.SetFloat(SpeedHash, currentSpeed);

            // Ngồi: bật dần layer thân trên (tư thế ngồi yên) đè lên thân trên của animation đi.
            // Đứng dậy / bắt đầu chém thì tắt nhanh để không đè lên động tác khác.
            if (crouchUpperLayer == -2) crouchUpperLayer = animator.GetLayerIndex("CrouchUpper");
            if (crouchUpperLayer >= 0)
            {
                bool on = IsCrouching && crouchUpperFromIdle;
                float w = animator.GetLayerWeight(crouchUpperLayer);
                float rate = on ? 1f / Mathf.Max(0.01f, crouchBlendTime) : 10f;
                animator.SetLayerWeight(crouchUpperLayer, Mathf.MoveTowards(w, on ? 1f : 0f, rate * Time.deltaTime));
            }

            // Hướng đi SO VỚI HƯỚNG MẶT nhân vật, dùng cho bộ trộn 2 chiều lúc đỡ đòn:
            //   MoveX > 0 = đi sang phải, < 0 = sang trái; MoveZ > 0 = đi tới, < 0 = đi lùi.
            // InverseTransformDirection đổi hướng từ "thế giới" sang "góc nhìn của nhân vật".
            Vector3 local = transform.InverseTransformDirection(heading * currentSpeed);
            // Bộ animation đi các hướng có bước chân ~1 m/s. Đi nhanh hơn (khóa mục tiêu 1.6 m/s) thì:
            // phát animation nhanh hơn (StrafeSpeed) và chia nhỏ tham số hướng lại cho đúng ô trong bộ trộn,
            // nhờ vậy chân vẫn khớp mặt đất.
            float strafeScale = Mathf.Max(1f, currentSpeed / strafeAnimBaseSpeed);
            animator.SetFloat(StrafeSpeedHash, strafeScale);
            Vector2 target = new Vector2(local.x, local.z) / strafeScale;
            float step = animDirBlendSpeed * Time.deltaTime;

            // Đổi hướng nhiều (quá animDirTurnAngle độ): đưa tham số về GIỮA (= tư thế đứng) trước,
            // rồi mới tăng dần sang hướng mới. Nhờ vậy animation đi qua tư thế đứng làm "cầu nối"
            // thay vì trộn thẳng 2 kiểu bước chân khác nhau (dễ bị rối chân).
            bool bigTurn = animDir.sqrMagnitude > 0.01f && target.sqrMagnitude > 0.01f &&
                           Vector2.Angle(animDir, target) > animDirTurnAngle;
            animDir = Vector2.MoveTowards(animDir, bigTurn ? Vector2.zero : target, step);

            animator.SetFloat(MoveXHash, animDir.x);
            animator.SetFloat(MoveZHash, animDir.y);

            // Đang ở một bộ animation di chuyển nhưng không đúng bộ cần dùng (ví dụ vừa bật/tắt khóa mục tiêu,
            // hoặc chém xong Animator tự về "Locomotion" trong khi đang khóa) -> chuyển mượt sang bộ đúng
            if (!movementLocked && !faceCameraDirection && !animator.IsInTransition(0))
            {
                var info = animator.GetCurrentAnimatorStateInfo(0);
                bool inLoco = info.IsName("Locomotion") || info.IsName("LockLocomotion") || info.IsName("Crouch");
                if (inLoco && !info.IsName(LocomotionState))
                    animator.CrossFadeInFixedTime(LocomotionState, 0.2f, 0);
            }
        }
    }

    // Chạy SAU khi Animator đã đặt tư thế cho frame này.
    // Layer CrouchUpper chỉ thay được lưng / tay / đầu, còn hông vẫn theo animation đi (mỗi clip hông xoay một kiểu)
    // -> thân trên bị vặn / nghiêng theo. Ở đây xoay bù phần lưng để hông "như thể" đang ở tư thế ngồi yên.
    void LateUpdate() => ApplyBoneTweaks();

    /// <summary>
    /// Chỉnh xương thân trên sau Animator (ngồi đi, thế nghiêng khi khóa mục tiêu). Con rối của người chơi máy khác
    /// (script này bị tắt) cũng cần, NetworkPlayer gọi thẳng hàm này mỗi LateUpdate.
    /// </summary>
    public void ApplyBoneTweaks()
    {
        if (animator == null) return;
        KeepLockStance();
        if (crouchUpperLayer == -2) crouchUpperLayer = animator.GetLayerIndex("CrouchUpper");
        if (!crouchUpperFromIdle || crouchUpperLayer < 0) return;
        float w = animator.GetLayerWeight(crouchUpperLayer);
        if (w <= 0.001f) return;
        if (hipsBone == null)
        {
            hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (hipsBone == null || spineBone == null) { crouchUpperLayer = -1; return; }
        }
        // Hông lẽ ra phải ở góc này (giống lúc ngồi yên); chênh bao nhiêu thì xoay lưng bù bấy nhiêu
        Quaternion wanted = transform.rotation * Quaternion.Euler(crouchIdleHipsEuler);
        Quaternion fix = wanted * Quaternion.Inverse(hipsBone.rotation);
        spineBone.rotation = Quaternion.Slerp(Quaternion.identity, fix, w) * spineBone.rotation;
    }

    // Khóa mục tiêu + đi tới / lùi: xoay lưng + ngực quanh trục đứng để đường vai nằm đúng góc lockStanceChestYaw
    // (giống lúc đi ngang / đứng yên). Đi ngang / đứng yên thì không chỉnh (trọng số theo mức đi tới / lùi = |MoveZ|).
    void KeepLockStance()
    {
        var info = animator.GetCurrentAnimatorStateInfo(0);
        bool inLock = lockKeepUpperStance && !forceStrafe &&   // chém thân trên: không vặn lưng, để nguyên động tác chém
                      (info.IsName("LockLocomotion") || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("LockLocomotion")));
        lockStanceWeight = Mathf.MoveTowards(lockStanceWeight, inLock ? 1f : 0f, Time.deltaTime / 0.2f);
        if (lockStanceWeight <= 0f) return;

        if (chestBone == null)
        {
            spineBone = spineBone != null ? spineBone : animator.GetBoneTransform(HumanBodyBones.Spine);
            chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
            leftArmBone = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rightArmBone = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            if (spineBone == null || chestBone == null || leftArmBone == null || rightArmBone == null) { lockKeepUpperStance = false; return; }
        }

        // Hướng thân trên hiện tại = vuông góc với đường nối 2 vai (trên mặt phẳng ngang)
        Vector3 across = rightArmBone.position - leftArmBone.position; across.y = 0f;
        if (across.sqrMagnitude < 0.0001f) return;
        float current = Vector3.SignedAngle(transform.forward, Vector3.Cross(across, Vector3.up), Vector3.up);

        float w = lockStanceWeight * Mathf.Clamp01(Mathf.Abs(animator.GetFloat(MoveZHash)));
        float turn = Mathf.Clamp(Mathf.DeltaAngle(current, lockStanceChestYaw), -80f, 80f) * w;
        // Chia đều cho lưng dưới và ngực để người vặn tự nhiên
        spineBone.rotation = Quaternion.AngleAxis(turn * 0.5f, Vector3.up) * spineBone.rotation;
        chestBone.rotation = Quaternion.AngleAxis(turn * 0.5f, Vector3.up) * chestBone.rotation;
    }

    // ===================== NHẢY =====================

    void StartJump()
    {
        // Đang chạy (nhanh hơn nửa tốc độ đi bộ) -> nhảy chạy, còn lại -> nhảy tại chỗ
        bool running = currentSpeed > walkSpeed * 0.5f;
        float height = running ? runJumpHeight : idleJumpHeight;
        float airTime = running ? runJumpAirTime : idleJumpAirTime;

        // Công thức vật lý ném thẳng lên: muốn lên cao h và ở trên không T giây thì
        //   trọng lực g = 8h / T²   và   vận tốc bật lên v = g * T / 2
        // Nhờ vậy cú nhảy luôn khớp độ cao + thời gian của animation.
        jumpGravity = 8f * height / (airTime * airTime);
        verticalVelocity = jumpGravity * airTime * 0.5f;
        isJumping = true;
        jumpTimer = 0f;
        jumpAirTime = airTime;

        if (animator)
        {
            if (running) animator.CrossFadeInFixedTime("JumpRun", 0.1f, 0, 0f);
            // Nhảy tại chỗ: bắt đầu animation từ giây thứ idleJumpAnimSkip (bỏ đoạn nhún)
            else animator.CrossFadeInFixedTime("JumpIdle", 0.05f, 0, idleJumpAnimSkip);
        }
    }

    /// <summary>
    /// Coi như đang đứng yên trên đất: bỏ trạng thái nhảy / rơi / khựng sau tiếp đất.
    /// Dùng khi bị dịch chuyển tức thời xuống đất (vd ám sát từ trên cao).
    /// </summary>
    public void ResetAirState()
    {
        isJumping = false;
        isFalling = false;
        airTimer = 0f;
        verticalVelocity = -2f;
        landLockTimer = 0f;
        // Đang diễn animation nhảy / rơi (vd rơi xuống vực rồi được đưa về mép) -> về chạy / đứng ngay,
        // vì không có lần "chạm đất" nào để tự chuyển animation
        if (animator != null && IsInAirAnim())
            animator.CrossFadeInFixedTime(LocomotionState, 0.15f, 0, 0f);
    }

    bool IsInAirAnim()
    {
        var info = animator.GetCurrentAnimatorStateInfo(0);
        return info.IsName("JumpRun") || info.IsName("JumpIdle") || info.IsName("Fall") || info.IsName("Land");
    }

    // ===================== RƠI =====================

    void StartFall()
    {
        // Đang ngồi mà bước hụt khỏi mép -> đứng dậy (rơi ở tư thế đứng)
        if (IsCrouching) SetCrouch(false, true);
        isFalling = true;
        // Từ giờ dùng trọng lực thường (mạnh hơn trọng lực cú nhảy) -> rơi nhanh dần như thật
        isJumping = false;
        // Chỉ đổi sang animation rơi khi đang chạy/đứng/nhảy (đang trúng đòn hay né thì để yên)
        if (animator && IsInAirOrLocomotionAnim())
            animator.CrossFadeInFixedTime("Fall", 0.2f, 0, fallPoseTime);
    }

    /// <summary>Chạm đất sau khi nhảy hoặc rơi. hard = tiếp đất nặng (khuỵu gối, khựng lại).</summary>
    void Land(bool hard)
    {
        isJumping = false;
        isFalling = false;

        // Tiếng chân chạm đất: 2 tiếng bước gần như cùng lúc (2 chân). Tiếp đất nặng thì to và trầm hơn.
        float volume = hard ? 0.9f : 0.55f;
        float pitch = hard ? 0.8f : 1f;
        HitFeedback.PlaySound("step_" + Random.Range(1, 5), transform.position, volume, 0.05f, pitch);
        HitFeedback.PlaySound("step_" + Random.Range(1, 5), transform.position, volume * 0.8f, 0.05f, pitch);
        // Tiếng tiếp đất làm quái gần đó chú ý (nặng thì nghe xa hơn)
        Noise.Emit(transform.position, hard ? hardLandNoise : landNoise);
        // Chỉ đổi animation nếu đang diễn animation nhảy/rơi
        // (lỡ bị đánh giữa không trung thì để yên animation trúng đòn)
        if (animator == null || !IsInAirOrLocomotionAnim()) return;

        if (hard)
        {
            // Khuỵu gối tiếp đất, đứng khựng lại một chút.
            // State "Land" tự chuyển về Locomotion khi diễn xong (cài sẵn trong Animator).
            animator.CrossFadeInFixedTime("Land", 0.05f, 0, landAnimStart);
            landLockTimer = hardLandingLock;
            currentSpeed = speedVelocity = 0f;
        }
        else
        {
            animator.CrossFadeInFixedTime(LocomotionState, 0.15f, 0, 0f);
        }
    }

    bool IsInAirOrLocomotionAnim()
    {
        var info = animator.GetCurrentAnimatorStateInfo(0);
        return info.IsName("Locomotion") || info.IsName("LockLocomotion") || info.IsName("Crouch") || info.IsName("JumpRun") || info.IsName("JumpIdle") || info.IsName("Fall");
    }

    // ===================== NGỒI =====================

    /// <summary>
    /// Ngồi xuống (crouch = true) hoặc đứng dậy (false). Trả về false nếu không đứng dậy được
    /// (đang chui dưới vật gì thấp, đứng lên sẽ cụng đầu).
    /// force = true: đứng dậy bất chấp (lúc rơi khỏi mép), và không đổi animation (để animation rơi lo).
    /// </summary>
    public bool SetCrouch(bool crouch, bool force = false)
    {
        if (crouch == IsCrouching) return true;
        if (!crouch && !force && !HasHeadroom()) return false;

        IsCrouching = crouch;
        // Thu nhỏ / trả lại vùng va chạm. Giữ nguyên đáy (lòng bàn chân), chỉ hạ đỉnh đầu xuống,
        // nhờ vậy ngồi thì chui được qua chỗ thấp và không bị rơi lọt xuống đất.
        float h = crouch ? crouchHeight : standHeight;
        controller.height = h;
        controller.center = new Vector3(controller.center.x, feetY + h * 0.5f, controller.center.z);

        // Đổi bộ animation di chuyển: "Crouch" (ngồi yên / đi khi ngồi) <-> "Locomotion" (đứng / đi / chạy)
        if (!force && animator && IsInAirOrLocomotionAnim())
            animator.CrossFadeInFixedTime(LocomotionState, crouchBlendTime, 0);
        return true;
    }

    // Phía trên đầu có đủ chỗ để đứng thẳng lên không?
    // Kiểm tra một "viên thuốc" (capsule) to bằng người đứng: chạm vật gì (không phải chính mình) = không đủ chỗ.
    bool HasHeadroom()
    {
        float r = controller.radius * 0.95f;
        Vector3 bottom = transform.position + Vector3.up * (feetY + crouchHeight - r);
        Vector3 top = transform.position + Vector3.up * (feetY + standHeight - r);
        foreach (var c in Physics.OverlapCapsule(bottom, top, r, ~0, QueryTriggerInteraction.Ignore))
            if (!c.transform.IsChildOf(transform)) return false;
        return true;
    }
}
