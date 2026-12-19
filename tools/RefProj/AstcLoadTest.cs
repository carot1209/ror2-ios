// Nạp bundle gốc rồi bundle đã chuyển ASTC (không cùng lúc vì trùng tên CAB), vẽ mỗi texture ra RenderTexture 64x64,
// in định dạng, cỡ, mip và màu trung bình. Đọc danh sách cặp từ ../out/astc/cap.txt (gốc|mới mỗi dòng).
using UnityEditor; using UnityEngine; using System.IO; using System.Collections.Generic; using System.Linq;
public static class AstcLoadTest {
  static Dictionary<string, string> Probe(string path, string tag) {
    var r = new Dictionary<string, string>();
    var b = AssetBundle.LoadFromFile(path); if (b == null) { Debug.Log("[ASTC] " + tag + " KHONG NAP DUOC " + path); return null; }
    if (b.isStreamedSceneAssetBundle) { Debug.Log("[ASTC] " + tag + " bundle scene, bo qua (chi kiem nap duoc) " + Path.GetFileName(path)); b.Unload(true); return r; }
    var rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
    var mat = new Material(Shader.Find("Hidden/BlitCopy") ?? Shader.Find("Unlit/Texture"));
    var tmp = new Texture2D(64, 64, TextureFormat.RGBA32, false);
    foreach (var t in b.LoadAllAssets<Texture>()) {
      string key = t.GetType().Name + ":" + t.name; if (r.ContainsKey(key)) key += "#" + r.Count;
      string mean = "-";
      if (t is Texture2D) {
        Graphics.Blit(t, rt); RenderTexture.active = rt; tmp.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); tmp.Apply(); RenderTexture.active = null;
        var px = tmp.GetPixels32(); double cr = 0, cg = 0, cb = 0, ca = 0; foreach (var p in px) { cr += p.r; cg += p.g; cb += p.b; ca += p.a; }
        int n = px.Length; mean = $"{cr / n:0}/{cg / n:0}/{cb / n:0}/{ca / n:0}";
      }
      var fmt = t is Texture2D t2 ? t2.format.ToString() : t is Cubemap c ? c.format.ToString() : t.graphicsFormat.ToString();
      r[key] = $"{fmt} {t.width}x{t.height} mip={t.mipmapCount} mau={mean}";
    }
    RenderTexture.ReleaseTemporary(rt); b.Unload(true); return r;
  }
  public static void Run() {
    int ok = 0, lech = 0, loi = 0;
    foreach (var line in File.ReadAllLines("../out/astc/cap.txt")) {
      var p = line.Split('|'); var a = Probe(p[0], "goc"); var m = Probe(p[1], "moi");
      if (a == null || m == null) { loi++; continue; }
      Debug.Log("[ASTC] == " + Path.GetFileName(p[1]) + ": goc " + a.Count + " texture, moi " + m.Count);
      foreach (var k in a.Keys) {
        if (!m.TryGetValue(k, out var mv)) { Debug.Log("[ASTC]   THIEU " + k); loi++; continue; }
        if (a[k] == mv) { ok++; continue; }
        // So màu trung bình: lệch tối đa mỗi kênh
        string Mau(string s) => s.Substring(s.IndexOf("mau=") + 4);
        int d = 0; var x = Mau(a[k]).Split('/'); var y = Mau(mv).Split('/');
        if (x.Length == 4 && y.Length == 4) d = Enumerable.Range(0, 4).Max(i => System.Math.Abs(int.Parse(x[i]) - int.Parse(y[i])));
        if (d > 6) lech++; else ok++;
        Debug.Log("[ASTC]   " + (d > 6 ? "LECH " : "") + k + "  goc: " + a[k] + "  moi: " + mv);
      }
    }
    Debug.Log($"[ASTC] TONG: khop {ok}, lech mau {lech}, loi {loi}");
  }
}
