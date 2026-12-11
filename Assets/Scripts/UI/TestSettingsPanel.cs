using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Bảng cài đặt test trong Pause → Options. Gắn lên OptionsPanel.
/// Bảng TỰ TẠO các dòng (ô tick / thanh trượt) từ danh sách TestSettings.Entries khi mở lần đầu,
/// nên không cần dựng tay từng nút trong Unity.
/// Đổi gì có tác dụng ngay; đóng bảng thì tự lưu ra file.
/// Tay cầm: lên/xuống chọn dòng, trái/phải kéo thanh trượt, A = tick.
/// </summary>
public class TestSettingsPanel : MonoBehaviour
{
    [Tooltip("Dòng chữ cũ 'Sắp có...' trong panel. Bảng sẽ nằm đúng chỗ của nó (và ẩn nó đi).")]
    public Text body;
    [Tooltip("Nút Back ở dưới panel (để tay cầm đi xuống được tới nút này).")]
    public Button backButton;
    [Tooltip("Kích thước panel khi có bảng (panel gốc hơi nhỏ).")]
    public Vector2 panelSize = new Vector2(1500f, 900f);
    [Tooltip("Ẩn mấy thứ này khi bảng mở (vd chữ PAUSED to ở trên, bị panel lớn che mất một nửa).")]
    public GameObject[] hideWhileOpen;

    [Header("Màu")]
    public Color textColor = new Color(0.92f, 0.88f, 0.80f);
    public Color headerColor = new Color(0.85f, 0.65f, 0.30f);
    public Color changedColor = new Color(1f, 0.80f, 0.35f);
    public Color boxColor = new Color(1f, 1f, 1f, 0.12f);
    public Color selectedColor = new Color(0.85f, 0.65f, 0.30f, 1f);

    const float RowHeight = 46f;

    // Mỗi dòng: cài đặt + control + chữ hiện giá trị, để làm mới khi Reset
    class Row
    {
        public TestSettings.Entry entry;
        public Toggle toggle;
        public Slider slider;
        public Text valueText;
        public Text label;
        public Button defaultButton;
        public Text defaultText;
    }
    readonly List<Row> rows = new List<Row>();
    RectTransform content;
    ScrollRect scroll;
    Font font;
    bool built;
    bool dirty;          // có thay đổi chưa lưu
    bool refreshing;     // đang làm mới control bằng code -> bỏ qua sự kiện onValueChanged

    void OnEnable()
    {
        if (!built) Build();
        SetHidden(true);
        Refresh();
    }

    void OnDisable()
    {
        // Đóng bảng -> lưu file (lưu lúc đóng chứ không lưu mỗi lần kéo thanh trượt)
        if (dirty) TestSettings.Save();
        dirty = false;
        SetHidden(false);
    }

    void SetHidden(bool hidden)
    {
        if (hideWhileOpen == null) return;
        foreach (var go in hideWhileOpen)
            if (go != null) go.SetActive(!hidden);
    }

    void Update()
    {
        // Tay cầm chọn dòng ở dưới khuất -> tự cuộn bảng cho dòng đó hiện ra
        var es = EventSystem.current;
        if (es == null || es.currentSelectedGameObject == null) return;
        var sel = es.currentSelectedGameObject.transform as RectTransform;
        if (sel == null || !sel.IsChildOf(content)) return;
        KeepVisible(sel);
    }

    // ===================== DỰNG BẢNG =====================

    void Build()
    {
        built = true;
        font = body != null ? body.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        ((RectTransform)transform).sizeDelta = panelSize;

        // Khung cuộn nằm đúng chỗ dòng chữ "Sắp có..." cũ
        var area = NewRect("SettingsScroll", transform);
        if (body != null)
        {
            var b = body.rectTransform;
            area.anchorMin = b.anchorMin; area.anchorMax = b.anchorMax;
            area.anchoredPosition = b.anchoredPosition; area.sizeDelta = b.sizeDelta;
            area.pivot = b.pivot;
            // Đứng trước nút Back trong danh sách con -> tay cầm chọn dòng đầu bảng trước, không phải nút Back
            area.SetSiblingIndex(body.transform.GetSiblingIndex());
            body.gameObject.SetActive(false);
        }
        else Stretch(area);
        // Khung trên cùng chỉ cần chừa chỗ cho tiêu đề, dưới chừa chỗ nút Back
        area.offsetMin = new Vector2(60f, 120f);
        area.offsetMax = new Vector2(-60f, -120f);

        area.gameObject.AddComponent<RectMask2D>();   // cắt phần nằm ngoài khung
        area.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.001f);   // để lăn chuột được cả ở chỗ trống
        scroll = area.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        content = NewRect("Content", area);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.childControlHeight = true; layout.childControlWidth = true;
        layout.childForceExpandHeight = false; layout.spacing = 4f;
        layout.padding = new RectOffset(10, 30, 0, 10);
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = content;
        scroll.viewport = area;

