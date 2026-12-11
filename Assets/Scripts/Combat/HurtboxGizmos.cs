using UnityEngine;

/// <summary>
/// Luôn vẽ các vùng nhận sát thương (hurtbox) trong cửa sổ Scene, không cần chọn object,
/// cả khi đang chỉnh sửa lẫn khi đang Play. Chỉ để xem/debug, không ảnh hưởng gameplay.
/// (Trong cửa sổ Game cũng xem được nếu bật nút "Gizmos" ở góc trên bên phải.)
/// </summary>
public class HurtboxGizmos : MonoBehaviour
{
    [Tooltip("Bật/tắt vẽ")]
    public bool show = true;
    [Tooltip("BẬT: chỉ vẽ collider nằm trên layer 'Hurtbox' (dùng cho người chơi). " +
             "TẮT: vẽ mọi collider của object này (dùng cho kẻ địch, vì kiếm người chơi chém vào collider thường của chúng).")]
    public bool onlyHurtboxLayer = true;
    public Color color = new Color(0.2f, 1f, 0.3f, 0.9f);

    // OnDrawGizmos: Unity gọi hàm này mỗi khi vẽ cửa sổ Scene, kể cả khi KHÔNG chọn object
    void OnDrawGizmos()
    {
        if (!show) return;
        int hurtLayer = LayerMask.NameToLayer("Hurtbox");
        Gizmos.color = color;

        foreach (var col in GetComponentsInChildren<Collider>())
        {
            if (!col.enabled) continue;
            if (onlyHurtboxLayer && col.gameObject.layer != hurtLayer) continue;
            if (col is CharacterController) continue;   // khối va chạm di chuyển, không phải hurtbox

            if (col is CapsuleCollider cap) DrawCapsule(cap);
            else if (col is BoxCollider box)
            {
                Gizmos.matrix = box.transform.localToWorldMatrix;
                Gizmos.DrawWireCube(box.center, box.size);
                Gizmos.matrix = Matrix4x4.identity;
            }
            else if (col is SphereCollider sph)
            {
                Gizmos.DrawWireSphere(sph.transform.TransformPoint(sph.center), sph.radius * MaxScale(sph.transform));
            }
        }
    }

    // Gizmos không có sẵn hình con nhộng (capsule) -> vẽ 2 quả cầu ở 2 đầu + 4 đường nối
    static void DrawCapsule(CapsuleCollider cap)
    {
        Transform t = cap.transform;
        Vector3 axis = cap.direction == 0 ? Vector3.right : cap.direction == 1 ? Vector3.up : Vector3.forward;
        float scale = MaxScale(t);
        float radius = cap.radius * scale;
        float half = Mathf.Max(0f, cap.height * 0.5f - cap.radius);   // nửa đoạn thẳng giữa 2 đầu cầu (local)

        Vector3 top = t.TransformPoint(cap.center + axis * half);
        Vector3 bottom = t.TransformPoint(cap.center - axis * half);
        Gizmos.DrawWireSphere(top, radius);
        Gizmos.DrawWireSphere(bottom, radius);

        Vector3 dir = top - bottom;
        Vector3 side1 = Vector3.Cross(dir.sqrMagnitude > 0.0001f ? dir.normalized : t.up, Vector3.up);
        if (side1.sqrMagnitude < 0.001f) side1 = Vector3.right;
        side1 = side1.normalized * radius;
        Vector3 side2 = Vector3.Cross(dir.sqrMagnitude > 0.0001f ? dir.normalized : t.up, side1).normalized * radius;
        Gizmos.DrawLine(top + side1, bottom + side1);
        Gizmos.DrawLine(top - side1, bottom - side1);
        Gizmos.DrawLine(top + side2, bottom + side2);
        Gizmos.DrawLine(top - side2, bottom - side2);
    }

    static float MaxScale(Transform t)
    {
        Vector3 s = t.lossyScale;
        return Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
    }
}
