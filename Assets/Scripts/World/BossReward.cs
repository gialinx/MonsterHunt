using UnityEngine;

/// <summary>
/// Phần thưởng của boss: các object trong "reveal" (vd chìa khóa đặt sẵn) bị ẨN cho tới khi boss
/// (TrainingDummy có persistentId) bị giết hẳn, rồi mới hiện ra.
/// Item đặt sẵn bên trong vẫn tự ẩn nếu thế giới ghi là đã nhặt (ItemPickup.RefreshFromWorld).
/// Chơi chung: Host báo "boss đã chết" cho mọi máy (WorldState.RaiseFlag) nên khách cũng thấy hiện ra.
/// </summary>
public class BossReward : MonoBehaviour
{
    [Tooltip("Boss phải giết (cần có persistentId)")]
    public TrainingDummy boss;
    [Tooltip("Các object hiện ra khi boss đã chết (để TẮT sẵn trong scene)")]
    public GameObject[] reveal;

    float nextCheck;

    void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + 0.25f;   // không cần hỏi mỗi frame
        bool show = boss != null && boss.IsDefeatedForever;
        foreach (var go in reveal)
            if (go != null && go.activeSelf != show) go.SetActive(show);
    }
}
