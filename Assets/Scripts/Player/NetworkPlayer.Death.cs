using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// (partial của NetworkPlayer) CHẾT KHI CHƠI CHUNG:
///   1. Hết máu -> NGÃ XUỐNG, chờ đồng đội cứu trong downTime (30s). Không hiện màn hình DEATH.
///   2. Đồng đội đứng cạnh GIỮ F / RT reviveTime (5s) -> đứng dậy tại chỗ với nửa máu.
///      Trong lúc đang được cứu thì đồng hồ 30s DỪNG; bị ngắt thì đếm tiếp.
///   3. Hết 30s không ai cứu -> thành MA: quái không thấy / không đánh, đi xuyên người và quái (không xuyên địa hình),
///      không đánh / dùng đồ / tương tác (vẫn leo gờ được), rơi vực không mất máu.
///      Ma tự chạy về tượng Phật đã lưu (điểm hồi sinh) -> sống lại đầy máu. Quái KHÔNG sống lại.
///   4. Cả phòng không còn ai đứng (ai cũng ngã / là ma) -> mọi người hồi sinh ở tượng, quái sống lại (như chết khi chơi 1 mình).
/// Chơi 1 mình: như cũ (màn hình DEATH, bấm hồi sinh).
/// Máy CHỦ NHÂN VẬT quyết trạng thái của nhân vật mình; Host chỉ xét "cả phòng cùng chết".
/// </summary>
public partial class NetworkPlayer
{
    public enum Life : byte { Alive, Downed, Ghost }

    [Header("Chết khi chơi chung")]
    [Tooltip("Ngã xuống chờ cứu bao lâu (giây) rồi thành ma")]
    public float downTime = 30f;
    [Tooltip("Đồng đội phải giữ nút bao lâu (giây) để cứu")]
    public float reviveTime = 5f;
    [Tooltip("Đứng cách người ngã bao xa (m) thì cứu được")]
    public float reviveRange = 1.8f;
    [Tooltip("Được cứu thì đứng dậy với bao nhiêu phần máu")]
    [Range(0.05f, 1f)] public float reviveHealth = 0.5f;
    [Tooltip("Ma tới gần điểm hồi sinh (tượng) trong bán kính này (m) thì sống lại")]
    public float ghostReviveRadius = 2.5f;

    readonly NetworkVariable<byte> life =
        new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Số giây chờ cứu còn lại (chủ ghi, làm tròn để đỡ gửi) - đồng đội thấy trên thanh đồng đội
    readonly NetworkVariable<byte> downLeft =
        new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    public Life LifeState => (Life)life.Value;

    /// <summary>Chữ trạng thái cạnh tên trên thanh đồng đội (null = bình thường).</summary>
    public string StatusText => LifeState == Life.Downed ? "NGÃ " + downLeft.Value + "s" : LifeState == Life.Ghost ? "MA" : null;

    float downTimer;
    float lastRevivePing = -99f;   // lần cuối đồng đội báo "đang giữ nút cứu mình"

    // Người cứu (máy mình): đang cứu ai, được bao lâu
    NetworkPlayer reviveTarget;
    float reviveProgress, nextRevivePing;

    // ===================== MỖI KHUNG HÌNH =====================

    void UpdateDeath()
    {
        if (combat == null) return;
        if (IsOwner) UpdateOwnLife();
        else
        {
            // Con rối: quái (trên Host) phớt lờ người đang ngã / là ma
            combat.IsGhost = LifeState == Life.Ghost;
            combat.AwaitingRevive = LifeState == Life.Downed;
        }
        SetGhostLook(LifeState == Life.Ghost);
        if (IsOwner) UpdateReviving();
        if (IsServer && IsOwner) CheckWholeRoomDown();
    }

