using UnityEngine;

/// <summary>
/// Đòn GẦM / TRU (dùng chung cho đòn Attack3 của boss và skill tru khi sang giai đoạn 2):
///   - Người chơi trong bán kính bị VỠ THẾ (choáng), trừ khi đang trong khung bất tử của cú né.
///   - Khói bụi tỏa ra quanh chân (prefab hiệu ứng), camera rung nếu người chơi ở gần.
/// static = gọi thẳng Roar.Do(...), không cần gắn lên object nào.
/// </summary>
public static class Roar
{
    /// <summary>
    /// Gầm tại center. effectPrefab = hiệu ứng khói (có thể null). Trả về true nếu có người chơi bị choáng.
    /// source = con quái gầm: máy Host báo các khách tự gầm trên máy họ (WorldSync.RoarRpc), vì nhân vật của khách
    /// do máy khách quyết (né đúng lúc trên màn hình khách thì không bị choáng).
    /// </summary>
    public static bool Do(Vector3 center, float radius, GameObject effectPrefab, TrainingDummy source = null)
    {
        if (effectPrefab != null) Object.Instantiate(effectPrefab, center, Quaternion.identity);
        if (source != null && !source.IsPuppet && WorldSync.Instance != null) WorldSync.Instance.OnRoar(source, center, radius);

        // Mọi người chơi trong bán kính đều bị (co-op). Scene cũ không có PlayerIdentity thì tìm như trước.
        bool stunnedAny = false;
        var players = PlayerIdentity.All;
        if (players.Count > 0)
            foreach (var id in players) stunnedAny |= Hit(id.Combat, center, radius, id.IsLocal);
        else
            stunnedAny = Hit(Object.FindAnyObjectByType<PlayerCombat>(), center, radius, true);
        return stunnedAny;
    }

    // Gầm trúng một người chơi. isLocal = người chơi máy mình (chỉ rung camera của máy mình).
    static bool Hit(PlayerCombat player, Vector3 center, float radius, bool isLocal)
    {
        if (player == null || player.IsDead) return false;
        if (NetworkPlayer.IsRemote(player)) return false;   // nhân vật của máy khác: máy đó tự gầm (RoarRpc)
        Vector3 d = player.transform.position - center; d.y = 0f;
        float dist = d.magnitude;
        if (isLocal && dist <= radius * 2f) ThirdPersonCamera.Shake(dist <= radius ? 0.25f : 0.12f, 0.6f);   // gần thì rung mạnh hơn
        if (dist > radius || player.IsInvincible()) return false;

        var p = player.GetComponent<Posture>();
        if (p != null) p.TakePostureDamage(p.maxPosture, true);   // gầm luôn phá thế, kể cả đang cường hóa phòng thủ
        return true;
    }
}
