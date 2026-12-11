using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Cài đặt để TEST: chỉnh nhanh các thông số trong game (ô tick / thanh trượt ở Pause → Options),
/// không cần mở Inspector.
///
/// Cách hoạt động:
/// - Mỗi cài đặt trỏ tới 1 biến public của 1 script, ví dụ TrainingDummy.viewAngle.
///   Đổi giá trị = gán biến đó cho TẤT CẢ object có script đó trong scene (mọi con quái cùng đổi).
/// - Chỉ những cài đặt bạn ĐÃ ĐỔI mới được lưu (file test_settings.json, cùng thư mục với save.json).
///   Cài đặt chưa đổi thì giữ nguyên số trong Inspector.
/// - "Khôi phục mặc định" = trả lại đúng số trong Inspector của từng object.
///
/// Muốn thêm 1 cài đặt mới: thêm 1 dòng vào danh sách Entries bên dưới là xong, bảng tự hiện thêm dòng.
/// </summary>
public static class TestSettings
{
    /// <summary>Một cài đặt: tên hiển thị + script + tên biến + khoảng giá trị.</summary>
    public class Entry
    {
        public string category;   // Nhóm (tiêu đề in đậm trên bảng)
        public string label;      // Tên hiển thị
        public Type type;         // Script chứa biến
        public string field;      // Tên biến (phải đúng chính tả, phân biệt hoa thường)
        public float min, max;    // Khoảng của thanh trượt (biến bool thì bỏ qua)
        public float step;        // Bước nhảy của thanh trượt (0.01, 1, 5...)

        public string Key => type.Name + "." + field;
        public FieldInfo Field => type.GetField(field, BindingFlags.Public | BindingFlags.Instance);
        public bool IsBool => Field != null && Field.FieldType == typeof(bool);
    }

    static Entry F(string cat, string label, Type t, string field, float min, float max, float step) =>
        new Entry { category = cat, label = label, type = t, field = field, min = min, max = max, step = step };
    static Entry B(string cat, string label, Type t, string field) =>
        new Entry { category = cat, label = label, type = t, field = field };

    const string Show = "HIỂN THỊ PHẠM VI (để test)";
    const string Cam = "CAMERA & ĐIỀU KHIỂN";
    const string Move = "DI CHUYỂN";
    const string Lock = "KHÓA MỤC TIÊU";
    const string Sneak = "LÉN LÚT – NGƯỜI CHƠI";
    const string Enemy = "LÉN LÚT – KẺ ĐỊCH (mọi con quái)";
    const string Group = "KẺ ĐỊCH – GỌI ĐỒNG ĐỘI & ĐÁNH HỘI ĐỒNG";
    const string EnemyAI = "KẺ ĐỊCH – BẬT / TẮT";

