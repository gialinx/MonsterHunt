using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Màn hình TÚI ĐỒ (gắn lên Player). Mở / đóng bằng I / Back (View). Esc / B cũng đóng được
/// (vì mở túi là một dạng Pause, xem GameManager.OpenBag).
///
/// Bên trái: lưới item (sắp theo loại). Bên phải: thông tin item đang chọn + 4 ô thanh item nhanh.
///   Chọn item:    mũi tên / WASD / D-pad, hoặc bấm chuột
///   Chọn ô nhanh: phím 1-4 / LB RB, hoặc bấm thẳng vào ô
///   Gán vào ô:    Enter / A  (hoặc bấm chuột vào ô)
///   Bỏ khỏi ô:    Delete / X
///   Nút USE = dùng, DROP = thả xuống đất, SELECT = đưa item vào ô thanh nhanh đang chọn
///
/// Vẽ bằng ẢNH người dùng vẽ (Assets/UI, 10/12) bằng OnGUI (giống màn Load của MainMenu):
///   lớp 1: Inventory_Table_2_img = nền xám sau bảng (hiện qua 3 lỗ trong suốt của bảng)
///   lớp 2: lưới ô item, CUỘN ĐƯỢC (bị cắt trong lỗ bên trái)
///   lớp 3: Inventory_Table_1_img = khung bảng (che phần lưới trôi ra ngoài lỗ)
///   lớp 4: thông tin item, 4 ô nhanh, nút, con trượt.
/// Mọi tọa độ tính theo pixel của ảnh bảng 1448 x 1086 rồi nhân tỉ lệ màn hình.
/// Chưa gán ảnh bảng thì vẽ kiểu cũ (DrawPlain).
/// </summary>
[RequireComponent(typeof(Inventory))]
public class InventoryScreen : MonoBehaviour
{
    const int Cols = 5;
    const int GridCells = 25;   // 5 x 5 ô hiển thị (bản vẽ cũ)
    const int VisibleRows = 6;  // bản ảnh: lỗ lưới vừa 6 hàng, nhiều hơn thì cuộn

    [Header("Ảnh túi đồ (Assets/UI) - để trống ảnh bảng thì vẽ kiểu cũ")]
    public Texture2D tableFrame;    // Inventory_Table_1_img: khung bảng có 3 lỗ trong suốt
    public Texture2D tableBack;     // Inventory_Table_2_img: nền xám đặt sau bảng
    public Texture2D itemBox;       // Inventory_Item_Box_Border_img: khung 1 ô item
    public Texture2D selectFrame;   // Thin_Square_Button_img: khung ô đang chọn
    public Texture2D sliderThumb;   // Inventory_Slider_img: con trượt thanh cuộn
    public Texture2D useButton;     // Use_Button_img
    public Texture2D dropButton;    // Drop_Button_img
    public Texture2D selectButton;  // Select_Button_2_img
    [Tooltip("Xoay ảnh con trượt 90 độ cho nằm dọc theo rãnh (tắt = nằm ngang vắt qua rãnh)")]
    public bool sliderVertical = true;
    [Tooltip("Bề ngang con trượt, tính theo pixel ảnh bảng (rãnh rộng khoảng 19)")]
    public float sliderWidth = 36f;
    [Tooltip("Khung ô đang chọn to hơn ô thường bao nhiêu lần")]
    public float selectFrameScale = 1.14f;

