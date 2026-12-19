// Nén RGBA32 sang ASTC bằng astcenc của chính Unity 2021.3.45 (Editor/Data/Tools/astcenc-*.dll, bản 3.x/4.x).
// Vì sao: GPU A13 không đọc texture BC; RGBA32 không nén làm texture to gấp 4-8 lần (3,46 GB DXT -> ~15-20 GB).
// Struct cấu hình để chính astcenc_config_init điền (giữ như vùng nhớ mờ 4 KB), nên không phụ thuộc bố cục của nó.
// Chỉ astcenc_image là phải khai báo: { u32 dim_x, dim_y, dim_z; i32 data_type; void** data }, giống nhau từ bản 3.0.
// Dữ liệu ra: các khối 16 byte theo hàng, đúng định dạng Unity ghi cho TextureFormat.ASTC_NxN (48 + chỉ số khối).
using System.Runtime.InteropServices;
static unsafe class Astc
{
    const string Dll = "C:/Program Files/Unity 2021.3.45f2/Editor/Data/Tools/astcenc-sse2.dll";
    [DllImport(Dll)] static extern int astcenc_config_init(int profile, uint bx, uint by, uint bz, float quality, uint flags, byte* config);
    [DllImport(Dll)] static extern int astcenc_context_alloc(byte* config, uint threads, out IntPtr ctx);
    [DllImport(Dll)] static extern int astcenc_compress_image(IntPtr ctx, Image* img, int* swz, byte* outp, nuint len, uint thread);
    [DllImport(Dll)] static extern int astcenc_compress_reset(IntPtr ctx);
    [DllImport(Dll)] static extern int astcenc_decompress_image(IntPtr ctx, byte* data, nuint len, Image* img, int* swz, uint thread);
    [DllImport(Dll)] static extern int astcenc_decompress_reset(IntPtr ctx);
    [DllImport(Dll)] static extern void astcenc_context_free(IntPtr ctx);
    [DllImport(Dll)] static extern IntPtr astcenc_get_error_string(int s);
    [StructLayout(LayoutKind.Sequential)] struct Image { public uint X, Y, Z; public int Type; public void** Data; }
    static readonly int[] Rgba = { 0, 1, 2, 3 }; // ASTCENC_SWZ_R..A: giữ nguyên kênh (normal map DXT5nm vẫn ở .ag như shader D3D đã dịch đọc)
    static void Ok(int s, string what) { if (s != 0) throw new Exception($"astcenc {what}: {Marshal.PtrToStringAnsi(astcenc_get_error_string(s))}"); }

    // Unity: ASTC_4x4=48, 5x5=49, 6x6=50, 8x8=51, 10x10=52, 12x12=53.
    public static int UnityFormat(int block) => block switch { 4 => 48, 5 => 49, 6 => 50, 8 => 51, 10 => 52, 12 => 53, _ => throw new Exception("khoi ASTC la: " + block) };
    public static int Size(int w, int h, int block) => (w + block - 1) / block * ((h + block - 1) / block) * 16;

    public sealed class Codec : IDisposable
    {
        IntPtr ctx; readonly int block; readonly uint threads;
        // quality 60 = ASTCENC_PRE_MEDIUM. profile 1 = ASTCENC_PRF_LDR (kênh tuyến tính; sRGB do texture tự đánh dấu).
        public Codec(int block, float quality = 60f, uint threads = 0)
        {
            this.block = block; this.threads = threads == 0 ? (uint)Environment.ProcessorCount : threads;
            var cfg = new byte[4096];
            fixed (byte* c = cfg) { Ok(astcenc_config_init(1, (uint)block, (uint)block, 1, quality, 0, c), "config_init"); Ok(astcenc_context_alloc(c, this.threads, out ctx), "context_alloc"); }
        }
        public byte[] Compress(byte[] rgba, int w, int h)
        {
            if (rgba.Length != w * h * 4) throw new Exception($"RGBA sai co: {rgba.Length} != {w}x{h}x4");
            var outp = new byte[Size(w, h, block)];
            fixed (byte* src = rgba) fixed (byte* dst = outp) fixed (int* swz = Rgba)
            {
                void* plane = src; var img = new Image { X = (uint)w, Y = (uint)h, Z = 1, Type = 0, Data = &plane }; // 0 = ASTCENC_TYPE_U8
                Ok(astcenc_compress_reset(ctx), "compress_reset");
                var err = new int[threads]; var dp = (IntPtr)dst; var ip = (IntPtr)(&img); var sp = (IntPtr)swz; int len = outp.Length;
                Parallel.For(0, (int)threads, new ParallelOptions { MaxDegreeOfParallelism = (int)threads },
                    t => err[t] = astcenc_compress_image(ctx, (Image*)ip, (int*)sp, (byte*)dp, (nuint)len, (uint)t));
                foreach (var e in err) Ok(e, "compress_image");
            }
            return outp;
        }
        public byte[] Decompress(byte[] data, int w, int h)
        {
            var outp = new byte[w * h * 4];
            fixed (byte* src = data) fixed (byte* dst = outp) fixed (int* swz = Rgba)
            {
                void* plane = dst; var img = new Image { X = (uint)w, Y = (uint)h, Z = 1, Type = 0, Data = &plane };
                Ok(astcenc_decompress_reset(ctx), "decompress_reset");
                Ok(astcenc_decompress_image(ctx, src, (nuint)data.Length, &img, swz, 0), "decompress_image");
            }
            return outp;
        }
        public void Dispose() { if (ctx != IntPtr.Zero) astcenc_context_free(ctx); ctx = IntPtr.Zero; }
    }
}
