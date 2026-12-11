using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vật bị ném đi (đồng xu, bom khói). Bay theo đường cong (Rigidbody), chạm vật nào đó thì:
///  - ThrowDistract: phát tiếng động (Noise.Emit) -> quái trong bán kính nghe thấy và tới kiểm tra.
///  - SmokeBomb: nổ đám khói (SmokeCloud).
/// </summary>
public class ThrownItem : MonoBehaviour
{
    ItemData item;
    bool landed;
    NetworkPlayer owner;   // người ném (máy mình): khói nổ thì báo máy khác
    bool remote;           // bản sao của vật người máy khác ném: chỉ để nhìn (tiếng động / khói do máy người ném báo)

    /// <summary>
    /// Ném vật. owner = nhân vật máy mình ném (chơi chung). remote = true: bản sao trên máy khác, rơi xuống không phát
    /// tiếng động / không nổ khói (máy người ném đã làm và báo sang, tránh 2 lần).
    /// </summary>
    public static void Spawn(ItemData item, Vector3 position, Vector3 velocity, Collider ignore, NetworkPlayer owner = null, bool remote = false)
    {
        var go = new GameObject("Thrown_" + item.Id);
        go.transform.position = position;

        if (item.worldPrefab != null)
        {
            var model = Instantiate(item.worldPrefab, go.transform);
            model.transform.localPosition = Vector3.zero;
            model.transform.localScale *= item.pickupScale;   // nhân thêm, không ghi đè hệ số tỉ lệ sẵn có của model
        }

        var col = go.AddComponent<SphereCollider>();
        col.radius = 0.08f;
        if (ignore != null) Physics.IgnoreCollision(col, ignore);   // không va vào chính người ném

        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.2f;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        rb.linearVelocity = velocity;
        rb.angularVelocity = new Vector3(8f, 0f, 3f);

        var t = go.AddComponent<ThrownItem>();
        t.item = item;
        t.owner = owner;
        t.remote = remote;
        Destroy(go, 12f);   // phòng bay mãi
    }

    void OnCollisionEnter(Collision c)
    {
        if (landed) return;
        landed = true;
        Vector3 p = c.contactCount > 0 ? c.GetContact(0).point : transform.position;

        if (item.effect == ItemEffect.ThrowDistract)
        {
            if (!remote) Noise.Emit(p, item.radius);   // quái trong bán kính này nghe thấy (khách: NetworkPlayer chuyển sang Host)
            Destroy(gameObject, 4f);      // đồng xu nằm lại một lúc rồi biến mất
        }
        else if (item.effect == ItemEffect.SmokeBomb)
        {
            if (!remote)
            {
                SmokeCloud.Create(p, item.radius, item.amount);
                if (owner != null) owner.SendSmoke(p, item.radius, item.amount);   // máy khác (cả Host: quái mất dấu) cũng có khói
            }
            Destroy(gameObject);
        }
    }
}

/// <summary>
/// Đám khói của bom khói. Người chơi đứng trong khói thì quái không thấy và không nghe thấy
/// (TrainingDummy hỏi SmokeCloud.Covers). Quái đang truy đuổi mất dấu sau ít giây như bình thường.
/// </summary>
public class SmokeCloud : MonoBehaviour
{
    static readonly List<SmokeCloud> all = new List<SmokeCloud>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => all.Clear();

    /// <summary>Điểm này có nằm trong đám khói nào không?</summary>
    public static bool Covers(Vector3 point)
    {
        foreach (var s in all)
            if ((s.transform.position - point).sqrMagnitude <= s.radius * s.radius) return true;
        return false;
    }

    float radius;

    public static void Create(Vector3 position, float radius, float seconds)
    {
        var go = new GameObject("SmokeCloud");
        go.transform.position = position;
        var s = go.AddComponent<SmokeCloud>();
        s.radius = Mathf.Max(1f, radius);
        s.Build(seconds);
        Destroy(go, seconds + 3f);
    }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    void Build(float seconds)
    {
        var ps = gameObject.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = seconds;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3f, 5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(radius * 0.6f, radius * 1.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.75f, 0.75f, 0.55f), new Color(0.55f, 0.55f, 0.58f, 0.55f));
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)35) });
        // Thêm khói đều đặn trong lúc còn hiệu lực
        emission.rateOverTime = 8f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = radius * 0.6f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var renderer = gameObject.GetComponent<ParticleSystemRenderer>();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);   // trong suốt
        mat.SetFloat("_Blend", 0f);
        mat.renderQueue = 3000;
        renderer.sharedMaterial = mat;
        ps.Play();
        // Hết thời gian thì khói không còn che nữa (dù hạt còn tan dần)
        Invoke(nameof(Dissipate), seconds);
    }

    void Dissipate() => radius = 0f;
}