    /// <summary>Danh sách cài đặt, theo đúng thứ tự hiện trên bảng.</summary>
    public static readonly Entry[] Entries =
    {
        B(Show, "Vùng ám sát quanh quái (vòng tròn + hình trụ)", typeof(StealthKillZones), "show"),
        B(Show, "Vòng âm thanh của người chơi", typeof(NoiseRings), "show"),
        B(Show, "Vòng quái hô gọi đồng đội (đỏ / tím)", typeof(NoiseRings), "showCalls"),
        B(Show, "Gizmo: nón nhìn của quái", typeof(TrainingDummy), "drawSightGizmo"),
        B(Show, "Gizmo: vùng chém của vũ khí", typeof(SwordHitbox), "drawGizmos"),
        B(Show, "Gizmo: vùng trúng đòn (hurtbox)", typeof(HurtboxGizmos), "show"),

        // Giá trị tối đa đã tăng x3 so với bình thường để test cho vui.
        // Riêng góc nhìn (tối đa 360°) và 2 mức nghi ngờ (thang 0..1) giữ nguyên vì vượt quá không có nghĩa.
        F(Cam, "Độ nhạy chuột", typeof(ThirdPersonCamera), "mouseSensitivity", 0.02f, 1.5f, 0.01f),
        F(Cam, "Tay cầm: tốc độ xoay ngang", typeof(ThirdPersonCamera), "stickYawSpeed", 60f, 1200f, 10f),
        F(Cam, "Tay cầm: tốc độ xoay dọc", typeof(ThirdPersonCamera), "stickPitchSpeed", 40f, 900f, 10f),
        B(Cam, "Tay cầm: đảo trục dọc", typeof(ThirdPersonCamera), "invertStickY"),
        F(Cam, "Khoảng cách camera (m)", typeof(ThirdPersonCamera), "distance", 2f, 24f, 0.1f),

        B(Move, "Chém / đỡ theo hướng camera (tắt = theo hướng mặt / hướng gạt cần)", typeof(PlayerCombat), "attackTowardCamera"),
        F(Move, "Tốc độ chạy (m/s)", typeof(PlayerMovement), "runSpeed", 2f, 24f, 0.1f),
        F(Move, "Tốc độ đi bộ (m/s)", typeof(PlayerMovement), "walkSpeed", 0.5f, 9f, 0.1f),
        B(Move, "Chém: chỉ bước tới, bỏ phần lùi về của animation", typeof(PlayerCombat), "attackNoBackStep"),
        F(Move, "Chém: hệ số quãng bước tới (1 = như animation)", typeof(PlayerCombat), "attackMoveScale", 0f, 4f, 0.1f),

        B(Lock, "Đi ngang (strafe) khi khóa mục tiêu", typeof(PlayerMovement), "strafeWhenLocked"),
        B(Lock, "Đi tới / lùi khi khóa: giữ thân trên nghiêng như đi ngang", typeof(PlayerMovement), "lockKeepUpperStance"),
        F(Lock, "Tốc độ đi ngang khi khóa (m/s)", typeof(PlayerMovement), "lockMoveSpeed", 0.8f, 11.4f, 0.1f),
        F(Lock, "Tốc độ camera bám mục tiêu", typeof(ThirdPersonCamera), "lockFollowSpeed", 1f, 60f, 0.5f),
        F(Lock, "Góc nhìn xuống khi khóa (độ)", typeof(ThirdPersonCamera), "lockPitchOffset", 0f, 90f, 1f),
        F(Lock, "Tầm khóa mục tiêu (m)", typeof(LockOn), "lockRange", 5f, 120f, 1f),

        B(Sneak, "Ngồi đi: thân trên giữ tư thế ngồi yên", typeof(PlayerMovement), "crouchUpperFromIdle"),
        F(Sneak, "Tốc độ đi khi ngồi (m/s)", typeof(PlayerMovement), "crouchSpeed", 0.5f, 7.5f, 0.1f),
        F(Sneak, "Tiếng ồn khi chạy (m)", typeof(PlayerMovement), "runNoise", 0f, 45f, 0.5f),
        F(Sneak, "Tiếng ồn khi đi bộ (m)", typeof(PlayerMovement), "walkNoise", 0f, 30f, 0.5f),
        F(Sneak, "Tiếng ồn khi đứng yên (m)", typeof(PlayerMovement), "idleNoise", 0f, 15f, 0.1f),
        F(Sneak, "Tiếng ồn khi tiếp đất (m)", typeof(PlayerMovement), "landNoise", 0f, 45f, 0.5f),
        F(Sneak, "Tiếng ồn khi đánh nhau (m)", typeof(PlayerCombat), "combatNoise", 0f, 75f, 1f),
        F(Sneak, "Tầm ám sát sau lưng (m)", typeof(PlayerCombat), "stealthKillRange", 1f, 12f, 0.1f),
        F(Sneak, "Ám sát trên cao: độ cao tối thiểu (m)", typeof(PlayerCombat), "plungeMinHeight", 0.3f, 9f, 0.1f),
        F(Sneak, "Ám sát trên cao: tầm ngang (m)", typeof(PlayerCombat), "plungeRange", 1f, 15f, 0.1f),

        F(Enemy, "Góc nhìn (độ)", typeof(TrainingDummy), "viewAngle", 10f, 360f, 5f),
        F(Enemy, "Tầm nhìn (m)", typeof(TrainingDummy), "detectRange", 3f, 90f, 0.5f),
        F(Enemy, "Tầm nhìn khi bạn ngồi (x lần)", typeof(TrainingDummy), "crouchSightFactor", 0.1f, 3f, 0.05f),
        F(Enemy, "Thời gian phát hiện ở gần (giây)", typeof(TrainingDummy), "detectTimeNear", 0.05f, 9f, 0.05f),
        F(Enemy, "Thời gian phát hiện ở xa (giây)", typeof(TrainingDummy), "detectTimeFar", 0.3f, 18f, 0.1f),
        F(Enemy, "Thời gian phát hiện bằng tai (giây)", typeof(TrainingDummy), "hearDetectTime", 0.2f, 15f, 0.1f),
        F(Enemy, "Nghi ngờ khi nghe tiếng động mạnh", typeof(TrainingDummy), "noiseSuspicion", 0f, 1f, 0.05f),
        F(Enemy, "Mức nghi ngờ để đi kiểm tra", typeof(TrainingDummy), "investigateThreshold", 0f, 1f, 0.05f),
        F(Enemy, "Tốc độ hết nghi ngờ (/giây)", typeof(TrainingDummy), "suspicionDecayRate", 0.02f, 1.5f, 0.01f),
        F(Enemy, "Mất dấu sau (giây)", typeof(TrainingDummy), "loseSightTime", 1f, 45f, 0.5f),

        B(Group, "Gọi đồng đội khi thấy người chơi", typeof(TrainingDummy), "callForHelp"),
        F(Group, "Tầm hô to (tự thấy) (m)", typeof(TrainingDummy), "callRange", 3f, 90f, 1f),
        F(Group, "Tầm hô tiếp (được gọi) (m)", typeof(TrainingDummy), "relayRange", 1f, 30f, 0.5f),
        F(Group, "Chờ bao lâu mới hô tiếp (giây)", typeof(TrainingDummy), "relayDelay", 0f, 3f, 0.1f),
        F(Group, "Vị trí báo lệch tối đa (m)", typeof(TrainingDummy), "reportSpread", 0f, 15f, 0.5f),
        B(Group, "Đánh hội đồng: vây quanh + chia lượt", typeof(TrainingDummy), "crowdControl"),
        F(Group, "Số con đánh cùng lúc (tối thiểu)", typeof(TrainingDummy), "minAttackers", 1f, 8f, 1f),
        F(Group, "% số con vây được đánh cùng lúc (1 người chơi)", typeof(TrainingDummy), "attackerPercent", 0f, 1f, 0.05f),
        F(Group, "+% mỗi người chơi thêm", typeof(TrainingDummy), "attackerPercentPerPlayer", 0f, 0.5f, 0.05f),
        F(Group, "Tầm vào giao chiến (m)", typeof(TrainingDummy), "battleRange", 3f, 30f, 0.5f),
        F(Group, "Vòng 1: bán kính (m)", typeof(TrainingDummy), "firstRingRadius", 3f, 18f, 0.5f),
        F(Group, "Mỗi vòng sau xa thêm (m)", typeof(TrainingDummy), "ringSpacing", 1f, 9f, 0.5f),
        F(Group, "Con chờ xếp từ vòng số", typeof(TrainingDummy), "waitStartRing", 1f, 4f, 1f),
        F(Group, "Vòng chờ đầu: số con", typeof(TrainingDummy), "firstRingSize", 1f, 30f, 1f),
        F(Group, "Mỗi vòng chờ sau thêm (con)", typeof(TrainingDummy), "ringSizeStep", 0f, 20f, 1f),
        F(Group, "Vành đai đứng yên (± m)", typeof(TrainingDummy), "ringBand", 0.5f, 4.5f, 0.5f),
        F(Group, "Đi thẳng tới thì giành lượt trong (m)", typeof(TrainingDummy), "focusRange", 1f, 12f, 0.5f),
        F(Group, "Xếp lại vòng mỗi (giây)", typeof(TrainingDummy), "repositionInterval", 2f, 30f, 1f),

        B(EnemyAI, "AI hoạt động (tắt = đứng im như bù nhìn)", typeof(TrainingDummy), "aiEnabled"),
        B(EnemyAI, "Kẻ địch được tấn công", typeof(TrainingDummy), "attacksEnabled"),
        B(EnemyAI, "Đi tuần", typeof(TrainingDummy), "patrolEnabled"),
    };

