using UnityEngine;

/// <summary>
/// Hình ảnh khi NGẮM ném: đường parabol (nét chấm) + vòng tròn đánh dấu chỗ rơi.
/// ItemUser gọi Simulate để tính quỹ đạo (cùng công thức với Rigidbody của ThrownItem nên rơi đúng chỗ đã ngắm),
/// rồi Show để vẽ. Tự tạo LineRenderer bằng code, không cần prefab.
/// </summary>
public class ThrowAim : MonoBehaviour
{
    public const int MaxPoints = 150;   // 150 bước x 0.02s = 3 giây bay

    LineRenderer path, marker;
    const int RingPoints = 40;
    static readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    void Awake()
    {
        var mat = MakeMaterial();
        path = MakeLine("AimPath", mat, 0.05f, false);
        path.textureMode = LineTextureMode.Tile;
        path.textureScale = new Vector2(2f, 1f);   // nét chấm thưa: lặp lại mỗi 0.5m
        path.startColor = new Color(1f, 1f, 1f, 0.9f);
        path.endColor = new Color(1f, 1f, 1f, 0.35f);

        var solid = MakeMaterial(false);
        marker = MakeLine("AimMarker", solid, 0.07f, true);
        marker.positionCount = RingPoints;
        marker.startColor = marker.endColor = new Color(1f, 0.85f, 0.4f, 0.95f);
        Hide();
    }

    static Material MakeMaterial(bool dotted = true)
    {
        var shader = Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        // Texture 2x1: nửa trắng, nửa trong suốt -> đường thành nét chấm
        var tex = new Texture2D(2, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        tex.SetPixel(0, 0, Color.white);
        tex.SetPixel(1, 0, dotted ? new Color(1f, 1f, 1f, 0f) : Color.white);
        tex.Apply();
        mat.mainTexture = tex;
        return mat;
    }

    LineRenderer MakeLine(string lineName, Material mat, float width, bool loop)
    {
        var go = new GameObject(lineName);
        go.transform.SetParent(transform, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.startWidth = lr.endWidth = width;
        lr.alignment = LineAlignment.View;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    public void Hide()
    {
        if (path != null) path.enabled = false;
        if (marker != null) marker.enabled = false;
    }

    /// <summary>Vẽ quỹ đạo gồm count điểm. hasHit = có chạm gì đó -> vẽ vòng đánh dấu bán kính markerRadius tại hit.</summary>
    public void Show(Vector3[] points, int count, bool hasHit, Vector3 hit, Vector3 normal, float markerRadius)
    {
        path.enabled = true;
        path.positionCount = count;
        for (int i = 0; i < count; i++) path.SetPosition(i, points[i]);

        marker.enabled = hasHit;
        if (!hasHit) return;
        // Vòng nằm phẳng theo mặt chạm (nghiêng theo normal)
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, normal);
        Vector3 center = hit + normal * 0.04f;
        for (int i = 0; i < RingPoints; i++)
        {
            float a = i / (float)RingPoints * Mathf.PI * 2f;
            marker.SetPosition(i, center + rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * markerRadius);
        }
    }

    /// <summary>
    /// Tính đường bay của vật ném từ origin với vận tốc vel (giống Rigidbody: trọng lực Physics.gravity, bước FixedDeltaTime).
    /// Dừng khi chạm vật nào đó không thuộc ignoreRoot (chính người ném). Trả về số điểm ghi vào points.
    /// </summary>
    public static int Simulate(Vector3 origin, Vector3 vel, Transform ignoreRoot, Vector3[] points,
                               out bool hasHit, out Vector3 hit, out Vector3 normal)
    {
        float dt = Time.fixedDeltaTime;
        Vector3 g = Physics.gravity;
        Vector3 p = origin, v = vel;
        points[0] = p;
        int n = 1;
        hasHit = false; hit = origin; normal = Vector3.up;

        while (n < points.Length)
        {
            v += g * dt;
            Vector3 np = p + v * dt;
            Vector3 d = np - p;
            float len = d.magnitude;
            if (len > 1e-5f)
            {
                int c = Physics.RaycastNonAlloc(p, d / len, hitBuffer, len, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue; int bi = -1;
                for (int i = 0; i < c; i++)
                {
                    if (hitBuffer[i].collider.transform.IsChildOf(ignoreRoot)) continue;
                    if (hitBuffer[i].distance < best) { best = hitBuffer[i].distance; bi = i; }
                }
                if (bi >= 0)
                {
                    hasHit = true; hit = hitBuffer[bi].point; normal = hitBuffer[bi].normal;
                    points[n++] = hit;
                    return n;
                }
            }
            points[n++] = np;
            p = np;
        }
        return n;
    }
}
