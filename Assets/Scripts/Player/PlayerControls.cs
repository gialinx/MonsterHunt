using UnityEngine;

/// <summary>
/// Phím bấm của MỘT nhân vật người chơi.
/// Các script gắn trên nhân vật (PlayerMovement, PlayerCombat, Climbing, LockOn, ItemUser, PlayerInteractor)
/// đọc phím qua đây thay vì gọi thẳng GameInput:
///   - Nhân vật của máy mình  -> trả về phím thật (lấy từ GameInput).
///   - Nhân vật khác          -> như không bấm gì (cần = 0, nút = không bấm).
/// Nhờ vậy có 2 nhân vật trong scene thì bấm phím chỉ con của mình chạy.
/// Thêm phím mới cho nhân vật: thêm vào GameInput như cũ, rồi thêm 1 dòng tương ứng ở đây.
/// </summary>
public class PlayerControls
{
    readonly PlayerIdentity owner;

    public PlayerControls(PlayerIdentity owner) { this.owner = owner; }

    /// <summary>Dùng cho nhân vật không có PlayerIdentity: luôn nhận phím (như trước đây).</summary>
    public static readonly PlayerControls AlwaysLocal = new PlayerControls(null);

    /// <summary>Nhân vật này có đang nhận phím không.</summary>
    public bool Active => owner == null || owner.IsLocal;

    // ----- Di chuyển -----
    public Vector2 Move => Active ? GameInput.Move : Vector2.zero;
    public bool WalkHeld => Active && GameInput.WalkHeld;
    public bool CrouchPressed => Active && GameInput.CrouchPressed;
    public bool JumpPressed => Active && GameInput.JumpPressed;
    public bool JumpHeld => Active && GameInput.JumpHeld;
    public bool DodgeHeld => Active && GameInput.DodgeHeld;
    public Vector2 MouseLook => Active ? GameInput.MouseLook : Vector2.zero;
    public Vector2 StickLook => Active ? GameInput.StickLook : Vector2.zero;

    // ----- Chiến đấu -----
    public bool AttackPressed => Active && GameInput.AttackPressed;
    public bool AttackHeld => Active && GameInput.AttackHeld;
    public bool GuardPressed => Active && GameInput.GuardPressed;
    public bool GuardHeld => Active && GameInput.GuardHeld;
    public bool DodgePressed => Active && GameInput.DodgePressed;
    public int SkillPressed => Active ? GameInput.SkillPressed : -1;   // -1 = không bấm
    public bool SkillHeld(int index) => Active && GameInput.SkillHeld(index);
    public bool DeathblowPressed => Active && GameInput.DeathblowPressed;
    public bool DeathblowSharesAttack => Active && GameInput.DeathblowSharesAttack;
    public bool AttackBuffPressed => Active && GameInput.AttackBuffPressed;
    public bool DefenseBuffPressed => Active && GameInput.DefenseBuffPressed;
    public bool LockOnPressed => Active && GameInput.LockOnPressed;

    // ----- Tương tác / item -----
    public bool InteractPressed => Active && GameInput.InteractPressed;
    public bool InteractHeld => Active && GameInput.InteractHeld;
    public bool UseItemPressed => Active && GameInput.UseItemPressed;
    public bool UseItemHeld => Active && GameInput.UseItemHeld;
    public int QuickCycle => Active ? GameInput.QuickCycle : 0;
}
