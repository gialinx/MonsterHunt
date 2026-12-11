using UnityEngine;

/// <summary>
/// Thanh item nhanh (4 ô, góc dưới trái) + thông báo nhỏ ("Nhặt được ...", "Máu đã đầy").
/// Gắn lên Player. Tạm vẽ bằng OnGUI như HUD debug; sau này làm UI thật thì thay file này.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class ItemHUD : MonoBehaviour
{
    Inventory inventory;

    [Header("Khung ô (để trống thì vẽ ô vuông màu như cũ)")]
    public Texture2D slotFrame;           // Thin_Square_Button_img: ô thường
    public Texture2D selectedSlotFrame;   // Square_Button_img: ô đang chọn (viền dày hơn)

    // Lỗ trong suốt giữa khung, đo trên ảnh (pixel, tính từ góc TRÊN trái): icon đặt vừa vào lỗ này
    static readonly Rect ThinHole = new Rect(84, 54, 202, 214);     // ảnh 379 x 345
    static readonly Rect ThickHole = new Rect(80, 98, 185, 192);    // ảnh 344 x 373

    static string toastText;
    static float toastUntil = -999f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { toastText = null; toastUntil = -999f; }

    /// <summary>Hiện một dòng thông báo trong 2.5 giây.</summary>
    public static void Toast(string text)
    {
        toastText = text;
        toastUntil = Time.time + 2.5f;
    }

    void Awake() => inventory = GetComponent<Inventory>();

    void OnGUI()
    {
        if (!PlayerIdentity.IsLocalObject(this)) return;   // chỉ vẽ thanh item của người chơi máy mình
        if (inventory == null || GameManager.IsPaused) return;
        float s = Screen.height / 1080f;
        bool framed = slotFrame != null && selectedSlotFrame != null;
        float size = 84f * s;
        float gap = (framed ? 44f : 10f) * s;          // khung có gai nhô ra ngoài ô ~36px -> cách xa hơn
        float x0 = (framed ? 76f : 40f) * s;
        float y0 = Screen.height - size - 70f * s;

        for (int i = 0; i < Inventory.QuickSlots; i++)
        {
            var rect = new Rect(x0 + i * (size + gap), y0, size, size);
            bool selected = i == inventory.SelectedQuick;

            var old = GUI.color;
            if (framed)
            {
                // Nền tối trong lỗ khung (to hơn lỗ chút để không hở ở góc bo), rồi khung đè lên
                GUI.color = new Color(0.05f, 0.05f, 0.06f, 0.8f);
                GUI.DrawTexture(new Rect(rect.x - 4 * s, rect.y - 4 * s, rect.width + 8 * s, rect.height + 8 * s), Texture2D.whiteTexture);
                GUI.color = old;
            }
            else
            {
                GUI.color = selected ? new Color(1f, 0.85f, 0.4f, 0.95f) : new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
                GUI.color = new Color(0.08f, 0.08f, 0.1f, 0.9f);
                float b = (selected ? 3f : 1f) * s;
                GUI.DrawTexture(new Rect(rect.x + b, rect.y + b, rect.width - 2 * b, rect.height - 2 * b), Texture2D.whiteTexture);
                GUI.color = old;
            }

            var item = inventory.Quick[i];
            if (item != null)
            {
                int count = inventory.Count(item);
                GUI.color = count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                if (item.icon != null) GUI.DrawTexture(new Rect(rect.x + 6 * s, rect.y + 6 * s, rect.width - 12 * s, rect.height - 12 * s), item.icon.texture, ScaleMode.ScaleToFit);
                GUI.color = old;

                var cs = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
                cs.normal.textColor = count > 0 ? Color.white : new Color(1f, 0.4f, 0.4f);
                if (!framed) GUI.Label(new Rect(rect.x, rect.y, rect.width - 6 * s, rect.height - 2 * s), count.ToString(), cs);
            }

            // Khung ảnh: ô thường viền mảnh (tối đi chút), ô đang chọn viền dày sáng rõ
            if (framed)
            {
                DrawFrame(rect, selected ? selectedSlotFrame : slotFrame, selected ? ThickHole : ThinHole,
                          selected ? Color.white : new Color(0.75f, 0.75f, 0.75f));
                // Số lượng vẽ SAU khung để không bị viền che
                if (item != null)
                {
                    int count = inventory.Count(item);
                    var cs = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s), alignment = TextAnchor.LowerRight, fontStyle = FontStyle.Bold };
                    cs.normal.textColor = count > 0 ? Color.white : new Color(1f, 0.4f, 0.4f);
                    GUI.Label(new Rect(rect.x, rect.y, rect.width - 2 * s, rect.height + 2 * s), count.ToString(), cs);
                }
            }
        }

        // Tên + gợi ý phím dưới thanh
        var sel = inventory.SelectedItem;
        var hint = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.UpperLeft };
        hint.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
        string name = sel != null ? sel.displayName : "(trống)";
        GUI.Label(new Rect(x0 - (framed ? 20f : 0f) * s, y0 + size + (framed ? 38f : 4f) * s, 700 * s, 30 * s),
            name + "    [" + GameInput.UseItemLabel + "] Dùng   [" + GameInput.QuickCycleLabel + "] Đổi", hint);

        // Thông báo
        float left = toastUntil - Time.time;
        if (left > 0f && !string.IsNullOrEmpty(toastText))
        {
            var ts = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(28 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            ts.normal.textColor = new Color(1f, 0.95f, 0.8f, Mathf.Clamp01(left));
            GUI.Label(new Rect(0, Screen.height * 0.72f, Screen.width, 50 * s), toastText, ts);
        }
    }

    // Vẽ khung sao cho LỖ giữa khung trùng đúng ô `slot` (khung có gai nên to hơn ô)
    static void DrawFrame(Rect slot, Texture2D frame, Rect hole, Color tint)
    {
        float kx = slot.width / hole.width, ky = slot.height / hole.height;
        var r = new Rect(slot.x - hole.x * kx, slot.y - hole.y * ky, frame.width * kx, frame.height * ky);
        var old = GUI.color;
        GUI.color = tint;
        GUI.DrawTexture(r, frame);
        GUI.color = old;
    }
}