    void UpdateOwnLife()
    {
        switch (LifeState)
        {
            case Life.Alive:
                // Hết máu khi đang chơi chung -> ngã chờ cứu (chơi 1 mình: để màn hình DEATH như cũ)
                if (combat.State == PlayerCombat.CombatState.Dead && NetworkSession.HasOthers && !combat.AwaitingRevive)
                {
                    combat.AwaitingRevive = true;
                    downTimer = restoreDownLeft > 0f ? restoreDownLeft : downTime;   // vào lại phòng khi đang ngã: đếm tiếp
                    restoreDownLeft = 0f;
                    life.Value = (byte)Life.Downed;
                    ItemHUD.Toast("Ngã xuống  ·  chờ đồng đội cứu");
                }
                break;

            case Life.Downed:
                if (combat.State != PlayerCombat.CombatState.Dead) { SetLife(Life.Alive); break; }   // đã được hồi sinh cách khác
                if (!NetworkSession.HasOthers)
                {
                    // Đồng đội rời phòng hết: không còn ai cứu -> màn hình DEATH như chơi 1 mình
                    combat.AwaitingRevive = false;
                    life.Value = (byte)Life.Alive;
                    break;
                }
                if (Time.time - lastRevivePing > 0.35f) downTimer -= Time.deltaTime;   // đang được cứu thì dừng đồng hồ
                byte left = (byte)Mathf.CeilToInt(Mathf.Max(0f, downTimer));
                if (downLeft.Value != left) downLeft.Value = left;
                if (downTimer <= 0f) BecomeGhost();
                break;

            case Life.Ghost:
                // Tới gần tượng (điểm hồi sinh) rồi BẤM F / RT mới sống lại
                nearRevivePoint = NearRevivePoint();
                if (nearRevivePoint && GetComponent<PlayerIdentity>().Controls.InteractPressed && !GameManager.IsPaused)
                {
                    combat.TeleportTo(combat.SpawnPosition, transform.rotation);   // đặt xuống đất ở chỗ hồi sinh, bật lại va chạm
                    var anim = GetComponentInChildren<Animator>();
                    if (anim != null) anim.CrossFadeInFixedTime("Locomotion", 0.2f, 0);   // thôi dáng bay
                    combat.RestoreFull();
                    SetLife(Life.Alive);
                    ItemHUD.Toast("Đã hồi sinh ở tượng Phật");
                }
                break;
        }
    }

    bool nearRevivePoint;

    bool NearRevivePoint()
    {
        Vector3 d = combat.SpawnPosition - transform.position;
        return Mathf.Abs(d.y) < 3f && new Vector2(d.x, d.z).magnitude <= ghostReviveRadius;
    }

    void SetLife(Life l)
    {
        combat.IsGhost = l == Life.Ghost;
        combat.AwaitingRevive = l == Life.Downed;
        // Ma không leo gờ / không tiếng bước chân (bay bằng PlayerMovement.GhostFly)
        var climb = GetComponent<Climbing>(); if (climb != null) climb.enabled = l != Life.Ghost;
        var steps = GetComponent<Footsteps>(); if (steps != null) steps.enabled = l != Life.Ghost;
        life.Value = (byte)l;
    }

    void BecomeGhost()
    {
        combat.ReviveInPlace(1f);   // đứng dậy (máu chỉ để không bị tính là chết; ma không bị đánh)
        SetLife(Life.Ghost);
        ItemHUD.Toast("Thành MA  ·  chạy về tượng Phật để hồi sinh");
    }

    // ===================== CỨU ĐỒNG ĐỘI (máy người cứu) =====================

    void UpdateReviving()
    {
        var target = FindDownedTeammate();
        bool holding = target != null && GetComponent<PlayerIdentity>().Controls.InteractHeld &&
                       !combat.IsDead && combat.State == PlayerCombat.CombatState.Free && !GameManager.IsPaused;
        if (!holding || target != reviveTarget)
        {
            reviveTarget = holding ? target : null;
            reviveProgress = 0f;
            if (!holding) { promptTarget = target; return; }
        }
        promptTarget = target;
        reviveProgress += Time.deltaTime;
        if (Time.time >= nextRevivePing) { nextRevivePing = Time.time + 0.15f; target.RevivePingRpc(); }   // báo người ngã: dừng đồng hồ
        if (reviveProgress >= reviveTime)
        {
            target.ReviveDoneRpc();
            reviveTarget = null;
            reviveProgress = 0f;
        }
    }

