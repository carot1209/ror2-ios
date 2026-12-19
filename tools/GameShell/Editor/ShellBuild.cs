// Project rỗng chứa đủ 56 DLL dựng sẵn của RoR2, để đo xem IL2CPP có dịch được toàn bộ code game cho iOS không.
// Chưa có scene hay asset nào của game: đây chỉ là phép thử phần code (giai đoạn D trong HANDOFF).
// Gọi: Unity.exe -batchmode -quit -buildTarget iOS -projectPath .../GameShell -executeMethod ShellBuild.IOS -logFile .../out/shell_ios.log
// Riêng tệp asmdef, vì project đã có Assembly-CSharp.dll của game; script thường sẽ sinh Assembly-CSharp thứ hai trùng tên.
using UnityEditor; using UnityEditor.Build.Reporting; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.Rendering;
public static class ShellBuild
{
    public static void IOS()
    {
        var s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
        new GameObject("cam").AddComponent<Camera>();
        // ShellProbe: ghi log xác nhận code game nạp được trên máy (Assets/Probe). Tìm bằng tên để asmdef Editor không phải tham chiếu nó.
        var probe = System.Type.GetType("ShellProbe, ShellProbe");
        if (probe != null) new GameObject("probe").AddComponent(probe);
        Debug.Log("[SHELL] ShellProbe: " + (probe != null));
        EditorSceneManager.SaveScene(s, "Assets/Main.unity");
        AssetDatabase.Refresh();
        var g = BuildTargetGroup.iOS;
        PlayerSettings.companyName = "local"; PlayerSettings.productName = "RoR2Shell";
        PlayerSettings.SetApplicationIdentifier(g, "local.ror2shell.ios");
        PlayerSettings.SetScriptingBackend(g, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetArchitecture(g, 1);
        // Minimal là mức thấp nhất IL2CPP cho phép; link.xml giữ phần còn lại của DLL game.
        PlayerSettings.SetManagedStrippingLevel(g, ManagedStrippingLevel.Minimal);
        PlayerSettings.stripEngineCode = false;
        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.appleEnableAutomaticSigning = false;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.statusBarHidden = true;
        PlayerSettings.iOS.requiresFullScreen = true;
        var r = BuildPipeline.BuildPlayer(new[] { "Assets/Main.unity" }, "Build/ios", BuildTarget.iOS, BuildOptions.None);
        Debug.Log("[SHELL] " + r.summary.result + " loi=" + r.summary.totalErrors + " canh_bao=" + r.summary.totalWarnings + " giay=" + (int)r.summary.totalTime.TotalSeconds);
        if (r.summary.result != BuildResult.Succeeded) EditorApplication.Exit(3);
#if UNITY_IOS
        // Hiện thư mục app trong app Tệp, để người dùng lấy được ror2_log.txt.
        var pp = "Build/ios/Info.plist"; var d = new UnityEditor.iOS.Xcode.PlistDocument(); d.ReadFromFile(pp);
        d.root.SetBoolean("UIFileSharingEnabled", true); d.root.SetBoolean("LSSupportsOpeningDocumentsInPlace", true); d.WriteToFile(pp);
        Debug.Log("[SHELL] plist OK");
#endif
    }
}
