using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vẽ vòng âm thanh của người chơi ngay trong game (để test lén lút). Gắn lên Player, cạnh PlayerMovement.
///  - Vòng XANH DƯƠNG dưới chân = tiếng bước chân lúc này (PlayerMovement.NoiseRadius):
///    chạy thì to, đi bộ nhỏ hơn, đứng yên rất nhỏ, ngồi hoặc đang nhảy thì mất hẳn.
///    Quái đứng TRONG vòng này sẽ nghe thấy bạn (thanh "?" đầy dần).
///  - Vòng CAM loang ra rồi mờ dần = tiếng động bất chợt (Noise.Emit): tiếp đất, chém trúng, đỡ đòn...
///    Quái trong vòng này lập tức nghi ngờ và đi tới xem.
///  - Vòng ĐỎ quanh một con quái = nó vừa thấy bạn và hô gọi đồng đội (bán kính lớn).
///  - Vòng TÍM quanh một con quái = nó được gọi và hô tiếp cho mấy con bên cạnh (bán kính nhỏ).
/// </summary>
public class NoiseRings : MonoBehaviour
{
    [Tooltip("Bật / tắt hiển thị (có trong bảng cài đặt test)")]
    public bool show = true;
    public float lineWidth = 0.05f;
    public Color stepColor = new Color(0.3f, 0.75f, 1f, 0.8f);
    public Color burstColor = new Color(1f, 0.55f, 0.15f, 1f);
    [Tooltip("Vẽ cả vòng quái hô gọi đồng đội (có trong bảng cài đặt test)")]
    public bool showCalls = true;
    public Color callColor = new Color(1f, 0.15f, 0.15f, 1f);
    public Color relayColor = new Color(0.75f, 0.35f, 1f, 1f);
    [Tooltip("Vòng tiếng bước chân to / nhỏ dần trong ngần này giây (cho đỡ giật)")]
    public float stepSmoothTime = 0.12f;
    [Tooltip("Vòng tiếng động bất chợt: thời gian loang ra, rồi thời gian mờ dần (giây)")]
    public float burstGrowTime = 0.25f;
    public float burstFadeTime = 0.8f;

    const int Segments = 64;

    // Một vòng tiếng động bất chợt đang hiện
    class Burst
    {
        public LineRenderer line;
        public Vector3 center;
        public float radius;
        public float age;
        public Color color;
    }

    PlayerMovement movement;
    Material lineMat;
    LineRenderer stepRing;
    float stepRadius, stepVelocity;
    readonly List<Burst> bursts = new List<Burst>();
    readonly Stack<LineRenderer> pool = new Stack<LineRenderer>();   // vòng đã dùng xong, để tái sử dụng
    Transform root;

    void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        lineMat = new Material(Shader.Find("Sprites/Default"));
        // Gốc chứa các vòng: không nằm trong Player để vòng không xoay theo nhân vật
        root = new GameObject("NoiseRings").transform;
        stepRing = NewRing();
    }

    // Static event -> nhớ hủy đăng ký (project tắt Domain Reload)
    void OnEnable()
    {
        Noise.OnNoise += OnNoise;
        TrainingDummy.OnCall += OnCall;
    }
    void OnDisable()
    {
        Noise.OnNoise -= OnNoise;
        TrainingDummy.OnCall -= OnCall;
        if (root) root.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        if (root) Destroy(root.gameObject);
        if (lineMat) Destroy(lineMat);
    }

    // Vẽ ở ngang chân người chơi (điểm chém trúng thường ở tầm ngực, vẽ ở đó khó nhìn)
    void OnNoise(Vector3 position, float radius) =>
        AddBurst(new Vector3(position.x, transform.position.y + 0.06f, position.z), radius, burstColor);

    // Quái hô gọi đồng đội: vẽ ở chân con quái đó
    void OnCall(Vector3 position, float radius, bool loud)
    {
        if (showCalls) AddBurst(position + Vector3.up * 0.06f, radius, loud ? callColor : relayColor);
    }

    void AddBurst(Vector3 center, float radius, Color color)
    {
        if (!show || !PlayerIdentity.IsLocalObject(this)) return;   // chỉ vẽ cho người chơi máy mình
        var b = new Burst { line = pool.Count > 0 ? pool.Pop() : NewRing(), radius = radius, center = center, color = color };
        b.line.gameObject.SetActive(true);
        bursts.Add(b);
    }

    void LateUpdate()
    {
        bool show = this.show && PlayerIdentity.IsLocalObject(this);   // chỉ vẽ cho người chơi máy mình
        root.gameObject.SetActive(show);
        if (!show || movement == null) return;

        // --- Vòng tiếng bước chân ---
        stepRadius = Mathf.SmoothDamp(stepRadius, movement.NoiseRadius, ref stepVelocity, stepSmoothTime);
        bool hasStep = stepRadius > 0.05f;
        stepRing.gameObject.SetActive(hasStep);
        if (hasStep) SetRing(stepRing, transform.position + Vector3.up * 0.05f, stepRadius, stepColor);

        // --- Các vòng tiếng động bất chợt ---
        for (int i = bursts.Count - 1; i >= 0; i--)
        {
            var b = bursts[i];
            b.age += Time.deltaTime;
            float grow = Mathf.Clamp01(b.age / burstGrowTime);
            float fade = Mathf.Clamp01((b.age - burstGrowTime) / burstFadeTime);
            if (fade >= 1f)
            {
                b.line.gameObject.SetActive(false);
                pool.Push(b.line);
                bursts.RemoveAt(i);
                continue;
            }
            // Loang ra nhanh lúc đầu rồi chậm lại (giống sóng âm), sau đó mờ dần
            float r = b.radius * (1f - (1f - grow) * (1f - grow));
            Color c = b.color;
            c.a *= 1f - fade;
            SetRing(b.line, b.center, r, c);
        }
    }

    LineRenderer NewRing()
    {
        var go = new GameObject("Ring");
        go.transform.SetParent(root, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = lineMat;
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = Segments;
        lr.widthMultiplier = lineWidth;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    static void SetRing(LineRenderer lr, Vector3 center, float radius, Color c)
    {
        for (int i = 0; i < Segments; i++)
        {
            float a = i * Mathf.PI * 2f / Segments;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
        }
        lr.startColor = lr.endColor = c;
    }
}
