using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lớp gốc cho mọi thứ người chơi lại gần rồi bấm nút Tương tác (G / RT) được:
/// tượng Phật, item nằm dưới đất, cửa, rương...
///
/// Muốn làm một thứ tương tác mới: tạo script kế thừa Interactable ("class Cua : Interactable"),
/// rồi viết 2 thứ: chữ hiện trên màn hình (PromptText) và việc xảy ra khi bấm nút (Interact).
/// Việc tìm thứ gần nhất, hiện chữ, bắt nút bấm do PlayerInteractor (trên Player) lo hết.
/// </summary>
public abstract class Interactable : MonoBehaviour
{
    [Tooltip("Đứng cách bao xa (m, theo chiều ngang) thì tương tác được")]
    public float interactRange = 2f;

    /// <summary>Danh sách mọi thứ tương tác được đang bật trong scene (PlayerInteractor tìm trong đây).</summary>
    public static readonly List<Interactable> All = new List<Interactable>();

    // Project tắt Domain Reload -> tự dọn danh sách mỗi lần bấm Play
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => All.Clear();

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);

    /// <summary>Điểm dùng để đo khoảng cách tới người chơi.</summary>
    public virtual Vector3 InteractPoint => transform.position;

    /// <summary>
    /// Điểm đo khoảng cách khi người chơi đứng ở 'from'. Mặc định = InteractPoint.
    /// Thứ có nhiều chỗ đứng tương tác (vd thang: chân thang + đầu thang) thì ghi đè để trả về chỗ gần người chơi.
    /// </summary>
    public virtual Vector3 InteractPointFor(Vector3 from) => InteractPoint;

    /// <summary>Chữ hiện trên màn hình sau tên nút, vd "NGHỈ", "NHẶT Bình hồi máu".</summary>
    public abstract string PromptText { get; }

    /// <summary>
    /// Lý do KHÔNG tương tác được lúc này (vd "Không thể nghỉ khi đang bị truy đuổi").
    /// Trả về null = tương tác được.
    /// </summary>
    public virtual string BlockedReason(PlayerInteractor who) => null;

    /// <summary>Việc xảy ra khi người chơi bấm nút.</summary>
    public abstract void Interact(PlayerInteractor who);

    // Vẽ vùng tương tác (vòng tròn bán kính interactRange quanh điểm đo khoảng cách) trong cửa sổ Scene.
    // Muốn thấy trong cửa sổ Game lúc Play: bật nút "Gizmos" góc trên phải cửa sổ Game.
    // (Hàm luôn có để lớp con ghi đè được cả trong bản build; phần vẽ chỉ chạy trong Editor.)
    protected virtual void OnDrawGizmos()
    {
#if UNITY_EDITOR
        Vector3 p = InteractPoint;
        UnityEditor.Handles.color = new Color(0.2f, 1f, 0.9f, 0.9f);
        UnityEditor.Handles.DrawWireDisc(p, Vector3.up, interactRange, 2f);
        UnityEditor.Handles.color = new Color(0.2f, 1f, 0.9f, 0.08f);
        UnityEditor.Handles.DrawSolidDisc(p, Vector3.up, interactRange);
        Gizmos.color = new Color(0.2f, 1f, 0.9f, 1f);
        Gizmos.DrawLine(p, p + Vector3.up * 2f);   // cột đánh dấu tâm
#endif
    }
}
