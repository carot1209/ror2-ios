// Đếm texture trong mọi bundle theo (loại object, định dạng): số lượng và tổng byte dữ liệu. Chỉ đọc.
// Loại: 28 Texture2D, 89 Cubemap, 117 Texture3D, 187 Texture2DArray, 188 CubemapArray.
// Gọi: dotnet run -c Release -- <thư mục StreamingAssets> <file tsv ra>
using AssetsTools.NET; using AssetsTools.NET.Extra;
var am = new AssetsManager(); var small = new Dictionary<(int, int), (long sz, string p)>(); var stat = new Dictionary<(int, int), (int n, long b, string ex)>(); int nb = 0;
foreach (var bp in Directory.GetFiles(args[0], "*.bundle", SearchOption.AllDirectories))
{
    var b = am.LoadBundleFile(bp, true); nb++;
    var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
    for (int k = 0; k < dirs.Count; k++)
    {
        if (dirs[k].Name.EndsWith(".resS") || dirs[k].Name.EndsWith(".resource") || !b.file.IsAssetsFile(k)) continue;
        var i = am.LoadAssetsFileFromBundle(b, k, false);
        foreach (int cls in new[] { 28, 89, 117, 187, 188 })
            foreach (var a in i.file.GetAssetsOfType(cls))
            {
                var f = am.GetBaseField(i, a, AssetReadFlags.SkipMonoBehaviourFields);
                int fmt = f["m_Format"].IsDummy ? f["m_TextureFormat"].AsInt : f["m_Format"].AsInt;
                long sz = f["m_StreamData"]["size"].AsLong; if (sz == 0) sz = f["image data"].IsDummy ? f["m_DataSize"].AsLong : f["image data"].AsByteArray.Length;
                var k2 = (cls, fmt); var o = stat.GetValueOrDefault(k2, (0, 0, f["m_Name"].AsString));
                stat[k2] = (o.n + 1, o.b + sz, o.ex);
                long bl = new FileInfo(bp).Length; if (!small.TryGetValue(k2, out var sm) || bl < sm.sz) small[k2] = (bl, bp);
            }
    }
    am.UnloadAll(true);
}
using var w = new StreamWriter(args[1]);
w.WriteLine("loai\tdinh_dang\tso\tMB\tvi_du\tbundle_nho_nhat\tco");
foreach (var kv in stat.OrderBy(k => k.Key)) w.WriteLine($"{kv.Key.Item1}\t{kv.Key.Item2}\t{kv.Value.n}\t{kv.Value.b / 1048576.0:0.0}\t{kv.Value.ex}\t{Path.GetFileName(small[kv.Key].p)}\t{small[kv.Key].sz / 1024}K");
Console.WriteLine($"quet {nb} bundle");
