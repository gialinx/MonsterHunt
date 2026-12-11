using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// (partial của WorldSync) ĐỒ VẬT TRONG THẾ GIỚI khi chơi chung: item dưới đất, rương, cửa.
/// Thế giới là của HOST: mọi việc nhặt / mở / thả đều XIN Host, Host quyết rồi báo mọi máy.
/// (Chơi 1 mình cũng chạy y như vậy, chỉ là "xin" chính mình.)
///
///   - Item đặt sẵn trong scene: mã = ItemPickup.Id (tên + vị trí, giống nhau trên mọi máy).
///   - Đồ thả / quái rơi / rương văng ra: Host cấp mã số (netId), báo mọi máy tạo / xóa.
///   - Hai người cùng nhặt một món: người xin trước được, người sau nhận "Đã có người nhặt".
///   - KeyItem (chìa khóa): một người nhặt thì CẢ PHÒNG cùng nhận.
///   - Khách vào giữa chừng: Host gửi thế giới của mình (cửa đã mở khóa, rương đã mở, đồ đã nhặt,
///     cửa đang mở, đồ đang nằm dưới đất). Máy khách bỏ thế giới riêng, dùng của Host (không ghi vào save khách).
/// </summary>
public partial class WorldSync
{
    /// <summary>Đang có WorldSync chạy -> đồ vật đi qua Host (Door / Chest / ItemPickup hỏi cái này).</summary>
    public static bool Routes => Instance != null && Instance.IsSpawned;

    readonly Dictionary<string, ItemPickup> scenePickups = new Dictionary<string, ItemPickup>();
    readonly Dictionary<string, Chest> chests = new Dictionary<string, Chest>();
    readonly Dictionary<string, Door> doors = new Dictionary<string, Door>();
    readonly Dictionary<int, ItemPickup> drops = new Dictionary<int, ItemPickup>();
    int nextDropId = 1;

    void SetupWorldItems()
    {
        scenePickups.Clear(); chests.Clear(); doors.Clear(); drops.Clear();
        foreach (var p in FindObjectsByType<ItemPickup>(FindObjectsInactive.Include))
        {
            if (p.dropped) continue;
            if (scenePickups.ContainsKey(p.Id)) Debug.LogWarning("[Mạng] Trùng mã item " + p.Id + " -> điền pickupId riêng cho nó");
            scenePickups[p.Id] = p;
        }
        foreach (var c in FindObjectsByType<Chest>(FindObjectsInactive.Include))
        {
            if (chests.ContainsKey(c.chestId)) Debug.LogWarning("[Mạng] Trùng mã rương " + c.chestId);
            chests[c.chestId] = c;
        }
        foreach (var d in FindObjectsByType<Door>(FindObjectsInactive.Include))
        {
            if (doors.ContainsKey(d.doorId)) Debug.LogWarning("[Mạng] Trùng mã cửa " + d.doorId);
            doors[d.doorId] = d;
        }
        Debug.Log("[Mạng] Đồ vật: " + scenePickups.Count + " item, " + chests.Count + " rương, " + doors.Count + " cửa");
    }

    static string LocalName(ulong client) => client == Unity.Netcode.NetworkManager.ServerClientId ? "Host" : "Khách " + client;

    // ===================== KHÁCH VÀO GIỮA CHỪNG: GỬI THẾ GIỚI =====================

