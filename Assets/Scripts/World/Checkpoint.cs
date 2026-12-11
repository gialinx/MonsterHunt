using System.Collections;
using UnityEngine;

/// <summary>
/// Tượng Phật (điểm nghỉ / checkpoint) kiểu Sekiro. Lại gần, bấm G / RT để nghỉ:
///   1. Nhân vật ngồi xuống, màn hình tối dần.
///   2. Lúc màn hình tối hẳn: hồi đầy máu + posture, MỌI QUÁI SỐNG LẠI ở chỗ cũ,
///      tượng này thành điểm hồi sinh, và LƯU GAME.
///   3. Màn hình sáng lại, hiện chữ "ĐÃ NGHỈ · ĐÃ LƯU", nhân vật đứng dậy.
/// Chết thì sống lại ở tượng nghỉ gần nhất. Vào lại game (Continue) cũng xuất hiện ở tượng đó.
///
/// Đang bị quái truy đuổi thì không nghỉ được.
/// </summary>
public class Checkpoint : Interactable
{
    [Header("Tượng Phật")]
    [Tooltip("Mã riêng của tượng (không trùng với tượng khác), dùng để lưu vào file save")]
    public string checkpointId = "TuongPhat";
    [Tooltip("Tên hiện trên màn hình")]
    public string displayName = "Tượng Phật";
    [Tooltip("Chỗ người chơi xuất hiện khi hồi sinh / vào lại game (object con, mũi tên xanh = hướng mặt). Trống = trước mặt tượng 1.5m")]
    public Transform spawnPoint;
    [Tooltip("Đèn của tượng: sáng hơn khi đã từng nghỉ ở đây")]
    public Light glowLight;
    public float idleLightIntensity = 0.6f;
    public float activeLightIntensity = 2.5f;

    [Header("Nghỉ")]
    [Tooltip("Có quái đang truy đuổi trong bán kính này (m) thì không cho nghỉ")]
    public float enemyCheckRadius = 30f;
    [Tooltip("Chơi chung: đã bấm nghỉ (sẵn sàng) mà đi xa tượng quá bán kính này (m) thì mất phiếu")]
    public float groupRadius = 6f;
    [Tooltip("Quỳ xuống bao lâu trước khi màn hình tối (giây). Clip quỳ mất ~0.8s để quỳ hẳn.")]
    public float sitTime = 1f;
    [Tooltip("Thời gian màn hình tối dần / sáng dần (giây)")]
    public float fadeTime = 0.5f;
    [Tooltip("Giữ màn hình tối bao lâu (giây)")]
    public float blackTime = 0.4f;

    // Hiệu ứng tối màn hình + chữ thông báo (dùng chung cho mọi tượng)
    static float fadeAlpha;
    static float messageUntil = -999f;
    static Checkpoint messageOwner;   // chỉ 1 tượng vẽ màn hình tối / chữ, tránh vẽ chồng
    static string messageText = "";

    void ShowMessage(string text)
    {
        messageOwner = this;
        messageText = text;
        messageUntil = Time.time + 2.5f;
    }

    public override string PromptText
    {
        get
        {
            if (!Voting) return "NGHỈ  ·  " + displayName;
            if (localReady) return "HỦY NGHỈ  ·  chờ cả nhóm  (" + votes + "/" + voteTotal + ")";
            return "LƯU + NGHỈ  ·  " + displayName + (votes > 0 ? "  (" + votes + "/" + voteTotal + " sẵn sàng)" : "");
        }
    }

    // ----- Chơi chung: bỏ phiếu nghỉ (WorldSync.Items.cs đếm phiếu trên Host) -----
    static bool Voting => WorldSync.Routes && NetworkSession.HasOthers;
    int votes, voteTotal;
    bool localReady;   // người chơi máy mình đã bấm nghỉ ở tượng này

    /// <summary>Host báo số người đã sẵn sàng ở tượng này (mine = có mình trong đó).</summary>
    public void SetVotes(int ready, int total, bool mine)
    {
        votes = ready; voteTotal = total; localReady = mine;
    }

    /// <summary>Điểm pos có ở gần tượng không (bán kính groupRadius + extra, chỉ tính chiều ngang).</summary>
    public bool IsNear(Vector3 pos, float extra = 0f)
    {
        Vector3 d = pos - transform.position; d.y = 0f;
        return d.magnitude <= groupRadius + extra;
    }

    Vector3 SpawnPos => spawnPoint != null ? spawnPoint.position : transform.position + transform.forward * 1.5f;
    Quaternion SpawnRot => spawnPoint != null ? spawnPoint.rotation : Quaternion.LookRotation(-transform.forward);

    // Tượng đang là ĐIỂM HỒI SINH CHUNG của mọi người chơi (null = chưa nghỉ tượng nào)
    static Checkpoint spawnCheckpoint;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSpawnStatic() => spawnCheckpoint = null;

