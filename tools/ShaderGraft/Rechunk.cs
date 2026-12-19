// Chia lại đoạn LZ4 của shader trong bundle mà không cần dịch lại MSL.
// Vì sao: shell-v11 sập ở ShaderBinaryData::GetBlobData khi bật Shader.maximumChunksOverride = 1 vì ShaderGraft bản cũ
// đặt entry vào đoạn 0 (sg = 0) trong shader nhiều đoạn; Unity yêu cầu đoạn 0 chỉ chứa bảng mục lục và mọi entry ở sg >= 1.
// Đồng thời thu nhỏ cỡ đoạn (mặc định 1 MiB) để maximumChunksOverride = 1 giảm được nhiều RAM shader hơn.
// Gọi: ShaderGraft --rechunk <bundle vào> <bundle ra> [segMaxKB=1024] [platform=14] [--sai]
//   (--sai: ghi cố ý sai kiểu cũ sg=0 để kiểm chứng phép thử Unity Editor thật sự bắt lỗi)
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Extra.Decompressors.LZ4;

static class Rechunk
{
    static byte[] Arr(AssetTypeValueField f) => f.Value == null ? f.Children.Select(x => x.AsByte).ToArray() : f.AsByteArray;

    static List<byte[]> UnpackEntries(AssetTypeValueField f, out int oldSegs, out bool badHeader)
    {
        var raw = Arr(f["compressedBlob"]["Array"]);
        var o = f["offsets"]["Array"][0]["Array"];
        var c = f["compressedLengths"]["Array"][0]["Array"];
        var d = f["decompressedLengths"]["Array"][0]["Array"];
        oldSegs = o.Children.Count;
        var seg = new List<byte[]>();
        for (int s = 0; s < oldSegs; s++)
        {
            var u = new byte[(int)d[s].AsUInt];
            using var lz = new Lz4DecoderStream(new MemoryStream(raw, (int)o[s].AsUInt, (int)c[s].AsUInt));
            int r = 0, n;
            while (r < u.Length && (n = lz.Read(u, r, u.Length - r)) > 0) r += n;
            if (r != u.Length) throw new Exception($"giai LZ4 thieu {r}/{u.Length}");
            seg.Add(u);
        }
        int cnt = BitConverter.ToInt32(seg[0], 0);
        badHeader = false;
        var entries = new List<byte[]>(cnt);
        for (int e = 0; e < cnt; e++)
        {
            int of = BitConverter.ToInt32(seg[0], 4 + e * 12);
            int ln = BitConverter.ToInt32(seg[0], 8 + e * 12);
            int sg = BitConverter.ToInt32(seg[0], 12 + e * 12);
            if (sg < 0 || sg >= seg.Count || of < 0 || ln < 0 || of + ln > seg[sg].Length)
                throw new Exception($"entry #{e} vuot bien: off={of} len={ln} sg={sg}/{seg.Count}");
            if (oldSegs > 1 && sg == 0) badHeader = true;
            entries.Add(seg[sg].AsSpan(of, ln).ToArray());
        }
        return entries;
    }

