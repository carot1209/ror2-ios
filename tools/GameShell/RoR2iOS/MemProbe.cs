// Đo RAM khi game nạp nội dung, để biết phải giảm cái gì (texture, mesh, hay bundle nào).
// Vì sao cần: shell-v9 trên iPhone 11 Pro Max hết RAM (2.299 MB) trong LoadGameContent; con số tổng không nói được thành phần.
// Ghi vào log ([R2] ...):
//   - "bundle #n <tên>" mỗi khi Addressables mở một bundle (qua InternalIdTransformFunc), kèm thời gian.
//   - "nap: ..." mỗi 3 giây trong 3 phút đầu và khi iOS báo thiếu RAM: số và cỡ ước tính của texture/mesh đang nạp.
// Cỡ texture tính theo định dạng và số mip thật sự giữ (bỏ masterTextureLimit mip đầu); mesh theo stride x số đỉnh + chỉ số.
// Chỉ đọc, không đổi gì trong game.
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace RoR2iOS
{
    public class MemProbe : MonoBehaviour
    {
        static int bundleCount;
        static readonly System.Collections.Generic.HashSet<string> seen = new System.Collections.Generic.HashSet<string>();
        static int lowMemoryReports;
        const double MB = 1048576.0;

        public static void Install()
        {
            var go = new GameObject("R2MemProbe");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<MemProbe>();
            Application.lowMemory += () =>
            {
                if (lowMemoryReports++ < 3) Report("iOS bao thieu RAM");
            };
        }

        // Gọi từ Boot.Transform cho mọi vị trí Addressables trước khi mở.
        public static void OnLocation(IResourceLocation loc, string id)
        {
            if (id == null || !id.EndsWith(".bundle", StringComparison.Ordinal)) return;
            // Addressables hỏi đường dẫn hai lần cho mỗi bundle (tính cỡ, rồi mở): chỉ đếm lần đầu. Log trước v13 vì thế đếm gấp đôi.
            var name = id.Substring(Math.Max(id.LastIndexOf('/'), id.LastIndexOf('\\')) + 1);
            if (!seen.Add(name)) return;
            bundleCount++;
            Debug.Log($"[R2] bundle #{bundleCount} t={Time.realtimeSinceStartup:F1} {name}");
        }

        static System.Reflection.FieldInfo pctField = typeof(RoR2.RoR2Application).GetField("loadGameContentPercentage",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static string Percent()
        {
            var app = RoR2.RoR2Application.instance;
            return app != null && pctField != null ? pctField.GetValue(app) + "%" : "?";
        }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void r2_swap_phase(int phase);
#else
        static void r2_swap_phase(int phase) { }
#endif
        // Báo cho RoR2Swap.m: nạp nội dung xong thì thôi đẩy bộ nhớ của luồng chính sang file (dễ khựng khi chơi).
        IEnumerator WatchLoad()
        {
            while (!RoR2.RoR2Application.loadFinished) yield return null;
            Report("nap xong");
            r2_swap_phase(0);
        }

        IEnumerator Start()
        {
            StartCoroutine(WatchLoad());
            var wait = new WaitForSecondsRealtime(3f);
            while (Time.realtimeSinceStartup < 180f)
            {
                yield return wait;
                Report("dinh ky");
            }
        }

        static void Report(string why)
        {
            try
            {
                int limit = QualitySettings.masterTextureLimit;
                long texBytes = 0; int texN = 0;
                foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
                {
                    texN++;
                    texBytes += TextureBytes(t.width, t.height, t.mipmapCount, t.graphicsFormat, limit, 1);
                }
                foreach (var t in Resources.FindObjectsOfTypeAll<Cubemap>())
                {
                    texN++;
                    texBytes += TextureBytes(t.width, t.height, t.mipmapCount, t.graphicsFormat, limit, 6);
                }
                long meshBytes = 0, meshReadable = 0; int meshN = 0;
                foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>())
                {
                    meshN++;
                    long b = 0;
                    for (int s = 0; s < m.vertexBufferCount; s++) b += (long)m.GetVertexBufferStride(s) * m.vertexCount;
                    long idx = 0;
                    for (int sm = 0; sm < m.subMeshCount; sm++) idx += m.GetIndexCount(sm);
                    b += idx * (m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 ? 4 : 2);
                    meshBytes += b;
                    if (m.isReadable) meshReadable += b;
                }
                int clips = Resources.FindObjectsOfTypeAll<AnimationClip>().Length;
                int gos = Resources.FindObjectsOfTypeAll<GameObject>().Length;
                Debug.Log($"[R2] nap ({why}) t={Time.realtimeSinceStartup:F1}: noi dung {Percent()}, bundle {bundleCount}, texture {texN} = {texBytes / MB:F0} MB (bo {limit} mip), " +
                          $"mesh {meshN} = {meshBytes / MB:F0} MB (doc duoc {meshReadable / MB:F0}), clip {clips}, GameObject {gos}");
            }
            catch (Exception e) { Debug.Log("[R2] MemProbe loi: " + e.Message); }
        }

        static long TextureBytes(int w, int h, int mips, GraphicsFormat f, int skip, int faces)
        {
            if (mips <= 0) mips = 1;
            int first = Math.Min(skip, mips - 1);
            long sum = 0;
            for (int i = first; i < mips; i++)
                sum += GraphicsFormatUtility.ComputeMipmapSize(Math.Max(1, w >> i), Math.Max(1, h >> i), f);
            return sum * faces;
        }
    }
}
