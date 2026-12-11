using System;
using UnityEngine;

/// <summary>
/// Tiếng động BẤT CHỢT trong thế giới (tiếp đất mạnh, chém trúng, đỡ đòn...).
/// Ai gây ra tiếng động thì gọi Noise.Emit(vị trí, bán kính). Quái nào đứng trong bán kính thì nghe thấy.
///
/// "static event" = kênh thông báo dùng chung, không cần gắn lên GameObject nào:
///   người phát chỉ cần gọi Noise.Emit, mọi quái đã đăng ký (OnNoise += ...) đều nhận được.
///
/// (Tiếng bước chân liên tục khi đi / chạy thì không dùng kênh này,
///  quái tự đọc PlayerMovement.NoiseRadius mỗi frame.)
/// </summary>
public static class Noise
{
    /// <summary>Báo có tiếng động: (vị trí, bán kính nghe thấy tính bằng mét).</summary>
    public static event Action<Vector3, float> OnNoise;

    /// <summary>Phát ra một tiếng động tại position, quái trong vòng radius mét sẽ nghe thấy.</summary>
    public static void Emit(Vector3 position, float radius)
    {
        if (radius <= 0f) return;
        OnNoise?.Invoke(position, radius);
    }
}