    public static int Run(string[] args)
    {
        string src = Path.GetFullPath(args[0]), dst = Path.GetFullPath(args[1]);
        if (dst.Contains("Epic Games", StringComparison.OrdinalIgnoreCase) || src == dst)
        { Console.Error.WriteLine("Tu choi ghi"); return 2; }
        bool forceBad = args.Contains("--sai");
        var posArgs = args.Where(a => a != "--sai").ToArray();
        int segMax = (posArgs.Length > 2 ? int.Parse(posArgs[2]) : 1024) << 10;
        uint wantPlat = posArgs.Length > 3 ? uint.Parse(posArgs[3]) : 14u;

        var am = new AssetsManager();
        var b = am.LoadBundleFile(src, true);
        var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
        var expected = new Dictionary<(int dirIdx, long pathId), List<byte[]>>();
        int changed = 0, totalShaders = 0;

        for (int k = 0; k < dirs.Count; k++)
        {
            if (!b.file.IsAssetsFile(k) || (dirs[k].Flags & 4) == 0) continue;
            var fi = am.LoadAssetsFileFromBundle(b, k, false);
            bool dirty = false;
            foreach (var a in fi.file.GetAssetsOfType(48))
            {
                var f = am.GetBaseField(fi, a);
                var plats = f["platforms"]["Array"];
                if (plats.Children.Count != 1 || plats[0].AsUInt != wantPlat) continue;
                totalShaders++;
                string name = f["m_ParsedForm"]["m_Name"].AsString;
                var ent = UnpackEntries(f, out int oldSegs, out bool oldBad);
                long headLen = 4L + 12L * ent.Count;
                long totLen = headLen + ent.Sum(e => (long)e.Length);
                if (totLen <= segMax && oldSegs == 1 && !oldBad) continue;

                var segs = new List<MemoryStream> { new() };
                var tab = new List<(int off, int len, int sg)>(ent.Count);
                if (totLen <= segMax)
                {
                    long cur = headLen;
                    foreach (var e in ent) { tab.Add(((int)cur, e.Length, 0)); cur += e.Length; }
                }
                else if (forceBad)
                {
                    long cur = headLen;
                    foreach (var e in ent)
                    {
                        if (cur + e.Length > segMax && cur > (segs.Count == 1 ? headLen : 0)) { segs.Add(new()); cur = 0; }
                        tab.Add(((int)cur, e.Length, segs.Count - 1)); cur += e.Length;
                    }
                }
                else
                {
                    segs.Add(new());
                    long cur = 0;
                    foreach (var e in ent)
                    {
                        if (cur + e.Length > segMax && cur > 0) { segs.Add(new()); cur = 0; }
                        tab.Add(((int)cur, e.Length, segs.Count - 1)); cur += e.Length;
                    }
                }
                using (var hw = new BinaryWriter(segs[0], System.Text.Encoding.UTF8, true))
                {
                    hw.Write(ent.Count);
                    foreach (var (off, len, sg) in tab) { hw.Write(off); hw.Write(len); hw.Write(sg); }
                }
                for (int q = 0; q < ent.Count; q++) segs[tab[q].sg].Write(ent[q]);
                var raws = segs.Select(z => z.ToArray()).ToList();
                var cbs = raws.Select(z => LZ4ps.LZ4Codec.Encode32HC(z, 0, z.Length)).ToList();
                var cb = cbs.SelectMany(z => z).ToArray();

                foreach (var (n, vals) in new[] {
                    ("offsets", cbs.Select((_, q) => cbs.Take(q).Sum(y => y.Length)).ToList()),
                    ("compressedLengths", cbs.Select(z => z.Length).ToList()),
                    ("decompressedLengths", raws.Select(z => z.Length).ToList()) })
                {
                    var r = f[n]["Array"][0]["Array"];
                    var tmpl = r[0];
                    r.Children = vals.Select(v => { var c = ValueBuilder.DefaultValueFieldFromTemplate(tmpl.TemplateField); c.AsUInt = (uint)v; return c; }).ToList();
                }
                var ca = f["compressedBlob"]["Array"];
                if (ca.Value == null || ca.Children?.Count > 0) throw new Exception("compressedBlob khong phai byte array");
                ca.AsByteArray = cb;
                a.SetNewData(f);
                expected[(k, a.PathId)] = ent;
                dirty = true;
                changed++;
                Console.WriteLine($"  chia lai {name}: {ent.Count} entry, {oldSegs} -> {raws.Count} doan (doan 0 = {raws[0].Length} B)");
            }
            if (dirty) dirs[k].SetNewData(fi.file);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
        using (var w = new AssetsFileWriter(dst)) b.file.Write(w);
        am.UnloadAll(true);

        // Tự kiểm: đọc lại file vừa ghi, giải nén từng shader đã sửa, so từng byte mọi entry và kiểm quy tắc đoạn 0.
        var am2 = new AssetsManager();
        var b2 = am2.LoadBundleFile(dst, true);
        int verified = 0;
        foreach (var ((k, pid), wantEnt) in expected)
        {
            var fi2 = am2.LoadAssetsFileFromBundle(b2, k, false);
            var a2 = fi2.file.GetAssetInfo(pid) ?? throw new Exception($"thieu shader {pid}");
            var f2 = am2.GetBaseField(fi2, a2);
            var gotEnt = UnpackEntries(f2, out int nSegs, out bool gotBad);
            if (!forceBad && gotBad) throw new Exception($"LOI: shader {pid} van con entry o sg=0 trong {nSegs} doan");
            if (!forceBad && nSegs > 1)
            {
                uint d0 = f2["decompressedLengths"]["Array"][0]["Array"][0].AsUInt;
                if (d0 != (uint)(4 + 12 * gotEnt.Count)) throw new Exception($"LOI: doan 0 = {d0} != {4 + 12 * gotEnt.Count}");
            }
            if (gotEnt.Count != wantEnt.Count) throw new Exception($"LOI: so entry khac {gotEnt.Count} != {wantEnt.Count}");
            for (int q = 0; q < wantEnt.Count; q++)
                if (!gotEnt[q].AsSpan().SequenceEqual(wantEnt[q])) throw new Exception($"LOI: lech byte o shader {pid} entry {q}");
            verified++;
        }
        am2.UnloadAll(true);
        Console.WriteLine($"OK {Path.GetFileName(dst)}: sua {changed}/{totalShaders} shader, kiem {verified}/{expected.Count} khop");
        return 0;
    }
}
