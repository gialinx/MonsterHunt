using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 3 thanh posture / máu / mana của người chơi MÁY MÌNH, vẽ bằng ảnh thật (thay phần OnGUI tạm trong CombatDebugHUD).
/// Mỗi thanh gồm 3 lớp chồng khít lên nhau:
///   1. nền đen (dưới cùng)
///   2. ruột màu (đỏ / xanh / vàng) - bị CẮT bớt phía phải khi chỉ số giảm (cắt chứ không bóp méo ảnh,
///      nên họa tiết vẫn trùng với nền đen)
///   3. khung (trên cùng)
/// Script tự dựng Canvas lúc chạy game; chỉnh kích thước / vị trí bằng các ô trong Inspector.
/// </summary>
public class PlayerBarsHUD : MonoBehaviour
{
    // Có thanh ảnh thật thì CombatDebugHUD không vẽ thanh OnGUI của người chơi nữa
    public static bool Active { get; private set; }

    [Header("Ảnh")]
    public Sprite frame;          // Long_Bar_img
    public Sprite background;     // Long_White_Bar_img (10/12, trước là Long_Black_Bar_img)
    public Sprite healthFill;     // Long_Red_Bar_img
    public Sprite manaFill;       // Long_Blue_Bar_img
    public Sprite postureFill;    // Long_Yellow_Bar_img

    [Header("Vị trí (tính theo màn hình chuẩn 1920x1080)")]
    [Tooltip("Chiều rộng mỗi thanh (cả khung)")]
    public float barWidth = 600f;
    [Tooltip("Khoảng cách từ đáy màn hình tới tâm thanh dưới cùng (mana)")]
    public float bottomMargin = 40f;
    [Tooltip("Khoảng cách giữa tâm 2 thanh liền nhau")]
    public float spacing = 40f;

    [Header("Lỗ trong khung (đo trên ảnh Long_Bar_img 1536x170, tính theo tỉ lệ 0..1)")]
    public float holeLeft = 112f / 1536f;
    public float holeRight = 1416f / 1536f;
    [Tooltip("Tâm lỗ theo chiều dọc, tính từ ĐÁY ảnh")]
    public float holeCenterY = 82f / 170f;
    [Tooltip("Chiều cao ruột màu (lớn hơn lỗ một chút để viền khung che mép)")]
    public float fillHeight = 74f / 170f;

    [Header("Posture")]
    [Tooltip("Bật: posture co từ 2 bên vào giữa (giống Sekiro). Tắt: cắt từ phải sang như máu / mana")]
    public bool postureShrinkToCenter = false;

    class Bar
    {
        public RectMask2D mask;
        public Image fill, bg;
        public float width;
    }

    Bar hpBar, manaBar, postureBar;
    Canvas canvas;

    PlayerCombat player;
    Health hp;
    Mana mana;
    Posture posture;

    void Awake()
    {
        BuildCanvas();
    }

    void OnEnable() { Active = true; }
    void OnDisable() { Active = false; }

    // Domain Reload tắt: tự dọn biến static
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Active = false; }

    void BuildCanvas()
    {
        var go = new GameObject("PlayerBarsCanvas", typeof(RectTransform));
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -10;   // số nhỏ = vẽ trước = nằm DƯỚI menu Pause / túi đồ
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1f;   // co giãn theo chiều cao màn hình (giống OnGUI cũ)

        // Thứ tự từ dưới lên: mana, máu, posture
        manaBar = MakeBar("Mana", manaFill, bottomMargin);
        hpBar = MakeBar("Health", healthFill, bottomMargin + spacing);
        postureBar = MakeBar("Posture", postureFill, bottomMargin + spacing * 2f);
    }

    Bar MakeBar(string name, Sprite fillSprite, float centerY)
    {
        float frameH = frame != null ? barWidth * frame.rect.height / frame.rect.width : barWidth * 0.11f;

        // Object gốc của thanh = kích thước cả khung, neo giữa đáy màn hình
        var root = NewRect(name, canvas.transform);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = new Vector2(barWidth, frameH);
        root.anchoredPosition = new Vector2(0f, centerY);

        // Vùng lỗ của khung: nền + ruột đặt vào đây
        float holeW = barWidth * (holeRight - holeLeft);
        float holeH = frameH * fillHeight;
        float holeX = barWidth * ((holeLeft + holeRight) * 0.5f - 0.5f);
        float holeY = frameH * (holeCenterY - 0.5f);

        var b = new Bar { width = holeW };
        b.bg = NewImage("Nen", root, background, holeX, holeY, holeW, holeH);

        // Mặt nạ cắt ruột màu: thu hẹp mặt nạ (padding) = cắt bớt hình, ảnh bên trong giữ nguyên chỗ
        var maskRt = NewRect("CatBot", root);
        Place(maskRt, holeX, holeY, holeW, holeH);
        b.mask = maskRt.gameObject.AddComponent<RectMask2D>();
        b.fill = NewImage("Ruot", maskRt, fillSprite, 0f, 0f, holeW, holeH);

        NewImage("Khung", root, frame, 0f, 0f, barWidth, frameH);
        return b;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(w, h);
        rt.anchoredPosition = new Vector2(x, y);
    }

    static Image NewImage(string name, Transform parent, Sprite sprite, float x, float y, float w, float h)
    {
        var rt = NewRect(name, parent);
        Place(rt, x, y, w, h);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;   // không chặn chuột
        if (sprite == null) img.color = new Color(0, 0, 0, 0);
        return img;
    }

    // Chỉ theo người chơi máy mình (đổi bằng F10 / mạng thì tự chuyển)
    void FollowLocalPlayer()
    {
        var local = PlayerIdentity.Local;
        var c = local != null ? local.Combat : null;
        if (c == player) return;
        player = c;
        hp = c != null ? c.GetComponent<Health>() : null;
        mana = c != null ? c.GetComponent<Mana>() : null;
        posture = c != null ? c.PostureBar : null;
    }

    void LateUpdate()
    {
        FollowLocalPlayer();
        canvas.enabled = player != null;
        if (player == null) return;

        // Máu
        SetRatio(hpBar, hp != null ? hp.Ratio : 0f, false);

        // Mana: vừa thiếu mana khi dùng kỹ năng thì nền nháy đỏ 0.6 giây (như bản cũ)
        SetRatio(manaBar, mana != null ? mana.Ratio : 0f, false);
        bool fail = mana != null && Time.time - mana.LastFailTime < 0.6f && Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;
        manaBar.bg.color = fail ? new Color(1f, 0.25f, 0.25f) : Color.white;

        // Posture: vàng khi còn nhiều, ngả đỏ khi sắp vỡ thế, xám khi đang choáng (đang hồi lại)
        float pr = posture != null ? posture.Ratio : 0f;
        SetRatio(postureBar, pr, postureShrinkToCenter);
        if (posture != null)
            postureBar.fill.color = posture.IsBroken
                ? new Color(0.55f, 0.55f, 0.55f)
                : Color.Lerp(new Color(1f, 0.3f, 0.25f), Color.white, Mathf.Clamp01(pr));
    }

    // Cắt bớt ruột màu theo tỉ lệ 0..1: thu mặt nạ lại từ phải (hoặc từ 2 bên vào giữa)
    static void SetRatio(Bar b, float ratio, bool fromCenter)
    {
        float cut = b.width * (1f - Mathf.Clamp01(ratio));
        // padding: x = trái, y = dưới, z = phải, w = trên
        b.mask.padding = fromCenter ? new Vector4(cut * 0.5f, 0f, cut * 0.5f, 0f) : new Vector4(0f, 0f, cut, 0f);
    }
}