    // ===================== DỮ LIỆU LƯU FILE =====================

    [Serializable] class Pair { public string key; public float value; }
    [Serializable] class FileData { public List<Pair> values = new List<Pair>(); }

    static string FilePath => Path.Combine(Application.persistentDataPath, "test_settings.json");

    // Các cài đặt đã bị đổi: key -> giá trị (bool lưu thành 0 / 1)
    static Dictionary<string, float> overrides;
    // Giá trị gốc (trong Inspector) của từng object, để "Khôi phục mặc định" trả lại đúng
    static readonly Dictionary<(UnityEngine.Object, string), object> originals = new Dictionary<(UnityEngine.Object, string), object>();

    // Project tắt Domain Reload -> biến static không tự xóa khi bấm Play lại, phải tự dọn ở đây.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Init()
    {
        overrides = null;
        originals.Clear();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    // Mỗi lần vào scene mới: gán lại các cài đặt đã đổi cho object của scene đó.
    // Nhân vật người chơi do mạng sinh ra SAU khi scene load xong (kể cả người vào sau, F9, mở phòng)
    // -> gán lại mỗi khi có nhân vật mới xuất hiện (PlayerIdentity.Added). Đăng ký ở đây chứ không ở Init
    // vì PlayerIdentity tự xóa event của nó lúc bấm Play (thứ tự 2 hàm dọn dẹp không chắc chắn).
    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        PlayerIdentity.Added -= OnPlayerAdded;
        PlayerIdentity.Added += OnPlayerAdded;
        ApplyAll();
    }

