using UnityEditor; using UnityEngine; using System.Linq;
public static class LoadTest { public static void Run() {
  foreach (var p in new[] { "ref_graft.bundle", "misc_static_ios.bundle", "misc_static_ios_metal.bundle" }) {
    var b = AssetBundle.LoadFromFile("../out/" + p); if (b == null) { Debug.Log("[SPIKE] " + p + " KHONG NAP DUOC"); continue; }
    var all = b.LoadAllAssets(); Debug.Log("[SPIKE] " + p + " nap OK, " + all.Length + " asset: " + string.Join(", ", all.GroupBy(x => x ? x.GetType().Name : "NULL").Select(g => g.Key + "=" + g.Count())));
    foreach (var s in Resources.FindObjectsOfTypeAll<Shader>().Where(s => s.name.StartsWith("Spike/") || s.name == "Projector/Light")) Debug.Log("[SPIKE]   shader " + s.name + " pass=" + s.passCount + " prop=" + s.GetPropertyCount());
    b.Unload(true); } } }
