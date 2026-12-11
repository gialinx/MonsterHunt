using System;
using System.Collections.Generic;
using System.IO;         // Thư viện đọc/ghi file
using UnityEngine;

/// <summary>
/// File NHÂN VẬT (character.json): mang theo sang MỌI phòng (thế giới của mình hay của bạn bè).
/// Chỉ gồm những thứ thuộc về người chơi: túi đồ, thanh nhanh. Sau này: tên, màu (Bước 4b), cấp, kỹ năng.
/// KHÔNG có vị trí / tượng Phật / chìa khóa: những thứ đó thuộc thế giới (WorldData).
/// [Serializable] = cho phép chuyển object này thành chữ (JSON) và ngược lại.
/// </summary>
[Serializable]
public class CharacterData
{
    // Mã riêng của nhân vật (chuỗi ngẫu nhiên, tạo 1 lần). Vào phòng bạn thì gửi cho Host để nhận ra "đúng nhân vật đó".
    public string characterId;
    // Đã lưu bao nhiêu lần (mỗi lần SaveCharacter +1). Host dùng để biết bản ghi tạm còn mới hơn save không
    // (so số lần lưu chứ không so giờ: đồng hồ 2 máy có thể lệch nhau).
    public int saveCount;
    public string lastSaveTime;
    // Lớp nhân vật (id trong CharacterClasses, vd "Paladin" / "Maze"), chọn lúc New Game. Trống (save cũ) = Paladin.
    public string characterClass;
    // false = chưa từng lưu túi đồ -> phát đồ khởi đầu (Inventory.startingItems)
    public bool inventorySaved;
    // Túi đồ (KHÔNG có KeyItem: chìa khóa / thư... lưu trong thế giới)
    public List<SavedItem> items = new List<SavedItem>();
    // Mã item của 4 ô thanh nhanh ("" = trống)
    public string[] quickSlots = new string[4];
}

/// <summary>
/// File THẾ GIỚI (world.json): chỉ dùng khi mình là chủ thế giới (chơi 1 mình / mở phòng).
/// Vào phòng người khác thì KHÔNG đọc / ghi file này (dùng thế giới của Host).
/// </summary>
[Serializable]
public class WorldData
{
    // "Đánh dấu" đã có tiến trình chơi
    public bool hasProgress;
    // Thời điểm lưu gần nhất
    public string lastSaveTime;
    // Mã tượng Phật nghỉ lần cuối (rỗng = chưa nghỉ ở đâu, xuất hiện ở chỗ bắt đầu màn chơi)
    public string lastCheckpointId;
    // Vật phẩm chính (KeyItem) đang có: thuộc thế giới này, không mang sang phòng bạn bè
    public List<SavedItem> keyItems = new List<SavedItem>();
    // Mã những món đặt sẵn dưới đất đã nhặt (ItemPickup), cửa đã mở khóa (Door), rương đã mở (Chest)
    public List<string> pickedUp = new List<string>();
    public List<string> unlockedDoors = new List<string>();
    public List<string> openedChests = new List<string>();
    // Mã các boss đã bị giết (TrainingDummy.persistentId): không bao giờ sống lại nữa
    public List<string> defeatedBosses = new List<string>();
}

/// <summary>Một loại item khi lưu: mã + số lượng.</summary>
[Serializable]
public class SavedItem
{
    public string id;
    public int count;
}

/// <summary>Thông tin 1 ô save để hiện trong danh sách (màn Load, chọn nhân vật khi vào phòng).</summary>
public class SaveSlotInfo
{
    public string id;            // tên thư mục, vd "Slot2"
    public int number;           // số ô hiện cho người chơi (2)
    public DateTime lastPlayed;  // lần lưu gần nhất (file nhân vật hoặc thế giới)
    public bool hasWorld;        // có thế giới riêng chưa (chỉ chơi ở phòng bạn thì chưa có)
    public string checkpointId;  // tượng Phật đã lưu trong thế giới ("" = chưa nghỉ tượng nào)
    public int itemCount;        // số loại item trong túi (để dễ nhận ra ô)
    public string characterClass; // lớp nhân vật (đã chuẩn hóa, save cũ = Paladin)
}

