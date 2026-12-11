using UnityEngine;

/// <summary>
/// Gắn lên Player. Lo việc DÙNG item đang chọn trên thanh nhanh (nút Y / Z) và các động tác item:
/// uống, ném, nhặt. Động tác chạy trên layer "ItemUse" của Animator (chỉ thân trên, theo UpperBody.mask),
/// nên chân vẫn đứng yên / chạy như bình thường.
///
/// Item uống (bình máu...): bấm là dùng.
/// Item ném (đồng xu, bom khói): GIỮ nút để ngắm (hiện đường parabol + vòng chỗ rơi), THẢ nút để ném.
///
/// Đang dùng item thì không chém / đỡ được; né (Shift / B) hủy động tác (chưa tới lúc hiệu ứng thì không mất item).
/// Bị đánh trúng cũng hủy. Đang ngắm mà đổi item cũng hủy.
/// </summary>
[RequireComponent(typeof(Inventory))]
public class ItemUser : MonoBehaviour
{
    // Phím bấm của nhân vật này (chỉ người chơi máy mình nhận phím, xem PlayerControls.cs)
    PlayerControls controls;
    PlayerControls Controls => controls ?? (controls = PlayerIdentity.ControlsOf(this));

    enum Kind { None, Drink, Aim, Throw, PickUp }

    [Header("Uống (clip Drinking đã cắt còn ~3.8s, state chạy nhanh x1.5)")]
    [Tooltip("Giây thứ mấy (kể từ lúc bấm) thì bình thuốc có tác dụng")]
    public float drinkEffectTime = 1.0f;
    public float drinkDuration = 2.5f;

    [Header("Ném (clip Throw đã cắt còn ~1.4s)")]
    [Tooltip("Giây thứ mấy của clip thì tay buông đồ ra")]
    public float throwReleaseTime = 0.6f;
    public float throwDuration = 1.4f;
    [Tooltip("Thả nút xong, clip ném bắt đầu từ giây thứ mấy (bỏ đoạn lấy đà đầu cho đỡ trễ)")]
    public float throwAnimStart = 0.25f;
    public float throwSpeed = 16f;
    [Tooltip("Ném chếch lên trên so với hướng camera (0 = thẳng, 0.25 = cong vừa). Ngẩng / cúi camera để ném xa / gần.")]
    public float throwUpward = 0.25f;
    [Tooltip("Điểm vật bắt đầu bay: cao bao nhiêu so với chân (m), và nhích ra trước mặt bao xa (m)")]
    public float aimHeight = 1.7f;
    public float aimForward = 0.5f;

    [Header("Nhặt")]
    public float pickupDuration = 0.8f;

    [Header("Ẩn đồ khi uống")]
    [Tooltip("Tên object kiếm trong nhân vật. Kiếm bị ẩn trong lúc uống, uống xong hiện lại.")]
    public string swordObjectName = "Sword";

    const string LayerName = "ItemUse";
    const float FadeIn = 0.1f, FadeOut = 0.2f;

    Inventory inventory;
    PlayerCombat combat;
    PlayerMovement movement;
    PlayerInteractor interactor;
    Animator animator;
    Health health;
    Posture posture;
    ThrowAim aimVisual;
    Renderer sword;
    int layer = -1;

    Kind kind = Kind.None;
    float timer;
    bool effectDone;
    ItemData current;

    // Kết quả ngắm: lúc thả nút thì chốt lại, ném đúng như đã ngắm
    Vector3 throwOrigin, throwVelocity;
    readonly Vector3[] aimPoints = new Vector3[ThrowAim.MaxPoints];

    public bool IsUsing => kind != Kind.None;
    /// <summary>Đang giữ nút để ngắm ném (camera dịch sang vai phải, xem ThirdPersonCamera).</summary>
    public bool IsAiming => kind == Kind.Aim;

