using UnityEngine;

/// <summary>
/// Vùng phòng boss: người chơi bước vào hộp này (trigger) thì các quái trong danh sách phát hiện ngay,
/// không cần nhìn thấy / nghe thấy.
/// Cách dùng: object có BoxCollider bật "Is Trigger" phủ lòng phòng, kéo boss vào ô "Bosses".
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class BossRoom : MonoBehaviour
{
    [Tooltip("Các quái sẽ phát hiện người chơi ngay khi người chơi vào phòng")]
    public TrainingDummy[] bosses;

    void Reset()
    {
        GetComponent<BoxCollider>().isTrigger = true;
    }

    // Dùng OnTriggerStay (không chỉ Enter) để: boss vừa sống lại (nghỉ tượng / hồi sinh) mà người chơi
    // vẫn đang đứng trong phòng thì cũng bị phát hiện lại. ForceAlert tự bỏ qua nếu boss đã đang truy đuổi.
    void OnTriggerStay(Collider other)
    {
        var player = other.GetComponentInParent<PlayerCombat>();
        if (player == null || player.IsDead) return;
        // Boss nhắm người vừa bước vào phòng (đã đang đánh ai thì giữ nguyên)
        foreach (var b in bosses)
            if (b != null && b.isActiveAndEnabled) b.ForceAlert(player);
    }

    void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        Gizmos.color = new Color(1f, 0.5f, 0f, 0.15f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(box.center, box.size);
    }
}
