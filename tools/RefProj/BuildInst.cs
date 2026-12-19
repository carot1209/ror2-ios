using UnityEditor; using UnityEngine; using System.IO;
public static class BuildInst {
  public static void Run() {
    var mat = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/RefInst.shader")) { enableInstancing = true };
    AssetDatabase.CreateAsset(mat, "Assets/RefInst.mat"); AssetDatabase.SaveAssets();
    foreach (var t in new[] { BuildTarget.iOS, BuildTarget.StandaloneWindows64 }) {
      var d = "Out/inst_" + t; Directory.CreateDirectory(d);
      var b = new AssetBundleBuild { assetBundleName = "inst.bundle", assetNames = new[] { "Assets/RefInst.shader", "Assets/RefInst.mat" } };
      var m = BuildPipeline.BuildAssetBundles(d, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, t);
      Debug.Log("[SPIKE] " + t + " " + (m != null ? "OK" : "FAIL"));
    } } }
