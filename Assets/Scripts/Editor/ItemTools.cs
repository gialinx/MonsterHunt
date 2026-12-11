#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Công cụ Editor cho hệ thống item (menu Sekiro2 > Items):
///  1. Tạo item mẫu (ItemData) + icon (chụp từ model 3D) + prefab nhặt dưới đất (Pickup_xxx).
///  2. Cài animation item: cắt clip Drinking / Throw, thêm layer "ItemUse" (chỉ thân trên) vào Player.controller.
/// Chạy lại nhiều lần không sao: cái nào có rồi thì giữ nguyên (item mẫu chỉ tạo nếu chưa có file).
/// </summary>
public static class ItemTools
{
    const string PropsDir = "Assets/Download/Fantasy Props MegaKit[Standard]/Exports/FBX/";
    const string ItemDir = "Assets/Resources/Items";
    const string IconDir = "Assets/Items/Icons";
    const string PrefabDir = "Assets/Prefabs/Items";
    const string ControllerPath = "Assets/Characters/Paladin/Player.controller";
    const string MaskPath = "Assets/Characters/Paladin/UpperBody.mask";

    struct Def
    {
        public string id, name, desc, model;
        public ItemCategory cat;
        public ItemEffect effect;
        public float amount, radius, scale;
        public int stack, restock;
        public Color tint;   // nhuộm màu model (alpha = 0: giữ màu gốc). Vd bình mana = Potion_1 nhuộm xanh
    }

    static readonly Def[] Defs =
    {
        new Def { id="HealFlask", name="Bình hồi máu", desc="Hồi 45 máu. Nghỉ ở tượng Phật thì nạp lại đầy.", model="Potion_2", cat=ItemCategory.Healing, effect=ItemEffect.Heal, amount=45, scale=1.5f, stack=5, restock=3 },
        new Def { id="ManaFlask", name="Bình linh lực", desc="Hồi 60 mana.", model="Potion_1", cat=ItemCategory.Consumable, effect=ItemEffect.RestoreMana, amount=60, scale=1.5f, stack=5, tint=new Color(0.35f, 0.55f, 1.6f, 1f) },
        new Def { id="PostureTonic", name="Thuốc hồi thế", desc="Hồi 60 posture ngay lập tức.", model="Potion_4", cat=ItemCategory.Consumable, effect=ItemEffect.RestorePosture, amount=60, scale=1.5f, stack=5 },
        new Def { id="Coin", name="Đồng xu", desc="Ném ra để gây tiếng động, dụ quái tới kiểm tra.", model="Coin", cat=ItemCategory.Consumable, effect=ItemEffect.ThrowDistract, radius=20, scale=4f, stack=20 },
        new Def { id="SmokeBomb", name="Bom khói", desc="Ném xuống tạo đám khói: quái không thấy và không nghe thấy bạn trong khói.", model="Pouch_Large", cat=ItemCategory.Consumable, effect=ItemEffect.SmokeBomb, amount=8, radius=4, scale=1.5f, stack=5 },
        new Def { id="Rope", name="Dây thừng", desc="Nguyên liệu.", model="Rope_1", cat=ItemCategory.Material, effect=ItemEffect.None, scale=1f, stack=20 },
        new Def { id="KeyGold", name="Chìa khóa vàng", desc="Mở một cánh cửa nào đó.", model="Key_Gold", cat=ItemCategory.KeyItem, effect=ItemEffect.None, scale=3f, stack=1 },
        new Def { id="KeyHouseSouth", name="Chìa khóa nhà gỗ", desc="Mở cửa ngôi nhà gỗ phía nam khu đền.", model="Key_Metal", cat=ItemCategory.KeyItem, effect=ItemEffect.None, scale=3f, stack=1 },
        new Def { id="OldScroll", name="Cuộn thư cũ", desc="Một cuộn thư đã ngả màu.", model="Scroll_1", cat=ItemCategory.KeyItem, effect=ItemEffect.None, scale=2f, stack=1 },
    };

    // ===================== ITEM MẪU =====================

