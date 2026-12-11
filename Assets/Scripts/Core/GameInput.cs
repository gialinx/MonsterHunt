using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Nơi DUY NHẤT đọc phím bấm của người chơi: gộp bàn phím + chuột và tay cầm (Xbox / PlayStation / tay cầm thường).
/// Script khác chỉ hỏi "có bấm chém không", "đang đi hướng nào"... mà không cần biết là phím gì,
/// nên muốn đổi phím thì chỉ sửa ở file này.
///
/// Bố trí:
///   Hành động       Bàn phím / chuột       Tay cầm Xbox (PlayStation)
///   Di chuyển       WASD                   Cần trái (đẩy nhẹ = đi chậm)
///   Đi bộ / chạy    Giữ Ctrl               Bấm cần trái (L3): bật / tắt chế độ đi bộ
///   Xoay camera     Chuột                  Cần phải
///   Nhảy            Space                  A (X)
///   Né / lăn        Shift                  B (O)
///   Chém            Chuột trái             X (□)
///   Kết liễu/ám sát F                      X (□) – khi có chữ ÁM SÁT / KẾT LIỄU thì X dùng cho việc đó
///   Đỡ / parry      Chuột phải             LB (L1)
///   Skill 1/2/3/4   E / R / – / –          D-pad lên / phải / xuống / trái
///   Tương tác       F (hoặc G)             RT (R2) – tượng Phật, nhặt đồ... (F: có mục tiêu kết liễu / ám sát thì ưu tiên kết liễu)
///   Dùng item       Q                      Y (△)
///   Đổi item        Lăn chuột hoặc [ ]     Giữ RB + D-pad trái / phải (lúc giữ RB D-pad không còn là skill)
///   (phím số 1-5 để dành cho skill sau này, lúc chơi không làm gì)
///   Túi đồ          I                      Back (View). Trong túi: mũi tên/WASD/D-pad chọn, Enter/A gán, Delete/X bỏ khỏi ô, 1-4 / LB RB chọn ô,
///                                          Q/Y dùng, X (bàn phím) / RT thả 1 cái xuống đất
///   Ngồi / đứng     C                      Bấm cần phải (R3)
///   Khóa mục tiêu   Chuột giữa             LT (L2)
///   Đổi mục tiêu    Hất chuột trái/phải    Gạt cần phải trái/phải
///   Pause           Esc                    Start / Options
///   Leo thang       F ở chân / đầu thang   RT. Trên thang: W/S (cần trái ▲▼) leo, Shift (B) buông tay
///   Treo gờ         Nhảy tới gờ có vạch     tự bám. W (cần trái lên) trèo lên, Shift (B) buông tay
///
/// "static class" = không cần gắn lên GameObject nào, gọi thẳng GameInput.AttackPressed ở bất cứ đâu.
/// </summary>
public static class GameInput
{
    // Các thiết bị (có thể null nếu không cắm)
    static Keyboard Kb => Keyboard.current;
    static Mouse Ms => Mouse.current;
    static Gamepad Pad => Gamepad.current;

    // ----- Hàm phụ: nút "vừa bấm frame này" / "đang giữ" (an toàn khi thiết bị không có) -----
    static bool Down(UnityEngine.InputSystem.Controls.ButtonControl b) => b != null && b.wasPressedThisFrame;
    static bool Held(UnityEngine.InputSystem.Controls.ButtonControl b) => b != null && b.isPressed;

    /// <summary>Lần cuối người chơi dùng tay cầm (true) hay bàn phím/chuột (false). HUD dùng để hiện đúng tên nút.</summary>
    public static bool UsingGamepad { get; private set; }
    static int lastCheckFrame = -1;

    /// <summary>Cập nhật xem người chơi đang dùng thiết bị nào (gọi mỗi lần đọc, chỉ tính 1 lần mỗi frame).</summary>
    static void TrackDevice()
    {
        if (lastCheckFrame == Time.frameCount) return;
        lastCheckFrame = Time.frameCount;
        if (Pad != null && (Pad.wasUpdatedThisFrame && (Pad.leftStick.ReadValue().sqrMagnitude > 0.04f || Pad.rightStick.ReadValue().sqrMagnitude > 0.04f ||
            Pad.buttonSouth.isPressed || Pad.buttonEast.isPressed || Pad.buttonWest.isPressed || Pad.buttonNorth.isPressed ||
            Pad.leftShoulder.isPressed || Pad.rightShoulder.isPressed || Pad.leftTrigger.isPressed || Pad.rightTrigger.isPressed)))
            UsingGamepad = true;
        else if ((Kb != null && Kb.anyKey.isPressed) || (Ms != null && (Ms.delta.ReadValue().sqrMagnitude > 4f || Ms.leftButton.isPressed || Ms.rightButton.isPressed)))
            UsingGamepad = false;
    }