    /// <summary>Chỗ xuất hiện ở tượng đã lưu (false = chưa nghỉ tượng nào). NetworkSession dùng để sinh nhân vật của Host.</summary>
    public static bool TryGetSpawn(out Vector3 pos, out Quaternion rot)
    {
        pos = Vector3.zero; rot = Quaternion.identity;
        if (spawnCheckpoint == null) return false;
        pos = spawnCheckpoint.SpawnPos; rot = spawnCheckpoint.SpawnRot;
        return true;
    }

    /// <summary>
    /// Khách vào phòng người khác: tượng trong save của KHÁCH không thuộc thế giới này -> bỏ, không đặt điểm hồi sinh theo nó.
    /// (Bước 3 sẽ lấy điểm hồi sinh theo save của Host.)
    /// </summary>
    public static void ForgetSpawn()
    {
        if (spawnCheckpoint != null) spawnCheckpoint.SetLit(false);
        spawnCheckpoint = null;
    }

    // Người chơi vào sau (F9, sau này: người vào phòng) cũng nhận điểm hồi sinh ở tượng hiện tại
    protected override void OnEnable()
    {
        base.OnEnable();
        PlayerIdentity.Added += OnPlayerAdded;
    }
    void OnPlayerAdded(PlayerIdentity p)
    {
        if (spawnCheckpoint == this && p.Combat != null) p.Combat.SetSpawnPoint(SpawnPos, SpawnRot);
    }

    void Start()
    {
        SetLit(false);
        // Vào game (Continue): file save ghi lần cuối nghỉ ở tượng này -> đặt MỌI người chơi ở đây
        // (Máy khách: NetworkSession gọi ForgetSpawn bỏ tượng này đi, dùng tượng của Host.)
        var data = SaveSystem.LoadWorld();
        if (data == null || data.lastCheckpointId != checkpointId) return;
        spawnCheckpoint = this;
        SetLit(true);
        // Người chơi giờ do mạng sinh ra SAU khi scene chạy (NetworkSession đặt họ ở tượng này qua TryGetSpawn),
        // nên lúc này thường chưa có ai. Vòng lặp dưới giữ lại cho trường hợp đã có sẵn nhân vật.
        foreach (var id in PlayerIdentity.All)
        {
            if (id.Combat == null) continue;
            id.Combat.SetSpawnPoint(SpawnPos, SpawnRot);
            id.Combat.TeleportTo(SpawnPos, SpawnRot);
        }
    }

    // Nghỉ tượng: tượng này thành điểm hồi sinh của CẢ PHÒNG
    void SetSpawnForAll(PlayerCombat rester)
    {
        spawnCheckpoint = this;
        rester.SetSpawnPoint(SpawnPos, SpawnRot);
        foreach (var id in PlayerIdentity.All)
            if (id.Combat != null && id.Combat != rester) id.Combat.SetSpawnPoint(SpawnPos, SpawnRot);
    }

    public override string BlockedReason(PlayerInteractor who)
    {
        if (Voting && localReady) return null;   // hủy phiếu thì lúc nào cũng được
        return ChaseBlockedReason(who.transform.position);
    }

    // Sekiro: không nghỉ được giữa trận
    public string ChaseBlockedReason(Vector3 around)
    {
        foreach (var e in FindObjectsByType<TrainingDummy>())
            if (e.IsAlerted && !e.IsDead && Vector3.Distance(e.transform.position, around) <= enemyCheckRadius)
                return "Không thể nghỉ khi đang bị truy đuổi";
        return null;
    }

    public override void Interact(PlayerInteractor who)
    {
        // Chơi chung: bấm = LƯU NGAY (của riêng mình) + sẵn sàng nghỉ / bấm lại = hủy sẵn sàng (đã lưu thì vẫn giữ).
        // Host đếm phiếu, đủ cả phòng thì mọi máy cùng nghỉ (StartGroupRest: hồi đầy, quái sống lại, lưu lần nữa).
        // (Người dùng chốt 25/11: khách không tự nghỉ được nên ít nhất phải lưu được, kẻo Host thoát / rớt mạng là mất hết.)
        if (Voting)
        {
            localReady = !localReady;   // đổi chữ ngay, Host sẽ báo lại số chính xác
            WorldSync.Instance.RequestRestVote(this, localReady);
            if (localReady)
            {
                SaveHere(who.GetComponent<Inventory>());
                ShowMessage("ĐÃ LƯU  ·  chờ cả nhóm để nghỉ");
            }
            return;
        }
        StartCoroutine(Rest(who));
    }

    /// <summary>Tượng có mã id trong scene (null = không có).</summary>
    public static Checkpoint Find(string id)
    {
        foreach (var cp in FindObjectsByType<Checkpoint>()) if (cp.checkpointId == id) return cp;
        return null;
    }