    [MenuItem("Sekiro2/Items/Tạo item mẫu + icon + prefab nhặt")]
    public static void CreateSampleItems()
    {
        EnsureFolder(ItemDir); EnsureFolder(IconDir); EnsureFolder(PrefabDir);
        foreach (var d in Defs)
        {
            string path = ItemDir + "/Item_" + d.id + ".asset";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropsDir + d.model + ".fbx");
            if (model == null) { Debug.LogWarning("[ItemTools] Không thấy model " + d.model); continue; }
            if (d.tint.a > 0f) model = TintedModel(model, d.id, d.tint);

            var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                item.id = d.id; item.displayName = d.name; item.description = d.desc;
                item.category = d.cat; item.effect = d.effect; item.amount = d.amount; item.radius = d.radius;
                item.pickupScale = d.scale; item.maxStack = d.stack;
                item.restockOnRest = d.restock > 0; item.restockAmount = d.restock;
                if (d.effect == ItemEffect.Heal || d.effect == ItemEffect.RestorePosture || d.effect == ItemEffect.RestoreMana)
                {
                    // Bình uống: cầm trên tay phải, cổ bình hướng về miệng (số đã chỉnh bằng cách chụp thử, xem CLAUDE.md)
                    item.showInHand = true;
                    item.heldPosition = new Vector3(0.097f, 0.047f, 0.046f);
                    item.heldEuler = new Vector3(0f, 0f, 82.5f);   // bình xuyên dọc qua nắm tay, cổ hướng về phía ngón cái
                    item.heldScale = 0.75f;
                }
                AssetDatabase.CreateAsset(item, path);
            }
            item.worldPrefab = model;
            if (item.icon == null) item.icon = RenderIcon(model, IconDir + "/Icon_" + d.id + ".png", d.id == "Coin");
            EditorUtility.SetDirty(item);