    // ---- Tọa độ trên ảnh Inventory_Table_1_img (1448 x 1086), đo bằng code ----
    const float TableW = 1448f, TableH = 1086f;
    const float FrameCX = 724f, FrameCY = 542f;        // tâm phần khung nhìn thấy
    const float FrameVisW = 1376f, FrameVisH = 916f;   // khung thật sự chiếm (bỏ viền trong suốt)
    static readonly Rect GridHole = new Rect(155, 221, 549, 645);    // lỗ lưới item
    static readonly Rect InfoHole = new Rect(765, 221, 550, 289);    // lỗ mô tả item
    static readonly Rect QuickHole = new Rect(765, 738, 550, 140);   // lỗ 4 ô nhanh
    static readonly Rect Track = new Rect(723, 266, 19, 558);        // rãnh cuộn giữa 2 mũi tên
    static readonly Rect ArrowUp = new Rect(712, 210, 40, 56);
    static readonly Rect ArrowDown = new Rect(712, 822, 40, 56);
    static readonly Rect UseRect = new Rect(789, 534, 160, 68);
    static readonly Rect DropRect = new Rect(973, 534, 160, 68);
    static readonly Rect SelectRect = new Rect(785, 662, 216, 72);
    static readonly Rect MessageRect = new Rect(1018, 662, 290, 74);
    // Thin_Square_Button_img 379 x 345: phần có hình x 40..331, y 11..310; lỗ giữa (giống ItemHUD.ThinHole)
    static readonly Rect SelVisible = new Rect(40, 11, 291, 299);
    static readonly Rect SelHole = new Rect(84, 54, 202, 214);
    const float BoxSize = 98f;     // ô item trong lưới
    const float QuickBox = 114f;   // ô nhanh
    static float CellW => GridHole.width / Cols;
    static float CellH => GridHole.height / VisibleRows;

    float k, x0, y0;           // tỉ lệ + góc trên trái ảnh bảng trên màn hình (tính lại mỗi lần vẽ)
    float scroll;              // độ cuộn đích (pixel ảnh bảng)
    float scrollShown;         // độ cuộn đang hiện (trượt mượt tới 'scroll')
    bool followCursor;         // con trỏ vừa đổi bằng phím -> cuộn cho nó hiện ra
    bool dragging;             // đang kéo con trượt

    Inventory inventory;
    PlayerCombat combat;
    ItemUser itemUser;

    readonly List<Inventory.Stack> view = new List<Inventory.Stack>();   // item hiện trong lưới (đã sắp)
    int cursor;        // item đang chọn trong view
    int targetSlot;    // ô thanh nhanh đang chọn để gán
    string message;
    float messageUntil;

    void Awake()
    {
        inventory = GetComponent<Inventory>();
        combat = GetComponent<PlayerCombat>();
        itemUser = GetComponent<ItemUser>();
    }

    void Update()
    {
        if (!PlayerIdentity.IsLocalObject(this)) return;   // túi đồ chỉ mở cho người chơi máy mình
        if (GameInput.BagPressed)
        {
            if (GameManager.BagOpen) GameManager.Instance.Resume();
            else if (CanOpen())
            {
                Rebuild();
                targetSlot = inventory.SelectedQuick;
                message = null;
                followCursor = true;
                dragging = false;
                GameManager.Instance.OpenBag();
            }
            return;
        }
        if (!GameManager.BagOpen) return;

        // Di chuyển con trỏ trong lưới
        var nav = GameInput.MenuNavPressed;
        if (view.Count > 0 && (nav.x != 0 || nav.y != 0))
        {
            cursor = Mathf.Clamp(cursor + nav.x - nav.y * Cols, 0, view.Count - 1);
            followCursor = true;
        }
        UpdateScroll();

        int slot = GameInput.BagQuickSlotPressed;
        if (slot >= 0) targetSlot = slot;
        int cycle = GameInput.BagSlotCycle;
        if (cycle != 0) targetSlot = (targetSlot + cycle + Inventory.QuickSlots) % Inventory.QuickSlots;

        if (GameInput.ConfirmPressed) Assign(targetSlot);
        if (GameInput.UseItemPressed) UseSelected();
        if (GameInput.BagDropPressed) DropSelected();
        if (GameInput.BagClearPressed)
        {
            inventory.ClearQuick(targetSlot);
            Say("Đã bỏ ô " + (targetSlot + 1));
        }
    }

    bool CanOpen()
    {
        if (GameManager.Instance == null || GameManager.Instance.State != GameState.Playing) return false;
        var st = combat.State;
        return st != PlayerCombat.CombatState.Dead && st != PlayerCombat.CombatState.Resting;
    }

    // Sắp item theo loại rồi theo tên
    void Rebuild()
    {
        view.Clear();
        view.AddRange(inventory.Items);
        view.Sort((a, b) =>
        {
            int c = a.item.category.CompareTo(b.item.category);
            return c != 0 ? c : string.Compare(a.item.displayName, b.item.displayName, System.StringComparison.Ordinal);
        });
        cursor = Mathf.Clamp(cursor, 0, Mathf.Max(0, view.Count - 1));
    }

