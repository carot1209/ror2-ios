// Thử bộ đổi texture trên dữ liệu thật của game. Chỉ đọc file game.
//  --so-dxt <kho> <resources.assets>: so bộ giải DXT native (AssetStudio) với Dxt.cs từng byte -> xác nhận thứ tự kênh và chiều ảnh.
//  --astc   <kho> <resources.assets>: nén ASTC 4/6/8, đo PSNR, kèm mẫu cố ý hỏng.
using AssetsTools.NET; using AssetsTools.NET.Extra;
var am = new AssetsManager(); var inst = am.LoadAssetsFile(args[2], false); Kho.Inject(inst.file, args[1]);
var resS = args[2] + ".resS";
foreach (var a in inst.file.GetAssetsOfType(28))
{
    var t = am.GetBaseField(inst, a); int fmt = t["m_TextureFormat"].AsInt, w = t["m_Width"].AsInt, h = t["m_Height"].AsInt, mips = t["m_MipCount"].AsInt;
    if (fmt is not (10 or 12)) continue;
    var data = t["image data"].AsByteArray; var sd = t["m_StreamData"];
    if (sd["size"].AsLong > 0) { using var s = File.OpenRead(resS); data = new byte[sd["size"].AsLong]; s.Position = sd["offset"].AsLong; s.ReadExactly(data); }
    if (args[0] == "--so-dxt")
    {
        int p = 0, khac = 0;
        for (int m = 0; m < mips; m++)
        {
            int mw = Math.Max(1, w >> m), mh = Math.Max(1, h >> m), start = p;
            var mine = Dxt.Decode(data, ref p, mw, mh, fmt == 12); var nat = TexConv.DecodeNative(fmt, data, start, mw, mh);
            for (int i = 0; i < mine.Length; i++) if (mine[i] != nat[i]) khac++;
        }
        Console.WriteLine($"{t["m_Name"].AsString} {w}x{h} DXT{(fmt == 12 ? 5 : 1)} mip {mips}: byte khac {khac}");
        continue;
    }
    int q = 0; var rgba = Dxt.Decode(data, ref q, w, h, fmt == 12);
    foreach (var block in new[] { 4, 6, 8 })
    {
        using var c = new Astc.Codec(block);
        var z = c.Compress(rgba, w, h); var back = c.Decompress(z, w, h);
        var bad = (byte[])z.Clone(); for (int i = 0; i < 16; i++) bad[i + 16 * (z.Length / 32)] ^= 0xA5;
        Console.WriteLine($"{t["m_Name"].AsString} {w}x{h} ASTC{block}x{block}: {z.Length} byte, PSNR {Psnr(rgba, back)}, mau sai {Psnr(rgba, c.Decompress(bad, w, h))}");
    }
}
static string Psnr(byte[] a, byte[] b)
{
    var r = new double[4]; for (int i = 0; i < a.Length; i++) { double d = a[i] - b[i]; r[i & 3] += d * d; }
    return string.Join("/", r.Select(e => { var m = e / (a.Length / 4); return m == 0 ? "inf" : (10 * Math.Log10(255.0 * 255 / m)).ToString("0.0"); }));
}
