using UnityEngine;

/// <summary>
/// 2 kỹ năng CƯỜNG HÓA của người chơi (gắn lên Player):
///   - Cường hóa TẤN CÔNG (T / D-pad xuống): sát thương x1.5, tốc đánh x2, người tỏa lửa đỏ.
///   - Cường hóa PHÒNG THỦ (Y / D-pad trái): máu và posture bị trừ chỉ còn 1/2, người tỏa lửa xám.
/// Mỗi cái kéo dài 'duration' giây, tốn mana, dùng cùng lúc được cả hai. Đang hiệu lực thì không dùng lại được.
/// Chết / hồi sinh thì mất hết cường hóa.
/// PlayerCombat đọc DamageMultiplier / AttackSpeedMultiplier; phòng thủ chỉnh thẳng Health / Posture.damageTakenMultiplier.
/// </summary>
public class PlayerBuffs : MonoBehaviour
{
    [Header("Chung")]
    [Tooltip("Hiệu ứng kéo dài bao lâu (giây)")]
    public float duration = 30f;

    [Header("Cường hóa tấn công (T)")]
    public float attackManaCost = 40f;
    [Tooltip("Nhân sát thương")]
    public float damageMultiplier = 1.5f;
    [Tooltip("Nhân tốc độ chém (cả animation lẫn các mốc thời gian của đòn)")]
    public float attackSpeedMultiplier = 2f;
    [Tooltip("Lửa đỏ bao quanh người (lặp liên tục, gắn theo người)")]
    public GameObject attackAura;

    [Header("Cường hóa phòng thủ (Y)")]
    public float defenseManaCost = 40f;
    [Tooltip("Máu / posture bị trừ nhân với số này (0.5 = chỉ mất một nửa)")]
    [Range(0f, 1f)] public float damageTakenMultiplier = 0.5f;
    [Tooltip("Lửa xám bao quanh người")]
    public GameObject defenseAura;

    /// <summary>Thời gian còn lại (giây), 0 = không có. HUD đọc để hiện.</summary>
    public float AttackTimeLeft { get; private set; }
    public float DefenseTimeLeft { get; private set; }

    public float DamageMultiplier => AttackTimeLeft > 0f ? damageMultiplier : 1f;
    public float AttackSpeedMultiplier => AttackTimeLeft > 0f ? attackSpeedMultiplier : 1f;

    GameObject attackAuraObj, defenseAuraObj;
    Health health;
    Posture posture;
    Mana mana;

    void Awake()
    {
        health = GetComponent<Health>();
        posture = GetComponent<Posture>();
        mana = GetComponent<Mana>();
    }

    /// <summary>Bật cường hóa tấn công (PlayerCombat gọi khi bấm T).</summary>
    public void TryAttackBuff()
    {
        if (AttackTimeLeft > 0f) { ItemHUD.Toast("Cường hóa tấn công còn " + Mathf.CeilToInt(AttackTimeLeft) + "s"); return; }
        if (mana != null && !mana.TrySpend(attackManaCost)) { ItemHUD.Toast("Không đủ mana"); return; }
        AttackTimeLeft = duration;
        attackAuraObj = SpawnAura(attackAura, attackAuraObj);
        ItemHUD.Toast("Cường hóa tấn công!");
    }

    /// <summary>Bật cường hóa phòng thủ (PlayerCombat gọi khi bấm Y).</summary>
    public void TryDefenseBuff()
    {
        if (DefenseTimeLeft > 0f) { ItemHUD.Toast("Cường hóa phòng thủ còn " + Mathf.CeilToInt(DefenseTimeLeft) + "s"); return; }
        if (mana != null && !mana.TrySpend(defenseManaCost)) { ItemHUD.Toast("Không đủ mana"); return; }
        DefenseTimeLeft = duration;
        SetDefense(true);
        defenseAuraObj = SpawnAura(defenseAura, defenseAuraObj);
        ItemHUD.Toast("Cường hóa phòng thủ!");
    }

    /// <summary>Bỏ hết cường hóa (chết / hồi sinh).</summary>
    public void ClearAll()
    {
        AttackTimeLeft = 0f;
        DefenseTimeLeft = 0f;
        SetDefense(false);
        StopAura(ref attackAuraObj);
        StopAura(ref defenseAuraObj);
    }

    void Update()
    {
        if (AttackTimeLeft > 0f)
        {
            AttackTimeLeft -= Time.deltaTime;
            if (AttackTimeLeft <= 0f) { AttackTimeLeft = 0f; StopAura(ref attackAuraObj); ItemHUD.Toast("Hết cường hóa tấn công"); }
        }
        if (DefenseTimeLeft > 0f)
        {
            DefenseTimeLeft -= Time.deltaTime;
            if (DefenseTimeLeft <= 0f) { DefenseTimeLeft = 0f; SetDefense(false); StopAura(ref defenseAuraObj); ItemHUD.Toast("Hết cường hóa phòng thủ"); }
        }
    }

    void SetDefense(bool on)
    {
        float k = on ? damageTakenMultiplier : 1f;
        if (health != null) health.damageTakenMultiplier = k;
        if (posture != null) posture.damageTakenMultiplier = k;
    }

    /// <summary>Chủ nhân vật: đang có lửa tấn công / phòng thủ không (NetworkPlayer gửi cho máy khác).</summary>
    public bool AttackAuraOn => AttackTimeLeft > 0f;
    public bool DefenseAuraOn => DefenseTimeLeft > 0f;

    /// <summary>Con rối (PlayerBuffs bị tắt nhưng vẫn gọi được): chỉ bật / tắt lửa cho giống chủ nhân vật, không có tác dụng gì.</summary>
    public void SetRemoteAuras(bool attack, bool defense)
    {
        if (attack && attackAuraObj == null) attackAuraObj = SpawnAura(attackAura, null);
        else if (!attack && attackAuraObj != null) StopAura(ref attackAuraObj);
        if (defense && defenseAuraObj == null) defenseAuraObj = SpawnAura(defenseAura, null);
        else if (!defense && defenseAuraObj != null) StopAura(ref defenseAuraObj);
    }

    // Lửa gắn theo người (con của Player), dừng phát thì hạt cũ tàn dần rồi xóa
    GameObject SpawnAura(GameObject prefab, GameObject old)
    {
        if (old != null) Destroy(old);
        if (prefab == null) return null;
        return Instantiate(prefab, transform.position, transform.rotation, transform);
    }

    void StopAura(ref GameObject aura)
    {
        if (aura == null) return;
        foreach (var ps in aura.GetComponentsInChildren<ParticleSystem>())
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(aura, 1.5f);
        aura = null;
    }
}
