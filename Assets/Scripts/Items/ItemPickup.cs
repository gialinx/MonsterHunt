using System.Collections;
using UnityEngine;

/// <summary>
/// Item nằm dưới đất. Lại gần bấm G / RT để nhặt: nhân vật làm động tác nhặt bằng thân trên
/// (chân vẫn đứng yên / chạy như bình thường), item vào túi rồi biến mất.
/// Nhặt rồi thì được ghi nhớ trong save: lần sau vào game không xuất hiện lại.
///
/// Cách đặt: kéo prefab Pickup_xxx (Assets/Prefabs/Items) vào scene. Hai cái cùng loại đặt gần nhau
/// vẫn nhặt được riêng vì mã (pickupId) tự sinh từ tên + vị trí. Muốn chắc ăn thì điền pickupId tay.
/// </summary>
public class ItemPickup : Interactable
{
    [Header("Item")]
    public ItemData item;
    public int count = 1;
    [Tooltip("Mã riêng để lưu 'đã nhặt'. Trống = tự sinh từ tên + vị trí (đừng dời item sau khi đã lưu game).")]
    public string pickupId;

    [Header("Hiển thị")]
    [Tooltip("Model xoay nhẹ + nhấp nhô cho dễ thấy. Trống = không xoay.")]
    public Transform visual;
    public float spinSpeed = 60f;
    public float bobHeight = 0.05f;
    [Tooltip("Hạt sáng lấp lánh bay lên quanh item")]
    public bool sparkle = true;

    [Header("Nhặt")]
    [Tooltip("Sau bao nhiêu giây (từ lúc bấm) thì tay chạm đồ, item mới vào túi")]
    public float grabDelay = 0.4f;

    [HideInInspector] public bool dropped;   // do người chơi thả / quái rơi (không ghi vào danh sách "đã nhặt" trong save)
    [HideInInspector] public bool loot;      // đồ do quái chết rơi ra
    [HideInInspector] public int netId = -1; // chơi chung: mã của đồ thả / rơi (Host cấp, giống nhau trên mọi máy)

    Vector3 visualStart;
    bool taken;

