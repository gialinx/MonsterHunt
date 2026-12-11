using UnityEngine;

/// <summary>
/// Leo thang + bám gờ (gắn lên Player, cạnh PlayerMovement / PlayerCombat).
///
/// THANG (Ladder): đứng ở chân / đầu thang bấm G / RT để bám.
///   W / S (cần trái lên / xuống) = leo lên / xuống (clip Climbing Ladder, leo xuống = phát ngược).
///   Leo tới đỉnh tự trèo qua mép (clip Braced Hang To Crouch). Xuống tới chân thang tự bước ra.
///   Shift / B = buông tay rơi xuống.
/// GỜ (Ledge): đang nhảy / rơi mà tay chạm tới gờ có đánh dấu thì tự bám (tư thế = khung đầu clip Braced Hang To Crouch).
///   W (cần trái lên) = trèo lên, Shift / B = buông tay.
///
/// Lúc đang leo: PlayerCombat ở trạng thái Climbing (không chém / đỡ / dùng item), PlayerMovement tạm nghỉ
/// (externalControl), vị trí nhân vật do script này đặt. Bị đánh / choáng / chết = tuột tay rơi xuống.
///
/// Chuyển động lên / xuống lấy từ chính animation (root motion, PlayerCombat.OnAnimatorMove chuyển sang OnRootMotion),
/// nhờ vậy tay chân khớp với tốc độ leo, phát ngược clip thì tự đi xuống.
/// </summary>
[RequireComponent(typeof(PlayerCombat))]
public class Climbing : MonoBehaviour
{
    // Phím bấm của nhân vật này (chỉ người chơi máy mình nhận phím, xem PlayerControls.cs)
    PlayerControls controls;
    PlayerControls Controls => controls ?? (controls = PlayerIdentity.ControlsOf(this));

    [Header("Thang")]
    [Tooltip("Lúc leo: gốc nhân vật đứng cách mặt phẳng bậc thang bao xa (m)")]
    public float ladderWallDistance = 0.4f;
    [Tooltip("Gốc nhân vật còn thấp hơn mặt trên chỗ trèo lên ngần này (m) thì chuyển sang động tác trèo qua mép")]
    public float ladderTopSwitch = 1.64f;
    [Tooltip("Đẩy cần / bấm phím nhẹ hơn mức này thì coi như không bấm (đứng yên trên thang)")]
    public float ladderDeadzone = 0.25f;
    [Tooltip("Tốc độ leo thang (x lần tốc độ gốc của clip, 1 = 0.6 m/s)")]
    public float ladderSpeed = 1.3f;

    [Header("Gờ (Ledge)")]
    [Tooltip("Lúc treo: mặt trên của gờ cao hơn gốc nhân vật bao nhiêu (m). Khớp với tư thế tay trong clip.")]
    public float hangHandHeight = 1.28f;
    [Tooltip("Lúc treo: gốc nhân vật cách mép gờ bao xa (m)")]
    public float hangWallDistance = 0.35f;
    [Tooltip("Tự bám khi gờ cao hơn gốc nhân vật trong khoảng [Hang Hand Height + min, Hang Hand Height + max] (m)")]
    public float grabMinOffset = -0.3f;
    public float grabMaxOffset = 0.6f;
    [Tooltip("Cách mép gờ (theo chiều ngang) không quá ngần này (m) thì bám được")]
    public float grabReach = 0.9f;
    [Tooltip("Lệch sang ngang ra ngoài đoạn có vạch vàng quá ngần này (m) thì không bám (chỉ bám đúng chỗ đánh dấu)")]
    public float grabSideTolerance = 0.35f;
    [Tooltip("Vừa buông tay thì bao lâu (giây) sau mới bám lại được (để không bám lại ngay cái gờ vừa buông)")]
    public float regrabDelay = 0.6f;
    [Tooltip("Bám gờ xong phải treo ít nhất ngần này (giây) thì giữ W mới trèo lên " +
             "(nhảy tới vách mà vẫn giữ W thì treo một chút rồi tự trèo, không giật thẳng lên)")]
    public float minHangTime = 0.05f;

    [Header("Trèo qua mép (clip Braced Hang To Crouch)")]
    [Tooltip("Cả clip đưa người lên cao bao nhiêu (m) - đo từ clip, đừng đổi")]
    public float clipRise = 1.28f;
    [Tooltip("Cả clip đưa người tới trước bao nhiêu (m) - đo từ clip, đừng đổi")]
    public float clipForward = 0.67f;
    [Tooltip("Độ dài clip (giây)")]
    public float clipLength = 1.133f;
    [Tooltip("Trèo xong thì đứng cách mép vào trong bao xa (m)")]
    public float topInset = 0.4f;
    [Tooltip("Thời gian kéo người vào đúng chỗ bám (giây)")]
    public float snapTime = 0.18f;