/// <summary>
/// Đọc/ghi save. Mỗi người chơi có tối đa MaxSlots ô save, mỗi ô = 1 thư mục chứa 2 file:
///   ...\AppData\LocalLow\GiaLInxGames\Sekiro2\Saves\Slot1\character.json  (nhân vật: túi đồ...)
///   ...\AppData\LocalLow\GiaLInxGames\Sekiro2\Saves\Slot1\world.json      (thế giới: tượng Phật, cửa, rương...)
/// Menu chọn ô trước khi vào game (UseSlot): Continue = ô chơi gần nhất, Load = chọn ô, New Game = ô mới,
/// vào phòng bạn = chọn ô có nhân vật mang theo. Vào thẳng scene Game (test) thì tự dùng ô gần nhất.
/// Bản cũ: save.json (1 file) hoặc character.json + world.json ở thư mục gốc -> tự chuyển thành Slot1.
/// "static class" = không cần tạo object, gọi thẳng SaveSystem.LoadWorld(), SaveSystem.SaveCharacter(...).
/// </summary>
public static class SaveSystem
{
    public const int MaxSlots = 5;
    const string CharacterFile = "character.json";
    const string WorldFile = "world.json";
    const string OldFile = "save.json";   // bản cũ (trước Bước 4a)

    static string Root => Application.persistentDataPath;
    static string SlotsDir => Path.Combine(Root, "Saves_p" + TestPlayer);
    static string SlotDir(string id) => Path.Combine(SlotsDir, id);

    /// <summary>Ô save đang dùng (tên thư mục). null = chưa chọn -> tự lấy ô gần nhất.</summary>
    public static string CurrentSlot { get; private set; }

    static bool migrated;

    // Project tắt Domain Reload -> tự dọn mỗi lần bấm Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { CurrentSlot = null; migrated = false; testPlayer = 0; savedCount = -1; }

    // ===================== TẠM ĐỂ TEST NHIỀU NGƯỜI TRÊN 1 MÁY =====================
    // Mọi cửa sổ game trên cùng máy (Multiplayer Play Mode, nhiều bản build) dùng chung thư mục save
    // -> mỗi cửa sổ tự chọn "người chơi số mấy" ở menu, save để riêng: Saves_p1, Saves_p2...
    // Nhớ lựa chọn theo từng cửa sổ (Multiplayer Play Mode: mỗi người chơi ảo là 1 project bản sao, khác dataPath).
    // Bản build: tham số dòng lệnh "-player 2". Sau này bỏ thì đổi SlotsDir về "Saves" (Saves_p1 = save của người dùng).

    public const int MaxTestPlayers = 4;
    static int testPlayer;   // 0 = chưa đọc

    /// <summary>Người chơi số mấy (1..4) khi test nhiều cửa sổ trên 1 máy.</summary>
    public static int TestPlayer
    {
        get
        {
            if (testPlayer == 0) testPlayer = ReadTestPlayer();
            return testPlayer;
        }
    }

    /// <summary>Đổi người chơi (menu chính). Ô save đang chọn bị bỏ, danh sách ô đọc lại theo thư mục mới.</summary>
    public static void SetTestPlayer(int n)
    {
        testPlayer = Mathf.Clamp(n, 1, MaxTestPlayers);
        CurrentSlot = null;
        savedCount = -1;
        migrated = false;
        try { File.WriteAllText(TestPlayerFile, testPlayer.ToString()); } catch (Exception) { }
    }

    static string TestPlayerFile => Path.Combine(Root, "test_player_" + StableHash(Application.dataPath) + ".txt");

    static int ReadTestPlayer()
    {
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-player" && int.TryParse(args[i + 1], out int fromArg)) return Mathf.Clamp(fromArg, 1, MaxTestPlayers);
        try
        {
            if (File.Exists(TestPlayerFile) && int.TryParse(File.ReadAllText(TestPlayerFile).Trim(), out int n))
                return Mathf.Clamp(n, 1, MaxTestPlayers);
        }
        catch (Exception) { }
        return 1;
    }

    // Mã băm cố định giữa các lần chạy (string.GetHashCode có thể đổi), để đặt tên file nhớ lựa chọn
    static string StableHash(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) { h ^= c; h *= 16777619; }
        return h.ToString("x8");
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    static string PathOf(string file)
    {
        if (CurrentSlot == null) CurrentSlot = NewestSlot() ?? FreeSlotId() ?? "Slot1";
        return Path.Combine(SlotDir(CurrentSlot), file);
    }

