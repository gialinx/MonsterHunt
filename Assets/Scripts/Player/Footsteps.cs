using UnityEngine;

/// <summary>
/// Tiếng bước chân tự động: theo dõi độ cao 2 bàn chân trong animation,
/// bàn chân vừa NHẤC LÊN rồi HẠ XUỐNG chạm đất thì phát 1 tiếng bước (ngẫu nhiên step_1..4).
/// Nhờ vậy đi / chạy / đi khi đỡ đều tự khớp nhịp chân, không cần hẹn giờ cho từng animation.
/// </summary>
[RequireComponent(typeof(PlayerMovement))]
public class Footsteps : MonoBehaviour
{
    [Tooltip("Bàn chân thấp hơn độ cao này (m, tính từ gót nhân vật) = đang chạm đất")]
    public float groundedHeight = 0.125f;
    [Tooltip("Bàn chân cao hơn độ cao này = đã nhấc lên (phải nhấc lên rồi mới tính bước tiếp theo)")]
    public float liftedHeight = 0.15f;
    [Tooltip("Âm lượng khi chạy / khi đi")]
    public float runVolume = 0.3f;
    public float walkVolume = 0.175f;
    [Tooltip("Tốc độ tối thiểu (m/s) mới phát tiếng bước, tránh kêu khi đứng nhún tại chỗ")]
    public float minSpeed = 0.3f;

    static readonly string[] StepSounds = { "step_1", "step_2", "step_3", "step_4" };
    static readonly int SpeedHash = Animator.StringToHash("Speed");

    PlayerMovement movement;
    PlayerCombat combat;
    Animator animator;
    Transform leftFoot, rightFoot;
    bool leftLifted, rightLifted;
    int lastSound = -1;

    void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        combat = GetComponent<PlayerCombat>();
        animator = GetComponentInChildren<Animator>();
        if (animator)
        {
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }
    }

    // ----- Con rối (nhân vật của người chơi MÁY KHÁC, NetworkPlayer bật) -----
    // PlayerMovement / PlayerCombat của con rối không chạy (vị trí do mạng đặt) -> tự đoán từ chuyển động thật:
    // tốc độ = quãng đường đi được mỗi khung hình, chạm đất = dò tia ngắn xuống dưới chân.
    [HideInInspector] public bool remote;
    [Tooltip("Con rối: nhanh hơn mức này (m/s) thì coi như đang lăn / lao, không kêu bước chân")]
    public float remoteMaxStepSpeed = 8.5f;
    [Tooltip("Con rối: rơi nhanh hơn mức này (m/s) rồi chạm đất = tiếp đất nặng")]
    public float remoteHardFallSpeed = 10f;
    Vector3 lastPos;
    bool hasLastPos;
    float airTime, fallSpeed;

    // LateUpdate: animation đã đặt tư thế cho frame này
    void LateUpdate()
    {
        if (leftFoot == null || rightFoot == null) return;

        bool canStep;
        float speed;
        if (remote) RemoteState(out canStep, out speed);
        else
        {
            // Chỉ kêu khi đang đi/chạy trên mặt đất (không kêu khi lăn, chém, nhảy, choáng, chết)
            canStep = movement.IsGrounded &&
                      (combat == null || combat.State == PlayerCombat.CombatState.Free || combat.State == PlayerCombat.CombatState.Guarding);
            speed = Mathf.Max(animator.GetFloat(SpeedHash), movement.AnimMoveAmount);
        }

        CheckFoot(leftFoot, ref leftLifted, canStep, speed);
        CheckFoot(rightFoot, ref rightLifted, canStep, speed);
    }

    void RemoteState(out bool canStep, out float speed)
    {
        Vector3 p = transform.position;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 v = hasLastPos ? (p - lastPos) / dt : Vector3.zero;
        lastPos = p; hasLastPos = true;
        speed = new Vector2(v.x, v.z).magnitude;

        // Ma / đang ngã / chết: im lặng
        bool silent = combat != null && (combat.IsGhost || combat.AwaitingRevive || combat.IsDead);
        // Tia bắt đầu bên trong thân (không tự trúng thân mình), dò 0.45m xuống dưới chân
        bool grounded = Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, 0.45f, ~0, QueryTriggerInteraction.Ignore);

        if (!grounded) { airTime += dt; fallSpeed = Mathf.Max(fallSpeed, -v.y); }
        else
        {
            // Vừa chạm đất sau khi nhảy / rơi (bỏ qua bậc thềm nhỏ) -> tiếng tiếp đất giống PlayerMovement.Land
            if (airTime > 0.35f && !silent) PlayLanding(fallSpeed > remoteHardFallSpeed);
            airTime = 0f; fallSpeed = 0f;
        }
        canStep = grounded && !silent && speed <= remoteMaxStepSpeed;
    }

    void PlayLanding(bool hard)
    {
        float volume = hard ? 0.9f : 0.55f;
        float pitch = hard ? 0.8f : 1f;
        HitFeedback.PlaySound("step_" + Random.Range(1, 5), transform.position, volume, 0.05f, pitch);
        HitFeedback.PlaySound("step_" + Random.Range(1, 5), transform.position, volume * 0.8f, 0.05f, pitch);
    }

    void CheckFoot(Transform foot, ref bool lifted, bool canStep, float speed)
    {
        float height = foot.position.y - transform.position.y;
        if (height > liftedHeight)
        {
            lifted = true;
        }
        else if (lifted && height < groundedHeight)
        {
            lifted = false;   // vừa chạm đất
            if (canStep && speed >= minSpeed) PlayStep(foot.position, speed);
        }
    }

    void PlayStep(Vector3 at, float speed)
    {
        // Không lặp lại đúng tiếng vừa phát
        int i = Random.Range(0, StepSounds.Length);
        if (i == lastSound) i = (i + 1) % StepSounds.Length;
        lastSound = i;
        float volume = speed > movement.walkSpeed + 0.5f ? runVolume : walkVolume;
        if (movement.IsCrouching) volume *= 0.35f;   // đi lén: bước rất khẽ
        HitFeedback.PlaySound(StepSounds[i], at, volume, 0.08f);
    }
}