    void Awake()
    {
        inventory = GetComponent<Inventory>();
        combat = GetComponent<PlayerCombat>();
        movement = GetComponent<PlayerMovement>();
        interactor = GetComponent<PlayerInteractor>();
        health = GetComponent<Health>();
        posture = GetComponent<Posture>();
        animator = GetComponentInChildren<Animator>();
        if (animator != null) layer = animator.GetLayerIndex(LayerName);
        foreach (var r in GetComponentsInChildren<Renderer>(true))
            if (r.name == swordObjectName) { sword = r; break; }

        var aimGo = new GameObject("ThrowAim");   // đường ngắm (không làm con của Player để không bị xoay theo người)
        aimVisual = aimGo.AddComponent<ThrowAim>();
    }

    void OnDisable()
    {
        SetSwordVisible(true);   // tắt giữa chừng thì trả kiếm lại
        HideHeld();
        if (aimVisual != null) aimVisual.Hide();
    }

    void OnDestroy()
    {
        if (aimVisual != null) Destroy(aimVisual.gameObject);
    }

    void SetSwordVisible(bool visible) { if (sword != null) sword.enabled = visible; }

    // ----- Chơi chung: máy khác nhìn thấy tay của nhân vật này -----

    /// <summary>Đang cất kiếm (uống bình)?</summary>
    public bool SwordHidden => sword != null && !sword.enabled;
    /// <summary>Item đang hiện trên tay (null = không cầm gì).</summary>
    public ItemData HeldItem => heldItem;

    /// <summary>Con rối (ItemUser bị tắt nhưng vẫn gọi được): cầm / cất đồ giống chủ nhân vật.</summary>
    public void SetRemoteHands(ItemData item, bool hideSword)
    {
        SetSwordVisible(!hideSword);
        if (item == heldItem) return;
        if (item == null) HideHeld(); else ShowHeld(item);
    }

    // ----- Item cầm trên tay (bình thuốc khi uống) -----
    GameObject heldObject;
    ItemData heldItem;
    Transform heldHand;

    void ShowHeld(ItemData item)
    {
        HideHeld();
        if (!item.showInHand || item.worldPrefab == null || animator == null) return;
        var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        if (hand == null) return;
        // Object trung gian gắn vào xương bàn tay: vị trí / góc xoay / kích thước chỉnh trong ItemData.
        // (Model giữ nguyên hệ số tỉ lệ sẵn có của nó, nên chỉ đặt kích thước ở object trung gian.)
        heldObject = new GameObject("Held_" + item.Id);
        heldObject.transform.SetParent(hand, false);
        heldItem = item;
        heldHand = hand;
        ApplyHeldTransform();
        Instantiate(item.worldPrefab, heldObject.transform);
    }

    // Đặt lại vị trí / xoay / kích thước từ ItemData. Gọi mỗi frame lúc đang cầm,
    // nên chỉnh thông số item trong Inspector khi đang test là thấy ngay.
    void ApplyHeldTransform()
    {
        if (heldObject == null || heldItem == null) return;
        var t = heldObject.transform;
        t.localPosition = heldItem.heldPosition;
        t.localRotation = Quaternion.Euler(heldItem.heldEuler);
        t.localScale = Vector3.one * (heldItem.heldScale / Mathf.Max(0.0001f, heldHand.lossyScale.x));
    }

    void LateUpdate() => ApplyHeldTransform();

    void HideHeld()
    {
        if (heldObject != null) Destroy(heldObject);
        heldObject = null;
        heldItem = null;
    }

    void Update()
    {
        if (GameManager.IsPaused)
        {
            if (kind == Kind.Aim) Cancel();   // mở menu / túi đồ giữa lúc ngắm -> hủy
            return;
        }

        // Đổi ô trên thanh nhanh: lăn chuột / [ ] / giữ RB + D-pad (phím số 1-5 để dành cho skill)
        inventory.CycleQuick(Controls.QuickCycle);

        if (IsUsing) { Tick(); return; }
        if (Controls.UseItemPressed) TryUse();
    }

    // ===================== DÙNG =====================

    void TryUse()
    {
        var item = inventory.SelectedItem;
        if (item == null || !item.IsUsable) return;
        if (!CanAct()) return;
        string why = ItemReason(item);
        if (why != null) { ItemHUD.Toast(why); return; }
        Begin(item);
    }