    // ===================== Ô SAVE =====================

    /// <summary>Có ô save nào chưa? (dùng để quyết định hiện nút Continue / Load)</summary>
    public static bool HasProgress() => ListSlots().Count > 0;

    public static bool SlotsFull => ListSlots().Count >= MaxSlots;

    /// <summary>Mọi ô save đang có, ô chơi gần nhất đứng đầu.</summary>
    public static List<SaveSlotInfo> ListSlots()
    {
        MigrateLegacy();
        var list = new List<SaveSlotInfo>();
        if (!Directory.Exists(SlotsDir)) return list;
        foreach (var dir in Directory.GetDirectories(SlotsDir, "Slot*"))
        {
            string id = Path.GetFileName(dir);
            int n;
            if (!int.TryParse(id.Substring(4), out n)) continue;
            string cf = Path.Combine(dir, CharacterFile), wf = Path.Combine(dir, WorldFile);
            bool hasC = File.Exists(cf), hasW = File.Exists(wf);
            if (!hasC && !hasW) continue;   // thư mục rỗng = không phải ô save

            var info = new SaveSlotInfo { id = id, number = n, hasWorld = hasW, checkpointId = "", characterClass = CharacterClasses.Default };
            if (hasC) info.lastPlayed = File.GetLastWriteTime(cf);
            if (hasW && File.GetLastWriteTime(wf) > info.lastPlayed) info.lastPlayed = File.GetLastWriteTime(wf);
            var w = hasW ? ReadPath<WorldData>(wf) : null;
            if (w != null && w.lastCheckpointId != null) info.checkpointId = w.lastCheckpointId;
            var c = hasC ? ReadPath<CharacterData>(cf) : null;
            if (c != null && c.items != null) info.itemCount = c.items.Count;
            if (c != null) info.characterClass = CharacterClasses.Normalize(c.characterClass);
            if (w != null && w.keyItems != null) info.itemCount += w.keyItems.Count;
            list.Add(info);
        }
        list.Sort((a, b) => b.lastPlayed.CompareTo(a.lastPlayed));
        return list;
    }

    /// <summary>Ô chơi gần nhất (null = chưa có ô nào).</summary>
    public static string NewestSlot()
    {
        var list = ListSlots();
        return list.Count > 0 ? list[0].id : null;
    }

    /// <summary>Chọn ô save để chơi (gọi ở menu trước khi vào game).</summary>
    public static void UseSlot(string id) { MigrateLegacy(); CurrentSlot = id; savedCount = -1; }

    /// <summary>
    /// Chọn một ô MỚI (chưa ghi gì; thư mục chỉ được tạo khi lưu lần đầu).
    /// Dùng khi vào phòng bạn bằng nhân vật mới. Trả về false nếu đã đủ MaxSlots ô.
    /// </summary>
    public static bool UseNewSlot()
    {
        MigrateLegacy();
        string id = FreeSlotId();
        if (id == null) return false;
        CurrentSlot = id;
        savedCount = -1;
        return true;
    }

    /// <summary>New Game: tạo ô mới (KHÔNG đụng ô cũ) với lớp nhân vật đã chọn và chọn ô đó. Trả về false nếu đã đủ MaxSlots ô.</summary>
    public static bool CreateNew(string characterClass)
    {
        if (!CreateNewCharacter(characterClass)) return false;
        SaveWorld(new WorldData { hasProgress = true });
        return true;
    }

    /// <summary>
    /// Tạo ô mới chỉ có nhân vật (chưa có thế giới) với lớp đã chọn và chọn ô đó. Dùng cho New Game
    /// và cho "Nhân vật mới" khi vào phòng bạn. Túi đồ chưa lưu -> vào game vẫn được phát đồ khởi đầu.
    /// </summary>
    public static bool CreateNewCharacter(string characterClass)
    {
        if (!UseNewSlot()) return false;
        SaveCharacter(new CharacterData { characterClass = CharacterClasses.Normalize(characterClass) });
        return true;
    }

