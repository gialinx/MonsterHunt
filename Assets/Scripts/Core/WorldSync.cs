using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// ĐỒNG BỘ THẾ GIỚI giữa Host và các máy khách (prefab Assets/Prefabs/Network/WorldSync.prefab,
/// NetworkSession tự sinh ra trên Host lúc mở phòng; khách tự nhận qua mạng).
///
/// QUÁI chỉ "suy nghĩ" trên Host; khách thấy CON RỐI đi theo (TrainingDummy.Net.cs). Mỗi con có một MÃ giống nhau trên mọi máy:
///   - Quái đặt sẵn trong scene: mã 0, 1, 2... (thứ tự TrainingDummy.SceneList()).
///   - Quái được gọi ra lúc chơi (boss gọi Watcher, F8): mã từ SummonIdStart, Host báo khách tạo / xóa (SpawnSummonRpc / DespawnSummonRpc).
/// Tin gửi qua đây:
///   Host -> khách:  EnemiesRpc (ảnh chụp trạng thái, 20 lần/giây), HitFxRpc (hiệu ứng va chạm), RoarRpc (gầm / tru),
///                   WarningRpc (chớp đỏ báo đòn không đỡ được), SpawnSummonRpc / DespawnSummonRpc.
///   Khách -> Host:  HitEnemyRpc (tôi chém trúng quái), EnemyHitPlayerRpc (quái chém tôi, kết quả...),
///                   GrabRpc / DeathblowRpc (xin ám sát / kết liễu, Host duyệt).
/// Cửa / rương / item / đồ dưới đất: xem WorldSync.Items.cs.
/// </summary>
public partial class WorldSync : NetworkBehaviour
{
    public static WorldSync Instance { get; private set; }

    [Tooltip("Số lần gửi trạng thái quái mỗi giây")]
    public float sendRate = 20f;
    [Tooltip("Tối đa bao nhiêu con quái trong một gói tin (gói không gửi lại nên phải nhỏ hơn ~1.4KB)")]
    public int enemiesPerPacket = 30;
    [Tooltip("Các prefab quái có thể được GỌI RA lúc chơi (Watcher...). Khách tạo con rối từ đúng prefab này (so theo tên).")]
    public GameObject[] summonPrefabs;

    /// <summary>Mã của quái được gọi ra bắt đầu từ số này (quái đặt sẵn trong scene: 0, 1, 2...).</summary>
    public const ushort SummonIdStart = 1000;

    List<TrainingDummy> sceneEnemies;
    readonly Dictionary<ushort, TrainingDummy> summons = new Dictionary<ushort, TrainingDummy>();
    readonly Dictionary<ushort, byte> summonPrefabOf = new Dictionary<ushort, byte>();
    ushort nextSummonId = SummonIdStart;
    float nextSend;

    public override void OnNetworkSpawn()
    {
        Instance = this;
        sceneEnemies = TrainingDummy.SceneList();
        SetupWorldItems();   // cửa / rương / item (WorldSync.Items.cs)
        if (!IsServer)
            foreach (var e in sceneEnemies) e.BecomePuppet();   // máy khách: quái chỉ đi theo Host
        else
            NetworkManager.OnClientConnectedCallback += OnClientConnected;
        Debug.Log("[Mạng] WorldSync: " + sceneEnemies.Count + " quái trong scene" + (IsServer ? "" : " (con rối)"));
        var names = new System.Text.StringBuilder("[Mạng] Thứ tự quái:");
        for (int i = 0; i < sceneEnemies.Count; i++) names.Append(" " + i + "=" + sceneEnemies[i].name);
        Debug.Log(names.ToString());
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
        if (NetworkManager != null) NetworkManager.OnClientConnectedCallback -= OnClientConnected;
    }

    // ===================== MÃ QUÁI =====================

