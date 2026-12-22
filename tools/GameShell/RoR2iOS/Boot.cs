// Khởi động bản iOS: gắn móc vào RoR2.PlatformSystems (do R2Patcher chèn) để thay EOS bằng hệ thống chơi offline,
// lưu hồ sơ vào Documents, và cho Addressables đọc bundle từ Documents nếu có.
// Quyền DLC: entitlementsSystem = null -> không mở DLC. Chưa có cách chứng minh sở hữu hợp lệ trên iOS; KHÔNG giả lập.
using System;
using System.IO;
using Path = System.IO.Path;
using RoR2;
using RoR2.Networking;
using Assets.RoR2.Scripts.Platform;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.ResourceLocations;
using Zio.FileSystems;

namespace RoR2iOS
{
    public static class Boot
    {
        // Bundle đặt ở Documents/<BundleFolder>/<tên>.bundle (người dùng chép một lần). Nếu trong app có bản vá riêng
        // (Data/Raw/aa/StandaloneWindows64/<tên>.bundle) thì ưu tiên bản trong app trước rồi mới lấy phần còn lại ở Documents.
        public const string BundleFolder = "RoR2Bundles";
        static string bundleDir;
        static bool useBundleDir;
        static string appBundleDir;
        static System.Collections.Generic.HashSet<string> appBundles;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            // Debug.Log của Unity kèm cả stack: log v12 dài 106.651 dòng, gần hết là stack của dòng "bundle". Lỗi và exception vẫn giữ stack.
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            // Thư mục hiện hành trên iOS là "/" (chỉ đọc). ModLoader của game tạo "<thư mục hiện hành>/Mods" trong hàm khởi tạo
            // tĩnh; đo trên iPhone (shell-v7): UnauthorizedAccessException "/Mods", khởi động dừng ở 4%. Chuyển vào Library của app.
            var work = Path.Combine(Path.GetDirectoryName(Application.persistentDataPath), "Library", "RoR2");
            Directory.CreateDirectory(work);
            Environment.CurrentDirectory = work;
            Debug.Log("[R2] thu muc hien hanh: " + Environment.CurrentDirectory);
            PlatformSystems.iosHook = Hook;
            ContentFilter.Install();
            FindBundleDir();
            Addressables.InternalIdTransformFunc = Redirect;
            // Texture 1/2 cạnh (= lệnh master_texture_limit 1 của game): v12 còn 126 MB texture so với 361 MB của v10 ở cùng mốc.
            // Sau khi game đọc config, DefaultSettings đặt lại một lần rồi lưu; từ đó người chơi đổi được trong cài đặt.
            QualitySettings.masterTextureLimit = 1;
            // Shader: đo trên PC, 280 shader game nạp lúc khởi động giải nén ra 362 MB (blob chia đoạn <= 8 MiB); log v10:
            // bước "Shader Loading" tăng RAM ~410 MB. Giữ tối đa 1 đoạn giải nén mỗi shader, đoạn khác giải nén khi cần.
            Shader.maximumChunksOverride = 1;
            Debug.Log("[R2] masterTextureLimit = 1, Shader.maximumChunksOverride = 1");
            DefaultSettings.Install();
            MemProbe.Install();
            Debug.Log("[R2] da gan moc iOS");
        }

        // Bundle ở Documents: thư mục RoR2Bundles do app Tệp giải nén RoR2Bundles.zip (goi_du_lieu.py). Nếu tên trùng, app Tệp
        // đặt "RoR2Bundles 2": chọn thư mục RoR2Bundles* có nhiều .bundle nhất. Đủ bundle thì xóa zip đã giải nén cho đỡ 2,6 GB.
        public const int ExpectedBundles = 1723;
        static void FindBundleDir()
        {
            appBundleDir = Path.Combine(Application.streamingAssetsPath, "aa", "StandaloneWindows64");
            if (Directory.Exists(appBundleDir))
            {
                var inApp = Directory.GetFiles(appBundleDir, "*.bundle");
                if (inApp.Length > 0)
                {
                    appBundles = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                    foreach (var f in inApp) appBundles.Add(Path.GetFileName(f));
                    Debug.Log($"[R2] bundle trong app (uu tien): {appBundles.Count} file");
                }
            }
            var docs = Application.persistentDataPath;
            int best = 0;
            foreach (var d in Directory.GetDirectories(docs, BundleFolder + "*"))
            {
                int n = Directory.GetFiles(d, "*.bundle").Length;
                if (n > best) { best = n; bundleDir = d; }
            }
            useBundleDir = best > 0;
            if (!useBundleDir) { Debug.Log("[R2] khong co Documents/" + BundleFolder + ", bundle doc trong app"); return; }
            Debug.Log($"[R2] bundle doc tu {bundleDir}: {best}/{ExpectedBundles} file");
            if (best < ExpectedBundles) Debug.LogError("[R2] THIEU BUNDLE trong " + bundleDir + ": giai nen chua xong hoac thieu file");
            var zip = Path.Combine(docs, BundleFolder + ".zip");
            if (best >= ExpectedBundles && File.Exists(zip))
            {
                // Zip không nén (goi_du_lieu.py), nên tổng cỡ bundle phải xấp xỉ cỡ zip; phần dư là tên file và mục lục (< 600 byte/file).
                long sum = 0;
                foreach (var f in Directory.GetFiles(bundleDir, "*.bundle")) sum += new FileInfo(f).Length;
                long extra = new FileInfo(zip).Length - sum;
                if (extra < 0 || extra > best * 600L) { Debug.LogError($"[R2] GIU LAI zip: bundle {sum} byte khong khop zip (lech {extra}), co the giai nen loi"); return; }
                try { File.Delete(zip); Debug.Log("[R2] da xoa " + zip + " (da giai nen du)"); }
                catch (Exception e) { Debug.Log("[R2] khong xoa duoc zip: " + e.Message); }
            }
        }