    NetworkPlayer promptTarget;   // người ngã gần nhất (để vẽ chữ "GIỮ F · CỨU")

    NetworkPlayer FindDownedTeammate()
    {
        NetworkPlayer best = null;
        float bestDist = reviveRange;
        foreach (var id in PlayerIdentity.All)
        {
            if (id == null || id.gameObject == gameObject) continue;
            var np = id.GetComponent<NetworkPlayer>();
            if (np == null || !np.IsSpawned || np.LifeState != Life.Downed) continue;
            Vector3 d = id.transform.position - transform.position; d.y = 0f;
            if (d.magnitude <= bestDist) { bestDist = d.magnitude; best = np; }
        }
        return best;
    }

    // Gửi tới máy CHỦ của người ngã (gọi trên bản con rối của họ ở máy người cứu)
    [Rpc(SendTo.Owner)]
    void RevivePingRpc() => lastRevivePing = Time.time;

    [Rpc(SendTo.Owner)]
    void ReviveDoneRpc()
    {
        if (LifeState != Life.Downed) return;
        combat.ReviveInPlace(reviveHealth);
        SetLife(Life.Alive);
        ItemHUD.Toast("Được đồng đội cứu");
    }

    // ===================== CẢ PHÒNG CÙNG CHẾT (Host xét) =====================

    float nextWipeCheck;

    void CheckWholeRoomDown()
    {
        if (!NetworkSession.HasOthers || Time.time < nextWipeCheck) return;
        nextWipeCheck = Time.time + 0.5f;
        int count = 0;
        foreach (var id in PlayerIdentity.All)
        {
            var np = id != null ? id.GetComponent<NetworkPlayer>() : null;
            if (np == null || !np.IsSpawned) continue;
            count++;
            // Còn người đứng (sống, không ngã, không phải ma) -> chưa sao
            if (np.LifeState == Life.Alive && id.Combat != null && id.Combat.State != PlayerCombat.CombatState.Dead) return;
        }
        if (count == 0) return;
        Debug.Log("[Mạng] Cả phòng đã ngã -> mọi người hồi sinh ở tượng");
        WholeRoomDownRpc();
    }

    // Gửi trên nhân vật của Host, mỗi máy xử lý nhân vật CỦA MÌNH
    [Rpc(SendTo.Everyone)]
    void WholeRoomDownRpc()
    {
        var local = PlayerIdentity.Local;
        var np = local != null ? local.GetComponent<NetworkPlayer>() : null;
        if (np == null || np.combat == null) return;
        np.SetLife(Life.Alive);
        np.combat.Respawn();   // về tượng, đầy máu; Host: quái sống lại (khách: ResetAll tự bỏ qua)
        ItemHUD.Toast("Cả nhóm đã gục  ·  hồi sinh ở tượng Phật");
    }

    // ===================== MA: TRÔNG TRONG SUỐT, MẤT CHÂN + VŨ KHÍ, LỬA PHỤT XUỐNG =====================

    static Material ghostMaterial;
    Renderer[] ghostRenderers;
    Material[][] originalMaterials;
    bool ghostLook;

    Animator ghostAnimator;
    Transform legL, legR, hips, head;
    [Tooltip("Ma bay: thân ngả về trước tối đa bao nhiêu độ (clip Flying gốc nằm ngang ~90°)")]
    public float ghostMaxLean = 45f;
    [Tooltip("Ma bay ngang mà đang lên cao: thân ngả bao nhiêu độ")]
    public float ghostLeanUp = 30f;
    [Tooltip("Ma bay ngang mà đang xuống thấp: thân ngả bao nhiêu độ")]
    public float ghostLeanDown = 60f;
    float ghostLeanNow = 45f, ghostVy, lastGhostY;
    Vector3 legScaleL, legScaleR;
    GameObject ghostFlame, ghostFlameLegs;
    [Tooltip("Lửa thứ 2 (chỗ chân bị mất): lùi xuống dưới khớp đùi bao nhiêu m theo hướng thân")]
    public float ghostLegFlameOffset = 0.5f;

