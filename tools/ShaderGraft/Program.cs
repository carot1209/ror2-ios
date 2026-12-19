// Ghép shader Metal vào bundle đã chuyển sang iOS. Đọc DXBC ngay trong bundle, dịch bằng hlslcc_cli, ghi lại object Shader theo định dạng Unity 2021.3 Metal.
// ShaderGraft <bundle vào> <bundle ra> <hlslcc_cli.exe> <thư mục tạm>
// ShaderGraft <file dữ liệu vào> <file ra> <hlslcc_cli.exe> <thư mục tạm> --kho <kho.assets>
//   File dữ liệu ngoài bundle (đã qua DataConv) không có type tree: cấy từ kho (TypeTreeKho), ghi ra cũng không type tree.
using AssetsTools.NET; using AssetsTools.NET.Extra; using AssetsTools.NET.Extra.Decompressors.LZ4; using System.Diagnostics; using System.Security.Cryptography; using System.Text;
if (args.Length > 0 && args[0] == "--stats") return Stats.Run(args[1..]);
if (args.Length > 0 && args[0] == "--rechunk") return Rechunk.Run(args[1..]);
const int Version=0x0c0a75ba; string src=Path.GetFullPath(args[0]),dst=Path.GetFullPath(args[1]),exe=Path.GetFullPath(args[2]),tmp=Path.GetFullPath(args[3]);
if(dst.Contains("Epic Games",StringComparison.OrdinalIgnoreCase)||src==dst){Console.Error.WriteLine("Từ chối ghi vào thư mục game");return 2;}
foreach(var d in new[]{"dx","mt","out"})Directory.CreateDirectory(Path.Combine(tmp,d));
string kho=args.Length>5&&args[4]=="--kho"?Path.GetFullPath(args[5]):null; bool isB; using(var fs=File.OpenRead(src)){var h=new byte[7];fs.ReadExactly(h);isB=Encoding.ASCII.GetString(h)=="UnityFS";}
var am=new AssetsManager(); BundleFileInstance b=null; List<AssetBundleDirectoryInfo> dirs=null; var insts=new List<AssetsFileInstance>();
if(isB){ b=am.LoadBundleFile(src,true); dirs=b.file.BlockAndDirInfo.DirectoryInfos; for(int k=0;k<dirs.Count;k++)if(b.file.IsAssetsFile(k)&&(dirs[k].Flags&4)!=0)insts.Add(am.LoadAssetsFileFromBundle(b,k,false)); }
else{ if(kho==null)throw new Exception("file khong phai bundle: can --kho"); var fi=am.LoadAssetsFile(src,false); Console.WriteLine($"cay type tree {Kho.Inject(fi.file,kho)}/{fi.file.Metadata.TypeTreeTypes.Count} loai"); insts.Add(fi); }
 var work=new List<(AssetsFileInstance i,AssetFileInfo a,AssetTypeValueField f,string name,List<byte[]> seg)>(); var progs=new Dictionary<string,(Params P,bool vs)>(); var ids=new Dictionary<(int,string),string>(); int skipped=0;
