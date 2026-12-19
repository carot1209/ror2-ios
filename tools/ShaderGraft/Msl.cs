// Chỉnh mã MSL do HLSLcc sinh: bỏ biến không dùng, gộp constant buffer thành một khối, tính offset theo quy tắc Metal.
using System.Text.RegularExpressions;
public record Field(string Type,string Name,int Arr,int Off);
// Khối instancing (UnityInstancing_*) là con trỏ tới mảng struct: Elem = kiểu phần tử, Arr = tên biến mảng, Count = cỡ mảng khai báo
// (Unity dùng 2 = "mảng co giãn" trên cả D3D11 và Metal), ESize = cỡ phần tử theo quy tắc Metal; Vars là offset trong phần tử.
public class CbOut{ public string Name=""; public int Slot,Size; public List<(string Cb,string Var,int Off)> Vars=new(); public string? Elem,Arr; public int Count,ESize; }
public static class Msl{
 static int Up(int x,int a)=>(x+a-1)/a*a;
 static List<(string t,string n,int arr)> Members(string body)=>Regex.Matches(body,@"^\s*(\w+)\s+(\w+)(?:\[(\d+)\])?;",RegexOptions.Multiline).Select(m=>(m.Groups[1].Value,m.Groups[2].Value,m.Groups[3].Success?int.Parse(m.Groups[3].Value):0)).ToList();
 static (int size,int align) Scalar(string t){ var m=Regex.Match(t,@"^(float|int|uint|half|short|ushort)([234]?)$"); if(!m.Success)throw new Exception("kieu MSL la: "+t); int b=m.Groups[1].Value is "half" or "short" or "ushort"?2:4; int n=m.Groups[2].Value==""?1:int.Parse(m.Groups[2].Value); int s=b*(n==3?4:n); return(s,s); }
 static (int size,int align) Size(string t,Dictionary<string,string> defs){ if(!defs.TryGetValue(t,out var d))return Scalar(t); int at=0,al=1; foreach(var f in Members(d)){ var z=Size(f.t,defs); at=Up(at,z.align)+z.size*Math.Max(1,f.arr); al=Math.Max(al,z.align);} return(Up(at,al),al); }
 public static string Strip(string n)=>Regex.Replace(n,@"^hlslcc_mtx\dx\d","");
 public static (string src,List<CbOut> cbs) Merge(string src,bool vertex){
  src=src.Replace("\r\n","\n"); int mi=src.IndexOf("xlatMtlMain(",StringComparison.Ordinal); if(mi<0)throw new Exception("khong thay main"); int a0=mi+12,a1=src.IndexOf(")\n{\n",a0,StringComparison.Ordinal); if(a1<0)throw new Exception("khong thay than ham");
  var args=Regex.Split(src[a0..a1],@"\s*,\s*\n").Select(x=>x.Trim()).Where(x=>x!="").ToList(); string head=src[..a0],body=src[(a1+4)..];
  var defs=new Dictionary<string,string>(); foreach(Match m in Regex.Matches(head,@"struct (\w+)\n\{\n(.*?)\};\n",RegexOptions.Singleline))defs[m.Groups[1].Value]=m.Groups[2].Value;
  var cbArgs=args.Select(x=>(x,m:Regex.Match(x,@"^constant (\w+_Type)& (\w+) \[\[ buffer\((\d+)\) \]\]$"))).Where(z=>z.m.Success).ToList();
  // Instancing: HLSLcc viết "const constant <Phần tử>_Type* UnityInstancing_X [[ buffer(n) ]]" (đo từ RefInst, giống hệt mã Unity tự sinh).
  var ptrArgs=args.Select(x=>(x,m:Regex.Match(x,@"^const constant (\w+_Type)\* (UnityInstancing_\w+) \[\[ buffer\((\d+)\) \]\]$"))).Where(z=>z.m.Success).ToList();
  var rest=args.Where(x=>!cbArgs.Any(c=>c.x==x)&&!ptrArgs.Any(c=>c.x==x)).ToList();
  if(rest.Any(x=>x.Contains("[[ buffer(")))throw new Exception("co structured buffer, chua ho tro");
  var merged=new List<(string type,string name)>(); var outp=new List<CbOut>(); var keep=new List<(string type,string name)>();
  foreach(var c in cbArgs){ string t=c.m.Groups[1].Value,n=c.m.Groups[2].Value; var used=Regex.Matches(body,@"\b"+n+@"\.(\w+)").Select(z=>z.Groups[1].Value).ToHashSet(); bool inst=n.StartsWith("UnityInstancing")||n.StartsWith("UnityDrawCallInfo");
   var ms=Members(defs[t]).Where(f=>inst?!f.n.StartsWith("hb_pad"):used.Contains(f.n)).ToList(); if(ms.Any(f=>f.n.StartsWith("hb_pad")))throw new Exception("doc bien khong ro ten trong "+n);
   var old=$"struct {t}\n{{\n{defs[t]}}};\n"; if(!head.Contains(old))throw new Exception("khong thay struct "+t);
   if(ms.Count==0){ head=head.Replace(old,""); defs.Remove(t); continue; }
   defs[t]=string.Concat(ms.Select(f=>$"    {f.t} {f.n}{(f.arr>0?$"[{f.arr}]":"")};\n")); head=head.Replace(old,$"struct {t}\n{{\n{defs[t]}}};\n"); (inst?keep:merged).Add((t,n)); }
  void Walk(CbOut o,string cb,string t,int bas){ int at=0; foreach(var f in Members(defs[t])){ var z=Size(f.t,defs); at=Up(at,z.align); o.Vars.Add((cb,Strip(f.n),bas+at)); at+=z.size*Math.Max(1,f.arr);} }
  var newArgs=new List<string>(); string pre="",gdef=""; int slot=0;
  if(merged.Count>0){ var o=new CbOut{Name=vertex?"VGlobals":"FGlobals",Slot=slot++}; int at=0,al=1; foreach(var m in merged){ var z=Size(m.type,defs); at=Up(at,z.align); Walk(o,m.name,m.type,at); at+=z.size; al=Math.Max(al,z.align); gdef+=$"    {m.type} {m.name};\n"; pre+=$"    constant {m.type}& {m.name} = hb.{m.name};\n"; }
   o.Size=Up(at,al); outp.Add(o); gdef=$"struct HbGlobals_Type\n{{\n{gdef}}};\n\n"; newArgs.Add($"constant HbGlobals_Type& hb [[ buffer({o.Slot}) ]]"); }
  foreach(var k in keep){ var o=new CbOut{Name=k.name,Slot=slot++,Size=Size(k.type,defs).size}; Walk(o,k.name,k.type,0); outp.Add(o); newArgs.Add($"constant {k.type}& {k.name} [[ buffer({o.Slot}) ]]"); }
  foreach(var c in ptrArgs){ string et=c.m.Groups[1].Value,n=c.m.Groups[2].Value;
   if(!defs.TryGetValue(n+"_Type",out var wrap))throw new Exception("khong thay struct "+n+"_Type"); var wm=Members(wrap); if(wm.Count!=1||wm[0].t!=et||wm[0].arr<1)throw new Exception("struct instancing la: "+n);
   if(!Regex.IsMatch(body,@"\b"+n+@"\["))continue; // không dùng: bỏ khỏi danh sách tham số
   var z=Size(et,defs); var o=new CbOut{Name=n,Slot=slot++,Elem=et,Arr=wm[0].n,Count=wm[0].arr,ESize=z.size,Size=z.size*wm[0].arr};
   int at=0; foreach(var f in Members(defs[et])){ var q=Size(f.t,defs); at=Up(at,q.align); if(!f.n.StartsWith("hb_pad"))o.Vars.Add((n,Strip(f.n),at)); at+=q.size*Math.Max(1,f.arr); }
   outp.Add(o); newArgs.Add($"const constant {et}* {n} [[ buffer({o.Slot}) ]]"); }
  newArgs.AddRange(rest); int fn=head.LastIndexOf(vertex?"vertex ":"fragment ",StringComparison.Ordinal); if(fn<0)throw new Exception("khong thay khai bao ham"); int ln=head.LastIndexOf('\n',fn)+1; 
  // thuộc tính như [[early_fragment_tests]] đứng trên cùng dòng hoặc dòng trước vẫn giữ nguyên vì chỉ chèn struct phía trước struct Mtl_
  int ins=Regex.Match(head,@"struct Mtl_\w+\n") is{Success:true} mm?mm.Index:ln; head=head.Insert(ins,gdef);
  return(head+"\n    "+string.Join(",\n    ",newArgs)+")\n{\n"+pre+body,outp); }
 // static_assert để trình biên dịch Metal xác nhận offset và kích thước ta đã tính
 public static string Asserts(string src,List<CbOut> cbs){ var o=new System.Text.StringBuilder(); foreach(var c in cbs){ bool hb=c.Name is "VGlobals" or "FGlobals"; string top=hb?"HbGlobals_Type":c.Name+"_Type";
  if(c.Elem!=null){ o.Append($"static_assert(sizeof({c.Elem})=={c.ESize},\"size\");\n"); var em=Regex.Match(src,$@"struct {c.Elem}\n\{{\n(.*?)\}};",RegexOptions.Singleline); foreach(var(_,v,off)in c.Vars){ var real=Members(em.Groups[1].Value).First(f=>Strip(f.n)==v).n; o.Append($"static_assert(__builtin_offsetof({c.Elem},{real})=={off},\"{v}\");\n"); } continue; }
  o.Append($"static_assert(sizeof({top})=={c.Size},\"size\");\n");
  foreach(var(cb,v,off)in c.Vars){ var m=Regex.Match(src,$@"struct {cb}_Type\n\{{\n(.*?)\}};",RegexOptions.Singleline); var real=Members(m.Groups[1].Value).First(f=>Strip(f.n)==v).n; o.Append(hb?$"static_assert(__builtin_offsetof({top},{cb})+__builtin_offsetof({cb}_Type,{real})=={off},\"{v}\");\n":$"static_assert(__builtin_offsetof({top},{real})=={off},\"{v}\");\n"); } } return o.ToString(); } }