    void SendWorldTo(ulong clientId)
    {
        WorldStateRpc(WorldState.Pack(0), WorldState.Pack(1), WorldState.Pack(2), WorldState.Pack(3), RpcTarget.Single(clientId, RpcTargetUse.Temp));
        if (Checkpoint.Current != null) SpawnCheckpointRpc(Checkpoint.Current.checkpointId, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        foreach (var kv in doors)
            if (kv.Value != null && (kv.Value.IsOpen || kv.Value.IsUnlocked))
                DoorRpc(kv.Key, kv.Value.IsUnlocked, kv.Value.IsOpen, kv.Value.TargetAngle, true, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        foreach (var kv in drops)
            if (kv.Value != null)
            {
                Vector3 p = kv.Value.transform.position;
                DropSpawnRpc(kv.Key, kv.Value.item.Id, p, p, kv.Value.loot, 0f, 0f, RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void WorldStateRpc(string doorsPacked, string chestsPacked, string pickedPacked, string bossesPacked, RpcParams rpcParams)
    {
        WorldState.ApplyFromHost(doorsPacked, chestsPacked, pickedPacked, bossesPacked);
        foreach (var p in scenePickups.Values) if (p != null) p.RefreshFromWorld();
        foreach (var c in chests.Values) if (c != null) c.RefreshFromWorld();
        foreach (var d in doors.Values) if (d != null) d.RefreshFromWorld();
        Debug.Log("[Mạng] Đã nhận thế giới của Host");
    }

    // ===================== NHẶT ĐỒ =====================

    /// <summary>Người chơi máy mình nhặt xong 'p' (tay đã chạm đồ) -> xin Host.</summary>
    public void RequestPickup(ItemPickup p)
    {
        string sceneId = p.netId >= 0 ? "" : p.Id;
        if (IsServer) ServerPickup(sceneId, p.netId, NetworkManager.LocalClientId);
        else PickupRpc(sceneId, p.netId);
    }

    [Rpc(SendTo.Server)]
    void PickupRpc(string sceneId, int dropId, RpcParams rpcParams = default) =>
        ServerPickup(sceneId, dropId, rpcParams.Receive.SenderClientId);

    void ServerPickup(string sceneId, int dropId, ulong client)
    {
        ItemData item; int count;
        if (dropId >= 0)
        {
            if (!drops.TryGetValue(dropId, out var d) || d == null) { PickupDeniedRpc(RpcTarget.Single(client, RpcTargetUse.Temp)); return; }
            item = d.item; count = d.count;
            RemoveDrop(dropId);
        }
        else
        {
            if (!scenePickups.TryGetValue(sceneId, out var p) || p == null || WorldState.IsPicked(sceneId))
            { PickupDeniedRpc(RpcTarget.Single(client, RpcTargetUse.Temp)); return; }
            item = p.item; count = p.count;
            WorldState.MarkPicked(sceneId);
            p.gameObject.SetActive(false);
            PickupGoneRpc(sceneId);
        }
        if (item == null) return;
        // Chìa khóa: cả phòng cùng nhận. Đồ khác: chỉ người nhặt.
        if (item.category == ItemCategory.KeyItem) GrantRpc(item.Id, count, client, RpcTarget.Everyone);
        else GrantRpc(item.Id, count, client, RpcTarget.Single(client, RpcTargetUse.Temp));
    }

    [Rpc(SendTo.NotServer)]
    void PickupGoneRpc(string sceneId)
    {
        WorldState.MarkPicked(sceneId);
        if (scenePickups.TryGetValue(sceneId, out var p) && p != null) p.gameObject.SetActive(false);
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void PickupDeniedRpc(RpcParams rpcParams) => ItemHUD.Toast("Đã có người nhặt mất");

    [Rpc(SendTo.SpecifiedInParams)]
    void GrantRpc(string itemId, int count, ulong picker, RpcParams rpcParams)
    {
        var item = ItemDatabase.Get(itemId);
        var inv = Inventory.Instance;
        if (item == null || inv == null) return;
        bool mine = picker == NetworkManager.LocalClientId;
        if (!mine && inv.Count(item) > 0) return;   // chìa đồng đội nhặt mà mình đã có rồi
        if (inv.Add(item, count))
            ItemHUD.Toast(mine ? "Nhặt được  " + item.displayName + (count > 1 ? " x" + count : "")
                               : LocalName(picker) + " nhặt được  " + item.displayName + "  ·  cả nhóm cùng có");
        else if (mine && PlayerIdentity.Local != null)
        {
            // Lỡ đầy túi trong lúc chờ Host -> trả lại xuống đất
            ItemHUD.Toast("Túi đồ đã đầy");
            for (int i = 0; i < count; i++) RequestDrop(item, PlayerIdentity.Local.transform.position);
        }
    }

    // ===================== ĐỒ THẢ / QUÁI RƠI / RƯƠNG VĂNG RA =====================

    /// <summary>Người chơi máy mình thả 1 món xuống đất (đã bỏ khỏi túi) -> nhờ Host tạo.</summary>
    public void RequestDrop(ItemData item, Vector3 position)
    {
        if (IsServer) SpawnDrop(item, position, position, false);
        else DropRequestRpc(item.Id, position);
    }

    [Rpc(SendTo.Server)]
    void DropRequestRpc(string itemId, Vector3 position)
    {
        var item = ItemDatabase.Get(itemId);
        if (item != null) SpawnDrop(item, position, position, false);
    }

    /// <summary>HOST: tạo 1 món dưới đất trên mọi máy (bay vòng cung from -> to nếu flyTime > 0).</summary>
    public void SpawnDrop(ItemData item, Vector3 from, Vector3 to, bool loot, float flyHeight = 0f, float flyTime = 0f)
    {
        if (!IsServer || item == null) return;
        int id = nextDropId++;
        CreateDrop(id, item, from, to, loot, flyHeight, flyTime);
        DropSpawnRpc(id, item.Id, from, to, loot, flyHeight, flyTime, RpcTarget.NotServer);
    }

    void CreateDrop(int id, ItemData item, Vector3 from, Vector3 to, bool loot, float flyHeight, float flyTime)
    {
        if (drops.ContainsKey(id)) return;
        var p = ItemPickup.SpawnAt(item, from, loot);
        p.netId = id;
        drops[id] = p;
        p.FlyTo(from, to, flyHeight, flyTime);
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void DropSpawnRpc(int id, string itemId, Vector3 from, Vector3 to, bool loot, float flyHeight, float flyTime, RpcParams rpcParams)
    {
        var item = ItemDatabase.Get(itemId);
        if (item != null) CreateDrop(id, item, from, to, loot, flyHeight, flyTime);
    }

    void RemoveDrop(int id)
    {
        if (drops.TryGetValue(id, out var p) && p != null) Destroy(p.gameObject);
        drops.Remove(id);
        if (IsServer) DropGoneRpc(id);
    }

    [Rpc(SendTo.NotServer)]
    void DropGoneRpc(int id) => RemoveDrop(id);

    /// <summary>HOST: quái sống lại -> xóa đồ quái rơi lần trước trên mọi máy.</summary>
    public void ClearLoot()
    {
        if (!IsServer) return;
        var ids = new List<int>();
        foreach (var kv in drops) if (kv.Value == null || kv.Value.loot) ids.Add(kv.Key);
        foreach (var id in ids) RemoveDrop(id);
    }

    // ===================== RƯƠNG =====================

    public void RequestChest(Chest c, Vector3 playerPos)
    {
        if (IsServer) ServerChest(c.chestId, playerPos);
        else ChestRpc(c.chestId, playerPos);
    }

    [Rpc(SendTo.Server)]
    void ChestRpc(string id, Vector3 playerPos) => ServerChest(id, playerPos);

    void ServerChest(string id, Vector3 playerPos)
    {
        if (!chests.TryGetValue(id, out var c) || c == null || c.LootGiven) return;   // người khác mở trước rồi
        c.ServerOpen(playerPos);   // nắp bật + đồ văng ra (SpawnDrop)
        ChestOpenRpc(id);
    }

    [Rpc(SendTo.NotServer)]
    void ChestOpenRpc(string id)
    {
        if (chests.TryGetValue(id, out var c) && c != null) c.PlayLid();   // người mở đã tự bật nắp thì bỏ qua
    }

    // ===================== CỬA =====================

    public void RequestDoor(Door d, bool unlock, Vector3 playerPos)
    {
        if (IsServer) ServerDoor(d.doorId, unlock, playerPos);
        else DoorRequestRpc(d.doorId, unlock, playerPos);
    }

    [Rpc(SendTo.Server)]
    void DoorRequestRpc(string id, bool unlock, Vector3 playerPos) => ServerDoor(id, unlock, playerPos);

    void ServerDoor(string id, bool unlock, Vector3 playerPos)
    {
        if (!doors.TryGetValue(id, out var d) || d == null) return;
        d.ServerAct(unlock, playerPos);
        DoorRpc(id, d.IsUnlocked, d.IsOpen, d.TargetAngle, false, RpcTarget.NotServer);
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void DoorRpc(string id, bool unlocked, bool open, float angle, bool snap, RpcParams rpcParams)
    {
        if (doors.TryGetValue(id, out var d) && d != null) d.ApplyNet(unlocked, open, angle, snap);
    }

    // ===================== TƯỢNG PHẬT: CẢ PHÒNG BỎ PHIẾU NGHỈ =====================
    // Mỗi người tự bấm nghỉ ở tượng = "sẵn sàng" (bấm lại = hủy). Mọi người còn sống đều sẵn sàng ở CÙNG một tượng
    // thì cả phòng cùng nghỉ. Ai đi xa tượng / chết thì tự mất phiếu. (Người tới tượng mà chưa muốn lưu thì cứ không bấm.)

    readonly Dictionary<ulong, string> restVotes = new Dictionary<ulong, string>();   // người chơi -> mã tượng đã bấm
    float nextVoteCheck;

    /// <summary>Người chơi máy mình bấm / hủy nghỉ ở tượng cp.</summary>
    public void RequestRestVote(Checkpoint cp, bool ready)
    {
        if (IsServer) ServerVote(cp.checkpointId, NetworkManager.LocalClientId, ready);
        else RestVoteRpc(cp.checkpointId, ready);
    }

    [Rpc(SendTo.Server)]
    void RestVoteRpc(string id, bool ready, RpcParams rpcParams = default) => ServerVote(id, rpcParams.Receive.SenderClientId, ready);

    void ServerVote(string id, ulong client, bool ready)
    {
        var cp = Checkpoint.Find(id);
        if (cp == null) return;
        if (ready)
        {
            // Host kiểm tra lại bằng vị trí quái thật trên máy Host
            string why = cp.ChaseBlockedReason(cp.transform.position);
            if (why != null) { RestDeniedRpc(why, RpcTarget.Single(client, RpcTargetUse.Temp)); BroadcastVotes(id, client, false); return; }
            restVotes[client] = id;
        }
        else restVotes.Remove(client);
        BroadcastVotes(id, client, ready);
        TryStartRest(id);
    }

    // Host: mỗi 0.25s bỏ phiếu của người đã đi xa tượng / đã chết / đã rời phòng; đủ phiếu thì nghỉ
    void UpdateRestVotes()
    {
        if (restVotes.Count == 0 || Time.unscaledTime < nextVoteCheck) return;
        nextVoteCheck = Time.unscaledTime + 0.25f;
        List<ulong> drop = null;
        foreach (var kv in restVotes)
        {
            var p = PlayerOf(kv.Key);
            var cp = Checkpoint.Find(kv.Value);
            bool keep = p != null && cp != null && !p.IsDead && cp.IsNear(p.transform.position, 1f);
            if (!keep) (drop ??= new List<ulong>()).Add(kv.Key);
        }
        if (drop == null) return;
        foreach (var c in drop)
        {
            string id = restVotes[c];
            restVotes.Remove(c);
            BroadcastVotes(id, c, false);
            TryStartRest(id);   // người rời phòng / chết -> có thể những người còn lại đã đủ
        }
    }

    // Đếm người chơi còn sống (theo nhân vật đang có trên máy Host)
    static List<ulong> AlivePlayers()
    {
        var list = new List<ulong>();
        foreach (var id in PlayerIdentity.All)
        {
            var no = id.GetComponent<NetworkObject>();
            if (no == null || !no.IsSpawned || id.Combat == null || id.Combat.IsDead) continue;
            list.Add(no.OwnerClientId);
        }
        return list;
    }

    void TryStartRest(string id)
    {
        var alive = AlivePlayers();
        if (alive.Count == 0) return;
        foreach (var c in alive)
            if (!restVotes.TryGetValue(c, out var v) || v != id) return;   // còn người chưa bấm ở tượng này
        restVotes.Clear();
        BroadcastVotes(id, NetworkManager.ServerClientId, false, true);
        Debug.Log("[Mạng] Cả phòng nghỉ ở tượng " + id);
        RestRpc(id);
    }

    // Báo mọi máy: những ai đang sẵn sàng ở tượng id (để đổi chữ trên tượng + thông báo)
    void BroadcastVotes(string id, ulong changedBy, bool ready, bool silent = false)
    {
        var ids = new List<ulong>();
        foreach (var kv in restVotes) if (kv.Value == id) ids.Add(kv.Key);
        RestVotesRpc(id, ids.ToArray(), AlivePlayers().Count, changedBy, ready && !silent);
    }

    [Rpc(SendTo.Everyone)]
    void RestVotesRpc(string id, ulong[] readyClients, int total, ulong changedBy, bool announce)
    {
        var cp = Checkpoint.Find(id);
        if (cp == null) return;
        bool mine = System.Array.IndexOf(readyClients, NetworkManager.LocalClientId) >= 0;
        cp.SetVotes(readyClients.Length, total, mine);
        if (announce && changedBy != NetworkManager.LocalClientId && !mine)
            ItemHUD.Toast(LocalName(changedBy) + " muốn nghỉ ở " + cp.displayName + "  (" + readyClients.Length + "/" + total + ")  ·  tới tượng bấm nghỉ");
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void RestDeniedRpc(string why, RpcParams rpcParams) => ItemHUD.Toast(why);

    [Rpc(SendTo.Everyone)]
    void RestRpc(string id)
    {
        var cp = Checkpoint.Find(id);
        if (cp != null) cp.StartGroupRest();
    }

    // Khách vào giữa chừng: nhận tượng hồi sinh của Host
    [Rpc(SendTo.SpecifiedInParams)]
    void SpawnCheckpointRpc(string id, RpcParams rpcParams)
    {
        var cp = Checkpoint.Find(id);
        if (cp != null) cp.ApplyAsSpawn();
    }

    // ===================== CỜ THẾ GIỚI: lối tắt đã mở, boss đã chết =====================
    // Xin Host bật cờ -> Host ghi vào thế giới + báo mọi máy khách (khách vào sau nhận qua WorldStateRpc).

    public void RequestFlag(int kind, string id)
    {
        if (IsServer) ServerFlag(kind, id);
        else FlagRequestRpc(kind, id);
    }

    [Rpc(SendTo.Server)]
    void FlagRequestRpc(int kind, string id) => ServerFlag(kind, id);

    void ServerFlag(int kind, string id)
    {
        WorldState.ApplyFlag(kind, id);
        FlagRpc(kind, id);
    }

    [Rpc(SendTo.NotServer)]
    void FlagRpc(int kind, string id) => WorldState.ApplyFlag(kind, id);
}