    /// <summary>Lớp nhân vật của ô đang dùng (chưa có file / save cũ = CharacterClasses.Default).</summary>
    public static string CurrentCharacterClass
    {
        get
        {
            var c = LoadCharacter();
            return CharacterClasses.Normalize(c != null ? c.characterClass : null);
        }
    }

    /// <summary>Xóa hẳn một ô save (cả nhân vật lẫn thế giới).</summary>
    public static void DeleteSlot(string id)
    {
        try { Directory.Delete(SlotDir(id), true); }
        catch (Exception e) { Debug.LogWarning("[SaveSystem] Không xóa được " + id + ": " + e.Message); }
        if (CurrentSlot == id) { CurrentSlot = null; savedCount = -1; }
    }

    // Số ô nhỏ nhất còn trống ("Slot1".."Slot5"), null = đã đủ
    static string FreeSlotId()
    {
        var used = new HashSet<string>();
        foreach (var s in ListSlots()) used.Add(s.id);
        if (used.Count >= MaxSlots) return null;
        for (int n = 1; ; n++) if (!used.Contains("Slot" + n)) return "Slot" + n;
    }

    // ===================== NHÂN VẬT =====================

    /// <summary>Đọc file nhân vật của ô đang dùng. Trả về null nếu chưa có file hoặc file bị hỏng.</summary>
    public static CharacterData LoadCharacter()
    {
        MigrateLegacy();
        return ReadPath<CharacterData>(PathOf(CharacterFile));
    }

    public static void SaveCharacter(CharacterData data)
    {
        if (string.IsNullOrEmpty(data.characterId)) data.characterId = Guid.NewGuid().ToString("N");
        data.saveCount++;
        data.lastSaveTime = Now();
        WritePath(PathOf(CharacterFile), data);
        savedCount = data.saveCount;
    }

    // Số lần lưu của nhân vật đang dùng (nhớ sẵn, khỏi đọc file mỗi khung hình). -1 = chưa đọc.
    static int savedCount = -1;

    /// <summary>Nhân vật đang dùng đã lưu bao nhiêu lần (0 = chưa từng lưu).</summary>
    public static int CharacterSaveCount
    {
        get
        {
            if (savedCount < 0) { var c = LoadCharacter(); savedCount = c != null ? c.saveCount : 0; }
            return savedCount;
        }
    }

    /// <summary>
    /// Mã nhân vật đang dùng (vào phòng bạn thì gửi cho Host). Nhân vật chưa có mã (mới, hoặc save cũ)
    /// thì tạo mã rồi lưu ngay để lần sau vào lại vẫn đúng mã đó. Túi đồ chưa lưu thì vẫn giữ "chưa lưu túi".
    /// </summary>
    public static string EnsureCharacterId()
    {
        var c = LoadCharacter();
        if (c != null && !string.IsNullOrEmpty(c.characterId)) { savedCount = c.saveCount; return c.characterId; }
        if (c == null) c = new CharacterData();
        SaveCharacter(c);
        return c.characterId;
    }

    // ===================== THẾ GIỚI =====================

    /// <summary>Đọc file thế giới của ô đang dùng. Trả về null nếu chưa có file hoặc file bị hỏng.</summary>
    public static WorldData LoadWorld()
    {
        MigrateLegacy();
        return ReadPath<WorldData>(PathOf(WorldFile));
    }

    public static void SaveWorld(WorldData data)
    {
        data.lastSaveTime = Now();
        WritePath(PathOf(WorldFile), data);
    }

    // ===================== ĐỌC / GHI CHUNG =====================

