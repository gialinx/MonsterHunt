using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vệt chém sáng bám theo lưỡi kiếm: mỗi frame ghi lại 2 đầu lưỡi (chuôi + mũi, lấy từ SwordHitbox),
/// nối các vị trí gần nhất thành một dải lụa mờ dần về phía sau.
/// Gắn lên Player. PlayerCombat gọi Begin(màu) khi bắt đầu cú chém có vệt, End() khi xong
/// (vệt còn lại tự mờ hết trong 'lifetime' giây).
/// </summary>
public class SwordTrail : MonoBehaviour
{
    [Tooltip("Lấy 2 đầu lưỡi kiếm từ hitbox này. Để trống = tự tìm trên Player.")]
    public SwordHitbox source;
    [Tooltip("Vật liệu vệt (trong suốt / cộng sáng)")]
    public Material material;
    [Tooltip("Mỗi điểm trên vệt tồn tại bao lâu (giây) -> vệt dài / ngắn")]
    public float lifetime = 0.18f;
    [Tooltip("Bỏ bớt phần sát chuôi (0..1): 0.3 = vệt chỉ phủ 70% lưỡi phía mũi")]
    [Range(0f, 0.9f)] public float hiltCut = 0.25f;

    struct Sample { public Vector3 hilt, tip; public float time; }
    readonly List<Sample> samples = new List<Sample>();
    bool emitting;
    Color color = Color.white;

    Mesh mesh;
    GameObject meshObj;
    readonly List<Vector3> verts = new List<Vector3>();
    readonly List<Color> cols = new List<Color>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<int> tris = new List<int>();

    void Awake()
    {
        if (source == null) source = GetComponentInChildren<SwordHitbox>();
        // Dải vệt nằm ở object riêng, tọa độ thế giới (không đi theo người chơi -> vệt ở lại sau lưỡi kiếm)
        meshObj = new GameObject(name + "_SwordTrail");
        meshObj.hideFlags = HideFlags.DontSave;
        mesh = new Mesh { name = "SwordTrail" };
        mesh.MarkDynamic();
        meshObj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = meshObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    void OnDestroy()
    {
        if (meshObj != null) Destroy(meshObj);
    }

    /// <summary>Bắt đầu vẽ vệt với màu c.</summary>
    public void Begin(Color c)
    {
        color = c;
        emitting = true;
    }

    /// <summary>Ngừng thêm điểm mới (phần vệt còn lại tự mờ đi).</summary>
    public void End() => emitting = false;

    /// <summary>Đang vẽ vệt không + màu (NetworkPlayer gửi cho máy khác).</summary>
    public bool Emitting => emitting;
    public Color CurrentColor => color;

    void LateUpdate()
    {
        float now = Time.time;
        if (emitting && source != null && source.GetBladeLine(out Vector3 hilt, out Vector3 tip))
            samples.Add(new Sample { hilt = Vector3.Lerp(hilt, tip, hiltCut), tip = tip, time = now });
        // Bỏ các điểm đã quá hạn
        while (samples.Count > 0 && now - samples[0].time > lifetime) samples.RemoveAt(0);
        Rebuild(now);
    }

    void Rebuild(float now)
    {
        mesh.Clear();
        if (samples.Count < 2) return;
        verts.Clear(); cols.Clear(); uvs.Clear(); tris.Clear();
        for (int i = 0; i < samples.Count; i++)
        {
            var s = samples[i];
            float age = Mathf.Clamp01((now - s.time) / lifetime);   // 0 = mới nhất, 1 = sắp biến mất
            Color c = color; c.a *= (1f - age) * (1f - age);
            verts.Add(s.hilt); verts.Add(s.tip);
            cols.Add(c); cols.Add(c);
            uvs.Add(new Vector2(age, 0f)); uvs.Add(new Vector2(age, 1f));
            if (i > 0)
            {
                int b = i * 2;
                // 2 mặt (vệt nhìn được từ cả hai phía)
                tris.Add(b - 2); tris.Add(b - 1); tris.Add(b);
                tris.Add(b - 1); tris.Add(b + 1); tris.Add(b);
                tris.Add(b - 2); tris.Add(b); tris.Add(b - 1);
                tris.Add(b - 1); tris.Add(b); tris.Add(b + 1);
            }
        }
        mesh.SetVertices(verts);
        mesh.SetColors(cols);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
    }
}
