using UnityEditor; using UnityEngine; using System.IO;
public static class BuildRef {
  public static void Run() {
    foreach (var t in new[] { BuildTarget.iOS, BuildTarget.StandaloneWindows64 }) {
      var d = "Out/" + t; Directory.CreateDirectory(d);
      var b = new AssetBundleBuild { assetBundleName = "ref.bundle", assetNames = new[] { "Assets/RefProbe.shader", "Assets/RefFull.shader" } };
      var m = BuildPipeline.BuildAssetBundles(d, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, t);
      Debug.Log("[SPIKE] " + t + " " + (m != null ? "OK" : "FAIL"));
    } } }
