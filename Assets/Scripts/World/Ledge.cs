using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gờ bám được (có vạch sáng đánh dấu). Người chơi nhảy / rơi tới gần, tay chạm tới mép thì tự bám (xem Climbing).
///
/// Cách đặt:
///  - Gốc object = điểm GIỮA MÉP, nằm trên mặt trên của gờ.
///  - Trục Z xanh dương (forward) = hướng người treo nhìn vào (vào trong vách).
///  - Width = chiều dài mép bám được (theo trục X đỏ).
/// Lúc chơi tự sinh một vạch sáng dọc mép (tắt Show Marker nếu không muốn).
/// </summary>
public class Ledge : MonoBehaviour
{
    [Tooltip("Chiều dài mép bám được (m), theo trục X của object")]
    public float width = 2f;
    [Tooltip("Hiện vạch sáng đánh dấu dọc mép lúc chơi")]
    public bool showMarker = true;
    [Tooltip("Vật liệu vạch đánh dấu (để trống = tự tạo màu vàng)")]
    public Material markerMaterial;

    /// <summary>Mọi gờ đang bật trong scene (Climbing tìm trong đây).</summary>
    public static readonly List<Ledge> All = new List<Ledge>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    /// <summary>Hướng người treo nhìn vào (nằm ngang).</summary>
    public Vector3 Forward
    {
        get
        {
            Vector3 f = transform.forward; f.y = 0f;
            return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
        }
    }

    Vector3 Along
    {
        get
        {
            Vector3 r = transform.right; r.y = 0f;
            return r.sqrMagnitude > 0.001f ? r.normalized : Vector3.right;
        }
    }

    /// <summary>Điểm trên mép gần p nhất (chừa 0.3m ở 2 đầu để người không lòi ra ngoài gờ).</summary>
    public Vector3 ClosestPoint(Vector3 p)
    {
        float half = Mathf.Max(0f, width * 0.5f - 0.3f);
        float s = Mathf.Clamp(Vector3.Dot(p - transform.position, Along), -half, half);
        return transform.position + Along * s;
    }

    void Start()
    {
        if (!showMarker) return;
        // Vạch sáng: thanh mảnh nằm dọc mép, nhô lên một chút (không có va chạm)
        var m = GameObject.CreatePrimitive(PrimitiveType.Cube);
        m.name = "LedgeMarker";
        Destroy(m.GetComponent<Collider>());
        m.transform.SetParent(transform, false);
        m.transform.position = transform.position + Vector3.up * 0.015f - Forward * 0.02f;
        m.transform.rotation = Quaternion.LookRotation(Forward);
        m.transform.localScale = new Vector3(width, 0.03f, 0.05f);
        var r = m.GetComponent<Renderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (markerMaterial != null) r.sharedMaterial = markerMaterial;
        else
        {
            var sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh != null)
            {
                var mat = new Material(sh);
                mat.SetColor("_BaseColor", new Color(1f, 0.8f, 0.3f));
                r.sharedMaterial = mat;
            }
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.3f);
        Vector3 a = transform.position - Along * width * 0.5f, b = transform.position + Along * width * 0.5f;
        Gizmos.DrawLine(a, b);
        Gizmos.DrawRay(transform.position, Forward * 0.4f);
    }
}