static byte[] Arr(AssetTypeValueField f)=>f.Value==null?f.Children.Select(x=>x.AsByte).ToArray():f.AsByteArray;
static ReadOnlySpan<byte> Entry(List<byte[]> seg,int e)=>seg[BitConverter.ToInt32(seg[0],12+e*12)].AsSpan(BitConverter.ToInt32(seg[0],4+e*12),BitConverter.ToInt32(seg[0],8+e*12));
IEnumerable<(string key,AssetTypeValueField pr,int t,int v,bool vs)> Variants(AssetTypeValueField f){ int si=0; foreach(var s in f["m_ParsedForm"]["m_SubShaders"]["Array"]){ int pi=0; foreach(var p in s["m_Passes"]["Array"]){ foreach(var pn in new[]{"progVertex","progFragment"}){ var sub=p[pn]["m_PlayerSubPrograms"]["Array"]; for(int t=0;t<sub.Children.Count;t++)for(int v=0;v<sub[t]["Array"].Children.Count;v++)yield return($"{si}.{pi}.{pn}.{t}.{v}",p[pn],t,v,pn=="progVertex"); } pi++; } si++; } }
// 1. Bóc DXBC, dựng RDEF
foreach(var i in insts){ if(i.file.Metadata.TargetPlatform!=9)throw new Exception("bundle chua doi sang iOS (chay BundleConv truoc)");
 foreach(var a in i.file.GetAssetsOfType(48)){ var f=am.GetBaseField(i,a); var name=f["m_ParsedForm"]["m_Name"].AsString; if(f["platforms"]["Array"].Children.Count!=1||f["platforms"]["Array"][0].AsUInt!=4){Console.WriteLine($"  bo qua {name}: khong phai D3D11");continue;}
  bool other=f["m_ParsedForm"]["m_SubShaders"]["Array"].Children.SelectMany(s=>s["m_Passes"]["Array"].Children).Any(p=>new[]{"progGeometry","progHull","progDomain"}.Any(n=>p[n]["m_PlayerSubPrograms"]["Array"].Children.Any(t=>t["Array"].Children.Count>0))); if(other){Console.WriteLine($"  bo qua {name}: co geometry/tessellation");skipped++;continue;}
  var raw=Arr(f["compressedBlob"]["Array"]); var o=f["offsets"]["Array"][0]["Array"];var c=f["compressedLengths"]["Array"][0]["Array"];var d=f["decompressedLengths"]["Array"][0]["Array"]; var seg=new List<byte[]>();
  for(int s=0;s<o.Children.Count;s++){ var u=new byte[(int)d[s].AsUInt]; using var lz=new Lz4DecoderStream(new MemoryStream(raw,(int)o[s].AsUInt,(int)c[s].AsUInt)); int r=0,n; while(r<u.Length&&(n=lz.Read(u,r,u.Length-r))>0)r+=n; seg.Add(u); }
  if(o.Children.Count>1||seg[0].Length>(8<<20))Console.WriteLine($"  doan goc {name}: "+string.Join(",",seg.Select(z=>z.Length)));
  int wi=work.Count; work.Add((i,a,f,name,seg));
  foreach(var x in Variants(f)){ var P=Ni(f,x.key,x.pr); UnityParams.Blob(Entry(seg,(int)x.pr["m_ParameterBlobIndices"]["Array"][x.t]["Array"][x.v].AsUInt).ToArray(),P); var e=Entry(seg,(int)x.pr["m_PlayerSubPrograms"]["Array"][x.t]["Array"][x.v]["m_BlobIndex"].AsUInt).ToArray(); var pe=Parse(e); int q=pe.data.AsSpan().IndexOf("DXBC"u8); if(q<0)throw new Exception(name+": khong co DXBC");
   var full=Rdef.Add(pe.data.AsSpan(q).ToArray(),P); var id=Convert.ToHexString(SHA1.HashData(full))[..16]; ids[(wi,x.key)]=id; if(progs.TryAdd(id,(P,x.vs)))File.WriteAllBytes(Path.Combine(tmp,"dx",id+".dxbc"),full); } } }
