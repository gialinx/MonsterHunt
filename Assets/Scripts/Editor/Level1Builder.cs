using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Dựng MÀN 1 (scene Level1) theo ẢNH BẢN ĐỒ người dùng vẽ: Sekiro2/BanDo/Level1_Map.png (1 ô lưới = 10m).
/// Menu Sekiro2 → Level 1:
///   0. Tạo scene Level1 (chép scene Game, bỏ khu cũ) — chỉ làm 1 lần.
///   1. Dựng lại toàn bộ màn (+ bake NavMesh + lưu) — chạy lại bao nhiêu lần cũng được.
///
/// ĐỊA HÌNH đọc thẳng từ MÀU trong ảnh: xanh đậm = 0m, xanh nhạt = 5m, vàng = 10m, nâu = ~14m (mấp mô),
/// trắng = núi (không đi được). Sửa ảnh (tô lại màu) rồi dựng lại là địa hình đổi theo.
/// Chỗ cao thấp khác nhau mặc định là VÁCH ĐỨNG, trừ vùng DỐC (góc trên trái) là dốc đi bộ được.
/// Mọi tọa độ trong file ghi theo PIXEL của ảnh khi xem ở cỡ 2212 x 1659 (hàm M), cho dễ so với ảnh.
///
/// Đồ vật (quái, nhà, tượng, cổng...) dựng trong 3 nhóm DiaHinh / CongTrinh / LoiChoi của object "Level1":
/// mỗi lần dựng XÓA 3 nhóm đó rồi dựng lại → muốn sửa thì sửa số trong file này. Đồ trang trí tự đặt
/// bằng tay thì để trong nhóm riêng "Level1/TrangTri" (không bị xóa).
/// Quái / tượng / cửa / rương / vực / thang / boss được CHÉP từ scene Game (khu cũ KhuCu_Test + Man1/WolfBoss),
/// builder tự mở scene Game kèm theo để lấy mẫu rồi đóng lại (không sửa scene Game).
/// </summary>
public static class Level1Builder
{
    const string ScenePath = "Assets/Scenes/Level1.unity";
    const string GameScenePath = "Assets/Scenes/Game.unity";
    const string NavMeshPath = "Assets/Scenes/Level1/NavMesh.asset";
    const string Kit = "Assets/Download/Medieval Village MegaKit[Standard]/FBX/";
    const string Fantasy = "Assets/FantasyEnvironments/Environments/";
    const string OutDir = "Assets/Terrain/Level1";

    // ---------- Ảnh bản đồ ----------
    const float ImgW = 3600f, ImgH = 2700f;   // cỡ thật của ảnh
    const float PxPerM = 14.67f;              // 1 ô lưới = 146.7 px = 10m
    const float Disp = 3600f / 2212f;         // ảnh xem ở cỡ 2212 px → cỡ thật
    public const float MapW = ImgW / PxPerM, MapH = ImgH / PxPerM;   // ~245 x 184 m

    /// <summary>Đổi tọa độ pixel trên ảnh (cỡ 2212 x 1659, gốc góc trên trái) ra mét (x, z) trong game.</summary>
    static Vector2 M(float dx, float dy) => new Vector2(dx * Disp / PxPerM, (ImgH - dy * Disp) / PxPerM);

    // ---------- Địa hình ----------
    const float TX = -30f, TZ = -30f, SX = 306f, SZ = 246f;   // Terrain rộng hơn ảnh 30m mỗi bên (núi chắn mép)
    const float TY = -15f, SY = 75f;
    const int Res = 1025;
    const float Cell = 0.5f;          // lưới tính độ cao (m)
    const int Low = 0, Mid = 1, Yel = 2, Brown = 3, Mount = 4;
    public const float CliffZ = 154f;  // vách có gờ góc trên phải: bắc (z lớn) = 5m, nam = 12.5m
    const float CliffTop = 12.5f;

    // Lâu đài boss (thung lũng góc dưới phải)
    static readonly Rect Castle = new Rect(206.4f, 1.0f, 38.2f, 40f);   // x, z, rộng, sâu
    const float CastleFloor = -3f;
    const float WallH = 3.12f, WallLen = 2f;

    static int gw, gh;
    static int[] cls;
    static float[] hgt;   // độ cao cuối cùng trên lưới Cell

    // =====================================================================
    // MENU
    // =====================================================================

