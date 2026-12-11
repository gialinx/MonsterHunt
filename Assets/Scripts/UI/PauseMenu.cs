using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Menu tạm dừng trong game. Bấm Esc để mở/đóng.
/// Offline: game dừng hẳn. Có người khác trong phòng: chỉ mở menu, game vẫn chạy
/// (GameManager tự quyết định chuyện dừng thời gian, script này chỉ lo hiện/ẩn menu).
/// Script này không tự dừng game, nó nhờ GameManager làm (GameManager.Pause / Resume),
/// rồi nghe sự kiện OnStateChanged để biết lúc nào cần hiện/ẩn menu.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    [Header("Gốc của toàn bộ menu (lớp nền tối + các panel)")]
    public GameObject root;

    [Header("Các panel")]
    public GameObject pausePanel;     // Panel chính: Resume / Options / Main Menu / Quit
    public GameObject optionsPanel;   // Panel Options

    [Tooltip("Dòng chữ 'Đang chơi online, game không tạm dừng'. Chỉ hiện khi có người khác trong phòng.")]
    public GameObject onlineNotice;

    [Header("Nút")]
    public Button resumeButton;
    public Button optionsButton;
    public Button mainMenuButton;
    public Button quitButton;
    public Button optionsBackButton;
    [Tooltip("Nút Mở phòng (tạo mã phòng cho bạn bè vào). Để trống thì tự tìm nút có tên chứa \"Room\"")]
    public Button openRoomButton;

    void Awake()
    {
        // UI cần một EventSystem trong scene thì mới bấm được nút.
        // Scene Game ban đầu không có, nên tự tạo nếu thiếu
        // (dùng InputSystemUIInputModule vì project dùng Input System mới).
        if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    void Start()
    {
        resumeButton.onClick.AddListener(() => GameManager.Instance.Resume());
        optionsButton.onClick.AddListener(() => ShowPanel(optionsPanel));
        mainMenuButton.onClick.AddListener(() => GameManager.Instance.ReturnToMainMenu());
        quitButton.onClick.AddListener(() => GameManager.Instance.QuitGame());
        optionsBackButton.onClick.AddListener(() => ShowPanel(pausePanel));
        if (openRoomButton == null) openRoomButton = FindRoomButton();
        if (openRoomButton != null) openRoomButton.onClick.AddListener(OnOpenRoomClicked);

        // Đăng ký nghe GameManager báo đổi trạng thái (nhớ lại đúng GameManager đã đăng ký)
        subscribedManager = GameManager.Instance;
        subscribedManager.OnStateChanged += HandleStateChanged;
        root.SetActive(false);
    }

    GameManager subscribedManager;

    void OnDestroy() => Unsubscribe();

    // Hủy đăng ký với ĐÚNG GameManager đã đăng ký.
    // "(object)x != null" = kiểm tra theo kiểu C# thường: kể cả khi GameManager đã bị Unity xóa trước
    // (lúc thoát game / tắt Play Mode), vẫn gỡ được, không để sót lại một "người nghe" đã chết.
    void Unsubscribe()
    {
        if ((object)subscribedManager != null) subscribedManager.OnStateChanged -= HandleStateChanged;
        subscribedManager = null;
    }

    void Update()
    {
        // Esc / Start: mở - đóng menu. B (tay cầm): quay lại, chỉ có tác dụng khi menu đang mở.
        bool pause = GameInput.PausePressed;
        bool back = GameInput.BackPressed && GameManager.IsPaused;
        if (!pause && !back) return;

        // Đang ở panel Options thì Esc / B = quay lại panel Pause chính
        if (GameManager.IsPaused && optionsPanel.activeSelf)
            ShowPanel(pausePanel);
        else if (back)
            GameManager.Instance.Resume();      // B ở panel chính = đóng menu, chơi tiếp
        else
            GameManager.Instance.TogglePause();
    }

    void HandleStateChanged(GameState state)
    {
        // Phòng hờ: menu này đã bị xóa mà vẫn được gọi -> tự gỡ đăng ký rồi bỏ qua
        if (this == null || root == null) { Unsubscribe(); return; }
        // Mở túi đồ cũng là Paused, nhưng khi đó chỉ hiện túi đồ (InventoryScreen), không hiện menu Pause
        bool paused = state == GameState.Paused && !GameManager.BagOpen;
        root.SetActive(paused);
        if (!paused) return;

        ShowPanel(pausePanel);   // mỗi lần mở luôn bắt đầu từ panel chính
        roomNote = "";
        // Có người khác trong phòng -> game vẫn chạy -> nhắc người chơi coi chừng bị đánh
        if (onlineNotice != null) onlineNotice.SetActive(GameManager.IsMultiplayerSession);
    }

    // ===================== MỞ PHÒNG (rủ bạn vào bằng mã) =====================

    string roomNote = "";   // lý do không mở được (hiện dưới nút)

    Button FindRoomButton()
    {
        foreach (var b in GetComponentsInChildren<Button>(true))
            if (b.name.ToLower().Contains("room")) return b;
        return null;
    }

    void OnOpenRoomClicked()
    {
        var s = NetworkSession.Instance;
        string reason = s != null ? s.OpenRoomBlockedReason() : "Chưa có phòng";
        roomNote = reason ?? "";
        if (reason == null) s.OpenRoom();
    }

    void LateUpdate()
    {
        // Khách (vào phòng người khác) / phòng đã mở -> ẩn nút Mở phòng
        if (openRoomButton != null && root != null && root.activeSelf)
        {
            bool show = !NetworkSession.IsGuest && !NetworkSession.RoomOpen;
            if (openRoomButton.gameObject.activeSelf != show) openRoomButton.gameObject.SetActive(show);
        }
    }

    // Chữ trong menu Pause: mã phòng (đã mở) hoặc lý do chưa mở được. (Tạm OnGUI như các chữ khác.)
    void OnGUI()
    {
        if (root == null || !root.activeSelf || pausePanel == null || !pausePanel.activeSelf) return;
        string text = NetworkSession.RoomOpen ? "MÃ PHÒNG:  " + RoomConnection.RoomCode + "   (gửi cho bạn bè · Ctrl+V để dán)"
                    : NetworkSession.IsGuest ? ""
                    : roomNote;
        if (string.IsNullOrEmpty(text)) return;
        float s = Screen.height / 1080f;
        var st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(30 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        st.normal.textColor = NetworkSession.RoomOpen ? new Color(1f, 0.85f, 0.45f) : new Color(1f, 0.6f, 0.5f);
        GUI.Label(new Rect(0, Screen.height - 120 * s, Screen.width, 60 * s), text, st);
    }

    void ShowPanel(GameObject panel)
    {
        pausePanel.SetActive(panel == pausePanel);
        optionsPanel.SetActive(panel == optionsPanel);
    }
}