    static T ReadPath<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            // Chuyển chữ JSON thành object
            return JsonUtility.FromJson<T>(File.ReadAllText(path));
        }
        catch (Exception e)
        {
            // try/catch: file hỏng / bị sửa sai thì không làm crash game, chỉ cảnh báo và coi như chưa có.
            Debug.LogWarning("[SaveSystem] Không đọc được " + path + ": " + e.Message);
            return null;
        }
    }

    static void WritePath(string path, object data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));   // ô mới: tạo thư mục lần đầu lưu
        // "true" = xuống dòng, thụt lề cho dễ đọc
        File.WriteAllText(path, JsonUtility.ToJson(data, true));
        Debug.Log("[SaveSystem] Đã lưu: " + path);
    }

    static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

    // ===================== CHUYỂN SAVE CŨ =====================

    // Bản cũ (1 file save.json). Chỉ dùng để đọc khi chuyển đổi.
    [Serializable]
    class OldSaveData
    {
        public bool hasProgress;
        public string lastSaveTime;
        public string lastCheckpointId;
        public bool inventorySaved;
        public List<SavedItem> items = new List<SavedItem>();
        public string[] quickSlots = new string[4];
        public List<string> pickedUp = new List<string>();
        public List<string> unlockedDoors = new List<string>();
        public List<string> openedChests = new List<string>();
    }

    /// <summary>
    /// Chưa có thư mục Saves mà còn save kiểu cũ ở thư mục gốc -> chuyển thành ô Slot1:
    ///  - character.json + world.json (bản 4a, chưa có nhiều ô): chuyển nguyên vào Slot1.
    ///  - save.json (bản trước 4a): tách ra 2 file (KeyItem sang thế giới). save.json giữ nguyên làm bản sao lưu.
    /// </summary>
    static void MigrateLegacy()
    {
        if (migrated) return;
        migrated = true;
        if (Directory.Exists(SlotsDir)) return;
        // Save cũ chỉ thuộc về người chơi 1 (người chơi 2..4 bắt đầu trống)
        if (TestPlayer != 1) return;
        // Bản có nhiều ô nhưng chưa tách theo người chơi (thư mục "Saves"): CHÉP sang Saves_p1, giữ nguyên bản cũ
        string oldSlots = Path.Combine(Root, "Saves");
        if (Directory.Exists(oldSlots))
        {
            try { CopyDir(oldSlots, SlotsDir); Debug.Log("[SaveSystem] Đã chép Saves sang Saves_p1"); }
            catch (Exception e) { Debug.LogWarning("[SaveSystem] Không chép được Saves sang Saves_p1: " + e.Message); }
            return;
        }
        string slot1 = SlotDir("Slot1");
        string rootC = Path.Combine(Root, CharacterFile), rootW = Path.Combine(Root, WorldFile);

        try
        {
            if (File.Exists(rootC) || File.Exists(rootW))
            {
                Directory.CreateDirectory(slot1);
                if (File.Exists(rootC)) File.Move(rootC, Path.Combine(slot1, CharacterFile));
                if (File.Exists(rootW)) File.Move(rootW, Path.Combine(slot1, WorldFile));
                Debug.Log("[SaveSystem] Đã chuyển character.json + world.json vào ô Slot1");
                return;
            }
        }
        catch (Exception e) { Debug.LogWarning("[SaveSystem] Không chuyển được save sang Slot1: " + e.Message); return; }

        var old = ReadPath<OldSaveData>(Path.Combine(Root, OldFile));
        if (old == null) return;

        var c = new CharacterData { inventorySaved = old.inventorySaved };
        var w = new WorldData
        {
            hasProgress = old.hasProgress,
            lastCheckpointId = old.lastCheckpointId,
            unlockedDoors = old.unlockedDoors ?? new List<string>(),
            openedChests = old.openedChests ?? new List<string>(),
        };
        // Bản cũ chỉ đọc "đồ đã nhặt" khi đã lưu túi đồ (giữ đúng như vậy)
        if (old.inventorySaved && old.pickedUp != null) w.pickedUp = old.pickedUp;
        if (old.items != null)
            foreach (var si in old.items)
            {
                var item = ItemDatabase.Get(si.id);
                if (item != null && item.category == ItemCategory.KeyItem) w.keyItems.Add(si);
                else c.items.Add(si);
            }
        if (old.quickSlots != null)
            for (int i = 0; i < c.quickSlots.Length && i < old.quickSlots.Length; i++) c.quickSlots[i] = old.quickSlots[i];

        c.lastSaveTime = w.lastSaveTime = Now();
        if (old.inventorySaved) WritePath(Path.Combine(slot1, CharacterFile), c);   // chưa từng lưu túi -> game phát đồ khởi đầu
        WritePath(Path.Combine(slot1, WorldFile), w);
        Debug.Log("[SaveSystem] Đã tách save.json cũ thành ô Slot1 (save.json giữ nguyên)");
    }
}
