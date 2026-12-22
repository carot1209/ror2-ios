// Vá RoR2.dll cho bản iOS. Chỉ sửa đúng các chỗ dưới đây; mọi thứ khác giữ nguyên.
//  1. Thêm trường public static Func<string, object, bool> RoR2.PlatformSystems.iosHook.
//  2. Đầu PlatformSystems.Init() và InitNetworkManagerSystem(GameObject): nếu iosHook != null và iosHook(tên, đối số) trả true
//     thì return. Code iOS (tools/GameShell/RoR2iOS) gán iosHook và dựng hệ thống chơi offline thay cho EOS.
//     Không bỏ qua kiểm tra bản quyền: phần quyền DLC (entitlementsSystem) do code iOS quyết định, mặc định KHÔNG có DLC.
//  3. RunReport.Init(): thư mục RunReports đổi từ Application.dataPath (chỉ đọc trên iOS) sang Application.persistentDataPath.
//  4. AK.Wwise.Unity.API.dll: DllImport("AkSoundEngine") -> "__Internal", và sinh AkStub.c: mỗi hàm Wwise một bản rỗng trả 0
//     (âm thanh im lặng; khi có thư viện Wwise iOS thật thì bỏ AkStub.c và liên kết thư viện đó). AkStub.c sinh ra từ DLL
//     nên chỉ nằm ở thư mục ra, không đưa lên repo mở.
//  5. HGCSharpUtils.dll: SearchableAttribute.Initialize() gọi LoadCachedAssemblies() (đọc StreamingAssets/
//     SearchableAttributeNames.txt có sẵn trong game) thay cho ScanAllAssemblies(). Đo trên iPhone 11 Pro Max (shell-v5):
//     quét reflection mọi thành viên của mọi kiểu trong Awake của scene đầu lâu hơn 19,5 giây, iOS giết app (0x8BADF00D).
//     Trước khi vá, kiểm file danh sách khớp với attribute thật trong DLL (đọc bằng Cecil); lệch thì dừng.
//  6. RoR2.dll Console.CacheConVars(): thành hàm rỗng. Hàm gốc quét reflection mọi trường của mọi kiểu rồi ghi ConVarNames.txt vào
//     StreamingAssets (chỉ đọc trên iOS: shell-v8 dừng ở 6%); log shell-v12: luồng chính đứng tới ~22 giây quanh chỗ này. Ngay sau đó
//     InternalInitConVarsCoroutine đọc ConVarNames.txt có sẵn và đăng ký lại đúng các ConVar ấy, nên lần quét là thừa.
//     Trước khi vá, kiểm danh sách phủ hết ConVar tĩnh trong DLL và không có ConVarProvider; lệch thì dừng.
//  7. AddressablesLoadHelper.CanLoadType(nhãn, gói): hỏi thêm PlatformSystems.iosLoadType(nhãn, gói); trả false thì không nạp loại đó.
//     Đây là chỗ lọc game có sẵn (JunkContent dùng qua loadOnlyExplicitTypes). Code iOS dùng để không nạp phần nặng của DLC.
//  8. SystemInitializerAttribute.ExecuteCoroutine và InitDuringStartupPhaseAttribute.Execute: gọi từng hàm khởi tạo qua
//     PlatformSystems.iosInvoke để code iOS ghi lỗi vào log và đi tiếp; bản gốc để một exception làm chết cả chuỗi khởi động.
// Gọi: R2Patcher <thư mục Managed của game> <thư mục ra>. Chỉ ghi RoR2.dll vào thư mục ra; DLL gốc không bị sửa.
using Mono.Cecil; using Mono.Cecil.Cil; using Mono.Cecil.Rocks;
string src = Path.GetFullPath(args[0]), dst = Path.GetFullPath(args[1]);
if (dst.Contains("Epic Games", StringComparison.OrdinalIgnoreCase) || src == dst) { Console.Error.WriteLine("Từ chối ghi vào thư mục game"); return 2; }
Directory.CreateDirectory(dst);
var res = new DefaultAssemblyResolver(); res.AddSearchDirectory(src);
using var asm = AssemblyDefinition.ReadAssembly(Path.Combine(src, "RoR2.dll"), new ReaderParameters { AssemblyResolver = res });
var m = asm.MainModule;
var ps = m.GetType("RoR2.PlatformSystems") ?? throw new Exception("khong thay PlatformSystems");
if (ps.Fields.Any(f => f.Name == "iosHook")) throw new Exception("RoR2.dll da va roi");
// Func<string, object, bool> lấy từ mscorlib mà RoR2.dll đang tham chiếu. Invoke phải giữ chữ ký gốc (trả về !2, tham số !0 !1)
// gắn lên kiểu generic đã đóng, nếu không IL2CPP không khớp được với định nghĩa (đo: "Sequence contains more than one matching element").
var funcDef = m.TypeSystem.Object.Resolve().Module.GetType("System.Func`3") ?? throw new Exception("khong thay Func`3");
var funcT = m.ImportReference(funcDef).MakeGenericInstanceType(m.TypeSystem.String, m.TypeSystem.Object, m.TypeSystem.Boolean);
var invDef = funcDef.Methods.Single(x => x.Name == "Invoke");
var invoke = new MethodReference(invDef.Name, invDef.ReturnType, funcT) { HasThis = invDef.HasThis, ExplicitThis = invDef.ExplicitThis, CallingConvention = invDef.CallingConvention };
foreach (var p in invDef.Parameters) invoke.Parameters.Add(new ParameterDefinition(p.ParameterType));
invoke = m.ImportReference(invoke);
var hook = new FieldDefinition("iosHook", FieldAttributes.Public | FieldAttributes.Static, funcT); ps.Fields.Add(hook);

