using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Gắn trên prefab Player, cạnh NetworkObject / NetworkTransform / NetworkAnimator.
///
/// Mỗi người chơi có 1 nhân vật, và trên MỖI máy đều có bản sao của mọi nhân vật trong phòng:
///   - Nhân vật CỦA MÌNH (IsOwner): máy mình điều khiển như chơi một mình (đọc phím, di chuyển, chiến đấu, leo).
///     NetworkTransform + NetworkAnimator gửi vị trí + động tác cho các máy khác.
///   - Nhân vật CỦA NGƯỜI KHÁC: chỉ là "con rối" - nhận vị trí + động tác từ máy chủ nhân của nó.
///     Các script điều khiển bị tắt, nếu không chúng sẽ giành nhau đặt vị trí / animation với dữ liệu mạng.
///
/// Bước 1 chỉ đồng bộ đi lại / nhảy / ngồi / leo. Máu, posture, đánh nhau, item... là Bước 2-3.
/// </summary>
[RequireComponent(typeof(PlayerIdentity))]
public partial class NetworkPlayer : NetworkBehaviour
{
    // Thông tin lén lút: quái (chạy trên Host) cần biết người này gây tiếng động bao nhiêu (m) và có đang ngồi không.
    // Chủ nhân vật ghi, mọi máy đọc. NetworkVariable = biến tự gửi sang máy khác mỗi khi đổi giá trị.
    readonly NetworkVariable<float> noiseRadius =
        new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<bool> crouching =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    /// <summary>3 thanh của nhân vật (máu, posture, mana) gói chung để gửi một lần.</summary>
    public struct Bars : INetworkSerializeByMemcpy
    {
        public float health, maxHealth, posture, maxPosture, mana, maxMana;

        // Đổi đáng kể mới gửi (posture / mana hồi liên tục từng chút, gửi mỗi khung hình thì phí)
        public bool DiffersFrom(Bars o) =>
            Mathf.Abs(health - o.health) > 0.25f || Mathf.Abs(posture - o.posture) > 0.5f || Mathf.Abs(mana - o.mana) > 0.5f ||
            maxHealth != o.maxHealth || maxPosture != o.maxPosture || maxMana != o.maxMana ||
            (health <= 0f) != (o.health <= 0f) || (posture <= 0f) != (o.posture <= 0f);
    }

