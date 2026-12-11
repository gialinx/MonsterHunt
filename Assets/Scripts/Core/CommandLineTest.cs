using System.Text;
using UnityEngine;

/// <summary>
/// Tham số dòng lệnh để TEST MẠNG TỰ ĐỘNG bằng bản build (Claude chạy 2 bản game ngầm rồi đọc log).
/// Chơi bình thường (không có tham số) thì script này không làm gì cả.
///   -autohost            vào game ngay (= mở phòng)
///   -autojoin <ip>       vào phòng của máy có địa chỉ ip
///   -leaveafter <giây>   vào game được ngần này giây thì thoát về menu (rời phòng đàng hoàng)
///   -quitafter <giây>    chạy được ngần này giây thì tắt game
///   -testlog             mỗi 2 giây ghi vị trí mọi người chơi vào log
/// Ví dụ: Sekiro2.exe -batchmode -nographics -autojoin 127.0.0.1 -leaveafter 15 -testlog -logFile client.log
/// </summary>
public class CommandLineTest : MonoBehaviour
{
    bool autoHost, testLog;
    string joinAddress;
    float leaveAfter = -1f, quitAfter = -1f;
    float gameEnterTime = -1f, nextLog;
    bool started, left;
    bool hasTeleport;
    Vector3 teleport;
    string hitEnemy;          // -hitenemy <tên quái>: giả lập nhân vật mình chém trúng con này 5 nhát (mỗi giây 1 nhát)
    int hitsDone;
    float nextHit;
    float bossPhase2After = -1f;   // -bossphase2 <giây>: vào game được ngần này giây thì cho boss hết máu (sang giai đoạn 2)
    string deathblowEnemy;         // -deathblowenemy <tên>: con này vỡ thế thì kết liễu nó (giả lập lúc kiếm đâm vào)
    string pickupNames;            // -pickup <tên1,tên2>: vào game 6 giây thì nhặt các item này (giả lập bấm F cạnh nó)
    float pickupAfter = 6f;        // -pickupafter <giây>
    float killSelfAfter = -1f;     // -killself <giây>: vào game ngần này giây thì nhân vật mình hết máu (test chết khi chơi chung)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        var args = System.Environment.GetCommandLineArgs();
        var t = new GameObject("CommandLineTest").AddComponent<CommandLineTest>();
        bool any = false;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].ToLowerInvariant();
            string next = i + 1 < args.Length ? args[i + 1] : null;
            if (a == "-autohost") { t.autoHost = true; any = true; }
            else if (a == "-autojoin" && next != null) { t.joinAddress = next; any = true; }
            else if (a == "-leaveafter" && next != null) { float.TryParse(next, out t.leaveAfter); any = true; }
            else if (a == "-quitafter" && next != null) { float.TryParse(next, out t.quitAfter); any = true; }
            else if (a == "-testlog") { t.testLog = true; any = true; }
            else if (a == "-hitenemy" && next != null) { t.hitEnemy = next; any = true; }
            else if (a == "-bossphase2" && next != null) { float.TryParse(next, out t.bossPhase2After); any = true; }
            else if (a == "-deathblowenemy" && next != null) { t.deathblowEnemy = next; any = true; }
            else if (a == "-pickup" && next != null) { t.pickupNames = next; any = true; }
            else if (a == "-pickupafter" && next != null) { float.TryParse(next, out t.pickupAfter); any = true; }
            else if (a == "-killself" && next != null) { float.TryParse(next, out t.killSelfAfter); any = true; }
            else if (a == "-teleport" && i + 3 < args.Length)
            {
                float.TryParse(args[i + 1], out t.teleport.x); float.TryParse(args[i + 2], out t.teleport.y); float.TryParse(args[i + 3], out t.teleport.z);
                t.hasTeleport = true; any = true;
            }
        }
        if (!any) { Destroy(t.gameObject); return; }
        DontDestroyOnLoad(t.gameObject);
        // Chạy ngầm không cần nhanh, đỡ tốn CPU. -fps <n> để giả lập máy chạy nhanh như Editor
        // (vài lỗi chỉ hiện khi nhiều khung hình hơn nhịp vật lý, vd CharacterController kéo nhân vật về chỗ cũ).
        int fps = 30;
        for (int i = 0; i + 1 < args.Length; i++) if (args[i].ToLowerInvariant() == "-fps") int.TryParse(args[i + 1], out fps);
        Application.targetFrameRate = fps;
        GameManager.FrameRateOffline = fps;   // GameManager.ApplyTimeScale đặt lại số này khi không có ai khác trong phòng
        Debug.Log("[Test] Tham số: " + string.Join(" ", args));
    }

    static TrainingDummy FindEnemy(string name)
    {
        foreach (var e in FindObjectsByType<TrainingDummy>(FindObjectsInactive.Include))
            if (e.name == name) return e;
        return null;
    }

    void Update()
    {
        if (!started && GameManager.Instance != null)
        {
            started = true;
            if (autoHost) GameManager.Instance.ContinueGame();
            else if (!string.IsNullOrEmpty(joinAddress)) GameManager.Instance.JoinGame(joinAddress);
        }

        bool inGame = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == GameManager.GameScene;
        if (inGame && gameEnterTime < 0f) gameEnterTime = Time.realtimeSinceStartup;

        // -teleport x y z: có nhân vật của mình thì dịch chuyển nó tới đó (giả lập người chơi đã đi chỗ khác)
        if (hasTeleport && PlayerIdentity.Local != null && PlayerIdentity.Local.Combat != null)
        {
            hasTeleport = false;
            PlayerIdentity.Local.Combat.TeleportTo(teleport, Quaternion.identity);
            Debug.Log("[Test] Dịch chuyển nhân vật mình tới " + teleport);
        }

        if (quitAfter > 0f && Time.realtimeSinceStartup >= quitAfter)
        {
            Debug.Log("[Test] Tắt game (-quitafter)");
            quitAfter = -1f;
            Application.Quit();
        }
        if (!left && inGame && leaveAfter > 0f && Time.realtimeSinceStartup - gameEnterTime >= leaveAfter)
        {
            left = true;
            Debug.Log("[Test] Thoát về menu (-leaveafter)");
            GameManager.Instance.ReturnToMainMenu();
        }

        // Giả lập chém trúng (giống PlayerCombat.HandleWeaponHit, bỏ qua phần vung kiếm / va chạm)
        if (!string.IsNullOrEmpty(hitEnemy) && hitsDone < 5 && inGame && PlayerIdentity.Local != null
            && Time.realtimeSinceStartup - gameEnterTime > 4f && Time.realtimeSinceStartup >= nextHit)
        {
            nextHit = Time.realtimeSinceStartup + 1f;
            var e = FindEnemy(hitEnemy);
            if (e != null)
            {
                hitsDone++;
                var me = PlayerIdentity.Local.Combat;
                var result = e.TakeHit(new HitInfo { attacker = me.transform, damage = 10f, point = e.transform.position + Vector3.up });
                PostureRules.Apply(me, e, result);
                Health.ApplyHit(e, result, 10f);
                Debug.Log("[Test] Chém " + e.name + " nhát " + hitsDone + " -> " + result + " (máy mình thấy máu " + e.GetComponent<Health>().Current + ")");
            }
        }

        if (bossPhase2After > 0f && inGame && Time.realtimeSinceStartup - gameEnterTime >= bossPhase2After)
        {
            bossPhase2After = -1f;
            var boss = FindAnyObjectByType<BossEnemy>();
            if (boss != null) { Debug.Log("[Test] Cho " + boss.name + " hết máu"); boss.GetComponent<Health>().Kill(); }
        }

        if (!string.IsNullOrEmpty(deathblowEnemy) && inGame && PlayerIdentity.Local != null)
        {
            var e = FindEnemy(deathblowEnemy);
            if (e != null && e.CanBeDeathblowed)
            {
                Debug.Log("[Test] Kết liễu " + e.name + " (máy mình: con rối=" + e.IsPuppet + ")");
                e.ReceiveDeathblow(PlayerIdentity.Local.transform);
                deathblowEnemy = null;
            }
        }

        if (!string.IsNullOrEmpty(pickupNames) && inGame && PlayerIdentity.Local != null && Time.realtimeSinceStartup - gameEnterTime >= pickupAfter)
        {
            var who = PlayerIdentity.Local.GetComponent<PlayerInteractor>();
            foreach (var n in pickupNames.Split(','))
                foreach (var p in FindObjectsByType<ItemPickup>(FindObjectsInactive.Include))
                    if (p.name == n)
                    {
                        Debug.Log("[Test] Nhặt " + n + " (đang hiện=" + p.gameObject.activeInHierarchy + ")");
                        if (p.gameObject.activeInHierarchy && p.enabled) p.Interact(who);
                        break;
                    }
            pickupNames = null;
        }

        if (killSelfAfter > 0f && inGame && PlayerIdentity.Local != null && Time.realtimeSinceStartup - gameEnterTime >= killSelfAfter)
        {
            killSelfAfter = -1f;
            Debug.Log("[Test] Cho nhân vật mình hết máu");
            PlayerIdentity.Local.GetComponent<Health>().Kill();
        }

        if (testLog && Time.realtimeSinceStartup >= nextLog)
        {
            nextLog = Time.realtimeSinceStartup + 2f;
            var sb = new StringBuilder("[Test] t=" + Time.realtimeSinceStartup.ToString("0.0") + " scene=" +
                                       UnityEngine.SceneManagement.SceneManager.GetActiveScene().name +
                                       " online=" + NetworkSession.Online + " guest=" + NetworkSession.IsGuest +
                                       " players=" + PlayerIdentity.All.Count + ":");
            foreach (var p in PlayerIdentity.All)
                sb.Append(" [" + p.name + " " + p.transform.position.ToString("F1") + (p.IsLocal ? " LOCAL" : "") + "]");
            // Quái đứng được trên NavMesh không (bản build từng bị lỗi này)
            int onNav = 0, total = 0;
            foreach (var e in FindObjectsByType<TrainingDummy>())
            {
                total++;
                var ag = e.GetComponent<UnityEngine.AI.NavMeshAgent>();
                if (ag != null && ag.enabled && ag.isOnNavMesh) onNav++;
            }
            sb.Append(" quáiTrênNavMesh=" + onNav + "/" + total);
            int summons = 0;
            foreach (var e in FindObjectsByType<TrainingDummy>()) if (e.isSummon) summons++;
            var bp = FindAnyObjectByType<BossPhases>();
            sb.Append(" quáiGọiRa=" + summons + (bp != null ? " bossGĐ=" + bp.Phase : ""));
            if (!string.IsNullOrEmpty(hitEnemy))
            {
                var e = FindEnemy(hitEnemy);
                if (e != null) sb.Append(" " + e.name + ": máu=" + e.GetComponent<Health>().Current + " posture=" + e.PostureBar.Current.ToString("0") + " chết=" + e.IsDead);
            }
            if (PlayerIdentity.Local != null && PlayerIdentity.Local.Combat != null)
            {
                var lc = PlayerIdentity.Local.Combat;
                sb.Append(" mình: máu=" + lc.GetComponent<Health>().Current + " posture=" + lc.GetComponent<Posture>().Current.ToString("0") + " state=" + lc.State);
                var mnp = lc.GetComponent<NetworkPlayer>();
                if (mnp != null) sb.Append(" sống=" + mnp.LifeState);
            }
            // Đồ vật: số item đặt sẵn còn hiện, số đồ thả / rơi, túi đồ của mình
            int shown = 0, dropsN = 0;
            foreach (var p in FindObjectsByType<ItemPickup>()) { if (p.dropped) dropsN++; else shown++; }
            sb.Append(" itemHiện=" + shown + " đồRơi=" + dropsN);
            var inv = Inventory.Instance;
            if (inv != null) { sb.Append(" túi:"); foreach (var s in inv.Items) sb.Append(" " + s.item.Id + "x" + s.count); }
            // Máu đồng đội (đồng bộ qua NetworkPlayer)
            foreach (var p in PlayerIdentity.All)
                if (!p.IsLocal && p.GetComponent<Health>() != null) sb.Append(" máu(" + p.name + ")=" + p.GetComponent<Health>().Current + (p.GetComponent<NetworkPlayer>() != null ? " " + p.GetComponent<NetworkPlayer>().StatusText : ""));
            Debug.Log(sb.ToString());
        }
    }
}
