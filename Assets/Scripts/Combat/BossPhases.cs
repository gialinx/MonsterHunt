using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Boss 2 giai đoạn. Gắn cùng object với BossEnemy + Health + Posture của boss
/// (BossEnemy gọi InterceptDeath / ResetPhases / SummonWave của script này).
///
/// Giai đoạn 1 hết máu (bị chém / bị kết liễu) -> KHÔNG chết mà sang giai đoạn 2:
///   1. Đầy lại máu + posture, đổi skin (phase2Material).
///   2. Dùng skill 3 "tru lên" (state howlState): đứng yên, chém không làm khựng.
///      Tới howlEffectTime giây: gầm (Roar.Do) -> người chơi trong bán kính stunRadius bị CHOÁNG (vỡ thế),
///      trừ khi đang trong khung bất tử của cú né; rồi gọi ra summonCount con quái (summonPrefab).
///   3. Đánh tiếp, nhưng chỉ dùng các chuỗi đòn có Phase = 0 hoặc 2 (TrainingDummy.comboPhase = 2).
///      Hết máu lần 2 mới chết thật.
/// Người chơi chết / nghỉ tượng (TrainingDummy.ResetAll) -> boss về giai đoạn 1, skin cũ, quái được gọi ra biến mất.
/// </summary>
[RequireComponent(typeof(BossEnemy))]
public class BossPhases : MonoBehaviour
{
    [Header("Giai đoạn 2")]
    [Tooltip("Skin (vật liệu) của giai đoạn 2. Để trống = không đổi skin.")]
    public Material phase2Material;

    [Header("Skill 3: tru lên")]
    [Tooltip("State trong Animator của động tác tru")]
    public string howlState = "Attack3";
    [Tooltip("Động tác tru dài bao lâu (giây); xong thì boss đánh tiếp")]
    public float howlLength = 3.33f;
    [Tooltip("Giây thứ mấy của động tác tru thì gây choáng + gọi quái")]
    public float howlEffectTime = 1.2f;
    [Tooltip("Người chơi trong bán kính này (m) bị choáng")]
    public float stunRadius = 9f;

    [Header("Gọi quái")]
    [Tooltip("Prefab quái được gọi ra (vd Watcher_Enemy)")]
    public GameObject summonPrefab;
    public int summonCount = 2;
    [Tooltip("Quái xuất hiện cách boss bao xa (m), hai bên sườn")]
    public float summonDistance = 5f;
    [Tooltip("Số con được gọi ra còn sống cùng lúc tối đa = Summon Base + Summon Per Player × số người chơi trong phòng. " +
             "Đủ rồi thì tiếng tru / đòn gầm Attack3 không gọi thêm.")]
    public int summonBase = 2;
    public int summonPerPlayer = 2;

    /// <summary>Số người chơi trong phòng. Chưa có mạng: đếm số nhân vật người chơi (PlayerCombat) đang có trong scene.</summary>
    static int PlayerCount()
    {
        int n = FindObjectsByType<PlayerCombat>(FindObjectsInactive.Exclude).Length;
        return Mathf.Max(1, n);
    }

    /// <summary>Tối đa bao nhiêu con được gọi ra còn sống cùng lúc (2 + 2 × số người chơi).</summary>
    public int MaxAliveSummons => summonBase + summonPerPlayer * PlayerCount();

    /// <summary>Đang ở giai đoạn mấy (1 hoặc 2).</summary>
    public int Phase { get; private set; } = 1;

    BossEnemy dummy;
    Health health;
    Posture posture;
    Renderer[] renderers;
    Material[][] phase1Materials;
    readonly List<GameObject> summons = new List<GameObject>();

    void Awake()
    {
        dummy = GetComponent<BossEnemy>();
        health = GetComponent<Health>();
        posture = GetComponent<Posture>();
        renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        phase1Materials = new Material[renderers.Length][];
        for (int i = 0; i < renderers.Length; i++) phase1Materials[i] = renderers[i].sharedMaterials;
    }

    /// <summary>TrainingDummy gọi khi boss sắp chết. Trả về true = chặn cái chết, sang giai đoạn 2.</summary>
    public bool InterceptDeath()
    {
        if (Phase != 1) return false;
        Phase = 2;
        StartCoroutine(EnterPhase2());
        return true;
    }