    void Assign(int slot)
    {
        if (view.Count == 0) return;
        var item = view[cursor].item;
        if (!item.IsUsable) { Say(item.displayName + " không dùng được nên không đặt lên thanh nhanh"); return; }
        inventory.AssignQuick(slot, item);
        Say(item.displayName + "  →  ô " + (slot + 1));
    }

    // Dùng item đang chọn ngay từ túi: được thì đóng túi lại để nhân vật làm động tác, không thì báo lý do
    void UseSelected()
    {
        if (view.Count == 0 || itemUser == null) return;
        string why = itemUser.UseFromBag(view[cursor].item);
        if (why != null) { Say(why); return; }
        GameManager.Instance.Resume();
    }

    // Thả 1 cái item đang chọn xuống đất trước mặt (nhặt lại được bằng G / RT). Túi vẫn mở để thả tiếp.
    void DropSelected()
    {
        if (view.Count == 0) return;
        var item = view[cursor].item;
        // Bình nạp lại khi nghỉ tượng Phật: thả ra rồi nghỉ sẽ nạp thêm -> nhân đôi đồ, nên không cho thả
        if (item.restockOnRest) { Say("Không thả " + item.displayName + " được (nạp lại ở tượng Phật)"); return; }
        if (!inventory.Remove(item, 1)) return;
        ItemPickup.Drop(item, transform);
        Say("Đã thả " + item.displayName + " xuống đất");
        Rebuild();   // hết sạch thì item biến khỏi lưới
    }

    void Say(string text) { message = text; messageUntil = Time.unscaledTime + 2.5f; }

    static string CategoryName(ItemCategory c)
    {
        switch (c)
        {
            case ItemCategory.Healing: return "Hồi phục";
            case ItemCategory.Consumable: return "Tiêu hao";
            case ItemCategory.Material: return "Nguyên liệu";
            default: return "Vật phẩm chính";
        }
    }

    // ===================== VẼ =====================

    static Texture2D White => Texture2D.whiteTexture;

