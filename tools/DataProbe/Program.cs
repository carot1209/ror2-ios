// Đọc thử Texture2D và Shader trong file dữ liệu không type tree, bằng type tree trong kho (TypeTreeKho).
// Mục đích: chứng minh đọc đúng (đọc hết đúng số byte của từng object) trước khi viết công cụ ghi.
// Gọi: dotnet run -c Release -- <kho.assets> <file dữ liệu>...
using AssetsTools.NET; using AssetsTools.NET.Extra;
var am = new AssetsManager();
var kho = am.LoadAssetsFile(args[0], false).file;
var tt = kho.Metadata.TypeTreeTypes.ToDictionary(t => t.TypeId + ":" + t.TypeHash);
int ok = 0, bad = 0, skip = 0;
foreach (var p in args.Skip(1))
{
    var f = am.LoadAssetsFile(p, false).file;
    foreach (var a in f.AssetInfos)
    {
        var t = f.Metadata.TypeTreeTypes[a.TypeIdOrIndex];
        if (t.TypeId == 114 || !tt.TryGetValue(t.TypeId + ":" + t.TypeHash, out var tree)) { skip++; continue; }
        var tmpl = new AssetTypeTemplateField(); tmpl.FromTypeTree(tree);
        f.Reader.Position = a.GetAbsoluteByteOffset(f);
        var v = tmpl.MakeValue(f.Reader);
        long read = f.Reader.Position - a.GetAbsoluteByteOffset(f);
        if (read != a.ByteSize) { bad++; Console.WriteLine($"  SAI {Path.GetFileName(p)} class {t.TypeId} id {a.PathId}: doc {read}/{a.ByteSize}"); continue; }
        ok++;
        if (t.TypeId == 28) Console.WriteLine($"  tex {Path.GetFileName(p)} {v["m_Name"].AsString} {v["m_Width"].AsInt}x{v["m_Height"].AsInt} fmt={v["m_TextureFormat"].AsInt} stream={v["m_StreamData"]["size"].AsLong}");
        if (t.TypeId == 48) Console.WriteLine($"  shader {Path.GetFileName(p)} {v["m_ParsedForm"]["m_Name"].AsString} platforms={string.Join(",", v["platforms"]["Array"].Children.Select(c => c.AsUInt))}");
    }
}
Console.WriteLine($"doc dung {ok}, sai {bad}, bo qua {skip}");
