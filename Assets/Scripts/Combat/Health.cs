using System;
using UnityEngine;

/// <summary>
/// Máu (HP) của một nhân vật. Chỉ trừ máu khi bị đánh TRÚNG (đỡ / parry / né thì không mất máu).
/// Hết máu thì dừng ở 0 (chưa có chết / biến mất).
/// </summary>
public class Health : MonoBehaviour
{
    [Tooltip("Máu tối đa")]
    public float maxHealth = 100f;

    /// <summary>
    /// Máu hiện tại. Hiện trong Inspector: lúc Play có thể sửa số để test (đặt 0 = chết ngay).
    /// Code khác chỉ nên đổi máu qua TakeDamage / Heal / ResetHealth.
    /// </summary>
    [Tooltip("Máu hiện tại. Lúc đang Play sửa số này để test (về 0 = chết).")]
    public float Current;
    bool deathFired;   // đã báo OnDied chưa (tránh báo 2 lần)
    /// <summary>Tỉ lệ máu còn lại (0..1) - dùng để vẽ thanh máu.</summary>
    public float Ratio => maxHealth > 0f ? Current / maxHealth : 0f;
    public bool IsDead => Current <= 0f;

    /// <summary>Báo khi máu về 0 (để sau này làm chết).</summary>
    public event Action OnDied;

    void Awake()
    {
        Current = maxHealth;
    }

    /// <summary>Hồi đầy máu (dùng khi hồi sinh).</summary>
    public void ResetHealth() { Current = maxHealth; deathFired = false; }

    // Máu bị sửa thẳng trong Inspector về 0 thì cũng phải chết như bị đánh chết
    void Update()
    {
        if (Current > 0f) deathFired = false;
        else if (!deathFired) { deathFired = true; Debug.Log("[Health] " + name + " hết máu (sửa số)"); OnDied?.Invoke(); }
    }

    /// <summary>Hồi máu (bình hồi máu...). Không vượt quá máu tối đa, người đã chết thì không hồi được.</summary>
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;
        Current = Mathf.Min(maxHealth, Current + amount);
    }

    /// <summary>Giết ngay (dùng cho đòn kết liễu).</summary>
    public void Kill() => TakeDamage(Current, true);

    /// <summary>Máu bị trừ nhân với số này (cường hóa phòng thủ đặt 0.5). Mặc định 1.</summary>
    [HideInInspector] public float damageTakenMultiplier = 1f;

    /// <summary>Trừ máu. ignoreReduction = true thì không giảm theo damageTakenMultiplier (vd giết ngay).</summary>
    public void TakeDamage(float amount, bool ignoreReduction = false)
    {
        if (!ignoreReduction) amount *= damageTakenMultiplier;
        if (IsDead || amount <= 0f) return;
        Current = Mathf.Max(0f, Current - amount);
        if (IsDead && !deathFired)
        {
            deathFired = true;
            Debug.Log("[Health] " + name + " hết máu");
            OnDied?.Invoke();
        }
    }

    /// <summary>Trừ máu cho người bị đánh nếu kết quả là TRÚNG.</summary>
    public static void ApplyHit(Component defender, HitResult result, float damage)
    {
        if (result != HitResult.Hit || defender == null) return;
        Health h = defender.GetComponentInParent<Health>();
        if (h != null) h.TakeDamage(damage);
    }
}
