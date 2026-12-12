// Đọc shader trong bundle, giải nén blob và xem các chunk DXBC còn lại gì. Chỉ đọc.
using AssetsTools.NET; using AssetsTools.NET.Extra; using AssetsTools.NET.Extra.Decompressors.LZ4; using System.Text; using System.Security.Cryptography;
var chunks=new SortedDictionary<string,int>(); var models=new SortedDictionary<string,int>(); var uniq=new HashSet<string>(); var seen=new HashSet<string>();
int total=0,shaders=0,fail=0; long bytes=0; var ops=new Dictionary<string,HashSet<string>>(); var dis=new Dictionary<string,int>();
var files=Directory.Exists(args[0])?Directory.GetFiles(args[0],"*.bundle",SearchOption.AllDirectories):new[]{args[0]};
foreach(var p in files){ var am=new AssetsManager(); try{ var b=am.LoadBundleFile(p,true);
 for(int k=0;k<b.file.BlockAndDirInfo.DirectoryInfos.Count;k++){ if(!b.file.IsAssetsFile(k))continue; var i=am.LoadAssetsFileFromBundle(b,k,false);
  foreach(var a in i.file.GetAssetsOfType(48)){ var f=am.GetBaseField(i,a); var blob=f["compressedBlob"]["Array"]; byte[] cb=blob.Children.Count>0&&blob.Value==null?blob.Children.Select(x=>x.AsByte).ToArray():blob.AsByteArray;
   if(cb==null||cb.Length==0)continue; var h=Convert.ToHexString(SHA1.HashData(cb)); if(!seen.Add(h))continue; shaders++; var name=f["m_ParsedForm"]["m_Name"].AsString;
   var off=f["offsets"]["Array"][0]["Array"]; var cl=f["compressedLengths"]["Array"][0]["Array"]; var dl=f["decompressedLengths"]["Array"][0]["Array"];
   for(int s=0;s<off.Children.Count;s++){ try{ int o=(int)off[s].AsUInt,c=(int)cl[s].AsUInt,d=(int)dl[s].AsUInt; var outb=new byte[d]; using(var lz=new Lz4DecoderStream(new MemoryStream(cb,o,c))) { int r=0,n; while(r<d&&(n=lz.Read(outb,r,d-r))>0)r+=n; if(r!=d)throw new Exception("lz4"); }
     for(int x=0;x+32<d;x++){ if(outb[x]!='D'||outb[x+1]!='X'||outb[x+2]!='B'||outb[x+3]!='C')continue; int sz=BitConverter.ToInt32(outb,x+24),cc=BitConverter.ToInt32(outb,x+28); if(sz<=32||x+sz>d||cc<1||cc>16)continue;
       total++; bytes+=sz; uniq.Add(Convert.ToHexString(SHA1.HashData(outb.AsSpan(x,sz)))); var tags=new List<string>();
       for(int q=0;q<cc;q++){ int co=x+BitConverter.ToInt32(outb,x+32+q*4); var t=Encoding.ASCII.GetString(outb,co,4); tags.Add(t); if(t is "SHDR" or "SHEX"){ uint v=BitConverter.ToUInt32(outb,co+8); var m=$"{((v>>16)switch{0=>"ps",1=>"vs",2=>"gs",3=>"hs",4=>"ds",5=>"cs",_=>"?"})}_{(v>>4)&15}_{v&15}"; models[m]=models.GetValueOrDefault(m)+1; } }
       var tg=string.Join("+",tags); chunks[tg]=chunks.GetValueOrDefault(tg)+1;
       if(args.Length>2&&name==args[1]&&dis.GetValueOrDefault(name)<6){ int n=dis[name]=dis.GetValueOrDefault(name)+1; Directory.CreateDirectory(args[2]); File.WriteAllBytes(Path.Combine(args[2],$"{n}.dxbc"),outb.AsSpan(x,sz).ToArray()); File.WriteAllBytes(Path.Combine(args[2],$"{n}.pre"),outb.AsSpan(Math.Max(0,x-96),Math.Min(96,x)).ToArray()); }
       x+=sz-1; }
   }catch(Exception e){fail++; if(fail<4)Console.WriteLine(name+": "+e.Message);} } } } }catch{} finally{am.UnloadAll(true);} }
Console.WriteLine($"object shader khac nhau={shaders} DXBC={total} DXBC khac nhau={uniq.Count} MB={bytes/1e6:N1} loi={fail}");
Console.WriteLine("chunks: "+string.Join(", ",chunks)); Console.WriteLine("models: "+string.Join(", ",models));
