using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Cảm giác đánh": hitstop (khựng hình), rung camera, hiệu ứng hạt (tia lửa / máu).
/// Gọi từ bất cứ đâu: HitFeedback.Play(HitFeedback.Kind.Parry, điểm va chạm).
/// Tự sinh ra lần đầu được gọi, không cần đặt vào scene.
/// </summary>
public class HitFeedback : MonoBehaviour
{
    public enum Kind
    {
        Hit,        // Chém trúng người / bị chém trúng: máu đỏ
        Block,      // Đỡ bằng khiên: ít tia lửa
        Parry,      // Gạt đòn: nhiều tia lửa, khựng lâu hơn
        Deathblow   // Kết liễu: khựng lâu nhất, rung mạnh
    }

    // Thông số từng loại: thời gian khựng (giây thật), độ rung camera, số hạt, màu hạt
    struct Preset { public float hitstop, shake, shakeTime; public int particles; public Color colorA, colorB; public float speed; }

    static Preset Get(Kind k)
    {
        switch (k)
        {
            case Kind.Block:     return new Preset { hitstop = 0.04f, shake = 0.04f, shakeTime = 0.12f, particles = 12, colorA = new Color(1f, 0.8f, 0.3f), colorB = new Color(1f, 0.5f, 0.1f), speed = 4f };
            case Kind.Parry:     return new Preset { hitstop = 0.09f, shake = 0.08f, shakeTime = 0.18f, particles = 35, colorA = new Color(1f, 0.95f, 0.6f), colorB = new Color(1f, 0.6f, 0.1f), speed = 7f };
            case Kind.Deathblow: return new Preset { hitstop = 0.15f, shake = 0.15f, shakeTime = 0.3f,  particles = 40, colorA = new Color(0.8f, 0.05f, 0.05f), colorB = new Color(0.4f, 0f, 0f), speed = 5f };
            default:             return new Preset { hitstop = 0.06f, shake = 0.06f, shakeTime = 0.15f, particles = 18, colorA = new Color(0.75f, 0.05f, 0.05f), colorB = new Color(0.35f, 0f, 0f), speed = 3.5f };
        }
    }

    static HitFeedback instance;
    Material particleMaterial;

    /// <summary>
    /// Phát hiệu ứng va chạm. a, b = hai bên va chạm (người chém + kẻ bị chém / người đỡ + kẻ đánh):
    /// chỉ hai bên này bị khựng hình (hitstop), thế giới xung quanh vẫn chạy. Camera chỉ rung khi người chơi máy mình dính vào.
    /// </summary>
    public static void Play(Kind kind, Vector3 point, Transform a = null, Transform b = null)
    {
        if (instance == null)
        {
            var go = new GameObject("HitFeedback");
            instance = go.AddComponent<HitFeedback>();
        }
        var p = Get(kind);
        instance.PlaySoundFor(kind, point);
        instance.SpawnParticles(point, p);
        if ((a == null && b == null) || IsLocalPlayer(a) || IsLocalPlayer(b)) ThirdPersonCamera.Shake(p.shake, p.shakeTime);
        if (!GameManager.IsPaused) { Freeze(a, p.hitstop); Freeze(b, p.hitstop); }
    }

    static bool IsLocalPlayer(Transform t)
    {
        if (t == null) return false;
        var id = t.GetComponentInParent<PlayerIdentity>();
        return id != null && id.IsLocal;
    }

    // ===================== ÂM THANH =====================
    // File nằm trong Assets/Resources/Sounds -> nạp bằng tên qua Resources.Load (không cần kéo thả).

    // block1-4.wav = sword_hit_shield1-4 cắt còn 1.5s (bản gốc 8s để ở Assets/Download/Sounds_original)
    static readonly string[] BlockSounds = { "block1", "block2", "block3", "block4" };

    void PlaySoundFor(Kind kind, Vector3 point)
    {
        switch (kind)
        {
            case Kind.Parry:     PlaySound("parry", point, 1f, 0.05f); break;
            case Kind.Block:     PlaySound(BlockSounds[Random.Range(0, BlockSounds.Length)], point, 0.8f, 0.1f); break;
            case Kind.Deathblow: PlaySound("sword_hit_meat", point, 1f, 0.05f, 0.85f); break;
            default:             PlaySound("sword_hit_meat", point, 0.7f, 0.1f); break;
        }
    }

    /// <summary>Tiếng vút gió khi vung vũ khí (SwordHitbox gọi lúc bắt đầu mỗi cú chém).</summary>
    public static void PlaySwing(Vector3 point) => PlaySound("sword_swing", point, 0.5f, 0.12f);