    /// <summary>
    /// Thả 1 cái item xuống đất trước mặt người chơi (InventoryScreen gọi). Tạo object nhặt được bằng code,
    /// giống prefab Pickup_xxx (model + xoay nhẹ + hạt sáng). Không lưu vào save: chưa nhặt lại mà thoát game thì mất.
    /// </summary>
    public static ItemPickup Drop(ItemData item, Transform player)
    {
        Vector3 pos = player.position + player.forward * 1.0f;
        // Thả xuống mặt đất (bắn tia từ trên xuống) để không lơ lửng hay chìm
        if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)) pos = hit.point;
        else pos.y = player.position.y;
        // Chơi chung: đồ dưới đất thuộc về Host -> nhờ Host tạo (mọi máy cùng thấy)
        if (WorldSync.Routes) { WorldSync.Instance.RequestDrop(item, pos); return null; }
        return SpawnAt(item, pos, false);
    }

    /// <summary>Quái chết rơi đồ tại chỗ (TrainingDummy.Die gọi). Đồ rơi bị dọn khi nghỉ tượng Phật / quái sống lại.</summary>
    public static ItemPickup DropLoot(ItemData item, Vector3 position)
    {
        if (WorldSync.Routes) { WorldSync.Instance.SpawnDrop(item, position, position, true); return null; }   // chỉ Host chạy quái chết
        return SpawnAt(item, position, true);
    }

    /// <summary>Tạo 1 item nhặt được tại chỗ (rương văng đồ ra). Không bị dọn khi nghỉ tượng Phật, nhưng không lưu save.</summary>
    public static ItemPickup SpawnDropped(ItemData item, Vector3 position) => SpawnAt(item, position, false);

    /// <summary>Dọn hết đồ quái rơi còn nằm dưới đất (quái sống lại thì đồ cũ biến mất, khỏi nhặt đi nhặt lại).</summary>
    public static void ClearLoot()
    {
        if (WorldSync.Routes) { WorldSync.Instance.ClearLoot(); return; }   // Host xóa + báo khách xóa
        foreach (var p in FindObjectsByType<ItemPickup>(FindObjectsInactive.Include))
            if (p.loot) Destroy(p.gameObject);
    }

    /// <summary>Tạo object item nhặt được bằng code (WorldSync dùng để tạo đồ thả / rơi trên mọi máy).</summary>
    public static ItemPickup SpawnAt(ItemData item, Vector3 pos, bool isLoot)
    {
        var root = new GameObject((isLoot ? "Loot_" : "Drop_") + item.Id);
        root.transform.position = pos;
        Transform visual = null;
        if (item.worldPrefab != null)
        {
            var model = Instantiate(item.worldPrefab, root.transform);
            model.name = "Model";
            model.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            model.transform.localScale *= item.pickupScale;   // NHÂN (không gán): model FBX có sẵn hệ số tỉ lệ
            visual = model.transform;
        }
        var pickup = root.AddComponent<ItemPickup>();
        pickup.item = item;
        pickup.count = 1;
        pickup.visual = visual;
        pickup.interactRange = 1.6f;
        pickup.dropped = true;
        pickup.loot = isLoot;
        return pickup;
    }

    /// <summary>Mã của item đặt sẵn (giống nhau trên mọi máy vì tính từ tên + vị trí trong scene).</summary>
    public string Id => !string.IsNullOrEmpty(pickupId) ? pickupId
        : gameObject.name + "@" + Mathf.Round(transform.position.x * 10f) / 10f + "," + Mathf.Round(transform.position.y * 10f) / 10f + "," + Mathf.Round(transform.position.z * 10f) / 10f;

    public override string PromptText => item == null ? "NHẶT" : "NHẶT  ·  " + item.displayName + (count > 1 ? " x" + count : "");

    void Reset() { interactRange = 1.6f; }

    void Start()
    {
        // Chuẩn bị hiển thị TRƯỚC khi ẩn: chơi chung, máy khách có thể hiện lại món này khi nhận thế giới của Host
        if (visual != null) visualStart = visual.localPosition;
        if (sparkle) MakeSparkle();
        RefreshFromWorld();
    }

    /// <summary>Item đặt sẵn: ẩn nếu thế giới ghi là đã nhặt, hiện nếu chưa (WorldSync gọi khi khách nhận thế giới của Host).</summary>
    public void RefreshFromWorld()
    {
        if (dropped) return;
        bool picked = Inventory.IsCollected(Id);
        if (!picked) { taken = false; enabled = true; }
        if (gameObject.activeSelf == picked) gameObject.SetActive(!picked);
    }

    /// <summary>Bay theo đường vòng cung từ 'from' xuống 'to' (rương văng đồ ra).</summary>
    public void FlyTo(Vector3 from, Vector3 to, float height, float time)
    {
        if (time <= 0f || (from - to).sqrMagnitude < 0.0001f) { transform.position = to; return; }
        StartCoroutine(Fly(from, to, height, time));
    }

    IEnumerator Fly(Vector3 from, Vector3 to, float height, float time)
    {
        for (float k = 0f; k < 1f; k += Time.deltaTime / time)
        {
            Vector3 p = Vector3.Lerp(from, to, k);
            p.y += Mathf.Sin(k * Mathf.PI) * height;
            transform.position = p;
            yield return null;
        }
        transform.position = to;
    }

    void Update()
    {
        if (visual == null || taken) return;
        visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        visual.localPosition = visualStart + Vector3.up * (Mathf.Sin(Time.time * 2f) * bobHeight);
    }

    public override string BlockedReason(PlayerInteractor who)
    {
        var inv = who.GetComponent<Inventory>();
        if (item == null || inv == null || !inv.CanAdd(item, count)) return "Túi đồ đã đầy";
        return null;
    }

    public override void Interact(PlayerInteractor who)
    {
        if (taken) return;
        taken = true;
        var user = who.GetComponent<ItemUser>();
        if (user != null) user.PlayPickup();
        StartCoroutine(Take(who));
        enabled = false;   // bỏ khỏi danh sách tương tác ngay (không nhặt 2 lần). Coroutine vẫn chạy tiếp.
    }

    IEnumerator Take(PlayerInteractor who)
    {
        yield return new WaitForSeconds(grabDelay);
        var inv = who.GetComponent<Inventory>();
        // Chơi chung: xin Host (2 người cùng nhặt một món thì người đến trước được). Host đồng ý thì item mới vào túi.
        // Ẩn luôn trên máy mình cho khỏi thấy trễ; Host từ chối thì món này cũng đã thuộc về người khác.
        if (WorldSync.Routes && inv != null)
        {
            WorldSync.Instance.RequestPickup(this);
            gameObject.SetActive(false);
            yield break;
        }
        if (inv != null && inv.Add(item, count))
        {
            if (!dropped) Inventory.MarkCollected(Id);
            else Destroy(gameObject, 0.1f);   // món thả ra thì xóa hẳn (không cần giữ lại)
            ItemHUD.Toast("Nhặt được  " + item.displayName + (count > 1 ? " x" + count : ""));
            gameObject.SetActive(false);
        }
        else
        {
            // Lỡ đầy túi trong lúc đang nhặt -> giữ lại dưới đất
            taken = false;
            enabled = true;
        }
    }

    // Hạt sáng nhỏ bay lên quanh item (tạo bằng code để không phải làm prefab hạt)
    void MakeSparkle()
    {
        var go = new GameObject("Sparkle");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 0.05f;
        go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 1.4f;
        main.startSpeed = 0.25f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        main.startColor = new Color(1f, 0.9f, 0.5f, 0.9f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 7f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.35f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        renderer.sharedMaterial = new Material(shader);
        ps.Play();
    }
}
