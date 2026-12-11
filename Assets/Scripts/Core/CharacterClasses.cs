/// <summary>
/// Danh sách các lớp nhân vật người chơi chọn được ở New Game (lưu trong CharacterData.characterClass).
/// Thêm lớp mới = thêm 1 dòng vào All + thêm prefab vào NetworkSession.characterPrefabs (cùng id)
/// + thêm prefab vào danh sách prefab mạng (Assets/DefaultNetworkPrefabs.asset).
/// </summary>
public static class CharacterClasses
{
    public struct Info
    {
        public string id;     // ghi vào save + gửi cho Host khi vào phòng (KHÔNG đổi sau khi đã có save)
        public string name;   // tên hiện trên menu
        public string desc;   // mô tả ngắn
    }

    /// <summary>Lớp mặc định: save cũ (chưa có characterClass) = lớp này. Dùng Player Prefab của NetworkManager.</summary>
    public const string Default = "Paladin";

    public static readonly Info[] All =
    {
        new Info { id = "Paladin", name = "PALADIN", desc = "Hiệp sĩ cầm kiếm và khiên" },
        new Info { id = "Maze",    name = "MAZE",    desc = "Pháp sư cầm trượng (đang làm: tạm dùng đòn của Paladin)" },
    };

    /// <summary>Id hợp lệ thì giữ, không có trong danh sách (save cũ, gõ sai...) thì về lớp mặc định.</summary>
    public static string Normalize(string id)
    {
        foreach (var c in All) if (c.id == id) return id;
        return Default;
    }

    public static string NameOf(string id)
    {
        id = Normalize(id);
        foreach (var c in All) if (c.id == id) return c.name;
        return id;
    }

    public static int IndexOf(string id)
    {
        id = Normalize(id);
        for (int i = 0; i < All.Length; i++) if (All[i].id == id) return i;
        return 0;
    }
}
