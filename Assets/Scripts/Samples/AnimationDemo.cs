using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// SCRIPT MẪU (để học): 3 cách điều khiển animation nhân vật thường dùng.
/// Gắn lên nhân vật có Animator (vd Player). Chỉ để xem / thử, game không dùng script này.
///
///   PHẦN 1 – ĐỔI ANIMATION
///     1a. Chuyển sang 1 state có sẵn trong Animator Controller (CrossFade)       -> phím 1
///     1b. Thay hẳn 1 clip bằng clip khác lúc game đang chạy (Override Controller) -> phím 2
///
///   PHẦN 2 – THÂN TRÊN / THÂN DƯỚI (layer + Avatar Mask)
///     Bật / tắt 1 layer chỉ ảnh hưởng nửa người trên                              -> phím 3
///
///   PHẦN 3 – XOAY CHỦ ĐỘNG (chỉnh xương sau khi animation chạy xong)
///     Vặn lưng + ngực + đầu nhìn về 1 mục tiêu                                     -> phím 4
/// </summary>
public class AnimationDemo : MonoBehaviour
{
    // ===================== PHẦN 1a: CHUYỂN STATE =====================
    [Header("1a. Chuyển state (phím 1)")]
    [Tooltip("Tên state trong Animator Controller (phải đúng chính tả, vd \"Crouch\", \"Locomotion\")")]
    public string stateName = "Crouch";
    [Tooltip("Thời gian trộn từ animation cũ sang mới (giây). 0 = đổi phắt, giật cục.")]
    public float fadeTime = 0.25f;

    // ===================== PHẦN 1b: THAY CLIP =====================
    [Header("1b. Thay clip (phím 2)")]
    [Tooltip("Clip đang dùng trong controller muốn thay ra (kéo clip vào đây, vd Idle)")]
    public AnimationClip originalClip;
    [Tooltip("Clip mới thay vào chỗ đó (vd CrouchIdle)")]
    public AnimationClip replacementClip;

    // ===================== PHẦN 2: THÂN TRÊN =====================
    [Header("2. Thân trên (phím 3)")]
    [Tooltip("Tên layer có Avatar Mask nửa người trên (trong controller của Player là \"CrouchUpper\")")]
    public string upperLayerName = "CrouchUpper";
    [Tooltip("Thời gian bật / tắt dần layer (giây)")]
    public float layerFadeTime = 0.25f;

    // ===================== PHẦN 3: XOAY CHỦ ĐỘNG =====================
    [Header("3. Xoay chủ động (phím 4)")]
    [Tooltip("Thân trên (lưng, ngực, đầu) xoay về phía vật này. Để trống = về phía camera.")]
    public Transform lookTarget;
    [Tooltip("Xoay tối đa bao nhiêu độ (không cho vặn người quá đà)")]
    public float maxTurn = 70f;
    [Tooltip("Chia góc xoay cho từng khớp: lưng / ngực / đầu (cộng lại nên = 1)")]
    [Range(0f, 1f)] public float spineShare = 0.3f, chestShare = 0.4f, headShare = 0.3f;

    Animator animator;
    RuntimeAnimatorController originalController;   // nhớ controller gốc để trả lại khi tắt 1b
    bool clipSwapped;
    int upperLayer = -1;
    float upperTarget;      // trọng số muốn đạt của layer thân trên (0 hoặc 1)
    bool aimOn;
    float aimWeight;        // bật / tắt dần phần xoay chủ động
    Transform spine, chest, head;

    void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        originalController = animator.runtimeAnimatorController;

        // Tìm số thứ tự layer theo tên (-1 = không có layer đó)
        upperLayer = animator.GetLayerIndex(upperLayerName);