void Guard(MethodDefinition md, bool passArg0)
{
    var il = md.Body.GetILProcessor(); var first = md.Body.Instructions[0];
    var seq = new List<Instruction> {
        il.Create(OpCodes.Ldsfld, hook), il.Create(OpCodes.Brfalse, first),
        il.Create(OpCodes.Ldsfld, hook), il.Create(OpCodes.Ldstr, md.Name), passArg0 ? il.Create(OpCodes.Ldarg_0) : il.Create(OpCodes.Ldnull),
        il.Create(OpCodes.Callvirt, invoke), il.Create(OpCodes.Brfalse, first), il.Create(OpCodes.Ret) };
    foreach (var x in seq) il.InsertBefore(first, x);
    Console.WriteLine($"  chen moc vao {ps.Name}.{md.Name}");
}
MethodDefinition One(TypeDefinition t, string name, int argc) => t.Methods.Single(x => x.Name == name && x.Parameters.Count == argc);
Guard(One(ps, "Init", 0), false);
var inm = One(ps, "InitNetworkManagerSystem", 1); if (!inm.IsStatic || inm.Parameters[0].ParameterType.FullName != "UnityEngine.GameObject") throw new Exception("InitNetworkManagerSystem la");
Guard(inm, true);

var rr = m.GetType("RoR2.RunReport") ?? throw new Exception("khong thay RunReport");
var rinit = One(rr, "Init", 0); int n = 0;
foreach (var ins in rinit.Body.Instructions)
    if (ins.OpCode == OpCodes.Call && ins.Operand is MethodReference mr && mr.DeclaringType.FullName == "UnityEngine.Application" && mr.Name == "get_dataPath")
    { ins.Operand = new MethodReference("get_persistentDataPath", mr.ReturnType, mr.DeclaringType); n++; }
