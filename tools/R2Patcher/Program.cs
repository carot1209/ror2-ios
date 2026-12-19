// Vá RoR2.dll cho bản iOS. Chỉ sửa đúng các chỗ dưới đây; mọi thứ khác giữ nguyên.
//  1. Thêm trường public static Func<string, object, bool> RoR2.PlatformSystems.iosHook.
//  2. Đầu PlatformSystems.Init() và InitNetworkManagerSystem(GameObject): nếu iosHook != null và iosHook(tên, đối số) trả true
//     thì return. Code iOS (tools/GameShell/RoR2iOS) gán iosHook và dựng hệ thống chơi offline thay cho EOS.
//     Không bỏ qua kiểm tra bản quyền: phần quyền DLC (entitlementsSystem) do code iOS quyết định, mặc định KHÔNG có DLC.
//  3. RunReport.Init(): thư mục RunReports đổi từ Application.dataPath (chỉ đọc trên iOS) sang Application.persistentDataPath.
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
return 0;
