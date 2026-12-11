using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Dựng "Màn 1" bằng code (menu Sekiro2 → Màn 1). Chạy lại được bao nhiêu lần cũng được:
/// mỗi lần dựng XÓA 3 nhóm con của object "Man1" (DiaHinh / CongTrinh / LoiChoi) rồi dựng lại từ đầu,
/// nên muốn sửa màn thì sửa SỐ trong file này rồi dựng lại (sửa tay trong scene sẽ bị mất).
/// Boss sói + vùng phòng boss nằm thẳng dưới "Man1" (không thuộc 3 nhóm trên) nên không bị xóa.
///
/// Bố cục (đi từ nam lên bắc, trục +Z):
///   [1] Làng hoang (z -32..75, mặt đất y 0): xuất phát, tượng Phật 1, 3 quái lẻ tập ám sát
///   [2] Thung lũng uốn lượn (z 75..190): 2 nhóm quái, 1 vực phải nhảy qua (z 150)
///   [3] Vách đá cao 12.5m (z 195..211): BẮT BUỘC leo (chép khối đài cao DaiCao), tượng Phật 2 trên đỉnh
///   [4] Làng trên cao nguyên (z 211..320, y 12.5): 6 quái, rương, tháp canh có CHÌA KHÓA trên nóc (leo thang)
///   [5] Cổng đền khóa (z 320) → sân đền (3 quái, tượng Phật 3) → điện trong có BOSS SÓI ở giữa
/// </summary>
public static class Man1Builder
{
    const string Kit = "Assets/Download/Medieval Village MegaKit[Standard]/FBX/";
    const string OutDir = "Assets/Terrain/Man1";
    const string MatDir = "Assets/Materials/Man1";

    // ---------- Địa hình ----------
    const float TX = -100f, TZ = -40f;           // góc Terrain
    const float SX = 200f, SZ = 500f;            // kích thước
    const float TY = -20f, SY = 80f;             // đáy và chiều cao tối đa
    const int Res = 1025;                        // độ phân giải heightmap
    public const float Plateau = 12.5f;          // độ cao cao nguyên = mặt đỉnh vách đá
    const float CliffZ = 195.5f;                 // mặt vách đá
    const float NotchHalf = 6.1f, NotchEnd = 203f; // khe trong vách đá chứa các khối leo
    const float PitZ = 150f, PitHalf = 0.9f;     // vực ở thung lũng (rộng 1.8m)

    // ---------- Gói Medieval Village ----------
    const float WallLen = 2f, WallH = 3.12f;     // 1 mảnh tường: rộng 2m, cao 3.12m, mặt gạch quay +Z

    /// <summary>Độ dời khu cũ (đền cũ, nhà gỗ, đồi núi, lâu đài...).</summary>
    static readonly Vector3 OldOffset = new Vector3(0f, 0f, -800f);

    // =====================================================================
    // MENU
    // =====================================================================