    // Mọi máy: nhân vật đang là ma thì trông xanh nhạt trong suốt, mất chân + kiếm / khiên, lửa xanh phụt xuống dưới
    void SetGhostLook(bool on)
    {
        if (on == ghostLook) return;
        ghostLook = on;
        if (ghostAnimator == null)
        {
            ghostAnimator = GetComponentInChildren<Animator>();
            if (ghostAnimator != null && ghostAnimator.isHuman)
            {
                legL = ghostAnimator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                legR = ghostAnimator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                hips = ghostAnimator.GetBoneTransform(HumanBodyBones.Hips);
                head = ghostAnimator.GetBoneTransform(HumanBodyBones.Head);
            }
        }
        if (on)
        {
            if (ghostMaterial == null) ghostMaterial = MakeGhostMaterial();
            ghostRenderers = GetComponentsInChildren<Renderer>();
            originalMaterials = new Material[ghostRenderers.Length][];
            for (int i = 0; i < ghostRenderers.Length; i++)
            {
                var r = ghostRenderers[i];
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (IsWeapon(r)) { r.enabled = false; continue; }   // ma không cầm vũ khí
                originalMaterials[i] = r.sharedMaterials;
                var mats = new Material[r.sharedMaterials.Length];
                for (int k = 0; k < mats.Length; k++) mats[k] = ghostMaterial;
                r.sharedMaterials = mats;
            }
            if (legL != null) legScaleL = legL.localScale;
            if (legR != null) legScaleR = legR.localScale;
            lastGhostY = transform.position.y; ghostVy = 0f; ghostLeanNow = ghostMaxLean;
            ghostFlameLegs = MakeGhostFlame();   // lửa ở chỗ chân bị mất (người dùng bỏ lửa ở thân, ghostFlame giờ luôn null)
        }
        else
        {
            if (ghostRenderers != null)
                for (int i = 0; i < ghostRenderers.Length; i++)
                {
                    var r = ghostRenderers[i];
                    if (r == null) continue;
                    if (IsWeapon(r)) r.enabled = true;
                    else if (originalMaterials != null && i < originalMaterials.Length && originalMaterials[i] != null) r.sharedMaterials = originalMaterials[i];
                }
            ghostRenderers = null;
            if (legL != null) legL.localScale = legScaleL;
            if (legR != null) legR.localScale = legScaleR;
            StopFlame(ref ghostFlame);
            StopFlame(ref ghostFlameLegs);
        }
    }