    IEnumerator EnterPhase2()
    {
        Debug.Log("[Boss] " + name + " sang GIAI ĐOẠN 2");
        if (health != null) health.ResetHealth();
        if (posture != null) posture.ResetPosture();
        if (phase2Material != null) SetSkin(phase2Material);

        dummy.PlayScripted(howlState, howlLength);
        // Lóe sáng đỏ báo trước tiếng tru (không đỡ được, phải né)
        float warnAt = Mathf.Max(0f, howlEffectTime - dummy.unblockableWarnLead);
        yield return new WaitForSeconds(warnAt);
        dummy.ShowUnblockableWarning();
        yield return new WaitForSeconds(howlEffectTime - warnAt);
        if (dummy.IsDead) yield break;

        // Người chơi trong bán kính: vỡ thế (trừ khi né đúng lúc) + khói bụi + rung camera
        Roar.Do(transform.position + transform.forward * 2f, stunRadius, dummy.roarEffect, dummy);
        SummonWave();
        dummy.comboPhase = 2;   // từ giờ dùng các chuỗi đòn của giai đoạn 2
    }

    /// <summary>
    /// Gọi ra một đợt summonCount con (skill tru khi sang giai đoạn 2 + mỗi lần boss dùng đòn gầm Attack3).
    /// Đếm số con còn sống trước: không vượt quá MaxAliveSummons (2 + 2 × số người chơi).
    /// </summary>
    public void SummonWave()
    {
        summons.RemoveAll(s => s == null);
        int alive = 0;
        foreach (var s in summons)
        {
            var td = s.GetComponent<TrainingDummy>();
            if (s.activeInHierarchy && td != null && !td.IsDead) alive++;
        }
        int max = MaxAliveSummons;
        int made = 0;
        for (int i = 0; i < summonCount; i++)
        {
            if (alive >= max) break;
            Summon(i);
            alive++;
            made++;
        }
        Debug.Log("[Boss] Gọi thêm " + made + " con, đang sống " + alive + "/" + max);
    }

    void Summon(int index)
    {
        if (summonPrefab == null) return;
        // Chia đều hai bên sườn boss (con 0 bên phải, con 1 bên trái, ...)
        float side = (index % 2 == 0) ? 1f : -1f;
        float angle = side * (60f + 25f * (index / 2));
        Vector3 pos = transform.position + Quaternion.Euler(0f, angle, 0f) * transform.forward * summonDistance;
        if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 3f, NavMesh.AllAreas)) pos = hit.position;
        else pos = transform.position;

        var go = Instantiate(summonPrefab, pos, transform.rotation);
        summons.Add(go);
        var td = go.GetComponent<TrainingDummy>();
        if (td != null)
        {
            td.isSummon = true;
            StartCoroutine(AlertNextFrame(td));   // chờ 1 frame cho quái mới khởi tạo xong rồi mới cho phát hiện
        }
    }

    IEnumerator AlertNextFrame(TrainingDummy td)
    {
        yield return null;
        if (td != null) td.ForceAlert(dummy.target);   // quái được gọi ra nhắm cùng người boss đang đánh
    }

    void SetSkin(Material m)
    {
        foreach (var r in renderers)
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = m;
            r.sharedMaterials = mats;
        }
    }

    /// <summary>
    /// Máy khách (boss là con rối): Host báo đang ở giai đoạn mấy -> chỉ đổi skin cho khớp
    /// (máu / tru / gọi quái do Host làm, khách nhận qua ảnh chụp + tin gầm).
    /// </summary>
    public void ApplyNetPhase(int phase)
    {
        if (phase == Phase) return;
        Phase = phase;
        if (phase == 2) { if (phase2Material != null) SetSkin(phase2Material); }
        else if (renderers != null)
            for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterials = phase1Materials[i];
    }

    /// <summary>Về giai đoạn 1 (TrainingDummy.ResetToHome gọi): skin cũ, xóa quái đã gọi ra.</summary>
    public void ResetPhases()
    {
        StopAllCoroutines();
        Phase = 1;
        if (dummy != null) dummy.comboPhase = 1;
        if (renderers != null)
            for (int i = 0; i < renderers.Length; i++) renderers[i].sharedMaterials = phase1Materials[i];
        foreach (var s in summons) if (s != null) Destroy(s);
        summons.Clear();
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        UnityEditor.Handles.color = new Color(1f, 0.3f, 0.1f, 0.6f);
        UnityEditor.Handles.DrawWireDisc(transform.position, Vector3.up, stunRadius);
    }
#endif
}