    // ===================== DI CHUYỂN & CAMERA =====================

    /// <summary>
    /// Hướng di chuyển: x = trái(-)/phải(+), y = lùi(-)/tới(+). Độ dài 0..1.
    /// Tay cầm: đẩy cần nhẹ -> số nhỏ -> đi chậm; đẩy hết -> 1 -> chạy.
    /// </summary>
    public static Vector2 Move
    {
        get
        {
            TrackDevice();
            Vector2 v = Vector2.zero;
            if (Kb != null)
            {
                if (Kb.wKey.isPressed) v.y += 1;
                if (Kb.sKey.isPressed) v.y -= 1;
                if (Kb.dKey.isPressed) v.x += 1;
                if (Kb.aKey.isPressed) v.x -= 1;
            }
            if (Pad != null) v += Pad.leftStick.ReadValue();   // vùng chết (deadzone) ở giữa cần đã được Input System tự xử lý
            return Vector2.ClampMagnitude(v, 1f);
        }
    }

    /// <summary>
    /// Đang đi bộ: giữ Ctrl, hoặc đã bấm cần trái (L3) bật chế độ đi bộ (bấm lần nữa để chạy lại).
    /// (Tay cầm đẩy cần nhẹ thì vẫn tự đi chậm như cũ.)
    /// </summary>
    public static bool WalkHeld
    {
        get
        {
            UpdateWalkToggle();
            return walkToggled || (Kb != null && (Kb.leftCtrlKey.isPressed || Kb.rightCtrlKey.isPressed));
        }
    }

    /// <summary>Chế độ đi bộ đang bật bằng L3 (HUD dùng để hiện chữ).</summary>
    public static bool WalkToggled => walkToggled;

    static bool walkToggled;
    static int walkToggleFrame = -1;

    // Bấm L3 = đảo chế độ đi bộ. Chỉ xét 1 lần mỗi frame (WalkHeld có thể được đọc nhiều lần).
    static void UpdateWalkToggle()
    {
        if (walkToggleFrame == Time.frameCount) return;
        walkToggleFrame = Time.frameCount;
        if (Down(Pad?.leftStickButton)) walkToggled = !walkToggled;
    }

