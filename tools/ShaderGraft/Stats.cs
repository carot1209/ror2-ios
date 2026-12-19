// Thong ke kha nang ghep Metal cua toan bo shader theo dung logic ShaderGraft. Chi doc bundle/assets, ghi bao cao TSV.
// Cach goi: ShaderGraft --stats <thu muc hoac bundle> <thu muc msl> <file bao cao.tsv> [thu muc ket_qua_apple]
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Extra.Decompressors.LZ4;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public static class Stats
{
    const int Version = 0x0c0a75ba;

    record ProgResult(
        List<string> Reasons,
        List<string> Warnings,
        byte[]? ParBytes,
        string? MslSrc,
        List<(string Sem, int Attr)>? Inputs,
        int FallbackMslBytes
    );

    class ShaderRec
    {
        public string Name = "";
        public string BlobHash = "";
        public string FirstBundle = "";
        public int BundleCount;
        public int RawCompressedBytes;
        public int DecompressedBytes;
        public int TotalVariants;
        public int UniquePrograms;
        public int MetalEntries;
        public long MetalBlobBytes;
        public long EstFullMetalBlobBytes;
        public bool BlobBytesExact = true;
        public HashSet<string> Reasons = new();
        public HashSet<string> Warnings = new();
        public Dictionary<string, int> ReasonVarCounts = new();
        public List<string> Examples = new();

        public void AddReason(string r, string? detail = null)
        {
            Reasons.Add(r);
            ReasonVarCounts[r] = ReasonVarCounts.GetValueOrDefault(r) + 1;
            if (detail != null && Examples.Count < 8 && !Examples.Contains(detail))
                Examples.Add(detail);
        }

        public void AddWarning(string w) => Warnings.Add(w);
    }

    public static int Run(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("ShaderGraft --stats <thu muc hoac bundle> <thu muc msl> <file bao cao.tsv> [thu muc ket_qua_apple]");
            return 2;
        }

        string src = Path.GetFullPath(args[0]);
        string mslDir = Path.GetFullPath(args[1]);
        string reportPath = Path.GetFullPath(args[2]);
        string? appleDir = args.Length >= 4 ? Path.GetFullPath(args[3]) : null;

        if (reportPath.Contains("Epic Games", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Tu choi ghi vao thu muc game");
            return 2;
        }

        // Doc status.tsv (neu co) de phan biet HLSLcc crash voi thieu file
        var hlslccStatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string statusPath = Path.Combine(mslDir, "status.tsv");
        if (File.Exists(statusPath))
        {
            foreach (var line in File.ReadLines(statusPath))
            {
                var p = line.Split('\t');
                if (p.Length >= 2) hlslccStatus[p[0]] = p[1];
            }
        }

        // Doc ket qua bien dich Apple Metal (neu co)
        var appleFails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (appleDir != null && Directory.Exists(appleDir))
        {
            foreach (var f in Directory.GetFiles(appleDir, "ket_qua_*.txt"))
            {
                foreach (var line in File.ReadLines(f))
                {
                    var m = Regex.Match(line, @"^===\s+([0-9A-Fa-f]+)\.metal");
                    if (m.Success) appleFails.Add(m.Groups[1].Value);
                }
            }
        }

        var files = Directory.Exists(src)
            ? Directory.GetFiles(src, "*.bundle", SearchOption.AllDirectories)
            : new[] { src };
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);

        var shadersByKey = new ConcurrentDictionary<string, ShaderRec>();
        var blobHashesByName = new Dictionary<string, HashSet<string>>();
        var progCache = new ConcurrentDictionary<string, ProgResult>();
        var badBundles = new List<(string File, string Err)>();
        var computeShaders = new SortedSet<string>(StringComparer.Ordinal);
        int totalShaderObjects = 0;
        int bundlesOk = 0;
        int bundlesDone = 0;
        var metaLock = new object();
        var rdefLock = new object();
        var swTotal = System.Diagnostics.Stopwatch.StartNew();

        Console.WriteLine($"Dang quet {files.Length} bundle (6 luong song song)...");
        Console.Out.Flush();

        Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 6 }, path =>
        {
            var am = new AssetsManager();
            BundleFileInstance b;
            try
            {
                b = am.LoadBundleFile(path, true);
            }
            catch (Exception ex)
            {
                lock (metaLock)
                    badBundles.Add((Path.GetFileName(path), ex.GetType().Name + ": " + FirstLine(ex.Message)));
                am.UnloadAll(true);
                Interlocked.Increment(ref bundlesDone);
                return;
            }

            try
            {
                Interlocked.Increment(ref bundlesOk);
                var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
                for (int k = 0; k < dirs.Count; k++)
                {
                    if (!b.file.IsAssetsFile(k)) continue;
                    AssetsFileInstance inst;
                    try
                    {
                        inst = am.LoadAssetsFileFromBundle(b, k, false);
                    }
                    catch (Exception ex)
                    {
                        lock (metaLock)
                            badBundles.Add((Path.GetFileName(path) + "#" + dirs[k].Name, ex.GetType().Name + ": " + FirstLine(ex.Message)));
                        continue;
                    }

                    foreach (var ca in inst.file.GetAssetsOfType(72))
                    {
                        try
                        {
                            var cf = am.GetBaseField(inst, ca);
                            var cname = cf["m_Name"].AsString;
                            if (!string.IsNullOrEmpty(cname))
                                lock (metaLock) computeShaders.Add(cname);
                        }
                        catch { }
                    }

                    foreach (var a in inst.file.GetAssetsOfType(48))
                    {
                        Interlocked.Increment(ref totalShaderObjects);
                        AssetTypeValueField f;
                        try
                        {
                            f = am.GetBaseField(inst, a);
                        }
                        catch (Exception ex)
                        {
                            string key = $"<doc_loi>|{Path.GetFileName(path)}:{a.PathId}";
                            var recErr = new ShaderRec { Name = key, FirstBundle = Path.GetFileName(path), BundleCount = 1 };
                            recErr.AddReason("doc_asset_loi", FirstLine(ex.Message));
                            shadersByKey[key] = recErr;
                            continue;
                        }

                        var name = f["m_ParsedForm"]["m_Name"].AsString;
                        var cbField = f["compressedBlob"]["Array"];
                        byte[] raw = ReadByteArray(cbField);
                        string blobHash = raw.Length == 0 ? "EMPTY" : Convert.ToHexString(SHA1.HashData(raw))[..16];

                        ShaderRec? toAnalyze = null;
                        lock (metaLock)
                        {
                            if (!blobHashesByName.TryGetValue(name, out var hs))
                                blobHashesByName[name] = hs = new HashSet<string>();
                            hs.Add(blobHash);

                            string recKey = name + "|" + blobHash;
                            if (shadersByKey.TryGetValue(recKey, out var existing))
                            {
                                existing.BundleCount++;
                            }
                            else
                            {
                                toAnalyze = new ShaderRec
                                {
                                    Name = name,
                                    BlobHash = blobHash,
                                    FirstBundle = Path.GetFileName(path),
                                    BundleCount = 1,
                                    RawCompressedBytes = raw.Length
                                };
                                shadersByKey[recKey] = toAnalyze;
                            }
                        }

                        // Chay phan tich ngoai metaLock de 6 luong chay song song
                        if (toAnalyze != null)
                        {
                            AnalyzeShader(f, raw, cbField, toAnalyze, mslDir, hlslccStatus, appleFails, progCache, rdefLock);
                        }
                    }
                }
            }
            finally
            {
                am.UnloadAll(true);
            }

            int done = Interlocked.Increment(ref bundlesDone);
            if (done % 400 == 0 || done == files.Length)
            {
                Console.WriteLine($"  tien do: {done}/{files.Length} bundle, shader rieng={shadersByKey.Count}, prog={progCache.Count} ({swTotal.Elapsed.TotalSeconds:F1}s)");
                Console.Out.Flush();
            }
        });

        // Kiem tra them cac file .assets roi o thu muc cha (neu src la StreamingAssets)
        var looseShaders = new List<string>();
        string? parentData = Path.GetDirectoryName(src);
        if (parentData != null && Path.GetFileName(src).Equals("StreamingAssets", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var af in new[] { "globalgamemanagers.assets", "resources.assets", "sharedassets0.assets", "level0" })
            {
                string ap = Path.Combine(parentData, af);
                if (!File.Exists(ap)) continue;
                var am = new AssetsManager();
                try
                {
                    var inst = am.LoadAssetsFile(ap, false);
                    int shCount = inst.file.GetAssetsOfType(48).Count;
                    int csCount = inst.file.GetAssetsOfType(72).Count;
                    if (shCount > 0 || csCount > 0)
                    {
                        foreach (var a in inst.file.GetAssetsOfType(48))
                        {
                            string nm = "?";
                            try { nm = am.GetBaseField(inst, a)["m_ParsedForm"]["m_Name"].AsString; } catch { }
                            looseShaders.Add($"{af}: Shader {nm}");
                        }
                        foreach (var a in inst.file.GetAssetsOfType(72))
                        {
                            string nm = "?";
                            try { nm = am.GetBaseField(inst, a)["m_Name"].AsString; } catch { }
                            looseShaders.Add($"{af}: ComputeShader {nm}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    looseShaders.Add($"{af}: LOI {FirstLine(ex.Message)}");
                }
                finally { am.UnloadAll(true); }
            }
        }

        // Ghi bao cao TSV chi tiet
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);
        var lines = new List<string>
        {
            "shader\tblob_hash\tbundles\tvariants\tunique_progs\tmetal_entries\tmetal_blob_bytes\test_full_blob_bytes\tblob_exact\tstatus\treasons\twarnings\texamples\tfirst_bundle"
        };

        foreach (var r in shadersByKey.Values.OrderBy(x => x.Reasons.Count > 0 ? 1 : 0).ThenBy(x => x.Name, StringComparer.Ordinal))
        {
            string status = r.Reasons.Count == 0 ? "OK" : "SKIP";
            string reasons = string.Join(";", r.Reasons.OrderBy(x => x).Select(x => $"{x}({r.ReasonVarCounts.GetValueOrDefault(x)})"));
            string warns = string.Join(";", r.Warnings.OrderBy(x => x));
            string ex = string.Join(" | ", r.Examples).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            lines.Add($"{r.Name}\t{r.BlobHash}\t{r.BundleCount}\t{r.TotalVariants}\t{r.UniquePrograms}\t{r.MetalEntries}\t{r.MetalBlobBytes}\t{r.EstFullMetalBlobBytes}\t{(r.BlobBytesExact ? "1" : "0")}\t{status}\t{reasons}\t{warns}\t{ex}\t{r.FirstBundle}");
        }
        File.WriteAllLines(reportPath, lines, Encoding.UTF8);

        string badBundlePath = Path.Combine(Path.GetDirectoryName(reportPath)!, "bad_bundles.tsv");
        File.WriteAllLines(badBundlePath,
            new[] { "bundle\terror" }.Concat(badBundles.Select(x => $"{x.File}\t{x.Err}")),
            Encoding.UTF8);

        int uniqueNames = blobHashesByName.Count;
        int okRecs = shadersByKey.Values.Count(x => x.Reasons.Count == 0);
        int skipRecs = shadersByKey.Values.Count(x => x.Reasons.Count > 0);
        int okNames = blobHashesByName.Count(kv => shadersByKey.Values.Where(r => r.Name == kv.Key).All(r => r.Reasons.Count == 0));

        Console.WriteLine($"=== TONG KET ({swTotal.Elapsed.TotalSeconds:F1}s) ===");
        Console.WriteLine($"bundle doc duoc={bundlesOk}/{files.Length}, entry loi (resS)={badBundles.Count}");
        Console.WriteLine($"object shader={totalShaderObjects}, ten rieng={uniqueNames}, cap (ten+blob) rieng={shadersByKey.Count}");
        Console.WriteLine($"compute shader rieng={computeShaders.Count}");
        Console.WriteLine($"ghep duoc ngay: {okRecs}/{shadersByKey.Count} ban ghi ({okNames}/{uniqueNames} ten shader)");
        Console.WriteLine($"chua ghep duoc: {skipRecs}/{shadersByKey.Count} ban ghi");

        var reasonCounts = new Dictionary<string, int>();
        foreach (var r in shadersByKey.Values)
            foreach (var rs in r.Reasons)
                reasonCounts[rs] = reasonCounts.GetValueOrDefault(rs) + 1;

        Console.WriteLine("--- Ly do chua ghep duoc (so ban ghi shader dinh) ---");
        foreach (var kv in reasonCounts.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
            Console.WriteLine($"  {kv.Value,4}  {kv.Key}");

        // Phan bo to hop ly do
        var comboCounts = new Dictionary<string, int>();
        foreach (var r in shadersByKey.Values.Where(x => x.Reasons.Count > 0))
        {
            string combo = string.Join(" + ", r.Reasons.OrderBy(x => x));
            comboCounts[combo] = comboCounts.GetValueOrDefault(combo) + 1;
        }
        Console.WriteLine("--- To hop ly do ---");
        foreach (var kv in comboCounts.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
            Console.WriteLine($"  {kv.Value,4}  {kv.Key}");

        var warnCounts = new Dictionary<string, int>();
        foreach (var r in shadersByKey.Values)
            foreach (var w in r.Warnings)
                warnCounts[w] = warnCounts.GetValueOrDefault(w) + 1;
        if (warnCounts.Count > 0)
        {
            Console.WriteLine("--- Canh bao ---");
            foreach (var kv in warnCounts.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
                Console.WriteLine($"  {kv.Value,4}  {kv.Key}");
        }

        Console.WriteLine("--- Top 12 shader theo kich thuoc Metal blob (uoc tinh day du) ---");
        foreach (var r in shadersByKey.Values.OrderByDescending(x => x.EstFullMetalBlobBytes).Take(12))
            Console.WriteLine($"  {r.EstFullMetalBlobBytes / (1024.0 * 1024.0),6:F2} MB (do={r.MetalBlobBytes / (1024.0 * 1024.0):F2} MB, exact={r.BlobBytesExact})  {r.Name} [{string.Join(",", r.Reasons.OrderBy(x => x))}]");

        Console.WriteLine($"--- Shader trong .assets roi ngoai StreamingAssets: {looseShaders.Count} ---");
        foreach (var ls in looseShaders.Take(30))
            Console.WriteLine($"  {ls}");

        return 0;
    }

    static void AnalyzeShader(
        AssetTypeValueField f,
        byte[] raw,
        AssetTypeValueField cbField,
        ShaderRec rec,
        string mslDir,
        Dictionary<string, string> hlslccStatus,
        HashSet<string> appleFails,
        ConcurrentDictionary<string, ProgResult> progCache,
        object rdefLock)
    {
        if (cbField.Value == null || cbField.Children?.Count > 0)
            rec.AddReason("compressedBlob_khong_phai_byte_array");

        var plats = f["platforms"]["Array"].Children.Select(x => x.AsUInt).ToList();
        if (plats.Count == 0 && raw.Length == 0)
        {
            rec.AddReason("khong_co_chuong_trinh_rong");
            return;
        }
        if (plats.Count != 1 || plats[0] != 4)
        {
            rec.AddReason("khong_phai_d3d11", "platforms=" + string.Join(",", plats));
            return;
        }

        var passes = f["m_ParsedForm"]["m_SubShaders"]["Array"].Children
            .SelectMany(s => s["m_Passes"]["Array"].Children)
            .ToList();

        int geoVars = CountStageVariants(passes, "progGeometry");
        int hullVars = CountStageVariants(passes, "progHull");
        int domVars = CountStageVariants(passes, "progDomain");
        if (geoVars > 0) rec.AddReason("co_geometry", $"geometry_variants={geoVars}");
        if (hullVars > 0 || domVars > 0) rec.AddReason("co_tessellation", $"hull={hullVars},domain={domVars}");

        var seg = new List<byte[]>();
        try
        {
            var o = f["offsets"]["Array"][0]["Array"];
            var c = f["compressedLengths"]["Array"][0]["Array"];
            var d = f["decompressedLengths"]["Array"][0]["Array"];
            for (int s = 0; s < o.Children.Count; s++)
            {
                int uLen = (int)d[s].AsUInt;
                var u = new byte[uLen];
                using var lz = new Lz4DecoderStream(new MemoryStream(raw, (int)o[s].AsUInt, (int)c[s].AsUInt));
                int r = 0, n;
                while (r < u.Length && (n = lz.Read(u, r, u.Length - r)) > 0) r += n;
                if (r != u.Length) throw new Exception($"lz4 thieu {r}/{u.Length}");
                seg.Add(u);
                rec.DecompressedBytes += u.Length;
            }
        }
        catch (Exception ex)
        {
            rec.AddReason("lz4_loi", FirstLine(ex.Message));
            return;
        }

        foreach (var p in passes)
        {
            foreach (var pn in new[] { "progVertex", "progFragment" })
            {
                foreach (var an in new[] { "m_PlayerSubPrograms", "m_ParameterBlobIndices" })
                {
                    var t = p[pn][an]["Array"];
                    if (t.Children.Count == 0) continue;
                    if (t.Children.Count != 4 || Enumerable.Range(0, 3).Any(q => t[q]["Array"].Children.Count > 0))
                        rec.AddReason("tier_la", $"{pn}.{an}.count={t.Children.Count}");
                }
            }
        }

        var uniqueIds = new HashSet<string>();
        var entHashes = new HashSet<string>();
        var estFallbackKeys = new HashSet<string>();
        long entTotalBytes = 0;
        long estExtraBytes = 0;
        int entCount = 0;
        int estExtraEntries = 0;

        void PutEntry(byte[] e)
        {
            var h = Convert.ToHexString(SHA1.HashData(e));
            if (entHashes.Add(h))
            {
                entCount++;
                entTotalBytes += e.Length;
            }
        }

        int si = 0;
        foreach (var s in f["m_ParsedForm"]["m_SubShaders"]["Array"])
        {
            int pi = 0;
            foreach (var p in s["m_Passes"]["Array"])
            {
                var ni = p["m_NameIndices"]["Array"].Children
                    .ToDictionary(q => q["second"].AsInt, q => q["first"].AsString);

                foreach (var pn in new[] { "progVertex", "progFragment" })
                {
                    bool vs = pn == "progVertex";
                    var pr = p[pn];
                    var sub = pr["m_PlayerSubPrograms"]["Array"];
                    var parIdx = pr["m_ParameterBlobIndices"]["Array"];

                    for (int t = 0; t < sub.Children.Count; t++)
                    {
                        for (int v = 0; v < sub[t]["Array"].Children.Count; v++)
                        {
                            rec.TotalVariants++;
                            string vkey = $"{si}.{pi}.{pn}.{t}.{v}";

                            Params P;
                            byte[] kw, dxData, tail;
                            string id;
                            try
                            {
                                P = UnityParams.Common(pr["m_CommonParameters"], ni);
                                var parBlob = Entry(seg, (int)parIdx[t]["Array"][v].AsUInt).ToArray();
                                UnityParams.Blob(parBlob, P);

                                var progBlob = Entry(seg, (int)sub[t]["Array"][v]["m_BlobIndex"].AsUInt).ToArray();
                                (kw, dxData, tail) = ParseEntry(progBlob);
                                int q = dxData.AsSpan().IndexOf("DXBC"u8);
                                if (q < 0)
                                {
                                    rec.AddReason("khong_co_dxbc", vkey);
                                    rec.BlobBytesExact = false;
                                    continue;
                                }
                                var dxSpan = dxData.AsSpan(q).ToArray();
                                byte[] full;
                                // Rdef.Add dung bien static pad nen khoa khi goi
                                lock (rdefLock) full = Rdef.Add(dxSpan, P);
                                id = Convert.ToHexString(SHA1.HashData(full))[..16];
                            }
                            catch (Exception ex)
                            {
                                rec.AddReason("rdef_hoac_params_loi:" + Categorize(ex.Message), $"{vkey}: {FirstLine(ex.Message)}");
                                rec.BlobBytesExact = false;
                                continue;
                            }

                            uniqueIds.Add(id);

                            string cacheKey = id + (vs ? "_V" : "_F");
                            var pres = progCache.GetOrAdd(cacheKey, _ => EvaluateProgram(id, vs, P, mslDir, hlslccStatus, appleFails));

                            foreach (var rs in pres.Reasons)
                                rec.AddReason(rs, $"{id}({vkey})");
                            foreach (var wn in pres.Warnings)
                                rec.AddWarning(wn);

                            if (pres.ParBytes != null && pres.MslSrc != null && pres.Inputs != null)
                            {
                                try
                                {
                                    var code = Encoding.UTF8.GetBytes(pres.MslSrc);
                                    var w = new Wr();
                                    w.I(Version);
                                    w.I(vs ? 23 : 24);
                                    for (int q = 0; q < 4; q++) w.I(0);
                                    w.B(kw);
                                    w.I(0x3c + code.Length);
                                    w.I(unchecked((int)0xf00dcafe));
                                    w.I(0x30); w.I(5); w.I(0x3c);
                                    for (int q = 0; q < 5; q++) w.I(0);
                                    w.I(5); w.I(-1); w.I(0);
                                    w.B(Encoding.ASCII.GetBytes("xlatMtlMain\0"));
                                    w.B(code);
                                    w.Pad();

                                    var ch = vs
                                        ? pres.Inputs.Select(z => (s: MapChan(z.Sem, rec), t: 13 + z.Attr)).OrderBy(z => z.s).ToList()
                                        : new List<(int s, int t)>();
                                    int mm = ch.Aggregate(0, (q, z) => q | 1 << z.s);
                                    w.I(mm);
                                    w.I(ch.Count);
                                    foreach (var z in ch) { w.I(z.s); w.I(z.t); }

                                    if (vs)
                                    {
                                        if (tail.Length < 4)
                                            rec.AddReason("tail_ngan", vkey);
                                        else
                                        {
                                            int dm = BitConverter.ToInt32(tail, 0);
                                            if ((mm & ~dm) != 0)
                                                rec.AddWarning("canh_bao_kenh_dinh_d3d_khac_metal");
                                        }
                                    }

                                    PutEntry(pres.ParBytes);
                                    PutEntry(w.Done());
                                }
                                catch (Exception ex)
                                {
                                    rec.AddReason("kenh_dinh_hoac_dong_goi:" + Categorize(ex.Message), $"{id}({vkey}): {FirstLine(ex.Message)}");
                                    rec.BlobBytesExact = false;
                                }
                            }
                            else
                            {
                                rec.BlobBytesExact = false;
                                // Uoc tinh kich thuoc cho variant chua ghep (instancing/structured buffer) de biet shader nao se vuot 16 MB
                                string fk = id + "|" + Convert.ToHexString(SHA1.HashData(kw))[..12];
                                if (estFallbackKeys.Add(fk))
                                {
                                    estExtraEntries += 2;
                                    estExtraBytes += pres.FallbackMslBytes + kw.Length + 512;
                                }
                            }
                        }
                    }
                }
                pi++;
            }
            si++;
        }

        rec.UniquePrograms = uniqueIds.Count;
        rec.MetalEntries = entCount;
        rec.MetalBlobBytes = entCount == 0 ? 0 : 4L + 12L * entCount + entTotalBytes;
        int fullEntries = entCount + estExtraEntries;
        rec.EstFullMetalBlobBytes = fullEntries == 0 ? 0 : 4L + 12L * fullEntries + entTotalBytes + estExtraBytes;

        if (rec.MetalBlobBytes > (16 << 20))
            rec.AddReason("blob_tren_16MB", $"{rec.MetalBlobBytes / (1024.0 * 1024.0):F2}MB");
        else if (rec.EstFullMetalBlobBytes > (16 << 20))
            rec.AddWarning("uoc_tinh_se_vuot_16MB_khi_co_instancing");
    }

    static ProgResult EvaluateProgram(
        string id,
        bool vs,
        Params P,
        string mslDir,
        Dictionary<string, string> hlslccStatus,
        HashSet<string> appleFails)
    {
        var reasons = new List<string>();
        var warnings = new List<string>();

        if (appleFails.Contains(id))
            reasons.Add("apple_metal_compile_loi");

        string metalPath = Path.Combine(mslDir, id + ".metal");
        string bindPath = Path.Combine(mslDir, id + ".metal.bind");

        if (!File.Exists(metalPath) || !File.Exists(bindPath))
        {
            if (hlslccStatus.TryGetValue(id, out var st) && st != "OK")
                reasons.Add("hlslcc_" + st.ToLowerInvariant());
            else
                reasons.Add("thieu_msl_trong_cache");
            return new ProgResult(reasons, warnings, null, null, null, 0);
        }

        var bind = File.ReadAllLines(bindPath)
            .Select(l => l.Split(' '))
            .Where(l => l.Length > 2)
            .ToList();

        string mslRaw = File.ReadAllText(metalPath);
        int rawBytes = Encoding.UTF8.GetByteCount(mslRaw);

        // Phan loai chinh xac tham so [[ buffer(N) ]]: instancing (const constant *) vs structured buffer (const device *)
        bool hasInstancingPtr = false;
        bool hasStructuredDevice = bind.Any(l => l[0] == "buf");
        bool hasOtherBufferArg = false;
        string norm = mslRaw.Replace("\r\n", "\n");
        int mi = norm.IndexOf("xlatMtlMain(", StringComparison.Ordinal);
        int a1 = mi >= 0 ? norm.IndexOf(")\n{\n", mi + 12, StringComparison.Ordinal) : -1;
        if (mi >= 0 && a1 >= 0)
        {
            foreach (var rawArg in Regex.Split(norm[(mi + 12)..a1], @"\s*,\s*\n"))
            {
                var arg = rawArg.Trim();
                if (!arg.Contains("[[ buffer(")) continue;
                if (Regex.IsMatch(arg, @"^constant \w+_Type& \w+ \[\[ buffer\(\d+\) \]\]$")) continue;
                if (Regex.IsMatch(arg, @"^const constant \w+_Type\* \w+ \[\[ buffer\(\d+\) \]\]$"))
                    hasInstancingPtr = true;
                else if (Regex.IsMatch(arg, @"^const device \w+_Type\s*\*\w+ \[\[ buffer\(\d+\) \]\]$"))
                    hasStructuredDevice = true;
                else
                    hasOtherBufferArg = true;
            }
        }

        if (hasInstancingPtr) reasons.Add("instancing_unity");
        if (hasStructuredDevice) reasons.Add("structured_buffer");
        if (hasOtherBufferArg) reasons.Add("buffer_arg_la");

        if (hasInstancingPtr || hasStructuredDevice || hasOtherBufferArg)
            return new ProgResult(reasons, warnings, null, null, null, rawBytes);

        string mergedSrc;
        List<CbOut> cbs;
        try
        {
            (mergedSrc, cbs) = Msl.Merge(mslRaw, vs);
        }
        catch (Exception ex)
        {
            reasons.Add("msl_merge:" + Categorize(ex.Message));
            return new ProgResult(reasons, warnings, null, null, null, rawBytes);
        }

        try
        {
            _ = Msl.Asserts(mergedSrc, cbs);
        }
        catch (Exception ex)
        {
            reasons.Add("msl_asserts:" + Categorize(ex.Message));
        }

        bool hasInstStruct = false;
        bool hasOtherStruct = false;
        byte[]? parBytes = null;
        try
        {
            var w = new Wr();
            w.I(Version);
            w.I(cbs.Count + 1);
            w.S(""); w.I(0); w.I(0); w.I(0);

            foreach (var c in cbs)
            {
                w.S(c.Name);
                w.I(c.Size);
                var plain = new List<(V v, int off)>();
                var st = new List<(V v, int off)>();
                foreach (var (cb, vn, off) in c.Vars)
                {
                    var cn = cb is "VGlobals" or "FGlobals" ? "$Globals" : cb;
                    if (!P.Cbs.TryGetValue(cn, out var cbObj))
                    {
                        reasons.Add("thieu_cb_metadata:" + cn);
                        continue;
                    }
                    var vObj = cbObj.Vars.FirstOrDefault(z => z.N == vn);
                    if (vObj == null)
                    {
                        reasons.Add("thieu_bien_metadata:" + vn);
                        continue;
                    }
                    if (vObj.Mem != null) st.Add((vObj, off));
                    else plain.Add((vObj, off));
                }

                w.I(plain.Count);
                foreach (var (vObj, off) in plain) w.Var(vObj, off);
                if (st.Count > 0)
                {
                    if (c.Name.StartsWith("UnityInstancing") || c.Name.StartsWith("UnityDrawCallInfo"))
                        hasInstStruct = true;
                    else
                        hasOtherStruct = true;
                }
                w.I(0);
            }

            if (hasInstStruct) reasons.Add("bien_struct_instancing");
            if (hasOtherStruct) reasons.Add("bien_struct_ngoai_instancing");

            var tex = bind.Where(l => l[0] == "tex").ToList();
            var smp = P.Smp;
            w.I(cbs.Count + tex.Count + smp.Count);
            foreach (var t in tex)
            {
                int ix = int.Parse(t[2]);
                if (!P.Dim.TryGetValue(ix, out int dim))
                {
                    reasons.Add("thieu_tex_dim");
                    dim = 0;
                }
                w.S(t[1]); w.I(0); w.I(ix); w.I(int.Parse(t[3])); w.I(dim);
            }
            foreach (var c in cbs) { w.S(c.Name); w.I(1); w.I(c.Slot); w.I(0); }
            foreach (var (bp, nm) in smp) { w.S(""); w.I(4); w.I(int.Parse(nm[3..])); w.I(bp); }

            parBytes = w.Done();
        }
        catch (Exception ex)
        {
            reasons.Add("param_blob:" + Categorize(ex.Message));
        }

        var inputs = bind.Where(l => l[0] == "in")
            .Select(l => (l[1], int.Parse(l[2])))
            .ToList();

        return new ProgResult(reasons, warnings, parBytes, mergedSrc, inputs, rawBytes);
    }

    static int MapChan(string s, ShaderRec rec)
    {
        var n = s.TrimEnd("0123456789".ToCharArray());
        int ix = s.Length > n.Length ? int.Parse(s[n.Length..]) : 0;
        if (n is "BLENDWEIGHT" or "BLENDWEIGHTS" or "BLENDINDICES")
            rec.AddWarning("dung_blend_skinning_chua_do");

        return n switch
        {
            "POSITION" => 0,
            "NORMAL" => 1,
            "TANGENT" => 2,
            "COLOR" => 3,
            "TEXCOORD" => 4 + ix,
            "BLENDWEIGHT" or "BLENDWEIGHTS" => 12,
            "BLENDINDICES" => 13,
            _ => throw new Exception("kenh dinh la: " + s)
        };
    }

    static int CountStageVariants(List<AssetTypeValueField> passes, string stageName)
    {
        int total = 0;
        foreach (var p in passes)
        {
            var sub = p[stageName]["m_PlayerSubPrograms"]["Array"];
            foreach (var tier in sub.Children)
                total += tier["Array"].Children.Count;
        }
        return total;
    }

    static byte[] ReadByteArray(AssetTypeValueField f)
        => f.Value == null ? f.Children.Select(x => x.AsByte).ToArray() : f.AsByteArray;

    static ReadOnlySpan<byte> Entry(List<byte[]> seg, int e)
        => seg[BitConverter.ToInt32(seg[0], 12 + e * 12)]
            .AsSpan(BitConverter.ToInt32(seg[0], 4 + e * 12), BitConverter.ToInt32(seg[0], 8 + e * 12));

    static (byte[] kw, byte[] data, byte[] tail) ParseEntry(byte[] e)
    {
        int p = 24;
        int n = BitConverter.ToInt32(e, p);
        p += 4;
        for (int q = 0; q < n; q++)
        {
            int l = BitConverter.ToInt32(e, p);
            p += 4 + ((l + 3) & ~3);
        }
        var kw = e[24..p];
        int len = BitConverter.ToInt32(e, p);
        p += 4;
        var data = e[p..(p + len)];
        p += (len + 3) & ~3;
        return (kw, data, e[p..]);
    }

    static string FirstLine(string s) => (s ?? "").Split('\n')[0].Trim();

    static string Categorize(string msg)
    {
        msg = FirstLine(msg);
        if (msg.StartsWith("kieu MSL la:")) return msg;
        if (msg.StartsWith("doc bien khong ro ten")) return "doc_hb_pad";
        if (msg.StartsWith("kenh dinh la:")) return msg;
        if (msg.Length > 60) return msg[..60];
        return msg;
    }
}