if (n != 1) throw new Exception($"RunReport.Init: thay {n} cho dataPath, mong 1");
{
    // 6. ConVar: danh sách có sẵn phải phủ hết ConVar trong DLL thì mới bỏ lần quét.
    var con = m.GetType("RoR2.Console") ?? throw new Exception("khong thay RoR2.Console");
    var cl = File.ReadAllLines(Path.Combine(Path.GetDirectoryName(src)!, "StreamingAssets", "ConVarNames.txt")); var have = new HashSet<string>();
    for (int i = 0; i < cl.Length;) { var tn = cl[i++]; if (tn == "") continue; int c = int.Parse(cl[i++]); for (int q = 0; q < c; q++) have.Add(tn + "|" + cl[i++]); }
    bool IsConVar(TypeReference t) { var d = t.Resolve()?.BaseType?.Resolve(); while (d != null) { if (d.FullName == "RoR2.ConVar.BaseConVar") return true; d = d.BaseType?.Resolve(); } return false; }
    var need = new HashSet<string>();
    foreach (var t in m.GetTypes())
    {
        foreach (var f in t.Fields) if (f.IsStatic && !f.FieldType.IsGenericParameter && !f.FieldType.IsArray && IsConVar(f.FieldType)) need.Add(t.FullName.Replace('/', '+') + "|" + f.Name);
        foreach (var x in t.Methods) if (x.CustomAttributes.Any(c => c.AttributeType.Name == "ConVarProviderAttribute")) throw new Exception("co ConVarProvider: " + x.FullName);
    }
    var miss = need.Except(have).ToList();
    Console.WriteLine($"  ConVar: DLL {need.Count}, file {have.Count}, file thieu {miss.Count}");
    foreach (var x in miss) Console.WriteLine("    thieu " + x);
    if (need.Count < 100 || miss.Count > 0) throw new Exception("ConVarNames.txt khong phu het ConVar trong DLL, khong va");
    var cc = One(con, "CacheConVars", 0); var nb = new MethodBody(cc); nb.GetILProcessor().Emit(OpCodes.Ret); cc.Body = nb;
    Console.WriteLine("  Console.CacheConVars: bo quet reflection, dung ConVarNames.txt co san");
}
{
    // 7. Bộ lọc loại nội dung.
    var lt = new FieldDefinition("iosLoadType", FieldAttributes.Public | FieldAttributes.Static, funcT); ps.Fields.Add(lt);
    var cl = One(m.GetType("RoR2.ContentManagement.AddressablesLoadHelper"), "CanLoadType", 2);
    if (cl.IsStatic || cl.Parameters[0].ParameterType.FullName != "System.String" || cl.Parameters[1].ParameterType.Name != "ContentPack") throw new Exception("CanLoadType la");
    var il = cl.Body.GetILProcessor(); var first = cl.Body.Instructions[0];
    foreach (var x in new[] { il.Create(OpCodes.Ldsfld, lt), il.Create(OpCodes.Brfalse, first), il.Create(OpCodes.Ldsfld, lt), il.Create(OpCodes.Ldarg_1), il.Create(OpCodes.Ldarg_2),
        il.Create(OpCodes.Callvirt, invoke), il.Create(OpCodes.Brtrue, first), il.Create(OpCodes.Ldc_I4_0), il.Create(OpCodes.Ret) }) il.InsertBefore(first, x);
    Console.WriteLine("  CanLoadType: hoi them iosLoadType");
}
{
    // 8. Gọi hàm khởi tạo qua iosInvoke(đối tượng gọi được: MethodBase hoặc Action, null) -> kết quả.
    var objT = m.TypeSystem.Object; var fT = m.ImportReference(funcDef).MakeGenericInstanceType(objT, objT, objT);
    var inv3 = new MethodReference(invDef.Name, invDef.ReturnType, fT) { HasThis = true, CallingConvention = invDef.CallingConvention };
    foreach (var p in invDef.Parameters) inv3.Parameters.Add(new ParameterDefinition(p.ParameterType));
    inv3 = m.ImportReference(inv3);
    var fi = new FieldDefinition("iosInvoke", FieldAttributes.Public | FieldAttributes.Static, fT); ps.Fields.Add(fi);
    void Reroute(string type, string coroutine, Func<MethodReference, bool> isTarget)
    {
        var sm = m.GetType(type).NestedTypes.Single(t => t.Name.StartsWith("<" + coroutine + ">d__")); var mv = sm.Methods.Single(x => x.Name == "MoveNext"); int k = 0;
        foreach (var ins in mv.Body.Instructions.ToList())
        {
            if (ins.OpCode != OpCodes.Callvirt || ins.Operand is not MethodReference mr || !isTarget(mr)) continue;
            // Hàm phụ tĩnh cùng chữ ký ngăn xếp: nếu có iosInvoke thì gọi nó, không thì gọi như bản gốc.
            var h = new MethodDefinition("iosCall_" + coroutine, MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, mr.ReturnType);
            h.Parameters.Add(new ParameterDefinition(mr.DeclaringType)); foreach (var p in mr.Parameters) h.Parameters.Add(new ParameterDefinition(p.ParameterType));
            var il = h.Body.GetILProcessor(); var goc = il.Create(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldsfld, fi); il.Emit(OpCodes.Brfalse, goc); il.Emit(OpCodes.Ldsfld, fi); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldnull); il.Emit(OpCodes.Callvirt, inv3);
            if (mr.ReturnType.FullName == "System.Void") il.Emit(OpCodes.Pop); il.Emit(OpCodes.Ret);
            il.Append(goc); for (int q = 1; q < h.Parameters.Count; q++) il.Emit(OpCodes.Ldarg, h.Parameters[q]); il.Emit(OpCodes.Callvirt, mr); il.Emit(OpCodes.Ret);
            ps.Methods.Add(h); ins.OpCode = OpCodes.Call; ins.Operand = h; k++;
        }
        if (k != 1) throw new Exception($"{type}.{coroutine}: thay {k} cho goi, mong 1");
        Console.WriteLine($"  {type}.{coroutine}: goi qua iosInvoke");
    }
    Reroute("RoR2.SystemInitializerAttribute", "ExecuteCoroutine", r => r.Name == "Invoke" && r.DeclaringType.FullName == "System.Reflection.MethodBase" && r.Parameters.Count == 2);
    Reroute("RoR2.InitDuringStartupPhaseAttribute", "Execute", r => r.Name == "Invoke" && r.DeclaringType.FullName == "System.Action");
}
Console.WriteLine("  RunReport.Init: dataPath -> persistentDataPath");
asm.Write(Path.Combine(dst, "RoR2.dll"));
Console.WriteLine("ghi " + Path.Combine(dst, "RoR2.dll"));