    /// <summary>Mã của con quái (giống nhau trên mọi máy); -1 = không biết con này.</summary>
    public int IdOf(TrainingDummy e)
    {
        if (e == null || sceneEnemies == null) return -1;
        int i = sceneEnemies.IndexOf(e);
        if (i >= 0) return i;
        foreach (var kv in summons) if (kv.Value == e) return kv.Key;
        return -1;
    }

    /// <summary>Con quái có mã id trên máy này (null = không có / đã bị xóa).</summary>
    public TrainingDummy Get(ushort id)
    {
        if (id < SummonIdStart) return sceneEnemies != null && id < sceneEnemies.Count ? sceneEnemies[id] : null;
        return summons.TryGetValue(id, out var e) ? e : null;
    }

    // ===================== HOST: GỬI TRẠNG THÁI + THEO DÕI QUÁI ĐƯỢC GỌI RA =====================

    void Update()
    {
        if (!IsSpawned || !IsServer || sceneEnemies == null) return;
        if (NetworkManager == null || !NetworkManager.IsListening || NetworkManager.ShutdownInProgress) return;   // đang đóng phòng: không gửi tin nữa
        TrackSummons();
        UpdateRestVotes();   // tượng Phật: bỏ phiếu nghỉ (WorldSync.Items.cs)
        if (NetworkManager.ConnectedClientsIds.Count <= 1) return;   // chưa có khách: không cần gửi
        if (Time.unscaledTime < nextSend) return;
        nextSend = Time.unscaledTime + 1f / Mathf.Max(1f, sendRate);

        // Gom mọi con (scene + được gọi ra) rồi chia thành nhiều gói nhỏ
        // (gói "không đảm bảo" - mất thì thôi, gói sau sẽ tới - không được quá lớn)
        var all = new List<EnemySnapshot>(sceneEnemies.Count + summons.Count);
        for (int i = 0; i < sceneEnemies.Count; i++)
            if (sceneEnemies[i] != null) all.Add(sceneEnemies[i].WriteSnapshot((ushort)i));
        foreach (var kv in summons)
            if (kv.Value != null) all.Add(kv.Value.WriteSnapshot(kv.Key));
        for (int start = 0; start < all.Count; start += enemiesPerPacket)
            EnemiesRpc(all.GetRange(start, Mathf.Min(enemiesPerPacket, all.Count - start)).ToArray());
    }

    // Host: phát hiện quái mới được gọi ra (isSummon) -> cấp mã + báo khách tạo; quái đã bị xóa -> báo khách xóa
    void TrackSummons()
    {
        foreach (var e in TrainingDummy.AllActive)
        {
            if (e == null || !e.isSummon || summons.ContainsValue(e)) continue;
            int prefab = PrefabIndexOf(e);
            if (prefab < 0) { Debug.LogWarning("[Mạng] Quái được gọi ra " + e.name + " không có trong WorldSync.summonPrefabs -> khách không thấy"); e.isSummon = false; continue; }
            ushort id = nextSummonId++;
            summons[id] = e;
            summonPrefabOf[id] = (byte)prefab;
            SpawnSummonRpc(id, (byte)prefab, e.transform.position, e.transform.eulerAngles.y);
        }
        List<ushort> gone = null;
        foreach (var kv in summons)
            if (kv.Value == null) (gone ??= new List<ushort>()).Add(kv.Key);
        if (gone == null) return;
        foreach (var id in gone) { summons.Remove(id); summonPrefabOf.Remove(id); DespawnSummonRpc(id); }
    }

    int PrefabIndexOf(TrainingDummy e)
    {
        if (summonPrefabs == null) return -1;
        string n = e.name.Replace("(Clone)", "").Trim();
        for (int i = 0; i < summonPrefabs.Length; i++)
            if (summonPrefabs[i] != null && summonPrefabs[i].name == n) return i;
        return -1;
    }

