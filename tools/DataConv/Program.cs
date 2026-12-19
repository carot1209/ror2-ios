// Chuyển 6 file dữ liệu ngoài bundle của bản PC (globalgamemanagers, *.assets, level0) sang iOS, giữ nguyên mọi object khác.
// Vì sao chuyển thẳng thay vì AssetRipper: giữ MonoScript (thứ tự script), PPtr nội bộ, bảng ResourceManager (HANDOFF 7D).
// Làm: nền tảng 19 -> 9; Texture2D/Cubemap nén BC -> ASTC (A13 không đọc BC; xem TexConv.cs); chép các file .resS.
// Shader KHÔNG làm ở đây: chạy ShaderGraft --kho trên file ra (xem đầu ShaderGraft/Program.cs).
// Gọi: dotnet run -c Release -- <thư mục Data của game> <thư mục ra> <kho.assets>
// Tự kiểm tra: đọc lại file ra; số object, pathID, loại phải trùng; object không sửa phải giống từng byte.
using AssetsTools.NET; using AssetsTools.NET.Extra;
string src = Path.GetFullPath(args[0]), dst = Path.GetFullPath(args[1]), kho = Path.GetFullPath(args[2]);
if (dst.Contains("Epic Games", StringComparison.OrdinalIgnoreCase) || src == dst) { Console.Error.WriteLine("Tu choi ghi vao thu muc game"); return 2; }
Directory.CreateDirectory(dst);
// Resources/unity_builtin_extra: shader/texture dựng sẵn của Unity (UI/Default...) mà các file khác trỏ tới theo pathID; bản game là D3D11.
// "unity default resources" thì KHÔNG chuyển: lấy bản iOS do Unity xuất (cùng phiên bản, cùng pathID).
string[] files = { "globalgamemanagers", "globalgamemanagers.assets", "level0", "resources.assets", "sharedassets0.assets", "Resources/unity_builtin_extra" };
foreach (var n in files)
{
    var am = new AssetsManager(); var inst = am.LoadAssetsFile(Path.Combine(src, n), false); var f = inst.file;
    if (f.Metadata.TargetPlatform != 19 || f.Metadata.TypeTreeEnabled) throw new Exception($"{n}: can file Windows khong type tree, gap platform={f.Metadata.TargetPlatform} typetree={f.Metadata.TypeTreeEnabled}");
    int got = Kho.Inject(f, kho);
    f.Metadata.TargetPlatform = 9;
    var changed = new HashSet<long>();
    foreach (var a in f.GetAssetsOfType(28).Concat(f.GetAssetsOfType(89)))
    {
        var t = am.GetBaseField(inst, a);
        int fmt = t["m_TextureFormat"].AsInt, w = t["m_Width"].AsInt, h = t["m_Height"].AsInt, mips = t["m_MipCount"].AsInt, imgs = Math.Max(1, t["m_ImageCount"].AsInt);
        string tn = t["m_Name"].AsString;
        if (!TexConv.IsBC(fmt)) continue;  // định dạng không nén (RGB24, RGBA32, ARGB32...) A13 đọc được
        var data = t["image data"].AsByteArray; var sd = t["m_StreamData"]; long size = sd["size"].AsLong;
        if (size > 0)
        {
            using var rs = File.OpenRead(Path.Combine(src, Path.GetFileName(sd["path"].AsString)));
            data = new byte[size]; rs.Position = sd["offset"].AsLong; rs.ReadExactly(data);
        }
        var (nf, r) = TexConv.ToAstc(fmt, data, w, h, mips, imgs, tn);
        // Dữ liệu mới nằm ngay trong object; phần cũ trong .resS bỏ đó (vài MB, không ai đọc nữa).
        t["m_TextureFormat"].AsInt = nf; t["image data"].AsByteArray = r; t["m_CompleteImageSize"].AsLong = r.Length / imgs;
        sd["offset"].AsLong = 0; sd["size"].AsLong = 0; sd["path"].AsString = "";
        a.SetNewData(t); changed.Add(a.PathId);
        Console.WriteLine($"  {n}: {tn} {w}x{h} mip={mips} fmt {fmt} {data.Length} -> ASTC fmt {nf} {r.Length}");
    }
    f.Metadata.TypeTreeEnabled = false;
    string outp = Path.Combine(dst, n), tmp = outp + ".tam"; Directory.CreateDirectory(Path.GetDirectoryName(outp));
    using (var wr = new AssetsFileWriter(tmp)) f.Write(wr, 0);
    Check(Path.Combine(src, n), tmp, changed);
    File.Move(tmp, outp, true);
    Console.WriteLine($"{n}: type tree {got}/{f.Metadata.TypeTreeTypes.Count} loai, doi {changed.Count} texture, {f.AssetInfos.Count} object, kiem OK");
    am.UnloadAll(true);
}
foreach (var r in Directory.GetFiles(src, "*.resS")) File.Copy(r, Path.Combine(dst, Path.GetFileName(r)), true);
Console.WriteLine("xong, chep " + Directory.GetFiles(src, "*.resS").Length + " file .resS");
return 0;

static void Check(string a, string b, HashSet<long> changed)
{
    var am = new AssetsManager(); var A = am.LoadAssetsFile(a, false).file; var B = am.LoadAssetsFile(b, false).file;
    if (B.Metadata.TargetPlatform != 9 || B.Metadata.TypeTreeEnabled) throw new Exception(b + ": header sai");
    if (A.Metadata.TypeTreeTypes.Count != B.Metadata.TypeTreeTypes.Count) throw new Exception(b + ": so loai khac");
    for (int i = 0; i < A.Metadata.TypeTreeTypes.Count; i++)
        if (A.Metadata.TypeTreeTypes[i].TypeId != B.Metadata.TypeTreeTypes[i].TypeId || A.Metadata.TypeTreeTypes[i].TypeHash.ToString() != B.Metadata.TypeTreeTypes[i].TypeHash.ToString()) throw new Exception(b + ": bang loai khac o " + i);
    if (A.AssetInfos.Count != B.AssetInfos.Count) throw new Exception(b + ": so object khac");
    if (string.Join(",", A.Metadata.Externals.Select(e => e.PathName)) != string.Join(",", B.Metadata.Externals.Select(e => e.PathName))) throw new Exception(b + ": externals khac");
    for (int i = 0; i < A.AssetInfos.Count; i++)
    {
        var x = A.AssetInfos[i]; var y = B.AssetInfos[i];
        if (x.PathId != y.PathId || x.TypeIdOrIndex != y.TypeIdOrIndex) throw new Exception($"{b}: object {i} khac pathID/loai");
        if (changed.Contains(x.PathId)) continue;
        A.Reader.Position = x.GetAbsoluteByteOffset(A); B.Reader.Position = y.GetAbsoluteByteOffset(B);
        if (x.ByteSize != y.ByteSize || !A.Reader.ReadBytes((int)x.ByteSize).AsSpan().SequenceEqual(B.Reader.ReadBytes((int)y.ByteSize))) throw new Exception($"{b}: object {x.PathId} bi doi ngoai y muon");
    }
    am.UnloadAll(true);
}
