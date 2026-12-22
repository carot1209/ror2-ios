// Giảm RAM khi nạp nội dung: không nạp phần nặng của các gói DLC, và giữ cho game chạy tiếp khi thiếu phần đó.
// Vì sao: shell-v12 hết RAM (2.339 MB) lúc nạp nội dung. Đo trên PC (dò tham chiếu trong bundle, khớp số texture/mesh của log v12):
// nạp hết = 83.800 GameObject, texture 182 MB, mesh 142 MB; bỏ các loại dưới đây của DLC = 28.500 GameObject, 93 MB, 63 MB.
// DLC vốn không mở được trên iOS (entitlementsSystem = null, xem Boot.cs); file này chỉ bớt thứ phải nạp, không mở khóa gì.
// Vật phẩm, buff, trang bị, elite, kỹ năng, màn chơi, nhạc... của DLC vẫn nạp: code game đọc DLC*Content.Items/Buffs ở khắp nơi.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using RoR2;
using RoR2.ContentManagement;
using UnityEngine;

namespace RoR2iOS
{
    public static class ContentFilter
    {
        // Nhãn Addressables (RoR2.ContentManagement.AddressablesLabels).
        static readonly HashSet<string> heavy = new HashSet<string>
        {
            "CharacterBody", "CharacterMaster", "Projectile", "NetworkedObject", "GameMode", "SurvivorDef", "DroneDef", "EntityStateConfiguration"
        };
        static int skipped;

        public static void Install()
        {
            PlatformSystems.iosLoadType = AllowType;
            PlatformSystems.iosInvoke = SafeInvoke;
            ContentManager.onContentPacksAssigned += packs =>
            {
                try { FillMissingBodies(); }
                catch (Exception e) { LogFailure("FillMissingBodies", e); }
            };
        }

        static bool AllowType(string label, object pack)
        {
            var id = ((ContentPack)pack).identifier;
            if (!id.StartsWith("RoR2.DLC", StringComparison.Ordinal) || !heavy.Contains(label)) return true;
            skipped++;
            return false;
        }

        // Code game so sánh "x.bodyIndex == DLC4Content.BodyPrefabs.ReaperBody.bodyIndex" ở nhiều chỗ, kể cả với quái của bản gốc:
        // trường null sẽ gây NullReferenceException. Điền thân giả (không hoạt động) có bodyIndex âm, mỗi thân một số riêng (có chỗ dùng
        // làm khóa Dictionary) và khác BodyIndex.None (-1) để không bao giờ trùng với thân thật hay "không có thân".
        // CapsuleCollider: MimicController.Init đọc của MimicBody.
        static void FillMissingBodies()
        {
            var root = new GameObject("R2BodyGia");
            root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(root);
            int n = 0;
            foreach (var t in new[] { typeof(DLC1Content.BodyPrefabs), typeof(DLC2Content.BodyPrefabs), typeof(DLC3Content.BodyPrefabs), typeof(DLC4Content.BodyPrefabs) })
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Static))
                {
                    if (f.FieldType != typeof(CharacterBody) || (CharacterBody)f.GetValue(null)) continue;
                    var go = new GameObject("R2BodyGia_" + f.Name);
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<CapsuleCollider>();
                    var body = go.AddComponent<CharacterBody>();
                    body.bodyIndex = (BodyIndex)(-2 - n);
                    f.SetValue(null, body);
                    n++;
                }
            Debug.Log($"[R2] loc DLC: bo {skipped} nhom noi dung nang, dien {n} than gia; than that {ContentManager.bodyPrefabs.Length}, vat pham {ContentManager.itemDefs.Length}, buff {ContentManager.buffDefs.Length}");
        }

        // Gọi một hàm khởi tạo của game. Bản gốc: một exception làm chết coroutine InitializeGameRoutine, màn tải đứng mãi.
        // Ở đây ghi lỗi kèm tên hàm rồi đi tiếp, để một lần chạy trên máy lộ hết lỗi. Mọi lỗi đều vào log dưới "KHOI TAO LOI".
        static object SafeInvoke(object target, object unused)
        {
            var action = target as Action;
            var method = action != null ? action.Method : (MethodBase)target;
            var name = method.DeclaringType + "." + method.Name;
            try
            {
                if (action != null) { action(); return null; }
                var r = method.Invoke(null, Array.Empty<object>());
                return r is IEnumerator e ? new SafeEnumerator(e, name) : r;
            }
            catch (Exception e) { LogFailure(name, e); return null; }
        }

        static void LogFailure(string name, Exception e)
        {
            Debug.LogError("[R2] KHOI TAO LOI " + name + ": " + (e is TargetInvocationException && e.InnerException != null ? e.InnerException : e));
        }

        class SafeEnumerator : IEnumerator
        {
            readonly IEnumerator inner;
            readonly string name;
            public SafeEnumerator(IEnumerator inner, string name) { this.inner = inner; this.name = name; }
            public object Current => inner.Current is IEnumerator e ? new SafeEnumerator(e, name) : inner.Current;
            public bool MoveNext()
            {
                try { return inner.MoveNext(); }
                catch (Exception e) { LogFailure(name, e); return false; }
            }
            public void Reset() => inner.Reset();
        }
    }
}