    // Khách mới vào giữa chừng: báo lại mọi con đang được gọi ra (khách đã có rồi thì tự bỏ qua)
    void OnClientConnected(ulong clientId)
    {
        if (!IsServer || clientId == NetworkManager.ServerClientId) return;
        SendWorldTo(clientId);   // thế giới của Host: cửa, rương, đồ đã nhặt, đồ dưới đất
        foreach (var kv in summons)
            if (kv.Value != null) SpawnSummonRpc(kv.Key, summonPrefabOf[kv.Key], kv.Value.transform.position, kv.Value.transform.eulerAngles.y);
    }

    [Rpc(SendTo.NotServer)]
    void SpawnSummonRpc(ushort id, byte prefab, Vector3 position, float yaw)
    {
        if (summons.ContainsKey(id) || summonPrefabs == null || prefab >= summonPrefabs.Length || summonPrefabs[prefab] == null) return;
        var go = Instantiate(summonPrefabs[prefab], position, Quaternion.Euler(0f, yaw, 0f));
        var e = go.GetComponent<TrainingDummy>();
        if (e == null) { Destroy(go); return; }
        e.isSummon = true;
        e.BecomePuppet();
        summons[id] = e;
    }

    [Rpc(SendTo.NotServer)]
    void DespawnSummonRpc(ushort id)
    {
        if (summons.TryGetValue(id, out var e) && e != null) Destroy(e.gameObject);
        summons.Remove(id);
    }

