using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// (partial) QUÁI KHI CHƠI QUA MẠNG.
///
/// Quái chỉ "suy nghĩ" trên máy Host (AI, NavMesh, ra đòn). Host chụp trạng thái mỗi con (EnemySnapshot)
/// rồi WorldSync gửi cho các máy khách ~20 lần / giây.
/// Trên máy khách, quái là CON RỐI (IsPuppet): không chạy AI, chỉ trượt mượt tới vị trí Host gửi,
/// phát đúng animation Host đang phát, hiện đúng máu / posture / dấu ? !.
///
/// Mỗi con quái đặt sẵn trong scene có một số thứ tự (SceneIndex) giống nhau trên mọi máy
/// (vì mọi máy load cùng một scene), nhờ vậy ảnh chụp số 3 của Host = con quái số 3 của khách.
/// </summary>
public partial class TrainingDummy
{
    /// <summary>Máy khách: con quái này chỉ đi theo trạng thái Host gửi tới.</summary>
    public bool IsPuppet { get; private set; }

    [Header("Mạng (máy khách)")]
    [Tooltip("Độ mượt khi trượt tới vị trí Host gửi (lớn = bám sát hơn nhưng dễ giật)")]
    public float netSmoothing = 12f;

    Vector3 netPosition;
    float netYaw;
    bool hasNetState;
    float netMoveTime;        // con rối: đòn hiện tại đã vung được bao lâu (giây) -> bật vũ khí đúng nhịp chém
    bool netHitChecked;       // Host báo: đòn đang vung đã bị hủy (khựng / choáng) -> không chém nữa
    float predictUntil;       // con rối vừa tự khựng (bị khách parry): tạm bỏ qua trạng thái Host gửi tới lúc này