    [MenuItem("Sekiro2/Level 1/0. Tạo scene Level1 (chép từ Game)")]
    public static void CreateScene()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Level1] Đang Play, hãy Stop trước."); return; }
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) { Debug.LogWarning("[Level1] Scene Level1 đã có rồi."); return; }
        if (EditorSceneManager.GetActiveScene().isDirty) { Debug.LogError("[Level1] Scene đang mở chưa lưu, hãy lưu trước."); return; }
        AssetDatabase.CopyAsset(GameScenePath, ScenePath);
        var s = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (var r in s.GetRootGameObjects())
            if (r.name == "KhuCu_Test" || r.name == "Man1") Object.DestroyImmediate(r);
        new GameObject("Level1");
        EditorSceneManager.SaveScene(s);
        // Thêm vào Build Settings ngay sau MainMenu
        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        list.RemoveAll(e => e.path == ScenePath);
        list.Insert(Mathf.Min(1, list.Count), new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();
        Debug.Log("[Level1] Đã tạo scene Level1.");
    }

    [MenuItem("Sekiro2/Level 1/1. Dựng lại toàn bộ màn + bake NavMesh + lưu")]
    public static void BuildAll()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Level1] Đang Play, hãy Stop trước."); return; }
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty) { Debug.LogError("[Level1] Scene đang mở chưa lưu, hãy lưu hoặc mở scene Level1 trước."); return; }
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }
        // Mở scene Game kèm theo để lấy mẫu (quái, tượng, cửa...), dựng xong thì đóng lại không lưu
        var game = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
        EditorSceneManager.SetActiveScene(scene);
        try
        {
            tplRoots = game.GetRootGameObjects();
            Prepare();
            GameObject root = null;
            foreach (var r in scene.GetRootGameObjects()) if (r.name == "Level1") root = r;
            if (!root) root = new GameObject("Level1");
            foreach (var n in new[] { "DiaHinh", "CongTrinh", "LoiChoi" })
            {
                var old = root.transform.Find(n);
                if (old) Object.DestroyImmediate(old.gameObject);
            }
            var terrainGroup = Group(root.transform, "DiaHinh");
            var build = Group(root.transform, "CongTrinh");
            var play = Group(root.transform, "LoiChoi");

            BuildTerrain(terrainGroup);
            BuildHouses(build);
            BuildTemple(build);
            BuildCastle(build);
            BuildNature(build);
            BuildGameplay(build, play, scene);
        }
        finally
        {
            tplRoots = null;
            EditorSceneManager.CloseScene(game, true);
        }
        BakeAndSave();
        Debug.Log("[Level1] Dựng xong màn 1.");
    }

    [MenuItem("Sekiro2/Level 1/2. Bake NavMesh + lưu scene")]
    public static void BakeAndSave()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Level1] Đang Play, hãy Stop trước."); return; }
        var scene = EditorSceneManager.GetActiveScene();
        Unity.AI.Navigation.NavMeshSurface surf = null;
        foreach (var r in scene.GetRootGameObjects()) if (!surf) surf = r.GetComponentInChildren<Unity.AI.Navigation.NavMeshSurface>();
        if (!surf) { Debug.LogError("[Level1] Không thấy NavMeshSurface trong scene."); return; }
        // Tấm cửa (NavMeshObstacle) vẫn bị tính lúc bake dù đã đánh dấu bỏ qua → tạm tắt (lúc chơi cửa tự khoét NavMesh)
        var panels = new List<GameObject>();
        foreach (var ob in Object.FindObjectsByType<UnityEngine.AI.NavMeshObstacle>())
            if (ob.GetComponentInParent<Door>()) { panels.Add(ob.gameObject); ob.gameObject.SetActive(false); }
        try { surf.BuildNavMesh(); }
        finally { foreach (var pn in panels) pn.SetActive(true); }
        if (!AssetDatabase.IsValidFolder("Assets/Scenes/Level1")) AssetDatabase.CreateFolder("Assets/Scenes", "Level1");
        AssetDatabase.DeleteAsset(NavMeshPath);
        AssetDatabase.CreateAsset(surf.navMeshData, NavMeshPath);
        EditorUtility.SetDirty(surf);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Level1] Đã bake NavMesh và lưu scene.");
    }

    // =====================================================================
    // ĐỌC ẢNH → ĐỘ CAO
    // =====================================================================

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
    static float Noise(float x, float z, float amp) => (Mathf.PerlinNoise(x * 0.045f + 13.7f, z * 0.045f + 4.1f) - 0.5f) * 2f * amp;

    /// <summary>Phân loại 1 pixel theo màu. -1 = không phải màu nền (lưới đen, chữ đỏ...).</summary>
    static int Classify(Color32 p)
    {
        if (p.r < 30 && p.g > 100 && p.g < 140 && p.b < 30) return Low;                    // xanh đậm (0, 119, 0)
        if (p.r > 85 && p.r < 125 && p.g > 185 && p.g < 225 && p.b < 30) return Mid;      // xanh nhạt (105, 204, 0)
        if (p.r > 235 && p.g > 235 && p.b < 40) return Yel;                               // vàng (255, 255, 0)
        if (p.r > 120 && p.r < 165 && p.g > 55 && p.g < 100 && p.b < 30) return Brown;     // nâu (142, 76, 0)
        if (p.r > 235 && p.g > 235 && p.b > 235) return Mount;                            // trắng
        return -1;
    }

    static bool InValley(float x, float z) => x > 176f && z < 68f;
    static bool InNeck(float x, float z) => x > 104f && x < 127f && z > 74f && z < 89f;

    /// <summary>Thung lũng boss: sâu nhất (-3) trong lâu đài, ra tới mép (chỗ thang) cao lên ~1m.</summary>
    static float ValleyH(float x, float z)
    {
        float dx = Mathf.Max(Castle.xMin - x, x - Castle.xMax, 0f), dz = Mathf.Max(Castle.yMin - z, z - Castle.yMax, 0f);
        float d = Mathf.Sqrt(dx * dx + dz * dz);
        return CastleFloor + 4f * Smooth(d / 18f) + Noise(x, z, 0.4f) * Smooth(d / 4f);
    }

    static float BaseHeight(int c, float x, float z, float distIn)
    {
        switch (c)
        {
            case Low: return InValley(x, z) ? ValleyH(x, z) : Noise(x, z, 0.5f);
            case Mid: return 5f + Noise(x, z, 0.5f);
            case Yel: return 10f + Noise(x, z, 0.6f);
            case Brown:
                if (InNeck(x, z)) return 13f + Noise(x, z, 0.25f);
                if (x > 172f && z > 126f)   // gần vách có gờ: mép chỉ cao 12.5, càng vào trong càng cao
                {
                    float k = Smooth((z - 128f) / 14f);
                    return Mathf.Lerp(14f + Noise(x, z, 1f), CliffTop, k);
                }
                return 14f + Noise(x, z, 1f);
            default:
                float d = distIn;
                return 18f + 2.5f * Mathf.Min(d, 8f) + 1.2f * Mathf.Clamp(d - 8f, 0f, 15f)
                       + (Mathf.PerlinNoise(x * 0.03f + 5f, z * 0.03f + 9f) - 0.3f) * 10f * Smooth(d / 8f);
        }
    }

    static void Prepare()
    {
        string path = Application.dataPath + "/../BanDo/Level1_Map.png";
        var tex = new Texture2D(2, 2);
        tex.LoadImage(System.IO.File.ReadAllBytes(path));
        var px = tex.GetPixels32();
        int W = tex.width, H = tex.height;
        Object.DestroyImmediate(tex);

        gw = Mathf.RoundToInt(SX / Cell) + 1; gh = Mathf.RoundToInt(SZ / Cell) + 1;
        int n = gw * gh;
        cls = new int[n];
        for (int j = 0; j < gh; j++)
            for (int i = 0; i < gw; i++)
            {
                float x = TX + i * Cell, z = TZ + j * Cell;
                int c;
                if (x < 0f || z < 0f || x >= MapW || z >= MapH) c = Mount;   // ngoài ảnh = núi chắn mép
                else
                {
                    int ix = Mathf.Clamp((int)(x * PxPerM * W / ImgW), 0, W - 1);
                    int iy = Mathf.Clamp((int)(z * PxPerM * H / ImgH), 0, H - 1);   // Texture2D: gốc ở góc DƯỚI trái
                    c = Classify(px[iy * W + ix]);
                }
                // Dải vàng mỏng dưới chân vách có gờ (góc trên phải) = thuộc cao nguyên
                if (c == Yel && x > 170f && z > 138f) c = Brown;
                cls[j * gw + i] = c;
            }
        // Lấp chỗ lưới / chữ / ký hiệu bằng màu xung quanh (lấy màu nhiều nhất trong 8 ô bên cạnh)
        var cnt = new int[5];
        for (int pass = 0; pass < 60; pass++)
        {
            bool any = false;
            var next = (int[])cls.Clone();
            for (int j = 0; j < gh; j++)
                for (int i = 0; i < gw; i++)
                {
                    if (cls[j * gw + i] >= 0) continue;
                    System.Array.Clear(cnt, 0, 5);
                    for (int dj = -1; dj <= 1; dj++)
                        for (int di = -1; di <= 1; di++)
                        {
                            int a = i + di, b = j + dj;
                            if (a < 0 || b < 0 || a >= gw || b >= gh) continue;
                            int v = cls[b * gw + a];
                            if (v >= 0) cnt[v]++;
                        }
                    int best = -1, bv = 0;
                    for (int k = 0; k < 5; k++) if (cnt[k] > bv) { bv = cnt[k]; best = k; }
                    if (best >= 0) next[j * gw + i] = best; else any = true;
                }
            cls = next;
            if (!any) break;
        }
        for (int k = 0; k < n; k++) if (cls[k] < 0) cls[k] = Low;

        // Khoảng cách (m) từ ô núi tới chỗ đi được gần nhất → núi càng vào sâu càng cao
        var dist = new float[n];
        for (int k = 0; k < n; k++) dist[k] = cls[k] == Mount ? 1e6f : 0f;
        float d1 = Cell, d2 = Cell * 1.4142f;
        for (int j = 0; j < gh; j++)
            for (int i = 0; i < gw; i++)
            {
                int k = j * gw + i; float v = dist[k];
                if (i > 0) v = Mathf.Min(v, dist[k - 1] + d1);
                if (j > 0) v = Mathf.Min(v, dist[k - gw] + d1);
                if (i > 0 && j > 0) v = Mathf.Min(v, dist[k - gw - 1] + d2);
                if (i < gw - 1 && j > 0) v = Mathf.Min(v, dist[k - gw + 1] + d2);
                dist[k] = v;
            }
        for (int j = gh - 1; j >= 0; j--)
            for (int i = gw - 1; i >= 0; i--)
            {
                int k = j * gw + i; float v = dist[k];
                if (i < gw - 1) v = Mathf.Min(v, dist[k + 1] + d1);
                if (j < gh - 1) v = Mathf.Min(v, dist[k + gw] + d1);
                if (i < gw - 1 && j < gh - 1) v = Mathf.Min(v, dist[k + gw + 1] + d2);
                if (i > 0 && j < gh - 1) v = Mathf.Min(v, dist[k + gw - 1] + d2);
                dist[k] = v;
            }

        // Độ cao gốc theo màu
        var baseH = new float[n];
        var lowClamp = new float[n];   // bản cắt ở 5.5m: dùng làm dốc thoai thoải vùng DỐC
        for (int j = 0; j < gh; j++)
            for (int i = 0; i < gw; i++)
            {
                int k = j * gw + i;
                float x = TX + i * Cell, z = TZ + j * Cell;
                int c = cls[k];
                float h = BaseHeight(c, x, z, dist[k]);
                // Vách có gờ (góc trên phải): đường vách thẳng ở z = CliffZ
                if (c != Mount && x > 172f && z > 140f && z < 172f) h = z >= CliffZ ? 5f + Noise(x, z, 0.3f) : CliffTop;
                baseH[k] = h;
                lowClamp[k] = Mathf.Min(h, 5.5f);
            }

        // Làm mềm: ranh giới mặc định = VÁCH (mềm 1m); vùng DỐC = dốc dài ~12m
        var sharp = Blur(Blur(baseH, 2), 2);
        var soft = Blur(Blur(lowClamp, 10), 10);
        hgt = new float[n];
        for (int j = 0; j < gh; j++)
            for (int i = 0; i < gw; i++)
            {
                int k = j * gw + i;
                float x = TX + i * Cell, z = TZ + j * Cell;
                float mask = Smooth(Mathf.Min(Mathf.Min(x - 12f, 40f - x), Mathf.Min(z - 166f, 190f - z)) / 4f);   // vùng DỐC
                float slope = sharp[k] > 6.5f ? sharp[k] : soft[k];
                hgt[k] = Mathf.Lerp(sharp[k], slope, mask);
            }

        // San phẳng nền nhà / đền / tháp... và các con dốc, rồi khoét vực
        var pre = (float[])hgt.Clone();
        foreach (var p in Pads()) ApplyPad(p, pre);
        foreach (var c in Chasms()) CarveChasm(c.a, c.b);
    }

    static float[] Blur(float[] src, int r)
    {
        var tmp = new float[src.Length]; var dst = new float[src.Length];
        float inv = 1f / (2 * r + 1);
        for (int j = 0; j < gh; j++)
            for (int i = 0; i < gw; i++)
            {
                float s = 0f;
                for (int d = -r; d <= r; d++) s += src[j * gw + Mathf.Clamp(i + d, 0, gw - 1)];
                tmp[j * gw + i] = s * inv;
            }
        for (int j = 0; j < gh; j++)
            for (int i = 0; i < gw; i++)
            {
                float s = 0f;
                for (int d = -r; d <= r; d++) s += tmp[Mathf.Clamp(j + d, 0, gh - 1) * gw + i];
                dst[j * gw + i] = s * inv;
            }
        return dst;
    }

    static float Sample(float[] a, float x, float z)
    {
        float fx = Mathf.Clamp((x - TX) / Cell, 0f, gw - 1.001f), fz = Mathf.Clamp((z - TZ) / Cell, 0f, gh - 1.001f);
        int i = (int)fx, j = (int)fz; float u = fx - i, v = fz - j;
        float h00 = a[j * gw + i], h10 = a[j * gw + i + 1], h01 = a[(j + 1) * gw + i], h11 = a[(j + 1) * gw + i + 1];
        return Mathf.Lerp(Mathf.Lerp(h00, h10, u), Mathf.Lerp(h01, h11, u), v);
    }

    /// <summary>Độ cao mặt đất tại (x, z) (sau khi dựng). Dùng để đặt quái / đồ đúng mặt đất.</summary>
    public static float Height(float x, float z)
    {
        if (hgt == null) Prepare();
        return Sample(hgt, x, z);
    }

    static int ClassAt(float x, float z)
    {
        int i = Mathf.Clamp(Mathf.RoundToInt((x - TX) / Cell), 0, gw - 1), j = Mathf.Clamp(Mathf.RoundToInt((z - TZ) / Cell), 0, gh - 1);
        return cls[j * gw + i];
    }

    static Vector3 G(Vector2 p) => new Vector3(p.x, Height(p.x, p.y), p.y);
    static Vector3 G(float x, float z) => new Vector3(x, Height(x, z), z);

    // ---------- San nền ----------
    class Pad
    {
        public Vector2 c; public float hx, hz, yaw, feather = 2.5f;
        public float h = float.NaN;           // NaN = lấy độ cao tại tâm
        public float h2 = float.NaN;          // khác NaN = dốc: h ở cạnh -X local → h2 ở cạnh +X local
        public bool keepMountain = true;      // không hạ núi (chỉ san chỗ đi được)
    }

    static void ApplyPad(Pad p, float[] pre)
    {
        float hc = float.IsNaN(p.h) ? Sample(pre, p.c.x, p.c.y) : p.h;
        float rad = Mathf.Sqrt(p.hx * p.hx + p.hz * p.hz) + p.feather;
        float cs = Mathf.Cos(p.yaw * Mathf.Deg2Rad), sn = Mathf.Sin(p.yaw * Mathf.Deg2Rad);
        int i0 = Mathf.Max(0, (int)((p.c.x - rad - TX) / Cell)), i1 = Mathf.Min(gw - 1, (int)((p.c.x + rad - TX) / Cell) + 1);
        int j0 = Mathf.Max(0, (int)((p.c.y - rad - TZ) / Cell)), j1 = Mathf.Min(gh - 1, (int)((p.c.y + rad - TZ) / Cell) + 1);
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float x = TX + i * Cell - p.c.x, z = TZ + j * Cell - p.c.y;
                // vào hệ trục của nền (yaw theo kiểu Unity: +X local = (cos, -sin))
                float lx = x * cs - z * sn, lz = x * sn + z * cs;
                float ox = Mathf.Max(Mathf.Abs(lx) - p.hx, 0f), oz = Mathf.Max(Mathf.Abs(lz) - p.hz, 0f);
                float o = Mathf.Sqrt(ox * ox + oz * oz);
                if (o >= p.feather) continue;
                int k = j * gw + i;
                if (p.keepMountain && cls[k] == Mount && o > 0f) continue;
                float target = float.IsNaN(p.h2) ? hc : Mathf.Lerp(hc, p.h2, Mathf.Clamp01((lx + p.hx) / (2f * p.hx)));
                hgt[k] = Mathf.Lerp(hgt[k], target, 1f - Smooth(o / p.feather));
            }
    }

    // ---------- Vực ----------
    struct Seg { public Vector2 a, b; public Seg(Vector2 a, Vector2 b) { this.a = a; this.b = b; } }

    /// <summary>2 vực phải nhảy qua (gạch chéo trên bản đồ), kéo dài thêm 2.5m mỗi đầu để không đi vòng được.</summary>
    static IEnumerable<Seg> Chasms()
    {
        yield return Extend(M(1010, 630), M(1120, 810), 2.5f);   // vực chéo: cao nguyên → ngã ba
        yield return Extend(M(975, 815), M(1075, 850), 2.5f);    // vực ngắn: ngã ba → dải đất xuống thang H3
    }

    static Seg Extend(Vector2 a, Vector2 b, float e) { var d = (b - a).normalized; return new Seg(a - d * e, b + d * e); }

    const float ChasmHalf = 0.8f;   // nửa bề rộng đáy vực → miệng vực ~1.8m

    static void CarveChasm(Vector2 a, Vector2 b)
    {
        float rad = 3f;
        int i0 = Mathf.Max(0, (int)((Mathf.Min(a.x, b.x) - rad - TX) / Cell)), i1 = Mathf.Min(gw - 1, (int)((Mathf.Max(a.x, b.x) + rad - TX) / Cell));
        int j0 = Mathf.Max(0, (int)((Mathf.Min(a.y, b.y) - rad - TZ) / Cell)), j1 = Mathf.Min(gh - 1, (int)((Mathf.Max(a.y, b.y) + rad - TZ) / Cell));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                var p = new Vector2(TX + i * Cell, TZ + j * Cell);
                float d = DistToSeg(p, a, b);
                int k = j * gw + i;
                if (hgt[k] > 17f) continue;   // núi giữ nguyên
                if (d < ChasmHalf) hgt[k] = -8f;
                else if (d < ChasmHalf + 0.3f) hgt[k] = Mathf.Lerp(-8f, hgt[k], (d - ChasmHalf) / 0.3f);
            }
    }

    static float DistToSeg(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
        return Vector2.Distance(p, a + ab * t);
    }

    // =====================================================================
    // DỮ LIỆU MÀN (vị trí theo pixel ảnh 2212 x 1659)
    // =====================================================================

    class HouseDef
    {
        public string name; public Vector2 pos; public int nx, nz, stories; public bool roof = true, ruin, enter, locked;
        public Vector2 doorToward; public int seed;
        public HouseDef(string n, Vector2 p, int nx, int nz, int st, Vector2 toward, int seed)
        { name = n; pos = p; this.nx = nx; this.nz = nz; stories = st; doorToward = toward; this.seed = seed; }
        public float Yaw
        {
            get { var d = doorToward - pos; return Mathf.Atan2(-d.x, -d.y) * Mathf.Rad2Deg; }   // mặt cửa (-Z local) quay về doorToward
        }
    }

    static List<HouseDef> houses;
    static List<HouseDef> Houses()
    {
        if (houses != null) return houses;
        var village = new Vector2(40f, 58f);   // giữa làng xuất phát
        var top = new Vector2(120f, 172f);     // đường đi vùng trên
        houses = new List<HouseDef>
        {
            // ---- Làng xuất phát (xanh đậm, 0m)
            new HouseDef("Nha_Vao_1", M(295, 795), 5, 4, 1, village, 101) { enter = true },
            new HouseDef("Nha2_1", M(525, 812), 4, 4, 2, village, 102),
            new HouseDef("Nha2_2", M(85, 1070), 4, 4, 2, village, 103),
            new HouseDef("Nha_Vao_2", M(445, 1020), 5, 4, 1, village, 104) { enter = true },
            new HouseDef("Nha2_KhoaC2", M(700, 1085), 6, 4, 2, village, 105) { enter = true, locked = true },
            new HouseDef("Nha1_1", M(195, 1230), 3, 3, 1, village, 106),
            new HouseDef("Nha1_2", M(92, 1325), 3, 3, 1, village, 107),
            new HouseDef("Nha1_3", M(188, 1445), 3, 3, 1, village, 108),
            new HouseDef("Nha1_4", M(105, 1540), 3, 3, 1, village, 109),
            new HouseDef("Nha3_1", M(390, 1478), 4, 4, 3, village, 110),
            // ---- Làng đổ nát (xanh nhạt, 5m)
            new HouseDef("NhaDo_1", M(880, 50), 4, 4, 1, new Vector2(98f, 160f), 201) { ruin = true },
            new HouseDef("Nha_Vao_3", M(665, 230), 5, 4, 1, top, 202) { enter = true },
            new HouseDef("NhaDo_2", M(975, 235), 3, 3, 1, top, 203) { ruin = true },
            new HouseDef("NhaDo_3", M(855, 295), 3, 3, 1, top, 204) { ruin = true },
            new HouseDef("NhaDo_4", M(1190, 240), 5, 5, 1, top, 205) { ruin = true },
            new HouseDef("Mieu_ChanVach", M(1760, 230), 2, 2, 1, M(1850, 230), 206),
        };
        return houses;
    }

    static readonly Vector2 TowerPos = M(2120, 80);
    static readonly Vector2 WindmillPos = M(510, 520);
    static readonly Rect Temple = Rect.MinMaxRect(M(1520, 0).x, M(0, 830).y, M(1885, 0).x, M(0, 625).y);   // đền chứa K1
    static readonly Vector2 GateA = M(1060, 1105), GateB = M(1245, 985), GateRoute = M(1110, 1060);
    static readonly float ClimbX = 228f;   // chỗ leo vách có gờ

    // Lối tắt: dải đất mũi K2 → dốc xuống → mép vách 7m, nhảy xuống làng
    const float ShortcutZ = 106f, ShortcutWallX = 66f, ShortcutLedgeH = 7f;

    static List<Pad> Pads()
    {
        var list = new List<Pad>();
        foreach (var hd in Houses())
            list.Add(new Pad { c = hd.pos, hx = hd.nx + 1.5f, hz = hd.nz + 1.5f, yaw = hd.Yaw, feather = 3f });
        list.Add(new Pad { c = TowerPos, hx = 3.5f, hz = 3.5f, feather = 3f });
        list.Add(new Pad { c = WindmillPos, hx = 6f, hz = 6f, feather = 3f });
        list.Add(new Pad { c = Temple.center, hx = Temple.width * 0.5f + 3f, hz = Temple.height * 0.5f + 3f, h = 14f, feather = 4f });
        // Cổng C1: dải phẳng dọc tường
        var gd = GateB - GateA; float gyaw = -Mathf.Atan2(gd.y, gd.x) * Mathf.Rad2Deg;
        list.Add(new Pad { c = (GateA + GateB) * 0.5f, hx = gd.magnitude * 0.5f + 4f, hz = 5f, yaw = gyaw, h = 10f, feather = 3f });
        // Hai bờ vực: phẳng cho dễ nhảy
        int ci = 0;
        foreach (var s in Chasms())
        {
            var d = s.b - s.a;
            list.Add(new Pad { c = (s.a + s.b) * 0.5f, hx = d.magnitude * 0.5f, hz = 3.5f, yaw = -Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, h = ci == 0 ? 14f : 13.5f, feather = 2f });
            ci++;
        }
        // Thang H3: dải đất (13m) dừng ở vách cao 3m, dưới là khoảng trống vàng (10m) trước cổng C1
        list.Add(new Pad { c = new Vector2(116f, 85.2f), hx = 4.2f, hz = 4.7f, h = 13f, feather = 0.6f });
        list.Add(new Pad { c = new Vector2(123f, 73.8f), hx = 5f, hz = 5.2f, h = 10f, feather = 0.6f });
        // Thang H5: mép rừng vàng (10m) dựng đứng xuống dải xanh nhạt (5m)
        list.Add(new Pad { c = new Vector2(173.5f, 28.5f), hx = 2.6f, hz = 4.5f, yaw = -15f, h = 10f, feather = 0.6f });
        list.Add(new Pad { c = new Vector2(180.8f, 26.5f), hx = 2.4f, hz = 4.5f, yaw = -15f, h = 5f, feather = 0.6f });
        // Chân vách có gờ (bắc) phẳng 5m
        list.Add(new Pad { c = new Vector2(ClimbX, 159f), hx = 7f, hz = 4.5f, h = 5f, feather = 2f });
        // Lối tắt K2: mép vách 7m (nhảy xuống làng) → dốc lên mũi đất (14m); dưới vách = đất làng
        list.Add(new Pad { c = new Vector2(ShortcutWallX + 1.25f, ShortcutZ), hx = 1.25f, hz = 3f, h = ShortcutLedgeH - 0.1f, feather = 0.6f, keepMountain = false });
        list.Add(new Pad { c = new Vector2(74.6f, ShortcutZ), hx = 6.1f, hz = 3f, h = ShortcutLedgeH, h2 = 14f, feather = 0.8f, keepMountain = false });
        list.Add(new Pad { c = new Vector2(60f, ShortcutZ), hx = 6f, hz = 4f, h = 0f, feather = 2f, keepMountain = false });
        // Tượng Phật
        foreach (var cp in Checkpoints()) list.Add(new Pad { c = cp.pos, hx = 2f, hz = 2f, feather = 2f });
        return list;
    }

    struct CpDef { public string id, name; public Vector2 pos; public Vector2 face; }
    static IEnumerable<CpDef> Checkpoints()
    {
        yield return new CpDef { id = "L1_DauMan", name = "Làng dưới chân núi", pos = M(610, 1555), face = M(680, 1450) };
        yield return new CpDef { id = "L1_ChanVach", name = "Chân vách đá", pos = M(1850, 230), face = M(1760, 230) };
        yield return new CpDef { id = "L1_Nui", name = "Sườn núi", pos = M(1497, 930), face = M(1497, 800) };
        yield return new CpDef { id = "L1_PhongBoss", name = "Lâu đài Sói", pos = new Vector2(238f, 6f), face = Castle.center };
    }

    // =====================================================================
    // ĐỊA HÌNH
    // =====================================================================

    static void BuildTerrain(Transform parent)
    {
        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Terrain", "Level1");
        string path = OutDir + "/Level1Terrain.asset";
        var data = AssetDatabase.LoadAssetAtPath<TerrainData>(path);
        if (!data) { data = new TerrainData(); AssetDatabase.CreateAsset(data, path); }
        data.heightmapResolution = Res;
        data.size = new Vector3(SX, SY, SZ);
        data.alphamapResolution = 512;
        var h = new float[Res, Res];
        for (int iz = 0; iz < Res; iz++)
            for (int ix = 0; ix < Res; ix++)
            {
                float x = TX + ix * SX / (Res - 1), z = TZ + iz * SZ / (Res - 1);
                h[iz, ix] = Mathf.Clamp01((Sample(hgt, x, z) - TY) / SY);
            }
        data.SetHeights(0, 0, h);

        const string FL = Fantasy + "TerrainLayers/";
        var layers = new[]
        {
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_grass.terrainlayer"),   // 0 cỏ
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_rock.terrainlayer"),    // 1 đá
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_road.terrainlayer"),    // 2 đường đất
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_stones.terrainlayer"),  // 3 sỏi
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_soil.terrainlayer"),    // 4 đất trơn
        };
        if (System.Array.Exists(layers, l => l == null)) { Debug.LogError("[Level1] Thiếu lớp đất của gói Fantasy landscape."); return; }
        data.terrainLayers = layers;
        int ar = data.alphamapResolution;
        var a = new float[ar, ar, 5];
        for (int az = 0; az < ar; az++)
            for (int ax = 0; ax < ar; ax++)
            {
                float nx = ax / (float)(ar - 1), nz = az / (float)(ar - 1);
                float x = TX + nx * SX, z = TZ + nz * SZ;
                float steep = data.GetSteepness(nx, nz);
                int c = ClassAt(x, z);
                float pn = Mathf.PerlinNoise(x * 0.07f + 2f, z * 0.07f + 9f);
                float rest = 1f;
                float rock = Mathf.Max(Smooth((steep - 28f) / 14f), c == Mount ? 0.85f : 0f);
                rest -= rock;
                float stones = Mathf.Min(rest, Smooth((steep - 14f) / 10f) * 0.8f + (c == Brown ? 0.35f * pn : 0f));
                rest -= stones;
                float soil = Mathf.Min(rest, c == Yel ? 0.55f * pn + 0.15f : (c == Low && !InValley(x, z)) ? Mathf.Clamp01(pn * 1.4f - 0.45f) : 0.1f * pn);
                rest -= soil;
                a[az, ax, 0] = Mathf.Max(0f, rest);
                a[az, ax, 1] = rock; a[az, ax, 2] = 0f; a[az, ax, 3] = stones; a[az, ax, 4] = soil;
            }
        data.SetAlphamaps(0, 0, a);
        EditorUtility.SetDirty(data);

        var go = Terrain.CreateTerrainGameObject(data);
        go.name = "Terrain_Level1";
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(TX, TY, TZ);
        var t = go.GetComponent<Terrain>();
        t.materialTemplate = AssetDatabase.LoadAssetAtPath<Material>("Assets/Terrain/TerrainLit.mat");
        t.heightmapPixelError = 3f;
        t.basemapDistance = 250f;
        // Lấy layer / cài đặt từ Terrain của Màn 1 cũ (scene Game) cho giống
        foreach (var r in tplRoots)
            foreach (var old in r.GetComponentsInChildren<Terrain>(true))
                if (old.name == "Terrain_Man1") { go.layer = old.gameObject.layer; t.heightmapPixelError = old.heightmapPixelError; }
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // =====================================================================
    // CÔNG CỤ DỰNG (giống Man1Builder)
    // =====================================================================

    static GameObject[] tplRoots;

    /// <summary>Tìm object mẫu trong scene Game theo đường dẫn "Gốc/Con/Cháu".</summary>
    static GameObject Tpl(string path)
    {
        int slash = path.IndexOf('/');
        string rootName = slash < 0 ? path : path.Substring(0, slash);
        foreach (var r in tplRoots)
            if (r.name == rootName)
            {
                if (slash < 0) return r;
                var t = r.transform.Find(path.Substring(slash + 1));
                if (t) return t.gameObject;
            }
        Debug.LogError("[Level1] Không thấy mẫu " + path + " trong scene Game");
        return null;
    }

    static T TplComponent<T>() where T : Component
    {
        foreach (var r in tplRoots)
        {
            var c = r.GetComponentInChildren<T>(true);
            if (c) return c;
        }
        Debug.LogError("[Level1] Không thấy mẫu " + typeof(T).Name + " trong scene Game");
        return null;
    }

    static Transform Group(Transform parent, string name)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        return g;
    }

    static Transform KitPiece(string n, Transform parent, Vector3 localPos, float yaw, Vector3 scale, bool box = true)
    {
        var holder = new GameObject(n).transform;
        holder.SetParent(parent, false);
        holder.localPosition = localPos;
        holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.localScale = scale;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + n + ".fbx");
        if (!asset) { Debug.LogError("[Level1] Thiếu model " + n); return holder; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder);
        inst.transform.localPosition = Vector3.zero;
        foreach (var tr in inst.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic);
        if (box)
        {
            var b = LocalBounds(holder);
            var bc = holder.gameObject.AddComponent<BoxCollider>();
            bc.center = b.center; bc.size = b.size;
        }
        return holder;
    }

    /// <summary>Va chạm theo đúng hình model (tường có lỗ cửa: đi qua lỗ được).</summary>
    static void MeshColliders(Transform holder)
    {
        foreach (var mf in holder.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
    }

    static Bounds LocalBounds(Transform root)
    {
        bool first = true; var b = new Bounds();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = root.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    static Transform KitCentered(string n, Transform parent, Vector3 localPos, float yaw, Vector3 scale, float zOffset = 0f)
    {
        var holder = KitPiece(n, parent, localPos, yaw, scale, false);
        if (holder.childCount == 0) return holder;
        var b = LocalBounds(holder);
        holder.GetChild(0).localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z + zOffset);
        return holder;
    }

    static Material KitMat(string fbx, string mat)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Kit + fbx + ".fbx"))
            if (o is Material m && m.name == mat) return m;
        Debug.LogWarning("[Level1] Không thấy vật liệu " + mat);
        return null;
    }

    static Material TiledMat(string name, string fbx, string mat, Vector2 tiles)
    {
        const string dir = "Assets/Materials/Level1";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/Materials", "Level1");
        string p = dir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        var src = KitMat(fbx, mat);
        if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, p); }
        else m.CopyPropertiesFromMaterial(src);
        m.SetTextureScale("_BaseMap", tiles);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void FloorPlane(Transform parent, string name, Vector3 center, Vector2 size, Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Plane);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = new Vector3(size.x / 10f, 1f, size.y / 10f);
        go.GetComponent<Renderer>().sharedMaterial = m;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    static void Pillar(Transform parent, Vector3 pos, float height, float r, Material m)
    {
        var g = Group(parent, "Cot");
        g.localPosition = pos;
        var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Than"; body.transform.SetParent(g, false);
        body.transform.localPosition = Vector3.up * height * 0.5f;
        body.transform.localScale = new Vector3(r * 2f, height * 0.5f, r * 2f);
        body.GetComponent<Renderer>().sharedMaterial = m;
        foreach (var y in new[] { 0.2f, height - 0.2f })
        {
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cap.name = y < 1f ? "De" : "Mu"; cap.transform.SetParent(g, false);
            cap.transform.localPosition = Vector3.up * y;
            cap.transform.localScale = new Vector3(r * 2.6f, 0.4f, r * 2.6f);
            cap.GetComponent<Renderer>().sharedMaterial = m;
        }
        foreach (var tr in g.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic);
    }

    /// <summary>Khối đá hộp (leo, bệ). Tọa độ thế giới: tâm đáy + cỡ.</summary>
    static GameObject RockBox(Transform parent, string name, Vector3 center, Vector3 size, float yaw = 0f)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/ClimbRock.mat");
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        return go;
    }

    /// <summary>
    /// Dãy tường bám mặt đất từ a tới b (tọa độ thế giới x, z), mặt gạch quay về 'outward'.
    /// Mỗi mảnh đặt theo độ cao đất ở chỗ nó, lún xuống 'sink' m. gaps = khoảng trống (m tính từ a).
    /// </summary>
    static void WallLineGround(Transform parent, Vector2 a, Vector2 b, Vector3 outward, float s, float sink, params Vector2[] gaps)
    {
        float len = Vector2.Distance(a, b);
        Vector2 dir = (b - a).normalized;
        float yaw = Quaternion.LookRotation(outward).eulerAngles.y;
        var segs = new List<Vector2>();
        float start = 0f;
        foreach (var g in gaps) { if (g.x > start) segs.Add(new Vector2(start, g.x)); start = g.y; }
        if (len > start) segs.Add(new Vector2(start, len));
        foreach (var sg in segs)
        {
            float l = sg.y - sg.x;
            int n = Mathf.Max(1, Mathf.RoundToInt(l / (WallLen * s)));
            float sx = l / (n * WallLen);
            for (int i = 0; i < n; i++)
            {
                var p = a + dir * (sg.x + (i + 0.5f) * l / n);
                float y = Mathf.Min(Height(p.x - dir.x * l / n * 0.5f, p.y - dir.y * l / n * 0.5f),
                                    Height(p.x + dir.x * l / n * 0.5f, p.y + dir.y * l / n * 0.5f)) - sink;
                var piece = KitPiece("Wall_UnevenBrick_Straight", parent, Vector3.zero, 0f, new Vector3(sx, s * 1.15f, s));
                piece.SetPositionAndRotation(new Vector3(p.x, y, p.y), Quaternion.Euler(0f, yaw, 0f));
            }
        }
    }

    static Ladder MakeLadder(Transform parent, string name, Vector3 worldPos, float yaw, float height)
    {
        var src = Tpl("KhuCu_Test/HillsRegion/DaiCao/Ladder_DaiCao");
        var railMat = src.transform.Find("Rail_L").GetComponent<Renderer>().sharedMaterial;
        var rungMat = src.transform.Find("Rung0").GetComponent<Renderer>().sharedMaterial;
        var go = Object.Instantiate(src, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yaw, 0f));
        for (int i = go.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(go.transform.GetChild(i).gameObject);
        System.Action<string, Vector3, Vector3, Material> bar = (n, p, s, m) =>
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = n; Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(go.transform, false);
            c.transform.localPosition = p; c.transform.localScale = s;
            c.GetComponent<Renderer>().sharedMaterial = m;
        };
        bar("Rail_L", new Vector3(-0.27f, height * 0.5f, 0f), new Vector3(0.06f, height, 0.07f), railMat);
        bar("Rail_R", new Vector3(0.27f, height * 0.5f, 0f), new Vector3(0.06f, height, 0.07f), railMat);
        int k = 0;
        for (float y = 0.3f; y < height - 0.1f; y += 0.3f) bar("Rung" + k++, new Vector3(0f, y, 0f), new Vector3(0.5f, 0.04f, 0.04f), rungMat);
        var l = go.GetComponent<Ladder>();
        l.height = height;
        return l;
    }

    /// <summary>
    /// Thang leo vách tự dò: đứng ở điểm THẤP .low. (dưới chân vách), dò theo hướng .dir. (hướng người leo nhìn vào vách)
    /// tới chỗ đất cao lên, dựng 1 khối đá phẳng mặt làm vách rồi dựng thang sát vách.
    /// </summary>
    static Ladder CliffLadder(Transform parent, string name, Vector2 low, Vector2 dir)
    {
        dir.Normalize();
        float lowH = Height(low.x, low.y), wallT = 0f;
        for (float t = 0f; t <= 12f; t += 0.1f)
            if (Height(low.x + dir.x * t, low.y + dir.y * t) > lowH + 0.8f) { wallT = t; break; }
        Vector2 face = low + dir * (wallT - 0.7f);              // mặt vách (khối đá) lùi ra phía thấp
        float top = Height(low.x + dir.x * (wallT + 2.5f), low.y + dir.y * (wallT + 2.5f));
        float bottom = Height(face.x - dir.x * 0.4f, face.y - dir.y * 0.4f);
        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
        float depth = 3.3f;
        var c = face + dir * (depth * 0.5f);
        RockBox(parent, name + "_Vach", new Vector3(c.x, (top + bottom - 1f) * 0.5f, c.y), new Vector3(2.6f, top - bottom + 1f, depth), yaw);
        Vector2 foot = face - dir * 0.05f;
        return MakeLadder(parent, name, new Vector3(foot.x, bottom, foot.y), yaw, top - bottom);
    }

    // =====================================================================
    // NHÀ
    // =====================================================================

    static void BuildHouses(Transform parent)
    {
        var g = Group(parent, "Nha");
        foreach (var hd in Houses())
        {
            var p = hd.pos;
            float y = float.MaxValue;   // đặt theo chỗ thấp nhất của nền (khỏi lơ lửng)
            for (int k = 0; k < 9; k++) y = Mathf.Min(y, Height(p.x + (k % 3 - 1) * hd.nx, p.y + (k / 3 - 1) * hd.nz));
            var h = House(g, hd, new Vector3(p.x, y - 0.05f, p.y));
            if (hd.locked) lockedHouse = h;
        }
        // Tháp 9m có thang (mặt -Z local quay về đường đi phía tây)
        var tower = House(g, new HouseDef("Thap9", TowerPos, 2, 2, 3, new Vector2(200f, 172f), 301) { roof = false },
                          G(TowerPos) - Vector3.up * 0.05f, true);
        towerTop = tower;
        float top = WallH * 3f;
        var solid = tower.gameObject.AddComponent<BoxCollider>();
        solid.center = new Vector3(0f, top * 0.5f, 0f);
        solid.size = new Vector3(4.2f, top, 4.2f);
        for (int ix = -1; ix <= 1; ix += 2)
            for (int iz = -1; iz <= 1; iz += 2)
                KitPiece("Floor_Brick", tower, new Vector3(ix, top, iz), 0f, Vector3.one, false);
        var lad = MakeLadder(tower, "Ladder_Thap9", Vector3.zero, 0f, top);
        lad.transform.localPosition = new Vector3(0f, 0f, -2.17f);
        lad.transform.localRotation = Quaternion.identity;
    }

    static Transform lockedHouse, towerTop;

    /// <summary>Nhà nx x nz mảnh tường (2m / mảnh), cửa ở giữa mặt -Z local.</summary>
    static Transform House(Transform parent, HouseDef hd, Vector3 pos, bool tower = false)
    {
        var h = Group(parent, hd.name);
        h.position = pos;
        h.rotation = Quaternion.Euler(0f, hd.Yaw, 0f);
        var rnd = new System.Random(hd.seed);
        string[] kinds = { "Wall_UnevenBrick_Straight", "Wall_UnevenBrick_Window_Wide_Round", "Wall_UnevenBrick_Window_Thin_Round", "Wall_UnevenBrick_Straight" };
        Vector3[] outs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        for (int st = 0; st < hd.stories; st++)
            for (int side = 0; side < 4; side++)
            {
                Vector3 o = outs[side];
                Vector3 along = Vector3.Cross(Vector3.up, o);
                bool even = side % 2 == 0;
                int count = even ? hd.nx : hd.nz;
                float hOut = even ? hd.nz : hd.nx, hAlong = count;
                for (int i = 0; i < count; i++)
                {
                    bool isDoor = !tower && side == 2 && st == 0 && i == count / 2;
                    if (hd.ruin && !isDoor && rnd.NextDouble() < 0.35) continue;
                    if (hd.ruin && st > 0) continue;
                    string model = isDoor ? "Wall_UnevenBrick_Door_Round" : kinds[rnd.Next(kinds.Length)];
                    if (st == 0 && !isDoor && model.Contains("Window") && rnd.NextDouble() < 0.5) model = "Wall_UnevenBrick_Straight";
                    Vector3 p = o * hOut + along * (-hAlong + 1f + 2f * i) + Vector3.up * (WallH * st);
                    bool openDoor = isDoor && hd.enter;
                    var piece = KitPiece(model, h, p, side * 90f, Vector3.one, !openDoor);
                    if (openDoor) MeshColliders(piece);
                    if (isDoor && !hd.enter) KitCentered("Door_1_Round", h, p, side * 90f, Vector3.one, -0.1f);
                    if (isDoor && hd.locked) lockedDoorLocal = p;
                }
            }
        float[] cyaw = { 0f, 90f, 180f, 270f };
        Vector3[] corners = { new Vector3(hd.nx, 0, hd.nz), new Vector3(hd.nx, 0, -hd.nz), new Vector3(-hd.nx, 0, -hd.nz), new Vector3(-hd.nx, 0, hd.nz) };
        int floors = hd.ruin ? 1 : hd.stories;
        for (int st = 0; st < floors; st++)
            for (int c = 0; c < 4; c++)
                KitPiece("Corner_Exterior_Brick", h, corners[c] + Vector3.up * (WallH * st), cyaw[c], Vector3.one, false);
        if (hd.roof && !hd.ruin)
        {
            string n1 = "Roof_RoundTiles_" + (2 * hd.nx) + "x" + (2 * hd.nz), n2 = "Roof_RoundTiles_" + (2 * hd.nz) + "x" + (2 * hd.nx);
            string n = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + n1 + ".fbx") ? n1 : n2;
            var roof = KitPiece(n, h, Vector3.up * (WallH * hd.stories), 0f, Vector3.one, false);
            var b = LocalBounds(roof);
            if (hd.nx != hd.nz && (b.size.x > b.size.z) != (hd.nx > hd.nz)) roof.localRotation = Quaternion.Euler(0f, 90f, 0f);
        }
        if (hd.ruin)
            for (int k = 0; k < 10; k++)
            {
                float rx = (float)(rnd.NextDouble() * 2 - 1) * (hd.nx + 1f), rz = (float)(rnd.NextDouble() * 2 - 1) * (hd.nz + 1f);
                KitPiece("Prop_Brick" + (1 + rnd.Next(4)), h, new Vector3(rx, 0.05f, rz), rnd.Next(360), Vector3.one * 1.5f, false);
            }
        return h;
    }

    static Vector3 lockedDoorLocal;

    // =====================================================================
    // ĐỀN (chìa K1), LÂU ĐÀI BOSS, CỐI XAY, CÂY
    // =====================================================================

    static Vector3 templeKeySpot;

    static void BuildTemple(Transform parent)
    {
        var g = Group(parent, "Den_K1");
        var rock = KitMat("Corner_Exterior_Brick", "MI_RockTrim");
        float y = 14f, s = 1.6f;
        Vector2 a = new Vector2(Temple.xMin, Temple.yMin), b = new Vector2(Temple.xMax, Temple.yMax);
        float gate = Temple.center.x;
        // Tường 4 mặt, cửa vào rộng 5m ở giữa mặt bắc (phía đường đi)
        WallLineGround(g, new Vector2(a.x, b.y), new Vector2(b.x, b.y), Vector3.forward, s, 0.4f, new Vector2(gate - a.x - 2.5f, gate - a.x + 2.5f));
        WallLineGround(g, new Vector2(a.x, a.y), new Vector2(b.x, a.y), Vector3.back, s, 0.4f);
        WallLineGround(g, new Vector2(a.x, a.y), new Vector2(a.x, b.y), Vector3.left, s, 0.4f);
        WallLineGround(g, new Vector2(b.x, a.y), new Vector2(b.x, b.y), Vector3.right, s, 0.4f);
        Pillar(g, new Vector3(gate - 3.2f, y, b.y), 6.5f, 0.6f, rock);
        Pillar(g, new Vector3(gate + 3.2f, y, b.y), 6.5f, 0.6f, rock);
        foreach (var c in new[] { new Vector2(a.x, a.y), new Vector2(b.x, a.y), new Vector2(a.x, b.y), new Vector2(b.x, b.y) })
            Pillar(g, new Vector3(c.x, y, c.y), 6f, 0.9f, rock);
        FloorPlane(g, "SanDen", new Vector3(Temple.center.x, y + 0.04f, Temple.center.y), Temple.size,
                   TiledMat("L1_SanDen", "Floor_UnevenBrick", "MI_UnevenBrick", Temple.size * 0.5f));
        // Viền trong (khung đôi trên bản đồ) = hàng cột cách tường 4m
        for (float x = a.x + 4f; x <= b.x - 4f + 0.01f; x += (b.x - a.x - 8f) / 4f)
        {
            Pillar(g, new Vector3(x, y, a.y + 4f), 5f, 0.45f, rock);
            Pillar(g, new Vector3(x, y, b.y - 4f), 5f, 0.45f, rock);
        }
        // Bệ thờ đặt chìa K1
        var k1 = M(1700, 760);
        RockBox(g, "BeTho", new Vector3(k1.x, y + 0.5f, k1.y), new Vector3(1.6f, 1f, 1.2f));
        templeKeySpot = new Vector3(k1.x, y + 1.02f, k1.y);
    }

    static void BuildCastle(Transform parent)
    {
        var g = Group(parent, "LauDai_Boss");
        var rock = KitMat("Corner_Exterior_Brick", "MI_RockTrim");
        float y = CastleFloor;
        float x0 = Castle.xMin, x1 = Castle.xMax, z0 = Castle.yMin, z1 = Castle.yMax;
        float door = M(0, 1530).y;   // lối vào ở tường tây (mũi tên trên bản đồ)
        WallLineGround(g, new Vector2(x0, z0), new Vector2(x0, z1), Vector3.left, 1f, 0.3f, new Vector2(door - z0 - 3f, door - z0 + 3f));
        WallLineGround(g, new Vector2(x1, z0), new Vector2(x1, z1), Vector3.right, 1f, 0.3f);
        WallLineGround(g, new Vector2(x0, z0), new Vector2(x1, z0), Vector3.back, 1f, 0.3f);
        WallLineGround(g, new Vector2(x0, z1), new Vector2(x1, z1), Vector3.forward, 1f, 0.3f);
        Pillar(g, new Vector3(x0, y, door - 3.6f), 4.5f, 0.6f, rock);
        Pillar(g, new Vector3(x0, y, door + 3.6f), 4.5f, 0.6f, rock);
        foreach (var c in new[] { new Vector2(x0, z0), new Vector2(x1, z0), new Vector2(x0, z1), new Vector2(x1, z1) })
            Pillar(g, new Vector3(c.x, y, c.y), 4.5f, 0.9f, rock);
        FloorPlane(g, "SanLauDai", new Vector3(Castle.center.x, y + 0.04f, Castle.center.y), Castle.size,
                   TiledMat("L1_SanLauDai", "Floor_Brick", "MI_Brick", Castle.size * 0.5f));
        foreach (var px in new[] { x0 + 9f, x1 - 9f })
            foreach (var pz in new[] { z0 + 9f, z1 - 9f })
                Pillar(g, new Vector3(px, y, pz), 5f, 0.6f, rock);
    }

    static void BuildNature(Transform parent)
    {
        var g = Group(parent, "ThienNhien");
        var wm = AssetDatabase.LoadAssetAtPath<GameObject>(Fantasy + "Town/Prefabs/Windmill.prefab");
        if (wm)
        {
            var w = (GameObject)PrefabUtility.InstantiatePrefab(wm, g);
            w.transform.SetPositionAndRotation(G(WindmillPos) - Vector3.up * 0.1f, Quaternion.Euler(0f, 30f, 0f));
        }
        string[] trees = { "Oak_tree1", "Oak_tree2", "Oak_tree3", "Pine_tree1", "Pine_tree2", "Pine_tree3", "Deciduous_tree1", "Deciduous_tree2", "Birch_tree1" };
        var rnd = new System.Random(7);
        // RỪNG trên bản đồ: tâm (pixel ảnh), bán kính (m), số cây
        var forests = new (Vector2 c, float r, int n)[]
        {
            (M(1550, 260), 9f, 8), (M(1900, 470), 10f, 10), (M(1455, 575), 9f, 8), (M(1300, 1240), 10f, 10), (M(1260, 1400), 9f, 8),
        };
        foreach (var f in forests)
        {
            int want = ClassAt(f.c.x, f.c.y), placed = 0;
            for (int tries = 0; tries < f.n * 6 && placed < f.n; tries++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f, rr = f.r * Mathf.Sqrt((float)rnd.NextDouble());
                var p = f.c + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * rr;
                if (ClassAt(p.x, p.y) != want || ClassAt(p.x + 2f, p.y) != want || ClassAt(p.x - 2f, p.y) != want) continue;
                var pf = AssetDatabase.LoadAssetAtPath<GameObject>(Fantasy + "Ambient-Occlusion-Trees/Prefabs/" + trees[rnd.Next(trees.Length)] + ".prefab");
                if (!pf) continue;
                var t = (GameObject)PrefabUtility.InstantiatePrefab(pf, g);
                t.transform.SetPositionAndRotation(G(p) - Vector3.up * 0.15f, Quaternion.Euler(0f, rnd.Next(360), 0f));
                t.transform.localScale *= 0.85f + (float)rnd.NextDouble() * 0.35f;
                placed++;
            }
        }
        // Đồ lặt vặt trong làng
        KitPiece("Prop_Wagon", g, G(M(560, 1330)), 40f, Vector3.one);
        KitPiece("Prop_Crate", g, G(M(330, 1220)), 10f, Vector3.one);
        KitPiece("Prop_Crate", g, G(M(340, 1232)) + Vector3.right * 1.1f, 40f, Vector3.one);
        KitPiece("Prop_Wagon", g, G(M(760, 140)), 160f, Vector3.one);
        KitPiece("Prop_Crate", g, G(M(1330, 150)), 25f, Vector3.one);
    }

    // =====================================================================
    // LỐI CHƠI
    // =====================================================================

    static void BuildGameplay(Transform build, Transform play, UnityEngine.SceneManagement.Scene scene)
    {
        // ---- Chỗ xuất phát (XP), nhìn theo mũi tên về phía tây bắc
        foreach (var r in scene.GetRootGameObjects())
            if (r.name == "PlayerSpawn")
            {
                var xp = M(680, 1590);
                r.transform.SetPositionAndRotation(G(xp) + Vector3.up * 0.15f, Quaternion.Euler(0f, -10f, 0f));
            }

        // ---- Tượng Phật
        var cps = Group(play, "TuongPhat");
        foreach (var cp in Checkpoints())
        {
            var src = Tpl("KhuCu_Test/Checkpoints/TuongPhat_Cong");
            var go = Object.Instantiate(src, cps);
            go.name = "TuongPhat_" + cp.id;
            var d = cp.face - cp.pos;
            go.transform.SetPositionAndRotation(G(cp.pos), Quaternion.Euler(0f, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 0f));
            var c = go.GetComponent<Checkpoint>();
            c.checkpointId = cp.id;
            c.displayName = cp.name;
        }

        // ---- Quái (Q trên bản đồ, loại xoay vòng Rake / Maria / Catfish)
        var q = Group(play, "Quai");
        var qs = new[]
        {
            // làng đổ nát (5m) + cửa dốc
            M(30, 60), M(535, 30), M(640, 60), M(1075, 60), M(1415, 58), M(130, 185), M(690, 155), M(535, 175),
            M(1080, 185), M(530, 262), M(1620, 178), M(1315, 230), M(990, 312),
            // cao nguyên
            M(1630, 555), M(1310, 605), M(1170, 615), M(1275, 750), M(1435, 725), M(1985, 780),
            // rừng vàng sau cổng C1
            M(1295, 1145), M(1215, 1245), M(1340, 1310), M(1440, 1340), M(1115, 1440), M(1220, 1510), M(1400, 1555),
        };
        string[] kinds = { "Rake", "Maria", "Catfish" };
        var rq = new System.Random(11);
        for (int i = 0; i < qs.Length; i++)
            Enemy(q, kinds[i % 3], "L1_Q" + (i + 1).ToString("00") + "_" + kinds[i % 3], G(qs[i]), rq.Next(360));

        // ---- Chìa khóa
        var keyGate = EnsureKey("Item_KeyL1Gate", "Pickup_KeyL1Gate", "KeyL1Gate", "Chìa khóa cổng đá",
                                "Mở cổng đá chắn lối xuống rừng phía nam, dẫn tới lâu đài của con sói.", out var keyGatePrefab);
        var keyHouse = EnsureKey("Item_KeyL1House", "Pickup_KeyL1House", "KeyL1House", "Chìa khóa nhà kho",
                                 "Rơi ra từ con sói ẩn mình trên núi. Mở căn nhà khóa trong làng dưới chân núi.", out var keyHousePrefab);
        var k1 = (GameObject)PrefabUtility.InstantiatePrefab(keyGatePrefab, play);
        k1.name = "Pickup_K1_CongDa";
        k1.transform.position = templeKeySpot;
        k1.GetComponent<ItemPickup>().pickupId = "L1_K1";

        // ---- Cổng C1 (tường đá chắn ngang thung lũng vàng, cửa ở chỗ đường đi qua)
        var gateG = Group(build, "Cong_C1");
        var gd = (GateB - GateA).normalized;
        Vector2 ga = GateA - gd * 3f, gb = GateB + gd * 3f;
        float gateAt = Vector2.Dot(GateRoute - ga, gd);
        var normal = new Vector3(gd.y, 0f, -gd.x);   // phía nam (phía rừng boss)
        WallLineGround(gateG, ga, gb, normal, 1.6f, 0.5f, new Vector2(gateAt - 1.6f, gateAt + 1.6f));
        var rockMat = KitMat("Corner_Exterior_Brick", "MI_RockTrim");
        var hingeP = ga + gd * (gateAt - 1.6f);
        float gy = Height(GateRoute.x, GateRoute.y);
        Pillar(gateG, new Vector3(hingeP.x - gd.x * 0.6f, gy, hingeP.y - gd.y * 0.6f), 6.2f, 0.6f, rockMat);
        Pillar(gateG, new Vector3(hingeP.x + gd.x * 3.8f, gy, hingeP.y + gd.y * 3.8f), 6.2f, 0.6f, rockMat);
        var doorSrc = TplComponent<Door>();
        var gate = Object.Instantiate(doorSrc.gameObject, play);
        gate.name = "Cong_C1_Cua";
        gate.transform.SetPositionAndRotation(new Vector3(hingeP.x, gy + 0.02f, hingeP.y),
                                              Quaternion.LookRotation(Vector3.Cross(new Vector3(gd.x, 0f, gd.y), Vector3.up)));
        var panel = gate.transform.Find("DoorPanel");
        var handle = gate.transform.Find("DoorPanel/Handle") ?? gate.transform.Find("Handle");
        if (handle) Object.DestroyImmediate(handle.gameObject);
        panel.localPosition = new Vector3(1.6f, 2.1f, 0f);
        panel.localRotation = Quaternion.identity;
        panel.localScale = new Vector3(3.2f, 4.2f, 0.12f);
        var gateMat = TiledMat("L1_CongGo", "Door_2_Round", "MI_WoodTrim_Wear", new Vector2(2f, 1f));
        if (gateMat) panel.GetComponent<Renderer>().sharedMaterial = gateMat;
        var gdoor = gate.GetComponent<Door>();
        gdoor.doorId = "L1_C1"; gdoor.displayName = "Cổng đá"; gdoor.keyItem = keyGate;

        // ---- Nhà khóa C2 (mở bằng K2) + rương troll bên trong
        if (lockedHouse)
        {
            var cd = Object.Instantiate(doorSrc.gameObject, lockedHouse);
            cd.name = "Cua_C2";
            var db = LocalBounds(KitCentered("Door_1_Round", lockedHouse, lockedDoorLocal, 180f, Vector3.one, -0.1f));
            Object.DestroyImmediate(lockedHouse.Find("Door_1_Round").gameObject);   // chỉ để đo cỡ cửa
            float w = db.size.x, hh = db.size.y;
            cd.transform.localPosition = lockedDoorLocal + new Vector3(w * 0.5f, 0.02f, 0f);
            cd.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var pn = cd.transform.Find("DoorPanel");
            var hd2 = cd.transform.Find("DoorPanel/Handle") ?? cd.transform.Find("Handle");
            if (hd2) Object.DestroyImmediate(hd2.gameObject);
            pn.localPosition = new Vector3(w * 0.5f, hh * 0.5f, 0f);
            pn.localRotation = Quaternion.identity;
            pn.localScale = new Vector3(w, hh, 0.1f);
            pn.GetComponent<Renderer>().enabled = false;
            KitCentered("Door_1_Round", cd.transform, new Vector3(w * 0.5f, 0f, 0f), 0f, Vector3.one, -0.1f);
            var door2 = cd.GetComponent<Door>();
            door2.doorId = "L1_C2"; door2.displayName = "Nhà kho"; door2.keyItem = keyHouse;

            var chest = MakeChest(play, "Ruong_NhaKho", "L1_RuongNhaKho", lockedHouse.TransformPoint(new Vector3(0f, 0f, 2f)), lockedHouse.eulerAngles.y + 180f);
            chest.randomLoot = false;
            chest.fixedItems = new List<ItemData> { Item("Item_ManaFlask"), Item("Item_ManaFlask"), Item("Item_SmokeBomb"), Item("Item_SmokeBomb"), Item("Item_PostureTonic"), Item("Item_Coin") };
            chest.openMessage = "HAHAHA! Lặn lội cả màn chỉ để mở cái rương này à?";
        }

        // ---- Rương: 2 rương cạnh cối xay, 1 rương trên nóc tháp 9m
        MakeChest(play, "Ruong_CoiXay_1", "L1_RuongCoiXay1", G(M(470, 400)), 150f);
        MakeChest(play, "Ruong_CoiXay_2", "L1_RuongCoiXay2", G(M(420, 450)), 120f);
        if (towerTop) MakeChest(play, "Ruong_Thap9", "L1_RuongThap9", towerTop.position + Vector3.up * (WallH * 3f + 0.05f), towerTop.eulerAngles.y + 180f);

        // ---- Leo trèo
        var climb = Group(build, "LeoTreo");
        // Vách có gờ (góc trên phải): 5m → 7.5 → 10 → 12.5, mỗi bậc là 1 khối đá có gờ vàng ở mép trên
        float[] tops = { 7.5f, 10f, CliffTop };
        float[] fronts = { 159f, 156.5f, CliffZ };   // mặt trước mỗi khối (z)
        var ledgeSrc = Tpl("KhuCu_Test/HillsRegion/DaiCao/Ledge_Vach1");
        for (int i = 0; i < 3; i++)
        {
            float depth = i < 2 ? 2.5f : 2f;
            RockBox(climb, "Vach_Bac" + (i + 1), new Vector3(ClimbX, (tops[i] + 3f) * 0.5f, fronts[i] - depth * 0.5f), new Vector3(6f, tops[i] - 3f, depth));
            var le = Object.Instantiate(ledgeSrc, climb);
            le.name = "Ledge_Vach" + (i + 1);
            le.transform.SetPositionAndRotation(new Vector3(ClimbX, tops[i], fronts[i]), Quaternion.Euler(0f, 180f, 0f));
            le.GetComponent<Ledge>().width = 5f;
        }
        // H3 (3m), H5 (5m), H4 (4m): thang leo xuống (mũi tên = hướng người leo nhìn vào vách)
        CliffLadder(climb, "Ladder_H3", new Vector2(120f, 75.5f), new Vector2(0f, 1f));
        CliffLadder(climb, "Ladder_H5", new Vector2(182f, 27.5f), new Vector2(-0.96f, -0.26f));
        CliffLadder(climb, "Ladder_H4", new Vector2(195.5f, 35.4f), new Vector2(-0.99f, -0.16f));

        // ---- Lối tắt: dốc từ mũi đất K2 xuống mép vách cao 7m rồi NHẢY THẲNG xuống làng (một chiều, không có thang)

        // ---- Vực (đáy có FallZone: rơi xuống mất máu, về mép vực phía trước khi nhảy)
        var fallSrc = Tpl("KhuCu_Test/HillsRegion/FallZones/FallZone_1");
        var refs = new[] { M(1160, 740), M(1020, 790) };   // phía người chơi đứng trước khi nhảy
        int vi = 0;
        foreach (var s in Chasms())
        {
            var fall = Object.Instantiate(fallSrc, play);
            fall.name = "Vuc_" + (vi + 1);
            var mid = (s.a + s.b) * 0.5f; var d = s.b - s.a;
            float yaw = Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg;
            fall.transform.SetPositionAndRotation(new Vector3(mid.x, 2f, mid.y), Quaternion.Euler(0f, yaw, 0f));
            fall.GetComponent<BoxCollider>().size = new Vector3(3f, 6f, d.magnitude);
            var fz = fall.GetComponent<FallZone>();
            var rp = new GameObject("ReturnPoint").transform;
            rp.SetParent(fall.transform, true);
            var n = new Vector2(d.y, -d.x).normalized;
            if (Vector2.Dot(refs[vi] - mid, n) < 0f) n = -n;
            var back = mid + n * 2.5f;
            rp.SetPositionAndRotation(G(back) + Vector3.up * 0.1f, Quaternion.LookRotation(new Vector3(-n.x, 0f, -n.y)));
            fz.returnPoint = rp;
            vi++;
        }

        // ---- Đồ nhặt dọc đường
        var items = Group(play, "DoNhat");
        Pickup(items, "Pickup_HealFlask", "L1_P1", G(M(600, 1450)));
        Pickup(items, "Pickup_Coin", "L1_P2", G(M(300, 1100)));
        Pickup(items, "Pickup_SmokeBomb", "L1_P3", G(M(760, 170)));
        Pickup(items, "Pickup_ManaFlask", "L1_P4", G(M(1400, 150)));
        Pickup(items, "Pickup_PostureTonic", "L1_P5", G(M(1700, 520)));
        Pickup(items, "Pickup_HealFlask", "L1_P6", G(M(1450, 860)));
        Pickup(items, "Pickup_SmokeBomb", "L1_P7", G(M(1180, 1350)));
        Pickup(items, "Pickup_ManaFlask", "L1_P8", G(M(1600, 1540)));

        // ---- Boss chính: sói 2 giai đoạn trong lâu đài
        var wolfSrc = Tpl("Man1/WolfBoss");
        var roomSrc = Tpl("Man1/BossRoomTrigger");
        var boss = Object.Instantiate(wolfSrc, play);
        boss.name = "BossSoi";
        var bp = M(2020, 1490);
        boss.transform.SetPositionAndRotation(G(bp) + Vector3.up * 0.1f, Quaternion.Euler(0f, 270f, 0f));
        var be = boss.GetComponent<BossEnemy>();
        be.persistentId = "L1_BossSoi";
        var room = Object.Instantiate(roomSrc, play);
        room.name = "PhongBoss_LauDai";
        room.transform.SetPositionAndRotation(new Vector3(Castle.center.x, CastleFloor + 4f, Castle.center.y), Quaternion.identity);
        room.GetComponent<BoxCollider>().size = new Vector3(Castle.width - 1f, 8f, Castle.height - 1f);
        room.GetComponent<BossRoom>().bosses = new TrainingDummy[] { be };

        // ---- Boss ẩn: sói mạnh hơn nhưng chỉ 1 giai đoạn (đường ẩn phía tây cao nguyên), rơi chìa K2
        var hidden = Object.Instantiate(wolfSrc, play);
        hidden.name = "SoiAn";
        var hp0 = M(930, 470);
        hidden.transform.SetPositionAndRotation(G(hp0) + Vector3.up * 0.1f, Quaternion.Euler(0f, 250f, 0f));
        var phases = hidden.GetComponent<BossPhases>();
        var skin = phases ? phases.phase2Material : null;
        if (phases) Object.DestroyImmediate(phases);
        var hbe = hidden.GetComponent<BossEnemy>();
        hbe.persistentId = "L1_SoiAn";
        hbe.comboPhase = 2;              // dùng luôn bộ chuỗi đòn giai đoạn 2 (dài hơn, có gầm)
        hbe.attackDamage = 14f;          // boss chính 10
        hbe.recoverTime = Mathf.Min(hbe.recoverTime, 1.6f);
        hbe.retreatChance = 0.3f;
        hbe.deathblowDamage = 250f;
        hbe.dropChance = 0f;
        var hh0 = hidden.GetComponent<Health>(); hh0.maxHealth = 1000f; hh0.Current = 1000f;
        var hpo = hidden.GetComponent<Posture>(); hpo.maxPosture *= 1.2f; hpo.Current = hpo.maxPosture; hpo.postureDamage *= 1.3f;
        if (skin)
            foreach (var smr in hidden.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mats = smr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = skin;
                smr.sharedMaterials = mats;
            }
        hidden.transform.localScale *= 1.1f;
        var room2 = Object.Instantiate(roomSrc, play);
        room2.name = "PhongBoss_SoiAn";
        room2.transform.SetPositionAndRotation(new Vector3(76f, 18f, 129f), Quaternion.identity);
        room2.GetComponent<BoxCollider>().size = new Vector3(66f, 12f, 34f);
        room2.GetComponent<BossRoom>().bosses = new TrainingDummy[] { hbe };
        // Chìa K2 hiện ra chỗ con sói ẩn khi nó chết hẳn
        var reward = Group(play, "PhanThuong_SoiAn");
        var k2 = (GameObject)PrefabUtility.InstantiatePrefab(keyHousePrefab, reward);
        k2.name = "Pickup_K2_NhaKho";
        k2.transform.position = G(hp0 + new Vector2(-3f, 0f)) + Vector3.up * 0.05f;
        k2.GetComponent<ItemPickup>().pickupId = "L1_K2";
        k2.SetActive(false);
        var br = reward.gameObject.AddComponent<BossReward>();
        br.boss = hbe;
        br.reveal = new[] { k2 };

        foreach (var c in play.GetComponentsInChildren<Component>(true)) if (c) EditorUtility.SetDirty(c);
    }

    static Chest MakeChest(Transform parent, string name, string id, Vector3 pos, float yaw)
    {
        var src = TplComponent<Chest>();
        var go = Object.Instantiate(src.gameObject, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var c = go.GetComponent<Chest>();
        c.chestId = id;
        c.openMessage = "";
        c.randomLoot = true;
        c.fixedItems = new List<ItemData>();
        return c;
    }

    static void Enemy(Transform parent, string template, string name, Vector3 pos, float yaw)
    {
        var src = Tpl("KhuCu_Test/" + template);
        if (!src) return;
        var go = Object.Instantiate(src, parent);
        go.name = name;
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        go.SetActive(true);
    }

    static void Pickup(Transform parent, string prefab, string id, Vector3 pos)
    {
        var p = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Items/" + prefab + ".prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(p, parent);
        go.transform.position = pos;
        go.GetComponent<ItemPickup>().pickupId = id;
    }

    static ItemData Item(string file)
    {
        var it = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Resources/Items/" + file + ".asset");
        if (!it) Debug.LogError("[Level1] Thiếu item " + file);
        return it;
    }

    /// <summary>Tạo item chìa khóa (chép từ chìa vàng) + prefab nhặt, nếu chưa có.</summary>
    static ItemData EnsureKey(string itemFile, string prefabFile, string id, string display, string desc, out GameObject pickupPrefab)
    {
        string itemPath = "Assets/Resources/Items/" + itemFile + ".asset";
        string prefabPath = "Assets/Prefabs/Items/" + prefabFile + ".prefab";
        if (!AssetDatabase.LoadAssetAtPath<ItemData>(itemPath)) AssetDatabase.CopyAsset("Assets/Resources/Items/Item_KeyGold.asset", itemPath);
        var item = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
        var so = new SerializedObject(item);
        so.FindProperty("id").stringValue = id;
        so.FindProperty("displayName").stringValue = display;
        so.FindProperty("description").stringValue = desc;
        so.ApplyModifiedPropertiesWithoutUndo();
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)) AssetDatabase.CopyAsset("Assets/Prefabs/Items/Pickup_KeyGold.prefab", prefabPath);
        pickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        pickupPrefab.GetComponent<ItemPickup>().item = item;
        EditorUtility.SetDirty(pickupPrefab);
        PrefabUtility.SavePrefabAsset(pickupPrefab);
        AssetDatabase.SaveAssets();
        return item;
    }
}
