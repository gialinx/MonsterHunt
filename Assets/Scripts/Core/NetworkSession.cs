using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Quản lý PHÒNG CHƠI trong scene Game (object "NetworkSession").
///
///   - Vào scene: tự mở phòng (chơi một mình cũng là Host) hoặc vào phòng người khác (menu chọn "Vào phòng").
///     Việc kết nối thật nằm ở RoomConnection (sau này đổi sang mã phòng / Steam chỉ sửa file đó).
///   - Duyệt người vào: tối đa 4 người; quyết chỗ xuất hiện:
///       Host = tượng Phật đã lưu (chưa có thì điểm PlayerSpawn), khách = cạnh Host.
///   - Khách: tạm TẮT quái trên máy khách (Bước 2 mới đồng bộ quái theo Host).
///   - Host thoát / mất kết nối -> khách về menu chính. Rời scene Game -> đóng phòng.
///
/// Nhân vật người chơi là prefab Player.prefab do NetworkManager sinh ra (không đặt sẵn trong scene).
/// </summary>
public class NetworkSession : MonoBehaviour
{
    [Tooltip("NetworkManager trong scene (trống = tự tìm)")]
    public NetworkManager networkManager;
    [Tooltip("Chỗ Host xuất hiện khi chưa nghỉ tượng Phật nào (chơi mới)")]
    public Transform playerSpawn;
    [Tooltip("Khách xuất hiện cách Host bao xa (m)")]
    public float guestSpawnDistance = 2f;
    [Tooltip("Prefab đồng bộ thế giới (Assets/Prefabs/Network/WorldSync.prefab), Host sinh ra khi mở phòng")]
    public GameObject worldSyncPrefab;

    [System.Serializable]
    public class CharacterPrefab
    {
        [Tooltip("Id lớp nhân vật (trùng CharacterClasses.All, vd \"Maze\")")]
        public string id;
        [Tooltip("Prefab nhân vật (phải có trong danh sách prefab mạng DefaultNetworkPrefabs)")]
        public GameObject prefab;
    }
    [Tooltip("Prefab cho từng lớp nhân vật. Lớp không có trong danh sách (Paladin) = Player Prefab của NetworkManager")]
    public CharacterPrefab[] characterPrefabs;

    // ----- Hỏi nhanh từ chỗ khác (không cần tham chiếu tới object này) -----

    /// <summary>Đang ở trong một phòng (đã mở hoặc đã vào). Chơi một mình cũng = true.</summary>
    public static bool Online => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    /// <summary>Máy mình là Host (chủ phòng, trọng tài). Không nối mạng cũng coi là Host.</summary>
    public static bool IsHost => !Online || NetworkManager.Singleton.IsServer;
    /// <summary>Máy mình là khách (vào phòng người khác).</summary>
    public static bool IsGuest => Online && !NetworkManager.Singleton.IsServer;
    /// <summary>Trong phòng có người khác ngoài mình không (có thì không dừng thời gian khi Pause).</summary>
    public static bool HasOthers => IsGuest || (Online && NetworkManager.Singleton.ConnectedClientsIds.Count > 1);

    NetworkManager nm;
    bool leaving;            // mình chủ động rời (đổi scene) -> không báo lỗi
    string message;          // chữ thông báo ngắn trên màn hình
    float messageUntil;

