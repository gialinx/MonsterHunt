using UnityEngine;
using UnityEngine.SceneManagement;   // Thư viện để chuyển scene

/// <summary>
/// Các trạng thái lớn của game. Tại mỗi thời điểm game chỉ ở đúng 1 trạng thái.
/// "enum" = một kiểu dữ liệu chỉ nhận một trong các giá trị được liệt kê sẵn.
/// </summary>
public enum GameState
{
    MainMenu,   // Đang ở màn hình menu chính
    Loading,    // Đang chuyển scene
    Playing,    // Đang chơi
    Paused      // Đang mở menu Pause: nhân vật đứng yên.
                // Offline thì thời gian dừng hẳn, có người khác trong phòng thì game vẫn chạy.
}

/// <summary>
/// Quản lý trạng thái game và việc chuyển scene.
/// Chỉ có DUY NHẤT 1 GameManager trong suốt thời gian chạy game,
/// và nó KHÔNG bị xóa khi chuyển scene.
/// </summary>
public class GameManager : MonoBehaviour
{
    // Tên các scene. Gom về 1 chỗ để đổi tên scene thì chỉ sửa ở đây.
    // "const" = hằng số, không bao giờ thay đổi.
    public const string MainMenuScene = "MainMenu";
    public const string GameScene = "Level1";   // Màn 1 (scene cũ "Game" giữ để test khu cũ)

    // "Singleton": cho phép script khác gọi GameManager.Instance từ bất cứ đâu,
    // ví dụ GameManager.Instance.StartNewGame("Paladin").
    // "private set" = ai cũng đọc được, nhưng chỉ GameManager mới được gán.
    public static GameManager Instance { get; private set; }

    // Trạng thái hiện tại
    public GameState State { get; private set; }

    // Sự kiện báo cho các script khác biết khi trạng thái thay đổi.
    // Script nào quan tâm thì "đăng ký" (+=) để được báo.
    public event System.Action<GameState> OnStateChanged;