    /// <summary>
    /// Dùng item ngay từ túi đồ (InventoryScreen gọi, lúc đang Pause). Trả về null nếu bắt đầu dùng được
    /// (túi sẽ đóng lại), hoặc lý do không dùng được (để túi hiện lên cho người chơi).
    /// Item ném: phải đang nằm trên thanh nhanh (cần chọn ô đó để ngắm); vào game giữ nút để ngắm, thả để ném.
    /// </summary>
    public string UseFromBag(ItemData item)
    {
        if (item == null || !item.IsUsable) return "Item này không dùng được";
        if (IsUsing || !CanAct()) return "Chưa dùng được lúc này";
        string why = ItemReason(item);
        if (why != null) return why;

        if (item.IsThrown)
        {
            int slot = -1;
            for (int i = 0; i < Inventory.QuickSlots; i++) if (inventory.Quick[i] == item) { slot = i; break; }
            if (slot < 0) return "Item ném phải đặt lên thanh nhanh trước (Enter / A)";
            inventory.SelectQuick(slot);   // ngắm ném chỉ chạy khi item đang là ô được chọn
        }
        Begin(item);
        return null;
    }

    // Đang tự do, đứng trên đất, không bận tương tác
    bool CanAct()
    {
        if (combat.State != PlayerCombat.CombatState.Free || !movement.IsGrounded || combat.IsGhost) return false;   // ma không dùng item
        return interactor == null || !interactor.Busy;
    }

    // Lý do không nên dùng item (hết, hoặc phí). null = dùng được.
    string ItemReason(ItemData item)
    {
        if (inventory.Count(item) <= 0) return "Hết " + item.displayName;
        // Không phí item khi không cần
        if (item.effect == ItemEffect.Heal && health != null && health.Ratio >= 0.999f) return "Máu đã đầy";
        if (item.effect == ItemEffect.RestorePosture && posture != null && posture.Ratio >= 0.999f) return "Thế đứng đã đầy";
        if (item.effect == ItemEffect.RestoreMana && Mana != null && Mana.Ratio >= 0.999f) return "Mana đã đầy";
        return null;
    }

    // Bắt đầu dùng item (đã kiểm tra xong)
    void Begin(ItemData item)
    {
        current = item;
        effectDone = false;
        timer = 0f;
        if (item.IsThrown)
        {
            kind = Kind.Aim;   // giữ để ngắm, thả để ném (xem TickAim)
            ItemHUD.Toast("Giữ để ngắm  ·  thả [" + GameInput.UseItemLabel + "] để ném  ·  né để hủy");
        }
        else
        {
            kind = Kind.Drink;
            SetSwordVisible(false);   // uống thì cất kiếm đi cho khỏi xuyên vào bình
            ShowHeld(item);           // bình hiện trên tay phải
            Play("ItemDrink", 0f);
        }
    }

    /// <summary>Làm động tác nhặt đồ (ItemPickup gọi). Đang uống / ném thì bỏ qua động tác.</summary>
    public void PlayPickup()
    {
        if (IsUsing) return;
        kind = Kind.PickUp;
        timer = 0f;
        effectDone = true;   // nhặt: ItemPickup tự bỏ item vào túi, ở đây chỉ phát động tác
        current = null;
        Play("ItemPickUp", 0f);
    }

    void Tick()
    {
        // Bị đánh, né, ngã... (không còn ở trạng thái tự do) -> hủy
        if (combat.State != PlayerCombat.CombatState.Free) { Cancel(); return; }

        if (kind == Kind.Aim) { TickAim(); return; }

        timer += Time.deltaTime;
        float effectTime, duration;
        switch (kind)
        {
            case Kind.Drink: effectTime = drinkEffectTime; duration = drinkDuration; break;
            case Kind.Throw: effectTime = throwReleaseTime - throwAnimStart; duration = throwDuration - throwAnimStart; break;
            default: effectTime = 0f; duration = pickupDuration; break;
        }

        if (!effectDone && timer >= effectTime) { effectDone = true; ApplyEffect(); }
        if (timer >= duration) End();
    }

    /// <summary>Hủy động tác / ngắm đang làm. Chưa tới lúc hiệu ứng thì không mất item.</summary>
    public void Cancel() { if (IsUsing) End(); }