    /// <summary>Đang leo thang / treo / trèo không.</summary>
    public bool IsClimbing => mode != Mode.None;

    enum Mode { None, Ladder, Hang, ClimbingUp, ClimbingDown }
    Mode mode;

    static readonly int ClimbSpeedHash = Animator.StringToHash("ClimbSpeed");

    PlayerCombat combat;
    PlayerMovement movement;
    Animator animator;

    Ladder ladder;           // thang đang leo (null = đang treo gờ)
    float ladderY;           // độ cao gốc nhân vật trên thang
    Vector3 edge;            // điểm trên mép (mặt trên) chỗ trèo qua
    Vector3 facing;          // hướng mặt lúc leo (nhìn vào vách)
    float upY, upF;          // tiến độ trèo qua mép theo chiều cao / chiều tới (0 = đang treo, 1 = đã lên trên)
    float modeTimer;
    float regrabTime;
    bool wasCrouching;       // trước khi leo đang ngồi không (leo xong trở lại dáng đó)

    // Kéo người vào chỗ bám cho mượt (không nhảy cóc)
    Vector3 snapFromPos;
    Quaternion snapFromRot;
    float snapTimer, snapDuration;

    void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        movement = GetComponent<PlayerMovement>();
        animator = GetComponentInChildren<Animator>();
    }

    void Update()
    {
        if (GameManager.IsPaused) return;

        if (mode == Mode.None) { TryGrabLedge(); return; }

        // Bị đánh / choáng / chết... (PlayerCombat đã đổi trạng thái) -> tuột tay, animation của trạng thái mới tự lo
        if (combat.State != PlayerCombat.CombatState.Climbing) { Release(false); return; }

        modeTimer += Time.deltaTime;
        switch (mode)
        {
            case Mode.Ladder:
                float input = Controls.Move.y;
                if (Mathf.Abs(input) < ladderDeadzone) input = 0f;
                // Tốc độ phát clip = mức đẩy cần x ladderSpeed (âm = phát ngược = leo xuống). Damp cho đỡ giật khi dừng / đổi chiều.
                animator.SetFloat(ClimbSpeedHash, input * ladderSpeed, 0.08f, Time.deltaTime);
                if (Controls.DodgePressed) Release(true);
                break;

            case Mode.Hang:
                animator.SetFloat(ClimbSpeedHash, 0f);
                // Giữ W (cần trái lên) = trèo lên
                if (modeTimer >= minHangTime && Controls.Move.y > 0.5f) StartClimbUp(0.15f);
                else if (Controls.DodgePressed) Release(true);
                break;

            case Mode.ClimbingUp:
                if (modeTimer >= clipLength) FinishOnTop();
                break;

            case Mode.ClimbingDown:
                if (modeTimer >= clipLength) StartLadderAt(ladder.TopY - ladderTopSwitch, 0.15f);
                break;
        }
    }

    // ===================== VỊ TRÍ (chạy trong lúc Animator cập nhật, ngay sau Update) =====================

    /// <summary>PlayerCombat.OnAnimatorMove gọi khi đang leo: delta = quãng animation muốn di chuyển trong frame này.</summary>
    public void OnRootMotion(Vector3 delta)
    {
        if (mode == Mode.None) return;

        Vector3 pos;
        switch (mode)
        {
            case Mode.Ladder:
                ladderY += delta.y;
                if (ladderY <= ladder.Bottom.y)
                {
                    ladderY = ladder.Bottom.y;
                    // Chỉ bước ra khi người chơi đang bấm leo xuống (lúc vừa bám, animation đang hòa
                    // từ dáng đứng có thể tụt vài mm -> không được tính là xuống tới chân thang)
                    if (Controls.Move.y < -ladderDeadzone) { ExitLadderBottom(); return; }
                }
                if (ladderY >= ladder.TopY - ladderTopSwitch && animator.GetFloat(ClimbSpeedHash) > 0f)
                {
                    ladderY = ladder.TopY - ladderTopSwitch;
                    StartClimbUp(0.2f);   // tới đỉnh -> trèo qua mép
                    return;
                }
                pos = LadderPoint(ladderY);
                break;

            case Mode.ClimbingUp:
            case Mode.ClimbingDown:
                // Tiến độ theo đúng chuyển động của clip (phát ngược thì delta âm -> tiến độ giảm)
                upY = Mathf.Clamp01(upY + delta.y / clipRise);
                upF = Mathf.Clamp01(upF + Vector3.Dot(delta, facing) / clipForward);
                pos = ClimbUpPoint(upY, upF);
                break;

            default:   // Hang
                pos = HangPoint();
                break;
        }
        ApplyPose(pos);
    }

    Vector3 LadderPoint(float y)
    {
        Vector3 p = ladder.Bottom - facing * ladderWallDistance;
        p.y = y;
        return p;
    }

    Vector3 HangPoint() => edge - Vector3.up * hangHandHeight - facing * hangWallDistance;
    Vector3 TopPoint() => edge + facing * topInset;

    // Vị trí giữa lúc treo (0) và lúc đã đứng trên mép (1), tách riêng chiều cao và chiều tới
    Vector3 ClimbUpPoint(float ky, float kf)
    {
        Vector3 low = HangPoint(), high = TopPoint();
        Vector3 flatLow = new Vector3(low.x, 0f, low.z), flatHigh = new Vector3(high.x, 0f, high.z);
        Vector3 p = Vector3.Lerp(flatLow, flatHigh, kf);
        p.y = Mathf.Lerp(low.y, high.y, ky);
        return p;
    }

    void BeginSnap(float time)
    {
        snapFromPos = transform.position;
        snapFromRot = transform.rotation;
        snapDuration = time;
        snapTimer = 0f;
    }

    void ApplyPose(Vector3 pos)
    {
        Quaternion rot = Quaternion.LookRotation(facing);
        if (snapTimer < snapDuration)
        {
            snapTimer += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(snapTimer / snapDuration));
            pos = Vector3.Lerp(snapFromPos, pos, k);
            rot = Quaternion.Slerp(snapFromRot, rot, k);
        }
        // Đặt thẳng vị trí (PlayerMovement đang nghỉ nên không ai gọi CharacterController.Move).
        // Lúc thôi leo sẽ gọi Physics.SyncTransforms để CharacterController nhận vị trí mới.
        transform.SetPositionAndRotation(pos, rot);
    }

    // ===================== BẮT ĐẦU / KẾT THÚC =====================

    /// <summary>Ladder gọi khi người chơi bấm tương tác. fromTop = đang đứng ở đầu thang (leo xuống).</summary>
    public void StartLadder(Ladder l, bool fromTop)
    {
        if (mode != Mode.None) return;
        bool crouched = movement.IsCrouching;   // nhớ trước khi BeginClimb (nó làm đứng dậy)
        if (!combat.BeginClimb()) return;
        wasCrouching = crouched;
        ClearCrouchLayer();
        ladder = l;
        facing = l.Forward;
        edge = l.TopEdge;
        movement.externalControl = true;

        if (fromTop)
        {
            // Đứng trên đỉnh: phát ngược clip trèo qua mép (từ cuối về đầu) rồi chuyển sang thang
            mode = Mode.ClimbingDown;
            modeTimer = 0f;
            upY = upF = 1f;
            BeginSnap(0.25f);
            animator.SetFloat(ClimbSpeedHash, -1f);
            animator.CrossFadeInFixedTime("ClimbUp", 0.2f, 0, clipLength - 0.01f);
        }
        else
        {
            StartLadderAt(l.Bottom.y, snapTime);
        }
    }

    void StartLadderAt(float y, float snap)
    {
        mode = Mode.Ladder;
        modeTimer = 0f;
        ladderY = y;
        BeginSnap(snap);
        animator.SetFloat(ClimbSpeedHash, 0f);
        animator.CrossFadeInFixedTime("ClimbLadder", 0.2f, 0, 0f);
    }

    void StartClimbUp(float fade)
    {
        mode = Mode.ClimbingUp;
        modeTimer = 0f;
        upY = upF = 0f;
        BeginSnap(fade);
        animator.SetFloat(ClimbSpeedHash, 1f);
        animator.CrossFadeInFixedTime("ClimbUp", fade, 0, 0f);
    }

    // Đang nhảy / rơi: có gờ nào trong tầm tay thì bám
    void TryGrabLedge()
    {
        if (Time.time < regrabTime || Ledge.All.Count == 0) return;
        if (combat.State != PlayerCombat.CombatState.Free || !movement.IsAirborne) return;

        Vector3 me = transform.position;
        Ledge best = null;
        Vector3 bestPoint = Vector3.zero;
        float bestDist = float.MaxValue;
        foreach (var l in Ledge.All)
        {
            Vector3 p = l.ClosestPoint(me);
            Vector3 d = p - me;
            float h = d.y;
            if (h < hangHandHeight + grabMinOffset || h > hangHandHeight + grabMaxOffset) continue;
            Vector3 f = l.Forward;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            float ahead = Vector3.Dot(flat, f);   // mép ở phía trước mình bao xa (theo hướng vào vách)
            if (ahead < -0.1f || ahead > grabReach) continue;
            // Phần lệch sang ngang: đứng ngoài đoạn có vạch vàng (p bị kẹp về đầu đoạn) thì không bám
            if ((flat - f * ahead).magnitude > grabSideTolerance) continue;
            if (Vector3.Dot(transform.forward, f) < 0.2f) continue;     // phải đang quay mặt về phía vách
            if (ahead < bestDist) { bestDist = ahead; best = l; bestPoint = p; }
        }
        if (best == null) return;
        bool crouched = movement.IsCrouching;
        if (!combat.BeginClimb()) return;
        wasCrouching = crouched;
        ClearCrouchLayer();

        ladder = null;
        edge = bestPoint;
        facing = best.Forward;
        movement.externalControl = true;
        mode = Mode.Hang;
        modeTimer = 0f;
        BeginSnap(snapTime);
        animator.SetFloat(ClimbSpeedHash, 0f);
        animator.CrossFadeInFixedTime("ClimbUp", 0.12f, 0, 0f);   // khung đầu clip = tư thế treo
    }

    // Trèo qua mép xong: đứng trên mặt trên, trở lại dáng trước khi leo (ngồi hoặc đứng)
    void FinishOnTop()
    {
        transform.SetPositionAndRotation(TopPoint(), Quaternion.LookRotation(facing));
        EndClimbCommon();
        RestoreStance(0.3f);
    }

    void ExitLadderBottom()
    {
        transform.SetPositionAndRotation(LadderPoint(ladder.Bottom.y), Quaternion.LookRotation(facing));
        EndClimbCommon();
        RestoreStance(0.2f);
    }

    // Trở lại dáng trước khi leo: đang ngồi thì ngồi lại (không đủ chỗ thì thôi), không thì đứng
    void RestoreStance(float fade)
    {
        if (wasCrouching) movement.SetCrouch(true);
        animator.CrossFadeInFixedTime(movement.LocomotionState, fade, 0, 0f);
    }

    // Layer thân trên lúc ngồi (CrouchUpper) do PlayerMovement bật / tắt dần, nhưng lúc leo PlayerMovement nghỉ
    // -> tắt ngay ở đây, không thì thân trên vẫn giữ dáng ngồi đè lên animation leo
    void ClearCrouchLayer()
    {
        int layer = animator.GetLayerIndex("CrouchUpper");
        if (layer >= 0) animator.SetLayerWeight(layer, 0f);
    }

    /// <summary>Buông tay. playFall = tự bật animation rơi (buông chủ động); false = để animation bị đánh / chết.</summary>
    void Release(bool playFall)
    {
        EndClimbCommon();
        regrabTime = Time.time + regrabDelay;
        if (playFall) animator.CrossFadeInFixedTime("Fall", 0.15f, 0, 0f);
    }

    void EndClimbCommon()
    {
        mode = Mode.None;
        ladder = null;
        movement.externalControl = false;
        Physics.SyncTransforms();          // CharacterController nhận vị trí đã đặt thẳng
        combat.EndClimb();
        movement.ResetAirState();
        animator.SetFloat(ClimbSpeedHash, 1f);
    }

    // ===================== CHỮ HƯỚNG DẪN (tạm, OnGUI) =====================

    GUIStyle hintStyle;

    void OnGUI()
    {
        if (mode != Mode.Ladder && mode != Mode.Hang) return;
        if (GameManager.IsPaused) return;
        if (hintStyle == null)
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        bool pad = GameInput.UsingGamepad;
        string drop = pad ? "B" : "Shift";
        string text = mode == Mode.Ladder
            ? (pad ? "[Cần trái ▲▼] Leo lên / xuống" : "[W / S] Leo lên / xuống") + "     [" + drop + "] Buông tay"
            : "[" + (pad ? "Cần trái ▲" : "W") + "] Trèo lên     [" + drop + "] Buông tay";
        GUI.Label(new Rect(0, Screen.height * 0.68f, Screen.width, 30), text, hintStyle);
    }
}
