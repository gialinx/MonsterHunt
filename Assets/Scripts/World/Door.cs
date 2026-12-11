using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Cánh cửa có thể khóa. Bấm G / RT:
///  - Đang khóa, KHÔNG có chìa  -> báo "Cửa bị khóa · cần ...".
///  - Đang khóa, CÓ chìa        -> mở khóa (động tác với tay) rồi cửa từ từ mở ra.
///  - Đã mở khóa                -> mở / đóng tùy ý.
/// Cửa luôn mở về phía xa người chơi (đẩy cửa vào trong hoặc ra ngoài tùy đứng bên nào).
///
/// Cách dựng: object gốc đặt ở BẢN LỀ (mép cửa), gắn script này. Tấm cửa là object con (có Collider,
/// NavMeshObstacle để quái không đi xuyên khi đóng). Mở cửa = xoay object "hinge" quanh trục Y.
/// Mỗi cửa nên có chìa riêng (item loại KeyItem). Đã mở khóa thì lưu vào save khi nghỉ tượng Phật.
/// </summary>
public class Door : Interactable
{
    [Header("Khóa")]
    [Tooltip("Mã riêng của cửa để lưu 'đã mở khóa'. KHÔNG đổi sau khi đã có save.")]
    public string doorId = "Door_1";
    [Tooltip("Tên hiện trên chữ tương tác, vd 'Nhà gỗ'")]
    public string displayName = "Cửa";
    [Tooltip("Chìa khóa cần có. Trống = cửa không khóa.")]
    public ItemData keyItem;
    [Tooltip("Mở khóa xong thì mất chìa (mặc định giữ lại, kiểu vật phẩm chính)")]
    public bool consumeKey;

    [Header("Mở / đóng")]
    [Tooltip("Object xoay khi mở (bản lề). Trống = chính object này.")]
    public Transform hinge;
    [Tooltip("Mở bao nhiêu độ")]
    public float openAngle = 100f;
    [Tooltip("Tốc độ xoay (độ / giây)")]
    public float swingSpeed = 160f;
    [Tooltip("Từ lúc bấm mở khóa tới lúc cửa bắt đầu xoay (s) - chờ tay chạm cửa")]
    public float unlockDelay = 0.45f;

    bool unlocked;
    bool isOpen;
    bool busy;
    float currentAngle, targetAngle;
    Quaternion closedRotation;

    void Reset() { interactRange = 1.8f; }

    void Awake()
    {
        if (hinge == null) hinge = transform;
        closedRotation = hinge.localRotation;
    }

    void Start() => RefreshFromWorld();

    /// <summary>Khóa / mở khóa theo thế giới. WorldSync gọi lại khi máy khách nhận thế giới của Host.</summary>
    public void RefreshFromWorld()
    {
        if (busy) return;
        unlocked = keyItem == null || WorldState.IsDoorUnlocked(doorId);
    }

    // Đo khoảng cách từ giữa tấm cửa (không phải từ bản lề), nhưng lấy độ cao của bản lề (= mặt đất).
    // Lý do: cổng to (cổng đền cao 4.2m) có tâm tấm cửa cao 2.1m, vượt giới hạn chênh độ cao
    // PlayerInteractor.maxHeightDiff 1.5m -> đứng sát cổng cũng không hiện chữ "MỞ KHÓA".
    public override Vector3 InteractPoint
    {
        get
        {
            var col = GetComponentInChildren<Collider>();
            if (col == null) return transform.position;
            Vector3 c = col.bounds.center;
            return new Vector3(c.x, transform.position.y, c.z);
        }
    }

    public override string PromptText
    {
        get
        {
            if (!unlocked) return "MỞ KHÓA  ·  " + displayName;
            return (isOpen ? "ĐÓNG CỬA  ·  " : "MỞ CỬA  ·  ") + displayName;
        }
    }

    public override string BlockedReason(PlayerInteractor who)
    {
        if (busy) return null;
        if (unlocked) return null;
        var inv = who.GetComponent<Inventory>();
        if (inv == null || inv.Count(keyItem) <= 0) return "Cửa bị khóa  ·  cần " + keyItem.displayName;
        return null;
    }

    public override void Interact(PlayerInteractor who)
    {
        if (busy) return;
        if (!unlocked) { StartCoroutine(Unlock(who)); return; }
        // Chơi chung: cửa thuộc về Host (quái trên Host cần biết cửa đóng / mở) -> nhờ Host, Host báo lại mọi máy
        if (WorldSync.Routes) { WorldSync.Instance.RequestDoor(this, false, who.transform.position); return; }
        if (isOpen) Close(); else Open(who.transform.position);
    }

    IEnumerator Unlock(PlayerInteractor who)
    {
        busy = true;
        var user = who.GetComponent<ItemUser>();
        if (user != null) user.PlayPickup();   // động tác với tay (tra chìa)
        yield return new WaitForSeconds(unlockDelay);

        unlocked = true;
        WorldState.MarkDoorUnlocked(doorId);
        var inv = who.GetComponent<Inventory>();
        if (consumeKey && inv != null) inv.Remove(keyItem, 1);
        ItemHUD.Toast("Đã mở khóa  " + displayName);
        busy = false;
        if (WorldSync.Routes) WorldSync.Instance.RequestDoor(this, true, who.transform.position);
        else Open(who.transform.position);
    }

    /// <summary>HOST: làm việc ai đó xin (mở khóa / mở / đóng). Trả về để WorldSync báo các máy khách.</summary>
    public void ServerAct(bool unlock, Vector3 playerPos)
    {
        if (unlock)
        {
            unlocked = true;
            WorldState.MarkDoorUnlocked(doorId);
            Open(playerPos);
        }
        else if (unlocked)
        {
            if (isOpen) Close(); else Open(playerPos);
        }
    }

    public bool IsUnlocked => unlocked;
    public bool IsOpen => isOpen;
    public float TargetAngle => targetAngle;

    /// <summary>Máy khách: đặt cửa theo Host (snap = vào phòng giữa chừng thì đặt luôn góc, không xoay từ từ).</summary>
    public void ApplyNet(bool isUnlocked, bool open, float angle, bool snap)
    {
        if (isUnlocked) { unlocked = true; WorldState.MarkDoorUnlocked(doorId); }
        isOpen = open;
        targetAngle = angle;
        if (snap)
        {
            currentAngle = angle;
            hinge.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
        }
    }

    void Open(Vector3 playerPos)
    {
        // Người chơi đứng phía trước cửa (theo hướng forward của bản lề) -> cửa xoay về phía sau, và ngược lại.
        // Tấm cửa nằm dọc trục X của bản lề; xoay dương quanh Y đẩy tấm cửa về phía -Z (sau lưng).
        Vector3 local = hinge.parent != null ? hinge.parent.InverseTransformPoint(playerPos) : playerPos;
        Vector3 hingeLocal = hinge.localPosition;
        Vector3 forward = closedRotation * Vector3.forward;
        float side = Vector3.Dot(local - hingeLocal, forward);
        targetAngle = side >= 0f ? openAngle : -openAngle;
        isOpen = true;
    }

    void Close()
    {
        targetAngle = 0f;
        isOpen = false;
    }

    void Update()
    {
        if (Mathf.Approximately(currentAngle, targetAngle)) return;
        currentAngle = Mathf.MoveTowards(currentAngle, targetAngle, swingSpeed * Time.deltaTime);
        hinge.localRotation = closedRotation * Quaternion.Euler(0f, currentAngle, 0f);
    }
}
