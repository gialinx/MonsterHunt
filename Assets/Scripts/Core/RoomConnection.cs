using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

/// <summary>
/// Lớp "MỞ / VÀO PHÒNG": chỗ DUY NHẤT biết kết nối bằng cách nào.
/// Phần còn lại của game (NetworkSession, nhân vật...) không cần biết kết nối kiểu gì. Sau này lên Steam cũng chỉ sửa file này.
///
/// Bước 4d: MÃ PHÒNG qua Unity Relay (máy chủ trung chuyển của Unity, chơi được qua Internet, không cần mở cổng router):
///   - Vào game = chơi OFFLINE (phòng kiểu IP, không cần mạng; người cùng mạng LAN vẫn vào bằng IP được).
///   - Muốn rủ bạn: Esc -> "Mở phòng" (NetworkSession.OpenRoom): PrepareHostAsync (đăng nhập ẩn danh -> xin 1 "chỗ"
///     trên Relay -> nhận mã phòng 6 ký tự) rồi đóng phòng offline, StartPreparedHost mở lại qua Relay.
///   - Vào phòng: nhập mã -> Relay nối mình tới máy Host. Ô nhập có dấu chấm = IP (test cùng máy / LAN).
///   - Tham số "-lan": không bao giờ dùng Relay (test bằng bản build).
///
/// Chơi một mình = mở phòng (Host) bình thường, chỉ là không ai vào.
/// </summary>
public static class RoomConnection
{
    public enum Mode { Host, Join }

    /// <summary>Menu đặt trước khi vào scene Game: mở phòng hay vào phòng người khác. Mặc định = mở phòng.</summary>
    public static Mode Pending = Mode.Host;
    /// <summary>Phòng muốn vào: mã phòng (vd "K7XQ2B"), hoặc địa chỉ IP (có dấu chấm) để test cùng máy / LAN.</summary>
    public static string JoinAddress = "";

    /// <summary>Mã phòng đang dùng (Host: mã của phòng mình; khách: mã đã nhập). null = phòng kiểu IP / offline.</summary>
    public static string RoomCode { get; private set; }
    /// <summary>Lý do lỗi gần nhất (dễ hiểu, để hiện cho người chơi).</summary>
    public static string LastError { get; private set; }
    /// <summary>Thông báo để menu chính hiện khi bị đẩy về menu (vd mã phòng sai). Menu đọc xong thì xóa.</summary>
    public static string MenuMessage;

    public const ushort Port = 7777;
    /// <summary>Tối đa 4 người một phòng (Host + 3 khách).</summary>
    public const int MaxPlayers = 4;
    /// <summary>Không nhận được gì từ máy kia quá ngần này (ms) thì coi như họ đã rời phòng.</summary>
    public const int DisconnectTimeoutMs = 8000;
    /// <summary>Số lần thử kết nối khi vào phòng (mỗi lần ~1 giây).</summary>
    public const int ConnectAttempts = 10;
    /// <summary>Chờ dịch vụ Unity (đăng nhập, Relay) tối đa bao lâu (ms) rồi coi như không có mạng.</summary>
    const int ServiceTimeoutMs = 10000;

    // Project tắt Domain Reload: tự dọn biến static mỗi lần bấm Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Pending = Mode.Host; JoinAddress = ""; RoomCode = null; LastError = null; MenuMessage = null; }

    /// <summary>Chuỗi nhập vào là địa chỉ IP (có dấu chấm / hai chấm) chứ không phải mã phòng.</summary>
    public static bool IsAddress(string s) => !string.IsNullOrEmpty(s) && (s.Contains(".") || s.Contains(":") || s == "localhost");

    /// <summary>Tham số dòng lệnh "-lan": Host mở phòng kiểu IP, bỏ qua Relay (test bằng bản build trên 1 máy).</summary>
    static bool ForceLan => Array.IndexOf(Environment.GetCommandLineArgs(), "-lan") >= 0;

