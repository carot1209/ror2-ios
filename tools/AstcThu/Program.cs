// Thử Astc.cs trên texture DXT thật của game: giải DXT -> RGBA -> nén ASTC -> giải lại -> đo PSNR từng kênh.
// Có mẫu cố ý sai (đảo một khối) để chắc phép đo bắt được lỗi. Chỉ đọc file game.
// Gọi: dotnet run -c Release -- <kho.assets> <resources.assets của game>
using AssetsTools.NET; using AssetsTools.NET.Extra;
var am = new AssetsManager(); var inst = am.LoadAssetsFile(args[1], false); Kho.Inject(inst.file, args[0]);
var resS = Path.Combine(Path.GetDirectoryName(args[1]), Path.GetFileName(args[1]) + ".resS");
foreach (var a in inst.file.GetAssetsOfType(28))
{
    var t = am.GetBaseField(inst, a); int fmt = t["m_TextureFormat"].AsInt, w = t["m_Width"].AsInt, h = t["m_Height"].AsInt;
    if (fmt is not (10 or 12) || w < 64) continue;
    var data = t["image data"].AsByteArray; var sd = t["m_StreamData"];
    if (sd["size"].AsLong > 0) { using var s = File.OpenRead(resS); data = new byte[sd["size"].AsLong]; s.Position = sd["offset"].AsLong; s.ReadExactly(data); }
    int p = 0; var rgba = Dxt.Decode(data, ref p, w, h, fmt == 12);
    foreach (var block in new[] { 4, 6, 8 })
    {
        using var c = new Astc.Codec(block);
        var sw = System.Diagnostics.Stopwatch.StartNew(); var z = c.Compress(rgba, w, h); sw.Stop();
        var back = c.Decompress(z, w, h);
        var bad = (byte[])z.Clone(); for (int i = 0; i < 16; i++) bad[i + 16 * (z.Length / 32)] ^= 0xA5;
        Console.WriteLine($"{t["m_Name"].AsString} {w}x{h} DXT{(fmt == 12 ? 5 : 1)} ASTC{block}x{block}: {z.Length} byte, {sw.ElapsedMilliseconds} ms, PSNR {Psnr(rgba, back)}, mau sai {Psnr(rgba, c.Decompress(bad, w, h))}");
    }
}
static string Psnr(byte[] a, byte[] b)
{
    var r = new double[4]; for (int i = 0; i < a.Length; i++) { double d = a[i] - b[i]; r[i & 3] += d * d; }
    return string.Join("/", r.Select(e => { var m = e / (a.Length / 4); return m == 0 ? "inf" : (10 * Math.Log10(255.0 * 255 / m)).ToString("0.0"); }));
}
