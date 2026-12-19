// Liệt kê P/Invoke trong mọi DLL của một thư mục. Chỉ đọc.
// Gọi: dotnet run -c Release -- <thư mục DLL>           → tóm tắt: dll, thư viện, số hàm
//      dotnet run -c Release -- <thư mục DLL> --chi-tiet → mỗi hàm một dòng: thư viện, tên native, kiểu trả về, dll
// Dùng để sinh stub C cho iOS: trên ARM64 hàm giả bỏ qua tham số được, nhưng kiểu TRẢ VỀ phải đúng
// (struct lớn trả qua x8, float/double qua v0). Kiểu trả về lạ in ra nguyên văn để người sinh stub thấy mà xử lý.
using System.Collections.Immutable; using System.Reflection.Metadata; using System.Reflection.Metadata.Ecma335; using System.Reflection.PortableExecutable;
bool detail = args.Contains("--chi-tiet");
foreach (var f in Directory.GetFiles(args[0], "*.dll").OrderBy(x => x))
{
    using var s = File.OpenRead(f); using var pe = new PEReader(s);
    if (!pe.HasMetadata) continue;
    var md = pe.GetMetadataReader(); var c = new Dictionary<string, int>();
    var prov = new TypeName(md);
    foreach (var h in md.MethodDefinitions)
    {
        var m = md.GetMethodDefinition(h); var imp = m.GetImport();
        if (imp.Module.IsNil) continue;
        var lib = md.GetString(md.GetModuleReference(imp.Module).Name);
        c[lib] = c.GetValueOrDefault(lib) + 1;
        if (!detail) continue;
        var sig = m.DecodeSignature(prov, null);
        var name = imp.Name.IsNil ? md.GetString(m.Name) : md.GetString(imp.Name);
        Console.WriteLine($"{lib}\t{name}\t{sig.ReturnType}\t{Path.GetFileName(f)}");
    }
    if (!detail) foreach (var kv in c.OrderByDescending(k => k.Value)) Console.WriteLine($"{Path.GetFileName(f)}\t{kv.Key}\t{kv.Value}");
}

// Tên kiểu đủ để quyết định cách trả về: số nguyên, số thực, con trỏ, hoặc struct (kèm tên để tra cỡ).
sealed class TypeName : ISignatureTypeProvider<string, object>
{
    readonly MetadataReader md; public TypeName(MetadataReader m) { md = m; }
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString();
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k)
    { var d = r.GetTypeDefinition(h); return (k == (byte)SignatureTypeKind.ValueType ? "struct:" : "class:") + r.GetString(d.Namespace) + "." + r.GetString(d.Name); }
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k)
    { var d = r.GetTypeReference(h); return (k == (byte)SignatureTypeKind.ValueType ? "struct:" : "class:") + r.GetString(d.Namespace) + "." + r.GetString(d.Name); }
    public string GetTypeFromSpecification(MetadataReader r, object g, TypeSpecificationHandle h, byte k) => "spec";
    public string GetSZArrayType(string e) => "array";
    public string GetArrayType(string e, ArrayShape s) => "array";
    public string GetByReferenceType(string e) => "byref";
    public string GetPointerType(string e) => "ptr";
    public string GetGenericInstantiation(string g, ImmutableArray<string> a) => "generic";
    public string GetGenericMethodParameter(object c, int i) => "generic";
    public string GetGenericTypeParameter(object c, int i) => "generic";
    public string GetFunctionPointerType(MethodSignature<string> s) => "ptr";
    public string GetModifiedType(string m, string u, bool req) => u;
    public string GetPinnedType(string e) => e;
}
