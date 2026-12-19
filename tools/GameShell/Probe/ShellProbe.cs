// Gắn vào scene của GameShell để ghi log trên iPhone: code game có thật sự nạp được không.
// Chỉ dùng reflection, không tham chiếu trực tiếp DLL game, để assembly này không phụ thuộc gì.
// Phải là component có trong scene: Unity bỏ asmdef không có component nào khỏi ScriptingAssemblies.json,
// và lúc chạy chỉ nạp assembly có tên trong đó (bài học Valheim, HANDOFF Valheim ca 7).
using System; using System.Linq; using UnityEngine;
public class ShellProbe : MonoBehaviour
{
    void Start()
    {
        foreach (var n in new[] { "RoR2.RoR2Application, RoR2", "RoR2.CharacterBody, RoR2", "Rewired.ReInput, Rewired_Core", "AkSoundEngine, AK.Wwise.Unity.API", "Epic.OnlineServices.Platform.PlatformInterface, EOS" })
        {
            var t = Type.GetType(n);
            Debug.Log("[R2] kieu " + n + ": " + (t == null ? "KHONG" : "CO, " + t.GetMethods().Length + " ham"));
        }
        var asm = AppDomain.CurrentDomain.GetAssemblies();
        var ror2 = asm.FirstOrDefault(a => a.GetName().Name == "RoR2");
        Debug.Log("[R2] assembly da nap: " + asm.Length + ", so kieu trong RoR2: " + (ror2 == null ? -1 : ror2.GetTypes().Length));
        // Một phép gọi thật vào code game (hàm tĩnh thuần C#, không cần dữ liệu hay thư viện native).
        try { Debug.Log("[R2] goi thu RoR2: HGMath.Clamp(5,0,3) = " + Type.GetType("HGMath, RoR2")?.GetMethod("Clamp", new[] { typeof(int), typeof(int), typeof(int) })?.Invoke(null, new object[] { 5, 0, 3 })); }
        catch (Exception e) { Debug.Log("[R2] goi thu RoR2 LOI: " + e); }
        Debug.Log("[R2] man hinh " + Screen.width + "x" + Screen.height + ", do hoa " + SystemInfo.graphicsDeviceType + ", RAM he thong " + SystemInfo.systemMemorySize + " MB");
    }
}
