using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vẽ vùng ám sát quanh mỗi con quái ngay trong game (để test). Gắn lên Player, cạnh PlayerCombat.
///  - Vòng tròn dưới chân  = vùng ám sát dưới đất (bán kính = Stealth Kill Range).
///  - Hình trụ phía trên   = vùng ám sát trên cao: đáy cao hơn chân quái Plunge Min Height,
///                           bán kính Plunge Range, không có trần (vẽ tới Cylinder Draw Height cho dễ nhìn).
/// Màu:
///  - Xanh lá  = quái chưa phát hiện bạn, ám sát được.
///  - Vàng     = bạn đang đứng / rơi trong vùng, bấm F / X là ám sát ngay.
///  - Đỏ mờ    = quái đã thấy bạn / đang cảnh giác, không ám sát được.
/// Số đọc thẳng từ PlayerCombat mỗi frame, nên chỉnh ở bảng cài đặt là vòng tròn đổi kích thước ngay.
/// </summary>
public class StealthKillZones : MonoBehaviour
{
    [Tooltip("Bật / tắt hiển thị (có trong bảng cài đặt test)")]
    public bool show = true;
    [Tooltip("Hình trụ không có trần thật, chỉ vẽ cao tới ngần này (m, tính từ chân quái)")]
    public float cylinderDrawHeight = 8f;
    public float lineWidth = 0.04f;

    public Color canKillColor = new Color(0.3f, 1f, 0.4f, 0.8f);
    public Color inZoneColor = new Color(1f, 0.85f, 0.2f, 1f);
    public Color cannotColor = new Color(1f, 0.25f, 0.2f, 0.35f);

    const int Segments = 48;   // số đoạn của 1 vòng tròn
    const int Pillars = 8;     // số đường dọc của hình trụ

    // Các đường vẽ của 1 con quái
    class Zone
    {
        public GameObject root;
        public LineRenderer ground, bottom, top;
        public LineRenderer[] pillars;
    }

    readonly Dictionary<TrainingDummy, Zone> zones = new Dictionary<TrainingDummy, Zone>();
    PlayerCombat combat;
    Material lineMat;

    void Awake()
    {
        combat = GetComponent<PlayerCombat>();
        // Sprites/Default: shader không cần ánh sáng, có màu theo từng đường, chạy được trên URP
        lineMat = new Material(Shader.Find("Sprites/Default"));
    }

    void OnDisable()
    {
        foreach (var z in zones.Values) if (z.root) z.root.SetActive(false);
    }

    void OnDestroy()
    {
        foreach (var z in zones.Values) if (z.root) Destroy(z.root);
        zones.Clear();
        if (lineMat) Destroy(lineMat);
    }

    void LateUpdate()
    {
        if (combat == null) return;
        // Chỉ vẽ cho người chơi máy mình (biến cục bộ này che biến "show" của class trong hàm này)
        bool show = this.show && PlayerIdentity.IsLocalObject(this);
        // Con quái mà bấm F lúc này sẽ ám sát (null nếu không có)
        TrainingDummy target = show ? combat.FindStealthKillTarget() : null;

        foreach (var e in FindObjectsByType<TrainingDummy>())
        {
            if (!zones.TryGetValue(e, out Zone z))
            {
                z = CreateZone(e);
                zones[e] = z;
            }
            bool visible = show && !e.IsDead;
            z.root.SetActive(visible);
            if (!visible) continue;

            Color c = e == target ? inZoneColor : e.CanBeStealthKilled ? canKillColor : cannotColor;
            Vector3 feet = e.transform.position;
            float plungeBottom = feet.y + combat.plungeMinHeight;
            float plungeTop = Mathf.Max(plungeBottom + 0.5f, feet.y + cylinderDrawHeight);

            SetRing(z.ground, feet + Vector3.up * 0.05f, combat.stealthKillRange, c);
            SetRing(z.bottom, new Vector3(feet.x, plungeBottom, feet.z), combat.plungeRange, c);
            // Đỉnh hình trụ vẽ mờ hơn: nhắc rằng thật ra không có trần
            SetRing(z.top, new Vector3(feet.x, plungeTop, feet.z), combat.plungeRange, new Color(c.r, c.g, c.b, c.a * 0.3f));
            for (int i = 0; i < Pillars; i++)
            {
                float a = i * Mathf.PI * 2f / Pillars;
                Vector3 offset = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * combat.plungeRange;
                var lr = z.pillars[i];
                lr.SetPosition(0, new Vector3(feet.x, plungeBottom, feet.z) + offset);
                lr.SetPosition(1, new Vector3(feet.x, plungeTop, feet.z) + offset);
                lr.startColor = c;
                lr.endColor = new Color(c.r, c.g, c.b, 0f);   // mờ dần lên trên
            }
        }

        // Quái đã bị xóa khỏi scene (chết xong biến mất) -> xóa luôn đường vẽ
        List<TrainingDummy> gone = null;
        foreach (var kv in zones)
            if (kv.Key == null) (gone ??= new List<TrainingDummy>()).Add(kv.Key);
        if (gone != null)
            foreach (var k in gone)
            {
                if (zones[k].root) Destroy(zones[k].root);
                zones.Remove(k);
            }
    }

    Zone CreateZone(TrainingDummy e)
    {
        var z = new Zone { root = new GameObject("StealthZone_" + e.name) };
        z.ground = NewLine(z.root.transform, Segments, true);
        z.bottom = NewLine(z.root.transform, Segments, true);
        z.top = NewLine(z.root.transform, Segments, true);
        z.pillars = new LineRenderer[Pillars];
        for (int i = 0; i < Pillars; i++) z.pillars[i] = NewLine(z.root.transform, 2, false);
        return z;
    }

    LineRenderer NewLine(Transform parent, int points, bool loop)
    {
        var go = new GameObject("Line");
        go.transform.SetParent(parent, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = lineMat;
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.positionCount = points;
        lr.widthMultiplier = lineWidth;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    void SetRing(LineRenderer lr, Vector3 center, float radius, Color c)
    {
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
        }
        lr.startColor = lr.endColor = c;
    }
}