            CreatePickupPrefab(item, model);
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[ItemTools] Đã tạo item mẫu trong " + ItemDir + ", prefab nhặt trong " + PrefabDir);
    }

    // Bản sao model với vật liệu nhuộm màu (lưu thành prefab riêng, dùng làm worldPrefab của item)
    static GameObject TintedModel(GameObject model, string id, Color tint)
    {
        string dir = PrefabDir + "/Models";
        EnsureFolder(dir);
        string path = dir + "/" + id + "_Model.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string matPath = "Assets/Materials/" + mats[i].name + "_" + id + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (m == null)
                {
                    m = new Material(mats[i]);
                    if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", tint);   // nhân với màu theo đỉnh của model
                    AssetDatabase.CreateAsset(m, matPath);
                }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
        var prefab = PrefabUtility.SaveAsPrefabAsset(inst, path);
        Object.DestroyImmediate(inst);
        return prefab;
    }

    static void CreatePickupPrefab(ItemData item, GameObject model)
    {
        string path = PrefabDir + "/Pickup_" + item.Id + ".prefab";
        var root = new GameObject("Pickup_" + item.Id);
        var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        visual.name = "Model";
        visual.transform.localPosition = new Vector3(0f, 0.15f, 0f);
        visual.transform.localScale *= item.pickupScale;   // NHÂN (không gán): gốc model FBX đã có sẵn hệ số tỉ lệ đổi đơn vị
        var pickup = root.AddComponent<ItemPickup>();
        pickup.item = item;
        pickup.count = 1;
        pickup.visual = visual.transform;
        pickup.interactRange = 1.6f;
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    // Chụp model 3D thành icon PNG nền trong suốt
    static Sprite RenderIcon(GameObject model, string pngPath, bool flat = false)
    {
        const int size = 256;
        var rig = new GameObject("IconRig");
        rig.transform.position = new Vector3(0f, -5000f, 0f);
        var inst = Object.Instantiate(model, rig.transform);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;

        var rs = inst.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Object.DestroyImmediate(rig); return null; }
        Bounds b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);

        // Vật dẹt (đồng xu): xoay để MẶT PHẲNG quay về camera rồi nghiêng nhẹ; vật khác: góc 3/4 thông thường
        Quaternion pose = Quaternion.Euler(20f, -35f, 0f);
        if (flat)
        {
            Vector3 e = b.extents;
            Quaternion face = e.x <= e.y && e.x <= e.z ? Quaternion.Euler(0f, 90f, 0f)
                            : e.y <= e.z ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            pose = Quaternion.Euler(12f, -22f, 0f) * face;
        }
        inst.transform.localRotation = pose;
        b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);

        var camGo = new GameObject("IconCam");
        camGo.transform.SetParent(rig.transform, false);
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = b.extents.magnitude * 1.05f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.nearClipPlane = 0.01f; cam.farClipPlane = 50f;
        camGo.transform.position = b.center + new Vector3(0f, 0f, -10f);
        camGo.transform.rotation = Quaternion.identity;

        var lightGo = new GameObject("IconLight");
        lightGo.transform.SetParent(rig.transform, false);
        lightGo.transform.rotation = Quaternion.Euler(35f, 25f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f; light.shadows = LightShadows.None;

        var rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);

        File.WriteAllBytes(pngPath, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(rig);
        AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);

        var ti = (TextureImporter)AssetImporter.GetAtPath(pngPath);
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.alphaIsTransparency = true;
        ti.mipmapEnabled = false;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(pngPath);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ===================== ANIMATION =====================

    [MenuItem("Sekiro2/Items/Cài animation item (layer ItemUse)")]
    public static void SetupAnimation()
    {
        // 1) Cắt clip cho gọn (30 khung / giây): Drinking giữ đoạn uống thật, Throw giữ từ lúc lấy đà tới lúc buông tay
        TrimClip("Assets/Download/Drinking.fbx", "Drinking", 57, 171);   // 1.9s - 5.7s
        TrimClip("Assets/Download/Throw.fbx", "Throw", 9, 51);            // 0.3s - 1.7s

        var drink = LoadClip("Assets/Download/Drinking.fbx", "Drinking");
        var thrw = LoadClip("Assets/Download/Throw.fbx", "Throw");
        var pick = LoadClip("Assets/Download/Universal Animation Library[Standard]/Universal Animation Library[Standard]/Unity/UAL1_Standard.fbx", "PickUp_Table");
        if (drink == null || thrw == null || pick == null) { Debug.LogError("[ItemTools] Thiếu clip: drink=" + drink + " throw=" + thrw + " pick=" + pick); return; }

        // 2) Layer ItemUse trong controller
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
        int idx = -1;
        for (int i = 0; i < ctrl.layers.Length; i++) if (ctrl.layers[i].name == "ItemUse") idx = i;
        if (idx < 0)
        {
            ctrl.AddLayer("ItemUse");
            idx = ctrl.layers.Length - 1;
        }
        var layers = ctrl.layers;
        layers[idx].avatarMask = mask;
        layers[idx].defaultWeight = 1f;
        layers[idx].blendingMode = AnimatorLayerBlendingMode.Override;
        ctrl.layers = layers;

        var sm = ctrl.layers[idx].stateMachine;
        EnsureState(sm, "Empty", null, 1f, true);
        EnsureState(sm, "ItemDrink", drink, 1.5f, false);
        EnsureState(sm, "ItemThrow", thrw, 1f, false);
        EnsureState(sm, "ItemPickUp", pick, 1f, false);

        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        Debug.Log("[ItemTools] Đã cài layer ItemUse (index " + idx + ") cho Player.controller");
    }

    static void EnsureState(AnimatorStateMachine sm, string name, Motion motion, float speed, bool isDefault)
    {
        AnimatorState st = null;
        foreach (var cs in sm.states) if (cs.state.name == name) st = cs.state;
        if (st == null) st = sm.AddState(name);
        st.motion = motion;
        st.speed = speed;
        if (isDefault) sm.defaultState = st;
    }

    static AnimationClip LoadClip(string path, string clipName)
    {
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            var c = o as AnimationClip;
            if (c != null && c.name == clipName) return c;
        }
        return null;
    }

    static void TrimClip(string path, string clipName, float first, float last)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        var clips = mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations;
        var c = clips[0];
        c.name = clipName;
        c.firstFrame = first; c.lastFrame = last;
        c.loopTime = false;
        mi.clipAnimations = new[] { c };
        mi.SaveAndReimport();
    }
}
#endif