    /// <summary>Tượng đang là điểm hồi sinh chung (null = chưa nghỉ tượng nào).</summary>
    public static Checkpoint Current => spawnCheckpoint;

    /// <summary>Cả phòng cùng nghỉ: mỗi máy cho nhân vật CỦA MÌNH quỳ, hồi đầy, lưu (Host: quái sống lại + lưu thế giới).</summary>
    public void StartGroupRest()
    {
        var local = PlayerIdentity.Local;
        var who = local != null ? local.GetComponent<PlayerInteractor>() : null;
        if (who == null || local.Combat == null || local.Combat.IsDead)
        {
            // Máy này không có nhân vật nghỉ được: vẫn nhận tượng làm điểm hồi sinh, Host vẫn cho quái sống lại
            ApplyAsSpawn();
            TrainingDummy.ResetAll();
            return;
        }
        StartCoroutine(Rest(who));
    }

    /// <summary>Đặt tượng này làm điểm hồi sinh chung (khách vào giữa chừng nhận tượng của Host).</summary>
    public void ApplyAsSpawn()
    {
        if (spawnCheckpoint != null && spawnCheckpoint != this) spawnCheckpoint.SetLit(false);
        spawnCheckpoint = this;
        SetLit(true);
        foreach (var id in PlayerIdentity.All)
            if (id.Combat != null) id.Combat.SetSpawnPoint(SpawnPos, SpawnRot);
    }

    IEnumerator Rest(PlayerInteractor who)
    {
        var combat = who.Combat;
        who.Busy = true;
        messageOwner = this;

        // Quỳ xuống ngay tại hướng đang đứng (không xoay người về phía tượng nữa)
        combat.BeginRest();
        yield return new WaitForSeconds(sitTime);

        // Màn hình tối dần
        for (float t = 0f; t < fadeTime; t += Time.deltaTime) { fadeAlpha = t / fadeTime; yield return null; }
        fadeAlpha = 1f;

        // Lúc tối hẳn (người chơi không thấy quái "bật" về chỗ cũ): hồi đầy, hồi sinh quái, lưu
        combat.RestoreFull();
        var inventory = who.GetComponent<Inventory>();
        if (inventory != null) inventory.RestockAtRest();   // bình hồi máu... nạp lại đầy
        TrainingDummy.ResetAll();
        SetSpawnForAll(combat);
        SaveHere(inventory);
        foreach (var cp in FindObjectsByType<Checkpoint>()) cp.SetLit(cp == this || cp.lit);
        yield return new WaitForSeconds(blackTime);

        // Sáng lại + hiện chữ
        for (float t = 0f; t < fadeTime; t += Time.deltaTime) { fadeAlpha = 1f - t / fadeTime; yield return null; }
        fadeAlpha = 0f;
        ShowMessage("ĐÃ NGHỈ  ·  ĐÃ LƯU");

        combat.EndRest();
        who.Busy = false;
    }

    void SaveHere(Inventory inventory)
    {
        // File NHÂN VẬT: ai cũng lưu (khách cũng vậy, túi đồ mang về thế giới mình; KeyItem của Host bị bỏ).
        // File THẾ GIỚI: chỉ chủ thế giới lưu. Máy khách: tượng / cửa / rương này là của Host -> không ghi.
        bool guest = NetworkSession.IsGuest;
        var character = SaveSystem.LoadCharacter() ?? new CharacterData();
        WorldData world = null;
        if (!guest)
        {
            world = SaveSystem.LoadWorld() ?? new WorldData();
            world.hasProgress = true;
            world.lastCheckpointId = checkpointId;
            WorldState.WriteTo(world);                     // cửa đã mở khóa, rương đã mở, đồ đã nhặt
        }
        if (inventory != null) inventory.WriteTo(character, world);   // túi đồ + thanh nhanh (+ KeyItem vào thế giới)
        SaveSystem.SaveCharacter(character);
        if (world != null) SaveSystem.SaveWorld(world);
    }

    bool lit;
    void SetLit(bool on)
    {
        lit = on;
        if (glowLight != null) glowLight.intensity = on ? activeLightIntensity : idleLightIntensity;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        PlayerIdentity.Added -= OnPlayerAdded;
        if (messageOwner == this) fadeAlpha = 0f;   // đang nghỉ mà bị tắt (thoát game) -> bỏ màn hình tối
    }

    // Màn hình tối + chữ thông báo. (Tạm vẽ bằng OnGUI như HUD debug, sau này làm UI thật thì chuyển qua đó.)
    void OnGUI()
    {
        if (messageOwner != this) return;
        if (fadeAlpha > 0f)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, fadeAlpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
        float left = messageUntil - Time.time;
        if (left > 0f)
        {
            float s = Screen.height / 1080f;
            var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(44 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            style.normal.textColor = new Color(1f, 0.85f, 0.45f, Mathf.Clamp01(left));   // mờ dần trong giây cuối
            GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 80 * s), messageText, style);
        }
    }
}