    [MenuItem("Sekiro2/Màn 1/1. Dựng lại toàn bộ màn")]
    public static void BuildAll()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Man1] Đang Play, hãy Stop trước."); return; }
        MoveOldArea();
        var root = GameObject.Find("Man1");
        if (!root) root = new GameObject("Man1");
        foreach (var n in new[] { "DiaHinh", "CongTrinh", "LoiChoi" })
        {
            var old = root.transform.Find(n);
            if (old) Object.DestroyImmediate(old.gameObject);
        }
        var terrainGroup = Group(root.transform, "DiaHinh");
        var build = Group(root.transform, "CongTrinh");
        var play = Group(root.transform, "LoiChoi");

        BuildTerrain(terrainGroup);
        BuildStart(build);
        BuildValley(build);
        BuildCliff(build);
        BuildVillage(build);
        BuildTemple(build);
        BuildGameplay(root.transform, build, play);

        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[Man1] Dựng xong. Nhớ chạy 'Bake NavMesh + lưu scene'.");
    }

    [MenuItem("Sekiro2/Màn 1/2. Bake NavMesh + lưu scene")]
    public static void BakeAndSave()
    {
        if (EditorApplication.isPlaying) { Debug.LogError("[Man1] Đang Play, hãy Stop trước."); return; }
        var surf = GameObject.Find("NavMesh").GetComponent<Unity.AI.Navigation.NavMeshSurface>();
        // Tấm cửa (có NavMeshObstacle) vẫn bị tính vào lúc bake dù đã đánh dấu bỏ qua → tạm tắt.
        // Lúc chơi cửa đóng tự khoét NavMesh (carve), mở ra thì quái đi qua được.
        var panels = new List<GameObject>();
        foreach (var ob in Object.FindObjectsByType<UnityEngine.AI.NavMeshObstacle>())
            if (ob.GetComponentInParent<Door>()) { panels.Add(ob.gameObject); ob.gameObject.SetActive(false); }
        try { surf.BuildNavMesh(); }
        finally { foreach (var pn in panels) pn.SetActive(true); }
        const string p = "Assets/Scenes/Game/NavMesh.asset";
        AssetDatabase.DeleteAsset(p);
        AssetDatabase.CreateAsset(surf.navMeshData, p);
        EditorUtility.SetDirty(surf);
        EditorSceneManager.MarkSceneDirty(surf.gameObject.scene);
        EditorSceneManager.SaveOpenScenes();
        AssetDatabase.SaveAssets();
        Debug.Log("[Man1] Đã bake NavMesh và lưu scene.");
    }

    /// <summary>Gom mọi thứ của khu cũ vào "KhuCu_Test" rồi dời ra xa (chỉ làm 1 lần).</summary>
    static void MoveOldArea()
    {
        var holder = GameObject.Find("KhuCu_Test");
        if (holder) return;
        holder = new GameObject("KhuCu_Test");
        string[] names = { "Ground", "Maria", "Maria 2", "Maria 3", "Rake", "Rake 2", "Rake 3", "Catfish", "Catfish 2",
                           "Platform", "TempleArena", "Checkpoints", "Pickups", "HouseSouth", "HillsRegion" };
        var roots = holder.scene.GetRootGameObjects();   // tìm theo object gốc (GameObject.Find có thể bắt nhầm object con trùng tên)
        foreach (var n in names)
        {
            var go = System.Array.Find(roots, r => r.name == n);
            if (go) go.transform.SetParent(holder.transform, true);
            else Debug.LogWarning("[Man1] Không thấy object gốc " + n);
        }
        holder.transform.position = OldOffset;
    }

    // =====================================================================
    // ĐỊA HÌNH
    // =====================================================================

    static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

    /// <summary>Tâm đường đi theo trục X (thung lũng uốn hình sin).</summary>
    public static float CenterX(float z) =>
        (z > 75f && z < 190f) ? 14f * Mathf.Sin((z - 75f) / 115f * 2f * Mathf.PI) : 0f;

    /// <summary>Nửa bề rộng chỗ đi được.</summary>
    static float HalfW(float z)
    {
        if (z < 60f) return 30f;
        if (z < 85f) return Mathf.Lerp(30f, 9f, Smooth((z - 60f) / 25f));
        if (z < NotchEnd) return 9f;
        if (z < 218f) return Mathf.Lerp(9f, 34f, Smooth((z - NotchEnd) / 15f));
        return 34f;
    }

    static float Floor(float x, float z)
    {
        if (z < CliffZ) return 0f;
        if (Mathf.Abs(x) < NotchHalf && z < NotchEnd) return 0f;   // khe chứa khối leo
        return Plateau;
    }

    /// <summary>Độ cao thế giới tại (x, z). Dùng cả để đặt quái / đồ đúng mặt đất.</summary>
    public static float Height(float x, float z)
    {
        float cx = CenterX(z);
        float d = Mathf.Max(Mathf.Abs(x - cx) - HalfW(z), Mathf.Max(-32f - z, z - 445f));
        float floor = Floor(x, z);
        // gợn nhẹ ở thung lũng
        if (z > 85f && z < 185f && Mathf.Abs(z - PitZ) > 4f)
            floor += 0.4f * (Mathf.PerlinNoise(x * 0.08f, z * 0.08f) - 0.5f);
        if (Mathf.Abs(z - PitZ) < PitHalf && d < 1f) return -14f;   // vực
        if (d <= 0f) return floor;
        // vách núi 2 bên: dựng đứng trong 3m
        float t = Smooth(d / 3f);
        float baseFloor = Plateau * Smooth((z - 188f) / 16f);
        float wall = baseFloor + 16f + 10f * Mathf.PerlinNoise(x * 0.025f + 3.1f, z * 0.025f + 7.7f);
        return Mathf.Lerp(floor, wall, t);
    }

    static void BuildTerrain(Transform parent)
    {
        if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Terrain", "Man1");
        string path = OutDir + "/Man1Terrain.asset";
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
                h[iz, ix] = Mathf.Clamp01((Height(x, z) - TY) / SY);
            }
        data.SetHeights(0, 0, h);

        // 5 lớp đất của gói Fantasy landscape (Pxltiger). Thứ tự = số thứ tự kênh trong mảng a[...] bên dưới.
        const string FL = "Assets/FantasyEnvironments/Environments/TerrainLayers/";
        var layers = new[]
        {
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_grass.terrainlayer"),   // 0 cỏ
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_rock.terrainlayer"),    // 1 đá vách
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_road.terrainlayer"),    // 2 đường mòn
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_stones.terrainlayer"),  // 3 sỏi đá vụn
            AssetDatabase.LoadAssetAtPath<TerrainLayer>(FL + "layer_ground_soil.terrainlayer"),    // 4 đất trơn
        };
        if (System.Array.Exists(layers, l => l == null))
        {
            Debug.LogError("[Man1] Thiếu lớp đất của gói Fantasy landscape (" + FL + "), nhập lại gói rồi dựng lại.");
            return;
        }
        data.terrainLayers = layers;
        int ar = data.alphamapResolution;
        var a = new float[ar, ar, 5];
        for (int az = 0; az < ar; az++)
            for (int ax = 0; ax < ar; ax++)
            {
                float nx = ax / (float)(ar - 1), nz = az / (float)(ar - 1);
                float x = TX + nx * SX, z = TZ + nz * SZ;
                float steep = data.GetSteepness(nx, nz);
                float rest = 1f;   // phần còn lại chưa tô, chia dần cho từng lớp

                // Đá: chỗ dốc (vách núi, sườn đứng)
                float rock = Smooth((steep - 28f) / 14f);
                rest -= rock;

                // Đường mòn: giữa thung lũng (theo CenterX) + đường thẳng qua làng cao nguyên, mép mờ dần
                float pd = 99f;
                if (z > -30f && z < 195f) pd = Mathf.Abs(x - CenterX(z));
                if (z > 211f && z < 320f) pd = Mathf.Min(pd, Mathf.Abs(x));
                float road = rest * Smooth((3.2f - pd) / 1.4f);
                rest -= road;

                // Sỏi: dải chuyển tiếp dưới chân vách (dốc vừa) + quanh miệng vực
                float band = Smooth((steep - 14f) / 10f);
                float pit = Smooth(1f - Mathf.Abs(z - PitZ) / 6f) * Smooth((14f - Mathf.Abs(x - CenterX(z))) / 4f);
                float noise = Mathf.PerlinNoise(x * 0.12f + 11f, z * 0.12f + 5f);
                float stones = Mathf.Min(rest, Mathf.Max(0.85f * band * (0.6f + 0.6f * noise), pit));
                rest -= stones;

                // Đất trơn: từng mảng trong làng hoang (đầu màn) + làng cao nguyên / trước đền; ngoài làng chỉ lốm đốm
                bool village = (z > -40f && z < 45f && Mathf.Abs(x) < 28f) || (z > 211f && z < 362f && Mathf.Abs(x) < 34f);
                float pn = Mathf.PerlinNoise(x * 0.07f + 2f, z * 0.07f + 9f);
                float soil = Mathf.Min(rest, village ? Mathf.Clamp01(pn * 1.6f - 0.35f) : 0.12f * pn);
                rest -= soil;

                a[az, ax, 0] = Mathf.Max(0f, rest);   // còn lại là cỏ
                a[az, ax, 1] = rock; a[az, ax, 2] = road; a[az, ax, 3] = stones; a[az, ax, 4] = soil;
            }
        data.SetAlphamaps(0, 0, a);
        EditorUtility.SetDirty(data);

        var go = Terrain.CreateTerrainGameObject(data);
        go.name = "Terrain_Man1";
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(TX, TY, TZ);
        var t = go.GetComponent<Terrain>();
        t.materialTemplate = AssetDatabase.LoadAssetAtPath<Material>("Assets/Terrain/TerrainLit.mat");
        t.groupingID = 7;                // không tự nối với terrain của khu cũ
        t.allowAutoConnect = false;
        var oldT = Object.FindObjectsByType<Terrain>();
        foreach (var o in oldT) if (o != t) { go.layer = o.gameObject.layer; t.heightmapPixelError = o.heightmapPixelError; t.basemapDistance = o.basemapDistance; break; }
    }

    // =====================================================================
    // CÔNG CỤ DỰNG
    // =====================================================================

    static Transform Group(Transform parent, string name)
    {
        var g = new GameObject(name).transform;
        g.SetParent(parent, false);
        return g;
    }

    static Vector3 G(float x, float z) => new Vector3(x, Height(x, z), z);

    /// <summary>
    /// Đặt 1 model của gói kit. Object "vỏ" giữ vị trí / hướng / tỉ lệ; model FBX làm con
    /// (giữ nguyên xoay 270° + scale 100 của FBX). box = thêm hộp va chạm bao model.
    /// </summary>
    static Transform KitPiece(string n, Transform parent, Vector3 localPos, float yaw, Vector3 scale, bool box = true)
    {
        var holder = new GameObject(n).transform;
        holder.SetParent(parent, false);
        holder.localPosition = localPos;
        holder.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.localScale = scale;
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + n + ".fbx");
        if (!asset) { Debug.LogError("[Man1] Thiếu model " + n); return holder; }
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

    /// <summary>Hộp bao mọi mesh con, tính trong không gian của 'root'.</summary>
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

    /// <summary>Đặt model sao cho tâm của nó (theo X, Z) nằm đúng điểm đặt, đáy chạm điểm đặt.</summary>
    static Transform KitCentered(string n, Transform parent, Vector3 localPos, float yaw, Vector3 scale, float zOffset = 0f)
    {
        var holder = KitPiece(n, parent, localPos, yaw, scale, false);
        if (holder.childCount == 0) return holder;
        var b = LocalBounds(holder);
        holder.GetChild(0).localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z + zOffset);
        return holder;
    }

    /// <summary>
    /// Dãy tường từ a tới b (tọa độ local của parent), mặt gạch quay về 'outward'.
    /// s = tỉ lệ (1 = cao 3.12m). gaps = các khoảng trống (mét tính từ a), để làm cổng.
    /// Số mảnh tự tính, kéo giãn chiều ngang một chút cho vừa khít.
    /// </summary>
    static void WallLine(Transform parent, Vector3 a, Vector3 b, Vector3 outward, float s, params Vector2[] gaps)
    {
        float len = Vector3.Distance(a, b);
        Vector3 dir = (b - a).normalized;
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
                KitPiece("Wall_UnevenBrick_Straight", parent, a + dir * (sg.x + (i + 0.5f) * l / n), yaw, new Vector3(sx, s, s));
        }
    }

    /// <summary>
    /// Nhà vuông n x n mảnh tường (cạnh 2n mét), 'stories' tầng. Cửa (đóng, không vào được) ở mặt -Z local.
    /// ruin = nhà đổ: bỏ ngẫu nhiên vài mảnh tường, không mái, có gạch vụn.
    /// </summary>
    static Transform House(Transform parent, string name, Vector3 pos, float yaw, int n, int stories,
                           bool roof, bool ruin, int seed, float scale = 1f, bool door = true)
    {
        var h = Group(parent, name);
        h.localPosition = pos;
        h.localRotation = Quaternion.Euler(0f, yaw, 0f);
        h.localScale = Vector3.one * scale;
        var rnd = new System.Random(seed);
        float half = n;
        string[] kinds = { "Wall_UnevenBrick_Straight", "Wall_UnevenBrick_Window_Wide_Round", "Wall_UnevenBrick_Window_Thin_Round", "Wall_UnevenBrick_Straight" };
        Vector3[] outs = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
        for (int st = 0; st < stories; st++)
            for (int side = 0; side < 4; side++)
            {
                Vector3 o = outs[side];
                Vector3 along = Vector3.Cross(Vector3.up, o);
                for (int i = 0; i < n; i++)
                {
                    bool isDoor = door && side == 2 && st == 0 && i == n / 2;
                    if (ruin && !isDoor && rnd.NextDouble() < 0.35) continue;
                    if (ruin && st > 0) continue;
                    string model = isDoor ? "Wall_UnevenBrick_Door_Round" : kinds[rnd.Next(kinds.Length)];
                    if (st == 0 && !isDoor && model.Contains("Window") && rnd.NextDouble() < 0.5) model = "Wall_UnevenBrick_Straight";
                    Vector3 p = o * half + along * (-half + 1f + 2f * i) + Vector3.up * (WallH * st);
                    KitPiece(model, h, p, side * 90f, Vector3.one);
                    if (isDoor) KitCentered("Door_1_Round", h, p, side * 90f, Vector3.one, -0.1f);
                }
            }
        // 4 góc đá
        int floors = ruin ? 1 : stories;
        float[] cyaw = { 0f, 90f, 180f, 270f };
        Vector3[] corners = { new Vector3(half, 0, half), new Vector3(half, 0, -half), new Vector3(-half, 0, -half), new Vector3(-half, 0, half) };
        for (int st = 0; st < floors; st++)
            for (int c = 0; c < 4; c++)
                KitPiece("Corner_Exterior_Brick", h, corners[c] + Vector3.up * (WallH * st), cyaw[c], Vector3.one, false);
        if (roof && !ruin)
            KitPiece("Roof_RoundTiles_" + (2 * n) + "x" + (2 * n), h, Vector3.up * (WallH * stories), 0f, Vector3.one, false);
        if (ruin)
            for (int k = 0; k < 10; k++)
            {
                float rx = (float)(rnd.NextDouble() * 2 - 1) * (half + 1f), rz = (float)(rnd.NextDouble() * 2 - 1) * (half + 1f);
                KitPiece("Prop_Brick" + (1 + rnd.Next(4)), h, new Vector3(rx, 0.05f, rz), rnd.Next(360), Vector3.one * 1.5f, false);
            }
        return h;
    }

    static Material KitMat(string fbx, string mat)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Kit + fbx + ".fbx"))
            if (o is Material m && m.name == mat) return m;
        Debug.LogWarning("[Man1] Không thấy vật liệu " + mat);
        return null;
    }

    /// <summary>Vật liệu gạch lát sàn, lặp lại theo số ô.</summary>
    static Material TiledMat(string name, string fbx, string mat, Vector2 tiles)
    {
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Materials", "Man1");
        string p = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        var src = KitMat(fbx, mat);
        if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, p); }
        else m.CopyPropertiesFromMaterial(src);
        m.SetTextureScale("_BaseMap", tiles);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>Mặt sàn phẳng (Plane) phủ 1 hình chữ nhật, không va chạm (đứng trên Terrain).</summary>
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

    /// <summary>Cột đá tròn (có đế + mũ).</summary>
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

    /// <summary>Chép thang có sẵn ở khu cũ, đặt chiều cao mới và dựng lại thanh / bậc.</summary>
    static Ladder MakeLadder(Transform parent, string name, Vector3 localPos, float yaw, float height)
    {
        var src = GameObject.Find("KhuCu_Test/HillsRegion/DaiCao/Ladder_DaiCao");
        var railMat = src.transform.Find("Rail_L").GetComponent<Renderer>().sharedMaterial;
        var rungMat = src.transform.Find("Rung0").GetComponent<Renderer>().sharedMaterial;
        var go = Object.Instantiate(src, parent);
        go.name = name;
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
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

    // =====================================================================
    // CÁC KHU
    // =====================================================================

    /// <summary>[1] Làng hoang: vài nhà đổ, xe ngựa, thùng.</summary>
    static void BuildStart(Transform parent)
    {
        var g = Group(parent, "1_LangHoang");
        House(g, "NhaDo_1", G(-17f, 6f), 90f, 4, 1, false, true, 11);
        House(g, "NhaDo_2", G(17f, 20f), 270f, 3, 1, false, true, 12);
        House(g, "Nha_3", G(-16f, 46f), 90f, 3, 1, true, false, 13);
        House(g, "NhaDo_4", G(16f, 54f), 270f, 4, 1, false, true, 14);
        KitPiece("Prop_Wagon", g, G(5f, -8f), 30f, Vector3.one);
        KitPiece("Prop_Crate", g, G(-6f, -12f), 10f, Vector3.one);
        KitPiece("Prop_Crate", g, G(-7.2f, -11.2f), 40f, Vector3.one);
        KitPiece("Prop_Crate", g, G(-6.5f, -11.6f) + Vector3.up * 1.06f, 25f, Vector3.one);
        for (int i = 0; i < 5; i++) KitPiece("Prop_WoodenFence_Single", g, G(-22f + i * 2.05f, 28f), 0f, Vector3.one);
        for (int i = 0; i < 4; i++) KitPiece("Prop_WoodenFence_Single", g, G(13f + i * 2.05f, 36f), 0f, Vector3.one);
    }

    /// <summary>[2] Thung lũng: vài đống đá / thùng dọc đường.</summary>
    static void BuildValley(Transform parent)
    {
        var g = Group(parent, "2_ThungLung");
        foreach (var z in new[] { 100f, 128f, 165f })
        {
            float x = CenterX(z) + 5f;
            KitPiece("Prop_Crate", g, G(x, z), z, Vector3.one);
            KitPiece("Prop_Crate", g, G(x + 1.2f, z + 0.4f), z * 2f, Vector3.one);
        }
        KitPiece("Prop_Wagon", g, G(CenterX(140f) - 5f, 140f), 200f, Vector3.one);
    }

    /// <summary>[3] Vách đá: chép nguyên khối đài cao DaiCao (đã test leo OK) vào khe vách.</summary>
    static void BuildCliff(Transform parent)
    {
        var src = GameObject.Find("KhuCu_Test/HillsRegion/DaiCao");
        var go = Object.Instantiate(src, parent);
        go.name = "3_VachDa";
        // DaiCao gốc: mặt đường y 6, mặt trước khối đầu z 38, tâm x 118 → đưa về y 0, z 195, x 0
        go.transform.localPosition = new Vector3(-118f, -6f, 157f);
        go.transform.localRotation = Quaternion.identity;
        var cp = go.GetComponentInChildren<Checkpoint>();
        cp.name = "TuongPhat_Man1_DinhVach";
        cp.checkpointId = "Man1_DinhVach";
        cp.displayName = "Đỉnh vách đá";
    }

    /// <summary>[4] Làng trên cao nguyên + tháp canh có chìa khóa trên nóc.</summary>
    static void BuildVillage(Transform parent)
    {
        var g = Group(parent, "4_LangCao");
        float y = Plateau;
        House(g, "Nha_1", new Vector3(-21f, y, 232f), 90f, 4, 2, true, false, 21);
        House(g, "Nha_2", new Vector3(21f, y, 238f), 270f, 3, 1, true, false, 22);
        House(g, "Nha_3", new Vector3(-22f, y, 266f), 90f, 4, 1, true, false, 23);
        House(g, "Nha_4", new Vector3(20f, y, 262f), 270f, 3, 2, true, false, 24);
        House(g, "Nha_5", new Vector3(-20f, y, 300f), 90f, 3, 2, true, false, 25);

        // Tháp canh 4x4m cao 3 tầng (9.36m), nóc phẳng, thang ở mặt -Z local (= phía đông vì xoay 270)
        var tower = House(g, "ThapCanh", new Vector3(22f, y, 296f), 270f, 2, 3, false, false, 26, 1f, false);
        float top = WallH * 3f;
        var solid = tower.gameObject.AddComponent<BoxCollider>();   // khối đặc để đứng trên nóc
        solid.center = new Vector3(0f, top * 0.5f, 0f);
        solid.size = new Vector3(4.2f, top, 4.2f);
        for (int ix = -1; ix <= 1; ix += 2)
            for (int iz = -1; iz <= 1; iz += 2)
                KitPiece("Floor_Brick", tower, new Vector3(ix, top, iz), 0f, Vector3.one, false);
        MakeLadder(tower, "Ladder_ThapCanh", new Vector3(0f, 0f, -2.17f), 0f, top);

        // đồ trang trí dọc đường làng
        KitPiece("Prop_Wagon", g, new Vector3(8f, y, 228f), 160f, Vector3.one);
        KitPiece("Prop_Crate", g, new Vector3(-9f, y, 252f), 15f, Vector3.one);
        KitPiece("Prop_Crate", g, new Vector3(-10.1f, y, 252.6f), 50f, Vector3.one);
        KitPiece("Prop_Crate", g, new Vector3(12f, y, 280f), 5f, Vector3.one);
        KitPiece("Prop_Wagon", g, new Vector3(-6f, y, 312f), 80f, Vector3.one);
        for (int i = 0; i < 6; i++) KitPiece("Prop_WoodenFence_Single", g, new Vector3(-30f + i * 2.05f, y, 250f), 0f, Vector3.one);
        for (int i = 0; i < 6; i++) KitPiece("Prop_WoodenFence_Single", g, new Vector3(18f + i * 2.05f, y, 284f), 0f, Vector3.one);
    }

    /// <summary>[5] Đền: tường ngoài có cổng khóa, sân đền, điện trong (đấu boss).</summary>
    static void BuildTemple(Transform parent)
    {
        var g = Group(parent, "5_Den");
        float y = Plateau, s = 1.6f;   // tường đền to x1.6: cao 5m
        var rock = KitMat("Corner_Exterior_Brick", "MI_RockTrim");
        var wood = KitMat("Wall_Arch", "MI_WoodTrim");

        // Tường ngoài z 320, cổng rộng 3.2m ở giữa (x -1.6..1.6)
        WallLine(g, new Vector3(-38f, y, 320f), new Vector3(38f, y, 320f), Vector3.back, s, new Vector2(36.4f, 39.6f));
        Pillar(g, new Vector3(-2.2f, y, 320f), 6.2f, 0.6f, rock);
        Pillar(g, new Vector3(2.2f, y, 320f), 6.2f, 0.6f, rock);
        var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);   // xà ngang trên cổng
        beam.name = "XaCong"; beam.transform.SetParent(g, false);
        beam.transform.localPosition = new Vector3(0f, y + 4.7f, 320f);
        beam.transform.localScale = new Vector3(5.6f, 1f, 0.8f);
        beam.GetComponent<Renderer>().sharedMaterial = wood;

        // Sân đền
        FloorPlane(g, "SanGach", new Vector3(0f, y + 0.02f, 341f), new Vector2(68f, 42f), TiledMat("SanDen", "Floor_Brick", "MI_Brick", new Vector2(34f, 21f)));
        foreach (var z in new[] { 330f, 342f, 354f })
        {
            Pillar(g, new Vector3(-6f, y, z), 5f, 0.45f, rock);
            Pillar(g, new Vector3(6f, y, z), 5f, 0.45f, rock);
        }

        // Điện trong 50 x 56m (x -25..25, z 362..418), cửa trước rộng 9.6m không có cánh
        var hall = Group(g, "DienTrong");
        WallLine(hall, new Vector3(-25f, y, 362f), new Vector3(25f, y, 362f), Vector3.back, s, new Vector2(20.2f, 29.8f));
        WallLine(hall, new Vector3(-25f, y, 362f), new Vector3(-25f, y, 418f), Vector3.left, s);
        WallLine(hall, new Vector3(25f, y, 362f), new Vector3(25f, y, 418f), Vector3.right, s);
        WallLine(hall, new Vector3(-25f, y, 418f), new Vector3(25f, y, 418f), Vector3.forward, s);
        Pillar(hall, new Vector3(-5.4f, y, 362f), 7f, 0.8f, rock);
        Pillar(hall, new Vector3(5.4f, y, 362f), 7f, 0.8f, rock);
        foreach (var c in new[] { new Vector3(-25f, y, 362f), new Vector3(25f, y, 362f), new Vector3(-25f, y, 418f), new Vector3(25f, y, 418f) })
            Pillar(hall, c, 6f, 0.9f, rock);
        FloorPlane(hall, "SanDien", new Vector3(0f, y + 0.03f, 390f), new Vector2(50f, 56f), TiledMat("SanDien", "Floor_UnevenBrick", "MI_UnevenBrick", new Vector2(25f, 28f)));
        foreach (var z in new[] { 374f, 390f, 404f })
        {
            Pillar(hall, new Vector3(-18f, y, z), 6f, 0.6f, rock);
            Pillar(hall, new Vector3(18f, y, z), 6f, 0.6f, rock);
        }
        // Miếu thờ ở cuối điện (cửa quay về phía boss)
        House(hall, "MieuTho", new Vector3(0f, y, 409f), 0f, 3, 2, true, false, 31, 1.3f);
    }

    // =====================================================================
    // LỐI CHƠI: quái, tượng Phật, chìa, cổng, rương, vực, đồ nhặt, boss
    // =====================================================================

    static void BuildGameplay(Transform root, Transform build, Transform play)
    {
        // ---- Chỗ xuất phát
        var spawn = GameObject.Find("PlayerSpawn");
        spawn.transform.SetPositionAndRotation(G(0f, -24f) + Vector3.up * 0.15f, Quaternion.identity);

        // ---- Tượng Phật (tượng 2 nằm trong khối vách đá)
        var cps = Group(play, "TuongPhat");
        MakeCheckpoint(cps, "Man1_LangHoang", "Làng hoang", G(7f, -18f), 270f);
        MakeCheckpoint(cps, "Man1_SanDen", "Sân đền Sói", new Vector3(-28f, Plateau, 326f), 90f);

        // ---- Quái
        var q = Group(play, "Quai");
        // [1] 3 con lẻ, quay lưng để tập ám sát
        Enemy(q, "Rake", "M1_Rake_1", G(-7f, 28f), 270f);
        Enemy(q, "Maria", "M1_Maria_1", G(8f, 42f), 90f);
        Enemy(q, "Rake", "M1_Rake_2", G(0f, 66f), 0f);
        // [2] nhóm A giữa thung lũng, nhóm B trước vách đá
        Enemy(q, "Rake", "M2_Rake_1", G(CenterX(108f) - 3f, 108f), 180f);
        Enemy(q, "Maria", "M2_Maria_1", G(CenterX(113f) + 3f, 113f), 200f);
        Enemy(q, "Rake", "M2_Rake_2", G(CenterX(120f), 120f), 160f);
        Enemy(q, "Maria", "M2_Maria_2", G(CenterX(177f) - 3f, 177f), 180f);
        Enemy(q, "Catfish", "M2_Catfish_1", G(CenterX(185f), 185f), 180f);
        // [4] làng trên cao
        float y = Plateau;
        Enemy(q, "Rake", "M4_Rake_1", new Vector3(-8f, y, 230f), 180f);
        Enemy(q, "Maria", "M4_Maria_1", new Vector3(10f, y, 248f), 180f);
        Enemy(q, "Catfish", "M4_Catfish_1", new Vector3(0f, y, 262f), 180f);
        Enemy(q, "Rake", "M4_Rake_2", new Vector3(-10f, y, 286f), 90f);
        Enemy(q, "Maria", "M4_Maria_2", new Vector3(16f, y, 296f), 270f);
        Enemy(q, "Catfish", "M4_Catfish_2", new Vector3(4f, y, 308f), 180f);
        // [5] sân đền
        Enemy(q, "Maria", "M5_Maria_1", new Vector3(-10f, y, 340f), 180f);
        Enemy(q, "Rake", "M5_Rake_1", new Vector3(10f, y, 344f), 180f);
        Enemy(q, "Catfish", "M5_Catfish_1", new Vector3(0f, y, 354f), 180f);

        // ---- Chìa khóa đền trên nóc tháp canh
        var keyItem = EnsureTempleKey(out var keyPrefab);
        var tower = build.Find("4_LangCao/ThapCanh");
        var key = (GameObject)PrefabUtility.InstantiatePrefab(keyPrefab, play);
        key.name = "Pickup_KeyTemple";
        key.transform.position = tower.position + Vector3.up * (WallH * 3f + 0.05f);
        SetField(key.GetComponent<ItemPickup>(), "pickupId", "Man1_KeyTemple");

        // ---- Cổng đền khóa (chép cửa nhà gỗ, phóng to tấm cửa vừa cổng 3.2 x 4.2m)
        var doorSrc = Object.FindObjectsByType<Door>(FindObjectsInactive.Include)[0];
        var gate = Object.Instantiate(doorSrc.gameObject, play);
        gate.name = "CongDen";
        gate.transform.SetPositionAndRotation(new Vector3(-1.6f, y + 0.02f, 320f), Quaternion.identity);
        var panel = gate.transform.Find("DoorPanel");
        var handle = gate.transform.Find("DoorPanel/Handle") ?? gate.transform.Find("Handle");
        if (handle) Object.DestroyImmediate(handle.gameObject);
        panel.localPosition = new Vector3(1.6f, 2.1f, 0f);
        panel.localRotation = Quaternion.identity;
        panel.localScale = new Vector3(3.2f, 4.2f, 0.12f);
        var gateMat = TiledMat("CongDen_Go", "Door_2_Round", "MI_WoodTrim_Wear", new Vector2(2f, 1f));
        if (gateMat) panel.GetComponent<Renderer>().sharedMaterial = gateMat;
        var door = gate.GetComponent<Door>();
        SetField(door, "doorId", "Man1_CongDen");
        SetField(door, "displayName", "Cổng đền");
        SetField(door, "keyItem", keyItem);

        // ---- Rương trong làng
        var chestSrc = Object.FindObjectsByType<Chest>(FindObjectsInactive.Include)[0];
        var chest = Object.Instantiate(chestSrc.gameObject, play);
        chest.name = "RuongLang";
        chest.transform.SetPositionAndRotation(new Vector3(-13f, y, 276f), Quaternion.Euler(0f, 90f, 0f));
        SetField(chest.GetComponent<Chest>(), "chestId", "Man1_RuongLang");

        // ---- Vực ở thung lũng
        var fallSrc = GameObject.Find("KhuCu_Test/HillsRegion/FallZones/FallZone_1");
        var fall = Object.Instantiate(fallSrc, play);
        fall.name = "Vuc_ThungLung";
        fall.transform.SetPositionAndRotation(new Vector3(CenterX(PitZ), -9f, PitZ), Quaternion.identity);
        fall.GetComponent<BoxCollider>().size = new Vector3(30f, 5f, 2.6f);
        var ret = fall.GetComponent<FallZone>().returnPoint;
        ret.SetPositionAndRotation(G(CenterX(PitZ - 3f), PitZ - 3f) + Vector3.up * 0.1f, Quaternion.identity);

        // ---- Đồ nhặt dọc đường
        var items = Group(play, "DoNhat");
        Pickup(items, "Pickup_SmokeBomb", "Man1_P1", G(-3f, -10f));
        Pickup(items, "Pickup_Coin", "Man1_P2", G(10f, 4f));
        Pickup(items, "Pickup_HealFlask", "Man1_P3", G(CenterX(135f), 135f));
        Pickup(items, "Pickup_ManaFlask", "Man1_P4", new Vector3(6f, y, 222f));
        Pickup(items, "Pickup_PostureTonic", "Man1_P5", new Vector3(26f, y, 326f));

        // ---- Boss sói giữa điện + vùng phòng boss (nằm thẳng dưới Man1, không bị xóa khi dựng lại)
        var boss = Object.FindAnyObjectByType<BossEnemy>(FindObjectsInactive.Include);
        if (boss)
        {
            boss.transform.SetParent(root, true);
            boss.transform.SetPositionAndRotation(new Vector3(0f, y + 0.1f, 384f), Quaternion.Euler(0f, 180f, 0f));
        }
        var room = Object.FindAnyObjectByType<BossRoom>(FindObjectsInactive.Include);
        if (room)
        {
            room.transform.SetParent(root, true);
            room.transform.SetPositionAndRotation(new Vector3(0f, y + 4f, 390f), Quaternion.identity);
            room.GetComponent<BoxCollider>().size = new Vector3(49f, 8f, 55f);
        }
    }

    static void MakeCheckpoint(Transform parent, string id, string display, Vector3 pos, float yaw)
    {
        var src = GameObject.Find("KhuCu_Test/Checkpoints/TuongPhat_Cong");
        var go = Object.Instantiate(src, parent);
        go.name = "TuongPhat_" + id;
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        var cp = go.GetComponent<Checkpoint>();
        cp.checkpointId = id;
        cp.displayName = display;
    }

    static void Enemy(Transform parent, string template, string name, Vector3 pos, float yaw)
    {
        var src = GameObject.Find("KhuCu_Test/" + template);
        if (!src) { Debug.LogError("[Man1] Không thấy quái mẫu " + template); return; }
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
        SetField(go.GetComponent<ItemPickup>(), "pickupId", id);
    }

    /// <summary>Tạo item "Chìa khóa đền Sói" (chép từ chìa vàng) + prefab nhặt, nếu chưa có.</summary>
    static ItemData EnsureTempleKey(out GameObject pickupPrefab)
    {
        const string itemPath = "Assets/Resources/Items/Item_KeyTemple.asset";
        const string prefabPath = "Assets/Prefabs/Items/Pickup_KeyTemple.prefab";
        if (!AssetDatabase.LoadAssetAtPath<ItemData>(itemPath)) AssetDatabase.CopyAsset("Assets/Resources/Items/Item_KeyGold.asset", itemPath);
        var item = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
        SetField(item, "id", "KeyTemple");
        SetField(item, "displayName", "Chìa khóa đền Sói");
        SetField(item, "description", "Mở cổng ngôi đền trên núi, nơi con sói khổng lồ canh giữ.");
        if (!AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath)) AssetDatabase.CopyAsset("Assets/Prefabs/Items/Pickup_KeyGold.prefab", prefabPath);
        pickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        var ip = pickupPrefab.GetComponent<ItemPickup>();
        SetField(ip, "item", item);
        PrefabUtility.SavePrefabAsset(pickupPrefab);
        AssetDatabase.SaveAssets();
        return item;
    }

    static void SetField(Object target, string field, object value)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(field);
        if (p == null) { Debug.LogError("[Man1] " + target.name + " không có ô " + field); return; }
        if (value is string s) p.stringValue = s;
        else if (value is Object o) p.objectReferenceValue = o;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