        var selectables = new List<Selectable>();
        selectables.Add(MakeResetButton());

        string category = null;
        foreach (var e in TestSettings.Entries)
        {
            if (e.category != category)
            {
                category = e.category;
                MakeHeader(category);
            }
            var row = e.IsBool ? MakeToggleRow(e) : MakeSliderRow(e);
            rows.Add(row);
            selectables.Add(row.toggle != null ? (Selectable)row.toggle : row.slider);
        }

        // Tay cầm: lên/xuống đi lần lượt từng dòng, dòng cuối xuống nút Back
        if (backButton != null) selectables.Add(backButton);
        for (int i = 0; i < selectables.Count; i++)
        {
            var nav = new Navigation { mode = Navigation.Mode.Explicit };
            if (i > 0) nav.selectOnUp = selectables[i - 1];
            if (i < selectables.Count - 1) nav.selectOnDown = selectables[i + 1];
            selectables[i].navigation = nav;
        }

        // Nút "MẶC ĐỊNH TẤT CẢ" cố định ở đáy panel, bên phải nút Back (không bị cuộn mất như nút ở đầu bảng)
        var allBtn = MakeDefaultAllButton();
        if (backButton != null)
        {
            var bn = backButton.navigation; bn.selectOnRight = allBtn; backButton.navigation = bn;
            allBtn.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = backButton, selectOnUp = backButton.navigation.selectOnUp };
        }
    }

    Button MakeDefaultAllButton()
    {
        var rt = NewRect("DefaultAllButton", transform);
        rt.anchorMin = rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-60f, 40f);
        rt.sizeDelta = new Vector2(340f, 56f);
        var img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white;
        var t = NewText(rt, "MẶC ĐỊNH TẤT CẢ", 28, TextAnchor.MiddleCenter, textColor);
        Stretch(t.rectTransform);
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var c = Colors();
        c.normalColor = boxColor;
        btn.colors = c;
        btn.onClick.AddListener(ResetAllRows);
        return btn;
    }

    void ResetAllRows()
    {
        TestSettings.ResetAll();
        dirty = false;
        Refresh();
    }

    void MakeHeader(string title)
    {
        var rt = NewRect("Header", content);
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight + 10f;
        var t = NewText(rt, title, 28, TextAnchor.LowerLeft, headerColor);
        t.fontStyle = FontStyle.Bold;
        Stretch(t.rectTransform);
    }

    Row MakeToggleRow(TestSettings.Entry e)
    {
        var row = new Row { entry = e };
        var rt = MakeRowBase(e, row);

        // Ô vuông + dấu tick bên trong
        var boxRt = NewRect("Toggle", rt);
        boxRt.anchorMin = boxRt.anchorMax = new Vector2(0.52f, 0.5f);
        boxRt.sizeDelta = new Vector2(34f, 34f);
        var box = boxRt.gameObject.AddComponent<Image>();
        box.color = Color.white;
        var checkRt = NewRect("Check", boxRt);
        Stretch(checkRt, 7f);
        var check = checkRt.gameObject.AddComponent<Image>();
        check.color = new Color(0.12f, 0.09f, 0.10f);   // dấu tick tối, nổi trên ô sáng / ô vàng khi đang chọn

        var toggle = boxRt.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = box;
        toggle.graphic = check;
        toggle.toggleTransition = Toggle.ToggleTransition.None;   // hiện / ẩn dấu tick ngay, không mờ dần
        toggle.colors = Colors();
        toggle.onValueChanged.AddListener(on =>
        {
            if (refreshing) return;
            TestSettings.Set(e, on ? 1f : 0f);
            dirty = true;
            UpdateRowText(row);
        });
        row.toggle = toggle;
        return row;
    }

    Row MakeSliderRow(TestSettings.Entry e)
    {
        var row = new Row { entry = e };
        var rt = MakeRowBase(e, row);

        var sRt = NewRect("Slider", rt);
        sRt.anchorMin = new Vector2(0.50f, 0.5f); sRt.anchorMax = new Vector2(0.74f, 0.5f);
        sRt.sizeDelta = new Vector2(0f, 30f);

        // Rãnh trượt
        var bg = NewRect("Background", sRt);
        bg.anchorMin = new Vector2(0, 0.5f); bg.anchorMax = new Vector2(1, 0.5f);
        bg.sizeDelta = new Vector2(0f, 8f);
        bg.gameObject.AddComponent<Image>().color = boxColor;

        // Phần đã kéo (tô màu)
        var fillArea = NewRect("Fill Area", sRt);
        fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f);
        fillArea.sizeDelta = new Vector2(0f, 8f);
        var fill = NewRect("Fill", fillArea);
        fill.sizeDelta = Vector2.zero;
        fill.gameObject.AddComponent<Image>().color = new Color(headerColor.r, headerColor.g, headerColor.b, 0.6f);

        // Nút kéo
        var handleArea = NewRect("Handle Area", sRt);
        Stretch(handleArea);
        handleArea.offsetMin = new Vector2(10f, 0f); handleArea.offsetMax = new Vector2(-10f, 0f);
        var handle = NewRect("Handle", handleArea);
        handle.sizeDelta = new Vector2(20f, 0f);
        var handleImg = handle.gameObject.AddComponent<Image>();
        handleImg.color = Color.white;

        var slider = sRt.gameObject.AddComponent<Slider>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImg;
        slider.colors = Colors();
        slider.direction = Slider.Direction.LeftToRight;
        // Thanh trượt chạy theo "số bước" (số nguyên) để tay cầm bấm trái/phải nhảy đúng 1 bước
        int steps = Mathf.Max(1, Mathf.RoundToInt((e.max - e.min) / e.step));
        slider.minValue = 0; slider.maxValue = steps; slider.wholeNumbers = true;
        slider.onValueChanged.AddListener(s =>
        {
            if (refreshing) return;
            TestSettings.Set(e, Mathf.Min(e.max, e.min + s * e.step));
            dirty = true;
            UpdateRowText(row);
        });
        row.slider = slider;

        row.valueText = NewText(rt, "", 26, TextAnchor.MiddleRight, textColor);
        var vt = row.valueText.rectTransform;
        vt.anchorMin = new Vector2(0.74f, 0f); vt.anchorMax = new Vector2(0.81f, 1f);
        vt.offsetMin = vt.offsetMax = Vector2.zero;
        return row;
    }

    // Phần chung của 1 dòng: nền mờ + tên cài đặt bên trái
    RectTransform MakeRowBase(TestSettings.Entry e, Row row)
    {
        var rt = NewRect(e.Key, content);
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        rt.gameObject.AddComponent<Image>().color = new Color(1f, 1f, 1f, 0.03f);
        row.label = NewText(rt, e.label, 26, TextAnchor.MiddleLeft, textColor);
        var lt = row.label.rectTransform;
        lt.anchorMin = Vector2.zero; lt.anchorMax = new Vector2(0.48f, 1f);
        lt.offsetMin = new Vector2(16f, 0f); lt.offsetMax = Vector2.zero;

        // Nút "Mặc định: ..." cuối dòng: ghi số gốc, bấm vào = trả riêng dòng này về số gốc
        var bRt = NewRect("DefaultButton", rt);
        bRt.anchorMin = new Vector2(0.83f, 0.12f); bRt.anchorMax = new Vector2(1f, 0.88f);
        bRt.offsetMin = bRt.offsetMax = Vector2.zero;
        var img = bRt.gameObject.AddComponent<Image>();
        img.color = Color.white;
        row.defaultText = NewText(bRt, "", 20, TextAnchor.MiddleCenter, textColor);
        Stretch(row.defaultText.rectTransform);
        row.defaultButton = bRt.gameObject.AddComponent<Button>();
        row.defaultButton.targetGraphic = img;
        var c = Colors();
        c.normalColor = boxColor;
        c.disabledColor = new Color(1f, 1f, 1f, 0.04f);
        row.defaultButton.colors = c;
        row.defaultButton.onClick.AddListener(() =>
        {
            TestSettings.ResetOne(e);
            dirty = true;
            Refresh();
        });
        return rt;
    }

    Selectable MakeResetButton()
    {
        var rt = NewRect("ResetButton", content);
        rt.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;
        var img = rt.gameObject.AddComponent<Image>();
        img.color = Color.white;
        var t = NewText(rt, "Mặc định tất cả (trả mọi dòng về số trong Inspector)", 26, TextAnchor.MiddleCenter, textColor);
        Stretch(t.rectTransform);
        var btn = rt.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        var c = Colors();
        c.normalColor = boxColor;
        btn.colors = c;
        btn.onClick.AddListener(ResetAllRows);
        return btn;
    }

    // ===================== LÀM MỚI =====================

    // Đọc lại giá trị hiện tại vào các control (khi mở bảng, sau khi Reset)
    void Refresh()
    {
        refreshing = true;
        foreach (var row in rows)
        {
            var e = row.entry;
            bool hasTarget = TestSettings.HasTarget(e);
            float v = TestSettings.Get(e);
            if (row.toggle != null)
            {
                row.toggle.SetIsOnWithoutNotify(v > 0.5f);
                row.toggle.interactable = hasTarget;
            }
            else
            {
                row.slider.SetValueWithoutNotify(Mathf.Round((v - e.min) / e.step));
                row.slider.interactable = hasTarget;
            }
            UpdateRowText(row);
        }
        refreshing = false;
    }

    void UpdateRowText(Row row)
    {
        var e = row.entry;
        bool changed = TestSettings.IsChanged(e);
        // Đã đổi khác Inspector -> chữ màu vàng + dấu * để dễ nhận ra
        row.label.color = changed ? changedColor : textColor;
        row.label.text = (changed ? "* " : "") + e.label;
        if (row.valueText != null)
        {
            row.valueText.text = Format(e, TestSettings.Get(e));
            row.valueText.color = row.label.color;
        }
        // Chưa đổi thì nút Mặc định mờ đi (bấm cũng không có gì để trả)
        float def = TestSettings.GetDefault(e);
        row.defaultText.text = "Mặc định: " + (e.IsBool ? Format(e, def) : def.ToString("0.##"));   // số gốc ghi đủ, vd 3.76
        row.defaultButton.interactable = changed;
        row.defaultText.color = changed ? textColor : new Color(textColor.r, textColor.g, textColor.b, 0.45f);
    }

    static string Format(TestSettings.Entry e, float v)
    {
        if (e.IsBool) return v > 0.5f ? "Bật" : "Tắt";
        return v.ToString("0.##");   // 3.76 hiện 3.76, 4 hiện 4, 0.5 hiện 0.5
    }

    void KeepVisible(RectTransform item)
    {
        var view = scroll.viewport;
        Vector3[] c = new Vector3[4];
        item.GetWorldCorners(c);
        Vector3 top = view.InverseTransformPoint(c[1]), bottom = view.InverseTransformPoint(c[0]);
        float viewTop = view.rect.yMax, viewBottom = view.rect.yMin;
        float shift = 0f;
        if (top.y > viewTop) shift = top.y - viewTop;
        else if (bottom.y < viewBottom) shift = bottom.y - viewBottom;
        if (shift != 0f) content.anchoredPosition -= new Vector2(0f, shift);
    }

    // ===================== HÀM PHỤ DỰNG UI =====================

    ColorBlock Colors()
    {
        var c = ColorBlock.defaultColorBlock;
        c.normalColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        c.highlightedColor = Color.white;
        c.selectedColor = selectedColor;
        c.pressedColor = selectedColor;
        c.disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.5f);
        c.fadeDuration = 0.05f;
        return c;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    static void Stretch(RectTransform rt, float inset = 0f)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset); rt.offsetMax = new Vector2(-inset, -inset);
    }

    Text NewText(Transform parent, string s, int size, TextAnchor align, Color color)
    {
        var rt = NewRect("Text", parent);
        var t = rt.gameObject.AddComponent<Text>();
        t.font = font; t.fontSize = size; t.alignment = align; t.color = color; t.text = s;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }
}