    // [RuntimeInitializeOnLoadMethod] = Unity tự gọi hàm này khi game khởi động,
    // TRƯỚC khi scene đầu tiên được load. Nhờ vậy GameManager luôn tồn tại
    // mà không cần đặt tay vào scene nào, dù bạn bấm Play ở MainMenu hay ở Game.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        BagOpen = false;   // tắt Domain Reload -> biến static không tự xóa
        var go = new GameObject("GameManager");
        Instance = go.AddComponent<GameManager>();
        // Giữ object này lại khi chuyển scene (bình thường đổi scene là mọi object bị xóa)
        DontDestroyOnLoad(go);
    }

    void Awake()
    {
        // Đăng ký: mỗi khi một scene load xong, Unity sẽ gọi OnSceneLoaded
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        // Hủy đăng ký khi bị xóa, tránh lỗi gọi vào object không còn tồn tại
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // Scene load xong thì tự đặt trạng thái theo tên scene
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SetState(scene.name == MainMenuScene ? GameState.MainMenu : GameState.Playing);
    }

    /// <summary>
    /// Đang mở TÚI ĐỒ (cũng là trạng thái Paused: nhân vật không nhận phím, offline thì dừng thời gian),
    /// nhưng PauseMenu không hiện menu Pause. Tự về false khi thoát khỏi Paused.
    /// </summary>
    public static bool BagOpen { get; private set; }

    /// <summary>Mở túi đồ (InventoryScreen gọi). Đóng bằng Resume() như menu Pause.</summary>
    public void OpenBag()
    {
        if (State != GameState.Playing) return;
        BagOpen = true;
        SetState(GameState.Paused);
    }

    void SetState(GameState newState)
    {
        State = newState;
        if (newState != GameState.Paused) BagOpen = false;

        ApplyTimeScale();

        // Chuột: đang chơi thì khóa + ẩn (để xoay camera), còn lại thì hiện để bấm nút.
        bool playing = newState == GameState.Playing;
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;

        Debug.Log("[GameManager] State -> " + newState);
        // "?.Invoke" = nếu có ai đăng ký thì báo, không có thì bỏ qua
        OnStateChanged?.Invoke(newState);
    }

    /// <summary>
    /// Tiện cho script khác kiểm tra nhanh: có đang mở menu Pause không?
    /// (true cả khi online, lúc đó game vẫn chạy nhưng nhân vật không nhận phím)
    /// </summary>
    public static bool IsPaused => Instance != null && Instance.State == GameState.Paused;

    /// <summary>
    /// Trong phòng có người chơi KHÁC ngoài mình không?
    /// - Offline, hoặc đã mở phòng (host) nhưng chưa ai vào -> false -> pause được.
    /// - Có từ 2 người trở lên -> true -> mở menu nhưng game không dừng.
    /// NetworkSession gọi lại ApplyTimeScale mỗi khi có người vào / rời phòng.
    /// </summary>
    public static bool IsMultiplayerSession => NetworkSession.HasOthers;

    // ===================== PAUSE =====================

    /// <summary>
    /// Đặt tốc độ thời gian theo trạng thái hiện tại.
    /// Hệ thống mạng sau này cần gọi lại hàm này mỗi khi có người vào/rời phòng,
    /// ví dụ đang pause offline mà có bạn vào thì thời gian phải chạy lại ngay.
    /// </summary>
    public void ApplyTimeScale()
    {
        // Time.timeScale = tốc độ trôi của thời gian trong game.
        // 0 = dừng hẳn (mọi thứ dùng Time.deltaTime đều đứng yên), 1 = bình thường.
        // Chỉ dừng thời gian khi pause VÀ không có ai khác trong phòng.
        // QUAN TRỌNG: có người khác mà dừng thời gian (nhất là trên máy host) thì cả phòng bị đứng hình.
        Time.timeScale = (State == GameState.Paused && !IsMultiplayerSession) ? 0f : 1f;

        // Có người khác trong phòng: giới hạn số khung hình / giây. NetworkAnimator (đồng bộ hoạt ảnh) gửi 1 tin "bắt buộc tới nơi"
        // MỖI KHUNG HÌNH khi thông số hoạt ảnh đổi; mỗi kết nối chỉ được treo 64 tin chưa được báo nhận. Qua Relay (báo nhận mất
        // 0.1-0.3s) mà chạy vài trăm khung hình / giây thì đầy -> lỗi "send queue full", mất gói (25/11). Chơi 1 mình: không giới hạn.
        Application.targetFrameRate = IsMultiplayerSession ? OnlineFrameRate : FrameRateOffline;
    }

    /// <summary>Số khung hình / giây tối đa khi chơi chung.</summary>
    public const int OnlineFrameRate = 60;
    /// <summary>Giới hạn khung hình khi chơi 1 mình (-1 = không giới hạn; CommandLineTest -fps đặt để test).</summary>
    public static int FrameRateOffline = -1;

    /// <summary>Tạm dừng game. Chỉ có tác dụng khi đang chơi.</summary>
    public void Pause()
    {
        if (State == GameState.Playing) SetState(GameState.Paused);
    }

    /// <summary>Chơi tiếp. Chỉ có tác dụng khi đang pause.</summary>
    public void Resume()
    {
        if (State == GameState.Paused) SetState(GameState.Playing);
    }

    /// <summary>Đang chơi thì pause, đang pause thì chơi tiếp (dùng cho phím Esc).</summary>
    public void TogglePause()
    {
        if (State == GameState.Playing) Pause();
        else if (State == GameState.Paused) Resume();
    }

    // ===================== CÁC HÀNH ĐỘNG GỌI TỪ MENU =====================

    /// <summary>
    /// Bắt đầu game mới: tạo ô save MỚI (ô cũ giữ nguyên) với lớp nhân vật đã chọn (CharacterClasses) rồi vào game.
    /// Trả về false (không vào game) nếu đã đủ SaveSystem.MaxSlots ô.
    /// </summary>
    public bool StartNewGame(string characterClass)
    {
        if (!SaveSystem.CreateNew(characterClass)) return false;
        LoadScene(GameScene);
        return true;
    }

    /// <summary>Chơi tiếp ô save chơi gần nhất.</summary>
    public void ContinueGame()
    {
        LoadSlot(SaveSystem.NewestSlot());
    }

    /// <summary>Chơi một ô save (màn Load). Túi đồ (file nhân vật) và tượng Phật / cửa / rương (file thế giới) tự đọc lúc vào scene.</summary>
    public void LoadSlot(string slotId)
    {
        if (slotId != null) SaveSystem.UseSlot(slotId);
        LoadScene(GameScene);
    }

    /// <summary>
    /// Vào phòng người khác (tạm: địa chỉ IP, Bước 4 đổi sang mã phòng), mang theo nhân vật của ô save đang chọn
    /// (menu gọi SaveSystem.UseSlot / UseNewSlot trước). Thế giới của ô đó không bị đụng tới.
    /// </summary>
    public void JoinGame(string address)
    {
        RoomConnection.Pending = RoomConnection.Mode.Join;
        RoomConnection.JoinAddress = address;
        LoadScene(GameScene);
    }

    /// <summary>Quay về menu chính.</summary>
    public void ReturnToMainMenu()
    {
        LoadScene(MainMenuScene);
    }

    /// <summary>Thoát game.</summary>
    public void QuitGame()
    {
#if UNITY_EDITOR
        // Đang chạy trong Editor thì Application.Quit() không có tác dụng,
        // nên dừng Play Mode thay thế.
        // "#if UNITY_EDITOR" = đoạn này chỉ tồn tại khi chạy trong Editor, bản build không có.
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void LoadScene(string sceneName)
    {
        SetState(GameState.Loading);
        // Load "bất đồng bộ" (Async): game không bị đơ trong lúc load.
        // Sau này có thể làm màn hình loading dựa vào tiến độ của nó.
        SceneManager.LoadSceneAsync(sceneName);
    }
}
