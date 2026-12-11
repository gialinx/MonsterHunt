using UnityEngine;

/// <summary>
/// Cái thang leo được. Đứng ở chân thang hoặc trên đỉnh (sát đầu thang) bấm G / RT để bám (Climbing trên Player lo phần leo).
///
/// Cách đặt:
///  - Gốc object = CHÂN thang, nằm trên mặt đất, ngay mặt phẳng các bậc.
///  - Trục Z xanh dương (forward) = hướng người leo nhìn vào thang (về phía vách).
///  - Height = từ chân thang lên tới mặt trên chỗ trèo qua (mặt đất phía trên vách).
///  - Mép trên (chỗ tay bám để trèo qua) nằm sau mặt phẳng bậc Top Edge Offset mét (sát vách).
/// Hình cái thang (thanh dọc + bậc) là các object con, chỉ để nhìn.
/// </summary>
public class Ladder : Interactable
{
    [Tooltip("Từ chân thang lên tới mặt trên chỗ trèo qua (m)")]
    public float height = 5f;
    [Tooltip("Mép trên (vách) nằm sau mặt phẳng bậc thang bao xa (m)")]
    public float topEdgeOffset = 0.08f;

    /// <summary>Chân thang (trên mặt đất, ngay mặt phẳng bậc).</summary>
    public Vector3 Bottom => transform.position;
    /// <summary>Hướng người leo nhìn vào (nằm ngang).</summary>
    public Vector3 Forward
    {
        get
        {
            Vector3 f = transform.forward; f.y = 0f;
            return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
        }
    }
    /// <summary>Độ cao mặt trên chỗ trèo qua.</summary>
    public float TopY => transform.position.y + height;
    /// <summary>Điểm giữa mép trên (trên mặt trên, sát vách).</summary>
    public Vector3 TopEdge => transform.position + Vector3.up * height + Forward * topEdgeOffset;

    public override string PromptText => "LEO THANG";

    // Người chơi đang ở nửa trên (đứng trên đỉnh) hay nửa dưới
    bool IsAbove(Vector3 p) => p.y > transform.position.y + height * 0.5f;

    // Chỗ đứng để bám: trước chân thang, hoặc trên đỉnh ngay sau mép
    public override Vector3 InteractPointFor(Vector3 from) =>
        IsAbove(from) ? TopEdge + Forward * 0.5f : Bottom - Forward * 0.5f;

    public override string BlockedReason(PlayerInteractor who) =>
        who.GetComponent<Climbing>() == null ? "Nhân vật chưa gắn Climbing" : null;

    public override void Interact(PlayerInteractor who)
    {
        var c = who.GetComponent<Climbing>();
        if (c != null) c.StartLadder(this, IsAbove(who.transform.position));
    }

    void Reset() => interactRange = 1.2f;

    // Vẽ trong Scene view: đường thang + mép trên + hướng leo
    protected override void OnDrawGizmos()   // thang tự vẽ chân + đầu thang (thay vòng tròn của Interactable)
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(Bottom, Bottom + Vector3.up * height);
        Gizmos.DrawLine(TopEdge - transform.right * 0.4f, TopEdge + transform.right * 0.4f);
        Gizmos.DrawRay(Bottom + Vector3.up * 0.5f, -Forward * 0.6f);
    }
}