    // Host -> mọi khách. Unreliable = nhanh, mất gói không gửi lại (trạng thái liên tục, gói sau thay gói trước).
    [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
    void EnemiesRpc(EnemySnapshot[] snaps)
    {
        if (sceneEnemies == null) return;
        foreach (var s in snaps)
        {
            var e = Get(s.index);
            if (e != null) e.ApplySnapshot(s);
        }
    }

    // ===================== NGƯỜI CHƠI =====================

    /// <summary>Nhân vật (bản trên máy này) của người chơi có mã clientId.</summary>
    static PlayerCombat PlayerOf(ulong clientId)
    {
        foreach (var id in PlayerIdentity.All)
        {
            var no = id.GetComponent<NetworkObject>();
            if (no != null && no.IsSpawned && no.OwnerClientId == clientId) return id.Combat;
        }
        return null;
    }

    /// <summary>Mã người chơi sở hữu nhân vật 'attacker' (không phải người chơi -> coi như Host).</summary>
    static ulong OwnerOf(Transform attacker)
    {
        var no = attacker != null ? attacker.GetComponentInParent<NetworkObject>() : null;
        return no != null && no.IsSpawned ? no.OwnerClientId : Unity.Netcode.NetworkManager.ServerClientId;
    }

    bool HasGuests => IsSpawned && IsServer && NetworkManager.ConnectedClientsIds.Count > 1;

    // ===================== NGƯỜI CHƠI CHÉM TRÚNG QUÁI =====================

    /// <summary>Máy khách: kiếm của mình chém trúng con rối -> nhờ Host tính.</summary>
    public void RequestHit(TrainingDummy e, HitInfo info)
    {
        int id = IdOf(e);
        if (id < 0 || !IsSpawned) { Debug.LogWarning("[Mạng] Không gửi được đòn: quái " + e.name + " mã " + id + ", spawned=" + IsSpawned); return; }
        HitEnemyRpc((ushort)id, info.damage, info.point);
    }

    // Khách -> Host. Reliable (mặc định): đòn đánh không được mất.
    [Rpc(SendTo.Server)]
    void HitEnemyRpc(ushort id, float damage, Vector3 point, RpcParams rpcParams = default)
    {
        var e = Get(id);
        var attacker = PlayerOf(rpcParams.Receive.SenderClientId);
        if (e == null || attacker == null || !e.gameObject.activeInHierarchy)
        {
            Debug.LogWarning("[Mạng] Bỏ qua đòn của người chơi " + rpcParams.Receive.SenderClientId + ": quái mã " + id +
                             (e == null ? " không có" : e.gameObject.activeInHierarchy ? "" : " đang ẩn") + (attacker == null ? ", không tìm thấy nhân vật người chém" : ""));
            return;
        }

        // Làm y như khi người chơi máy Host chém trúng (PlayerCombat.HandleWeaponHit), chỉ khác người chém là khách
        var result = e.TakeHit(new HitInfo { attacker = attacker.transform, damage = damage, point = point });
        if (result == HitResult.Hit) HitFeedback.Play(HitFeedback.Kind.Hit, point, attacker.transform, e.transform);
        Noise.Emit(point, attacker.combatNoise);
        PostureRules.Apply(attacker, e, result);
        Health.ApplyHit(e, result, damage);
    }

    /// <summary>Host: quái vừa trúng đòn (của bất kỳ ai) -> các khách khác hiện tia máu / tiếng chém.</summary>
    public void OnEnemyHit(TrainingDummy e, HitInfo info)
    {
        if (!HasGuests) return;
        int id = IdOf(e);
        if (id < 0) return;
        ulong attacker = OwnerOf(info.attacker);
        HitFxRpc((ushort)id, info.point, (byte)HitFeedback.Kind.Hit, attacker, attacker);
    }

    // ===================== QUÁI ĐÁNH TRÚNG NGƯỜI CHƠI =====================
    // Máy NGƯỜI BỊ ĐÁNH tự quyết đỡ / parry / né / dính đòn (theo đúng cái mình nhìn thấy), tự trừ máu / posture của mình,
    // rồi báo Host để Host xử lý phía quái (bị parry thì khựng + mất posture) và cho người khác thấy tia lửa / máu.

    /// <summary>Khách: con rối vừa đánh trúng nhân vật của mình với kết quả 'result'.</summary>
    public void ReportEnemyHitPlayer(TrainingDummy e, HitResult result, Vector3 point)
    {
        int id = IdOf(e);
        if (id < 0 || !IsSpawned) return;
        EnemyHitPlayerRpc((ushort)id, (byte)result, point);
    }

    [Rpc(SendTo.Server)]
    void EnemyHitPlayerRpc(ushort id, byte result, Vector3 point, RpcParams rpcParams = default)
    {
        var e = Get(id);
        if (e == null) return;
        ulong victim = rpcParams.Receive.SenderClientId;
        var player = PlayerOf(victim);
        var r = (HitResult)result;
        e.OnRemoteHitResult(player, r);

        if (!KindOf(r, out var kind)) return;   // né được: không có hiệu ứng
        HitFeedback.Play(kind, point, e.transform, player != null ? player.transform : null);   // Host thấy
        HitFxRpc(id, point, (byte)kind, victim, victim);                                         // các khách khác thấy
    }

    static bool KindOf(HitResult r, out HitFeedback.Kind kind)
    {
        kind = HitFeedback.Kind.Hit;
        switch (r)
        {
            case HitResult.Hit: return true;
            case HitResult.Blocked: kind = HitFeedback.Kind.Block; return true;
            case HitResult.Parried: kind = HitFeedback.Kind.Parry; return true;
            default: return false;
        }
    }

    // Host -> các khách: hiện hiệu ứng va chạm giữa quái mã 'id' và người chơi 'playerClient'.
    // Người 'excludeClient' (người chém / người bị đánh) đã tự hiện trên máy họ rồi -> bỏ qua.
    [Rpc(SendTo.NotServer)]
    void HitFxRpc(ushort id, Vector3 point, byte kind, ulong playerClient, ulong excludeClient)
    {
        if (NetworkManager.LocalClientId == excludeClient) return;
        var e = Get(id);
        if (e == null) return;
        var player = PlayerOf(playerClient);
        HitFeedback.Play((HitFeedback.Kind)kind, point, player != null ? player.transform : null, e.transform);
    }

    // ===================== GẦM / TRU, CHỚP ĐỎ CẢNH BÁO =====================

    /// <summary>Host: quái vừa gầm -> khách tự gầm trên máy mình (khói, rung camera, nhân vật của khách bị vỡ thế nếu trong tầm).</summary>
    public void OnRoar(TrainingDummy e, Vector3 center, float radius)
    {
        if (!HasGuests) return;
        int id = IdOf(e);
        if (id >= 0) RoarRpc((ushort)id, center, radius);
    }

    [Rpc(SendTo.NotServer)]
    void RoarRpc(ushort id, Vector3 center, float radius)
    {
        var e = Get(id);
        Roar.Do(center, radius, e != null ? e.roarEffect : null);   // khách: chỉ nhân vật của mình bị ảnh hưởng
    }

    /// <summary>Host: quái vừa chớp đỏ báo đòn không đỡ được -> khách cũng thấy.</summary>
    public void OnWarning(TrainingDummy e)
    {
        if (!HasGuests) return;
        int id = IdOf(e);
        if (id >= 0) WarningRpc((ushort)id);
    }

    [Rpc(SendTo.NotServer)]
    void WarningRpc(ushort id)
    {
        var e = Get(id);
        if (e != null) e.ShowUnblockableWarning();
    }

    // ===================== KẾT LIỄU / ÁM SÁT (khách xin, Host duyệt) =====================

    /// <summary>Khách: bắt đầu ám sát con rối -> xin Host giữ nó đứng yên.</summary>
    public void RequestGrab(TrainingDummy e, float duration)
    {
        int id = IdOf(e);
        if (id >= 0 && IsSpawned) GrabRpc((ushort)id, duration);
    }

    [Rpc(SendTo.Server)]
    void GrabRpc(ushort id, float duration, RpcParams rpcParams = default)
    {
        var e = Get(id);
        if (e == null || e.IsDead) return;
        // Host duyệt: chỉ tóm được khi quái chưa phát hiện ai (người khác đã làm nó cảnh giác thì thôi)
        if (!e.IsAlerted) e.GrabForStealthKill(duration);
        else Debug.Log("[Mạng] Không cho ám sát " + e.name + ": nó đã cảnh giác");
    }

    /// <summary>Khách: tới lúc kiếm đâm vào (kết liễu / ám sát) -> xin Host cho quái chết.</summary>
    public void RequestDeathblow(TrainingDummy e)
    {
        int id = IdOf(e);
        if (id >= 0 && IsSpawned) DeathblowRpc((ushort)id);
    }

    [Rpc(SendTo.Server)]
    void DeathblowRpc(ushort id, RpcParams rpcParams = default)
    {
        var e = Get(id);
        var player = PlayerOf(rpcParams.Receive.SenderClientId);
        if (e == null || e.IsDead) return;
        // Host duyệt: đang vỡ thế (kết liễu) hoặc đang bị tóm (ám sát). Người khác vừa kết liễu trước -> đã chết, bỏ qua.
        if (!e.CanBeDeathblowed && !e.IsGrabbed) { Debug.Log("[Mạng] Không cho kết liễu " + e.name + ": không còn vỡ thế / bị tóm"); return; }
        e.ReceiveDeathblow(player != null ? player.transform : null);
        HitFeedback.Play(HitFeedback.Kind.Deathblow, e.transform.position + Vector3.up * 1.3f, player != null ? player.transform : null, e.transform);   // Host thấy
    }

    /// <summary>Host: quái vừa bị kết liễu (bởi bất kỳ ai) -> các khách khác thấy hiệu ứng kết liễu.</summary>
    public void OnDeathblow(TrainingDummy e, Transform attacker)
    {
        if (!HasGuests) return;
        int id = IdOf(e);
        if (id < 0) return;
        ulong who = OwnerOf(attacker);
        HitFxRpc((ushort)id, e.transform.position + Vector3.up * 1.3f, (byte)HitFeedback.Kind.Deathblow, who, who);
    }
}
