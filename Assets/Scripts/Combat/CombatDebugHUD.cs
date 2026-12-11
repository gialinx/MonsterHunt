using UnityEngine;

/// <summary>
/// Hiện thông tin combat lên màn hình để test: trạng thái hiện tại, kết quả đòn vừa rồi, bộ đếm.
/// Chỉ là công cụ tạm cho lúc phát triển, sau này sẽ thay bằng UI thật.
/// </summary>
public class CombatDebugHUD : MonoBehaviour
{
    public PlayerCombat player;

    string lastText = "";
    Color lastColor = Color.white;
    float lastTime = -999f;
    int parries, blocks, hits, dodges, landed;

    TrainingDummy dummy;
    PlayerInteractor interactor;

    void Awake()
    {
        if (player == null) player = FindAnyObjectByType<PlayerCombat>();
        if (player != null) interactor = player.GetComponent<PlayerInteractor>();
        dummy = FindAnyObjectByType<TrainingDummy>();
    }

    // OnEnable/OnDisable: đăng ký / hủy đăng ký nhận thông báo từ PlayerCombat
    void OnEnable()
    {
        if (player == null) return;
        player.OnAttackResolved += HandleResult;
        player.OnHitLanded += HandleHitLanded;
    }

    void OnDisable()
    {
        if (player == null) return;
        player.OnAttackResolved -= HandleResult;
        player.OnHitLanded -= HandleHitLanded;
    }

    // Chỉ hiện của người chơi MÁY MÌNH: người chơi máy mình đổi (F10 / sau này mạng) thì chuyển sang con mới
    void FollowLocalPlayer()
    {
        var local = PlayerIdentity.Local;
        if (local == null || local.Combat == null || local.Combat == player) return;
        OnDisable();                     // hủy nhận thông báo từ con cũ
        player = local.Combat;
        interactor = player.GetComponent<PlayerInteractor>();
        OnEnable();                      // nhận thông báo từ con mới
    }

    // Màn hình chết: Enter / A trên tay cầm = hồi sinh (nút trên màn hình chỉ bấm được bằng chuột)
    void Update()
    {
        FollowLocalPlayer();
        if (player != null && player.ShowsDeathScreen && GameInput.ConfirmPressed) Respawn();
    }

    void Respawn()
    {
        player.Respawn();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    // Người chơi chém trúng địch
    void HandleHitLanded(IHittable target)
    {
        landed++;
        lastTime = Time.time;
        lastText = "TRÚNG!";
        lastColor = new Color(1f, 0.55f, 0.15f);
    }

    void HandleResult(HitResult r)
    {
        lastTime = Time.time;
        switch (r)
        {
            case HitResult.Parried: parries++; lastText = "PARRY!"; lastColor = new Color(1f, 0.85f, 0.2f); break;
            case HitResult.Blocked: blocks++;  lastText = "BLOCK";  lastColor = new Color(0.6f, 0.8f, 1f); break;
            case HitResult.Dodged:  dodges++;  lastText = "DODGE";  lastColor = new Color(0.6f, 1f, 0.6f); break;
            default:                hits++;    lastText = "HIT";    lastColor = new Color(1f, 0.3f, 0.3f); break;
        }
    }

    // OnGUI: cách vẽ UI đơn giản nhất của Unity, chỉ hợp cho công cụ debug
    void OnGUI()
    {
        if (player == null) return;
        // OnGUI luôn vẽ ĐÈ lên mọi Canvas (menu Pause, túi đồ) -> đang mở menu thì không vẽ gì
        if (GameManager.IsPaused) return;
        float s = Screen.height / 1080f; // co giãn theo độ phân giải

        var small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s) };
        small.normal.textColor = Color.white;
        GUI.Label(new Rect(20 * s, 20 * s, 900 * s, 300 * s),
            "State: " + player.State + (player.IsParryWindowOpen ? "  [PARRY WINDOW]" : "") +
            "\nParry " + parries + "   Block " + blocks + "   Dodge " + dodges + "   Bị đánh " + hits + "   Chém trúng " + landed +
            // Hướng dẫn phím: tự đổi theo thiết bị người chơi đang dùng
            (GameInput.UsingGamepad
                ? "\n\nX: chém (combo 3 nhát) / kết liễu / ám sát    B: né    A: nhảy    D-pad: skill 1-4" +
                  "\nGiữ LB: đỡ (giơ khiên đúng lúc kiếm sắp chạm = parry)    RT: tương tác" +
                  "\nBấm cần trái: đi bộ / chạy    Bấm cần phải: ngồi / đứng" +
                  "\nLT: khóa mục tiêu (gạt cần phải trái/phải để đổi)    Start: menu"
                : "\n\nChuột trái: chém (bấm liên tục = combo 3 nhát)    Shift: né" +
                  "\nGiữ chuột phải: đỡ (giơ khiên đúng lúc kiếm sắp chạm = parry)" +
                  "\nC: ngồi / đứng (ngồi = không gây tiếng động, khó bị thấy)    F: kết liễu / ám sát" +
                  "\nChuột giữa: khóa mục tiêu (hất chuột trái/phải để đổi mục tiêu)") +
            (player.GetComponent<PlayerMovement>().IsCrouching ? "   [ĐANG NGỒI]" : "") +
            (GameInput.WalkToggled ? "   [ĐI BỘ]" : "") +
            "\nF7: kẻ địch tấn công [" + (TrainingDummy.AllAttacksOff ? "TẮT" : "BẬT") + "]", small);

