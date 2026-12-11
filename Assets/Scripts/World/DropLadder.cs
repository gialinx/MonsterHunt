using UnityEngine;

/// <summary>
/// Thang LỐI TẮT kiểu Souls: lúc đầu thang bị kéo lên, nằm trên mép vách → ở dưới không leo được.
/// Đứng TRÊN mép bấm F / RT = thả thang xuống, từ đó leo lên / xuống tự do. Thả rồi thì nhớ mãi
/// (lưu vào file thế giới ở lần chạm tượng kế tiếp, chung danh sách với cửa đã mở khóa).
///
/// Cách đặt: object này đặt ở đâu cũng được (thường là cha của thang), kéo cái Ladder (đã đặt đúng chỗ
/// như thang thường, tư thế ĐÃ THẢ) vào ô "ladder". Lúc chạy script tự đặt thang nằm trên mép vách.
/// Chơi chung: thả thang đi qua Host (WorldState.RaiseFlag) nên mọi máy cùng thấy.
/// </summary>
public class DropLadder : Interactable
{
    [Tooltip("Mã riêng của lối tắt này (lưu save)")]
    public string shortcutId = "Shortcut_1";
    [Tooltip("Cái thang (đặt ở tư thế đã thả xuống)")]
    public Ladder ladder;
    [Tooltip("Thời gian thang rơi xuống (giây)")]
    public float dropTime = 0.8f;

    Vector3 downPos, upPos;
    Quaternion downRot, upRot;
    bool lowered;
    float progress = 1f;   // 0 → 1: đang thả
    float nextCheck;

    public override string PromptText => "THẢ THANG XUỐNG";

    void Reset() => interactRange = 1.6f;

    void Awake()
    {
        var t = ladder.transform;
        downPos = t.position;
        downRot = t.rotation;
        // Tư thế kéo lên: nằm ngang trên mặt vách, chân thang ở mép, thân thang chĩa vào trong
        Vector3 f = ladder.Forward;
        upRot = Quaternion.LookRotation(Vector3.down, f);
        upPos = ladder.TopEdge + f * 0.4f + Vector3.up * 0.06f;
    }

    void Start()
    {
        lowered = WorldState.IsDoorUnlocked(shortcutId);
        progress = 1f;
        ApplyPose(lowered ? 1f : 0f);
        ladder.enabled = lowered;
        if (lowered) enabled = false;   // đã thả từ trước: không hiện chữ "THẢ THANG"
    }

    bool IsAbove(Vector3 p) => p.y > ladder.Bottom.y + ladder.height * 0.5f;

    public override Vector3 InteractPointFor(Vector3 from) =>
        IsAbove(from) ? upPos + ladder.Forward * 0.6f : ladder.Bottom - ladder.Forward * 0.5f;

    public override string BlockedReason(PlayerInteractor who)
    {
        if (lowered) return "Thang đã thả xuống";
        if (!IsAbove(who.transform.position)) return "Thang bị kéo lên trên vách, không với tới";
        return null;
    }

    public override void Interact(PlayerInteractor who)
    {
        if (lowered) return;
        var user = who.GetComponent<ItemUser>();
        if (user != null) user.PlayPickup();   // động tác cúi xuống đẩy thang
        WorldState.RaiseFlag(WorldState.FlagShortcut, shortcutId);
        BeginDrop();   // máy mình thả ngay cho khỏi thấy trễ
    }

    void BeginDrop()
    {
        if (lowered) return;
        lowered = true;
        progress = 0f;
    }

    void Update()
    {
        // Người khác thả thang (hoặc khách vừa nhận thế giới của Host) → thả theo
        if (!lowered && Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.25f;
            if (WorldState.IsDoorUnlocked(shortcutId)) BeginDrop();
        }
        if (progress >= 1f) return;
        progress = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(0.05f, dropTime));
        ApplyPose(progress * progress);   // rơi nhanh dần
        if (progress >= 1f)
        {
            ladder.enabled = true;   // giờ mới leo được
            enabled = false;         // thôi hiện chữ "THẢ THANG"
        }
    }

    void ApplyPose(float k)
    {
        ladder.transform.SetPositionAndRotation(Vector3.Lerp(upPos, downPos, k), Quaternion.Slerp(upRot, downRot, k));
    }
}