    IEnumerator Start()
    {
        nm = networkManager != null ? networkManager : NetworkManager.Singleton;
        if (nm == null) { Debug.LogError("[Mạng] Không có NetworkManager trong scene"); yield break; }

        // Chờ 1 frame cho các tượng Phật đọc save xong (Checkpoint.Start) để biết Host xuất hiện ở đâu
        yield return null;

        // Gửi lớp nhân vật của mình cho Host lúc xin vào (Host tự duyệt chính mình cũng đọc cái này)
        nm.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(SaveSystem.CurrentCharacterClass);
        nm.NetworkConfig.ConnectionApproval = true;
        nm.ConnectionApprovalCallback = Approve;
        nm.OnClientConnectedCallback += OnClientConnected;
        nm.OnClientDisconnectCallback += OnClientDisconnected;
        nm.OnClientStopped += OnClientStopped;

        var mode = RoomConnection.Pending;
        RoomConnection.Pending = RoomConnection.Mode.Host;   // lần sau vào game mặc định lại là mở phòng

        bool ok = false;
        if (mode == RoomConnection.Mode.Host)
        {
            // Vào game = chơi OFFLINE (phòng kiểu IP, không cần mạng). Muốn rủ bạn: Esc -> "Mở phòng" (OpenRoom).
            NetworkPlayer.ClearRecovery();   // phòng mới: bỏ bản ghi tạm của phòng cũ
            yield return StartOfflineHost(r => ok = r);
        }
        else if (RoomConnection.IsAddress(RoomConnection.JoinAddress))
        {
            ok = RoomConnection.Begin(nm, mode);   // vào bằng IP (test cùng máy / LAN)
        }
        else
        {
            ShowMessage("Đang tìm phòng " + RoomConnection.JoinAddress + "...", 15f);
            var joinTask = RoomConnection.JoinWithCodeAsync(nm, RoomConnection.JoinAddress);
            while (!joinTask.IsCompleted) yield return null;
            ok = joinTask.Result;
        }

        if (!ok)
        {
            Debug.LogError("[Mạng] Không khởi động được kết nối: " + RoomConnection.LastError);
            if (mode == RoomConnection.Mode.Join) RoomConnection.MenuMessage = "Không vào được phòng: " + RoomConnection.LastError;
            leaving = true;
            GameManager.Instance.ReturnToMainMenu();
            yield break;
        }

        if (mode == RoomConnection.Mode.Join)
        {
            ShowMessage("Đang vào phòng " + RoomConnection.JoinAddress + "...", 30f);
            PrepareWorldForGuest();
        }
        else SpawnWorldSync();
        Debug.Log("[Mạng] " + (mode == RoomConnection.Mode.Host ? "Đã mở phòng (Host, offline)" : "Đang vào phòng " + RoomConnection.JoinAddress));
    }

    // Host: sinh object đồng bộ thế giới (quái...). Khách vào sau tự nhận được nó.
    void SpawnWorldSync()
    {
        if (worldSyncPrefab != null) Instantiate(worldSyncPrefab).GetComponent<NetworkObject>().Spawn();
    }

    // Mở phòng kiểu IP (offline / LAN). Cổng 7777 đang bị chiếm = trên máy này đã có game khác mở phòng
    // (vd. cửa sổ thứ 2 của Multiplayer Play Mode) -> vẫn mở phòng RIÊNG ở cổng kế tiếp 7778, 7779...
    IEnumerator StartOfflineHost(System.Action<bool> done)
    {
        bool ok = RoomConnection.Begin(nm, RoomConnection.Mode.Host);
        for (int offset = 1; !ok && offset <= 3; offset++)
        {
            Debug.LogWarning("[Mạng] Cổng " + (RoomConnection.Port + offset - 1) + " đang bận -> mở phòng ở cổng " + (RoomConnection.Port + offset));
            nm.Shutdown();
            while (nm.ShutdownInProgress) yield return null;
            ok = RoomConnection.Begin(nm, RoomConnection.Mode.Host, offset);
        }
        done(ok);
    }

    // ===================== MỞ PHÒNG (Esc -> "Mở phòng") =====================
    // Netcode không đổi được đường truyền khi phòng đang chạy -> đóng phòng offline rồi mở lại qua Relay.
    // Đóng phòng thì nhân vật (object mạng) bị xóa rồi sinh lại -> chụp trạng thái trước, trả lại sau.
    // Quái, đồ dưới đất, tượng Phật... không phải object mạng nên không bị ảnh hưởng. Cường hóa đang bật thì mất.

    public static NetworkSession Instance { get; private set; }
    void Awake() => Instance = this;

    bool opening;            // đang mở phòng
    PlayerSnapshot reopenAt; // đang mở lại phòng: nhân vật Host xuất hiện ở chỗ cũ (Approve dùng)

