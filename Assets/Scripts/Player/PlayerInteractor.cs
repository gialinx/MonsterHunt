using UnityEngine;

/// <summary>
/// Gắn lên Player. Mỗi frame tìm thứ tương tác được (Interactable) gần nhất trong tầm,
/// HUD hiện chữ "[F] NGHỈ"..., bấm F (hoặc G) / RT thì gọi Interact của thứ đó.
/// Chỉ tương tác được khi đang tự do (không chém, không đỡ, không né, không chết) và đứng trên đất.
/// </summary>
[RequireComponent(typeof(PlayerCombat))]
public class PlayerInteractor : MonoBehaviour
{
    // Phím bấm của nhân vật này (chỉ người chơi máy mình nhận phím, xem PlayerControls.cs)
    PlayerControls controls;
    PlayerControls Controls => controls ?? (controls = PlayerIdentity.ControlsOf(this));

    [Tooltip("Thứ tương tác cao / thấp hơn người chơi quá ngần này (m) thì bỏ qua (vd item trên mái nhà)")]
    public float maxHeightDiff = 1.5f;

    /// <summary>Thứ đang ở gần nhất, tương tác được (null = không có). HUD dùng để hiện chữ.</summary>
    public Interactable Current { get; private set; }

    /// <summary>Đang bận một tương tác kéo dài (vd đang nghỉ ở tượng Phật) -> không tìm thứ khác.</summary>
    [HideInInspector] public bool Busy;

    public PlayerCombat Combat { get; private set; }
    public PlayerMovement Movement { get; private set; }

    void Awake()
    {
        Combat = GetComponent<PlayerCombat>();
        Movement = GetComponent<PlayerMovement>();
    }

    void Update()
    {
        if (GameManager.IsPaused) return;

        bool free = !Busy && Combat.State == PlayerCombat.CombatState.Free && Movement.IsGrounded && !Combat.IsGhost;   // ma không tương tác được
        Current = free ? FindNearest() : null;

        // F vừa là tương tác vừa là kết liễu / ám sát: có mục tiêu kết liễu / ám sát thì nhường cho PlayerCombat
        // (HUD cũng chỉ hiện chữ KẾT LIỄU / ÁM SÁT lúc đó)
        if (Current != null && Controls.InteractPressed && Current.BlockedReason(this) == null
            && Combat.FindDeathblowTarget() == null && Combat.FindStealthKillTarget() == null)
            Current.Interact(this);
    }

    Interactable FindNearest()
    {
        Interactable best = null;
        float bestDist = float.MaxValue;
        Vector3 me = transform.position;
        foreach (var it in Interactable.All)
        {
            Vector3 d = it.InteractPointFor(me) - me;
            if (Mathf.Abs(d.y) > maxHeightDiff) continue;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist <= it.interactRange && dist < bestDist) { bestDist = dist; best = it; }
        }
        return best;
    }
}