        // ----- Thanh posture -----
        // Người chơi: giữa, phía dưới màn hình (có PlayerBarsHUD = thanh ảnh thật thì không vẽ 3 thanh OnGUI này)
        bool oldBars = !PlayerBarsHUD.Active;
        if (oldBars && player.PostureBar != null)
            DrawPostureBar(player.PostureBar, new Rect(Screen.width * 0.5f - 250 * s, Screen.height - 90 * s, 500 * s, 18 * s), s, "POSTURE");
        // Thanh máu người chơi: góc dưới bên trái
        var playerHp = player.GetComponent<Health>();
        if (oldBars && playerHp != null)
            DrawHealthBar(playerHp, new Rect(Screen.width * 0.5f - 250 * s, Screen.height - 66 * s, 500 * s, 22 * s), s, "HP");   // giữa màn hình, ngay dưới thanh posture (góc trái dưới dành cho thanh item)
        // Thanh mana: ngay dưới thanh máu
        var playerMana = player.GetComponent<Mana>();
        if (oldBars && playerMana != null)
            DrawManaBar(playerMana, new Rect(Screen.width * 0.5f - 250 * s, Screen.height - 40 * s, 500 * s, 16 * s), s);
        // Cường hóa đang có: chữ màu + số giây còn lại, ngay trên thanh posture
        var playerBuffs = player.GetComponent<PlayerBuffs>();
        if (playerBuffs != null && (playerBuffs.AttackTimeLeft > 0f || playerBuffs.DefenseTimeLeft > 0f))
        {
            var bs = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(15 * s), fontStyle = FontStyle.Bold };
            float bx = Screen.width * 0.5f - 250 * s, by = Screen.height - (oldBars ? 114 : 190) * s;   // thanh ảnh thật cao hơn → đẩy chữ lên
            if (playerBuffs.AttackTimeLeft > 0f)
            {
                bs.normal.textColor = new Color(1f, 0.35f, 0.2f);
                GUI.Label(new Rect(bx, by, 220 * s, 24 * s), "▲ CÔNG  " + Mathf.CeilToInt(playerBuffs.AttackTimeLeft) + "s", bs);
                bx += 150 * s;
            }
            if (playerBuffs.DefenseTimeLeft > 0f)
            {
                bs.normal.textColor = new Color(0.8f, 0.8f, 0.85f);
                GUI.Label(new Rect(bx, by, 220 * s, 24 * s), "■ THỦ  " + Mathf.CeilToInt(playerBuffs.DefenseTimeLeft) + "s", bs);
            }
        }

        // Kẻ địch: lơ lửng trên đầu (chỉ vẽ khi ở gần và đang ở trước camera)
        var cam = Camera.main;
        if (cam != null)
        {
            foreach (var enemy in FindObjectsByType<TrainingDummy>())
            {
                DrawAwareness(enemy, cam, s);
                if (enemy.PostureBar == null) continue;
                Vector3 head = enemy.transform.position + Vector3.up * 2.6f;
                Vector3 sp = cam.WorldToScreenPoint(head);
                if (sp.z <= 0f || Vector3.Distance(cam.transform.position, head) > 25f) continue;   // sau lưng camera / quá xa
                float w = 160 * s, h = 10 * s;
                // WorldToScreenPoint tính y từ DƯỚI lên, còn OnGUI tính y từ TRÊN xuống -> phải đảo lại
                DrawPostureBar(enemy.PostureBar, new Rect(sp.x - w * 0.5f, Screen.height - sp.y - h, w, h), s, enemy.name);
                // Thanh máu ngay dưới thanh posture
                var hp = enemy.GetComponent<Health>();
                if (hp != null) DrawHealthBar(hp, new Rect(sp.x - w * 0.5f, Screen.height - sp.y + 3 * s, w, h * 0.8f), s, null);
            }
        }

        // ----- Dấu khóa mục tiêu: chấm đỏ có viền trắng ở giữa thân mục tiêu -----
        var lockOn = player.GetComponent<LockOn>();
        if (cam != null && lockOn != null && lockOn.IsLocked)
        {
            Vector3 sp = cam.WorldToScreenPoint(lockOn.TargetPoint);
            if (sp.z > 0f)
            {
                float y = Screen.height - sp.y;
                Color old = GUI.color;
                float outer = 16 * s, inner = 10 * s;
                GUI.color = new Color(1f, 1f, 1f, 0.9f);
                GUI.DrawTexture(new Rect(sp.x - outer * 0.5f, y - outer * 0.5f, outer, outer), DotTexture);
                GUI.color = new Color(0.9f, 0.1f, 0.1f, 1f);
                GUI.DrawTexture(new Rect(sp.x - inner * 0.5f, y - inner * 0.5f, inner, inner), DotTexture);
                GUI.color = old;
            }
        }

        // ----- Gợi ý kết liễu / ám sát -----
        if (!player.IsDead)
        {
            string key = "[" + GameInput.DeathblowLabel + "]  ";   // F (bàn phím) hoặc X (tay cầm)
            string promptText = player.FindDeathblowTarget() != null ? key + "KẾT LIỄU"
                              : player.FindStealthKillTarget() != null ? key + "ÁM SÁT" : null;
            if (promptText != null)
            {
                var prompt = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(36 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                prompt.normal.textColor = new Color(1f, 0.25f, 0.2f);
                GUI.Label(new Rect(0, Screen.height * 0.62f, Screen.width, 60 * s), promptText, prompt);
            }
            // Gợi ý tương tác (tượng Phật, nhặt đồ...): trắng; không làm được thì xám kèm lý do
            else if (interactor != null && interactor.Current != null)
            {
                string reason = interactor.Current.BlockedReason(interactor);
                var prompt = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(32 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                prompt.normal.textColor = reason == null ? new Color(1f, 0.95f, 0.85f) : new Color(0.65f, 0.65f, 0.65f);
                string text = reason == null ? "[" + GameInput.InteractLabel + "]  " + interactor.Current.PromptText : reason;
                GUI.Label(new Rect(0, Screen.height * 0.64f, Screen.width, 60 * s), text, prompt);
            }
        }

        // ----- Màn hình chết ----- (chơi chung: ngã chờ cứu / ma thì NetworkPlayer vẽ màn hình riêng)
        if (player.ShowsDeathScreen)
        {
            DrawDeathScreen(s);
            return;
        }

        // Chữ kết quả to ở giữa phía trên, mờ dần trong 1 giây
        float age = Time.time - lastTime;
        if (age < 1f)
        {
            var big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(72 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            var c = lastColor; c.a = 1f - age;
            big.normal.textColor = c;
            GUI.Label(new Rect(0, Screen.height * 0.18f, Screen.width, 120 * s), lastText, big);
        }
    }

    // Hình tròn trắng (tự vẽ 1 lần, tô màu bằng GUI.color khi dùng)
    static Texture2D dotTexture;
    static Texture2D DotTexture
    {
        get
        {
            if (dotTexture != null) return dotTexture;
            const int n = 32;
            dotTexture = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // Khoảng cách tới tâm -> trong vòng tròn thì trắng đặc, mép thì mờ dần cho mịn
                    float d = new Vector2(x - n * 0.5f + 0.5f, y - n * 0.5f + 0.5f).magnitude;
                    dotTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(n * 0.5f - d)));
                }
            dotTexture.Apply();
            return dotTexture;
        }
    }

    // Dấu hiệu cảnh giác trên đầu quái (kiểu Ghost of Tsushima):
    //   "?" vàng + cột đầy dần = đang nghi ngờ (cột đầy = bị phát hiện)
    //   "!" đỏ = vừa phát hiện người chơi (hiện 2 giây rồi tắt)
    void DrawAwareness(TrainingDummy enemy, Camera cam, float s)
    {
        if (enemy.IsDead) return;
        bool justAlerted = enemy.IsAlerted && Time.time - enemy.AlertedAt < 2f;
        bool suspicious = !enemy.IsAlerted && enemy.Suspicion > 0f;
        if (!justAlerted && !suspicious) return;

        Vector3 head = enemy.transform.position + Vector3.up * 3.1f;
        Vector3 sp = cam.WorldToScreenPoint(head);
        if (sp.z <= 0f || Vector3.Distance(cam.transform.position, head) > 40f) return;

        float w = 34 * s, h = 46 * s;
        var r = new Rect(sp.x - w * 0.5f, Screen.height - sp.y - h, w, h);
        Color old = GUI.color;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(40 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

        if (justAlerted)
        {
            // Nảy lên một chút lúc vừa hiện cho bắt mắt
            float pop = 1f + Mathf.Max(0f, 0.4f - (Time.time - enemy.AlertedAt)) * 1.5f;
            style.fontSize = Mathf.RoundToInt(48 * s * pop);
            style.normal.textColor = new Color(1f, 0.15f, 0.1f);
            GUI.Label(new Rect(r.x - 20 * s, r.y - 20 * s, r.width + 40 * s, r.height + 20 * s), "!", style);
            return;
        }

        // Nền tối + cột màu dâng từ dưới lên theo mức nghi ngờ (vàng -> cam khi gần đầy)
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        float fill = r.height * Mathf.Clamp01(enemy.Suspicion);
        GUI.color = Color.Lerp(new Color(1f, 0.9f, 0.3f), new Color(1f, 0.45f, 0.1f), enemy.Suspicion);
        GUI.DrawTexture(new Rect(r.x, r.yMax - fill, r.width, fill), Texture2D.whiteTexture);
        GUI.color = old;
        style.normal.textColor = Color.white;
        GUI.Label(r, "?", style);
    }

    // Màn hình DEATH: nền tối mờ, chữ đỏ to, 2 nút Hồi sinh / Main Menu
    void DrawDeathScreen(float s)
    {
        // Hiện chuột để bấm nút
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = old;

        var title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(110 * s), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.75f, 0.08f, 0.08f);
        GUI.Label(new Rect(0, Screen.height * 0.28f, Screen.width, 160 * s), "DEATH", title);

        var btn = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(30 * s) };
        float w = 320 * s, h = 64 * s, x = Screen.width * 0.5f - w * 0.5f, y = Screen.height * 0.55f;
        if (GUI.Button(new Rect(x, y, w, h), GameInput.UsingGamepad ? "Hồi sinh  [A]" : "Hồi sinh", btn))
            Respawn();
        if (GUI.Button(new Rect(x, y + h + 20 * s, w, h), "Main Menu", btn))
            GameManager.Instance.ReturnToMainMenu();
    }

    // Vẽ thanh máu: nền tối, phần đỏ co từ phải sang trái. label = null thì không ghi chữ.
    static void DrawHealthBar(Health hp, Rect r, float s, string label)
    {
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = new Color(0.8f, 0.1f, 0.1f, 0.95f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(hp.Ratio), r.height), Texture2D.whiteTexture);
        GUI.color = old;
        if (label == null) return;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * s), alignment = TextAnchor.MiddleLeft };
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(r.x + 6 * s, r.y, r.width, r.height), label + "  " + Mathf.CeilToInt(hp.Current) + "/" + Mathf.RoundToInt(hp.maxHealth), style);
    }

    // Vẽ thanh mana: xanh dương, co từ phải sang trái. Vừa thiếu mana khi dùng kỹ năng thì nháy đỏ 0.6 giây.
    static void DrawManaBar(Mana m, Rect r, float s)
    {
        Color old = GUI.color;
        bool fail = Time.time - m.LastFailTime < 0.6f && Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;
        GUI.color = fail ? new Color(0.6f, 0f, 0f, 0.8f) : new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = new Color(0.2f, 0.45f, 1f, 0.95f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(m.Ratio), r.height), Texture2D.whiteTexture);
        GUI.color = old;
        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13 * s), alignment = TextAnchor.MiddleLeft };
        style.normal.textColor = Color.white;
        GUI.Label(new Rect(r.x + 6 * s, r.y, r.width, r.height), "MANA  " + Mathf.FloorToInt(m.Current) + "/" + Mathf.RoundToInt(m.maxMana), style);
    }

    // Vẽ một thanh posture: nền tối, phần còn lại co từ hai bên vào giữa (giống Sekiro),
    // màu vàng khi còn nhiều, đỏ dần khi sắp vỡ thế. Vỡ thế thì nhấp nháy chữ "VỠ THẾ".
    static void DrawPostureBar(Posture p, Rect r, float s, string label)
    {
        Color old = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);

        float ratio = Mathf.Clamp01(p.Ratio);
        float fillW = r.width * ratio;
        GUI.color = p.IsBroken
            ? new Color(0.6f, 0.6f, 0.6f, 0.9f)                                    // đang choáng: xám, đang hồi lại
            : Color.Lerp(new Color(1f, 0.15f, 0.1f), new Color(1f, 0.85f, 0.2f), ratio);
        GUI.DrawTexture(new Rect(r.center.x - fillW * 0.5f, r.y, fillW, r.height), Texture2D.whiteTexture);
        GUI.color = old;

        var style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(16 * s), alignment = TextAnchor.LowerCenter };
        style.normal.textColor = Color.white;
        string text = label + "  " + Mathf.CeilToInt(p.Current) + "/" + Mathf.RoundToInt(p.maxPosture);
        if (p.IsBroken && Mathf.Repeat(Time.time, 0.5f) < 0.3f) { text = "VỠ THẾ"; style.normal.textColor = new Color(1f, 0.3f, 0.3f); }
        GUI.Label(new Rect(r.x - 50 * s, r.y - 24 * s, r.width + 100 * s, 22 * s), text, style);
    }
}