    void End()
    {
        kind = Kind.None;
        current = null;
        SetSwordVisible(true);
        HideHeld();
        if (aimVisual != null) aimVisual.Hide();
        if (animator != null && layer >= 0) animator.CrossFadeInFixedTime("Empty", FadeOut, layer);
    }

    void Play(string state, float startSeconds)
    {
        if (animator != null && layer >= 0) animator.CrossFadeInFixedTime(state, FadeIn, layer, startSeconds);
    }

    // ===================== NGẮM & NÉM =====================

    void TickAim()
    {
        // Đổi item / hết item / lỡ rơi xuống khỏi đất -> hủy
        if (inventory.SelectedItem != current || inventory.Count(current) <= 0 || !movement.IsGrounded) { Cancel(); return; }

        FaceCamera(false);
        ComputeAim(out throwOrigin, out throwVelocity);

        bool hasHit;
        Vector3 hit, normal;
        int n = ThrowAim.Simulate(throwOrigin, throwVelocity, transform, aimPoints, out hasHit, out hit, out normal);
        float markerRadius = current.effect == ItemEffect.SmokeBomb ? Mathf.Max(0.5f, current.radius) : 0.4f;
        aimVisual.Show(aimPoints, n, hasHit, hit, normal, markerRadius);

        // Thả nút -> ném đúng như đang ngắm
        if (!Controls.UseItemHeld)
        {
            aimVisual.Hide();
            FaceCamera(true);
            kind = Kind.Throw;
            timer = 0f;
            effectDone = false;
            Play("ItemThrow", throwAnimStart);
        }
    }

    // Hướng ném theo camera (ngẩng camera lên thì ném xa hơn). Điểm bắt đầu ở tầm tay giơ cao, hơi ra trước mặt.
    void ComputeAim(out Vector3 origin, out Vector3 velocity)
    {
        Vector3 camForward = Camera.main != null ? Camera.main.transform.forward : transform.forward;
        Vector3 flat = new Vector3(camForward.x, 0f, camForward.z);
        flat = flat.sqrMagnitude > 0.001f ? flat.normalized : transform.forward;
        origin = transform.position + Vector3.up * aimHeight + flat * aimForward;
        velocity = (camForward + Vector3.up * throwUpward).normalized * throwSpeed;
    }

    // Đứng yên thì xoay người về hướng camera (snap = xoay ngay; không thì xoay mượt). Đang chạy thì giữ hướng chạy.
    void FaceCamera(bool snap)
    {
        if (Camera.main == null || Controls.Move.sqrMagnitude > 0.01f) return;
        Vector3 f = Camera.main.transform.forward; f.y = 0f;
        if (f.sqrMagnitude < 0.01f) return;
        Quaternion target = Quaternion.LookRotation(f);
        transform.rotation = snap ? target : Quaternion.Slerp(transform.rotation, target, 12f * Time.deltaTime);
    }

    // ===================== HIỆU ỨNG =====================

    Mana manaComp;
    Mana Mana => manaComp != null ? manaComp : (manaComp = GetComponent<Mana>());

    void ApplyEffect()
    {
        if (current == null) return;
        if (!inventory.Remove(current, 1)) return;   // hết item (bị mất lúc đang làm động tác) thì thôi

        switch (current.effect)
        {
            case ItemEffect.Heal:
                if (health != null) health.Heal(current.amount);
                ItemHUD.Toast("Hồi máu");
                break;
            case ItemEffect.RestorePosture:
                if (posture != null) posture.Restore(current.amount);
                ItemHUD.Toast("Hồi thế đứng");
                break;
            case ItemEffect.RestoreMana:
                if (Mana != null) Mana.Restore(current.amount);
                ItemHUD.Toast("Hồi mana");
                break;
            case ItemEffect.ThrowDistract:
            case ItemEffect.SmokeBomb:
                // Bay từ đúng điểm + vận tốc đã chốt lúc thả nút (để rơi trúng chỗ đã ngắm)
                var net = GetComponent<NetworkPlayer>();
                ThrownItem.Spawn(current, throwOrigin, throwVelocity, GetComponent<Collider>(), net);
                if (net != null) net.SendThrow(current, throwOrigin, throwVelocity);   // máy khác thấy vật bay
                break;
        }
    }
}
