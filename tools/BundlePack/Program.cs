// Nén LZ4 (khối, như Unity "ChunkBasedCompression") một bundle không nén, rồi tự kiểm: mở lại bản nén, giải từng file
// trong bundle và so từng byte với bản gốc. Lệch thì xóa file ra và báo lỗi.
// Gọi: BundlePack <bundle vào> <bundle ra>
using AssetsTools.NET; using AssetsTools.NET.Extra;
string src = Path.GetFullPath(args[0]), dst = Path.GetFullPath(args[1]);
if (dst.Contains("Epic Games", StringComparison.OrdinalIgnoreCase) || src == dst) { Console.Error.WriteLine("Tu choi ghi"); return 2; }
Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
var am = new AssetsManager();
var b = am.LoadBundleFile(src, true);
if (b.file.DataIsCompressed) { Console.Error.WriteLine("ban vao da nen"); return 3; }
using (var w = new AssetsFileWriter(dst)) b.file.Pack(w, AssetBundleCompressionType.LZ4);
// Tự kiểm
var am2 = new AssetsManager(); var c = am2.LoadBundleFile(dst, true);
var d1 = b.file.BlockAndDirInfo.DirectoryInfos; var d2 = c.file.BlockAndDirInfo.DirectoryInfos;
if (d1.Count != d2.Count) return Fail("so file khac");
for (int k = 0; k < d1.Count; k++)
{
    if (d1[k].Name != d2[k].Name || d1[k].Flags != d2[k].Flags) return Fail("ten/co khac o " + k);
    b.file.GetFileRange(k, out long o1, out long l1); c.file.GetFileRange(k, out long o2, out long l2);
    if (l1 != l2) return Fail("do dai khac o " + d1[k].Name);
    var r1 = b.file.DataReader; r1.Position = o1; var x1 = r1.ReadBytes((int)l1);
    var r2 = c.file.DataReader; r2.Position = o2; var x2 = r2.ReadBytes((int)l2);
    if (!x1.AsSpan().SequenceEqual(x2)) return Fail("noi dung khac o " + d1[k].Name);
}
long inLen = new FileInfo(src).Length, outLen = new FileInfo(dst).Length;
Console.WriteLine($"{Path.GetFileName(dst)} {inLen} -> {outLen} ({100.0 * outLen / inLen:F0}%), {d1.Count} file khop");
am.UnloadAll(true); am2.UnloadAll(true); return 0;
int Fail(string m) { am2.UnloadAll(true); File.Delete(dst); Console.Error.WriteLine("LOI " + m); return 1; }
