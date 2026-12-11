using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ghi nhớ trạng thái của THẾ GIỚI: cửa nào đã mở khóa, rương nào đã mở, item đặt sẵn nào đã bị nhặt.
/// Được ghi vào file thế giới (world.json) mỗi lần nghỉ ở tượng Phật, đọc lại mỗi lần vào scene.
/// "static" = dùng chung, Door / Chest / ItemPickup hỏi thẳng WorldState.IsDoorUnlocked(...) mà không cần tham chiếu.
///
/// Chơi chung: thế giới là của HOST. Máy khách vào phòng thì bỏ bản của mình, nhận bản của Host
/// (ApplyFromHost, WorldSync gửi). Khi đó máy khách KHÔNG ghi thế giới này vào save của mình
/// (giữ nguyên thế giới riêng của khách trong file save).
/// </summary>
public static class WorldState
{
    static readonly HashSet<string> unlockedDoors = new HashSet<string>();
    static readonly HashSet<string> openedChests = new HashSet<string>();
    static readonly HashSet<string> pickedUp = new HashSet<string>();
    static readonly HashSet<string> defeatedBosses = new HashSet<string>();
    static bool loaded;
    static bool fromHost;   // đang dùng thế giới của Host (máy khách)

    // Project tắt Domain Reload -> tự dọn mỗi lần bấm Play. Mỗi lần load scene thì đọc lại từ save.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        unlockedDoors.Clear(); openedChests.Clear(); pickedUp.Clear(); defeatedBosses.Clear(); loaded = false; fromHost = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) { loaded = false; fromHost = false; }

    static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        unlockedDoors.Clear(); openedChests.Clear(); pickedUp.Clear(); defeatedBosses.Clear();
        var data = SaveSystem.LoadWorld();
        if (data == null) return;
        if (data.unlockedDoors != null) foreach (var id in data.unlockedDoors) unlockedDoors.Add(id);
        if (data.openedChests != null) foreach (var id in data.openedChests) openedChests.Add(id);
        if (data.pickedUp != null) foreach (var id in data.pickedUp) pickedUp.Add(id);
        if (data.defeatedBosses != null) foreach (var id in data.defeatedBosses) defeatedBosses.Add(id);
    }

    public static bool IsDoorUnlocked(string id) { EnsureLoaded(); return unlockedDoors.Contains(id); }
    public static void MarkDoorUnlocked(string id) { EnsureLoaded(); unlockedDoors.Add(id); }
    public static bool IsChestOpened(string id) { EnsureLoaded(); return openedChests.Contains(id); }
    public static void MarkChestOpened(string id) { EnsureLoaded(); openedChests.Add(id); }
    /// <summary>Item đặt sẵn trong scene (mã ItemPickup.Id) đã bị nhặt chưa.</summary>
    public static bool IsPicked(string id) { EnsureLoaded(); return pickedUp.Contains(id); }
    public static void MarkPicked(string id) { EnsureLoaded(); pickedUp.Add(id); }
    /// <summary>Boss (TrainingDummy.persistentId) đã bị giết: không sống lại khi nghỉ tượng / hồi sinh. Lưu ở lần chạm tượng kế tiếp.</summary>
    public static bool IsBossDefeated(string id) { EnsureLoaded(); return defeatedBosses.Contains(id); }
    public static void MarkBossDefeated(string id) { EnsureLoaded(); defeatedBosses.Add(id); }

    // ===================== CỜ THẾ GIỚI (lối tắt đã mở, boss đã chết) =====================
    /// <summary>Loại cờ: lối tắt (thang thả xuống...; lưu chung danh sách cửa đã mở khóa) / boss đã chết.</summary>
    public const int FlagShortcut = 0, FlagBoss = 1;

    /// <summary>Bật 1 cờ thế giới. Có WorldSync (chơi 1 mình cũng có) thì xin Host để mọi máy cùng biết.</summary>
    public static void RaiseFlag(int kind, string id)
    {
        if (WorldSync.Routes) WorldSync.Instance.RequestFlag(kind, id);
        else ApplyFlag(kind, id);
    }

    /// <summary>Ghi cờ vào thế giới trên máy này (WorldSync gọi khi Host báo).</summary>
    public static void ApplyFlag(int kind, string id)
    {
        if (kind == FlagShortcut) MarkDoorUnlocked(id);
        else if (kind == FlagBoss) MarkBossDefeated(id);
    }

    /// <summary>Ghi vào file thế giới (Checkpoint gọi khi nghỉ ở tượng Phật; máy khách không gọi).</summary>
    public static void WriteTo(WorldData data)
    {
        EnsureLoaded();
        if (fromHost) return;   // máy khách: đây là thế giới của Host, không ghi đè thế giới riêng của mình
        data.unlockedDoors = new List<string>(unlockedDoors);
        data.openedChests = new List<string>(openedChests);
        data.pickedUp = new List<string>(pickedUp);
        data.defeatedBosses = new List<string>(defeatedBosses);
    }

    // ===================== CHƠI CHUNG =====================
    // Gửi qua mạng dạng 1 chuỗi, các mã cách nhau bằng xuống dòng (mã không bao giờ chứa xuống dòng).

    public static string Pack(int which)
    {
        EnsureLoaded();
        var set = which == 0 ? unlockedDoors : which == 1 ? openedChests : which == 2 ? pickedUp : defeatedBosses;
        return string.Join("\n", set);
    }

    /// <summary>Máy khách: thay thế giới của mình bằng thế giới của Host.</summary>
    public static void ApplyFromHost(string doors, string chests, string picked, string bosses)
    {
        loaded = true;
        fromHost = true;
        Fill(unlockedDoors, doors); Fill(openedChests, chests); Fill(pickedUp, picked); Fill(defeatedBosses, bosses);
    }

    static void Fill(HashSet<string> set, string packed)
    {
        set.Clear();
        if (string.IsNullOrEmpty(packed)) return;
        foreach (var id in packed.Split('\n')) if (id.Length > 0) set.Add(id);
    }
}
