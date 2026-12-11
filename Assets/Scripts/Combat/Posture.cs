using System;
using UnityEngine;

/// <summary>
/// Thanh posture (thế đứng) kiểu Sekiro. Gắn lên mọi nhân vật chiến đấu (người chơi, Rake, Maria...).
///
/// - Bị đánh trúng / đỡ đòn / bị parry thì posture giảm (xem PostureRules ở cuối file).
/// - Không bị trừ trong regenDelay giây thì posture tự hồi dần.
/// - Posture về 0 = VỠ THẾ: choáng, không làm gì được. Trong lúc choáng posture hồi dần,
///   hồi đầy thì tỉnh dậy.
/// </summary>
public class Posture : MonoBehaviour
{
    [Header("Chỉ số")]
    [Tooltip("Posture tối đa")]
    public float maxPosture = 100f;
    [Tooltip("Posture damage: mỗi đòn đánh trúng người địch sẽ trừ posture của địch bằng số này")]
    public float postureDamage = 20f;

    [Header("Hồi phục")]
    [Tooltip("Không bị trừ posture trong bao lâu (giây) thì bắt đầu hồi")]
    public float regenDelay = 4f;
    [Tooltip("Tốc độ hồi khi bình thường (điểm/giây)")]
    public float regenRate = 4f;
    [Tooltip("Khi vỡ thế: mất bao lâu (giây) để hồi đầy và tỉnh dậy")]
    public float brokenRecoverTime = 2.5f;

    /// <summary>
    /// Posture hiện tại. Hiện trong Inspector: lúc Play có thể sửa số để test (đặt 0 = vỡ thế ngay).
    /// Code khác chỉ nên đổi qua TakePostureDamage / Restore / ResetPosture.
    /// </summary>
    [Tooltip("Posture hiện tại. Lúc đang Play sửa số này để test (về 0 = vỡ thế).")]
    public float Current;
    /// <summary>Đang vỡ thế (choáng) không?</summary>
    public bool IsBroken { get; private set; }
    /// <summary>Tỉ lệ còn lại (0 = vỡ thế, 1 = đầy) - dùng để vẽ thanh posture.</summary>
    public float Ratio => maxPosture > 0f ? Current / maxPosture : 0f;

    /// <summary>Báo khi posture về 0 (bắt đầu choáng).</summary>
    public event Action OnBroken;
    /// <summary>Báo khi hồi đầy sau choáng (tỉnh dậy).</summary>
    public event Action OnRecovered;

    float lastDamageTime = -999f;

    void Awake()
    {
        Current = maxPosture;
    }

    /// <summary>Đặt lại đầy posture, hết choáng (dùng khi hồi sinh).</summary>
    public void ResetPosture()
    {
        Current = maxPosture;
        IsBroken = false;
        lastDamageTime = -999f;
    }

    /// <summary>Hồi posture (thuốc hồi thế...). Đang choáng thì không hồi được (tự hồi theo thời gian choáng).</summary>
    public void Restore(float amount)
    {
        if (IsBroken || amount <= 0f) return;
        Current = Mathf.Min(maxPosture, Current + amount);
    }

    /// <summary>Trừ posture. Đang choáng thì không trừ thêm.</summary>
    /// <summary>Posture bị trừ nhân với số này (cường hóa phòng thủ đặt 0.5). Mặc định 1.</summary>
    [HideInInspector] public float damageTakenMultiplier = 1f;

    /// <summary>ignoreReduction = true: không giảm theo damageTakenMultiplier (vd tiếng gầm boss luôn phá thế).</summary>
    public void TakePostureDamage(float amount, bool ignoreReduction = false)
    {
        if (!ignoreReduction) amount *= damageTakenMultiplier;
        if (IsBroken || amount <= 0f) return;
        Current = Mathf.Max(0f, Current - amount);
        lastDamageTime = Time.time;
        if (Current <= 0f)
        {
            IsBroken = true;
            Debug.Log("[Posture] " + name + " VỠ THẾ!");
            OnBroken?.Invoke();
        }
    }

    void Update()
    {
        // Posture bị sửa thẳng trong Inspector về 0 thì cũng vỡ thế như bị đánh vỡ
        if (!IsBroken && Current <= 0f)
        {
            IsBroken = true;
            lastDamageTime = Time.time;
            Debug.Log("[Posture] " + name + " VỠ THẾ! (sửa số)");
            OnBroken?.Invoke();
        }

        if (IsBroken)
        {
            // Đang choáng: hồi đều để đầy sau đúng brokenRecoverTime giây, đầy thì tỉnh dậy
            Current = Mathf.Min(maxPosture, Current + maxPosture / Mathf.Max(0.01f, brokenRecoverTime) * Time.deltaTime);
            if (Current >= maxPosture)
            {
                IsBroken = false;
                Debug.Log("[Posture] " + name + " tỉnh lại");
                OnRecovered?.Invoke();
            }
        }
        else if (Time.time - lastDamageTime >= regenDelay)
        {
            // Bình thường: một lúc không bị trừ thì hồi dần
            Current = Mathf.Min(maxPosture, Current + regenRate * Time.deltaTime);
        }
    }
}

/// <summary>
/// Luật trừ posture khi một đòn đánh của A chạm tới B (static = gọi thẳng PostureRules.Apply, không cần tạo object).
///   Trúng người  -> B mất posture damage của A
///   Đỡ (block)   -> B mất 50% posture damage của A
///   Parry        -> A (kẻ bị gạt đòn) mất posture damage của B x 2
///   Né           -> không ai mất gì
/// </summary>
public static class PostureRules
{
    public const float BlockMultiplier = 0.5f;
    public const float ParryMultiplier = 2f;

    public static void Apply(Component attacker, Component defender, HitResult result)
    {
        if (attacker == null || defender == null) return;
        Posture a = attacker.GetComponentInParent<Posture>();
        Posture b = defender.GetComponentInParent<Posture>();

        switch (result)
        {
            case HitResult.Hit:
                if (a != null && b != null) b.TakePostureDamage(a.postureDamage);
                break;
            case HitResult.Blocked:
                if (a != null && b != null) b.TakePostureDamage(a.postureDamage * BlockMultiplier);
                break;
            case HitResult.Parried:
                if (a != null && b != null) a.TakePostureDamage(b.postureDamage * ParryMultiplier);
                break;
        }
    }
}
