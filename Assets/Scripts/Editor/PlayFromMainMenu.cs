// Script này CHỈ chạy trong Unity Editor (nằm trong thư mục "Editor"), không có trong bản build.
using UnityEditor;
using UnityEditor.SceneManagement;

/// <summary>
/// Bấm Play trong Editor thì luôn bắt đầu từ scene MainMenu, giống như khi mở bản build,
/// dù bạn đang mở scene nào để chỉnh sửa. Khi dừng Play, Unity tự quay lại scene bạn đang mở.
/// Bật/tắt bằng menu: Tools > Play From Main Menu.
/// </summary>
// [InitializeOnLoad] = Unity tự chạy hàm khởi tạo (static constructor) mỗi khi mở Editor
// hoặc biên dịch lại script.
[InitializeOnLoad]
public static class PlayFromMainMenu
{
    const string MenuPath = "Tools/Play From Main Menu";
    const string PrefKey = "Sekiro2.PlayFromMainMenu";   // Lưu lựa chọn bật/tắt trong cài đặt của Editor
    const string ScenePath = "Assets/Scenes/MainMenu.unity";

    static PlayFromMainMenu()
    {
        Apply();
        // Chạy lại một lần nữa khi Editor rảnh, phòng trường hợp lúc vừa mở project asset chưa load kịp
        EditorApplication.delayCall += Apply;
    }

    static bool Enabled
    {
        get => EditorPrefs.GetBool(PrefKey, true);   // mặc định là bật
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    static void Apply()
    {
        // playModeStartScene = scene Unity sẽ load đầu tiên khi bấm Play. null = scene đang mở.
        EditorSceneManager.playModeStartScene = Enabled
            ? AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)
            : null;
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        Enabled = !Enabled;
        Apply();
    }

    // Hiện dấu tick trước tên menu khi đang bật
    [MenuItem(MenuPath, true)]
    static bool ToggleValidate()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }
}