    /// <summary>Phòng đã có mã (bạn bè vào được qua Internet).</summary>
    public static bool RoomOpen => RoomConnection.RoomCode != null && Online;

    /// <summary>Lý do không mở phòng được lúc này (null = mở được).</summary>
    public string OpenRoomBlockedReason()
    {
        if (opening) return "Đang mở phòng...";
        if (nm == null || !nm.IsServer) return "Chỉ chủ phòng mới mở phòng được";
        if (RoomOpen) return "Phòng đã mở";
        if (nm.ConnectedClientsIds.Count > 1) return "Đang có người chơi khác trong phòng (LAN)";
        var local = PlayerIdentity.Local;
        var combat = local != null ? local.Combat : null;
        if (combat == null) return "Chưa có nhân vật";
        if (combat.IsDead) return "Không mở phòng khi đang chết";
        if (combat.State != PlayerCombat.CombatState.Free) return "Đứng yên (không đánh, leo, nghỉ...) rồi hãy mở phòng";
        foreach (var e in FindObjectsByType<TrainingDummy>())
            if (e.IsAlerted && !e.IsDead && Vector3.Distance(e.transform.position, local.transform.position) <= 30f)
                return "Không mở phòng khi đang bị truy đuổi";
        return null;
    }

    public void OpenRoom()
    {
        if (OpenRoomBlockedReason() == null) StartCoroutine(OpenRoomRoutine());
    }

    class PlayerSnapshot
    {
        public Vector3 pos, spawnPos;
        public Quaternion rot, spawnRot;
        public string items, quick;
        public float health, posture, mana;
    }

    static PlayerSnapshot Capture(PlayerIdentity p)
    {
        var s = new PlayerSnapshot { pos = p.transform.position, rot = p.transform.rotation };
        var c = p.Combat;
        s.spawnPos = c.SpawnPosition; s.spawnRot = c.SpawnRotation;
        var inv = p.GetComponent<Inventory>();
        if (inv != null) { s.items = inv.PackItems(); s.quick = inv.PackQuick(); }
        var hp = p.GetComponent<Health>(); if (hp != null) s.health = hp.Current;
        var po = p.GetComponent<Posture>(); if (po != null) s.posture = po.Current;
        var mp = p.GetComponent<Mana>(); if (mp != null) s.mana = mp.Current;
        return s;
    }

    static void Apply(PlayerIdentity p, PlayerSnapshot s)
    {
        var c = p.Combat;
        if (c != null) { c.TeleportTo(s.pos, s.rot); c.SetSpawnPoint(s.spawnPos, s.spawnRot); }
        var inv = p.GetComponent<Inventory>(); if (inv != null && s.items != null) inv.ApplyPacked(s.items, s.quick);
        var hp = p.GetComponent<Health>(); if (hp != null && s.health > 0f) hp.Current = Mathf.Min(s.health, hp.maxHealth);
        var po = p.GetComponent<Posture>(); if (po != null) po.Current = Mathf.Min(s.posture, po.maxPosture);
        var mp = p.GetComponent<Mana>(); if (mp != null) mp.Current = Mathf.Min(s.mana, mp.maxMana);
    }