Params Ni(AssetTypeValueField f,string key,AssetTypeValueField pr){ var z=key.Split('.'); var p=f["m_ParsedForm"]["m_SubShaders"]["Array"][int.Parse(z[0])]["m_Passes"]["Array"][int.Parse(z[1])]; return UnityParams.Common(pr["m_CommonParameters"],p["m_NameIndices"]["Array"].Children.ToDictionary(q=>q["second"].AsInt,q=>q["first"].AsString)); }
static (byte[] kw,byte[] data,byte[] tail) Parse(byte[] e){ int p=24,n=BitConverter.ToInt32(e,p); p+=4; for(int q=0;q<n;q++){int l=BitConverter.ToInt32(e,p); p+=4+((l+3)&~3);} var kw=e[24..p]; int len=BitConverter.ToInt32(e,p); p+=4; var data=e[p..(p+len)]; p+=(len+3)&~3; return(kw,data,e[p..]); }
// 2. Dịch
// HLSLcc có thể sập (segfault) trên một chương trình: ghi chương trình đó là lỗi rồi chạy tiếp phần còn lại.
// Chương trình FAIL hoặc làm sập được đưa vào bad: shader chứa nó giữ nguyên D3D11 (bước 4), không làm hỏng cả bundle.
var bad=new Dictionary<string,string>(); var todo=progs.Keys.ToList(); int okAll=0;
while(todo.Count>0){ File.WriteAllLines(Path.Combine(tmp,"list.txt"),todo); var psi=new ProcessStartInfo(exe){RedirectStandardOutput=true,RedirectStandardError=true}; foreach(var z in new[]{Path.Combine(tmp,"list.txt"),Path.Combine(tmp,"dx"),Path.Combine(tmp,"mt")})psi.ArgumentList.Add(z);
 string so; int code; using(var pr=Process.Start(psi)!){ var er=pr.StandardError.ReadToEndAsync(); so=pr.StandardOutput.ReadToEnd(); pr.WaitForExit(); code=pr.ExitCode; }
 var done=new HashSet<string>(); string? cur=null;
 foreach(var l in so.Split('\n').Select(z=>z.TrimEnd('\r'))){ if(l.StartsWith("BEGIN ")){cur=l[6..];continue;} if(l.StartsWith("OK ")){okAll++;done.Add(l[3..]);cur=null;} else if(l.StartsWith("FAIL ")){bad[l[5..]]="hlslcc FAIL";done.Add(l[5..]);cur=null;} }
 if(cur!=null){ bad[cur]="hlslcc sap (ma thoat "+code+")"; done.Add(cur); Console.WriteLine($"  hlslcc sap o {cur}"); }
 else if(done.Count<todo.Count) throw new Exception("hlslcc dung giua chung, ma thoat "+code);
 todo=todo.Where(z=>!done.Contains(z)).ToList(); }
Console.WriteLine($"dich {okAll}/{progs.Count}, loi {bad.Count}");
// 3. Dựng entry
var metal=new Dictionary<string,(byte[] par,string src,List<(string,int)> inp)>();
// Chương trình chưa hỗ trợ (instancing, structured buffer...) không làm dừng cả file: shader chứa nó được giữ nguyên D3D11 và ghi tên ở bước 4.
foreach(var(id,(P,vs))in progs){ if(bad.ContainsKey(id))continue; try{ var bind=File.ReadAllLines(Path.Combine(tmp,"mt",id+".metal.bind")).Select(l=>l.Split(' ')).Where(l=>l.Length>2).ToList(); if(bind.Any(l=>l[0]=="buf"))throw new Exception("structured buffer"); var(s,cbs)=Msl.Merge(File.ReadAllText(Path.Combine(tmp,"mt",id+".metal")),vs); File.WriteAllText(Path.Combine(tmp,"out",id+".metal"),s+"\n"+Msl.Asserts(s,cbs));
 var w=new Wr(); w.I(Version); w.I(cbs.Count+1); w.S("");w.I(0);w.I(0);w.I(0);
 foreach(var c in cbs){ w.S(c.Name); w.I(c.Size);
  // Khối instancing: không biến thường, một struct mảng (tên, offset 0, cỡ mảng, cỡ phần tử Metal) như Unity tự ghi (đo từ RefInst iOS).
  if(c.Elem!=null){ var sv=P.Cbs[c.Name].Vars.FirstOrDefault(z=>z.N==c.Arr&&z.Mem!=null)??throw new Exception("thieu struct "+c.Arr+" trong "+c.Name); w.I(0); w.I(1); w.S(c.Arr!); w.I(0); w.I(c.Count); w.I(c.ESize); w.I(c.Vars.Count); foreach(var(_,vn,off)in c.Vars)w.Var(sv.Mem!.First(z=>z.N==vn),off); continue; }
  var plain=new List<(V v,int off)>(); var st=new List<(V v,int off)>(); foreach(var(cb,vn,off)in c.Vars){ var cn=cb is "VGlobals" or "FGlobals"?"$Globals":cb; var v=P.Cbs[cn].Vars.First(z=>z.N==vn); (v.Mem!=null?st:plain).Add((v,off)); } w.I(plain.Count); foreach(var(v,off)in plain)w.Var(v,off); if(st.Count>0)throw new Exception("bien struct ngoai instancing chua ho tro"); w.I(0); }
 var tex=bind.Where(l=>l[0]=="tex").ToList(); var smp=P.Smp; w.I(cbs.Count+tex.Count+smp.Count); foreach(var t in tex){ int ix=int.Parse(t[2]); w.S(t[1]);w.I(0);w.I(ix);w.I(int.Parse(t[3]));w.I(P.Dim[ix]); } foreach(var c in cbs){w.S(c.Name);w.I(1);w.I(c.Slot);w.I(0);} foreach(var(bp,nm)in smp){w.S("");w.I(4);w.I(int.Parse(nm[3..]));w.I(bp);}
 metal[id]=(w.Done(),s,bind.Where(l=>l[0]=="in").Select(l=>(l[1],int.Parse(l[2]))).ToList()); }catch(Exception e){bad[id]=e.Message;} }