        // InternalId trên iOS có dạng ".../Data/Raw/aa\StandaloneWindows64\x.bundle" (catalog dùng '\'; đo trong log v10),
        // nên Path.GetFileName trên iOS không tách được: tự cắt sau '/' hoặc '\' cuối.
        static string Redirect(IResourceLocation loc)
        {
            var id = loc.InternalId;
            MemProbe.OnLocation(loc, id);
            if (id != null && id.EndsWith(".bundle", StringComparison.Ordinal))
            {
                var name = id.Substring(Math.Max(id.LastIndexOf('/'), id.LastIndexOf('\\')) + 1);
                if (appBundles != null && appBundles.Contains(name))
                    return Path.Combine(appBundleDir, name);
                if (useBundleDir)
                {
                    var p = Path.Combine(bundleDir, name);
                    if (File.Exists(p)) return p;
                }
            }
            return id;
        }

        static bool Hook(string name, object arg)
        {
            try
            {
                switch (name)
                {
                    case "Init": InitPlatform(); return true;
                    case "InitNetworkManagerSystem": InitNetwork((GameObject)arg); return true;
                }
            }
            catch (Exception e) { Debug.LogError("[R2] moc " + name + " loi: " + e); throw; }
            return false;
        }

        // Giống PlatformSystems.Init của game, thay các lớp EOS bằng lớp offline.
        static void InitPlatform()
        {
            Debug.Log("[R2] PlatformSystems.Init ban iOS (offline)");
            var phys = new PhysicalFileSystem();
            RoR2Application.cloudStorage = new SubFileSystem(phys, phys.ConvertPathFromInternal(Application.persistentDataPath));
            // RoR2Application.fileSystem gốc trỏ vào <app>/Data (chỉ đọc trên iOS), nhưng game ghi vào đó: Config/config.cfg,
            // RunReports/History (Morgue), bad_profiles.log. Thay bằng Library/RoR2/data; mỗi lần mở chép lại các file
            // Config của game (game không có config.cfg nên cài đặt người chơi lưu không bị đè).
            var data = Path.Combine(Environment.CurrentDirectory, "data");
            var cfgSrc = Path.Combine(Application.dataPath, "Config");
            var cfgDst = Path.Combine(data, "Config");
            Directory.CreateDirectory(cfgDst);
            int n = 0;
            foreach (var f in Directory.GetFiles(cfgSrc)) { File.Copy(f, Path.Combine(cfgDst, Path.GetFileName(f)), true); n++; }
            var prop = typeof(RoR2Application).GetProperty("fileSystem", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            prop.SetValue(null, new SubFileSystem(phys, phys.ConvertPathFromInternal(data)));
            Debug.Log("[R2] fileSystem -> " + data + ", chep " + n + " file Config");
            PlatformSystems.platformStrings = new[] { "pc" };
            PlatformSystems.platformManager = new PlatformManager();
            PlatformSystems.userManager = new UserManagerDummy();
            PlatformSystems.textDataManager = new StreamingAssetsTextDataManager();
            PlatformSystems.saveSystem = new SaveSystemIOS();
            PlatformSystems.achievementSystem = new AchievementSystemIOS();
            PlatformSystems.lobbyManager = new LobbyManagerIOS();
            PlatformSystems.statManager = null;
            PlatformSystems.friendsManager = null;
            PlatformSystems.entitlementsSystem = null;
            PlatformSystems.activityManager = new ActivityManager();
            PlatformSystems.activityManager.Initialize();
            PlatformSystems.saveSystem.InitializeSaveSystem();
            UserProfile.GenerateSaveFieldFunctions();
            RoR2Application.onUpdate += PlatformSystems.saveSystem.StaticUpdate;
            RoR2Application.onShutDown = (Action)Delegate.Combine(RoR2Application.onShutDown, new Action(() =>
            {
                PlatformSystems.saveSystem.Shutdown();
                PlatformSystems.lobbyManager.Shutdown();
            }));
            Debug.Log("[R2] luu ho so tai " + Application.persistentDataPath);
        }

        static void InitNetwork(GameObject go)
        {
            if (go.GetComponent<NetworkManagerSystem>() != null) return;
            var nm = go.AddComponent<NetworkManagerSystemIOS>();
            PlatformSystems.networkManager = nm;
            var cfg = go.GetComponent<NetworkManagerConfiguration>();
            if (cfg == null) { Debug.LogError("Missing NetworkManagerConfiguration on NetworkManagerPrefab"); return; }
            nm.Init(cfg);
            Debug.Log("[R2] NetworkManagerSystemIOS san sang");
        }
    }

    public class SaveSystemIOS : SaveSystemSteam
    {
        public override string GetPlatformUsernameOrDefault(string defaultName) => defaultName;
    }

    public class AchievementSystemIOS : AchievementSystem
    {
        public override void AddAchievement(string achievementName) { }
    }
}