    IEnumerator OpenRoomRoutine()
    {
        opening = true;
        ShowMessage("Đang mở phòng...", 15f);

        // 1. Xin mã trên Relay trước. Lỗi thì vẫn chơi offline như cũ, không mất gì.
        var prep = RoomConnection.PrepareHostAsync();
        while (!prep.IsCompleted) yield return null;
        if (!prep.Result || nm == null || OpenRoomBlockedReason() != "Đang mở phòng...")
        {
            ShowMessage("Không mở được phòng: " + (prep.Result ? "trạng thái đã thay đổi, thử lại" : RoomConnection.LastError), 6f);
            opening = false;
            yield break;
        }

        // 2. Chụp trạng thái nhân vật, đóng phòng offline
        var local = PlayerIdentity.Local;
        var snap = local != null ? Capture(local) : null;
        reopenAt = snap;
        nm.Shutdown();
        while (nm.ShutdownInProgress || nm.IsListening) yield return null;

        // 3. Mở lại qua Relay (hỏng thì mở lại offline)
        bool online = RoomConnection.StartPreparedHost(nm);
        bool ok = online;
        if (!online) yield return StartOfflineHost(r => ok = r);
        if (!ok)
        {
            Debug.LogError("[Mạng] Không mở lại được phòng");
            leaving = true;
            GameManager.Instance.ReturnToMainMenu();
            yield break;
        }
        SpawnWorldSync();

        // 4. Chờ nhân vật mới sinh ra (NetworkPlayer.OnNetworkSpawn chạy xong) rồi trả trạng thái
        float giveUp = Time.unscaledTime + 5f;
        while ((nm.LocalClient == null || nm.LocalClient.PlayerObject == null) && Time.unscaledTime < giveUp) yield return null;
        yield return null;
        var fresh = PlayerIdentity.Local;
        if (fresh != null && snap != null) Apply(fresh, snap);
        reopenAt = null;
        opening = false;

        if (online)
        {
            GUIUtility.systemCopyBuffer = RoomConnection.RoomCode;   // chép sẵn để dán gửi bạn bè
            ShowMessage("Đã mở phòng · MÃ PHÒNG: " + RoomConnection.RoomCode + "   (đã chép vào clipboard, gửi cho bạn bè)", 10f);
        }
        else ShowMessage("Không mở được phòng: " + RoomConnection.LastError + " · vẫn chơi offline", 6f);
    }

    /// <summary>
    /// Máy khách: thế giới là của Host. Quái thành con rối khi nhận được WorldSync (xem WorldSync.cs).
    /// Tượng Phật trong save của khách không thuộc thế giới này.
    /// </summary>
    void PrepareWorldForGuest()
    {
        Checkpoint.ForgetSpawn();
    }

    // ===================== DUYỆT NGƯỜI VÀO (chỉ chạy trên Host) =====================

    void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        bool isHostItself = request.ClientNetworkId == NetworkManager.ServerClientId;
        if (!isHostItself && nm.ConnectedClientsIds.Count >= RoomConnection.MaxPlayers)
        {
            response.Approved = false;
            response.Reason = "Phòng đã đủ " + RoomConnection.MaxPlayers + " người";
            return;
        }

        Vector3 pos; Quaternion rot;
        if (isHostItself) HostSpawn(out pos, out rot);
        else GuestSpawn(out pos, out rot);

