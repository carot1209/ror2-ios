// In đầy đủ blob shader của bundle: mã MSL/DXBC ra file riêng, entry tham số giải nghĩa theo định dạng trong GHI_CHU_ky_thuat.md.
// Gọi: ParamDump <bundle> <thư mục ra>
using AssetsTools.NET; using AssetsTools.NET.Extra; using AssetsTools.NET.Extra.Decompressors.LZ4; using System.Text;
var am = new AssetsManager(); var b = am.LoadBundleFile(args[0], true); var i = am.LoadAssetsFileFromBundle(b, 0, false); Directory.CreateDirectory(args[1]);
foreach (var a in i.file.GetAssetsOfType(48))
{
    var f = am.GetBaseField(i, a);
    var ca = f["compressedBlob"]["Array"]; var raw = ca.Value == null ? ca.Children.Select(x => x.AsByte).ToArray() : ca.AsByteArray;
    var o = f["offsets"]["Array"][0]["Array"]; var cl = f["compressedLengths"]["Array"][0]["Array"]; var d = f["decompressedLengths"]["Array"][0]["Array"];
    var u = new byte[(int)d[0].AsUInt]; using (var lz = new Lz4DecoderStream(new MemoryStream(raw, (int)o[0].AsUInt, (int)cl[0].AsUInt))) { int r = 0, n; while (r < u.Length && (n = lz.Read(u, r, u.Length - r)) > 0) r += n; }
    int cnt = BitConverter.ToInt32(u, 0); var sum = new StringBuilder();
    for (int e = 0; e < cnt; e++)
    {
        int of = BitConverter.ToInt32(u, 4 + e * 12), ln = BitConverter.ToInt32(u, 8 + e * 12); var s = u.AsSpan(of, ln).ToArray();
        int ty = BitConverter.ToInt32(s, 4); var txt = Encoding.Latin1.GetString(s);
        int mi = txt.IndexOf("#include <metal_stdlib>");
        if (mi >= 0) { int end = txt.IndexOf('\0', mi); File.WriteAllText(Path.Combine(args[1], $"e{e}_t{ty}.metal"), txt[mi..end]); sum.AppendLine($"#{e} chuong trinh loai {ty}, len {ln}, duoi: {BitConverter.ToString(s, (end + 4) & ~3)}"); continue; }
        if (txt.Contains("DXBC")) { sum.AppendLine($"#{e} DXBC loai {ty} len {ln}"); continue; }
        int p = 4; int I() { var v = BitConverter.ToInt32(s, p); p += 4; return v; }
        string St() { int n = I(); var r = Encoding.UTF8.GetString(s, p, n); p += (n + 3) & ~3; return r; }
        void Vars(string ind) { int n = I(); for (int q = 0; q < n; q++) { var nm = St(); sum.AppendLine($"{ind}bien {nm} kieu={I()} hang={I()} cot={I()} mat={I()} mang={I()} off={I()}"); } }
        sum.AppendLine($"#{e} THAM SO len {ln}"); int g = I();
        for (int q = 0; q < g; q++)
        {
            var nm = St(); int size = I(); sum.AppendLine($"  khoi '{nm}' size={size}"); Vars("    ");
            int sc = I(); for (int z = 0; z < sc; z++) { var sn = St(); sum.AppendLine($"    struct '{sn}' off={I()} mang={I()} co={I()}"); Vars("      "); }
        }
        int m = I(); for (int q = 0; q < m; q++) { var nm = St(); int t = I(), ix = I(), ex = I(); sum.AppendLine($"  bind '{nm}' loai={t} chi_so={ix} phu={ex}" + (t == 0 ? $" dim={I()}" : "")); }
        sum.AppendLine(p == s.Length ? "  (doc het)" : $"  CON DU {s.Length - p} byte: {BitConverter.ToString(s, p)}");
    }
    File.WriteAllText(Path.Combine(args[1], "tom_tat.txt"), sum.ToString());
}
