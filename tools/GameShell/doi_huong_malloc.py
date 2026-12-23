"""Chuyển hướng bộ cấp phát của Unity: đổi tên ký hiệu _malloc/_free/_realloc/_malloc_size thành _r2sw_* trong ĐÚNG MỘT file .o
(Runtime_Allocator_1: MemoryManager::LowLevelAllocate/CAllocate/Reallocate/Free) của libiPhone-lib.a trong project Xcode đã xuất.
Các hàm _r2sw_* nằm ở native/ios_plugins/RoR2Swap.m. Không đụng bản Unity đã cài: chỉ sửa bản chép trong project Xcode.

Kiểm kết quả bằng llvm-objdump -dr, KHÔNG bằng llvm-nm: các .o này kèm bitcode, llvm-nm đọc bitcode nên vẫn hiện tên cũ.
Trình liên kết dùng bảng ký hiệu Mach-O (ENABLE_BITCODE=NO). Cách sửa: nối tên mới vào cuối bảng chuỗi rồi trỏ n_strx của 4 ký hiệu chưa định nghĩa sang đó. Mã máy và relocation giữ nguyên từng byte.
Gọi: python -I doi_huong_malloc.py <project Xcode>/Libraries/libiPhone-lib.a [đường dẫn llvm-ar.exe]
"""
import hashlib, os, struct, subprocess, sys, tempfile

sys.stdout.reconfigure(encoding="utf-8")
sys.stderr.reconfigure(encoding="utf-8")
LLVM_AR = r"C:\Program Files\LLVM\bin\llvm-ar.exe"
TEN = [b"_malloc", b"_free", b"_realloc", b"_malloc_size"]


def sua_o(b):
    """Trả về (bytes mới, số ký hiệu đã đổi)."""
    magic, cpu, _, ft, ncmds, _, _, _ = struct.unpack_from("<8I", b, 0)
    if magic != 0xFEEDFACF or cpu != 0x0100000C or ft != 1:
        sys.exit("không phải file .o arm64")
    p = 32
    symtab = None
    for _ in range(ncmds):
        c, n = struct.unpack_from("<2I", b, p)
        if c == 2:
            symtab = p
        p += n
    symoff, nsyms, stroff, strsize = struct.unpack_from("<4I", b, symtab + 8)
    if b[stroff + strsize:].strip(b"\0\n"):  # chỉ được là byte đệm của archive
        sys.exit("bảng chuỗi không nằm cuối file")
    o = bytearray(b[:stroff + strsize])
    them = {}
    for t in TEN:
        them[t] = len(o) - stroff
        o += b"_r2sw" + t + b"\0"
    while len(o) % 8:
        o += b"\0"
    doi = 0
    for i in range(nsyms):
        q = symoff + 16 * i
        strx, typ, sect, desc, val = struct.unpack_from("<IBBHQ", b, q)
        s = b[stroff + strx:b.index(b"\0", stroff + strx)]
        if s in them:
            if typ != 1 or sect or val:
                sys.exit(f"ký hiệu {s} không phải loại chưa định nghĩa")
            struct.pack_into("<I", o, q, them[s])
            doi += 1
    struct.pack_into("<I", o, symtab + 20, len(o) - stroff)
    # mã máy, relocation, mọi thứ trước bảng ký hiệu giữ nguyên, trừ trường strsize
    a, c = bytearray(b[:symoff]), bytearray(o[:symoff])
    a[symtab + 20:symtab + 24] = c[symtab + 20:symtab + 24] = b"\0" * 4
    assert a == c
    return bytes(o), doi


def thanh_vien(path):
    """[(tên, sha1)] của mọi file trong archive BSD/Darwin, bỏ bảng ký hiệu."""
    ra = []
    with open(path, "rb") as f:
        if f.read(8) != b"!<arch>\n":
            sys.exit("không phải archive")
        while True:
            h = f.read(60)
            if len(h) < 60:
                break
            n = int(h[48:58])
            ten = h[:16].decode().strip()
            nd = f.read(n + (n & 1))[:n]
            if ten.startswith("#1/"):
                k = int(ten[3:])
                ten, nd = nd[:k].rstrip(b"\0").decode(), nd[k:]
            if ten.startswith("__.SYMDEF"):
                continue
            ra.append((ten, nd))
    return ra


def main(lib, ar=LLVM_AR):
    if "program files" in os.path.abspath(lib).lower() or "epic games" in os.path.abspath(lib).lower():
        sys.exit("Từ chối: chỉ sửa bản chép trong project Xcode")
    cu = thanh_vien(lib)
    dich = [(t, d) for t, d in cu if t.startswith("Runtime_Allocator_1_")]
    if len(dich) != 1:
        sys.exit(f"cần đúng một Runtime_Allocator_1_*.o, thấy {len(dich)}")
    ten, b = dich[0]
    if b"_ZN13MemoryManager16LowLevelAllocateEmm" not in b:
        sys.exit("không thấy MemoryManager::LowLevelAllocate")
    if b"_r2sw_malloc\0" in b:
        print("đã chuyển hướng từ trước"); return
    moi, doi = sua_o(b)
    if doi != 4:
        sys.exit(f"đổi {doi} ký hiệu, cần 4")
    with tempfile.TemporaryDirectory() as td:
        with open(os.path.join(td, ten), "wb") as f:
            f.write(moi)
        subprocess.run([ar, "--format=darwin", "rs", os.path.abspath(lib), ten], cwd=td, check=True)
    h = lambda x: hashlib.sha1(x.rstrip(b"\0\n")).digest()
    sau = thanh_vien(lib)
    if [t for t, _ in sau] != [t for t, _ in cu]:
        sys.exit("danh sách file trong archive bị đổi")
    khac = [t for (t, x), (_, y) in zip(cu, sau) if h(x) != h(y)]
    if khac != [ten]:
        sys.exit("file khác bị đổi: " + ", ".join(khac[:5]))
    print(f"chuyển hướng malloc: {ten}, 4 ký hiệu; {len(sau) - 1} file còn lại giữ nguyên")


if __name__ == "__main__":
    main(*sys.argv[1:])
