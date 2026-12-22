// Cài đặt đồ họa mặc định cho iPhone, đặt qua ConVar của game ngay khi Console đọc config xong (trước LoadGameContent).
//  - master_texture_limit 1: chỉ đặt MỘT lần rồi cho game lưu config; sau đó người chơi đổi trong cài đặt thì giữ nguyên.
//    (Log v10: config.cfg của bản trước đưa giá trị về 0, nên đặt ở Boot là không đủ.)
//  - pp_ao 0: luôn tắt. AO MultiScaleVO cần compute shader chưa chuyển sang Metal; log v12: "Kernel 'MultiScaleVODownsample1' not found".
using System;
using System.IO;
using UnityEngine;

namespace RoR2iOS
{
    public class DefaultSettings : MonoBehaviour
    {
        public static void Install()
        {
            var go = new GameObject("R2DefaultSettings");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<DefaultSettings>();
        }

        void Update()
        {
            if (!RoR2.Console.loadingIsComplete) return;
            enabled = false;
            try
            {
                Set("pp_ao", "0");
                // Tên có số: muốn áp lại mặc định ở bản sau thì tăng số.
                var mark = Path.Combine(Environment.CurrentDirectory, "mac_dinh_1.txt");
                if (!File.Exists(mark))
                {
                    Set("master_texture_limit", "1");
                    RoR2.Console.instance.SaveArchiveConVars();
                    File.WriteAllText(mark, "1");
                }
                Debug.Log("[R2] cai dat: masterTextureLimit = " + QualitySettings.masterTextureLimit);
            }
            catch (Exception e) { Debug.LogError("[R2] DefaultSettings loi: " + e); }
        }

        static void Set(string name, string value)
        {
            var v = RoR2.Console.instance.FindConVar(name);
            if (v == null) { Debug.LogError("[R2] khong thay convar " + name); return; }
            var old = v.GetString();
            v.AttemptSetString(value);
            Debug.Log($"[R2] {name}: {old} -> {v.GetString()}");
        }
    }
}
