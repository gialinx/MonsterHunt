using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tìm ItemData theo mã (id) khi đọc file save. Tự đọc mọi ItemData trong thư mục Assets/Resources/Items/.
/// </summary>
public static class ItemDatabase
{
    static Dictionary<string, ItemData> map;

    // Project tắt Domain Reload -> dọn mỗi lần bấm Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => map = null;

    static void EnsureLoaded()
    {
        if (map != null) return;
        map = new Dictionary<string, ItemData>();
        foreach (var it in Resources.LoadAll<ItemData>("Items")) map[it.Id] = it;
    }

    public static ItemData Get(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        EnsureLoaded();
        map.TryGetValue(id, out var item);
        return item;
    }

    /// <summary>Mọi item trong Assets/Resources/Items (quái rơi đồ ngẫu nhiên chọn trong đây).</summary>
    public static IEnumerable<ItemData> All { get { EnsureLoaded(); return map.Values; } }
}

/// <summary>
/// Túi đồ của người chơi (gắn lên Player). Giữ danh sách item + số lượng, thanh item nhanh (4 ô)
/// và danh sách những món đã nhặt dưới đất (để nhặt rồi thì không xuất hiện lại).
/// Lưu / đọc: đồ thường ở file nhân vật, KeyItem ở file thế giới (SaveSystem); lưu mỗi lần nghỉ ở tượng Phật (xem Checkpoint), đọc lúc vào game.
/// </summary>
public class Inventory : MonoBehaviour
{
    public const int QuickSlots = 4;

    [Serializable]
    public class Stack
    {
        public ItemData item;
        public int count;
    }

    [Header("Túi đồ")]
    [Tooltip("Tối đa bao nhiêu LOẠI item khác nhau")]
    public int maxSlots = 24;
    [Tooltip("Đồ có sẵn khi chơi mới (chưa có save túi đồ)")]
    public List<Stack> startingItems = new List<Stack>();

    /// <summary>Các ô đang có trong túi (có thể có ô số lượng 0 với item nạp lại được, để giữ chỗ trên thanh nhanh).</summary>
    public readonly List<Stack> Items = new List<Stack>();
    /// <summary>Thanh item nhanh: 4 ô, mỗi ô là 1 item (null = trống).</summary>
    public readonly ItemData[] Quick = new ItemData[QuickSlots];
    /// <summary>Ô đang chọn trên thanh nhanh (0..3).</summary>
    public int SelectedQuick { get; private set; }

    /// <summary>Báo khi túi đồ / thanh nhanh thay đổi (UI dùng để vẽ lại).</summary>
    public event Action OnChanged;

    /// <summary>Túi đồ của người chơi MÁY MÌNH (mỗi nhân vật có túi riêng; UI / nhặt đồ dùng túi này).</summary>
    public static Inventory Instance
    {
        get
        {
            var local = PlayerIdentity.Local;
            if (local != null)
            {
                var inv = local.GetComponent<Inventory>();
                if (inv != null) return inv;
            }
            return lastCreated;   // nhân vật không có PlayerIdentity: như trước đây
        }
    }
    static Inventory lastCreated;

    // Những món đặt sẵn dưới đất đã nhặt: thuộc về THẾ GIỚI (WorldState), không thuộc túi đồ.
    // (Chơi chung: đồ trong thế giới của Host thì theo Host.)
    public static bool IsCollected(string pickupId) => WorldState.IsPicked(pickupId);
    public static void MarkCollected(string pickupId) => WorldState.MarkPicked(pickupId);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { lastCreated = null; }

    public ItemData SelectedItem => Quick[SelectedQuick];

    void Awake()
    {
        lastCreated = this;
        LoadFromSave();
    }

    void OnDestroy()
    {
        if (lastCreated == this) lastCreated = null;
    }

    // ===================== THÊM / BỚT =====================

    public int Count(ItemData item)
    {
        foreach (var s in Items) if (s.item == item) return s.count;
        return 0;
    }

    Stack Find(ItemData item)
    {
        foreach (var s in Items) if (s.item == item) return s;
        return null;
    }

    /// <summary>Còn chỗ cho n cái item này không?</summary>
    public bool CanAdd(ItemData item, int n)
    {
        if (item == null || n <= 0) return false;
        var s = Find(item);
        if (s != null) return s.count + n <= item.maxStack;
        return Items.Count < maxSlots && n <= item.maxStack;
    }