    // Tắt phun rồi để lửa cũ tàn hết mới xóa
    static void StopFlame(ref GameObject flame)
    {
        if (flame == null) return;
        foreach (var ps in flame.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        Destroy(flame, 2f);
        flame = null;
    }

    static bool IsWeapon(Renderer r) => r.name == "Sword" || r.name == "Shield";

    // Gọi mỗi LateUpdate (sau Animator): thu chân về 0 để chỉ còn thân trên, lửa bám theo hông
    void UpdateGhostBody()
    {
        if (!ghostLook) return;
        // Độ ngả theo hướng bay lên / xuống (tính từ vị trí thật nên con rối trên máy khác cũng đúng)
        float dt = Time.deltaTime;
        if (dt > 0f) ghostVy = Mathf.Lerp(ghostVy, (transform.position.y - lastGhostY) / dt, 1f - Mathf.Exp(-8f * dt));
        lastGhostY = transform.position.y;
        float wantLean = ghostVy > 0.5f ? ghostLeanUp : ghostVy < -0.5f ? ghostLeanDown : ghostMaxLean;
        ghostLeanNow = Mathf.MoveTowards(ghostLeanNow, wantLean, 120f * dt);   // đổi dần, không giật
        // Thân ngả quá mức (clip bay nằm ngang ~90°) -> xoay hông dựng lên cho vừa (cả lúc đang hòa từ idle sang bay)
        if (hips != null && head != null)
        {
            Vector3 spine = head.position - hips.position;
            float lean = Vector3.Angle(spine, Vector3.up);
            if (lean > ghostLeanNow)
            {
                Vector3 axis = Vector3.Cross(spine, Vector3.up);
                if (axis.sqrMagnitude > 0.0001f) hips.rotation = Quaternion.AngleAxis(lean - ghostLeanNow, axis.normalized) * hips.rotation;
            }
        }
        if (legL != null) legL.localScale = Vector3.one * 0.001f;
        if (legR != null) legR.localScale = Vector3.one * 0.001f;
        Vector3 at = hips != null ? hips.position : transform.position + Vector3.up;
        if (ghostFlame != null)
            ghostFlame.transform.SetPositionAndRotation(at + Vector3.down * 0.1f, Quaternion.identity);   // hướng phun đã chỉnh trong MakeGhostFlame
        if (ghostFlameLegs != null)
        {
            // Lửa thứ 2 ở chỗ chân bị mất: giữa 2 khớp đùi, lùi thêm một chút theo hướng thân (đầu -> hông) cho ra hẳn dưới hông
            Vector3 stump = legL != null && legR != null ? (legL.position + legR.position) * 0.5f : at;
            Vector3 down = head != null && hips != null ? (hips.position - head.position).normalized : Vector3.down;
            ghostFlameLegs.transform.SetPositionAndRotation(stump + down * ghostLegFlameOffset, Quaternion.identity);
        }
    }

    [Tooltip("Lửa dưới thân ma dày gấp bao nhiêu lần lửa cường hóa tấn công")]
    public float ghostFlameDensity = 2.2f;
    [Tooltip("Kích thước lửa so với lửa cường hóa (0.5 = một nửa)")]
    public float ghostFlameSize = 0.5f;
    [Tooltip("Tốc độ lửa phun so với lửa cường hóa (0.33 = một phần ba)")]
    public float ghostFlameSpeed = 0.33f;
    [Tooltip("Trọng lực kéo lửa xuống (0 = không, 0.3 = rơi nhẹ)")]
    public float ghostFlameGravity = 0.6f;
    [Tooltip("Màu lửa: tông màu 0..1 (0.57 = xanh dương, 0.5 = xanh lơ, 0.75 = tím)")]
    [Range(0f, 1f)] public float ghostFlameHue = 0.57f;

    // Lửa dưới thân ma = lửa cường hóa tấn công (PlayerBuffs.attackAura, prefab AuraAttack) nhưng dày hơn và phun XUỐNG
    GameObject MakeGhostFlame()
    {
        var buffs = GetComponent<PlayerBuffs>();
        if (buffs != null && buffs.attackAura != null)
        {
            var fx = Instantiate(buffs.attackAura, transform);
            fx.name = "GhostFlame";
            foreach (var p in fx.GetComponentsInChildren<ParticleSystem>(true))
            {
                var em = p.emission;
                if (p.name == "CastRing") { em.enabled = false; p.Clear(); continue; }   // vòng lóe lúc bật buff: không cần
                em.rateOverTime = em.rateOverTime.constant * ghostFlameDensity;
                var main = p.main;
                main.startSize = Scale(main.startSize, ghostFlameSize);
                main.startSpeed = Scale(main.startSpeed, ghostFlameSpeed);
                // Chậm lại thì độ rung (noise) cũng phải giảm theo, không thì rung mạnh hơn lực rơi -> lửa bay tứ tung, có hạt bay lên.
                // Thêm chút trọng lực để lửa rơi xuống rõ ràng.
                var noise = p.noise;
                if (noise.enabled) noise.strength = Scale(noise.strength, ghostFlameSpeed);
                main.gravityModifier = ghostFlameGravity;
                main.startLifetime = Scale(main.startLifetime, 1.6f);   // sống lâu hơn -> rơi được xa hơn, nhìn rõ là chảy xuống
                // Kéo dài hạt theo hướng bay (xuống) -> thành vệt lửa chảy xuống
                var pr = p.GetComponent<ParticleSystemRenderer>();
                if (pr != null && pr.renderMode == ParticleSystemRenderMode.Billboard)
                {
                    pr.renderMode = ParticleSystemRenderMode.Stretch;
                    pr.lengthScale = 1.4f;
                    pr.velocityScale = 0.25f;
                }
                main.startColor = Hue(main.startColor.color);
                var col = p.colorOverLifetime;
                if (col.enabled && col.color.gradient != null)
                {
                    var g = col.color.gradient;
                    var keys = g.colorKeys;
                    for (int k = 0; k < keys.Length; k++) keys[k].color = Hue(keys[k].color);
                    g.SetKeys(keys, g.alphaKeys);
                    col.color = g;
                }
                // Lửa chính bay lên nhờ vận tốc Y dương -> đổi dấu cho bay xuống
                var v = p.velocityOverLifetime;
                if (v.enabled) v.y = new ParticleSystem.MinMaxCurve(-v.y.constantMax * ghostFlameSpeed, -v.y.constantMin * ghostFlameSpeed);
                // Hình phun đang chĩa lên (xoay -90 quanh X) -> chĩa xuống (+90)
                var sh = p.shape;
                if (Mathf.Abs(sh.rotation.x + 90f) < 1f) sh.rotation = new Vector3(90f, sh.rotation.y, sh.rotation.z);
                sh.radius *= (sh.shapeType == ParticleSystemShapeType.Circle ? 0.6f : 1f) * ghostFlameSize;   // gom lại dưới hông (vòng gốc rộng quanh chân)
            }
            return fx;
        }
        return MakeGhostSmoke();   // không có prefab thì dùng khói tạo bằng code
    }

    static ParticleSystem.MinMaxCurve Scale(ParticleSystem.MinMaxCurve c, float k) =>
        c.mode == ParticleSystemCurveMode.Constant ? new ParticleSystem.MinMaxCurve(c.constant * k)
                                                   : new ParticleSystem.MinMaxCurve(c.constantMin * k, c.constantMax * k);

    // Đổi tông màu sang ghostFlameHue, giữ độ đậm + độ sáng (lửa cam -> lửa xanh)
    Color Hue(Color c)
    {
        Color.RGBToHSV(c, out _, out float s, out float v);
        var o = Color.HSVToRGB(ghostFlameHue, s, v);
        o.a = c.a;
        return o;
    }

    // Dự phòng: khói ma xanh nhạt tạo bằng code
    GameObject MakeGhostSmoke()
    {
        var go = new GameObject("GhostFlame");
        go.transform.SetParent(transform, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);   // chậm, lững lờ
        main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);   // mỗi cụm khói xoay một kiểu
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.88f, 1f, 0.45f), new Color(0.5f, 0.65f, 0.9f, 0.35f));
        main.gravityModifier = -0.05f;   // hơi bốc lên sau khi tỏa xuống
        main.simulationSpace = ParticleSystemSimulationSpace.World;   // bay đi thì khói đọng lại phía sau
        main.maxParticles = 150;
        var emission = ps.emission;
        emission.rateOverTime = 28f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 28f;
        shape.radius = 0.2f;
        shape.rotation = new Vector3(90f, 0f, 0f);   // chĩa xuống
        var rot = ps.rotationOverLifetime;   // khói xoáy chầm chậm
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.8f, 0.8f);
        var noise = ps.noise;                // uốn lượn nhẹ
        noise.enabled = true;
        noise.strength = 0.25f;
        noise.frequency = 0.6f;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));   // nở to dần
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.85f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.45f, 0.6f, 0.9f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        mat.SetFloat("_Surface", 1f);   // trong suốt
        mat.SetFloat("_Blend", 0f);
        mat.renderQueue = 3000;
        // Ảnh chấm tròn mờ dần ra mép (không có ảnh thì mỗi hạt là 1 ô vuông)
        var tex = SoftDotTexture();
        mat.mainTexture = tex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        renderer.sharedMaterial = mat;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;   // cụm khói tròn luôn quay mặt về camera
        ps.Play();
        return go;
    }

    static Texture2D softDot;

    // Ảnh 64x64 tạo bằng code: tròn, sáng ở giữa, mờ dần ra mép
    public static Texture2D SoftDotTexture()
    {
        if (softDot != null) return softDot;
        const int n = 64;
        softDot = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (3f - 2f * a);   // mép mềm
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        softDot.SetPixels32(px);
        softDot.Apply();
        return softDot;
    }

    static Material MakeGhostMaterial()
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var m = new Material(shader) { name = "GhostLook" };
        var col = new Color(0.55f, 0.85f, 1f, 0.35f);
        m.color = col;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
        // Bật chế độ trong suốt của URP Unlit
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return m;
    }

    // ===================== CHỮ TRÊN MÀN HÌNH (tạm, OnGUI) =====================

    void OnGUI()
    {
        if (!IsSpawned || !IsOwner || combat == null) return;
        float s = Screen.height / 1080f;
        var big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(40 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        var small = new GUIStyle(big) { fontSize = Mathf.RoundToInt(26 * s) };

        if (LifeState == Life.Downed)
        {
            big.normal.textColor = new Color(0.9f, 0.25f, 0.2f);
            small.normal.textColor = Color.white;
            bool beingRevived = Time.time - lastRevivePing < 0.35f;
            GUI.Label(new Rect(0, Screen.height * 0.3f, Screen.width, 60 * s), "NGÃ XUỐNG", big);
            GUI.Label(new Rect(0, Screen.height * 0.3f + 60 * s, Screen.width, 40 * s),
                beingRevived ? "Đồng đội đang cứu..." : "Chờ đồng đội cứu  ·  " + Mathf.CeilToInt(Mathf.Max(0f, downTimer)) + "s", small);
        }
        else if (LifeState == Life.Ghost)
        {
            small.normal.textColor = new Color(0.6f, 0.9f, 1f);
            Vector3 d = combat.SpawnPosition - transform.position; d.y = 0f;
            GUI.Label(new Rect(0, Screen.height * 0.12f, Screen.width, 40 * s),
                "MA  ·  bay về tượng Phật để hồi sinh  ·  còn " + Mathf.RoundToInt(d.magnitude) + "m", small);
            GUI.Label(new Rect(0, Screen.height * 0.12f + 36 * s, Screen.width, 40 * s),
                GameInput.UsingGamepad ? "A bay lên  ·  B bay xuống" : "Space bay lên  ·  Shift bay xuống", small);
            if (nearRevivePoint)
            {
                var prompt = new GUIStyle(small) { fontSize = Mathf.RoundToInt(32 * s) };
                prompt.normal.textColor = new Color(1f, 0.95f, 0.85f);
                GUI.Label(new Rect(0, Screen.height * 0.64f, Screen.width, 50 * s), "[" + GameInput.InteractLabel + "]  HỒI SINH", prompt);
            }
        }

        // Chữ cứu đồng đội + thanh tiến độ
        if (promptTarget != null && LifeState == Life.Alive)
        {
            small.normal.textColor = new Color(1f, 0.95f, 0.85f);
            GUI.Label(new Rect(0, Screen.height * 0.64f, Screen.width, 40 * s), "[GIỮ " + GameInput.InteractLabel + "]  CỨU ĐỒNG ĐỘI", small);
            if (reviveTarget != null)
            {
                float w = 300 * s, h = 10 * s, x = Screen.width * 0.5f - w * 0.5f, y = Screen.height * 0.64f + 44 * s;
                var old = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
                GUI.color = new Color(0.4f, 1f, 0.5f); GUI.DrawTexture(new Rect(x, y, w * Mathf.Clamp01(reviveProgress / reviveTime), h), Texture2D.whiteTexture);
                GUI.color = old;
            }
        }
    }
}
