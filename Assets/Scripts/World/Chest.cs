using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rương: bấm G / RT để mở. Nắp bật lên (clip "Chest_Open" có sẵn trong model Chest_Wood),
/// rồi item văng ra rơi xuống đất xung quanh, người chơi tự nhặt từng món.
///
/// Item trong rương: điền sẵn vào "fixedItems", hoặc để trống + bật "randomLoot" thì lấy ngẫu nhiên
/// từ Resources/Items (trừ vật phẩm chính KeyItem). Mở rồi thì lưu vào save khi nghỉ tượng Phật
/// (vào lại game rương vẫn mở, không ra đồ nữa).
/// </summary>
public class Chest : Interactable
{
    [Tooltip("Mã riêng để lưu 'đã mở'. KHÔNG đổi sau khi đã có save.")]
    public string chestId = "Chest_1";

    [Header("Hoạt ảnh nắp")]
    [Tooltip("Clip mở nắp (Chest_Armature|Chest_Open trong Chest_Wood.fbx)")]
    public AnimationClip openClip;
    [Tooltip("Clip nắp đóng (đứng yên lúc chưa mở)")]
    public AnimationClip closedClip;
    [Tooltip("Clip nắp mở sẵn (đứng yên sau khi đã mở)")]
    public AnimationClip openedClip;
    [Tooltip("Object chứa model rương (có Chest_Armature). Trống = chính object này.")]
    public GameObject model;
    public float openSpeed = 1f;

    [Header("Đồ bên trong")]
    [Tooltip("Item cố định. Trống + bật randomLoot = lấy ngẫu nhiên.")]
    public List<ItemData> fixedItems = new List<ItemData>();
    public bool randomLoot = true;
    public int randomMin = 2;
    public int randomMax = 4;
    [Tooltip("Chữ hiện ra cho người mở rương (để trống = không hiện)")]
    public string openMessage = "";

    [Header("Văng ra")]
    [Tooltip("Từ lúc bấm tới lúc item văng ra (s)")]
    public float lootDelay = 0.55f;
    [Tooltip("Item rơi cách rương bao xa (m, ngẫu nhiên trong khoảng này)")]
    public Vector2 scatterDistance = new Vector2(1.0f, 1.8f);
    public float flyTime = 0.55f;
    public float flyHeight = 1.2f;

    bool opened;
    bool lidPlaying;
    bool openedFromWorld;   // vào game đã thấy rương mở sẵn (mở từ lần chơi trước)
    bool serverClaimed;     // Host đã nhận lời mở (đồ sắp văng ra) - 2 người cùng mở thì chỉ ra đồ 1 lần

    /// <summary>Host: rương này đã ra đồ rồi (không cho ra lần nữa).</summary>
    public bool LootGiven => spawned || openedFromWorld || serverClaimed;

    void Reset() { interactRange = 1.6f; }

    void Start() => RefreshFromWorld();

    /// <summary>Đặt nắp đúng theo thế giới (đã mở / chưa). WorldSync gọi lại khi máy khách nhận thế giới của Host.</summary>
    public void RefreshFromWorld()
    {
        if (model == null) model = gameObject;
        if (lidPlaying) return;
        opened = WorldState.IsChestOpened(chestId);
        openedFromWorld = opened;
        var clip = opened ? openedClip : closedClip;
        if (clip != null) clip.SampleAnimation(model, 0f);
        enabled = !opened;   // đã mở rồi: tắt script = bỏ khỏi danh sách tương tác (không hiện chữ)
    }

    public override string PromptText => "MỞ RƯƠNG";

    public override void Interact(PlayerInteractor who)
    {
        if (opened) return;
        if (!string.IsNullOrEmpty(openMessage)) ItemHUD.Toast(openMessage);
        var user = who.GetComponent<ItemUser>();
        if (user != null) user.PlayPickup();   // động tác với tay mở nắp

        if (WorldSync.Routes)
        {
            // Chơi chung: nắp bật ngay trên máy mình cho khỏi thấy trễ; đồ bên trong do HOST tạo (mọi máy cùng thấy)
            PlayLid();
            WorldSync.Instance.RequestChest(this, who.transform.position);
            return;
        }
        opened = true;
        WorldState.MarkChestOpened(chestId);
        StartCoroutine(OpenRoutine(who.transform.position, true));
        enabled = false;   // không tương tác lần 2. Coroutine vẫn chạy tiếp khi script bị tắt.
    }