    static void Box(Rect r, Color c)
    {
        var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, White); GUI.color = old;
    }

    static void Frame(Rect r, Color c, float t)
    {
        Box(new Rect(r.x, r.y, r.width, t), c);
        Box(new Rect(r.x, r.yMax - t, r.width, t), c);
        Box(new Rect(r.x, r.y, t, r.height), c);
        Box(new Rect(r.xMax - t, r.y, t, r.height), c);
    }

    static void Text(Rect r, string text, int size, Color color, TextAnchor anchor = TextAnchor.UpperLeft, bool bold = false, bool wrap = false)
    {
        var st = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = anchor, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, wordWrap = wrap };
        st.normal.textColor = color;
        GUI.Label(r, text, st);
    }

    // ===================== CUỘN LƯỚI =====================

    // Cuộn tối đa (pixel ảnh bảng): luôn có ít nhất 6 hàng ô (ô trống vẫn vẽ khung như bản thiết kế)
    float MaxScroll()
    {
        int rows = Mathf.Max(VisibleRows, Mathf.CeilToInt(view.Count / (float)Cols));
        return Mathf.Max(0f, rows * CellH - GridHole.height);
    }

    void SetScroll(float v)
    {
        scroll = Mathf.Clamp(v, 0f, MaxScroll());
        followCursor = false;
    }

    void UpdateScroll()
    {
        // Con trỏ đổi bằng phím / tay cầm: cuộn vừa đủ để hàng của nó hiện trọn
        if (followCursor && view.Count > 0)
        {
            float top = (cursor / Cols) * CellH, bottom = top + CellH;
            if (top < scroll) scroll = top;
            else if (bottom > scroll + GridHole.height) scroll = bottom - GridHole.height;
        }
        followCursor = false;
        scroll = Mathf.Clamp(scroll, 0f, MaxScroll());
        // Túi mở = Pause (timeScale 0) nên dùng giờ thật
        scrollShown = dragging ? scroll : Mathf.Lerp(scrollShown, scroll, 1f - Mathf.Exp(-16f * Time.unscaledDeltaTime));
    }

    // Kéo con trượt tới độ cao y (tọa độ màn hình)
    void DragTo(float screenY)
    {
        float len = SliderLength();
        float ty = (screenY - y0) / k;
        float t = Mathf.Clamp01((ty - Track.y - len * 0.5f) / Mathf.Max(1f, Track.height - len));
        scroll = scrollShown = t * MaxScroll();
        followCursor = false;
    }

    // Chiều dài con trượt theo dọc rãnh (pixel ảnh bảng), giữ đúng tỉ lệ ảnh
    float SliderLength()
    {
        if (sliderThumb == null) return sliderWidth;
        float aspect = sliderThumb.width / (float)sliderThumb.height;   // ảnh nằm ngang 659 x 377
        return sliderVertical ? sliderWidth * aspect : sliderWidth / aspect;
    }

    // ===================== VẼ BẰNG ẢNH =====================

    void OnGUI()
    {
        if (!GameManager.BagOpen || inventory == null || !PlayerIdentity.IsLocalObject(this)) return;
        GUI.depth = -100;   // vẽ đè lên HUD khác
        if (tableFrame == null || tableBack == null || itemBox == null) { DrawPlain(); return; }
        DrawImages();
    }

    // Đổi hình chữ nhật theo pixel ảnh bảng -> tọa độ màn hình
    Rect R(Rect t) { return new Rect(x0 + t.x * k, y0 + t.y * k, t.width * k, t.height * k); }
    Rect R(float x, float y, float w, float h) { return R(new Rect(x, y, w, h)); }
    int F(float size) { return Mathf.Max(8, Mathf.RoundToInt(size * k)); }   // cỡ chữ theo tỉ lệ

    void DrawImages()
    {
        // Khung chiếm 86% chiều cao màn hình (màn hẹp thì 94% chiều ngang), nằm giữa màn hình
        k = Mathf.Min(Screen.height * 0.86f / FrameVisH, Screen.width * 0.94f / FrameVisW);
        x0 = Screen.width * 0.5f - FrameCX * k;
        y0 = Screen.height * 0.5f - FrameCY * k;

        Color gold = new Color(0.93f, 0.76f, 0.38f);
        Color dim = new Color(1f, 1f, 1f, 0.6f);
        var full = R(0, 0, TableW, TableH);

        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.6f));
        GUI.DrawTexture(full, tableBack);

        // ----- Chuột: lăn để cuộn, kéo con trượt -----
        var e = Event.current;
        Rect gridS = R(GridHole);
        Rect trackS = R(Track.x - 10f, Track.y, Track.width + 20f, Track.height);
        if (e.type == EventType.ScrollWheel && (gridS.Contains(e.mousePosition) || trackS.Contains(e.mousePosition)))
        {
            SetScroll(scroll + Mathf.Sign(e.delta.y) * CellH * 0.5f);
            e.Use();
        }
        else if (e.type == EventType.MouseDown && e.button == 0 && trackS.Contains(e.mousePosition))
        {
            dragging = true; DragTo(e.mousePosition.y); e.Use();
        }
        else if (e.type == EventType.MouseDrag && dragging)
        {
            DragTo(e.mousePosition.y); e.Use();
        }
        if (e.rawType == EventType.MouseUp) dragging = false;

        // ----- Lưới item (cắt trong lỗ trái, cuộn được) -----
        GUI.BeginGroup(gridS);
        int firstRow = Mathf.FloorToInt(scrollShown / CellH);
        int lastRow = Mathf.CeilToInt((scrollShown + GridHole.height) / CellH);
        for (int row = firstRow; row < lastRow; row++)
            for (int col = 0; col < Cols; col++)
            {
                int i = row * Cols + col;
                float cx = col * CellW + (CellW - BoxSize) * 0.5f;
                float cy = row * CellH - scrollShown + (CellH - BoxSize) * 0.5f;
                var r = new Rect(cx * k, cy * k, BoxSize * k, BoxSize * k);   // tọa độ trong group (gốc = góc lỗ)
                bool filled = i < view.Count;
                var st = filled ? view[i] : default(Inventory.Stack);
                DrawSlot(r, filled ? st.item : null, filled ? st.count : 0, filled && i == cursor);
                if (!filled) continue;

                // Huy hiệu số ô nếu item đang nằm trên thanh nhanh
                for (int q = 0; q < Inventory.QuickSlots; q++)
                    if (inventory.Quick[q] == st.item)
                        Shadowed(new Rect(r.x + 9 * k, r.y + 5 * k, 40 * k, 30 * k), (q + 1).ToString(), F(22), gold, TextAnchor.UpperLeft);

                if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { cursor = i; followCursor = true; }
            }
        GUI.EndGroup();

        // ----- Khung bảng đè lên trên (che phần lưới trôi ra ngoài lỗ) -----
        GUI.DrawTexture(full, tableFrame);

        // ----- Thanh cuộn: 2 mũi tên + con trượt -----
        if (GUI.Button(R(ArrowUp), GUIContent.none, GUIStyle.none)) SetScroll(scroll - CellH);
        if (GUI.Button(R(ArrowDown), GUIContent.none, GUIStyle.none)) SetScroll(scroll + CellH);
        DrawSlider();

        // ----- Thông tin item đang chọn -----
        ItemData cur = view.Count > 0 ? view[cursor].item : null;
        if (cur != null)
        {
            var st = view[cursor];
            var iconBox = R(InfoHole.x + 22, InfoHole.y + 22, 128, 128);
            GUI.DrawTexture(iconBox, itemBox);
            DrawIcon(iconBox, cur, 0.16f, 1f);
            float tx = InfoHole.x + 172f, tw = InfoHole.xMax - 20f - tx;
            Text(R(tx, InfoHole.y + 18, tw, 46), cur.displayName, F(34), new Color(1f, 0.9f, 0.7f), TextAnchor.UpperLeft, true);
            Text(R(tx, InfoHole.y + 66, tw, 32), CategoryName(cur.category), F(24), gold);
            Text(R(tx, InfoHole.y + 98, tw, 32), "Đang có: " + st.count + " / " + cur.maxStack, F(23), dim);
            if (cur.restockOnRest)
                Text(R(tx, InfoHole.y + 128, tw, 30), "Nạp lại khi nghỉ ở tượng Phật", F(20), dim);
            Text(R(InfoHole.x + 24, InfoHole.y + 164, InfoHole.width - 48, InfoHole.height - 176), cur.description,
                 F(23), new Color(1f, 1f, 1f, 0.85f), TextAnchor.UpperLeft, false, true);
        }
        else
        {
            Text(R(InfoHole.x + 24, InfoHole.y + 22, InfoHole.width - 48, 50), "Túi đồ trống", F(28), dim);
        }

        // ----- Nút USE / DROP / SELECT (mờ đi khi item đang chọn không dùng được, bấm vẫn báo lý do) -----
        bool canUse = cur != null && cur.IsUsable;
        bool canDrop = cur != null && !cur.restockOnRest;
        if (ImgButton(R(UseRect), useButton, "DÙNG", canUse)) { UseSelected(); GUIUtility.ExitGUI(); }
        if (ImgButton(R(DropRect), dropButton, "THẢ", canDrop)) { DropSelected(); GUIUtility.ExitGUI(); }
        if (ImgButton(R(SelectRect), selectButton, "CHỌN", canUse)) Assign(targetSlot);

        // ----- 4 ô thanh nhanh: bấm vào ô = chọn ô đó, rồi SELECT để đưa item vào -----
        float qgap = (QuickHole.width - Inventory.QuickSlots * QuickBox) / (Inventory.QuickSlots + 1);
        for (int i = 0; i < Inventory.QuickSlots; i++)
        {
            var r = R(QuickHole.x + qgap + i * (QuickBox + qgap), QuickHole.y + (QuickHole.height - QuickBox) * 0.5f, QuickBox, QuickBox);
            var qi = inventory.Quick[i];
            DrawSlot(r, qi, qi != null ? inventory.Count(qi) : 0, i == targetSlot);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) targetSlot = i;
        }

        // ----- Thông báo + gợi ý phím (dưới khung) -----
        if (Time.unscaledTime < messageUntil && !string.IsNullOrEmpty(message))
            Text(R(MessageRect), message, F(22), gold, TextAnchor.MiddleLeft, true, true);

        string hint = GameInput.UsingGamepad
            ? "D-pad: chọn item    LB / RB: chọn ô nhanh    A: SELECT    Y: USE    RT: DROP    X: bỏ khỏi ô    B / View: đóng"
            : "Mũi tên / chuột: chọn    Lăn chuột: cuộn    1-4: chọn ô nhanh    Enter: SELECT    Q: USE    X: DROP    Delete: bỏ khỏi ô    I / Esc: đóng";
        Shadowed(R(36, 1006, FrameVisW, 40), hint, F(20), dim, TextAnchor.MiddleCenter);
    }

    // 1 ô item: khung thường, hoặc khung "đang chọn" (Thin_Square_Button) to hơn một chút; rồi icon + số lượng
    void DrawSlot(Rect r, ItemData item, int count, bool selected)
    {
        if (selected && selectFrame != null)
        {
            // Phần có hình của khung chọn rộng 'selectFrameScale' lần ô, đặt cùng tâm
            float vw = r.width * selectFrameScale, vh = r.height * selectFrameScale;
            float sx = vw / SelVisible.width, sy = vh / SelVisible.height;
            var fr = new Rect(r.center.x - vw * 0.5f - SelVisible.x * sx, r.center.y - vh * 0.5f - SelVisible.y * sy,
                              selectFrame.width * sx, selectFrame.height * sy);
            GUI.DrawTexture(fr, selectFrame);
            if (item != null)
            {
                var hole = new Rect(fr.x + SelHole.x * sx, fr.y + SelHole.y * sy, SelHole.width * sx, SelHole.height * sy);
                DrawIcon(hole, item, 0.08f, count > 0 ? 1f : 0.3f);
            }
        }
        else
        {
            if (selected) { GUI.DrawTexture(r, itemBox); Frame(r, new Color(1f, 0.85f, 0.4f), 3f); }   // thiếu ảnh khung chọn
            else GUI.DrawTexture(r, itemBox);
            if (item != null) DrawIcon(r, item, 0.16f, count > 0 ? 1f : 0.3f);
        }
        if (item != null)
            Shadowed(new Rect(r.x, r.y, r.width - 10 * k, r.height - 6 * k), count.ToString(), F(24),
                     count > 0 ? Color.white : new Color(1f, 0.4f, 0.4f), TextAnchor.LowerRight);
    }

    static void DrawIcon(Rect r, ItemData item, float inset, float alpha)
    {
        if (item == null || item.icon == null) return;
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(new Rect(r.x + r.width * inset, r.y + r.height * inset, r.width * (1f - 2f * inset), r.height * (1f - 2f * inset)),
                        item.icon.texture, ScaleMode.ScaleToFit);
        GUI.color = old;
    }

    // Con trượt: đặt theo tỉ lệ cuộn trong rãnh; không cần cuộn thì nằm trên cùng (KHÔNG làm mờ: ảnh tối trên rãnh tối sẽ tàng hình)
    void DrawSlider()
    {
        if (sliderThumb == null) return;
        float max = MaxScroll();
        float t = max > 0f ? scrollShown / max : 0f;
        float len = SliderLength();
        float cy = Track.y + len * 0.5f + (Track.height - len) * t;
        var c = new Vector2(x0 + Track.center.x * k, y0 + cy * k);
        if (sliderVertical)
        {
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(90f, c);
            GUI.DrawTexture(new Rect(c.x - len * k * 0.5f, c.y - sliderWidth * k * 0.5f, len * k, sliderWidth * k), sliderThumb);
            GUI.matrix = m;
        }
        else
            GUI.DrawTexture(new Rect(c.x - sliderWidth * k * 0.5f, c.y - len * k * 0.5f, sliderWidth * k, len * k), sliderThumb);
    }

    // Nút bằng ảnh: rê chuột thì phóng to 6% (giống MainMenu), 'enabled' = false thì mờ đi (vẫn bấm được để nghe lý do)
    static bool ImgButton(Rect r, Texture2D tex, string fallback, bool enabled)
    {
        if (tex == null) return GUI.Button(r, fallback);
        Rect d = r;
        if (r.Contains(Event.current.mousePosition))
        {
            const float g = 0.06f;
            d = new Rect(r.x - r.width * g * 0.5f, r.y - r.height * g * 0.5f, r.width * (1f + g), r.height * (1f + g));
        }
        var old = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, enabled ? 1f : 0.4f);
        GUI.DrawTexture(d, tex, ScaleMode.ScaleToFit);
        GUI.color = old;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);
    }

    // Chữ có bóng đen (đọc được trên nền ảnh)
    static void Shadowed(Rect r, string text, int size, Color color, TextAnchor anchor)
    {
        float o = Mathf.Max(1f, size / 14f);
        Text(new Rect(r.x + o, r.y + o, r.width, r.height), text, size, new Color(0f, 0f, 0f, 0.85f * color.a), anchor, true);
        Text(r, text, size, color, anchor, true);
    }

    // Bản vẽ cũ (khung xám), dùng khi chưa gán ảnh túi đồ
    void DrawPlain()
    {

        float s = Screen.height / 1080f;
        Color gold = new Color(1f, 0.85f, 0.4f);
        Color dim = new Color(1f, 1f, 1f, 0.6f);

        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.65f));
        float pw = 1180f * s, ph = 700f * s;
        var panel = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
        Box(panel, new Color(0.07f, 0.07f, 0.09f, 0.96f));
        Frame(panel, new Color(0.45f, 0.38f, 0.22f), 2f * s);
        Text(new Rect(panel.x + 30 * s, panel.y + 18 * s, 400 * s, 50 * s), "TÚI ĐỒ", Mathf.RoundToInt(36 * s), gold, TextAnchor.UpperLeft, true);

        // ----- Lưới item -----
        float cell = 100f * s, gap = 12f * s;
        float gx = panel.x + 30 * s, gy = panel.y + 90 * s;
        for (int i = 0; i < GridCells; i++)
        {
            var r = new Rect(gx + (i % Cols) * (cell + gap), gy + (i / Cols) * (cell + gap), cell, cell);
            bool filled = i < view.Count;
            bool selected = filled && i == cursor;
            Box(r, filled ? new Color(0.13f, 0.13f, 0.16f, 1f) : new Color(0.1f, 0.1f, 0.12f, 0.7f));
            if (selected) Frame(r, gold, 3f * s); else Frame(r, new Color(1f, 1f, 1f, 0.08f), 1f * s);
            if (!filled) continue;

            var st = view[i];
            var old = GUI.color;
            GUI.color = st.count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
            if (st.item.icon != null) GUI.DrawTexture(new Rect(r.x + 8 * s, r.y + 8 * s, r.width - 16 * s, r.height - 16 * s), st.item.icon.texture, ScaleMode.ScaleToFit);
            GUI.color = old;
            Text(new Rect(r.x, r.y, r.width - 6 * s, r.height - 2 * s), st.count.ToString(), Mathf.RoundToInt(22 * s),
                 st.count > 0 ? Color.white : new Color(1f, 0.4f, 0.4f), TextAnchor.LowerRight, true);

            // Huy hiệu số ô nếu item đang nằm trên thanh nhanh
            for (int q = 0; q < Inventory.QuickSlots; q++)
                if (inventory.Quick[q] == st.item)
                    Text(new Rect(r.x + 5 * s, r.y + 2 * s, 30 * s, 26 * s), (q + 1).ToString(), Mathf.RoundToInt(20 * s), gold, TextAnchor.UpperLeft, true);

            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) cursor = i;   // bấm chuột để chọn
        }

        // ----- Thông tin item đang chọn -----
        float rx = gx + Cols * (cell + gap) + 20 * s;
        float rw = panel.xMax - rx - 30 * s;
        if (view.Count > 0)
        {
            var st = view[cursor];
            var it = st.item;
            var iconRect = new Rect(rx, gy, 140 * s, 140 * s);
            Box(iconRect, new Color(0.13f, 0.13f, 0.16f, 1f));
            if (it.icon != null) GUI.DrawTexture(new Rect(iconRect.x + 10 * s, iconRect.y + 10 * s, iconRect.width - 20 * s, iconRect.height - 20 * s), it.icon.texture, ScaleMode.ScaleToFit);
            Text(new Rect(rx + 156 * s, gy, rw - 156 * s, 40 * s), it.displayName, Mathf.RoundToInt(30 * s), Color.white, TextAnchor.UpperLeft, true);
            Text(new Rect(rx + 156 * s, gy + 46 * s, rw - 156 * s, 30 * s), CategoryName(it.category), Mathf.RoundToInt(20 * s), gold);
            Text(new Rect(rx + 156 * s, gy + 78 * s, rw - 156 * s, 30 * s), "Đang có: " + st.count + " / " + it.maxStack, Mathf.RoundToInt(20 * s), dim);
            if (it.restockOnRest)
                Text(new Rect(rx + 156 * s, gy + 106 * s, rw - 156 * s, 30 * s), "Nạp lại khi nghỉ ở tượng Phật", Mathf.RoundToInt(17 * s), dim);
            Text(new Rect(rx, gy + 156 * s, rw, 120 * s), it.description, Mathf.RoundToInt(20 * s), new Color(1f, 1f, 1f, 0.85f), TextAnchor.UpperLeft, false, true);
            if (it.IsUsable)
            {
                if (GUI.Button(new Rect(rx, gy + 286 * s, 150 * s, 36 * s), "Dùng")) UseSelected();   // phím Q / Y cũng dùng được
            }
            if (GUI.Button(new Rect(rx + 162 * s, gy + 286 * s, 190 * s, 36 * s), "Thả xuống đất")) DropSelected();
        }
        else
        {
            Text(new Rect(rx, gy, rw, 40 * s), "Túi đồ trống", Mathf.RoundToInt(26 * s), dim);
        }

        // ----- 4 ô thanh nhanh -----
        float qy = gy + 340 * s;
        Text(new Rect(rx, qy - 4 * s, rw, 30 * s), "THANH ITEM NHANH", Mathf.RoundToInt(18 * s), dim);
        float qsize = 90f * s;
        for (int i = 0; i < Inventory.QuickSlots; i++)
        {
            var r = new Rect(rx + i * (qsize + gap), qy + 30 * s, qsize, qsize);
            Box(r, new Color(0.13f, 0.13f, 0.16f, 1f));
            if (i == targetSlot) Frame(r, gold, 3f * s); else Frame(r, new Color(1f, 1f, 1f, 0.15f), 1f * s);
            var qi = inventory.Quick[i];
            if (qi != null)
            {
                int count = inventory.Count(qi);
                var old = GUI.color;
                GUI.color = count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.3f);
                if (qi.icon != null) GUI.DrawTexture(new Rect(r.x + 6 * s, r.y + 6 * s, r.width - 12 * s, r.height - 12 * s), qi.icon.texture, ScaleMode.ScaleToFit);
                GUI.color = old;
                Text(new Rect(r.x, r.y, r.width - 5 * s, r.height - 2 * s), count.ToString(), Mathf.RoundToInt(20 * s), Color.white, TextAnchor.LowerRight, true);
            }
            Text(new Rect(r.x + 4 * s, r.y + 1 * s, 30 * s, 24 * s), (i + 1).ToString(), Mathf.RoundToInt(16 * s), dim);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { targetSlot = i; Assign(i); }   // bấm vào ô = gán item đang chọn vào ô đó
        }

        // ----- Thông báo + gợi ý phím -----
        if (Time.unscaledTime < messageUntil && !string.IsNullOrEmpty(message))
            Text(new Rect(rx, qy + 130 * s, rw, 30 * s), message, Mathf.RoundToInt(20 * s), gold, TextAnchor.UpperLeft, true);

        string hint = GameInput.UsingGamepad
            ? "D-pad: chọn    A: gán vào ô    LB / RB: đổi ô    X: bỏ khỏi ô    RT: thả xuống đất    B / View: đóng"
            : "Mũi tên / chuột: chọn    1-4: chọn ô    Enter: gán    Delete: bỏ khỏi ô    X: thả xuống đất    I / Esc: đóng";
        Text(new Rect(panel.x + 30 * s, panel.yMax - 46 * s, pw - 60 * s, 30 * s), hint, Mathf.RoundToInt(18 * s), dim);
    }
}