    static UnityTransport Transport(NetworkManager nm)
    {
        var transport = nm.GetComponent<UnityTransport>();
        // Máy kia im lặng quá ngần này (ms) thì coi như đã rớt mạng / tắt game -> xóa nhân vật của họ.
        // Mặc định của Unity là 30 giây: khách tắt ngang (đóng cửa sổ, tắt Play) thì nhân vật đứng đơ 30s mới biến mất.
        transport.DisconnectTimeoutMS = DisconnectTimeoutMs;
        // Vào phòng không tồn tại: thử ConnectAttempts lần, mỗi lần chờ 1 giây (mặc định 60 lần = chờ 1 phút)
        transport.MaxConnectAttempts = ConnectAttempts;
        // Số gói tin tối đa chờ gửi / nhận trong 1 khung hình (mặc định 128). Khách vừa vào phòng, Host gửi dồn cả thế giới
        // (nhân vật, quái, item, rương...); đi qua Relay (có độ trễ, mã hóa, gửi lại) hoặc khi Editor chạy chậm vì không được
        // chọn thì 128 bị đầy -> lỗi "send queue full" (mã -5), mất gói. 25/11 gặp lần đầu khi test Relay.
        transport.MaxPacketQueueSize = 512;
        return transport;
    }

    // ===================== KIỂU IP (offline / LAN / test) =====================

    /// <summary>Mở / vào phòng bằng IP. Trả về false nếu không khởi động được (vd. cổng đang bị chiếm).</summary>
    /// <param name="hostPortOffset">Mở phòng: dùng cổng Port + số này (cổng 7777 bận vì trên máy đã có game khác mở phòng).</param>
    public static bool Begin(NetworkManager nm, Mode mode, int hostPortOffset = 0)
    {
        RoomCode = null;
        var transport = Transport(nm);
        if (mode == Mode.Host)
        {
            // Nghe ở mọi địa chỉ của máy (0.0.0.0) để máy khác trong mạng LAN cũng vào được
            transport.SetConnectionData("127.0.0.1", (ushort)(Port + hostPortOffset), "0.0.0.0");
            return nm.StartHost();
        }
        transport.SetConnectionData(JoinAddress, Port);
        return nm.StartClient();
    }

    // ===================== KIỂU MÃ PHÒNG (Unity Relay) =====================

    // Chỗ Relay đã xin sẵn (bước 1), chờ mở phòng (bước 2)
    static Allocation preparedAlloc;
    static string preparedCode;

    /// <summary>
    /// Mở phòng có mã - BƯỚC 1: đăng nhập + xin chỗ trên Relay + lấy mã. Chưa đụng tới phòng đang chơi,
    /// nên lỗi (không mạng, chưa bật Relay...) thì vẫn chơi offline bình thường. Lý do lỗi ở LastError.
    /// Phải gọi bước 2 (StartPreparedHost) ngay sau đó (Relay chỉ giữ chỗ vài giây nếu Host không nối vào).
    /// </summary>
    public static async Task<bool> PrepareHostAsync()
    {
        preparedAlloc = null; preparedCode = null;
        if (ForceLan) { LastError = "chạy với tham số -lan"; return false; }
        try
        {
            if (!await SignInAsync()) return false;
            var allocTask = RelayService.Instance.CreateAllocationAsync(MaxPlayers - 1);   // số KHÁCH tối đa (không tính Host)
            if (!await Within(allocTask)) return false;
            var codeTask = RelayService.Instance.GetJoinCodeAsync(allocTask.Result.AllocationId);
            if (!await Within(codeTask)) return false;
            preparedAlloc = allocTask.Result;
            preparedCode = codeTask.Result;
            return true;
        }
        catch (Exception e) { return Fail(e); }
    }

