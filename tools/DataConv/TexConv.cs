// Đổi mọi định dạng texture nén BC (A13 không đọc được) sang ASTC. Dùng chung cho BundleConv và DataConv.
//  DXT1/DXT5 (10/12)                 -> giải bằng Dxt.cs (đã kiểm trên iPhone)
//  BC7 25, BC6H 24, BC4 26, BC5 27   -> giải bằng Texture2DDecoderNative.dll của AssetStudio (máy người dùng có sẵn)
//  DXT1Crunched 28, DXT5Crunched 29  -> UnpackUnityCrunch ra DXT. Nó CHỈ trả về mip 0 (đo: texExtractorLegs 512x512 ra 262.144 byte
//                                       = đúng mip 0), nên các mip sau tự dựng bằng trung bình 2x2 (Downsample).
// rồi nén ASTC bằng Astc.cs. Định dạng không nén (RGB24, RGBA32, Alpha8...) để nguyên.
// BC6H là HDR: bộ giải chỉ cho 8 bit nên giá trị > 1 bị cắt. TẠM THỜI, chưa đúng (phản chiếu sẽ tối hơn ở chỗ sáng).
// Bố cục dữ liệu Unity: [ảnh 0: mip 0..n][ảnh 1: mip 0..n]... (cubemap 6 ảnh).
using System.Runtime.InteropServices;
static unsafe class TexConv
{
    // Đường dẫn thư viện lấy từ biến môi trường R2_TEXDEC (file Texture2DDecoderNative.dll bản win-x64 của AssetStudio).
    const string Nat = "Texture2DDecoderNative";
    static TexConv()
    {
        NativeLibrary.SetDllImportResolver(typeof(TexConv).Assembly, (name, asm, path) =>
        {
            if (name != Nat) return IntPtr.Zero;
            var p = Environment.GetEnvironmentVariable("R2_TEXDEC");
            if (string.IsNullOrEmpty(p) || !File.Exists(p)) throw new Exception("dat bien R2_TEXDEC = duong dan Texture2DDecoderNative.dll (win-x64)");
            return NativeLibrary.Load(p);
        });
    }
    [DllImport(Nat)] static extern bool DecodeBC4(byte* data, int w, int h, byte* image);
    [DllImport(Nat)] static extern bool DecodeBC5(byte* data, int w, int h, byte* image);
    [DllImport(Nat)] static extern bool DecodeBC6(byte* data, int w, int h, byte* image);
    [DllImport(Nat)] static extern bool DecodeBC7(byte* data, int w, int h, byte* image);
    [DllImport(Nat)] static extern bool DecodeDXT1(byte* data, int w, int h, byte* image);
    [DllImport(Nat)] static extern bool DecodeDXT5(byte* data, int w, int h, byte* image);
    [DllImport(Nat)] static extern bool UnpackUnityCrunch(byte* data, uint size, out IntPtr result, out uint resultSize);
    [DllImport(Nat)] static extern void DisposeBuffer(ref IntPtr ptr);

    public static bool IsBC(int fmt) => fmt is 10 or 12 or 24 or 25 or 26 or 27 or 28 or 29;
    static int BlockBytes(int fmt) => fmt is 10 or 26 ? 8 : 16; // DXT1, BC4: 8 byte/khối 4x4; còn lại 16

    // Giải một mip bằng thư viện native. Kết quả BGRA, đổi sang RGBA.
    public static byte[] DecodeNative(int fmt, byte[] src, int off, int w, int h)
    {
        int need = (w + 3) / 4 * ((h + 3) / 4) * BlockBytes(fmt);
        if (off + need > src.Length) throw new Exception($"thieu du lieu: can {need} tu {off}, co {src.Length}");
        // Bộ giải ghi theo khối nguyên 4x4: cấp bộ nhớ theo cỡ đã làm tròn rồi cắt lại.
        int pw = (w + 3) & ~3, ph = (h + 3) & ~3; var img = new byte[pw * ph * 4];
        fixed (byte* s = &src[off]) fixed (byte* d = img)
        {
            bool ok = fmt switch { 10 => DecodeDXT1(s, pw, ph, d), 12 => DecodeDXT5(s, pw, ph, d), 24 => DecodeBC6(s, pw, ph, d), 25 => DecodeBC7(s, pw, ph, d), 26 => DecodeBC4(s, pw, ph, d), 27 => DecodeBC5(s, pw, ph, d), _ => throw new Exception("dinh dang la: " + fmt) };
            if (!ok) throw new Exception("giai that bai, dinh dang " + fmt);
        }
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        { int a = (y * pw + x) * 4, b = (y * w + x) * 4; o[b] = img[a + 2]; o[b + 1] = img[a + 1]; o[b + 2] = img[a]; o[b + 3] = img[a + 3]; }
        // GPU đọc BC4 ra (r,0,0,1), BC5 ra (r,g,0,1), BC6H không có alpha (=1). Bộ giải AssetStudio để kênh thiếu tùy ý
        // (đo: BC5 texAlienHeadNormal ra alpha trung bình 127), nên đặt lại cho giống GPU.
        if (fmt is 24 or 26 or 27)
            for (int b = 0; b < o.Length; b += 4) { if (fmt == 26) o[b + 1] = 0; if (fmt != 24) o[b + 2] = 0; o[b + 3] = 255; }
        return o;
    }