    // Để đồng đội thấy 3 thanh của nhau (góc trên phải màn hình - NetworkSession vẽ)
    readonly NetworkVariable<Bars> bars =
        new NetworkVariable<Bars>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);


    /// <summary>Những thứ NHÌN THẤY trên nhân vật mà Animator không gửi: vệt kiếm, lửa cường hóa, đồ cầm trên tay.</summary>
    public struct Visual : INetworkSerializeByMemcpy
    {
        public const byte Trail = 1, AttackAura = 2, DefenseAura = 4, SwordHidden = 8;
        public byte flags;
        public Color32 trailColor;
        public int heldItem;   // Animator.StringToHash(mã item), 0 = không cầm gì

        public bool Same(Visual o) =>
            flags == o.flags && heldItem == o.heldItem &&
            ((flags & Trail) == 0 || (trailColor.r == o.trailColor.r && trailColor.g == o.trailColor.g && trailColor.b == o.trailColor.b && trailColor.a == o.trailColor.a));
    }

    readonly NetworkVariable<Visual> visual =
        new NetworkVariable<Visual>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    Visual appliedVisual;
    bool visualApplied;
    SwordTrail trail;
    PlayerBuffs buffs;
    ItemUser itemUser;

    PlayerMovement movement;
    Health hp;
    Posture posture;
    Mana mana;
    PlayerCombat combat;

    /// <summary>
    /// Nhân vật này là của người chơi MÁY KHÁC (con rối trên máy mình) -> đòn quái chạm nó thì máy mình không tính,
    /// máy kia tự quyết. Nhân vật không lên mạng (F9 thử) thì không tính là của máy khác.
    /// </summary>
    public static bool IsRemote(Component c)
    {
        var np = c != null ? c.GetComponentInParent<NetworkPlayer>() : null;
        return np != null && np.IsSpawned && !np.IsOwner;
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (movement == null) movement = GetComponent<PlayerMovement>();
        if (hp == null) hp = GetComponent<Health>();
        if (posture == null) posture = GetComponent<Posture>();
        if (mana == null) mana = GetComponent<Mana>();
        if (combat == null) combat = GetComponent<PlayerCombat>();
        UpdateDeath();   // ngã chờ cứu / ma / cứu đồng đội (NetworkPlayer.Death.cs)
        UpdateRecovery();   // bản ghi tạm của khách (NetworkPlayer.Recovery.cs)

        if (IsOwner)
        {
            // Chỉ ghi khi đổi (tiếng động chỉ có vài mức: chạy / đi / đứng / 0)
            if (movement != null)
            {
                float n = movement.NoiseRadius;
                if (!Mathf.Approximately(noiseRadius.Value, n)) noiseRadius.Value = n;
                if (crouching.Value != movement.IsCrouching) crouching.Value = movement.IsCrouching;
            }
            var b = new Bars
            {
                health = hp != null ? hp.Current : 0f,          maxHealth = hp != null ? hp.maxHealth : 0f,
                posture = posture != null ? posture.Current : 0f, maxPosture = posture != null ? posture.maxPosture : 0f,
                mana = mana != null ? mana.Current : 0f,          maxMana = mana != null ? mana.maxMana : 0f,
            };
            if (b.DiffersFrom(bars.Value)) bars.Value = b;
            var v = ReadVisual();
            if (!v.Same(visual.Value)) visual.Value = v;
        }
        else
        {
            ApplyVisual(visual.Value);
            if (movement != null) movement.SetRemoteSense(noiseRadius.Value, crouching.Value);
            var b = bars.Value;
            if (hp != null) { hp.Current = b.health; hp.maxHealth = b.maxHealth; }
            if (posture != null) { posture.Current = b.posture; posture.maxPosture = b.maxPosture; }
            if (mana != null) { mana.Current = b.mana; mana.maxMana = b.maxMana; }
            // Hết máu = đã chết (quái thôi nhắm / đánh người này). Bước 3 sẽ có trạng thái chờ cứu / ma riêng.
            if (combat != null) combat.SetRemoteDead(b.maxHealth > 0f && b.health <= 0f);
        }
    }

    // Con rối: chỉnh xương thân trên (ngồi đi, nghiêng khi khóa mục tiêu) giống máy chủ nhân - PlayerMovement của nó bị tắt
    void LateUpdate()
    {
        if (IsSpawned && !IsOwner && movement != null) movement.ApplyBoneTweaks();
        UpdateGhostBody();   // ma: thu chân, lửa bám hông (NetworkPlayer.Death.cs)
    }

    // ===================== NHÌN THẤY: VỆT KIẾM, LỬA CƯỜNG HÓA, ĐỒ TRÊN TAY =====================

    void FindVisualParts()
    {
        if (trail == null) trail = GetComponent<SwordTrail>();
        if (buffs == null) buffs = GetComponent<PlayerBuffs>();
        if (itemUser == null) itemUser = GetComponent<ItemUser>();
    }

    // Chủ nhân vật: đọc trạng thái hiện tại
    Visual ReadVisual()
    {
        FindVisualParts();
        var v = new Visual();
        if (trail != null && trail.Emitting) { v.flags |= Visual.Trail; v.trailColor = trail.CurrentColor; }
        if (buffs != null && buffs.AttackAuraOn) v.flags |= Visual.AttackAura;
        if (buffs != null && buffs.DefenseAuraOn) v.flags |= Visual.DefenseAura;
        if (itemUser != null)
        {
            if (itemUser.SwordHidden) v.flags |= Visual.SwordHidden;
            if (itemUser.HeldItem != null) v.heldItem = Animator.StringToHash(itemUser.HeldItem.Id);
        }
        return v;
    }

    // Con rối: làm cho giống (chỉ khi có thay đổi)
    void ApplyVisual(Visual v)
    {
        if (visualApplied && v.Same(appliedVisual)) return;
        visualApplied = true;
        appliedVisual = v;
        FindVisualParts();
        if (trail != null)
        {
            if ((v.flags & Visual.Trail) != 0) trail.Begin(v.trailColor); else trail.End();
        }
        if (buffs != null) buffs.SetRemoteAuras((v.flags & Visual.AttackAura) != 0, (v.flags & Visual.DefenseAura) != 0);
        if (itemUser != null) itemUser.SetRemoteHands(ItemByHash(v.heldItem), (v.flags & Visual.SwordHidden) != 0);
    }

    static ItemData ItemByHash(int hash)
    {
        if (hash == 0) return null;
        foreach (var it in ItemDatabase.All) if (Animator.StringToHash(it.Id) == hash) return it;
        return null;
    }

    // ===================== HIỆU ỨNG SKILL, VẬT NÉM, KHÓI (tin một lần) =====================

    // Chủ nhân vật vung kiếm (SwordHitbox.BeginSwing) -> máy khác nghe tiếng vút gió ở kiếm của con rối
    void OnSwung() { if (IsSpawned) SwingRpc(); }

    [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
    void SwingRpc()
    {
        foreach (var sh in GetComponentsInChildren<SwordHitbox>(true))
            if (sh.playSwingSound) { sh.PlaySwingSound(); break; }
    }

    // Chủ nhân vật vừa sinh hiệu ứng đòn -> máy khác sinh y như vậy trên con rối
    void OnAttackEffect(int code, bool start) { if (IsSpawned && code >= 0) AttackFxRpc(code, start); }

    // Phép của nhân vật dùng trượng (SpellCaster): sạc / nổ / đường pha lê -> máy khác chỉ hiện hình, không tính sát thương
    void OnSpellFx(byte kind, int skill, Vector3 pos, Quaternion rot) { if (IsSpawned) SpellFxRpc(kind, skill, pos, rot); }

    [Rpc(SendTo.NotMe)]
    void SpellFxRpc(byte kind, int skill, Vector3 pos, Quaternion rot)   // int: cầu lửa gói độ sạc + thời gian bay vào đây
    {
        var sc = GetComponent<SpellCaster>();
        if (sc != null) sc.PlayRemoteFx(kind, skill, pos, rot);
    }

    [Rpc(SendTo.NotMe)]
    void AttackFxRpc(int code, bool start)
    {
        if (combat == null) combat = GetComponent<PlayerCombat>();
        if (combat != null) combat.PlayRemoteAttackEffect(code, start);
    }

    /// <summary>Chủ nhân vật vừa ném đồng xu / bom khói -> máy khác thấy vật bay (chỉ để nhìn).</summary>
    public void SendThrow(ItemData item, Vector3 origin, Vector3 velocity)
    {
        if (IsSpawned && IsOwner && item != null) ThrowRpc(item.Id, origin, velocity);
    }

    [Rpc(SendTo.NotMe)]
    void ThrowRpc(string itemId, Vector3 origin, Vector3 velocity)
    {
        var item = ItemDatabase.Get(itemId);
        if (item != null) ThrownItem.Spawn(item, origin, velocity, GetComponent<Collider>(), null, true);
    }

    /// <summary>Bom khói của chủ nhân vật vừa nổ -> mọi máy khác cũng có khói (trên Host: quái thật sự mất dấu).</summary>
    public void SendSmoke(Vector3 position, float radius, float seconds)
    {
        if (IsSpawned && IsOwner) SmokeRpc(position, radius, seconds);
    }

    [Rpc(SendTo.NotMe)]
    void SmokeRpc(Vector3 position, float radius, float seconds) => SmokeCloud.Create(position, radius, seconds);

    public override void OnNetworkSpawn()
    {
        gameObject.name = "Player_" + OwnerClientId + (IsOwner ? " (mình)" : "");
        Debug.Log("[Mạng] Nhân vật " + gameObject.name + " xuất hiện ở " + transform.position.ToString("F1"));

        if (IsOwner)
        {
            // Netcode tạo nhân vật Ở VỊ TRÍ GỐC CỦA PREFAB rồi mới đặt thẳng transform sang chỗ được duyệt.
            // CharacterController vẫn nhớ vị trí gốc -> lần Move đầu tiên (nếu chưa có bước vật lý nào xen giữa,
            // hay gặp trong Editor vì chạy nhiều khung hình / giây) kéo nhân vật về chỗ bắt đầu.
            // -> Dịch chuyển lại đúng cách (TeleportTo tắt / bật CharacterController) + nhận chỗ này làm điểm hồi sinh
            //    (PlayerCombat.Awake đã lỡ ghi vị trí gốc prefab làm điểm hồi sinh).
            var combat = GetComponent<PlayerCombat>();
            if (combat != null)
            {
                combat.TeleportTo(transform.position, transform.rotation);
                combat.SetSpawnPoint(transform.position, transform.rotation);
            }
            PlayerIdentity.SetLocal(GetComponent<PlayerIdentity>());   // camera, HUD, túi đồ bám theo con này
            // Máy khách: tiếng động bất chợt của mình (tiếp đất, đánh nhau, đồng xu...) phải tới quái trên Host
            if (!IsServer) Noise.OnNoise += ForwardNoise;
            var c = GetComponent<PlayerCombat>();
            if (c != null) c.AttackEffectSpawned += OnAttackEffect;   // hiệu ứng skill -> máy khác
            var sc = GetComponent<SpellCaster>(); if (sc != null) sc.FxEvent += OnSpellFx;   // hiệu ứng phép -> máy khác
            foreach (var sh in GetComponentsInChildren<SwordHitbox>(true)) sh.Swung += OnSwung;   // tiếng vung kiếm -> máy khác
            if (!IsServer) StartRecoveryOwner();   // khách: báo Host mã nhân vật, nhận lại bản ghi tạm nếu vào lại
            return;
        }
        MakePuppet();
    }

    public override void OnNetworkDespawn() => Unsubscribe();
    public override void OnDestroy() { Unsubscribe(); base.OnDestroy(); }

    void Unsubscribe()
    {
        Noise.OnNoise -= ForwardNoise;
        StopRecoveryOwner();
        var c = GetComponent<PlayerCombat>();
        if (c != null) c.AttackEffectSpawned -= OnAttackEffect;
        var sc = GetComponent<SpellCaster>(); if (sc != null) sc.FxEvent -= OnSpellFx;
        foreach (var sh in GetComponentsInChildren<SwordHitbox>(true)) sh.Swung -= OnSwung;
    }

    // Khách: có tiếng động trên máy mình -> báo Host phát lại y như vậy (quái chỉ "nghe" trên Host).
    // Host không chuyển tiếp gì (quái của Host nghe trực tiếp) nên không bị vòng lặp gửi qua gửi lại.
    void ForwardNoise(Vector3 position, float radius)
    {
        if (IsSpawned) NoiseRpc(position, radius);
    }

    [Rpc(SendTo.Server)]
    void NoiseRpc(Vector3 position, float radius) => Noise.Emit(position, radius);

    /// <summary>Biến nhân vật của người khác thành "con rối": tắt các script tự điều khiển.</summary>
    void MakePuppet()
    {
        DisableIfAny<PlayerMovement>();
        DisableIfAny<PlayerCombat>();
        DisableIfAny<Climbing>();
        DisableIfAny<LockOn>();
        DisableIfAny<PlayerInteractor>();
        DisableIfAny<ItemUser>();
        DisableIfAny<PlayerBuffs>();
        DisableIfAny<Mana>();
        DisableIfAny<IdleFidget>();   // dáng cựa quậy lấy từ máy chủ nhân (NetworkAnimator chép layer)
        // Footsteps GIỮ BẬT ở chế độ con rối: tự đoán bước chân / tiếp đất từ chuyển động thật (PlayerMovement đã tắt)
        var steps = GetComponent<Footsteps>(); if (steps != null) steps.remote = true;
        // SwordTrail GIỮ BẬT: nó chỉ vẽ vệt theo lưỡi kiếm, bật / tắt theo chủ nhân vật (ApplyVisual)
        // Máu lấy từ máy chủ nhân; tắt để máy mình không tự báo "chết" khi số máu về 0 (Bước 2c / 3 xử lý chết qua mạng)
        DisableIfAny<Health>();
        DisableIfAny<Posture>();   // tương tự: không tự hồi / tự báo vỡ thế trên máy mình

        // Vị trí do NetworkTransform đặt -> không để animation tự đẩy nhân vật đi (root motion)
        var anim = GetComponentInChildren<Animator>();
        if (anim != null) anim.applyRootMotion = false;
    }

    void DisableIfAny<T>() where T : Behaviour
    {
        var c = GetComponent<T>();
        if (c != null) c.enabled = false;
    }
}
