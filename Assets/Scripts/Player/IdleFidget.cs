using UnityEngine;

/// <summary>
/// Đứng yên lâu thì "cựa quậy": idle thường (Idle_Calm trong Locomotion) đứng nhìn thẳng, cứ đứng yên đủ
/// <see cref="interval"/> giây thì phát clip idle gốc (quay nhìn quanh) MỘT lần rồi về đứng yên.
/// Clip phát ở layer riêng "IdleFidget" (layer trên cùng của Player.controller, không mask, weight mặc định 0):
/// script này nâng weight lên khi phát, hạ về 0 khi xong / khi người chơi làm gì đó.
/// Không đổi state của base layer -> các chỗ code kiểm tra IsName("Locomotion") không bị ảnh hưởng.
/// Nhân vật của người khác (con rối) tắt script này: NetworkAnimator chép state + weight của layer từ máy chủ nhân.
/// </summary>
public class IdleFidget : MonoBehaviour
{
    [Tooltip("Đứng yên bao nhiêu giây thì cựa quậy một lần")]
    public float interval = 10f;
    [Tooltip("Tên layer trong Animator Controller")]
    public string layerName = "IdleFidget";
    [Tooltip("Tên state phát clip cựa quậy trong layer đó")]
    public string stateName = "Fidget";
    [Tooltip("Thời gian hòa vào / hòa ra (giây)")]
    public float fadeIn = 0.4f, fadeOut = 0.4f;
    [Tooltip("Bị ngắt (đi, chém, đỡ...) thì tắt nhanh trong bấy nhiêu giây")]
    public float interruptFade = 0.12f;

    Animator anim;
    PlayerCombat combat;
    PlayerMovement movement;
    ItemUser items;
    int layer = -1;
    float idleTimer;   // đã đứng yên bao lâu
    bool playing;
    float weight;

    void Awake()
    {
        anim = GetComponent<Animator>();
        combat = GetComponent<PlayerCombat>();
        movement = GetComponent<PlayerMovement>();
        items = GetComponent<ItemUser>();
        if (anim != null) layer = anim.GetLayerIndex(layerName);
        if (layer < 0) Debug.LogWarning("[IdleFidget] Không có layer \"" + layerName + "\" trong Animator Controller");
    }

    void OnDisable()
    {
        // Tắt script (vd thành con rối) thì trả weight về 0 để không kẹt ở dáng cựa quậy
        playing = false; weight = 0f; idleTimer = 0f;
        if (anim != null && layer >= 0) anim.SetLayerWeight(layer, 0f);
    }

    // Đang đứng yên thật sự, không làm gì khác
    bool CanIdle()
    {
        if (combat != null && (combat.State != PlayerCombat.CombatState.Free || combat.IsDead)) return false;
        if (movement != null && (movement.IsCrouching || movement.IsStrafing)) return false;
        if (items != null && items.IsUsing) return false;
        if (anim.GetFloat("Speed") > 0.05f) return false;
        if (anim.IsInTransition(0)) return false;
        return anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion");
    }

    void Update()
    {
        if (anim == null || layer < 0) return;
        float dt = Time.deltaTime;
        bool ok = CanIdle();

        if (!playing)
        {
            idleTimer = ok ? idleTimer + dt : 0f;
            if (idleTimer >= interval)
            {
                anim.Play(stateName, layer, 0f);
                playing = true;
                idleTimer = 0f;
            }
        }
        else
        {
            var info = anim.GetCurrentAnimatorStateInfo(layer);
            // Sắp hết clip (chừa thời gian hòa ra) hoặc bị ngắt -> thôi
            bool nearEnd = info.IsName(stateName) && info.normalizedTime >= 1f - fadeOut / Mathf.Max(0.1f, info.length);
            if (!ok || nearEnd) playing = false;
        }

        float target = playing ? 1f : 0f;
        float fade = playing ? fadeIn : (ok ? fadeOut : interruptFade);
        weight = Mathf.MoveTowards(weight, target, dt / Mathf.Max(0.01f, fade));
        anim.SetLayerWeight(layer, weight);
    }
}
