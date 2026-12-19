// Chuyển bundle Windows (bản cài) sang iOS: đổi nền tảng đích 19 -> 9, và mọi texture nén BC (A13 không đọc được) -> ASTC
// (xem DataConv/TexConv.cs). Shader làm riêng bằng ShaderGraft. Không bao giờ ghi vào thư mục game.
// Dùng: BundleConv <bundle vào> <bundle ra> [target, mặc định 9 = iOS; 19 = giữ Windows để đối chứng riêng bước texture]
//
// Dữ liệu texture/mesh lớn nằm trong file <tên>.resS của bundle. Ta DỰNG LẠI file đó: chép phần còn dùng (mesh, texture
// không đổi) và ghi dữ liệu ASTC mới, rồi sửa offset trong từng object. Nếu chỉ ghi dữ liệu mới vào object thì dữ liệu cũ
// vẫn nằm trong .resS, bundle mang hai bản. Tự kiểm: tổng các đoạn được tham chiếu phải phủ gần hết .resS cũ, nếu không
// là còn object loại khác trỏ vào .resS mà ta không biết -> dừng.
using AssetsTools.NET; using AssetsTools.NET.Extra;
string src = Path.GetFullPath(args[0]), dst = Path.GetFullPath(args[1]);
if (dst.Contains("Epic Games", StringComparison.OrdinalIgnoreCase) || src == dst) { Console.Error.WriteLine("Từ chối ghi vào thư mục game"); return 2; }
uint target = args.Length > 2 ? uint.Parse(args[2]) : 9;
var am = new AssetsManager(); var b = am.LoadBundleFile(src, true); var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
int conv = 0;
for (int k = 0; k < dirs.Count; k++)
{
    // .resS/.resource bị IsAssetsFile nhận nhầm là file asset (4 bundle, HANDOFF 7C.1)
    if (dirs[k].Name.EndsWith(".resS") || dirs[k].Name.EndsWith(".resource") || !b.file.IsAssetsFile(k)) continue;
    var i = am.LoadAssetsFileFromBundle(b, k, false);
    i.file.Metadata.TargetPlatform = target;
    string rsName = dirs[k].Name + ".resS"; int ri = dirs.FindIndex(d => d.Name == rsName);
    byte[] oldRes = null;
    if (ri >= 0) { b.file.GetFileRange(ri, out long o, out long len); oldRes = new byte[len]; var s = b.file.DataReader.BaseStream; s.Position = o; s.ReadExactly(oldRes); }
    var newRes = new MemoryStream(); long covered = 0; int refs = 0; string resPath = null;
    long Put(byte[] d) { while (newRes.Length % 16 != 0) newRes.WriteByte(0); long at = newRes.Length; newRes.Write(d); return at; }
    foreach (int cls in new[] { 28, 89, 43, 117, 187, 188 })
        foreach (var a in i.file.GetAssetsOfType(cls))
        {
            var f = am.GetBaseField(i, a); var sd = f["m_StreamData"];
            long size = sd.IsDummy ? 0 : sd["size"].AsLong; long off = size > 0 ? sd["offset"].AsLong : 0;
            if (size > 0)
            {
                if (Path.GetFileName(sd["path"].AsString) != rsName) throw new Exception($"{dirs[k].Name}: object {a.PathId} tro vao file la {sd["path"].AsString}");
                resPath ??= sd["path"].AsString; covered += size; refs++;
            }
            bool isTex = cls is 28 or 89; int fmt = isTex ? f["m_TextureFormat"].AsInt : -1;
            if (isTex && TexConv.IsBC(fmt))
            {
                int w = f["m_Width"].AsInt, h = f["m_Height"].AsInt, mips = f["m_MipCount"].AsInt, imgs = Math.Max(1, f["m_ImageCount"].AsInt);
                byte[] data = size > 0 ? oldRes.AsSpan((int)off, (int)size).ToArray() : f["image data"].AsByteArray;
                var (nf, nd) = TexConv.ToAstc(fmt, data, w, h, mips, imgs, f["m_Name"].AsString);
                f["m_TextureFormat"].AsInt = nf; f["m_CompleteImageSize"].AsLong = nd.Length / imgs;
                if (ri >= 0 && resPath != null)
                { f["image data"].AsByteArray = Array.Empty<byte>(); sd["offset"].AsLong = Put(nd); sd["size"].AsLong = nd.Length; sd["path"].AsString = resPath; }
                else
                { f["image data"].AsByteArray = nd; if (!sd.IsDummy) { sd["offset"].AsLong = 0; sd["size"].AsLong = 0; sd["path"].AsString = ""; } }
                a.SetNewData(f); conv++;
                Console.WriteLine($"  {f["m_Name"].AsString} {(cls == 89 ? "cubemap " : "")}{w}x{h} mip={mips} fmt {fmt} {data.Length} -> ASTC fmt {nf} {nd.Length}");
            }
            else if (size > 0)
            {
                long at = Put(oldRes.AsSpan((int)off, (int)size).ToArray());
                if (at != off) { sd["offset"].AsLong = at; a.SetNewData(f); }
            }
        }
    if (ri >= 0)
    {
        // Unity căn mỗi đoạn tới bội số 16: phần không ai tham chiếu chỉ được là đệm.
        long unknown = oldRes.Length - covered;
        if (unknown < 0 || unknown > 16L * (refs + 1)) throw new Exception($"{rsName}: {unknown} byte khong ro ai dung ({refs} doan, {covered}/{oldRes.Length})");
        dirs[ri].SetNewData(newRes.ToArray());
        Console.WriteLine($"{rsName}: {oldRes.Length} -> {newRes.Length} byte, {refs} doan");
    }
    Console.WriteLine($"{dirs[k].Name}: target={i.file.Metadata.TargetPlatform} assets={i.file.AssetInfos.Count}");
    dirs[k].SetNewData(i.file);
}
Directory.CreateDirectory(Path.GetDirectoryName(dst)); using (var w = new AssetsFileWriter(dst)) b.file.Write(w); am.UnloadAll(true);
Console.WriteLine($"doi {conv} texture");
return 0;