    /// <summary>
    /// Danh sách quái ĐẶT SẴN trong scene, xếp theo TÊN + VỊ TRÍ BAN ĐẦU -> mọi máy ra cùng một thứ tự
    /// (mọi máy load cùng một scene nên tên / chỗ đứng lúc đầu giống hệt nhau).
    /// KHÔNG dùng thứ tự trong Hierarchy: bản build không giữ thứ tự object gốc của scene (GetSiblingIndex = 0 hết)
    /// -> mỗi máy xếp một kiểu, chém quái này lại trúng quái khác.
    /// (Quái được gọi ra lúc chơi - isSummon - không nằm trong danh sách này.)
    /// </summary>
    public static List<TrainingDummy> SceneList()
    {
        var list = new List<TrainingDummy>();
        foreach (var e in FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include))
            if (!e.isSummon && e.gameObject.scene.IsValid()) list.Add(e);
        list.Sort((a, b) => string.CompareOrdinal(SortKey(a), SortKey(b)));
        return list;
    }

    // Khóa sắp xếp: đường dẫn tên (cha/con) + chỗ đứng ban đầu (homePosition, ghi ở Awake trước khi quái kịp đi đâu)
    static string SortKey(TrainingDummy e)
    {
        var path = new System.Text.StringBuilder();
        for (var p = e.transform; p != null; p = p.parent) path.Insert(0, "/" + p.name);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // Quái tắt sẵn trong scene chưa chạy Awake (homePosition = 0) -> chưa đi đâu, lấy vị trí hiện tại
        Vector3 h = e.homePosition == Vector3.zero ? e.transform.position : e.homePosition;
        return path + "|" + h.x.ToString("F2", inv) + "," + h.z.ToString("F2", inv) + "," + h.y.ToString("F2", inv);
    }

    /// <summary>Máy khách: biến con quái này thành con rối (tắt NavMesh, tắt tự tính máu / posture).</summary>
    public void BecomePuppet()
    {
        if (IsPuppet) return;
        IsPuppet = true;
        CancelInvoke();
        StopMoving();
        SetWeapons(false);
        if (agent != null) agent.enabled = false;           // NavMeshAgent sẽ tự kéo quái đi -> tắt
        // Máu / posture: lấy số của Host, không tự hồi / tự báo vỡ thế / chết trên máy khách
        var hp = GetComponent<Health>();
        if (hp != null) hp.enabled = false;
        if (PostureBar != null) PostureBar.enabled = false;
        netPosition = transform.position;
        netYaw = transform.eulerAngles.y;
    }

    // ===================== HOST: CHỤP TRẠNG THÁI =====================

    public EnemySnapshot WriteSnapshot(ushort index)
    {
        var s = new EnemySnapshot
        {
            index = index,
            position = transform.position,
            yaw = transform.eulerAngles.y,
            state = (byte)state,
            suspicion = (byte)Mathf.RoundToInt(Mathf.Clamp01(Suspicion) * 255f),
        };
        if (gameObject.activeSelf) s.flags |= EnemySnapshot.Active;
        if (IsAsleep) s.flags |= EnemySnapshot.Asleep;
        if (aggro) s.flags |= EnemySnapshot.Aggro;
        if (hitChecked) s.flags |= EnemySnapshot.HitChecked;
        var phases = GetComponent<BossPhases>();
        if (phases != null && phases.Phase == 2) s.flags |= EnemySnapshot.Phase2;

        // Đòn đang vung (số thứ tự trong 'attacks') + đã vung bao lâu: khách tự bật vũ khí đúng nhịp
        s.move = 255;
        if (state == DummyState.Attacking && current != null)
        {
            int m = System.Array.IndexOf(attacks, current);
            if (m >= 0 && m < 255) s.move = (byte)m;
        }
        s.moveTime = timer;

        var hp = GetComponent<Health>();
        s.health = hp != null ? hp.Current : 0f;
        s.posture = PostureBar != null ? PostureBar.Current : 0f;

        if (animator != null && animator.enabled && gameObject.activeInHierarchy)
        {
            // Đang hòa sang animation mới thì gửi animation ĐÍCH (cái sắp phát)
            bool blending = animator.IsInTransition(0);
            var info = blending ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
            s.animHash = info.fullPathHash;
            s.animTime = info.normalizedTime;
        }
        return s;
    }

    // ===================== KHÁCH: ÁP DỤNG TRẠNG THÁI =====================

    public void ApplySnapshot(in EnemySnapshot s)
    {
        bool active = (s.flags & EnemySnapshot.Active) != 0;
        if (gameObject.activeSelf != active)
        {
            gameObject.SetActive(active);
            if (active) { transform.position = s.position; transform.rotation = Quaternion.Euler(0f, s.yaw, 0f); }
        }
        if (!active) return;

        netPosition = s.position;
        netYaw = s.yaw;
        if (!hasNetState) { transform.position = s.position; transform.rotation = Quaternion.Euler(0f, s.yaw, 0f); }
        hasNetState = true;

        var hp = GetComponent<Health>();
        if (hp != null) hp.Current = s.health;
        if (PostureBar != null) PostureBar.Current = s.posture;

        // Boss: giai đoạn mấy (đổi skin cho khớp)
        var phases = GetComponent<BossPhases>();
        if (phases != null) phases.ApplyNetPhase((s.flags & EnemySnapshot.Phase2) != 0 ? 2 : 1);

        // Vừa tự đổi trạng thái trước (bị mình parry -> khựng, mình tóm để ám sát -> đứng yên): Host có thể chưa kịp biết
        // (gói này gửi trước đó) -> tạm bỏ qua trạng thái / động tác khác, đừng kéo về đòn đang vung
        if (Time.time < predictUntil && (DummyState)s.state != predictedState) return;

        // Đòn đang vung: đòn mới (hoặc phát lại cùng đòn) -> tắt vũ khí để cú sau trúng lại được
        var newMove = s.move < attacks.Length ? attacks[s.move] : null;
        bool newSwing = newMove != current || s.moveTime + 0.2f < netMoveTime;
        if (newSwing) { SetWeapons(false); current = newMove; netMoveTime = s.moveTime; }
        else if (Mathf.Abs(s.moveTime - netMoveTime) > 0.15f) netMoveTime = s.moveTime;   // lệch nhiều mới chỉnh, tránh giật
        netHitChecked = (s.flags & EnemySnapshot.HitChecked) != 0;

        // Trạng thái (cần cho: IsDead, kết liễu được không, LateUpdate giữ thân quái Generic lúc ra đòn)
        var newState = (DummyState)s.state;
        if (newState != state)
        {
            // Chết: tắt va chạm như Host (người chơi đi xuyên xác); sống lại: bật lại
            if (newState == DummyState.Dead || state == DummyState.Dead)
                foreach (var c in GetComponents<Collider>()) c.enabled = newState != DummyState.Dead;
            state = newState;
        }
        aggro = (s.flags & EnemySnapshot.Aggro) != 0;
        Suspicion = s.suspicion / 255f;

        bool asleep = (s.flags & EnemySnapshot.Asleep) != 0;
        if (asleep != IsAsleep) { IsAsleep = asleep; if (animator) animator.enabled = !asleep; }

        if (!asleep) ApplyAnimation(s.animHash, s.animTime);
    }

    // Phát đúng animation Host đang phát (đổi khi khác, hoặc khi Host vừa phát lại từ đầu cùng một đòn)
    void ApplyAnimation(int hash, float time)
    {
        if (hash == 0 || animator == null || !animator.enabled) return;
        bool blending = animator.IsInTransition(0);
        var info = blending ? animator.GetNextAnimatorStateInfo(0) : animator.GetCurrentAnimatorStateInfo(0);
        bool other = info.fullPathHash != hash;
        bool restarted = !other && time + 0.3f < info.normalizedTime;   // vd chuỗi đòn a1 -> a1
        if (other || restarted)
            animator.CrossFade(hash, 0.1f, 0, Mathf.Repeat(time, 1f));
    }

    /// <summary>
    /// Máy khách chém trúng con rối: báo Host tính đòn thật, còn máy mình "đoán trước" là TRÚNG
    /// (quái không biết đỡ / né) để hiện tia máu, khựng hình, trừ thanh máu ngay, không phải chờ mạng.
    /// Số máu / posture thật của Host gửi về sau sẽ ghi đè lên.
    /// </summary>
    HitResult PuppetTakeHit(HitInfo info)
    {
        if (state == DummyState.Dead || !gameObject.activeInHierarchy) return HitResult.Dodged;
        if (WorldSync.Instance != null) WorldSync.Instance.RequestHit(this, info);
        return HitResult.Hit;
    }

    // Mỗi frame trên máy khách: trượt mượt tới vị trí / hướng Host gửi + bật vũ khí đúng nhịp chém
    void PuppetUpdate()
    {
        if (!hasNetState) return;
        if ((netPosition - transform.position).sqrMagnitude > 25f) transform.position = netPosition;   // lệch > 5m: nhảy luôn
        float k = 1f - Mathf.Exp(-netSmoothing * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, netPosition, k);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, netYaw, 0f), k);
        PuppetWeapons();
    }

    /// <summary>
    /// Con rối tự bật / tắt vũ khí theo các cú chém của đòn đang vung, tính theo đồng hồ đòn (Host gửi, máy mình đếm tiếp).
    /// Vì động tác con rối cũng trễ y như vậy, nên vũ khí chạm người đúng lúc mắt khách THẤY kiếm chạm
    /// -> khách đỡ / parry theo đúng những gì mình nhìn thấy.
    /// </summary>
    void PuppetWeapons()
    {
        if (state != DummyState.Attacking || current == null || current.roar || !HasWeapons || netHitChecked)
        {
            if (weaponsActive) SetWeapons(false);
            return;
        }
        netMoveTime += HitFeedback.DeltaTime(transform);   // đang khựng hình thì đồng hồ đòn cũng dừng
        int window = WindowAt(current, netMoveTime);
        if (window != activeWindow)
        {
            if (activeWindow >= 0) SetWeapons(false);
            if (window >= 0) SetWeapons(true);
            activeWindow = window;
        }
    }

    // Khách parry con rối: khựng NGAY trên máy mình (không chờ mạng), Host cũng sẽ cho nó khựng thật
    void PredictStagger() => Predict(DummyState.Staggered, 0.4f);

    // Con rối tự đổi trạng thái trước (đoán trước kết quả Host sẽ làm), trong 'seconds' giây bỏ qua trạng thái khác Host gửi tới
    void Predict(DummyState s, float seconds)
    {
        SetWeapons(false);
        current = null;
        state = s;
        predictedState = s;
        predictUntil = Time.time + seconds;
        animator.CrossFadeInFixedTime("Stagger", 0.05f, 0, 0f);
    }
    DummyState predictedState;

    /// <summary>Danh sách mọi con quái đang bật (kể cả quái được gọi ra). WorldSync dùng để phát hiện quái mới được gọi ra.</summary>
    public static IReadOnlyList<TrainingDummy> AllActive => all;

    /// <summary>Đang bị người chơi tóm để ám sát.</summary>
    public bool IsGrabbed => state == DummyState.Grabbed;

    // Khách bắt đầu ám sát con rối: đứng khựng ngay trên máy mình + xin Host tóm thật (Host duyệt)
    void PuppetGrab(float duration)
    {
        Predict(DummyState.Grabbed, Mathf.Min(duration, 1f));
        if (WorldSync.Instance != null) WorldSync.Instance.RequestGrab(this, duration);
    }

    /// <summary>
    /// Bị kết liễu / ám sát tới lúc kiếm đâm vào (PlayerCombat gọi). Máy khách: xin Host duyệt (người khác có thể đã kết liễu trước).
    /// Host: kết liễu thật (boss chỉ mất một lượng máu, xem BossEnemy) rồi cho các khách khác thấy hiệu ứng.
    /// </summary>
    public void ReceiveDeathblow(Transform attacker)
    {
        if (IsPuppet) { if (WorldSync.Instance != null) WorldSync.Instance.RequestDeathblow(this); return; }
        Deathblow();
        if (WorldSync.Instance != null) WorldSync.Instance.OnDeathblow(this, attacker);
    }

    // Khách: con rối vừa đánh trúng nhân vật của mình, máy mình đã tự quyết kết quả -> báo Host
    void ReportHitOnLocalPlayer(HitResult result, Vector3 point)
    {
        if (WorldSync.Instance != null) WorldSync.Instance.ReportEnemyHitPlayer(this, result, point);
    }

    /// <summary>
    /// Host: khách báo "đòn của con quái này chạm tôi, kết quả là ...". Chỉ xử lý PHÍA QUÁI
    /// (máu / posture của khách thì máy khách đã tự trừ): bị parry -> quái mất posture + khựng.
    /// </summary>
    public void OnRemoteHitResult(PlayerCombat player, HitResult result)
    {
        if (IsDead || player == null) return;
        if (result != HitResult.Parried) return;
        var theirs = player.GetComponent<Posture>();
        if (PostureBar != null && theirs != null) PostureBar.TakePostureDamage(theirs.postureDamage * PostureRules.ParryMultiplier);
        if (parryStagger && state != DummyState.Stunned && state != DummyState.Dead) Stagger();
    }
}

/// <summary>Ảnh chụp trạng thái một con quái (Host gửi cho khách). Gọn để gửi nhanh qua mạng.</summary>
public struct EnemySnapshot : Unity.Netcode.INetworkSerializeByMemcpy
{
    public const byte Active = 1, Asleep = 2, Aggro = 4, HitChecked = 8, Phase2 = 16;

    public ushort index;      // số thứ tự trong TrainingDummy.SceneList()
    public byte flags;        // Active / Asleep / Aggro / HitChecked (đòn đang vung đã bị hủy)
    public byte move;         // đòn đang vung: số thứ tự trong 'attacks' (255 = không vung)
    public float moveTime;    // đòn đó đã vung được bao lâu (giây)
    public byte state;        // DummyState
    public byte suspicion;    // 0..255 = thanh nghi ngờ 0..1
    public Vector3 position;
    public float yaw;
    public int animHash;      // animation đang phát (fullPathHash, layer 0)
    public float animTime;    // đã phát tới đâu (normalizedTime)
    public float health;
    public float posture;
}
