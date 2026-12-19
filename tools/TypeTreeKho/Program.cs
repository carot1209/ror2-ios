// Gom type tree cho các file dữ liệu KHÔNG có type tree của bản PC (globalgamemanagers, *.assets, level0),
// lấy từ chính các bundle của game: cùng Unity 2021.3.45f2, và mỗi loại được khớp đúng bằng hash 16 byte
// mà file dữ liệu tự ghi (TypeHash), nên không phải đoán cấu trúc.
// Gọi: dotnet run -c Release -- <thư mục Data của game> <file kho ra>
//   In: loại nào của file dữ liệu đã có type tree, loại nào chưa. Kho ra là một file serialized chỉ chứa metadata
//   (các TypeTreeType tìm được) để công cụ sau đọc lại bằng AssetsTools.
using AssetsTools.NET; using AssetsTools.NET.Extra;
string data = args[0], outp = Path.GetFullPath(args[1]);
if (outp.Contains("Epic Games", StringComparison.OrdinalIgnoreCase)) { Console.Error.WriteLine("Tu choi ghi vao thu muc game"); return 2; }
string Key(int cid, Hash128 h, ushort si) => cid == 114 ? $"114:{h}" : $"{cid}:{h}";
var am = new AssetsManager();
var need = new Dictionary<string, (int cid, string files)>();
foreach (var n in new[] { "globalgamemanagers", "globalgamemanagers.assets", "level0", "resources.assets", "sharedassets0.assets" })
{
    var f = am.LoadAssetsFile(Path.Combine(data, n), false);
    foreach (var t in f.file.Metadata.TypeTreeTypes)
    {
        var h = t.TypeId == 114 ? t.ScriptIdHash : t.TypeHash; var k = Key(t.TypeId, h, t.ScriptTypeIndex);
        need[k] = (t.TypeId, need.TryGetValue(k, out var o) ? o.files + "," + n : n);
    }
}
Console.WriteLine($"can {need.Count} loai");
var found = new Dictionary<string, TypeTreeType>();
var bundles = Directory.GetFiles(Path.Combine(data, "StreamingAssets"), "*.bundle", SearchOption.AllDirectories).OrderBy(p => new FileInfo(p).Length).ToList();
int scanned = 0;
foreach (var bp in bundles)
{
    if (found.Count == need.Count) break;
    var b = am.LoadBundleFile(bp, true); scanned++;
    var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
    for (int k = 0; k < dirs.Count; k++)
    {
        // .resS/.resource bị IsAssetsFile nhận nhầm (HANDOFF 7C.1)
        if (dirs[k].Name.EndsWith(".resS") || dirs[k].Name.EndsWith(".resource") || !b.file.IsAssetsFile(k)) continue;
        var f = am.LoadAssetsFileFromBundle(b, k, false);
        foreach (var t in f.file.Metadata.TypeTreeTypes)
        {
            var key = Key(t.TypeId, t.TypeId == 114 ? t.ScriptIdHash : t.TypeHash, 0);
            if (need.ContainsKey(key) && !found.ContainsKey(key) && t.Nodes.Count > 0) { found[key] = t;  }
        }
    }
    am.UnloadAll(true);
    foreach (var n in new[] { "globalgamemanagers", "globalgamemanagers.assets", "level0", "resources.assets", "sharedassets0.assets" }) am.LoadAssetsFile(Path.Combine(data, n), false);
}
Console.WriteLine($"quet {scanned}/{bundles.Count} bundle, tim thay {found.Count}/{need.Count} loai");
var miss = need.Where(kv => !found.ContainsKey(kv.Key)).GroupBy(kv => kv.Value.cid).OrderBy(g => g.Key);
foreach (var g in miss) Console.WriteLine($"  thieu class {g.Key}: {g.Count()} loai (vd trong {g.First().Value.files})");
// Ghi kho: dùng lại globalgamemanagers làm khung, thay bảng loại bằng các type tree tìm được, bỏ hết object.
var kho = am.LoadAssetsFile(Path.Combine(data, "level0"), false).file;
kho.Metadata.TypeTreeTypes = found.Values.ToList(); kho.Metadata.TypeTreeEnabled = true; kho.Metadata.AssetInfos.Clear(); kho.Metadata.ScriptTypes.Clear();
using (var w = new AssetsFileWriter(outp)) kho.Write(w);
Console.WriteLine("ghi " + outp);
return 0;