    // Project tắt Domain Reload -> biến static không tự xóa khi bấm Play lại
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        walkToggled = false;
        walkToggleFrame = -1;
        lastCheckFrame = -1;
        UsingGamepad = false;
    }

    /// <summary>Chuột di chuyển bao nhiêu pixel trong frame này (để xoay camera). Chỉ có khi đang khóa con trỏ.</summary>
    public static Vector2 MouseLook => (Ms != null && Cursor.lockState == CursorLockMode.Locked) ? Ms.delta.ReadValue() : Vector2.zero;

    /// <summary>Cần phải của tay cầm (-1..1 mỗi trục), để xoay camera theo tốc độ.</summary>
    public static Vector2 StickLook => Pad != null ? Pad.rightStick.ReadValue() : Vector2.zero;

    // ===================== HÀNH ĐỘNG =====================

    public static bool JumpPressed => Down(Kb?.spaceKey) || Down(Pad?.buttonSouth);
    public static bool DodgePressed => Down(Kb?.leftShiftKey) || Down(Kb?.rightShiftKey) || Down(Pad?.buttonEast);
    /// <summary>Đang GIỮ nhảy / né (ma: bay lên / bay xuống).</summary>
    public static bool JumpHeld => Held(Kb?.spaceKey) || Held(Pad?.buttonSouth);
    public static bool DodgeHeld => Held(Kb?.leftShiftKey) || Held(Kb?.rightShiftKey) || Held(Pad?.buttonEast);
    // Tay cầm: X vừa là chém vừa là kết liễu / ám sát. PlayerCombat tự ưu tiên kết liễu / ám sát nếu có mục tiêu.
    public static bool AttackPressed => (CursorLocked && Down(Ms?.leftButton)) || Down(Pad?.buttonWest);
    /// <summary>Đang GIỮ nút chém (chuột trái / X). Dùng cho nhát chém sạc (AttackMove.holdTime): giữ = dừng ở đỉnh, thả = chém.</summary>
    public static bool AttackHeld => (CursorLocked && Held(Ms?.leftButton)) || Held(Pad?.buttonWest);
    public static bool GuardPressed => (CursorLocked && Down(Ms?.rightButton)) || Down(Pad?.leftShoulder);
    public static bool GuardHeld => Held(Ms?.rightButton) || Held(Pad?.leftShoulder);
    /// <summary>
    /// Skill vừa bấm: 0..3 = skill 1..4, -1 = không bấm.
    /// Tay cầm: D-pad lên / phải. Bàn phím: E / R. (D-pad xuống / trái dành cho 2 cường hóa bên dưới.)
    /// </summary>
    public static int SkillPressed
    {
        get
        {
            bool rb = Held(Pad?.rightShoulder);   // giữ RB thì D-pad dành cho đổi item, không phải skill
            return (Down(Kb?.eKey) || (!rb && Down(Pad?.dpad.up))) ? 0 :
                   (Down(Kb?.rKey) || (!rb && Down(Pad?.dpad.right))) ? 1 : -1;
        }
    }
    /// <summary>Đang GIỮ nút skill thứ index (0 = E / D-pad lên, 1 = R / D-pad phải). Dùng cho skill giữ để ngắm.</summary>
    public static bool SkillHeld(int index)
    {
        bool rb = Held(Pad?.rightShoulder);
        if (index == 0) return Held(Kb?.eKey) || (!rb && Held(Pad?.dpad.up));
        if (index == 1) return Held(Kb?.rKey) || (!rb && Held(Pad?.dpad.right));
        return false;
    }
    /// <summary>Cường hóa tấn công: T / D-pad xuống.</summary>
    public static bool AttackBuffPressed => Down(Kb?.tKey) || (!Held(Pad?.rightShoulder) && Down(Pad?.dpad.down));
    /// <summary>Cường hóa phòng thủ: Y / D-pad trái.</summary>
    public static bool DefenseBuffPressed => Down(Kb?.yKey) || (!Held(Pad?.rightShoulder) && Down(Pad?.dpad.left));

    // ----- Item -----
    /// <summary>Dùng item đang chọn trên thanh nhanh: Q / Y.</summary>
    public static bool UseItemPressed => Down(Kb?.qKey) || Down(Pad?.buttonNorth);
    /// <summary>Đang giữ nút dùng item (item ném: giữ để ngắm, thả để ném).</summary>
    public static bool UseItemHeld => Held(Kb?.qKey) || Held(Pad?.buttonNorth);
    /// <summary>CHỈ TRONG TÚI ĐỒ: chọn thẳng ô thanh nhanh để gán bằng phím số 1..4 (0..3, -1 = không bấm).
    /// Lúc đang chơi phím số KHÔNG đổi item nữa (để dành 1-5 cho skill sau này).</summary>
    public static int BagQuickSlotPressed =>
        Down(Kb?.digit1Key) ? 0 : Down(Kb?.digit2Key) ? 1 : Down(Kb?.digit3Key) ? 2 : Down(Kb?.digit4Key) ? 3 : -1;
    /// <summary>Đổi item trên thanh nhanh: -1 = ô trước, +1 = ô sau, 0 = không bấm.
    /// Chuột: lăn lên = ô trước, lăn xuống = ô sau (chỉ khi chuột đang bị khóa giữa màn hình = đang chơi). Bàn phím: [ và ].
    /// Tay cầm: giữ RB + D-pad trái / phải.</summary>
    public static int QuickCycle
    {
        get
        {
            float wheel = (Ms != null && CursorLocked) ? Ms.scroll.ReadValue().y : 0f;
            if ((Held(Pad?.rightShoulder) && Down(Pad?.dpad.left)) || Down(Kb?.leftBracketKey) || wheel > 0f) return -1;
            if ((Held(Pad?.rightShoulder) && Down(Pad?.dpad.right)) || Down(Kb?.rightBracketKey) || wheel < 0f) return 1;
            return 0;
        }
    }
    public static bool DeathblowPressed => Down(Kb?.fKey) || Down(Pad?.buttonWest);
    /// <summary>Kết liễu / ám sát có dùng chung nút với chém không (tay cầm: cùng là X).</summary>
    public static bool DeathblowSharesAttack => Down(Pad?.buttonWest);
    public static bool CrouchPressed => Down(Kb?.cKey) || Down(Pad?.rightStickButton);
    public static bool LockOnPressed => Down(Ms?.middleButton) || Down(Pad?.leftTrigger);   // Q đã chuyển sang dùng item
    /// <summary>Tương tác (mở cửa, nhặt đồ, nghỉ tượng, bám thang...): F (hoặc G) / RT. F trùng phím kết liễu: PlayerInteractor nhường cho kết liễu / ám sát khi có mục tiêu.</summary>
    public static bool InteractPressed => Down(Kb?.fKey) || Down(Kb?.gKey) || Down(Pad?.rightTrigger);
    /// <summary>Đang GIỮ nút tương tác (F / G / RT) - cứu đồng đội ngã xuống.</summary>
    public static bool InteractHeld => Held(Kb?.fKey) || Held(Kb?.gKey) || Held(Pad?.rightTrigger);
    public static bool PausePressed => Down(Kb?.escapeKey) || Down(Pad?.startButton);

    // ----- Túi đồ -----
    /// <summary>Mở / đóng túi đồ: I / Back (View) trên tay cầm.</summary>
    public static bool BagPressed => Down(Kb?.iKey) || Down(Pad?.selectButton);
    /// <summary>Trong túi: thả 1 cái item đang chọn xuống đất. X / RT.</summary>
    public static bool BagDropPressed => Down(Kb?.xKey) || Down(Pad?.rightTrigger);
    /// <summary>Di chuyển con trỏ trong túi đồ (mỗi lần bấm 1 bước): x = trái(-)/phải(+), y = xuống(-)/lên(+). Mũi tên / WASD / D-pad.</summary>
    public static Vector2Int MenuNavPressed
    {
        get
        {
            int x = (Down(Kb?.leftArrowKey) || Down(Kb?.aKey) || Down(Pad?.dpad.left)) ? -1 :
                    (Down(Kb?.rightArrowKey) || Down(Kb?.dKey) || Down(Pad?.dpad.right)) ? 1 : 0;
            int y = (Down(Kb?.upArrowKey) || Down(Kb?.wKey) || Down(Pad?.dpad.up)) ? 1 :
                    (Down(Kb?.downArrowKey) || Down(Kb?.sKey) || Down(Pad?.dpad.down)) ? -1 : 0;
            return new Vector2Int(x, y);
        }
    }
    /// <summary>Trong túi đồ: đổi ô thanh nhanh đang chọn để gán (LB = trước, RB = sau).</summary>
    public static int BagSlotCycle => Down(Pad?.leftShoulder) ? -1 : Down(Pad?.rightShoulder) ? 1 : 0;
    /// <summary>Trong túi đồ: bỏ item khỏi ô thanh nhanh đang chọn (Delete / X trên tay cầm).</summary>
    public static bool BagClearPressed => Down(Kb?.deleteKey) || Down(Pad?.buttonWest);

    /// <summary>Nút "quay lại" trong menu: B (O) trên tay cầm (bàn phím dùng Esc = PausePressed).</summary>
    public static bool BackPressed => Down(Pad?.buttonEast);

    /// <summary>Nút "đồng ý" ở màn hình chết: Enter / A (X).</summary>
    public static bool ConfirmPressed => Down(Kb?.enterKey) || Down(Pad?.buttonSouth);

    // Đang chơi (chuột bị khóa giữa màn hình). Lúc chuột đang tự do (vừa Alt+Tab) thì click chuột trái
    // chỉ để khóa chuột lại, không tính là chém.
    static bool CursorLocked => Cursor.lockState == CursorLockMode.Locked;

    // ===================== TÊN NÚT ĐỂ HIỆN TRÊN MÀN HÌNH =====================

    /// <summary>Tên nút kết liễu theo thiết bị đang dùng: "F" hoặc "X".</summary>
    public static string DeathblowLabel { get { TrackDevice(); return UsingGamepad ? "X" : "F"; } }

    /// <summary>Tên nút tương tác theo thiết bị đang dùng: "F" hoặc "RT".</summary>
    public static string InteractLabel { get { TrackDevice(); return UsingGamepad ? "RT" : "F"; } }

    /// <summary>Tên nút dùng item: "Q" hoặc "Y".</summary>
    public static string UseItemLabel { get { TrackDevice(); return UsingGamepad ? "Y" : "Q"; } }

    /// <summary>Tên nút đổi item: "Lăn chuột" hoặc "RB + ◄ ►".</summary>
    public static string QuickCycleLabel { get { TrackDevice(); return UsingGamepad ? "RB + D-pad ◄ ►" : "Lăn chuột"; } }
}
