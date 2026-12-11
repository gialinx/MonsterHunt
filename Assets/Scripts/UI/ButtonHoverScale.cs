using UnityEngine;
using UnityEngine.EventSystems;   // Thư viện sự kiện UI (rê chuột vào/ra...)
using UnityEngine.UI;

/// <summary>
/// Phóng to nút một chút khi rê chuột vào, thu về khi rê chuột ra.
/// Gắn script này lên bất kỳ nút nào muốn có hiệu ứng.
/// </summary>
// IPointerEnterHandler / IPointerExitHandler là các "interface":
// khai báo chúng nghĩa là "script này muốn được báo khi chuột đi vào / đi ra khỏi object".
// Unity sẽ tự gọi OnPointerEnter / OnPointerExit tương ứng.
public class ButtonHoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Tooltip("Kích thước khi hover (1.08 = to hơn 8%)")]
    public float hoverScale = 1.08f;
    [Tooltip("Tốc độ phóng to/thu nhỏ (càng lớn càng nhanh)")]
    public float speed = 14f;

    Vector3 baseScale;      // Kích thước ban đầu của nút
    float targetMultiplier = 1f;
    Selectable selectable;  // Nút (Button kế thừa từ Selectable), dùng để biết nút có đang bấm được không

    void Awake()
    {
        baseScale = transform.localScale;
        selectable = GetComponent<Selectable>();
    }

    // Unity gọi khi object bị ẩn (ví dụ chuyển sang panel khác).
    // Trả nút về kích thước gốc, nếu không lần sau hiện lại nó vẫn còn to.
    void OnDisable()
    {
        targetMultiplier = 1f;
        transform.localScale = baseScale;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        // Nút đang bị khóa (không bấm được) thì không phóng to
        if (selectable != null && !selectable.IsInteractable()) return;
        targetMultiplier = hoverScale;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        targetMultiplier = 1f;
    }

    void Update()
    {
        Vector3 target = baseScale * targetMultiplier;
        // Lerp: mỗi frame tiến dần một đoạn về kích thước mục tiêu -> chuyển động mượt.
        // Dùng unscaledDeltaTime thay vì deltaTime để hiệu ứng vẫn chạy
        // cả khi game đang pause (Time.timeScale = 0), ví dụ ở menu pause sau này.
        transform.localScale = Vector3.Lerp(transform.localScale, target, speed * Time.unscaledDeltaTime);
    }
}