    /// <summary>
    /// Phát một tiếng tại vị trí point. pitchJitter = lệch cao độ ngẫu nhiên (±) để nghe đỡ lặp lại;
    /// basePitch &lt; 1 = trầm hơn (nghe nặng hơn).
    /// </summary>
    public static void PlaySound(string clipName, Vector3 point, float volume, float pitchJitter, float basePitch = 1f)
    {
        var clip = Resources.Load<AudioClip>("Sounds/" + clipName);
        if (clip == null) return;
        var go = new GameObject("Sfx_" + clipName);
        go.transform.position = point;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = basePitch + Random.Range(-pitchJitter, pitchJitter);
        src.spatialBlend = 0.7f;      // phần lớn 3D (nghe được hướng), vẫn rõ khi camera ở xa
        src.minDistance = 3f;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(0.1f, src.pitch) + 0.1f);   // phát xong tự xóa
    }

    // ===================== HITSTOP =====================

    // Hitstop CỤC BỘ: KHÔNG đổi Time.timeScale (online sẽ làm khựng cả phòng).
    // Chỉ dừng 2 nhân vật va chạm: hoạt ảnh (Animator.speed = 0) + đồng hồ đòn đánh của chúng
    // (PlayerCombat.stateTimer, TrainingDummy.timer đọc HitFeedback.DeltaTime(transform)) -> động tác và hitbox không lệch nhau.
    class Frozen { public Animator anim; public float savedSpeed; public float until; }
    static readonly Dictionary<Transform, Frozen> frozen = new Dictionary<Transform, Frozen>();
    static readonly List<Transform> toRelease = new List<Transform>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHitstopStatics() { frozen.Clear(); toRelease.Clear(); }

    /// <summary>Thời gian trôi frame này của nhân vật 'root' (0 khi đang khựng hình). Dùng cho đồng hồ đòn đánh.</summary>
    public static float DeltaTime(Transform root) => frozen.ContainsKey(root) ? 0f : Time.deltaTime;

    // Gốc nhân vật: object có TrainingDummy / PlayerCombat (đưa xương / vũ khí con vào thì vẫn tìm đúng)
    static Transform RootOf(Transform t)
    {
        var td = t.GetComponentInParent<TrainingDummy>();
        if (td != null) return td.transform;
        var pc = t.GetComponentInParent<PlayerCombat>();
        return pc != null ? pc.transform : t;
    }

    static void Freeze(Transform t, float duration)
    {
        if (t == null || duration <= 0f) return;
        var root = RootOf(t);
        float until = Time.time + duration;   // Time.time: đang Pause thì khựng cũng dừng theo
        if (frozen.TryGetValue(root, out var f)) { f.until = Mathf.Max(f.until, until); return; }   // đang khựng: kéo dài
        var anim = root.GetComponentInChildren<Animator>();
        if (anim == null) return;
        frozen[root] = new Frozen { anim = anim, savedSpeed = anim.speed, until = until };
        anim.speed = 0f;
    }

    void Update()
    {
        if (frozen.Count == 0) return;
        toRelease.Clear();
        foreach (var kv in frozen)
            if (kv.Key == null || Time.time >= kv.Value.until) toRelease.Add(kv.Key);
        foreach (var k in toRelease)
        {
            var f = frozen[k];
            if (f.anim != null) f.anim.speed = f.savedSpeed;
            frozen.Remove(k);
        }
    }

    // ===================== HẠT =====================

    void SpawnParticles(Vector3 point, Preset p)
    {
        var go = new GameObject("HitParticles");
        go.transform.position = point;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.2f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(p.speed * 0.4f, p.speed);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        main.startColor = new ParticleSystem.MinMaxGradient(p.colorA, p.colorB);
        main.gravityModifier = 1.5f;
        main.useUnscaledTime = true;          // vẫn bay trong lúc hitstop -> trông "nổ" ra đẹp hơn
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;   // bay xong tự xóa object

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)p.particles) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.05f;

        // Hạt dạng vệt dài theo hướng bay (giống tia lửa)
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.04f;
        renderer.lengthScale = 1.5f;
        renderer.sharedMaterial = GetMaterial();

        ps.Play();
    }

    Material GetMaterial()
    {
        if (particleMaterial != null) return particleMaterial;
        // Shader hạt của URP (không ánh sáng, màu theo hạt)
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        particleMaterial = new Material(shader);
        return particleMaterial;
    }
}
