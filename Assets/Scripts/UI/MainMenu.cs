using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;   // Thư viện UI của Unity (Button, Image...)

/// <summary>
/// Điều khiển màn hình menu chính.
/// Menu gồm nhiều "panel" (bảng), mỗi lúc chỉ hiện 1 panel:
/// panel chính (các nút), panel Multiplayer, panel Options, panel Info.
/// Màn Load (danh sách ô save) tạm vẽ bằng OnGUI.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [Header("Nút ở panel chính")]
    public Button continueButton;
    public Button newGameButton;
    [Tooltip("Nút mở danh sách ô save. Để trống thì tự tìm nút có tên chứa \"Load\"")]
    public Button loadButton;
    public Button multiplayerButton;
    public Button optionsButton;
    public Button infoButton;
    public Button quitButton;

    [Header("Các panel")]
    public GameObject mainPanel;
    public GameObject multiplayerPanel;
    public GameObject optionsPanel;
    public GameObject infoPanel;

    [Header("Nút quay lại (trong các panel phụ)")]
    // Mảng: danh sách nhiều nút Back, nút nào cũng quay về panel chính
    public Button[] backButtons;

    [Header("Ảnh màn Load (để trống thì vẽ kiểu ô xám cũ)")]
    public Texture2D loadBoard;      // Load_Game_Board_img (bảng nền, đã có chữ LOAD GAME)
    public Texture2D selectButton;   // Select_Button_2_img (chơi ô này)
    public Texture2D deleteButton;   // X_Button_img (xóa ô này)

    [Header("Ảnh màn chọn nhân vật (New Game)")]
    public Texture2D whoAreYouBoard; // Who_Are_You_img (bảng nền, đã có chữ "Who are you?")
    [Tooltip("Thẻ từng lớp nhân vật, ĐÚNG THỨ TỰ CharacterClasses.All (0 = Paladin, 1 = Maze). Thiếu ảnh thì vẽ thẻ chữ.")]
    public Texture2D[] classCards;   // Paradin_Select_img, Maze_Select_img
    public Texture2D backButton;     // Back_Button_img
    [Tooltip("Chiều cao bảng chọn nhân vật (màn hình chuẩn cao 1080). Ảnh gốc theo tỉ lệ = 867, lớn hơn = kéo dãn dọc")]
    public float classBoardHeight = 1000f;

    [Header("Popup xác nhận New Game (không còn dùng: New Game tạo ô save mới, không ghi đè)")]
    public GameObject confirmPopup;
    public Button confirmYesButton;
    public Button confirmNoButton;

    // Danh sách ô save (đọc lại mỗi lần mở màn Load / panel Multiplayer)
    List<SaveSlotInfo> slots = new List<SaveSlotInfo>();

    void Start()
    {
        if (loadButton == null) loadButton = FindLoadButton();

        // Gán việc cần làm khi bấm từng nút.
        // "() => ..." là hàm viết gọn (lambda): "khi bấm thì làm việc này".
        continueButton.onClick.AddListener(() => GameManager.Instance.ContinueGame());
        newGameButton.onClick.AddListener(OnNewGameClicked);
        if (loadButton != null) loadButton.onClick.AddListener(() => OpenLoad(""));
        multiplayerButton.onClick.AddListener(() => ShowPanel(multiplayerPanel));
        optionsButton.onClick.AddListener(() => ShowPanel(optionsPanel));
        infoButton.onClick.AddListener(() => ShowPanel(infoPanel));
        quitButton.onClick.AddListener(() => GameManager.Instance.QuitGame());
        foreach (var b in backButtons)
            b.onClick.AddListener(() => ShowPanel(mainPanel));

        confirmYesButton.onClick.AddListener(() => { confirmPopup.SetActive(false); OnNewGameClicked(); });
        confirmNoButton.onClick.AddListener(() => confirmPopup.SetActive(false));

        confirmPopup.SetActive(false);
        ShowPanel(mainPanel);

        // Vừa bị đẩy về menu (mã phòng sai, chủ phòng thoát...) -> mở panel Multiplayer, hiện lý do
        joinAddress = RoomConnection.JoinAddress;
        if (!string.IsNullOrEmpty(RoomConnection.MenuMessage))
        {
            ShowPanel(multiplayerPanel);
            joinMessage = RoomConnection.MenuMessage;
            RoomConnection.MenuMessage = null;
        }
    }

    // Nút Load người dùng tự thêm trong scene: tìm theo tên nếu chưa kéo vào ô loadButton
    Button FindLoadButton()
    {
        foreach (var b in GetComponentsInChildren<Button>(true))
            if (b.name.ToLower().Contains("load")) return b;
        foreach (var b in FindObjectsByType<Button>(FindObjectsInactive.Include))
            if (b.name.ToLower().Contains("load")) return b;
        Debug.LogWarning("[MainMenu] Không tìm thấy nút Load (đặt tên có chữ \"Load\" hoặc kéo vào ô Load Button)");
        return null;
    }

    // Chưa có ô save nào -> ẩn nút Continue và Load
    void RefreshButtons()
    {
        bool hasProgress = SaveSystem.HasProgress();
        continueButton.gameObject.SetActive(hasProgress);
        if (loadButton != null) loadButton.gameObject.SetActive(hasProgress);
    }

    void Update()
    {
        if (loadOpen) { UpdateLoadInput(); return; }
        if (classOpen) { UpdateClassInput(); return; }

        // B trên tay cầm: đóng popup / quay về panel chính
        if (!GameInput.BackPressed) return;
        if (confirmPopup.activeSelf) confirmPopup.SetActive(false);
        else if (!mainPanel.activeSelf) ShowPanel(mainPanel);
    }

    void OnNewGameClicked()
    {
        // New Game = tạo ô save mới, ô cũ giữ nguyên. Đủ ô thì mở màn Load để xóa bớt, còn ô thì chọn nhân vật trước.
        if (!SaveSystem.SlotsFull) OpenClassSelect();
        else OpenLoad("Đã đủ " + SaveSystem.MaxSlots + " ô save. Xóa bớt một ô để bắt đầu game mới.");
    }

    // Hiện đúng 1 panel, ẩn các panel còn lại (null = ẩn hết, dùng khi mở màn Load)
    void ShowPanel(GameObject panel)
    {
        mainPanel.SetActive(panel == mainPanel);
        multiplayerPanel.SetActive(panel == multiplayerPanel);
        optionsPanel.SetActive(panel == optionsPanel);
        infoPanel.SetActive(panel == infoPanel);
        if (panel == mainPanel) RefreshButtons();
        if (panel == multiplayerPanel) { slots = SaveSystem.ListSlots(); joinChoice = 0; joinMessage = ""; }
    }

    static string SlotText(SaveSlotInfo s)
    {
        string place = !s.hasWorld ? "Chỉ có nhân vật (chơi ở phòng bạn)"
                     : string.IsNullOrEmpty(s.checkpointId) ? "Chưa nghỉ tượng nào"
                     : "Tượng: " + s.checkpointId;
        return "Ô " + s.number + "   ·   " + CharacterClasses.NameOf(s.characterClass) + "   ·   " + place + "   ·   " + s.itemCount + " loại đồ   ·   " + s.lastPlayed.ToString("dd/MM/yyyy HH:mm");
    }

    // ===================== MÀN LOAD (TẠM, OnGUI) =====================
    // Chuột: bấm CHƠI / XÓA. Tay cầm / bàn phím: lên xuống chọn ô, A / Enter chơi, X / Delete xóa (bấm 2 lần), B / Esc quay lại.

    bool loadOpen;
    int loadSelected;
    string pendingDelete;   // ô đang chờ bấm xóa lần 2
    string loadMessage = "";
    int loadOpenedFrame;    // bấm A / Enter mở màn Load thì cùng frame đó không tính là "chơi ô đang chọn"

    void OpenLoad(string message)
    {
        slots = SaveSystem.ListSlots();
        loadSelected = 0;
        pendingDelete = null;
        loadMessage = message;
        loadOpen = true;
        loadOpenedFrame = Time.frameCount;
        ShowPanel(null);
    }

    void CloseLoad()
    {
        loadOpen = false;
        ShowPanel(mainPanel);
    }

    void PlaySlot(SaveSlotInfo s) => GameManager.Instance.LoadSlot(s.id);

    void DeleteSlot(SaveSlotInfo s)
    {
        if (pendingDelete != s.id) { pendingDelete = s.id; return; }   // lần 1: hỏi lại
        SaveSystem.DeleteSlot(s.id);
        pendingDelete = null;
        loadMessage = "Đã xóa ô " + s.number + ".";
        slots = SaveSystem.ListSlots();
        loadSelected = Mathf.Clamp(loadSelected, 0, Mathf.Max(0, slots.Count - 1));
    }

    void UpdateLoadInput()
    {
        if (Time.frameCount == loadOpenedFrame) return;
        if (GameInput.BackPressed || GameInput.PausePressed) { CloseLoad(); return; }
        if (slots.Count == 0) return;
        int dy = GameInput.MenuNavPressed.y;
        if (dy != 0)
        {
            loadSelected = Mathf.Clamp(loadSelected - dy, 0, slots.Count - 1);
            pendingDelete = null;
        }
        if (GameInput.ConfirmPressed) PlaySlot(slots[loadSelected]);
        else if (GameInput.BagClearPressed) DeleteSlot(slots[loadSelected]);
    }

    static readonly Color Gold = new Color(0.86f, 0.66f, 0.2f);       // vàng đồng giống chữ LOAD GAME trên bảng
    static readonly Color SoftText = new Color(0.78f, 0.76f, 0.72f);

    // Dòng trên / dòng dưới của 1 ô save trong màn Load
    static string SlotTitle(SaveSlotInfo s)
    {
        string place = !s.hasWorld ? "Chỉ có nhân vật (chơi ở phòng bạn)"
                     : string.IsNullOrEmpty(s.checkpointId) ? "Chưa nghỉ tượng nào"
                     : "Tượng: " + s.checkpointId;
        return "Ô " + s.number + "   ·   " + CharacterClasses.NameOf(s.characterClass) + "   ·   " + place;
    }
    static string SlotDetail(SaveSlotInfo s) => s.lastPlayed.ToString("dd/MM/yyyy HH:mm") + "   ·   " + s.itemCount + " loại đồ";

    // Nút bằng ảnh: rê chuột vào thì phóng to nhẹ. Không có ảnh thì vẽ nút xám có chữ.
    static bool ImageButton(Rect r, Texture2D tex, string fallback, GUIStyle fallbackStyle, float alpha = 1f)
    {
        if (tex == null) return GUI.Button(r, fallback, fallbackStyle);
        bool hover = r.Contains(Event.current.mousePosition);
        Rect d = r;
        if (hover) { float k = 0.06f; d = new Rect(r.x - r.width * k * 0.5f, r.y - r.height * k * 0.5f, r.width * (1f + k), r.height * (1f + k)); }
        Color old = GUI.color;
        GUI.color = new Color(old.r, old.g, old.b, old.a * alpha);
        GUI.DrawTexture(d, tex, ScaleMode.ScaleToFit);
        GUI.color = old;
        return GUI.Button(r, GUIContent.none, GUIStyle.none);   // nút trong suốt để bắt cú bấm
    }

    static void FillRect(Rect r, Color c)
    {
        Color old = GUI.color;
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = old;
    }

    void DrawLoad()
    {
        // Làm tối nền menu phía sau cho bảng nổi lên
        FillRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));

        // Vẽ theo khung 1920 x 1080 (gốc tọa độ = giữa màn hình) rồi co giãn theo cửa sổ
        float scale = Screen.height / 1080f;
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

        // Bảng nền: 1300 px rộng, cao theo tỉ lệ ảnh
        float bw = 1300f;
        float bh = loadBoard != null ? bw * loadBoard.height / loadBoard.width : 860f;
        var board = new Rect(-bw * 0.5f, -bh * 0.5f, bw, bh);
        if (loadBoard != null) GUI.DrawTexture(board, loadBoard);
        else { GUI.Box(board, "LOAD GAME"); GUI.Box(board, ""); }

        // Vùng chữ bên trong khung (đo trên ảnh bảng: tiêu đề chiếm ~17% trên, viền dưới ~13%)
        float cx = board.x + bw * 0.09f, cw = bw * 0.82f;
        float cy = board.y + bh * 0.175f, ch = bh * 0.675f;

        var line1 = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        line1.normal.textColor = Gold;
        var line2 = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleLeft };
        line2.normal.textColor = SoftText;
        var msg = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
        msg.normal.textColor = new Color(1f, 0.85f, 0.5f);
        var small = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleRight };
        small.normal.textColor = new Color(0.6f, 0.6f, 0.6f);
        var button = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };

        // TẠM (test nhiều cửa sổ): người chơi số mấy, chữ nhỏ góc trên phải vùng chữ
        GUI.Label(new Rect(cx, cy - 36f, cw, 28f), "người chơi " + SaveSystem.TestPlayer, small);

        float rowH = 88f, gap = 8f, y = cy;
        if (slots.Count == 0)
        {
            GUI.Label(new Rect(cx, y, cw, rowH), "Chưa có ô save nào.", msg);
            y += rowH + gap;
        }
        for (int i = 0; i < slots.Count; i++)
        {
            var s = slots[i];
            var row = new Rect(cx, y, cw, rowH);
            bool selected = i == loadSelected;
            bool asking = pendingDelete == s.id;

            // Nền dòng: tối mờ; dòng đang chọn thêm ánh vàng + 2 đường viền trên dưới
            FillRect(row, new Color(0f, 0f, 0f, 0.35f));
            if (selected)
            {
                FillRect(row, new Color(Gold.r, Gold.g, Gold.b, 0.10f));
                FillRect(new Rect(row.x, row.y, row.width, 2f), new Color(Gold.r, Gold.g, Gold.b, 0.8f));
                FillRect(new Rect(row.x, row.yMax - 2f, row.width, 2f), new Color(Gold.r, Gold.g, Gold.b, 0.8f));
            }

            // Nút: X (xóa) sát phải, Select (chơi) bên trái nó. Cao 64, rộng theo tỉ lệ ảnh.
            float bh2 = 64f;
            float xw = deleteButton != null ? bh2 * deleteButton.width / deleteButton.height : 120f;
            float sw = selectButton != null ? bh2 * selectButton.width / selectButton.height : 140f;
            var xRect = new Rect(row.xMax - 16f - xw, y + (rowH - bh2) * 0.5f, xw, bh2);
            var sRect = new Rect(xRect.x - 14f - sw, xRect.y, sw, bh2);

            float textW = sRect.x - row.x - 30f;
            GUI.Label(new Rect(row.x + 20f, y + 8f, textW, 38f), (i == 0 ? "★ " : "") + SlotTitle(s), line1);
            if (asking)
            {
                var warn = new GUIStyle(line2) { fontStyle = FontStyle.Bold };
                warn.normal.textColor = new Color(1f, 0.35f, 0.25f);
                GUI.Label(new Rect(row.x + 20f, y + 46f, textW, 32f), "Bấm xóa lần nữa để XÓA HẲN ô này", warn);
            }
            else GUI.Label(new Rect(row.x + 20f, y + 46f, textW, 32f), SlotDetail(s), line2);

            if (ImageButton(sRect, selectButton, "CHƠI", button)) PlaySlot(s);
            // Đang chờ xác nhận xóa: nút X nhấp nháy
            float xAlpha = asking ? 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)) : 1f;
            if (ImageButton(xRect, deleteButton, asking ? "CHẮC CHƯA?" : "XÓA", button, xAlpha))
            {
                loadSelected = i;
                DeleteSlot(s);
                GUIUtility.ExitGUI();   // danh sách vừa đổi -> dừng vẽ frame này
            }
            y += rowH + gap;
        }

        GUI.Label(new Rect(cx, y, cw, 34f), loadMessage, msg);

        // Quay lại: chữ ở góc dưới trái vùng chữ (tay cầm B, bàn phím Esc)
        var back = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        var backRect = new Rect(cx, cy + ch - 36f, 360f, 36f);
        back.normal.textColor = backRect.Contains(Event.current.mousePosition) ? Gold : SoftText;
        GUI.Label(backRect, "◄  QUAY LẠI   (B / Esc)", back);
        if (GUI.Button(backRect, GUIContent.none, GUIStyle.none)) CloseLoad();

        GUI.matrix = oldMatrix;
    }

    // ===================== MÀN CHỌN NHÂN VẬT KHI NEW GAME (TẠM, OnGUI) =====================
    // Chuột: bấm vào thẻ nhân vật rồi BẮT ĐẦU. Tay cầm / bàn phím: trái phải chọn, A / Enter bắt đầu, B / Esc quay lại.
    bool classOpen;
    int classSelected;
    int classOpenedFrame;   // cùng frame bấm A mở màn này thì không tính là "bắt đầu"

    void OpenClassSelect()
    {
        classSelected = CharacterClasses.IndexOf(CharacterClasses.Default);
        classOpen = true;
        classOpenedFrame = Time.frameCount;
        ShowPanel(null);
    }

    void CloseClassSelect()
    {
        classOpen = false;
        ShowPanel(mainPanel);
    }

    void StartWithClass(int index)
    {
        classOpen = false;
        if (!GameManager.Instance.StartNewGame(CharacterClasses.All[index].id))
            OpenLoad("Đã đủ " + SaveSystem.MaxSlots + " ô save. Xóa bớt một ô để bắt đầu game mới.");
    }

    void UpdateClassInput()
    {
        if (Time.frameCount == classOpenedFrame) return;
        if (GameInput.BackPressed || GameInput.PausePressed) { CloseClassSelect(); return; }
        int n = CharacterClasses.All.Length;
        Vector2Int nav = GameInput.MenuNavPressed;
        int d = nav.x != 0 ? nav.x : -nav.y;   // phải / xuống = sang thẻ kế
        if (d != 0) classSelected = (classSelected + d + n) % n;
        if (GameInput.ConfirmPressed) StartWithClass(classSelected);
    }

    void DrawClassSelect()
    {
        FillRect(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));   // làm tối menu phía sau

        // Vẽ theo khung 1920 x 1080 rồi co giãn theo cửa sổ, gốc ở giữa màn hình
        float scale = Screen.height / 1080f;
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

        var all = CharacterClasses.All;
        var nameStyle = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        var desc = new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        desc.normal.textColor = SoftText;
        var hint = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.MiddleCenter };
        hint.normal.textColor = new Color(0.6f, 0.6f, 0.6f);
        var button = new GUIStyle(GUI.skin.button) { fontSize = 24, fontStyle = FontStyle.Bold };

        // Bảng nền "Who are you?": rộng 1300, cao classBoardHeight (kéo dãn dọc so với ảnh gốc 1536 x 1024)
        float bw = 1300f;
        float bh = classBoardHeight;
        var board = new Rect(-bw * 0.5f, -bh * 0.5f, bw, bh);
        if (whoAreYouBoard != null) GUI.DrawTexture(board, whoAreYouBoard);
        else { GUI.Box(board, "CHỌN NHÂN VẬT"); GUI.Box(board, ""); }
        float cy = board.y + bh * 0.175f, ch = bh * 0.675f;   // vùng bên trong khung (dưới tiêu đề)

        // Thẻ nhân vật: cao theo bảng (bảng 1000 -> thẻ 480), rộng theo tỉ lệ ảnh thẻ (554 x 661), xếp giữa, cách nhau 70
        float cardH = Mathf.Max(300f, ch - 195f), gap = 70f;
        Texture2D anyCard = classCards != null && classCards.Length > 0 ? classCards[0] : null;
        float cardW = anyCard != null ? cardH * anyCard.width / anyCard.height : 335f;
        float rowW = all.Length * cardW + (all.Length - 1) * gap;
        float y = cy + 4f;

        for (int i = 0; i < all.Length; i++)
        {
            var card = new Rect(-rowW * 0.5f + i * (cardW + gap), y, cardW, cardH);
            bool on = i == classSelected;
            bool hover = card.Contains(Event.current.mousePosition);
            Texture2D tex = classCards != null && i < classCards.Length ? classCards[i] : null;

            // Thẻ đang chọn: to hơn 6% + sáng rõ + viền vàng dưới chân; thẻ còn lại: tối đi
            float k = on ? 0.06f : (hover ? 0.03f : 0f);
            var d = new Rect(card.x - card.width * k * 0.5f, card.y - card.height * k * 0.5f, card.width * (1f + k), card.height * (1f + k));
            Color old = GUI.color;
            GUI.color = on ? Color.white : (hover ? new Color(0.8f, 0.8f, 0.8f) : new Color(0.5f, 0.5f, 0.5f));
            if (tex != null) GUI.DrawTexture(d, tex, ScaleMode.ScaleToFit);
            else
            {
                GUI.Box(d, ""); GUI.Box(d, "");
                nameStyle.normal.textColor = on ? Gold : Color.white;
                GUI.Label(new Rect(d.x, d.y + 30f, d.width, 50f), all[i].name, nameStyle);
            }
            GUI.color = old;
            if (on) FillRect(new Rect(d.x + d.width * 0.2f, d.yMax + 8f, d.width * 0.6f, 3f), Gold);

            if (GUI.Button(card, GUIContent.none, GUIStyle.none)) classSelected = i;   // bấm chuột vào thẻ = chọn
        }
        y += cardH + 22f;

        // Mô tả lớp đang chọn
        GUI.Label(new Rect(board.x + bw * 0.1f, y, bw * 0.8f, 44f), all[classSelected].desc, desc);
        y += 50f;

        // Nút Select (bắt đầu) + Back, cao 64, xếp giữa
        float bh2 = 64f;
        float sw = selectButton != null ? bh2 * selectButton.width / selectButton.height : 240f;
        float kw = backButton != null ? bh2 * backButton.width / backButton.height : 240f;
        float bx = -(sw + 40f + kw) * 0.5f;
        if (ImageButton(new Rect(bx, y, sw, bh2), selectButton, "BẮT ĐẦU", button)) StartWithClass(classSelected);
        if (ImageButton(new Rect(bx + sw + 40f, y, kw, bh2), backButton, "QUAY LẠI", button)) CloseClassSelect();

        GUI.Label(new Rect(board.x, cy + ch - 26f, bw, 26f), "Trái / phải: chọn   ·   A / Enter: bắt đầu   ·   B / Esc: quay lại", hint);

        GUI.matrix = oldMatrix;
    }

    // ===== TẠM (co-op): vào phòng bằng IP trong panel Multiplayer, vẽ bằng OnGUI =====
    // Mở phòng = bấm Continue / New Game / Load như thường (chơi một mình cũng là chủ phòng, người khác vào được).
    // Bước 4 sẽ thay bằng giao diện thật: mở phòng / nhập mã phòng.
    string joinAddress = "";
    int joinChoice;          // 0..slots.Count-1 = mang nhân vật của ô đó, slots.Count = nhân vật mới
    int joinClass;           // "Nhân vật mới": lớp nhân vật (số thứ tự trong CharacterClasses.All)
    string joinMessage = "";

    void OnGUI()
    {
        if (loadOpen) { DrawLoad(); return; }
        if (classOpen) { DrawClassSelect(); return; }
        if (mainPanel != null && mainPanel.activeSelf) DrawTestPlayer();
        if (multiplayerPanel == null || !multiplayerPanel.activeSelf) return;

        // Vẽ THEO KHUNG panel (cùng co giãn với giao diện), nằm giữa dòng chữ giữa panel và nút BACK ở đáy,
        // để không đè lên nút BACK khi cửa sổ game nhỏ.
        var rt = (RectTransform)multiplayerPanel.transform;
        var canvas = multiplayerPanel.GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);   // 0 = góc dưới trái, 2 = góc trên phải
        Vector2 lo = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        Vector2 hi = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
        float scale = (hi.y - lo.y) / Mathf.Max(1f, rt.rect.height);   // 1 đơn vị panel = bao nhiêu pixel
        Vector2 center = new Vector2((lo.x + hi.x) * 0.5f, Screen.height - (lo.y + hi.y) * 0.5f);   // OnGUI tính y từ trên xuống
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(center.x, center.y, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

        // Tọa độ dưới đây tính theo đơn vị panel (bảng Empty_Board 1300 x 867), gốc ở giữa panel;
        // vùng trong khung từ y = -268 (dưới tấm biển tiêu đề) tới nút BACK ở y = +247
        float w = 420f, x = -w * 0.5f;
        var label = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
        var field = new GUIStyle(GUI.skin.textField) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
        var button = new GUIStyle(GUI.skin.button) { fontSize = 22, fontStyle = FontStyle.Bold };

        // Chọn nhân vật mang theo: các ô save đang có + "Nhân vật mới" (nếu còn ô trống)
        int options = slots.Count + (slots.Count < SaveSystem.MaxSlots ? 1 : 0);
        joinChoice = Mathf.Clamp(joinChoice, 0, Mathf.Max(0, options - 1));
        string choiceText = joinChoice < slots.Count ? SlotText(slots[joinChoice]) : "Nhân vật mới";
        float pw = 820f, px = -pw * 0.5f;
        GUI.Label(new Rect(px, -135f, pw, 30f), "Nhân vật mang theo (túi đồ của ô save đó)", label);
        if (GUI.Button(new Rect(px, -100f, 50f, 40f), "<", button) && options > 0) joinChoice = (joinChoice - 1 + options) % options;
        GUI.Label(new Rect(px + 55f, -100f, pw - 110f, 40f), choiceText, label);
        if (GUI.Button(new Rect(px + pw - 50f, -100f, 50f, 40f), ">", button) && options > 0) joinChoice = (joinChoice + 1) % options;
        if (joinChoice >= slots.Count)
        {
            // Nhân vật mới: chọn lớp
            int nc = CharacterClasses.All.Length;
            float cw = 420f, cx = -cw * 0.5f;
            if (GUI.Button(new Rect(cx, -50f, 50f, 40f), "<", button)) joinClass = (joinClass - 1 + nc) % nc;
            GUI.Label(new Rect(cx + 55f, -50f, cw - 110f, 40f), "Lớp: " + CharacterClasses.All[joinClass].name, label);
            if (GUI.Button(new Rect(cx + cw - 50f, -50f, 50f, 40f), ">", button)) joinClass = (joinClass + 1) % nc;
        }

        GUI.Label(new Rect(px, 50f, pw, 30f), "Nhập MÃ PHÒNG (hoặc IP để test cùng máy / LAN)", label);
        joinAddress = GUI.TextField(new Rect(x, 85f, w, 36f), joinAddress, field);
        if (GUI.Button(new Rect(x, 130f, w, 50f), "VÀO PHÒNG", button)) Join();
        if (joinMessage.Length > 0) GUI.Label(new Rect(px, 185f, pw, 30f), joinMessage, label);

        GUI.matrix = oldMatrix;
    }

    // ===== TẠM ĐỂ TEST NHIỀU CỬA SỔ TRÊN 1 MÁY: chọn "người chơi số mấy" -> save riêng Saves_p1, Saves_p2... =====
    void DrawTestPlayer()
    {
        float scale = Screen.height / 1080f;
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        var label = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold };
        var button = new GUIStyle(GUI.skin.button) { fontSize = 22 };
        var selected = new GUIStyle(button) { fontStyle = FontStyle.Bold };
        selected.normal.textColor = selected.hover.textColor = Color.yellow;

        GUI.Box(new Rect(10f, 10f, 420f, 90f), "");
        GUI.Label(new Rect(22f, 14f, 400f, 32f), "TEST · Bạn là người chơi số:", label);
        for (int n = 1; n <= SaveSystem.MaxTestPlayers; n++)
        {
            bool on = SaveSystem.TestPlayer == n;
            if (GUI.Button(new Rect(22f + (n - 1) * 100f, 50f, 90f, 40f), on ? "[ " + n + " ]" : n.ToString(), on ? selected : button) && !on)
            {
                SaveSystem.SetTestPlayer(n);
                RefreshButtons();   // ô save của người chơi khác -> Continue / Load hiện / ẩn lại
            }
        }
        GUI.matrix = oldMatrix;
    }

    void Join()
    {
        if (joinAddress.Trim().Length == 0) { joinMessage = "Nhập mã phòng trước đã."; return; }
        if (joinChoice < slots.Count) SaveSystem.UseSlot(slots[joinChoice].id);
        else if (!SaveSystem.CreateNewCharacter(CharacterClasses.All[joinClass].id)) { joinMessage = "Đã đủ " + SaveSystem.MaxSlots + " ô save, không tạo được nhân vật mới."; return; }
        GameManager.Instance.JoinGame(joinAddress.Trim());
    }
}
