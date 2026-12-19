// So bundle gốc với bundle đã chuyển; in metadata binding của một shader. Chỉ đọc.
using AssetsTools.NET; using AssetsTools.NET.Extra;
Dictionary<(string,long),(int t,byte[] d)> Load(string p,bool bind){ var r=new Dictionary<(string,long),(int,byte[])>(); var am=new AssetsManager(); var b=am.LoadBundleFile(p,true);
 for(int k=0;k<b.file.BlockAndDirInfo.DirectoryInfos.Count;k++){ if(!b.file.IsAssetsFile(k)||(b.file.BlockAndDirInfo.DirectoryInfos[k].Flags&4)==0)continue; var i=am.LoadAssetsFileFromBundle(b,k,false);
  foreach(var a in i.file.AssetInfos){ var rd=i.file.Reader; rd.Position=a.GetAbsoluteByteOffset(i.file); r[(i.name,a.PathId)]=(a.TypeId,rd.ReadBytes((int)a.ByteSize));
   if(bind&&a.TypeId==48){ var f=am.GetBaseField(i,a); foreach(var s in f["m_ParsedForm"]["m_SubShaders"]["Array"])foreach(var q in s["m_Passes"]["Array"])foreach(var pn in new[]{"progVertex","progFragment"}){ 
     var ni=q["m_NameIndices"]["Array"].Children.ToDictionary(z=>z["second"].AsInt,z=>z["first"].AsString); var c=q[pn]["m_CommonParameters"];
     Console.WriteLine($"[{f["m_ParsedForm"]["m_Name"].AsString}] {pn} playerSub={q[pn]["m_PlayerSubPrograms"]["Array"].Children.Sum(z=>z["Array"].Children.Count)}");
     foreach(var cb in c["m_ConstantBuffers"]["Array"]){ Console.WriteLine($"  cbuffer {ni[cb["m_NameIndex"].AsInt]} size={cb["m_Size"].AsInt}"); foreach(var v in cb["m_VectorParams"]["Array"])Console.WriteLine($"    vec {ni[v["m_NameIndex"].AsInt]} @{v["m_Index"].AsInt} dim={v["m_Dim"].AsInt}"); foreach(var v in cb["m_MatrixParams"]["Array"])Console.WriteLine($"    mat {ni[v["m_NameIndex"].AsInt]} @{v["m_Index"].AsInt}"); }
     foreach(var v in c["m_ConstantBufferBindings"]["Array"])Console.WriteLine($"  bind cb {ni[v["m_NameIndex"].AsInt]} slot={v["m_Index"].AsInt}"); foreach(var v in c["m_TextureParams"]["Array"])Console.WriteLine($"  tex {ni[v["m_NameIndex"].AsInt]} slot={v["m_Index"].AsInt} sampler={v["m_SamplerIndex"].AsInt}"); } } } }
 am.UnloadAll(true); return r; }
var A=Load(args[0],true); var B=Load(args[1],false); int same=0; var diff=new List<string>(); foreach(var x in A){ if(!B.TryGetValue(x.Key,out var y)){diff.Add("thieu "+x.Key);continue;} if(x.Value.d.AsSpan().SequenceEqual(y.d)&&x.Value.t==y.t)same++; else diff.Add($"khac type={x.Value.t} id={x.Key.Item2}"); }
Console.WriteLine($"goc={A.Count} moi={B.Count} giong={same} khac={diff.Count}: {string.Join("; ",diff.Take(6))}");