    /// <summary>Mở phòng có mã - BƯỚC 2: mở phòng qua chỗ Relay đã xin ở bước 1 (NetworkManager phải đang tắt).</summary>
    public static bool StartPreparedHost(NetworkManager nm)
    {
        RoomCode = null;
        if (preparedAlloc == null) { LastError = "chưa xin được chỗ trên Relay"; return false; }
        Transport(nm).SetRelayServerData(AllocationUtils.ToRelayServerData(preparedAlloc, "dtls"));
        bool ok = nm.StartHost();
        if (ok) { RoomCode = preparedCode; Debug.Log("[Mạng] Đã mở phòng qua Relay, mã phòng: " + RoomCode); }
        else LastError = "không mở được phòng";
        preparedAlloc = null; preparedCode = null;
        return ok;
    }

    /// <summary>Vào phòng bằng mã. false = mã sai / phòng đã đóng / không có mạng (lý do ở LastError).</summary>
    public static async Task<bool> JoinWithCodeAsync(NetworkManager nm, string code)
    {
        RoomCode = null;
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) { LastError = "chưa nhập mã phòng"; return false; }
        try
        {
            if (!await SignInAsync()) return false;
            var joinTask = RelayService.Instance.JoinAllocationAsync(code);
            if (!await Within(joinTask)) return false;
            if (nm == null) return false;

            Transport(nm).SetRelayServerData(AllocationUtils.ToRelayServerData(joinTask.Result, "dtls"));
            if (!nm.StartClient()) { LastError = "không vào được phòng"; return false; }
            RoomCode = code;
            Debug.Log("[Mạng] Đang vào phòng qua Relay, mã " + code);
            return true;
        }
        catch (Exception e) { return Fail(e); }
    }

    /// <summary>
    /// Khởi động dịch vụ Unity + đăng nhập ẩn danh (không cần tài khoản).
    /// Mỗi "người chơi test" (SaveSystem.TestPlayer) dùng 1 hồ sơ đăng nhập riêng, để nhiều cửa sổ trên cùng máy
    /// không bị coi là cùng một người.
    /// </summary>
    static async Task<bool> SignInAsync()
    {
        string profile = "p" + SaveSystem.TestPlayer;
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            var init = UnityServices.InitializeAsync(new InitializationOptions().SetProfile(profile));
            if (!await Within(init)) return false;
        }
        var auth = AuthenticationService.Instance;
        if (auth.IsSignedIn && auth.Profile != profile) auth.SignOut();   // đổi người chơi test ở menu
        if (!auth.IsSignedIn)
        {
            if (auth.Profile != profile) auth.SwitchProfile(profile);
            if (!await Within(auth.SignInAnonymouslyAsync())) return false;
        }
        return true;
    }

    // Chờ việc mạng, quá ServiceTimeoutMs thì coi như hỏng (không có mạng). Lỗi bên trong thì ném ra cho Fail xử lý.
    static async Task<bool> Within(Task task)
    {
        if (await Task.WhenAny(task, Task.Delay(ServiceTimeoutMs)) != task) { LastError = "không kết nối được dịch vụ Unity (mạng?)"; return false; }
        await task;   // ném lỗi nếu có
        return true;
    }

    static bool Fail(Exception e)
    {
        string msg = e.Message ?? "";
        Debug.LogWarning("[Mạng] Lỗi Relay / đăng nhập: " + e.GetType().Name + ": " + msg);
        if (e is RelayServiceException && (msg.Contains("not found") || msg.Contains("NotFound") || msg.Contains("invalid")))
            LastError = "mã phòng không đúng hoặc phòng đã đóng";
        else if (msg.Contains("403") || msg.Contains("Forbidden") || msg.Contains("not enabled"))
            LastError = "chưa bật dịch vụ Relay cho project trên Unity Cloud";
        else
            LastError = "lỗi kết nối: " + (msg.Length > 80 ? msg.Substring(0, 80) + "..." : msg);
        return false;
    }
}
