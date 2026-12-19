"""Đóng gói 1.723 bundle (đã chuyển iOS, nén LZ4) thành MỘT file zip để người dùng chép vào iPhone một lần.

Vì sao: người dùng muốn mỗi bản mới chỉ cài IPA nhỏ (~80 MB), dữ liệu game nằm sẵn trên máy (yêu cầu 19/12/2026).
Trên máy: chép RoR2Bundles.zip vào Tệp → Trên iPhone → Risk of Rain 2, chạm vào file để app Tệp giải nén. Kết quả là thư
mục Documents/RoR2Bundles, Boot.Redirect đọc bundle từ đó (ghep_ipa.py --chi-app không kèm bundle trong IPA).
Zip lưu ZIP_STORED (bundle đã nén), một thư mục gốc RoR2Bundles/ để app Tệp giải ra đúng tên. Dưới 4 GiB nên không cần zip64.
Catalog KHÔNG nằm ở đây: catalog đã sửa CRC đi theo IPA.

Gọi (Git Bash):
  python -I tools/GameShell/goi_du_lieu.py <thư mục bundle LZ4> "<thư mục Risk of Rain 2_Data>" <zip ra>
Kiểm sau khi ghi: đủ bundle, đúng cỡ, CRC zip từng file."""
import os, sys, zipfile

sys.stdout.reconfigure(encoding="utf-8")
# Python đòi zip64 từ 2 GiB (coi offset là số có dấu); chuẩn zip cho offset 32 bit không dấu, tới 4 GiB.
# Giữ zip thường để app Tệp và mọi trình giải nén đọc được; tổng dữ liệu đã kiểm < 4 GiB ở dưới.
zipfile.ZIP64_LIMIT = (1 << 32) - 1


def main(a):
    bdir, game, ra = a[:3]
    if "epic games" in os.path.abspath(ra).lower():
        sys.exit("Tu choi ghi vao thu muc game")
    goc = sorted(f for f in os.listdir(os.path.join(game, "StreamingAssets", "aa", "StandaloneWindows64")) if f.endswith(".bundle"))
    for f in goc:
        if not os.path.isfile(os.path.join(bdir, f)):
            sys.exit("Thieu bundle: " + f)
    tong = sum(os.path.getsize(os.path.join(bdir, f)) for f in goc)
    if tong >= 4 * 2**30 - 2**26:
        sys.exit("Qua 4 GiB: can zip64, app Tep co the khong giai duoc; xem lai")
    with zipfile.ZipFile(ra, "w", zipfile.ZIP_STORED, allowZip64=False) as zo:
        for f in goc:
            ni = zipfile.ZipInfo("RoR2Bundles/" + f, (2026, 1, 1, 0, 0, 0))
            ni.external_attr = 0o100644 << 16
            with open(os.path.join(bdir, f), "rb") as s, zo.open(ni, "w") as d:
                while True:
                    b = s.read(1 << 22)
                    if not b:
                        break
                    d.write(b)
    zk = zipfile.ZipFile(ra)
    ten = {i.filename: i.file_size for i in zk.infolist()}
    for f in goc:
        if ten.get("RoR2Bundles/" + f) != os.path.getsize(os.path.join(bdir, f)):
            sys.exit("Sai co: " + f)
    if len(ten) != len(goc):
        sys.exit("Thua file trong zip")
    hong = zk.testzip()
    if hong:
        sys.exit("Zip hong o " + hong)
    print(f"kiem OK: {len(goc)} bundle, {tong / 1e9:.2f} GB du lieu, zip {os.path.getsize(ra) / 1e9:.2f} GB")


if __name__ == "__main__":
    main(sys.argv[1:])