    static void OnPlayerAdded(PlayerIdentity p) => ApplyAll();

    static Dictionary<string, float> Overrides
    {
        get
        {
            if (overrides == null) Load();
            return overrides;
        }
    }

    static void Load()
    {
        overrides = new Dictionary<string, float>();
        if (!File.Exists(FilePath)) return;
        try
        {
            var data = JsonUtility.FromJson<FileData>(File.ReadAllText(FilePath));
            if (data?.values != null)
                foreach (var p in data.values) overrides[p.key] = p.value;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[TestSettings] Không đọc được file cài đặt: " + e.Message);
        }
    }

    /// <summary>Ghi các cài đặt đã đổi ra file.</summary>
    public static void Save()
    {
        var data = new FileData();
        foreach (var kv in Overrides) data.values.Add(new Pair { key = kv.Key, value = kv.Value });
        File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
    }

    // ===================== ĐỌC / GHI GIÁ TRỊ =====================

    /// <summary>Cài đặt này đã bị đổi khác Inspector chưa?</summary>
    public static bool IsChanged(Entry e) => Overrides.ContainsKey(e.Key);

    /// <summary>Có object nào trong scene dùng cài đặt này không (không có thì bảng làm mờ dòng đó).</summary>
    public static bool HasTarget(Entry e) => FindTargets(e).Length > 0;

    /// <summary>Giá trị hiện tại (lấy từ object đầu tiên tìm thấy). bool trả về 0 / 1.</summary>
    public static float Get(Entry e)
    {
        if (Overrides.TryGetValue(e.Key, out float v)) return v;
        var targets = FindTargets(e);
        if (targets.Length == 0 || e.Field == null) return e.min;
        object val = e.Field.GetValue(targets[0]);
        return val is bool b ? (b ? 1f : 0f) : Convert.ToSingle(val);
    }

    /// <summary>Đổi 1 cài đặt: nhớ lại và gán ngay cho mọi object.</summary>
    public static void Set(Entry e, float value)
    {
        Overrides[e.Key] = value;
        Apply(e);
    }

    /// <summary>Giá trị mặc định (số trong Inspector của object đầu tiên). bool trả về 0 / 1.</summary>
    public static float GetDefault(Entry e)
    {
        var targets = FindTargets(e);
        if (targets.Length == 0 || e.Field == null) return e.min;
        // Đã bị đổi thì lấy số gốc đã nhớ, chưa đổi thì số đang có chính là số gốc
        if (!originals.TryGetValue(OriginalKey(targets[0], e), out object val)) val = e.Field.GetValue(targets[0]);
        return val is bool b ? (b ? 1f : 0f) : Convert.ToSingle(val);
    }

    /// <summary>Trả 1 cài đặt về số trong Inspector của từng object.</summary>
    public static void ResetOne(Entry e)
    {
        Overrides.Remove(e.Key);
        foreach (var t in FindTargets(e))
            if (originals.TryGetValue(OriginalKey(t, e), out object orig)) e.Field.SetValue(t, orig);
    }

    /// <summary>Bỏ hết cài đặt đã đổi, trả mọi object về số trong Inspector.</summary>
    public static void ResetAll()
    {
        foreach (var e in Entries) ResetOne(e);
        Save();
    }

    static void ApplyAll()
    {
        foreach (var e in Entries) Apply(e);
    }

    static void Apply(Entry e)
    {
        if (!Overrides.TryGetValue(e.Key, out float v)) return;
        FieldInfo f = e.Field;
        if (f == null)
        {
            Debug.LogWarning("[TestSettings] Không tìm thấy biến " + e.Key + " (đổi tên biến rồi?)");
            return;
        }
        object value = f.FieldType == typeof(bool) ? (object)(v > 0.5f)
                     : f.FieldType == typeof(int) ? (object)Mathf.RoundToInt(v)
                     : v;
        foreach (var t in FindTargets(e))
        {
            // Lần đầu đổi object này: nhớ lại giá trị gốc trước khi ghi đè
            var ok = OriginalKey(t, e);
            if (!originals.ContainsKey(ok)) originals[ok] = f.GetValue(t);
            f.SetValue(t, value);
        }
    }

    static (UnityEngine.Object, string) OriginalKey(UnityEngine.Object t, Entry e) => (t, e.Key);

    static UnityEngine.Object[] FindTargets(Entry e) =>
        UnityEngine.Object.FindObjectsByType(e.type, FindObjectsInactive.Include);
}