// 4. Wwise
using (var ak = AssemblyDefinition.ReadAssembly(Path.Combine(src, "AK.Wwise.Unity.API.dll"), new ReaderParameters { AssemblyResolver = res }))
{
    var km = ak.MainModule;
    var old = km.ModuleReferences.Single(r => r.Name == "AkSoundEngine");
    var inner = km.ModuleReferences.FirstOrDefault(r => r.Name == "__Internal") ?? new ModuleReference("__Internal");
    if (!km.ModuleReferences.Contains(inner)) km.ModuleReferences.Add(inner);
    var stubs = new SortedDictionary<string, string>(StringComparer.Ordinal); var types = new SortedDictionary<string, string>(StringComparer.Ordinal); int moved = 0;
    foreach (var t in km.GetTypes()) foreach (var md in t.Methods)
    {
        if (!md.IsPInvokeImpl || md.PInvokeInfo.Module != old) continue;
        md.PInvokeInfo.Module = inner; moved++;
        string ep = string.IsNullOrEmpty(md.PInvokeInfo.EntryPoint) ? md.Name : md.PInvokeInfo.EntryPoint;
        string ret = CType(md.ReturnType, types);
        string body = ret == "void" ? "{}" : ret.StartsWith("ak_s") ? "{ " + ret + " r; memset(&r,0,sizeof r); return r; }" : "{ return 0; }";
        string line = $"{ret} {ep}(void) {body}";
        if (stubs.TryGetValue(ep, out var prev) && prev != line) throw new Exception("ham Wwise trung ten khac kieu: " + ep);
        stubs[ep] = line;
    }
    km.ModuleReferences.Remove(old);
    if (moved == 0) throw new Exception("khong thay DllImport AkSoundEngine");
    ak.Write(Path.Combine(dst, "AK.Wwise.Unity.API.dll"));
    using var c = new StreamWriter(Path.Combine(dst, "AkStub.c"));
    c.WriteLine("// Sinh bởi R2Patcher từ AK.Wwise.Unity.API.dll. Wwise rỗng: mọi hàm trả 0. Không sửa tay.");
    c.WriteLine("#include <stdint.h>\n#include <string.h>");
    foreach (var d in types.Values) c.WriteLine(d);
    foreach (var l in stubs.Values) c.WriteLine(l);
    Console.WriteLine($"  Wwise: {moved} DllImport -> __Internal, {stubs.Count} ham rong, {types.Count} kieu struct");
}
// 5. SearchableAttribute dùng danh sách có sẵn
{
    string listPath = Path.Combine(Path.GetDirectoryName(src)!, "StreamingAssets", "SearchableAttributeNames.txt");
    var lines = File.ReadAllLines(listPath); var fromFile = new HashSet<string>(); int li = 0;
    while (li < lines.Length) { var tn = lines[li++]; if (string.IsNullOrEmpty(tn)) continue; int cnt = int.Parse(lines[li++]); fromFile.Add(tn + "|"); for (int q = 0; q < cnt; q++) fromFile.Add(tn + "|" + lines[li++]); }
    var fromDll = new HashSet<string>();
    bool IsSearchable(CustomAttribute ca) { var t = ca.AttributeType.Resolve(); while (t != null) { if (t.FullName == "HG.Reflection.SearchableAttribute") return true; t = t.BaseType?.Resolve(); } return false; }
    foreach (var f in Directory.GetFiles(src, "*.dll"))
    {
        AssemblyDefinition a; try { a = AssemblyDefinition.ReadAssembly(f, new ReaderParameters { AssemblyResolver = res }); } catch (BadImageFormatException) { continue; }
        using (a)
        {
            if (!a.CustomAttributes.Any(c => c.AttributeType.FullName == "HG.Reflection.SearchableAttribute/OptInAttribute")) continue;
            foreach (var t in a.MainModule.GetTypes())
            {
                string tn = t.FullName.Replace('/', '+'); bool any = false;
                if (t.CustomAttributes.Any(IsSearchable)) any = true;
                foreach (var mem in t.Methods.Cast<IMemberDefinition>().Concat(t.Fields).Concat(t.Properties).Concat(t.Events).Concat(t.NestedTypes))
                    if (mem.CustomAttributes.Any(IsSearchable)) { fromDll.Add(tn + "|" + mem.Name); any = true; }
                if (any) fromDll.Add(tn + "|");
            }
        }
    }
    var thieu = fromDll.Except(fromFile).ToList(); var thua = fromFile.Except(fromDll).ToList();
    Console.WriteLine($"  SearchableAttribute: DLL {fromDll.Count} muc, file {fromFile.Count} muc, file thieu {thieu.Count}, file thua {thua.Count}");
    foreach (var x in thieu.Take(10)) Console.WriteLine("    thieu " + x); foreach (var x in thua.Take(10)) Console.WriteLine("    thua " + x);
    if (thieu.Count > 0) throw new Exception("SearchableAttributeNames.txt thieu muc so voi DLL, khong va");

    using var hg = AssemblyDefinition.ReadAssembly(Path.Combine(src, "HGCSharpUtils.dll"), new ReaderParameters { AssemblyResolver = res });
    var sa = hg.MainModule.GetType("HG.Reflection.SearchableAttribute");
    var init = sa.Methods.Single(x => x.Name == "Initialize" && x.Parameters.Count == 0);
    var scanAll = sa.Methods.Single(x => x.Name == "ScanAllAssemblies" && x.Parameters.Count == 0);
    var cached = sa.Methods.Single(x => x.Name == "LoadCachedAssemblies" && x.Parameters.Count == 0);
    int nc = 0; foreach (var ins in init.Body.Instructions) if (ins.OpCode == OpCodes.Call && ins.Operand is MethodReference r && r.Resolve() == scanAll) { ins.Operand = cached; nc++; }
    if (nc != 1) throw new Exception($"Initialize: thay {nc} cho, mong 1");
    hg.Write(Path.Combine(dst, "HGCSharpUtils.dll"));
    Console.WriteLine("  SearchableAttribute.Initialize: ScanAllAssemblies -> LoadCachedAssemblies");
}
return 0;