        response.Approved = true;
        response.CreatePlayerObject = true;   // sinh nhân vật từ Player Prefab của NetworkManager
        string cls = ClassOf(request.Payload);
        var prefab = PrefabFor(cls);
        if (prefab != null) response.PlayerPrefabHash = prefab.GetComponent<NetworkObject>().PrefabIdHash;   // lớp khác Paladin
        response.Position = pos;
        response.Rotation = rot;
        Debug.Log("[Mạng] Duyệt người chơi " + request.ClientNetworkId + (isHostItself ? " (Host)" : "") + " [" + cls + "]" + " -> xuất hiện ở " + pos.ToString("F1"));
    }

    // Đọc lớp nhân vật người xin vào gửi kèm (ConnectionData). Rỗng / quá dài / lạ = lớp mặc định.
    static string ClassOf(byte[] payload)
    {
        if (payload == null || payload.Length == 0 || payload.Length > 64) return CharacterClasses.Default;
        try { return CharacterClasses.Normalize(System.Text.Encoding.UTF8.GetString(payload)); }
        catch { return CharacterClasses.Default; }
    }

    // Prefab của lớp nhân vật (null = dùng Player Prefab mặc định của NetworkManager)
    GameObject PrefabFor(string cls)
    {
        if (characterPrefabs == null) return null;
        foreach (var c in characterPrefabs)
            if (c != null && c.id == cls && c.prefab != null && c.prefab.GetComponent<NetworkObject>() != null) return c.prefab;
        return null;
    }

    void HostSpawn(out Vector3 pos, out Quaternion rot)
    {
        if (reopenAt != null) { pos = reopenAt.pos; rot = reopenAt.rot; return; }   // vừa mở phòng: xuất hiện đúng chỗ cũ
        if (Checkpoint.TryGetSpawn(out pos, out rot)) return;   // Continue: ở tượng đã lưu
        if (playerSpawn != null) { pos = playerSpawn.position; rot = playerSpawn.rotation; return; }
        pos = Vector3.zero; rot = Quaternion.identity;
    }

    /// <summary>Khách xuất hiện CẠNH Host: lần lượt bên phải, bên trái, sau lưng.</summary>
    void GuestSpawn(out Vector3 pos, out Quaternion rot)
    {
        Transform host = null;
        foreach (var id in PlayerIdentity.All)
        {
            var no = id.GetComponent<NetworkObject>();
            if (no != null && no.IsSpawned && no.OwnerClientId == NetworkManager.ServerClientId) { host = id.transform; break; }
        }
        if (host == null) { Debug.LogWarning("[Mạng] Không tìm thấy nhân vật Host -> khách xuất hiện ở chỗ mặc định"); HostSpawn(out pos, out rot); return; }
        Debug.Log("[Mạng] Host đang ở " + host.position.ToString("F1"));

        rot = host.rotation;
        Vector3[] sides = { host.right, -host.right, -host.forward, host.forward,
                            host.right - host.forward, -host.right - host.forward };
        int first = Mathf.Max(0, nm.ConnectedClientsIds.Count - 1);   // khách thứ mấy -> thử hướng khác nhau trước
        for (int k = 0; k < sides.Length; k++)
        {
            Vector3 p = host.position + sides[(first + k) % sides.Length].normalized * guestSpawnDistance;
            if (FindStandSpot(p, host.position.y, out pos)) return;
        }
        pos = host.position;   // chật quá (sát vực, sát tường...) -> đứng đúng chỗ Host, CharacterController tự đẩy ra
    }

    /// <summary>
    /// Tìm chỗ đứng được gần điểm p, NGANG độ cao Host (lệch ≤ 1m: không leo lên nóc tượng / mái nhà, không rơi xuống vực),
    /// và chỗ đó không bị vật gì chiếm.
    /// </summary>
    static bool FindStandSpot(Vector3 p, float hostY, out Vector3 spot)
    {
        spot = p;
        // Ưu tiên NavMesh (chỗ quái đi được = mặt đất đi bộ được); không có thì bắn tia từ ngang ngực Host xuống
        if (UnityEngine.AI.NavMesh.SamplePosition(p, out var nav, 1.5f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(nav.position.y - hostY) <= 1f)
            spot = nav.position;
        else if (Physics.Raycast(new Vector3(p.x, hostY + 1f, p.z), Vector3.down, out var hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
            spot = hit.point;
        else return false;
        if (Mathf.Abs(spot.y - hostY) > 1f) return false;

        // Thân người (bán kính 0.35m, cao ~1.8m) có chạm vật gì không
        Vector3 bottom = spot + Vector3.up * 0.45f, top = spot + Vector3.up * 1.5f;
        if (Physics.CheckCapsule(bottom, top, 0.35f, ~0, QueryTriggerInteraction.Ignore)) return false;
        spot += Vector3.up * 0.05f;
        return true;
    }

    // ===================== VÀO / RỜI PHÒNG =====================

    void OnClientConnected(ulong clientId)
    {
        if (GameManager.Instance != null) GameManager.Instance.ApplyTimeScale();   // có người vào -> Host không còn dừng thời gian
        if (nm.IsServer)
        {
            if (clientId != NetworkManager.ServerClientId) ShowMessage("Người chơi " + clientId + " đã vào phòng (" + nm.ConnectedClientsIds.Count + "/" + RoomConnection.MaxPlayers + ")", 3f);
        }
        else if (clientId == nm.LocalClientId) ShowMessage("Đã vào phòng", 2f);
    }

    void OnClientDisconnected(ulong clientId)
    {
        if (GameManager.Instance != null) GameManager.Instance.ApplyTimeScale();
        Debug.Log("[Mạng] Người chơi " + clientId + " ngắt kết nối");
        if (nm.IsServer && clientId != NetworkManager.ServerClientId)
            ShowMessage("Người chơi " + clientId + " đã rời phòng", 3f);
    }

    /// <summary>Máy khách bị ngắt (Host thoát, mất mạng, phòng đầy, không tìm thấy phòng) -> về menu chính.</summary>
    void OnClientStopped(bool wasHost)
    {
        if (leaving || wasHost) return;
        string reason = nm != null ? nm.DisconnectReason : null;
        Debug.LogWarning("[Mạng] Mất kết nối với phòng" + (string.IsNullOrEmpty(reason) ? "" : ": " + reason));
        RoomConnection.MenuMessage = "Đã rời phòng: " + (string.IsNullOrEmpty(reason) ? "mất kết nối (chủ phòng thoát hoặc mạng lỗi)" : reason);
        leaving = true;
        GameManager.Instance.ReturnToMainMenu();
    }

    // Rời scene Game (về menu / thoát): đóng phòng và xóa NetworkManager
    // (NetworkManager tự nằm ngoài scene - DontDestroyOnLoad - nên phải tự xóa, nếu không lần sau vào game sẽ có 2 cái).
    // KHÔNG xóa ngay: Shutdown() chỉ "xin" đóng, Netcode đóng thật (gửi lời tạm biệt cho máy kia) ở cuối frame sau.
    // Xóa ngay thì bộ phận truyền dữ liệu bị hủy trước -> crash, máy kia không biết mình đã đi
    // (nhân vật đứng đơ tới khi hết thời gian chờ). -> NetworkShutdownThenDestroy chờ đóng xong mới xóa.
    void OnDestroy()
    {
        leaving = true;
        if (Instance == this) Instance = null;
        if (nm == null) return;
        nm.OnClientConnectedCallback -= OnClientConnected;
        nm.OnClientDisconnectCallback -= OnClientDisconnected;
        nm.OnClientStopped -= OnClientStopped;
        nm.ConnectionApprovalCallback = null;
        if (nm.IsListening)
        {
            nm.Shutdown();
            nm.gameObject.AddComponent<NetworkShutdownThenDestroy>().nm = nm;
        }
        else Destroy(nm.gameObject);
    }

    // 3 thanh của ĐỒNG ĐỘI (góc trên phải, dưới dòng vai trò): mỗi người chơi khác một khối
    // "tên" + posture (vàng, co từ hai bên vào giữa như thanh của mình) + máu (đỏ) + mana (xanh).
    // Tên tạm là "Người chơi N" (Bước 4 mới có tên nhập ở menu).
    void DrawTeammates()
    {
        float s = Screen.height / 1080f;
        float w = 260f * s, x = Screen.width - w - 16f * s, y = 80f * s;
        var nameStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(17 * s), alignment = TextAnchor.LowerLeft, fontStyle = FontStyle.Bold };
        nameStyle.normal.textColor = Color.white;
        foreach (var id in PlayerIdentity.All)
        {
            if (id.IsLocal) continue;
            var no = id.GetComponent<NetworkObject>();
            if (no == null || !no.IsSpawned) continue;
            var hp = id.GetComponent<Health>();
            var po = id.GetComponent<Posture>();
            var mp = id.GetComponent<Mana>();

            string label = no.OwnerClientId == NetworkManager.ServerClientId ? "Chủ phòng" : "Người chơi " + no.OwnerClientId;
            var np = id.GetComponent<NetworkPlayer>();
            if (np != null && np.StatusText != null) label += "   " + np.StatusText;   // NGÃ 23s / MA
            GUI.Label(new Rect(x, y, w, 24f * s), label, nameStyle);
            y += 26f * s;
            if (po != null)
            {
                float r = Mathf.Clamp01(po.Current / Mathf.Max(1f, po.maxPosture));
                DrawBar(new Rect(x, y, w, 8f * s), r, Color.Lerp(new Color(1f, 0.15f, 0.1f), new Color(1f, 0.85f, 0.2f), r), true, null, s);
                y += 11f * s;
            }
            if (hp != null)
            {
                DrawBar(new Rect(x, y, w, 16f * s), hp.Current / Mathf.Max(1f, hp.maxHealth), new Color(0.8f, 0.1f, 0.1f, 0.95f), false,
                        "MÁU  " + Mathf.CeilToInt(hp.Current) + "/" + Mathf.RoundToInt(hp.maxHealth), s);
                y += 19f * s;
            }
            if (mp != null)
            {
                DrawBar(new Rect(x, y, w, 12f * s), mp.Current / Mathf.Max(1f, mp.maxMana), new Color(0.2f, 0.45f, 1f, 0.95f), false,
                        "MANA  " + Mathf.FloorToInt(mp.Current) + "/" + Mathf.RoundToInt(mp.maxMana), s);
                y += 15f * s;
            }
            y += 14f * s;   // khoảng cách tới đồng đội kế tiếp
        }
    }

    // Một thanh: nền tối + phần đầy (từ trái sang, hoặc từ giữa ra hai bên nếu fromCenter) + chữ nhỏ bên trong
    static void DrawBar(Rect r, float ratio, Color fill, bool fromCenter, string text, float s)
    {
        ratio = Mathf.Clamp01(ratio);
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = fill;
        float fw = r.width * ratio;
        GUI.DrawTexture(fromCenter ? new Rect(r.center.x - fw * 0.5f, r.y, fw, r.height) : new Rect(r.x, r.y, fw, r.height), Texture2D.whiteTexture);
        GUI.color = old;
        if (string.IsNullOrEmpty(text)) return;
        var st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(Mathf.Min(13f * s, r.height * 0.85f)), alignment = TextAnchor.MiddleLeft };
        st.normal.textColor = Color.white;
        st.padding = new RectOffset(0, 0, 0, 0);
        GUI.Label(new Rect(r.x + 5f * s, r.y, r.width, r.height), text, st);
    }

    // ===================== CHỮ TRÊN MÀN HÌNH (tạm, OnGUI) =====================

    void ShowMessage(string text, float seconds) { message = text; messageUntil = Time.unscaledTime + seconds; }

    void OnGUI()
    {
        if (nm == null) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
        style.normal.textColor = new Color(1f, 1f, 1f, 0.8f);

        // Góc trên phải: vai trò + số người
        string role = !nm.IsListening ? "Chưa kết nối"
                    : nm.IsServer ? "Chủ phòng · " + nm.ConnectedClientsIds.Count + "/" + RoomConnection.MaxPlayers + " người" + (RoomConnection.RoomCode != null ? "  ·  MÃ PHÒNG: " + RoomConnection.RoomCode : "  ·  offline (Esc → Mở phòng để rủ bạn)")
                    : nm.IsConnectedClient ? "Khách · phòng " + RoomConnection.JoinAddress
                    : "Đang vào phòng...";
        GUI.Label(new Rect(Screen.width - 710, 10, 700, 28), role, style);
        DrawTeammates();

        if (Time.unscaledTime < messageUntil && !string.IsNullOrEmpty(message))
        {
            var big = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = Color.white;
            GUI.Label(new Rect(0, Screen.height * 0.2f, Screen.width, 30), message, big);
        }
    }
}

/// <summary>
/// Gắn tạm lên NetworkManager khi rời phòng: chờ Netcode đóng kết nối xong (đã gửi lời tạm biệt) rồi mới xóa NetworkManager.
/// </summary>
public class NetworkShutdownThenDestroy : MonoBehaviour
{
    public NetworkManager nm;
    float giveUpAt;

    void Start() => giveUpAt = Time.realtimeSinceStartup + 3f;

    void LateUpdate()
    {
        bool done = nm == null || (!nm.ShutdownInProgress && !nm.IsListening);
        if (done || Time.realtimeSinceStartup > giveUpAt) Destroy(gameObject);
    }
}
