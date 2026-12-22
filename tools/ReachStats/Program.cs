// Ước lượng những object game sẽ nạp với từng kịch bản nội dung: đi theo tham chiếu PPtr thật từ các asset gốc, qua mọi bundle. Chỉ đọc.
// Vì sao: thử bớt nội dung trên PC trong ~15 giây thay vì build và cài lên iPhone. Đối chiếu với log shell-v12 (mốc 44%):
// kịch bản "tất cả" ra 2.492 texture / 182 MB, 2.052 mesh / 142 MB; máy đo 2.332 / 180 MB, 2.252 / 144 MB.
// Gọi: ReachStats <thư mục bundle CHƯA nén (bundles_metal)> <thư mục kịch bản *.txt, mỗi dòng "bundle\ttên asset"> [bỏ qua n bundle lớn nhất]
// Kịch bản sinh bằng kich_ban.py. Cạnh thư mục kịch bản phải có nhan.tsv (kich_ban.py ghi). Texture tính ở masterTextureLimit = 1.
using AssetsTools.NET; using AssetsTools.NET.Extra; using System.Collections.Concurrent;
var files = Directory.GetFiles(args[0], "*.bundle").Where(f => !Path.GetFileName(f).Contains("_scenes_")).OrderByDescending(f => new FileInfo(f).Length).Skip(args.Length > 2 ? int.Parse(args[2]) : 0).ToArray();
var sw = System.Diagnostics.Stopwatch.StartNew();
var F = new ConcurrentDictionary<string, SF>(StringComparer.OrdinalIgnoreCase); // tên CAB -> file
var main = new ConcurrentDictionary<string, SF>();
Parallel.ForEach(Partitioner.Create(files, EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = 4 }, f => {
  var am = new AssetsManager(); var b = am.LoadBundleFile(f, false); var dirs = b.file.BlockAndDirInfo.DirectoryInfos;
  for (int k = 0; k < dirs.Count; k++) { if ((dirs[k].Flags & 4) == 0) continue;
    var fi = am.LoadAssetsFileFromBundle(b, k, false); var s = new SF { ext = fi.file.Metadata.Externals.Select(x => x.PathName.Split('/')[^1]).ToArray() };
    var plans = new Dictionary<int, Node?>(); foreach (var o in fi.file.AssetInfos) { long sz = o.ByteSize; int t = o.TypeId;
      if (t == 28 || t == 89) { var x = am.GetBaseField(fi, o); long st = x["m_StreamData"]["size"].AsUInt; if (x["m_MipCount"].AsInt > 1) st /= 4; sz += st; }
      
      s.obj[o.PathId] = (t, sz);
      // Tham chiếu thật giữa các object (bỏ loại dữ liệu nặng không trỏ đi đâu và object AssetBundle).
      if (t is 28 or 89 or 43 or 142 or 48 or 115 or 83 or 90) continue;
      if (!plans.TryGetValue(o.TypeIdOrIndex, out var pl)) plans[o.TypeIdOrIndex] = pl = Node.Build(fi.file.Metadata.TypeTreeTypes[o.TypeIdOrIndex]);
      if (pl == null || !pl.has) continue;
      var l = new List<(int, long)>(); try { var rd = fi.file.Reader; rd.Position = o.GetAbsoluteByteOffset(fi.file); var buf = rd.ReadBytes((int)o.ByteSize); int pos = 0; pl.Walk(buf, ref pos, l); if (pos > buf.Length || buf.Length - pos > 3) throw new Exception("lech"); } catch { Interlocked.Increment(ref G.err); }
      if (l.Count > 0) s.refs[o.PathId] = l.Distinct().ToArray(); }
    var ab = fi.file.GetAssetsOfType(142).FirstOrDefault();
    if (ab != null) { var x = am.GetBaseField(fi, ab);
      s.pre = x["m_PreloadTable"]["Array"].Children.Select(p => (p["m_FileID"].AsInt, p["m_PathID"].AsLong)).ToArray();
      foreach (var c in x["m_Container"]["Array"].Children) { var v = c["second"]; var n = c["first"].AsString.ToLowerInvariant();
        if (!s.con.TryGetValue(n, out var l)) s.con[n] = l = new(); l.Add((v["preloadIndex"].AsInt, v["preloadSize"].AsInt, v["asset"]["m_FileID"].AsInt, v["asset"]["m_PathID"].AsLong)); }
      main[Path.GetFileName(f)] = s; }
    F[dirs[k].Name] = s; }
  am.UnloadAll(true); });