// Kiểu C có cùng cách trả về trên arm64: số nguyên/con trỏ/bool/enum trả ở x0 nên dùng int64_t; float/double đúng kiểu;
// struct dựng lại đúng thứ tự trường (giữ phân loại HFA và kích thước, nên struct >16 byte vẫn trả qua x8 đúng chỗ).
static string CType(TypeReference tr, SortedDictionary<string, string> types)
{
    switch (tr.FullName)
    {
        case "System.Void": return "void";
        case "System.Single": return "float";
        case "System.Double": return "double";
        case "System.Boolean": case "System.Byte": case "System.SByte": case "System.Int16": case "System.UInt16": case "System.Char":
        case "System.Int32": case "System.UInt32": case "System.Int64": case "System.UInt64": case "System.IntPtr": case "System.UIntPtr": case "System.String":
            return "int64_t";
    }
    if (tr.IsPointer || tr.IsByReference) return "int64_t";
    var td = tr.Resolve() ?? throw new Exception("khong phan giai " + tr.FullName);
    if (td.IsEnum) return "int64_t";
    if (!td.IsValueType) return "int64_t"; // lớp trả về: con trỏ
    string nm = "ak_s_" + td.FullName.Replace('.', '_').Replace('/', '_');
    if (!types.ContainsKey(nm))
    {
        types[nm] = "";
        var fs = td.Fields.Where(f => !f.IsStatic).Select(f => f.FieldType.FullName switch
        {
            "System.Single" => "float", "System.Double" => "double", "System.Byte" or "System.SByte" or "System.Boolean" => "int8_t",
            "System.Int16" or "System.UInt16" => "int16_t", "System.Int32" or "System.UInt32" => "int32_t", "System.Int64" or "System.UInt64" or "System.IntPtr" => "int64_t",
            _ => throw new Exception("truong struct chua ho tro: " + td.FullName + "." + f.Name + " " + f.FieldType.FullName)
        } + " " + f.Name + ";");
        if (td.IsExplicitLayout || td.ClassSize > 0) throw new Exception("struct bo cuc rieng chua ho tro: " + td.FullName);
        types[nm] = "typedef struct { " + string.Join(" ", fs) + " } " + nm + ";";
    }
    return nm;
}
