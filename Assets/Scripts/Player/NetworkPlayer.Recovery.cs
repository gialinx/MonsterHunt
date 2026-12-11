using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// BẢN GHI TẠM của khách (người dùng chốt 25/11): khách bị out (rớt mạng, tắt ngang, hay tự rời phòng) rồi vào lại
/// CÙNG PHÒNG thì nhận lại túi đồ, máu, mana, trạng thái ngã / ma như lúc rời đi.
///
///   - Bản ghi nằm trong RAM của Host (không ghi file), mất khi Host đóng phòng.
///   - Khách vào phòng: gửi mã nhân vật + số lần lưu (CharacterData.characterId / saveCount) + túi đồ hiện tại.
///   - Mỗi lần túi đồ thay đổi (nhặt, dùng, thả, mở rương, nhận chìa...) khách gửi CẢ túi lên Host.
///     Máu / mana / ngã / ma thì Host vốn đã nhận liên tục (thanh đồng đội, NetworkPlayer.Death) -> chỉ việc chép lại.
///   - Vào lại: đúng mã nhân vật + số lần lưu KHÔNG đổi (khách chưa lưu ở đâu khác kể từ đó) -> cấp lại bản ghi tạm.
///     Số lần lưu khác -> bản ghi cũ, bỏ.
///   - Khách vào phòng (lần đầu hay vào lại) đều được phát đủ chìa khóa (KeyItem) mà Host đang có.
/// </summary>
public partial class NetworkPlayer
{
    class TempRecord
    {
        public int baseSaveCount;     // số lần lưu của nhân vật lúc bản ghi này còn đúng
        public string items, quick;   // túi đồ đã gói (Inventory.PackItems / PackQuick)
        public float health, mana;
        public bool hasBars;          // đã nhận được máu / mana chưa
        public Life life;
        public byte downLeft;
    }

    // Host: bản ghi tạm của mọi nhân vật khách trong phiên, theo mã nhân vật
    static readonly Dictionary<string, TempRecord> records = new Dictionary<string, TempRecord>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRecovery() => records.Clear();

    /// <summary>Mở phòng mới: bỏ hết bản ghi tạm của phòng trước.</summary>
    public static void ClearRecovery() => records.Clear();

    // Host: con rối này là nhân vật mã nào (khách đã báo)
    string recordId;
    TempRecord Record => recordId != null && records.TryGetValue(recordId, out var r) ? r : null;

    // Máy khách (chủ nhân vật): gửi túi đồ khi đổi
    Inventory ownInventory;
    bool inventoryDirty;
    float nextInventorySend;
    int sentSaveCount = -1;
    // Khôi phục trạng thái "ngã": còn bao nhiêu giây chờ cứu (0 = dùng downTime như thường)
    float restoreDownLeft;

    // ===================== MÁY KHÁCH =====================

    /// <summary>Gọi trong OnNetworkSpawn khi đây là nhân vật của mình trên máy khách.</summary>
    void StartRecoveryOwner()
    {
        ownInventory = GetComponent<Inventory>();
        if (ownInventory == null) return;
        ownInventory.OnChanged += MarkInventoryDirty;
        string id = SaveSystem.EnsureCharacterId();
        sentSaveCount = SaveSystem.CharacterSaveCount;
        HelloRpc(id, sentSaveCount, ownInventory.PackItems(), ownInventory.PackQuick());
    }

    void StopRecoveryOwner()
    {
        if (ownInventory != null) ownInventory.OnChanged -= MarkInventoryDirty;
    }

    void MarkInventoryDirty() => inventoryDirty = true;

    void UpdateRecovery()
    {
        if (IsOwner)
        {
            if (IsServer || ownInventory == null) return;
            int sc = SaveSystem.CharacterSaveCount;
            if (sc != sentSaveCount) inventoryDirty = true;   // vừa lưu ở tượng -> báo Host số lần lưu mới
            if (!inventoryDirty || Time.unscaledTime < nextInventorySend) return;
            inventoryDirty = false;
            nextInventorySend = Time.unscaledTime + 0.3f;     // gộp nhiều thay đổi liền nhau thành 1 gói
            sentSaveCount = sc;
            InventoryRpc(sc, ownInventory.PackItems(), ownInventory.PackQuick());
        }
        else if (IsServer)
        {
            // Host: chép máu / mana / ngã / ma mới nhất của khách vào bản ghi (đã có sẵn qua NetworkVariable)
            var r = Record;
            if (r == null) return;
            var b = bars.Value;
            if (b.maxHealth > 0f) { r.health = b.health; r.mana = b.mana; r.hasBars = true; }
            r.life = LifeState;
            r.downLeft = downLeft.Value;
        }
    }

    // ===================== HOST NHẬN =====================

    [Rpc(SendTo.Server)]
    void HelloRpc(string characterId, int saveCount, string items, string quick)
    {
        recordId = characterId;
        if (records.TryGetValue(characterId, out var r) && r.baseSaveCount == saveCount)
        {
            Debug.Log("[Mạng] Nhân vật " + (characterId.Length > 6 ? characterId.Substring(0, 6) : characterId) + " vào lại -> cấp lại bản ghi tạm");
            RestoreRpc(r.items, r.quick, r.hasBars, r.health, r.mana, (byte)r.life, r.downLeft);
        }
        else
        {
            records[characterId] = new TempRecord { baseSaveCount = saveCount, items = items, quick = quick };
        }
        // Chìa khóa của thế giới này: ai vào phòng cũng được phát đủ
        var hostInv = Inventory.Instance;
        if (hostInv != null) KeyItemsRpc(hostInv.PackKeyItems());
    }

    [Rpc(SendTo.Server)]
    void InventoryRpc(int saveCount, string items, string quick)
    {
        var r = Record;
        if (r == null) return;
        r.baseSaveCount = saveCount;
        r.items = items;
        r.quick = quick;
    }

    // ===================== MÁY KHÁCH NHẬN =====================

    [Rpc(SendTo.Owner)]
    void RestoreRpc(string items, string quick, bool hasBars, float health, float manaValue, byte lifeState, byte left)
    {
        if (hp == null) hp = GetComponent<Health>();
        if (mana == null) mana = GetComponent<Mana>();
        if (combat == null) combat = GetComponent<PlayerCombat>();
        if (ownInventory != null) ownInventory.ApplyPacked(items, quick);
        var l = (Life)lifeState;
        if (hasBars)
        {
            if (mana != null) mana.Current = Mathf.Clamp(manaValue, 0f, mana.maxMana);
            if (hp != null && l == Life.Alive && health > 0f) hp.Current = Mathf.Min(health, hp.maxHealth);
        }
        if (l == Life.Downed && hp != null && combat != null)
        {
            // Ngã lại, đồng hồ chờ cứu đếm tiếp từ chỗ cũ (UpdateOwnLife thấy Dead -> Downed, dùng restoreDownLeft)
            restoreDownLeft = Mathf.Max(1f, left);
            hp.Kill();
        }
        else if (l == Life.Ghost && combat != null)
        {
            SetLife(Life.Ghost);
        }
        sentSaveCount = SaveSystem.CharacterSaveCount;
        inventoryDirty = true;   // báo lại Host túi đồ sau khi khôi phục
        ItemHUD.Toast("Đã khôi phục túi đồ + trạng thái từ lần vào phòng trước");
    }

    [Rpc(SendTo.Owner)]
    void KeyItemsRpc(string keys)
    {
        if (ownInventory != null) ownInventory.AddMissing(keys);
    }
}
