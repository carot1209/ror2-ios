// Vá RoR2.dll cho bản iOS. Chỉ sửa đúng các chỗ dưới đây; mọi thứ khác giữ nguyên.
//  1. Thêm trường public static Func<string, object, bool> RoR2.PlatformSystems.iosHook.
//  2. Đầu PlatformSystems.Init() và InitNetworkManagerSystem(GameObject): nếu iosHook != null và iosHook(tên, đối số) trả true
//     thì return. Code iOS (tools/GameShell/RoR2iOS) gán iosHook và dựng hệ thống chơi offline thay cho EOS.
//     Không bỏ qua kiểm tra bản quyền: phần quyền DLC (entitlementsSystem) do code iOS quyết định, mặc định KHÔNG có DLC.
//  3. RunReport.Init(): thư mục RunReports đổi từ Application.dataPath (chỉ đọc trên iOS) sang Application.persistentDataPath.
//  4. AK.Wwise.Unity.API.dll: DllImport("AkSoundEngine") -> "__Internal", và sinh AkStub.c: mỗi hàm Wwise một bản rỗng trả 0
//     (âm thanh im lặng; khi có thư viện Wwise iOS thật thì bỏ AkStub.c và liên kết thư viện đó). AkStub.c sinh ra từ DLL
//     nên chỉ nằm ở thư mục ra, không đưa lên repo mở.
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