        // Lấy xương theo TÊN CHUẨN Humanoid -> chạy với mọi nhân vật Humanoid, không cần biết tên xương thật
        spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        chest = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit1Key.wasPressedThisFrame) PlayState();
        if (kb.digit2Key.wasPressedThisFrame) ToggleClipSwap();
        if (kb.digit3Key.wasPressedThisFrame) upperTarget = upperTarget > 0.5f ? 0f : 1f;
        if (kb.digit4Key.wasPressedThisFrame) aimOn = !aimOn;

        // PHẦN 2: đẩy trọng số layer từ từ về mục tiêu (0 = tắt hẳn, 1 = thân trên theo layer này 100%)
        if (upperLayer >= 0)
        {
            float w = animator.GetLayerWeight(upperLayer);
            w = Mathf.MoveTowards(w, upperTarget, Time.deltaTime / Mathf.Max(0.01f, layerFadeTime));
            animator.SetLayerWeight(upperLayer, w);
        }
    }

    // ---------- PHẦN 1a ----------
    void PlayState()
    {
        // CrossFadeInFixedTime(tên state, thời gian trộn, layer, bắt đầu từ giây thứ mấy của clip)
        // Layer 0 = Base Layer (toàn thân). Muốn chỉ đổi thân trên thì truyền số layer thân trên vào.
        animator.CrossFadeInFixedTime(stateName, fadeTime, 0, 0f);
        Debug.Log("[AnimationDemo] Chuyển sang state: " + stateName);
    }

    // ---------- PHẦN 1b ----------
    void ToggleClipSwap()
    {
        if (originalClip == null || replacementClip == null) { Debug.Log("[AnimationDemo] Chưa kéo clip vào 1b"); return; }

        if (clipSwapped)
        {
            animator.runtimeAnimatorController = originalController;   // trả lại controller gốc
            clipSwapped = false;
            return;
        }

        // Override Controller = "bản sao" của controller gốc, giữ nguyên state / transition / tham số,
        // chỉ đổi clip bên trong. Mọi state đang dùng originalClip sẽ phát replacementClip thay thế.
        var over = new AnimatorOverrideController(originalController);
        var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        over.GetOverrides(pairs);   // danh sách (clip gốc, clip thay) của mọi clip trong controller
        for (int i = 0; i < pairs.Count; i++)
            if (pairs[i].Key == originalClip)
                pairs[i] = new KeyValuePair<AnimationClip, AnimationClip>(originalClip, replacementClip);
        over.ApplyOverrides(pairs);

        // Lưu ý: gán controller mới làm Animator chạy lại từ state mặc định (bị giật 1 cái).
        // Nên đổi lúc nhân vật đứng yên, hoặc lúc chuyển màn / thay vũ khí.
        animator.runtimeAnimatorController = over;
        clipSwapped = true;
    }

    // ---------- PHẦN 3 ----------
    // LateUpdate chạy SAU khi Animator đã đặt tư thế cho frame này.
    // Xoay xương ở đây = "đè" lên animation, chỉ cho frame này (frame sau Animator lại đặt tư thế mới,
    // nên phải xoay lại mỗi frame -> không bao giờ bị cộng dồn).
    void LateUpdate()
    {
        aimWeight = Mathf.MoveTowards(aimWeight, aimOn ? 1f : 0f, Time.deltaTime / 0.2f);
        if (aimWeight <= 0f || chest == null) return;

        // Muốn nhìn về đâu (chỉ tính theo mặt phẳng ngang, tức xoay trái / phải)
        Vector3 targetPos = lookTarget != null ? lookTarget.position
                          : Camera.main != null ? Camera.main.transform.position + Camera.main.transform.forward * 20f
                          : transform.position + transform.forward;
        Vector3 wanted = targetPos - chest.position; wanted.y = 0f;
        Vector3 facing = transform.forward;         facing.y = 0f;
        if (wanted.sqrMagnitude < 0.001f) return;

        // Lệch bao nhiêu độ so với hướng mặt nhân vật (âm = bên trái, dương = bên phải), giới hạn ±maxTurn
        float turn = Mathf.Clamp(Vector3.SignedAngle(facing, wanted, Vector3.up), -maxTurn, maxTurn) * aimWeight;

        // Chia góc cho nhiều khớp: vặn ở 1 chỗ trông gãy người, chia đều thì cong tự nhiên.
        // Quaternion.AngleAxis(góc, trục) * rotation = xoay thêm quanh trục thẳng đứng của thế giới.
        // Khớp con (ngực, đầu) tự đi theo khớp cha (lưng), nên mỗi khớp chỉ xoay THÊM phần của nó.
        if (spine) spine.rotation = Quaternion.AngleAxis(turn * spineShare, Vector3.up) * spine.rotation;
        chest.rotation = Quaternion.AngleAxis(turn * chestShare, Vector3.up) * chest.rotation;
        if (head) head.rotation = Quaternion.AngleAxis(turn * headShare, Vector3.up) * head.rotation;

        // Cách khác cho riêng ĐẦU + MẮT (Humanoid): bật "IK Pass" ở layer trong Animator, rồi trong
        // OnAnimatorIK(int layer) gọi animator.SetLookAtWeight(1f) và animator.SetLookAtPosition(targetPos).
    }
}
