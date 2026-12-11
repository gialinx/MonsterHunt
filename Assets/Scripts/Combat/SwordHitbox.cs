using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vùng sát thương của thanh kiếm: một hình hộp dài chạy dọc lưỡi kiếm.
///
/// Cách dùng (do PlayerCombat gọi):
///   BeginSwing() khi bắt đầu một cú chém  -> bật hộp, xóa danh sách "đã trúng"
///   EndSwing()   khi cú chém kết thúc     -> tắt hộp, xóa danh sách
/// Trong lúc bật, mỗi frame kiểm tra hộp có chạm vào thứ gì chém được (IHittable) không.
/// Mỗi mục tiêu chỉ bị tính TRÚNG MỘT LẦN trong một cú chém (nhờ danh sách hitThisSwing).
/// </summary>
public class SwordHitbox : MonoBehaviour
{
    [Header("Vũ khí (kiếm, vuốt...)")]
    [Tooltip("Điểm ĐẦU của vùng sát thương (chuôi kiếm / bàn tay). Để trống thì tự tìm 'mixamorig:Sword_joint'.")]
    public Transform swordJoint;
    [Tooltip("Điểm CUỐI (mũi kiếm / đầu vuốt). Để trống thì tự tìm điểm xa nhất trên lưới 3D của vũ khí.")]
    public Transform bladeTip;
    [Tooltip("Lưới 3D của vũ khí, dùng để tự tìm mũi kiếm khi không gán Blade Tip. Để trống thì tìm object tên có chữ 'sword'.")]
    public SkinnedMeshRenderer swordRenderer;
    [Tooltip("Bề rộng hộp sát thương (m). Lưỡi kiếm thật ~0.1m; để rộng hơn cho dễ trúng.")]
    public float bladeWidth = 0.30f;
    [Tooltip("Độ dày hộp sát thương (m)")]
    public float bladeThickness = 0.25f;
    [Tooltip("Kéo dài hộp ra quá mũi kiếm thêm bao nhiêu (m) -> tăng tầm với")]
    public float extraLength = 0.2f;
    [Tooltip("Kéo dài hộp VÀO TRONG, từ điểm đầu ngược về phía thân (m). " +
             "Ví dụ vuốt quái: kéo về tới khuỷu tay để cẳng tay cũng gây sát thương khi đứng sát.")]
    public float extraInnerLength = 0f;

    [Header("Kiểm tra va chạm")]
    [Tooltip("Mũi kiếm đi quá quãng này trong 1 frame thì chia nhỏ ra kiểm tra thêm các vị trí ở giữa, " +
             "để kiếm vung nhanh không 'xuyên' qua mục tiêu (m)")]
    public float maxStepDistance = 0.1f;
    [Tooltip("Những layer kiếm có thể chém trúng")]
    public LayerMask hitMask = ~0;
    [Tooltip("Vẽ hình hộp trong cửa sổ Scene khi đang Play (đỏ = đang chém, xanh = không chém)")]
    public bool drawGizmos = true;

    /// <summary>Báo khi kiếm chém trúng một mục tiêu MỚI trong cú chém hiện tại.</summary>
    public event Action<IHittable, Collider, Vector3> OnHit;

    public bool IsActive { get; private set; }

    Vector3 tipLocal;                 // Vị trí mũi kiếm, tính trong hệ tọa độ của xương kiếm
    Vector3 prevHilt, prevTip;        // Vị trí chuôi/mũi ở frame trước
    bool hasPrev;
    // HashSet = danh sách không trùng lặp, kiểm tra "đã có chưa" rất nhanh
    readonly HashSet<IHittable> hitThisSwing = new HashSet<IHittable>();
    readonly Collider[] overlapBuffer = new Collider[16];

    void Awake()
    {
        if (swordJoint == null)
            foreach (var t in GetComponentsInChildren<Transform>())
                if (t.name == "mixamorig:Sword_joint") { swordJoint = t; break; }

        FindBladeTip();
    }

    // Tìm mũi kiếm: điểm trên lưới 3D của thanh kiếm nằm xa xương kiếm nhất
    void FindBladeTip()
    {
        if (swordJoint == null || bladeTip != null) return;   // đã gán đầu mút thì không cần tìm
        SkinnedMeshRenderer sword = swordRenderer;
        if (sword == null)
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>())
                if (r.name.ToLower().Contains("sword")) { sword = r; break; }
        if (sword == null) return;

