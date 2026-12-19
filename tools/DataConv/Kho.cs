// Cấy type tree từ kho (TypeTreeKho) vào file dữ liệu không có type tree, để AssetsTools đọc được object của file.
// Chỉ chép Nodes + StringBuffer vào đúng loại có cùng TypeHash; mọi trường khác của bảng loại giữ nguyên,
// để khi ghi lại với TypeTreeEnabled=false thì bảng loại ra giống hệt bản gốc.
// Loại không có trong kho (các manager toàn cục, MonoBehaviour) để trống: không được gọi GetBaseField trên chúng.
using AssetsTools.NET; using AssetsTools.NET.Extra;
static class Kho
{
    public static int Inject(AssetsFile f, string khoPath)
    {
        var kho = new AssetsManager().LoadAssetsFile(khoPath, false).file;
        var tt = kho.Metadata.TypeTreeTypes.Where(t => t.TypeId != 114).ToDictionary(t => t.TypeId + ":" + t.TypeHash);
        int n = 0;
        foreach (var t in f.Metadata.TypeTreeTypes)
        {
            if (t.TypeId == 114 || !tt.TryGetValue(t.TypeId + ":" + t.TypeHash, out var s)) continue;
            t.Nodes = s.Nodes; t.StringBufferBytes = s.StringBufferBytes; n++;
        }
        f.Metadata.TypeTreeEnabled = true;
        return n;
    }
}
