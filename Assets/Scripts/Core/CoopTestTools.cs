using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Công cụ TEST co-op khi chưa có mạng (gắn trên object "CoopTest" trong scene Game):
///   F9  = sinh thêm một nhân vật người chơi đứng cạnh người chơi máy mình (không nhận phím, chỉ đứng yên).
///   F10 = đổi quyền điều khiển sang người chơi kế tiếp (camera, HUD, phím bấm chuyển theo).
///   F8  = sinh một quái thử (Watcher) trước mặt người chơi máy mình. Nghỉ tượng Phật / chết hồi sinh thì nó biến mất.
/// Dùng để thử quái / boss xử lý nhiều người chơi khi chỉ có một máy.
/// Làm xong phần mạng thì có thể xóa object này.
/// </summary>
public class CoopTestTools : MonoBehaviour
{
    [Tooltip("Prefab nhân vật người chơi (Assets/Prefabs/Player/Player.prefab)")]
    public GameObject playerPrefab;
    [Tooltip("Sinh cách người chơi máy mình bao xa (m), về bên phải")]
    public float spawnDistance = 2f;

    [Header("F8: quái thử")]
    [Tooltip("Prefab quái sinh ra khi bấm F8 (Watcher_Enemy)")]
    public GameObject enemyPrefab;
    [Tooltip("Sinh trước mặt người chơi bao xa (m)")]
    public float enemyDistance = 6f;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || GameManager.IsPaused) return;

        if (kb.f8Key.wasPressedThisFrame) SpawnEnemy();
        if (kb.f9Key.wasPressedThisFrame) SpawnExtraPlayer();
        if (kb.f10Key.wasPressedThisFrame) SwitchLocal();
    }

    void SpawnEnemy()
    {
        var local = PlayerIdentity.Local;
        if (enemyPrefab == null || local == null) { Debug.LogWarning("[CoopTest] Chưa gán prefab quái / chưa có người chơi"); return; }
        if (NetworkSession.IsGuest) { Debug.Log("[CoopTest] Máy khách không sinh quái được (quái là của Host)"); return; }

        Vector3 pos = local.transform.position + local.transform.forward * enemyDistance;
        if (UnityEngine.AI.NavMesh.SamplePosition(pos, out var hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) pos = hit.position;
        // Quay mặt về phía người chơi
        Vector3 look = local.transform.position - pos; look.y = 0f;
        var rot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : Quaternion.identity;
        var go = Instantiate(enemyPrefab, pos, rot);
        // Đánh dấu "quái được gọi ra": nghỉ tượng / hồi sinh (ResetAll) thì bị xóa, không sống lại
        var td = go.GetComponent<TrainingDummy>();
        if (td != null) td.isSummon = true;
        Debug.Log("[CoopTest] Sinh " + go.name + " (F8)");
    }

    void SpawnExtraPlayer()
    {
        var local = PlayerIdentity.Local;
        if (playerPrefab == null || local == null) { Debug.LogWarning("[CoopTest] Chưa gán prefab Player / chưa có người chơi"); return; }

        Vector3 pos = local.transform.position + local.transform.right * spawnDistance;
        var go = Instantiate(playerPrefab, pos, local.transform.rotation);
        go.name = "Player_" + (PlayerIdentity.All.Count);   // All đã có con mới -> Player_2, Player_3...
        Debug.Log("[CoopTest] Sinh " + go.name + " (F10 để điều khiển con này)");
    }

    void SwitchLocal()
    {
        var all = PlayerIdentity.All;
        if (all.Count < 2) { Debug.Log("[CoopTest] Chỉ có 1 người chơi, bấm F9 để sinh thêm"); return; }
        int i = 0;
        for (int k = 0; k < all.Count; k++) if (all[k] == PlayerIdentity.Local) i = k;
        var next = all[(i + 1) % all.Count];
        PlayerIdentity.SetLocal(next);
        Debug.Log("[CoopTest] Đang điều khiển: " + next.name);
    }
}