    public static byte[] Uncrunch(byte[] data)
    {
        fixed (byte* s = data)
        {
            if (!UnpackUnityCrunch(s, (uint)data.Length, out var r, out var n)) throw new Exception("giai crunch that bai");
            var o = new byte[n]; Marshal.Copy(r, o, 0, (int)n); DisposeBuffer(ref r); return o;
        }
    }

    // Mip kế tiếp: trung bình các điểm ảnh của mip trước rơi vào ô (2x2, hoặc 2x1/1x2 khi một cạnh đã là 1).
    static byte[] Downsample(byte[] s, int sw, int sh, int w, int h)
    {
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < 4; c++)
        {
            int sum = 0, n = 0;
            for (int dy = 0; dy < 2; dy++) for (int dx = 0; dx < 2; dx++)
            { int sx = x * 2 + dx, sy = y * 2 + dy; if (sx < sw && sy < sh) { sum += s[(sy * sw + sx) * 4 + c]; n++; } }
            o[(y * w + x) * 4 + c] = (byte)((sum + n / 2) / n);
        }
        return o;
    }

    // Khối ASTC: ảnh nhỏ (cạnh dài <= 128, thường là icon giao diện) và ảnh dải màu (tên có "Ramp": bảng tra màu, mỗi hàng
    // một dải riêng, khối to làm hàng nọ lem sang hàng kia) dùng 4x4; còn lại 6x6.
    public static int PickBlock(int w, int h, string name) =>
        Math.Max(w, h) <= 128 || name.Contains("ramp", StringComparison.OrdinalIgnoreCase) ? 4 : 6;

    // Trả về (định dạng mới, dữ liệu mới). Chỉ gọi khi IsBC(fmt).
    public static (int fmt, byte[] data) ToAstc(int fmt, byte[] data, int w, int h, int mips, int imgs, string name)
    {
        int block = PickBlock(w, h, name); var o = new MemoryStream(); int pos = 0;
        using var codec = new Astc.Codec(block);
        if (fmt is 28 or 29)
        {
            if (imgs != 1) throw new Exception("crunch nhieu anh chua ho tro");
            var u = Uncrunch(data); int p0 = 0; var cur = Dxt.Decode(u, ref p0, w, h, fmt == 29);
            if (p0 != u.Length) throw new Exception($"crunch giai ra {u.Length} byte, mip 0 can {p0}");
            for (int m = 0; m < mips; m++)
            {
                int mw = Math.Max(1, w >> m), mh = Math.Max(1, h >> m);
                if (m > 0) cur = Downsample(cur, Math.Max(1, w >> (m - 1)), Math.Max(1, h >> (m - 1)), mw, mh);
                o.Write(codec.Compress(cur, mw, mh));
            }
            return (Astc.UnityFormat(block), o.ToArray());
        }
        for (int im = 0; im < imgs; im++)
            for (int m = 0; m < mips; m++)
            {
                int mw = Math.Max(1, w >> m), mh = Math.Max(1, h >> m);
                byte[] rgba;
                if (fmt is 10 or 12) rgba = Dxt.Decode(data, ref pos, mw, mh, fmt == 12);
                else { rgba = DecodeNative(fmt, data, pos, mw, mh); pos += (mw + 3) / 4 * ((mh + 3) / 4) * BlockBytes(fmt); }
                o.Write(codec.Compress(rgba, mw, mh));
            }
        if (pos != data.Length) throw new Exception($"doc {pos}/{data.Length} byte (dinh dang {fmt}, {w}x{h}, mip {mips}, anh {imgs})");
        return (Astc.UnityFormat(block), o.ToArray());
    }
}
