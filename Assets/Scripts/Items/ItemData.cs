using UnityEngine;

/// <summary>Loại item (để sau này lọc trong túi đồ).</summary>
public enum ItemCategory
{
    Healing,      // hồi phục: bình hồi máu
    Consumable,   // tiêu hao: dùng là mất (bom khói, đồng xu ném...)
    Material,     // nguyên liệu: để nâng cấp / chế tạo sau này
    KeyItem       // vật phẩm chính: chìa khóa, thư... (không dùng trực tiếp)
}

/// <summary>Khi dùng item thì xảy ra chuyện gì. Muốn thêm hiệu ứng mới: thêm 1 giá trị ở đây + 1 nhánh trong ItemUser.ApplyEffect.</summary>
public enum ItemEffect
{
    None,            // không dùng trực tiếp được (nguyên liệu, vật phẩm chính)
    Heal,            // hồi máu: "amount" = số máu hồi
    RestorePosture,  // hồi thế đứng: "amount" = số posture hồi
    ThrowDistract,   // ném ra gây tiếng động dụ quái tới: "radius" = bán kính nghe thấy (m)
    SmokeBomb,       // ném ra tạo đám khói: quái không thấy / nghe thấy người chơi trong khói. "radius" = bán kính khói, "amount" = khói tồn tại bao nhiêu giây
    RestoreMana      // hồi mana: "amount" = số mana hồi (thêm ở CUỐI để không làm lệch các item đã lưu)
}

/// <summary>
/// Dữ liệu của MỘT loại item (ScriptableObject = file asset, không nằm trong scene).
/// Thêm item mới: chuột phải trong Project -> Create -> Sekiro2 -> Item, điền thông số,
/// rồi lưu vào thư mục Assets/Resources/Items/ (game tự tìm item trong thư mục này để đọc file save).
/// </summary>
[CreateAssetMenu(fileName = "Item_New", menuName = "Sekiro2/Item")]
public class ItemData : ScriptableObject
{
    [Header("Thông tin")]
    [Tooltip("Mã riêng của item, dùng để lưu vào save. KHÔNG đổi sau khi đã có save. Trống = lấy tên file.")]
    public string id;
    public string displayName = "Item";
    [TextArea] public string description;
    public ItemCategory category;
    [Tooltip("Icon hiện trên thanh item và túi đồ")]
    public Sprite icon;
    [Tooltip("Model 3D khi nằm dưới đất / khi bị ném")]
    public GameObject worldPrefab;
    [Tooltip("Phóng to model khi nằm dưới đất cho dễ thấy (item nhỏ như chìa khóa, đồng xu nên để 2-3)")]
    public float pickupScale = 1f;
    [Tooltip("Cầm tối đa bao nhiêu cái")]
    public int maxStack = 10;

    [Header("Cách dùng")]
    public ItemEffect effect = ItemEffect.None;
    [Tooltip("Heal / RestorePosture: số điểm hồi. SmokeBomb: số giây khói tồn tại.")]
    public float amount;
    [Tooltip("ThrowDistract: bán kính tiếng động (m). SmokeBomb: bán kính đám khói (m).")]
    public float radius;

    [Header("Cầm trên tay khi uống")]
    [Tooltip("Có hiện model item trên tay phải trong lúc làm động tác uống không")]
    public bool showInHand;
    [Tooltip("Vị trí model so với bàn tay phải (m, theo trục của xương bàn tay: Y = hướng ngón tay, Z = phía lòng bàn tay)")]
    public Vector3 heldPosition;
    [Tooltip("Góc xoay model so với bàn tay phải (độ)")]
    public Vector3 heldEuler;
    [Tooltip("Phóng to / thu nhỏ model khi cầm (1 = kích thước thật)")]
    public float heldScale = 1f;

    [Header("Nạp lại khi nghỉ ở tượng Phật")]
    public bool restockOnRest;
    [Tooltip("Nghỉ ở tượng Phật thì số lượng được nạp lên bằng số này (nếu đang ít hơn)")]
    public int restockAmount;

    public string Id => string.IsNullOrEmpty(id) ? name : id;
    public bool IsUsable => effect != ItemEffect.None;
    public bool IsThrown => effect == ItemEffect.ThrowDistract || effect == ItemEffect.SmokeBomb;
}
