using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Đây là người chơi nào" (gắn trên object gốc của mỗi nhân vật người chơi).
///
/// Khi chơi chung sẽ có nhiều nhân vật người chơi trong scene. Mỗi máy chỉ điều khiển ĐÚNG 1 con
/// = "người chơi máy mình" (Local). Chỉ con đó mới nhận phím, có camera bám theo, có HUD / túi đồ.
/// Các con còn lại (của máy khác, hoặc con test sinh bằng F9) không đọc phím, chỉ đứng yên
/// (lên mạng thì vị trí / động tác của chúng sẽ do máy kia gửi tới).
///
///   PlayerIdentity.All    = mọi người chơi đang có trong scene
///   PlayerIdentity.Local  = người chơi máy mình
///   identity.IsLocal      = con này có phải người chơi máy mình không
///
/// Có mạng (luôn có, chơi một mình cũng là Host): NetworkPlayer đặt Local = nhân vật máy mình sở hữu (IsOwner).
/// Không có mạng (scene thử không có NetworkManager): con xuất hiện ĐẦU TIÊN tự thành Local.
/// </summary>
[DisallowMultipleComponent]
public class PlayerIdentity : MonoBehaviour
{
    static readonly List<PlayerIdentity> all = new List<PlayerIdentity>();
    /// <summary>Mọi người chơi đang có trong scene (không sửa danh sách này từ bên ngoài).</summary>
    public static IReadOnlyList<PlayerIdentity> All => all;

    /// <summary>Người chơi máy mình (null nếu chưa có).</summary>
    public static PlayerIdentity Local { get; private set; }

    /// <summary>Báo khi người chơi máy mình đổi (camera, HUD dùng để bám theo con mới).</summary>
    public static event Action<PlayerIdentity> LocalChanged;

    /// <summary>Báo khi có người chơi mới xuất hiện (F9, sau này: người vào phòng). Tượng Phật dùng để đặt điểm hồi sinh.</summary>
    public static event Action<PlayerIdentity> Added;

    // Project tắt Domain Reload: tự dọn biến static mỗi lần bấm Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { all.Clear(); Local = null; LocalChanged = null; Added = null; }

    /// <summary>Con này có phải người chơi máy mình không.</summary>
    public bool IsLocal => Local == this;

    // Lấy sẵn các script hay dùng của người chơi (đỡ phải GetComponent nhiều lần)
    PlayerCombat combat;
    public PlayerCombat Combat => combat != null ? combat : (combat = GetComponent<PlayerCombat>());
    PlayerMovement movement;
    public PlayerMovement Movement => movement != null ? movement : (movement = GetComponent<PlayerMovement>());

    PlayerControls controls;
    /// <summary>Phím bấm của nhân vật này (người chơi khác máy = không bấm gì).</summary>
    public PlayerControls Controls => controls ?? (controls = new PlayerControls(this));

    void OnEnable()
    {
        if (all.Contains(this)) return;
        all.Add(this);
        // Đang nối mạng: KHÔNG tự nhận con đầu tiên (có thể là nhân vật của người khác),
        // NetworkPlayer sẽ gọi SetLocal cho đúng con mình sở hữu (IsOwner).
        if (Local == null && !NetworkSession.Online) SetLocal(this);
        Added?.Invoke(this);
    }

    void OnDisable()
    {
        all.Remove(this);
        if (Local == this) SetLocal(all.Count > 0 && !NetworkSession.Online ? all[0] : null);
    }

    /// <summary>Đặt người chơi máy mình (dùng cho phím test F10; sau này Netcode gọi).</summary>
    public static void SetLocal(PlayerIdentity p)
    {
        if (Local == p) return;
        Local = p;
        LocalChanged?.Invoke(p);
    }

    /// <summary>
    /// Script gắn trên nhân vật hỏi "mình có phải người chơi máy mình không".
    /// Object không có PlayerIdentity (scene cũ / object khác) thì coi như của máy mình.
    /// </summary>
    public static bool IsLocalObject(Component c)
    {
        var id = c.GetComponent<PlayerIdentity>();
        return id == null || id.IsLocal;
    }

    /// <summary>Phím bấm cho script gắn trên nhân vật (không có PlayerIdentity = luôn nhận phím).</summary>
    public static PlayerControls ControlsOf(Component c)
    {
        var id = c.GetComponent<PlayerIdentity>();
        return id != null ? id.Controls : PlayerControls.AlwaysLocal;
    }
}