    /// <summary>Chỉ bật nắp (không ra đồ). Máy khách thấy người khác mở rương thì gọi cái này.</summary>
    public void PlayLid()
    {
        if (opened) return;
        opened = true;
        WorldState.MarkChestOpened(chestId);
        StartCoroutine(OpenRoutine(transform.position, false));
        enabled = false;
    }

    /// <summary>HOST: mở rương này (do ai đó xin) - bật nắp nếu chưa bật + văng đồ ra qua mạng.</summary>
    public void ServerOpen(Vector3 playerPos)
    {
        serverClaimed = true;
        WorldState.MarkChestOpened(chestId);
        if (!opened) PlayLid();
        StartCoroutine(SpawnLootLater(playerPos));
    }

    IEnumerator SpawnLootLater(Vector3 playerPos)
    {
        yield return new WaitForSeconds(lootDelay / Mathf.Max(0.01f, openSpeed));
        SpawnLoot(playerPos);
    }

    IEnumerator OpenRoutine(Vector3 playerPos, bool withLoot)
    {
        lidPlaying = true;
        // Nắp bật lên: tự "chơi" clip bằng SampleAnimation (không cần Animator)
        if (openClip != null)
        {
            for (float t = 0f; t < openClip.length; t += Time.deltaTime * openSpeed)
            {
                openClip.SampleAnimation(model, t);
                if (withLoot && t >= lootDelay && !spawned) SpawnLoot(playerPos);
                yield return null;
            }
            openClip.SampleAnimation(model, openClip.length);
        }
        if (withLoot && !spawned) SpawnLoot(playerPos);
        lidPlaying = false;
    }

    bool spawned;

    void SpawnLoot(Vector3 playerPos)
    {
        if (spawned) return;
        spawned = true;
        var items = PickItems();
        if (items.Count == 0) { ItemHUD.Toast("Rương trống"); return; }

        // Văng về nửa phía người chơi đang đứng (để khỏi rơi vào sau rương / trong tường)
        Vector3 toPlayer = playerPos - transform.position; toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < 0.01f) toPlayer = transform.forward;
        float baseAngle = Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg;

        Vector3 start = transform.position + Vector3.up * 0.6f;
        for (int i = 0; i < items.Count; i++)
        {
            // Trải đều trong cung 160° + lệch ngẫu nhiên chút
            float spread = items.Count == 1 ? 0f : Mathf.Lerp(-80f, 80f, i / (float)(items.Count - 1));
            float ang = (baseAngle + spread + Random.Range(-12f, 12f)) * Mathf.Deg2Rad;
            float dist = Random.Range(scatterDistance.x, scatterDistance.y);
            Vector3 end = transform.position + new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * dist;
            if (Physics.Raycast(end + Vector3.up * 1.5f, Vector3.down, out var hit, 4f, ~0, QueryTriggerInteraction.Ignore)) end = hit.point;

            if (WorldSync.Routes) WorldSync.Instance.SpawnDrop(items[i], start, end, false, flyHeight, flyTime);
            else ItemPickup.SpawnDropped(items[i], start).FlyTo(start, end, flyHeight, flyTime);
        }
    }

    List<ItemData> PickItems()
    {
        var result = new List<ItemData>();
        foreach (var it in fixedItems) if (it != null) result.Add(it);
        if (result.Count > 0 || !randomLoot) return result;

        var pool = new List<ItemData>();
        foreach (var it in ItemDatabase.All) if (it.category != ItemCategory.KeyItem) pool.Add(it);
        if (pool.Count == 0) return result;
        int n = Random.Range(randomMin, randomMax + 1);
        for (int i = 0; i < n; i++) result.Add(pool[Random.Range(0, pool.Count)]);
        return result;
    }
}
