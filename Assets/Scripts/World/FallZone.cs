using UnityEngine;

/// <summary>
/// Vùng đáy vực: người chơi rơi xuống chạm vào hộp này (trigger) thì mất một phần máu
/// rồi được đưa về mép vực (returnPoint), giống kiểu Sekiro.
/// Hết máu vì rơi thì chết như bình thường.
/// Cách dùng: object có BoxCollider bật "Is Trigger", đặt dưới đáy vực, gán returnPoint = chỗ đứng an toàn trên mép.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class FallZone : MonoBehaviour
{
    [Tooltip("Chỗ đưa người chơi về sau khi rơi (mép vực phía trước). Mũi tên xanh (trục Z) = hướng quay mặt.")]
    public Transform returnPoint;
    [Tooltip("Mất bao nhiêu phần máu tối đa khi rơi (0.2 = 20%)")]
    [Range(0f, 1f)] public float damagePercent = 0.2f;

    void Reset()
    {
        GetComponent<BoxCollider>().isTrigger = true;
    }

    void OnTriggerEnter(Collider other)
    {
        var player = other.GetComponentInParent<PlayerCombat>();
        if (player == null || returnPoint == null) return;

        var health = player.GetComponent<Health>();
        if (health != null)
        {
            if (!player.IsGhost) health.TakeDamage(health.maxHealth * damagePercent);   // ma rơi vực: chỉ đưa về mép, không mất máu
            if (health.Current <= 0f) return;   // chết rồi thì để màn chết / hồi sinh lo
        }
        player.TeleportTo(returnPoint.position, returnPoint.rotation);
    }

    void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        Gizmos.color = new Color(1f, 0.2f, 0.1f, 0.25f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.matrix = Matrix4x4.identity;
        if (returnPoint != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawLine(transform.position, returnPoint.position);
        }
    }
}