    /// <summary>Thêm n cái vào túi. Hết chỗ thì không thêm gì và trả về false.</summary>
    public bool Add(ItemData item, int n = 1)
    {
        if (!CanAdd(item, n)) return false;
        var s = Find(item);
        if (s == null) { s = new Stack { item = item, count = 0 }; Items.Add(s); }
        s.count += n;
        AutoAssignQuick(item);
        OnChanged?.Invoke();
        return true;
    }

    /// <summary>Bớt n cái. Không đủ thì trả về false.</summary>
    public bool Remove(ItemData item, int n = 1)
    {
        var s = Find(item);
        if (s == null || s.count < n) return false;
        s.count -= n;
        if (s.count <= 0 && !item.restockOnRest)
        {
            Items.Remove(s);
            // Hết hẳn thì bỏ khỏi thanh nhanh (item nạp lại được thì giữ chỗ để nghỉ xong dùng tiếp)
            for (int i = 0; i < QuickSlots; i++) if (Quick[i] == item) Quick[i] = null;
        }
        OnChanged?.Invoke();
        return true;
    }

    /// <summary>Item dùng được thì tự xếp vào ô trống đầu tiên của thanh nhanh.</summary>
    void AutoAssignQuick(ItemData item)
    {
        if (!item.IsUsable) return;
        for (int i = 0; i < QuickSlots; i++) if (Quick[i] == item) return;
        for (int i = 0; i < QuickSlots; i++) if (Quick[i] == null) { Quick[i] = item; return; }
    }

    // ===================== THANH NHANH =====================

    public void SelectQuick(int slot)
    {
        if (slot < 0 || slot >= QuickSlots || slot == SelectedQuick) return;
        SelectedQuick = slot;
        OnChanged?.Invoke();
    }

    /// <summary>Chuyển sang ô kế tiếp (+1) hoặc trước đó (-1), bỏ qua ô trống nếu có ô khác có item.</summary>
    public void CycleQuick(int dir)
    {
        if (dir == 0) return;
        for (int step = 1; step <= QuickSlots; step++)
        {
            int i = ((SelectedQuick + dir * step) % QuickSlots + QuickSlots) % QuickSlots;
            if (Quick[i] != null) { SelectedQuick = i; OnChanged?.Invoke(); return; }
        }
    }

    /// <summary>Gán item vào ô thanh nhanh. Item đang nằm ở ô khác thì hai ô đổi chỗ cho nhau.</summary>
    public void AssignQuick(int slot, ItemData item)
    {
        if (slot < 0 || slot >= QuickSlots || item == null || !item.IsUsable) return;
        for (int i = 0; i < QuickSlots; i++)
            if (Quick[i] == item && i != slot) Quick[i] = Quick[slot];
        Quick[slot] = item;
        OnChanged?.Invoke();
    }

    /// <summary>Bỏ item khỏi ô thanh nhanh (vẫn còn trong túi).</summary>
    public void ClearQuick(int slot)
    {
        if (slot < 0 || slot >= QuickSlots || Quick[slot] == null) return;
        Quick[slot] = null;
        OnChanged?.Invoke();
    }

    // ===================== NGHỈ Ở TƯỢNG PHẬT =====================

    /// <summary>Nghỉ ở tượng Phật: bình hồi máu... được nạp lại đầy.</summary>
    public void RestockAtRest()
    {
        bool changed = false;
        foreach (var s in Items)
            if (s.item.restockOnRest && s.count < s.item.restockAmount) { s.count = s.item.restockAmount; changed = true; }
        if (changed) OnChanged?.Invoke();
    }

    // ===================== GỬI QUA MẠNG (bản ghi tạm trên Host, NetworkPlayer.Recovery.cs) =====================
    // Túi đồ gói thành 1 chuỗi: "mã:số;mã:số"; thanh nhanh: "mã|mã|mã|mã" (mã item không chứa : ; |)

    /// <summary>Cả túi đồ (kể cả KeyItem) thành 1 chuỗi.</summary>
    public string PackItems()
    {
        var parts = new List<string>();
        foreach (var s in Items) parts.Add(s.item.Id + ":" + s.count);
        return string.Join(";", parts);
    }

    public string PackQuick()
    {
        var ids = new string[QuickSlots];
        for (int i = 0; i < QuickSlots; i++) ids[i] = Quick[i] != null ? Quick[i].Id : "";
        return string.Join("|", ids);
    }