static int Chan(string s){ var n=s.TrimEnd("0123456789".ToCharArray()); int ix=s.Length>n.Length?int.Parse(s[n.Length..]):0; return n switch{"POSITION"=>0,"NORMAL"=>1,"TANGENT"=>2,"COLOR"=>3,"TEXCOORD"=>4+ix,"BLENDWEIGHT" or "BLENDWEIGHTS"=>12,"BLENDINDICES"=>13,_=>throw new Exception("kenh dinh la: "+s)}; }
int total=0; foreach(var(wo,wi)in work.Select((x,n)=>(x,n))){ var f=wo.f; var badp=Variants(f).Select(x=>ids[(wi,x.key)]).Where(bad.ContainsKey).Distinct().ToList(); if(badp.Count>0){Console.WriteLine($"  bo qua {wo.name}: {bad[badp[0]]} ({badp.Count} chuong trinh)");skipped++;continue;} var ent=new List<byte[]>(); var map=new Dictionary<string,int>(); int Put(byte[] e){ var h=Convert.ToHexString(SHA1.HashData(e)); if(!map.TryGetValue(h,out var n)){map[h]=n=ent.Count;ent.Add(e);} return n; }
 foreach(var x in Variants(f).ToList()){ total++; var id=ids[(wi,x.key)]; var m=metal[id]; var sp=x.pr["m_PlayerSubPrograms"]["Array"][x.t]["Array"][x.v]; var pe=Parse(Entry(wo.seg,(int)sp["m_BlobIndex"].AsUInt).ToArray()); var code=Encoding.UTF8.GetBytes(m.src); var w=new Wr(); w.I(Version);w.I(x.vs?23:24);for(int q=0;q<4;q++)w.I(0); w.B(pe.kw); w.I(0x3c+code.Length);
  w.I(unchecked((int)0xf00dcafe));w.I(0x30);w.I(5);w.I(0x3c);for(int q=0;q<5;q++)w.I(0);w.I(5);w.I(-1);w.I(0); w.B(Encoding.ASCII.GetBytes("xlatMtlMain\0")); w.B(code); w.Pad(); var ch=x.vs?m.inp.Select(z=>(s:Chan(z.Item1),t:13+z.Item2)).OrderBy(z=>z.s).ToList():new(); w.I(ch.Aggregate(0,(q,z)=>q|1<<z.s)); w.I(ch.Count); foreach(var z in ch){w.I(z.s);w.I(z.t);}
  if(x.vs){ int dm=BitConverter.ToInt32(pe.tail,0); if((ch.Aggregate(0,(q,z)=>q|1<<z.s)&~dm)!=0)Console.WriteLine($"  CANH BAO {wo.name} {x.key}: kenh dinh D3D=0x{dm:x} Metal=0x{ch.Aggregate(0,(q,z)=>q|1<<z.s):x}"); }
  x.pr["m_ParameterBlobIndices"]["Array"][x.t]["Array"][x.v].AsUInt=(uint)Put(m.par); sp["m_BlobIndex"].AsUInt=(uint)Put(w.Done()); sp["m_GpuProgramType"].AsInt=x.vs?23:24; }
 foreach(var s in f["m_ParsedForm"]["m_SubShaders"]["Array"])foreach(var p in s["m_Passes"]["Array"])foreach(var pn in new[]{"progVertex","progFragment"}){ foreach(var an in new[]{"m_PlayerSubPrograms","m_ParameterBlobIndices"}){ var t=p[pn][an]["Array"]; if(t.Children.Count==0)continue; if(t.Children.Count!=4||Enumerable.Range(0,3).Any(q=>t[q]["Array"].Children.Count>0))throw new Exception(wo.name+": tier la"); var full=t[3]["Array"].Children; for(int q=0;q<3;q++)t[q]["Array"].Children=full; t[3]["Array"].Children=new(); }
  foreach(var arr in p[pn]["m_CommonParameters"].Children)arr["Array"].Children.Clear(); }
 // Chia đoạn đúng định dạng Unity 2021.3 (đo từ "doan goc" và báo cáo sập shell-v11):
 //  - 1 đoạn (bảng + mọi entry <= SegMax): đoạn 0 chứa bảng nối tiếp các entry (sg = 0).
 //  - Nhiều đoạn (> SegMax): đoạn 0 CHỈ chứa bảng mục lục (4 + 12*N byte); mọi entry nằm từ đoạn 1 trở đi (sg >= 1).
 //    Khi Shader.maximumChunksOverride > 0, Unity lấy chỉ số đoạn bằng sg - 1; để entry ở sg = 0 sẽ tràn về -1 và sập.
 const int SegMax=1<<20; long headLen=4L+12L*ent.Count, totLen=headLen+ent.Sum(e=>(long)e.Length);
 var segs=new List<MemoryStream>{new()}; var tab=new List<(int off,int len,int sg)>();
 if(totLen<=SegMax){ long cur=headLen; foreach(var e in ent){ tab.Add(((int)cur,e.Length,0)); cur+=e.Length; } }
 else{ segs.Add(new()); long cur=0; foreach(var e in ent){ if(cur+e.Length>SegMax&&cur>0){ segs.Add(new()); cur=0; } tab.Add(((int)cur,e.Length,segs.Count-1)); cur+=e.Length; } }
 var head=new Wr(); head.I(ent.Count); foreach(var(off,len,sg)in tab){head.I(off);head.I(len);head.I(sg);} segs[0].Write(head.Done()); for(int q=0;q<ent.Count;q++)segs[tab[q].sg].Write(ent[q]);
 var raws=segs.Select(z=>z.ToArray()).ToList(); var cbs2=raws.Select(z=>LZ4ps.LZ4Codec.Encode32HC(z,0,z.Length)).ToList(); var cb=cbs2.SelectMany(z=>z).ToArray();
 f["platforms"]["Array"][0].AsUInt=14; foreach(var(n,vals)in new[]{("offsets",cbs2.Select((z,q)=>cbs2.Take(q).Sum(y=>y.Length)).ToList()),("compressedLengths",cbs2.Select(z=>z.Length).ToList()),("decompressedLengths",raws.Select(z=>z.Length).ToList())}){ var r=f[n]["Array"][0]["Array"]; var tmpl=r[0]; r.Children=vals.Select(v=>{ var c=ValueBuilder.DefaultValueFieldFromTemplate(tmpl.TemplateField); c.AsUInt=(uint)v; return c; }).ToList(); }
 var ca=f["compressedBlob"]["Array"]; if(ca.Value==null||ca.Children?.Count>0)throw new Exception("compressedBlob khong phai byte array"); ca.AsByteArray=cb; wo.a.SetNewData(f); Console.WriteLine($"  ghep {wo.name}: {ent.Count} entry, doan {string.Join(",",raws.Select(z=>z.Length))} byte"); }
Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
if(isB){ for(int k=0;k<dirs.Count;k++)if(b.file.IsAssetsFile(k)&&(dirs[k].Flags&4)!=0)dirs[k].SetNewData(am.LoadAssetsFileFromBundle(b,k,false).file); using(var w=new AssetsFileWriter(dst))b.file.Write(w); }
else{ insts[0].file.Metadata.TypeTreeEnabled=false; using(var w=new AssetsFileWriter(dst))insts[0].file.Write(w,0); } am.UnloadAll(true); Console.WriteLine($"shader={work.Count} bo qua={skipped} variant={total}"); return 0;
class Wr{ MemoryStream m=new(); public void I(int v)=>m.Write(BitConverter.GetBytes(v)); public void B(byte[] x)=>m.Write(x); public void Pad(){while(m.Position%4!=0)m.WriteByte(0);} public void S(string s){var x=Encoding.UTF8.GetBytes(s);I(x.Length);B(x);Pad();} public void Var(V v,int off){S(v.N);I(v.Type);I(v.Rows);I(v.Cols);I(v.Mat?1:0);I(v.Arr);I(off);} public byte[] Done()=>m.ToArray(); }