Console.WriteLine($"{sw.Elapsed.TotalSeconds:F0} giay, loi doc {G.err}, file {F.Count}, bundle co AssetBundle {main.Count}");
foreach (var sc in Directory.GetFiles(args[1], "*.txt").OrderBy(x => x)) {
  var q = new Stack<(SF, long)>(); var seen = new HashSet<(SF, long)>(); int miss = 0, ok = 0, bad = 0; var cnt = new Dictionary<int, (int n, long b)>();
  void Add(SF s, int fid, long pid) { if (pid == 0) return; if (fid > 0) { if (!F.TryGetValue(s.ext[fid - 1], out s!)) { bad++; return; } }
    if (!s.obj.TryGetValue(pid, out var o)) { bad++; return; } if (!seen.Add((s, pid))) return;
    q.Push((s, pid)); cnt.TryGetValue(o.t, out var c); cnt[o.t] = (c.n + 1, c.b + o.z); }
  foreach (var line in File.ReadLines(sc)) { var p = line.Split('\t');
    if (!main.TryGetValue(p[0], out var s) || !s.con.TryGetValue(p[1].ToLowerInvariant(), out var es)) { miss++; continue; } ok++;
    foreach (var e in es) { Add(s, e.Item3, e.Item4); for (int i = 0; i < e.Item2; i++) Add(s, s.pre[e.Item1 + i].Item1, s.pre[e.Item1 + i].Item2); } }
  while (q.Count > 0) { var (s, pid) = q.Pop(); if (s.refs.TryGetValue(pid, out var l)) foreach (var (a, b) in l) Add(s, a, b); }
  if (Path.GetFileName(sc).StartsWith("0_nen")) { var reg = new HashSet<string>(File.ReadLines(sc)); var un = new SortedDictionary<string, List<string>>();
    foreach (var z in File.ReadLines(args[1] + "/../nhan.tsv")) { var p = z.Split('\t'); if (reg.Contains(p[2] + "\t" + p[3])) continue; if (!main.TryGetValue(p[2], out var s) || !s.con.TryGetValue(p[3].ToLowerInvariant(), out var es)) continue;
      foreach (var e in es) if (e.Item3 == 0 && seen.Contains((s, e.Item4)) && s.obj[e.Item4].t is 1 or 114) { var kk = p[0] + " " + p[1]; if (!un.TryGetValue(kk, out var li)) un[kk] = li = new(); li.Add(Path.GetFileNameWithoutExtension(p[3])); break; } }
    foreach (var (kk, li) in un) Console.WriteLine($"  NAP MA KHONG DANG KY {kk}: {li.Distinct().Count()} = {string.Join(", ", li.Distinct().Take(12))}"); }
  long M = 1048576; string T(int t) { cnt.TryGetValue(t, out var c); return $"{c.n}/{c.b / M}MB"; }
  Console.WriteLine($"{Path.GetFileNameWithoutExtension(sc),-22} asset {ok} thieu {miss} ngoai {bad} | object {seen.Count} tong {cnt.Values.Sum(c => c.b) / M} MB | tex {T(28)} cube {T(89)} mesh {T(43)} clip {T(74)} GO {T(1)} PS {T(198)} MB {T(114)} shader {T(48)} mat {T(21)}"); }
class SF { public string[] ext = []; public Dictionary<long, (int t, long z)> obj = new(); public Dictionary<long, (int, long)[]> refs = new(); public (int, long)[] pre = []; public Dictionary<string, List<(int, int, int, long)>> con = new(); }
static class G { public static int err; }

// Đọc PPtr trực tiếp từ byte theo type tree; nhánh không có PPtr và cỡ cố định thì nhảy qua.
class Node { public bool has, align, arr, pptr; public int fix = -1; public List<Node> ch = new();
  public static Node? Build(TypeTreeType t) { int i = 0; return t.Nodes.Count == 0 ? null : Make(t, ref i); }
  static Node Make(TypeTreeType t, ref int i) { var n = t.Nodes[i]; int lv = n.Level; string ty = n.GetTypeString(t.StringBuffer); i++;
    var r = new Node { align = (n.MetaFlags & 0x4000) != 0, arr = ((int)n.TypeFlags & 1) != 0 };
    while (i < t.Nodes.Count && t.Nodes[i].Level > lv) r.ch.Add(Make(t, ref i));
    r.pptr = ty.StartsWith("PPtr<"); bool script = ty == "PPtr<MonoScript>";
    r.has = r.pptr && !script || r.ch.Any(c => c.has);
    if (r.pptr) r.fix = 12; else if (r.ch.Count == 0) r.fix = n.ByteSize; else if (!r.arr && r.ch.All(c => c.fix >= 0 && !c.align)) r.fix = r.ch.Sum(c => c.fix);
    if (script) r.pptr = false;
    return r; }
  public void Walk(byte[] b, ref int p, List<(int, long)> l) {
    if (pptr) { long id = BitConverter.ToInt64(b, p + 4); if (id != 0) l.Add((BitConverter.ToInt32(b, p), id)); p += 12; }
    else if (arr) { int n = BitConverter.ToInt32(b, p); p += 4; var d = ch[1]; if (n < 0) throw new Exception("size"); if (!d.has && d.fix >= 0 && !d.align) p += n * d.fix; else for (int k = 0; k < n; k++) d.Walk(b, ref p, l); }
    else if (!has && fix >= 0) p += fix; else foreach (var c in ch) c.Walk(b, ref p, l);
    if (align) p = (p + 3) & ~3; } }