    /// <summary>Thay cả túi đồ + thanh nhanh bằng bản đã gói (khôi phục bản ghi tạm).</summary>
    public void ApplyPacked(string items, string quick)
    {
        Items.Clear();
        if (!string.IsNullOrEmpty(items))
            foreach (var part in items.Split(';'))
            {
                int colon = part.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(part.Substring(colon + 1), out int n)) continue;
                var item = ItemDatabase.Get(part.Substring(0, colon));
                if (item != null) Items.Add(new Stack { item = item, count = n });
            }
        var q = string.IsNullOrEmpty(quick) ? new string[0] : quick.Split('|');
        for (int i = 0; i < QuickSlots; i++) Quick[i] = i < q.Length ? ItemDatabase.Get(q[i]) : null;
        OnChanged?.Invoke();
    }

    /// <summary>Thêm các item còn thiếu (không báo, không cộng dồn nếu đã có) - dùng cho chìa khóa của thế giới Host.</summary>
    public void AddMissing(string items)
    {
        if (string.IsNullOrEmpty(items)) return;
        foreach (var part in items.Split(';'))
        {
            int colon = part.LastIndexOf(':');
            if (colon <= 0 || !int.TryParse(part.Substring(colon + 1), out int n)) continue;
            var item = ItemDatabase.Get(part.Substring(0, colon));
            if (item != null && Count(item) == 0) Add(item, n);
        }
    }

    /// <summary>Chỉ các KeyItem trong túi, gói thành chuỗi (Host gửi cho khách mới vào).</summary>
    public string PackKeyItems()
    {
        var parts = new List<string>();
        foreach (var s in Items) if (IsKey(s.item) && s.count > 0) parts.Add(s.item.Id + ":" + s.count);
        return string.Join(";", parts);
    }

    // ===================== LƯU / ĐỌC =====================
    // Túi đồ chia 2 chỗ: đồ thường -> file NHÂN VẬT (mang sang mọi phòng);
    // vật phẩm chính (KeyItem: chìa khóa, thư...) -> file THẾ GIỚI (chìa thuộc thế giới, không mang sang phòng bạn bè).

    static bool IsKey(ItemData item) => item != null && item.category == ItemCategory.KeyItem;

    /// <summary>
    /// Ghi túi đồ vào dữ liệu save (Checkpoint gọi trước khi lưu file).
    /// world = null (máy khách): KeyItem đang có là của thế giới Host -> bỏ, không lưu.
    /// </summary>
    public void WriteTo(CharacterData character, WorldData world)
    {
        character.inventorySaved = true;
        character.items.Clear();
        if (world != null) world.keyItems.Clear();
        foreach (var s in Items)
        {
            var saved = new SavedItem { id = s.item.Id, count = s.count };
            if (!IsKey(s.item)) character.items.Add(saved);
            else if (world != null) world.keyItems.Add(saved);
        }
        for (int i = 0; i < QuickSlots; i++)
            character.quickSlots[i] = Quick[i] != null && !IsKey(Quick[i]) ? Quick[i].Id : "";
    }

    void LoadFromSave()
    {
        Items.Clear();
        for (int i = 0; i < QuickSlots; i++) Quick[i] = null;

        var data = SaveSystem.LoadCharacter();
        if (data != null && data.inventorySaved)
        {
            foreach (var si in data.items)
            {
                var item = ItemDatabase.Get(si.id);
                if (item != null && !IsKey(item)) Items.Add(new Stack { item = item, count = si.count });
            }
            if (data.quickSlots != null)
                for (int i = 0; i < QuickSlots && i < data.quickSlots.Length; i++) Quick[i] = ItemDatabase.Get(data.quickSlots[i]);
        }
        else
        {
            // Nhân vật mới: phát đồ khởi đầu (trừ KeyItem: chìa thuộc thế giới)
            foreach (var s in startingItems)
                if (s.item != null && !IsKey(s.item)) Items.Add(new Stack { item = s.item, count = Mathf.Min(s.count, s.item.maxStack) });
            foreach (var s in Items) AutoAssignQuick(s.item);
        }

        // Chủ thế giới (chơi 1 mình / mở phòng): lấy thêm KeyItem đã lưu trong thế giới.
        // Máy khách: đang ở thế giới Host -> không mang chìa của thế giới mình theo.
        if (!NetworkSession.IsGuest)
        {
            var world = SaveSystem.LoadWorld();
            if (world != null && world.keyItems != null)
                foreach (var si in world.keyItems)
                {
                    var item = ItemDatabase.Get(si.id);
                    if (IsKey(item) && Find(item) == null) Items.Add(new Stack { item = item, count = si.count });
                }
        }
        OnChanged?.Invoke();
    }
}
