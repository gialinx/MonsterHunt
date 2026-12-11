using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Cho tay cầm điều khiển được menu. Gắn lên Canvas của menu.
///
/// Chuột thì trỏ vào nút nào bấm nút đó. Tay cầm không có con trỏ: phải có một nút ĐANG ĐƯỢC CHỌN,
/// rồi gạt cần / bấm D-pad để chuyển sang nút bên cạnh, bấm A để nhấn.
/// Script này lo việc: khi người chơi dùng tay cầm mà chưa có nút nào được chọn
/// (hoặc nút đang chọn vừa bị ẩn do đổi panel), tự chọn nút đầu tiên đang hiện.
/// </summary>
public class GamepadMenuSelect : MonoBehaviour
{
    void Update()
    {
        var es = EventSystem.current;
        var pad = Gamepad.current;
        if (es == null || pad == null) return;

        // Đã có nút đang chọn (và nút đó còn hiện, thuộc menu này) -> để EventSystem tự lo việc di chuyển
        var selected = es.currentSelectedGameObject;
        if (selected != null && selected.activeInHierarchy && selected.transform.IsChildOf(transform)) return;

        // Chỉ tự chọn khi người chơi thật sự đụng vào tay cầm (đang dùng chuột thì không hiện viền chọn)
        bool touched = pad.leftStick.ReadValue().sqrMagnitude > 0.25f || pad.dpad.ReadValue().sqrMagnitude > 0.25f ||
                       pad.buttonSouth.wasPressedThisFrame;
        if (!touched) return;

        foreach (var s in GetComponentsInChildren<Selectable>())   // chỉ lấy những cái đang hiện
            if (s.IsInteractable() && s.gameObject.activeInHierarchy)
            {
                es.SetSelectedGameObject(s.gameObject);
                return;
            }
    }
}
