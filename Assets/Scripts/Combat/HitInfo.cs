using UnityEngine;

/// <summary>Kết quả khi một đòn đánh chạm tới mục tiêu.</summary>
public enum HitResult
{
    Hit,      // Ăn đòn
    Blocked,  // Đỡ được bằng khiên
    Parried,  // Gạt đòn thành công
    Dodged    // Né được (đang trong khoảng bất tử)
}

/// <summary>Thông tin một đòn đánh trúng, gửi cho thứ bị đánh.</summary>
public struct HitInfo
{
    public Transform attacker;  // Ai đánh
    public float damage;        // Sát thương (dùng khi có hệ thống máu)
    public Vector3 point;       // Chỗ trúng đòn (dùng để đặt hiệu ứng tia máu/tia lửa sau này)
}

/// <summary>
/// "Interface" = một bản cam kết: class nào ghi ": IHittable" thì BẮT BUỘC phải có hàm TakeHit.
/// Nhờ vậy vũ khí không cần biết mình đang chém cái gì (người chơi, Rake, Maria, thùng gỗ...),
/// chỉ cần biết "thứ này chém được" là gọi TakeHit.
/// TakeHit trả về kết quả (trúng / đỡ / parry / né) để kẻ tấn công phản ứng, ví dụ bị parry thì khựng lại.
/// </summary>
public interface IHittable
{
    HitResult TakeHit(HitInfo info);
}