        var baked = new Mesh();
        sword.BakeMesh(baked);   // "chụp" hình dạng thanh kiếm ở tư thế hiện tại
        float far = -1f;
        foreach (var v in baked.vertices)
        {
            Vector3 world = sword.transform.TransformPoint(v);
            float d = Vector3.Distance(world, swordJoint.position);
            if (d > far) { far = d; tipLocal = swordJoint.InverseTransformPoint(world); }
        }
        Destroy(baked);
    }

    [Tooltip("Phát tiếng vút gió mỗi khi bắt đầu một cú chém. Vũ khí thứ 2 cùng vung một lúc (tay kia) nên tắt để khỏi kêu 2 lần.")]
    public bool playSwingSound = true;

    public void BeginSwing()
    {
        IsActive = true;
        hasPrev = false;
        hitThisSwing.Clear();
        if (playSwingSound && swordJoint != null) { HitFeedback.PlaySwing(swordJoint.position); Swung?.Invoke(); }
    }

    /// <summary>Có tiếng vút gió (NetworkPlayer gửi sang máy khác để con rối cũng kêu).</summary>
    public event Action Swung;

    /// <summary>Chỉ phát tiếng vút gió, không bật hitbox (con rối trên máy khác).</summary>
    public void PlaySwingSound()
    {
        if (swordJoint != null) HitFeedback.PlaySwing(swordJoint.position);
    }

    public void EndSwing()
    {
        IsActive = false;
        hitThisSwing.Clear();
    }

    // LateUpdate: chạy sau khi Animator đã đặt tư thế -> vị trí kiếm là vị trí thật của frame này
    void LateUpdate()
    {
        if (!IsActive || swordJoint == null) return;

        // Hurtbox gắn trên xương di chuyển theo animation mỗi frame, nhưng hệ thống vật lý chỉ tự cập nhật
        // vị trí collider ở mỗi bước mô phỏng vật lý. Đồng bộ ngay bây giờ để dò đúng tư thế hiện tại.
        Physics.SyncTransforms();

        GetBladeEnds(out Vector3 hilt, out Vector3 tip);
        if (!hasPrev) { prevHilt = hilt; prevTip = tip; hasPrev = true; }

        // Kiếm đi càng xa trong frame này thì chia càng nhiều bước nhỏ để kiểm tra
        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(prevTip, tip) / maxStepDistance), 1, 20);
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            CheckBox(Vector3.Lerp(prevHilt, hilt, t), Vector3.Lerp(prevTip, tip, t));
        }

        prevHilt = hilt;
        prevTip = tip;
    }

    /// <summary>Vị trí thật của chuôi và mũi lưỡi kiếm lúc này (không kéo dài). Dùng vẽ vệt chém.</summary>
    public bool GetBladeLine(out Vector3 hilt, out Vector3 tip)
    {
        hilt = tip = Vector3.zero;
        if (swordJoint == null) return false;
        hilt = swordJoint.position;
        tip = bladeTip != null ? bladeTip.position : swordJoint.TransformPoint(tipLocal);
        return (tip - hilt).sqrMagnitude > 0.0001f;
    }

    // Hai đầu của hộp sát thương:
    //   tip  = mũi kiếm thật, kéo dài thêm extraLength ra ngoài
    //   hilt = điểm đầu (chuôi / bàn tay), kéo dài thêm extraInnerLength vào trong (về phía thân)
    void GetBladeEnds(out Vector3 hilt, out Vector3 tip)
    {
        Vector3 start = swordJoint.position;
        Vector3 end = bladeTip != null ? bladeTip.position : swordJoint.TransformPoint(tipLocal);
        Vector3 dir = end - start;
        if (dir.sqrMagnitude < 0.0001f) { hilt = start; tip = end; return; }
        dir.Normalize();
        hilt = start - dir * extraInnerLength;
        tip = end + dir * extraLength;
    }

    void CheckBox(Vector3 hilt, Vector3 tip)
    {
        Vector3 axis = tip - hilt;
        float length = axis.magnitude;
        if (length < 0.01f) return;

        Vector3 center = (hilt + tip) * 0.5f;
        Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, axis / length);
        Vector3 halfSize = new Vector3(bladeWidth * 0.5f, bladeThickness * 0.5f, length * 0.5f);

        // Lấy mọi collider nằm trong hình hộp
        int count = Physics.OverlapBoxNonAlloc(center, halfSize, overlapBuffer, rotation, hitMask, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = overlapBuffer[i];
            if (col.transform.IsChildOf(transform)) continue;          // bỏ qua chính mình

            IHittable target = col.GetComponentInParent<IHittable>();   // thứ này có chém được không?
            if (target == null) continue;

            // Add trả về false nếu đã có trong danh sách -> đã trúng trong cú chém này rồi, bỏ qua
            if (hitThisSwing.Add(target))
                OnHit?.Invoke(target, col, col.ClosestPoint(center));
        }
    }

    // Vẽ hình hộp trong cửa sổ Scene để dễ kiểm tra (chỉ khi đang Play)
    void OnDrawGizmos()
    {
        if (!drawGizmos || !Application.isPlaying || swordJoint == null) return;
        GetBladeEnds(out Vector3 hilt, out Vector3 tip);
        Vector3 axis = tip - hilt;
        if (axis.sqrMagnitude < 0.0001f) return;
        Gizmos.color = IsActive ? Color.red : Color.green;
        Gizmos.matrix = Matrix4x4.TRS((hilt + tip) * 0.5f, Quaternion.FromToRotation(Vector3.forward, axis.normalized), Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(bladeWidth, bladeThickness, axis.magnitude));
    }
}
