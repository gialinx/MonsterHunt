using UnityEngine;

/// <summary>
/// Mana (linh lực) của người chơi: dùng kỹ năng thì tốn, tự hồi dần, uống bình mana thì hồi nhanh.
/// Gắn lên Player cạnh Health / Posture. Nghỉ tượng Phật / hồi sinh thì đầy lại (PlayerCombat.RestoreFull).
/// </summary>
public class Mana : MonoBehaviour
{
    [Tooltip("Mana tối đa")]
    public float maxMana = 100f;
    [Tooltip("Ngừng dùng kỹ năng bao lâu (giây) thì bắt đầu tự hồi")]
    public float regenDelay = 2f;
    [Tooltip("Tốc độ tự hồi (mana/giây)")]
    public float regenRate = 5f;

    [Tooltip("Mana hiện tại. Lúc Play sửa số này để test.")]
    public float Current;

    /// <summary>Tỉ lệ còn lại (0..1) để vẽ thanh mana.</summary>
    public float Ratio => maxMana > 0f ? Current / maxMana : 0f;
    /// <summary>Lần cuối định dùng kỹ năng mà thiếu mana (HUD nháy đỏ thanh mana).</summary>
    public float LastFailTime { get; private set; } = -999f;

    float lastSpendTime = -999f;

    void Awake() => Current = maxMana;

    /// <summary>Đủ mana thì trừ và trả về true; thiếu thì không trừ, trả về false.</summary>
    public bool TrySpend(float cost)
    {
        if (cost <= 0f) return true;
        if (Current < cost) { LastFailTime = Time.time; return false; }
        Current -= cost;
        lastSpendTime = Time.time;
        return true;
    }

    /// <summary>Hồi mana (bình mana...). Không vượt quá tối đa.</summary>
    public void Restore(float amount)
    {
        if (amount <= 0f) return;
        Current = Mathf.Min(maxMana, Current + amount);
    }

    /// <summary>Đầy mana (nghỉ tượng Phật / hồi sinh).</summary>
    public void ResetMana()
    {
        Current = maxMana;
        lastSpendTime = -999f;
    }

    void Update()
    {
        if (Current < maxMana && Time.time - lastSpendTime >= regenDelay)
            Current = Mathf.Min(maxMana, Current + regenRate * Time.deltaTime);
    }
}
