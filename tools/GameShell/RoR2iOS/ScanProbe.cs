// Dò lỗi: bản shell-v5 dừng ngay sau dòng "SCANNING ASSEMBLIES" (game quét attribute của mọi kiểu và thành viên
// bằng reflection), không có dòng lỗi nào. ScanProbe làm cùng việc đó TRƯỚC game, ghi tên assembly, kiểu và
// thành viên ra Documents/ror2_scan.txt, xả file sau từng dòng. App sập ở đâu thì dòng cuối của file chỉ ra chỗ đó.
// Chỉ đọc, không đăng ký gì. Bỏ đi khi đã tìm ra lỗi.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using HG.Reflection;
using UnityEngine;
using Path = System.IO.Path;

namespace RoR2iOS
{
    static class ScanProbe
    {
        public static void Run()
        {
            var path = Path.Combine(Application.persistentDataPath, "ror2_scan.txt");
            using var w = new StreamWriter(path, false) { AutoFlush = true };
            var all = Stopwatch.StartNew();
            int nAsm = 0, nType = 0, nMem = 0, nAttr = 0;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t0 = all.ElapsedMilliseconds;
                w.WriteLine("ASM " + asm.FullName);
                try
                {
                    if (asm.GetCustomAttribute<SearchableAttribute.OptInAttribute>() == null) continue;
                    nAsm++;
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException e) { w.WriteLine("  GetTypes loi: " + e.Message); types = e.Types ?? Array.Empty<Type>(); }
                    w.WriteLine("  " + types.Length + " kieu");
                    foreach (var t in types)
                    {
                        if (t == null) continue;
                        nType++;
                        w.WriteLine("  T " + t.FullName);
                        try
                        {
                            nAttr += Count(t.GetCustomAttributes<SearchableAttribute>(false));
                            foreach (var m in t.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                            {
                                nMem++;
                                w.Write("    M " + m.Name);
                                nAttr += Count(m.GetCustomAttributes<SearchableAttribute>(false));
                                w.WriteLine();
                            }
                        }
                        catch (Exception e) { w.WriteLine("    LOI " + e.GetType().Name + ": " + e.Message); }
                    }
                }
                catch (Exception e) { w.WriteLine("  LOI " + e.GetType().Name + ": " + e.Message); }
                w.WriteLine($"  xong {all.ElapsedMilliseconds - t0} ms");
            }
            var msg = $"[R2] ScanProbe xong: {nAsm} assembly, {nType} kieu, {nMem} thanh vien, {nAttr} attribute, {all.ElapsedMilliseconds} ms";
            w.WriteLine(msg);
            UnityEngine.Debug.Log(msg);
        }

        static int Count(System.Collections.Generic.IEnumerable<SearchableAttribute> a)
        {
            int n = 0;
            foreach (var _ in a) n++;
            return n;
        }
    }
}
