"""Gói bundle vào IPA đã build trên CI, ra một IPA duy nhất để cài.

Vì sao làm trên PC: bundle đã nén LZ4 khoảng 2,6 GB, lớn hơn giới hạn 2 GB một file của release GitHub, nên không đi
qua CI được. CI build app không có bundle; script này thêm bundle vào Payload/<app>.app/Data/Raw/aa/StandaloneWindows64/
(= Addressables.RuntimePath trên iOS; log shell-v7 cho thấy game tìm bundle đúng ở đó). Bundle đã nén nên lưu ZIP_STORED.

Đồng thời sửa catalog.json: Addressables nạp bundle trong máy bằng LoadFromFileAsync(path, m_Crc) (đã đọc trong
Unity.ResourceManager.dll). Một bundle có m_Crc khác 0; bundle đã chuyển không còn khớp CRC đó. Đặt m_Crc về 0 (đệm khoảng
trắng cho đủ độ dài cũ, vì chuỗi trong m_ExtraDataString có tiền tố độ dài).

Gọi (Git Bash):
  python -I tools/GameShell/ghep_ipa.py <app.ipa từ CI> <thư mục bundle LZ4> "<thư mục Risk of Rain 2_Data>" <ipa ra> [--chi-app | --bo-sung]
--chi-app: chỉ sửa catalog, KHÔNG thêm bundle (IPA ~80 MB). Bundle khi đó đọc từ Documents/RoR2Bundles trên máy
(Boot.Redirect), người dùng chép một lần bằng gói của goi_du_lieu.py. Người dùng yêu cầu 19/12: mỗi bản mới chỉ build IPA.
--bo-sung: chỉ thêm các *.bundle có mặt trong <thư mục bundle LZ4> (bản vá riêng ưu tiên đọc từ app trước Documents).
Kiểm sau khi ghi: đủ số bundle, cỡ từng bundle, catalog đúng, zip đọc lại được (CRC zip từng file)."""
import base64, json, os, re, sys, zipfile

sys.stdout.reconfigure(encoding="utf-8")
CRC_KEY = '"m_Crc":'.encode("utf-16-le")


def sua_catalog(raw: bytes):
    j = json.loads(raw.decode("utf-8"))
    ex = bytearray(base64.b64decode(j["m_ExtraDataString"]))
    sua = 0
    i = ex.find(CRC_KEY)
    while i >= 0:
        k = i + len(CRC_KEY)
        e = k
        while e + 1 < len(ex) and ex[e + 1] == 0 and chr(ex[e]).isdigit():
            e += 2
        so = ex[k:e].decode("utf-16-le")
        if so != "0":
            thay = ("0" + " " * (len(so) - 1)).encode("utf-16-le")
            assert len(thay) == e - k
            ex[k:e] = thay
            sua += 1
        i = ex.find(CRC_KEY, e)
    j["m_ExtraDataString"] = base64.b64encode(bytes(ex)).decode("ascii")
    return json.dumps(j, separators=(",", ":")).encode("utf-8"), sua


def main(a):
    chi_app = "--chi-app" in a
    bo_sung = "--bo-sung" in a
    if chi_app and bo_sung:
        sys.exit("Khong dung chung --chi-app va --bo-sung")
    ipa_vao, bdir, game, ipa_ra = [x for x in a if x not in ("--chi-app", "--bo-sung")][:4]
    if "epic games" in os.path.abspath(ipa_ra).lower():
        sys.exit("Tu choi ghi vao thu muc game")
    sa = os.path.join(game, "StreamingAssets", "aa")
    cat_raw = open(os.path.join(sa, "catalog.json"), "rb").read()
    sw_dir = os.path.join(sa, "StandaloneWindows64")
    if os.path.isdir(sw_dir):
        goc = sorted(f for f in os.listdir(sw_dir) if f.endswith(".bundle"))
    else:
        goc = sorted({os.path.basename(x.replace("\\", "/")) for x in json.loads(cat_raw.decode("utf-8")).get("m_InternalIds", []) if x.endswith(".bundle")})
    goc_set = set(goc)
    if chi_app:
        can_them = []
    elif bo_sung:
        can_them = sorted(f for f in os.listdir(bdir) if f.endswith(".bundle"))
        if not can_them:
            sys.exit("--bo-sung nhung khong co .bundle nao trong " + bdir)
        la = [f for f in can_them if f not in goc_set]
        if la:
            sys.exit("Bundle khong co trong game goc: " + la[0])
    else:
        for f in goc:
            if not os.path.isfile(os.path.join(bdir, f)):
                sys.exit("Thieu bundle: " + f)
        can_them = goc
    cat, sua = sua_catalog(cat_raw)
    print(f"catalog: dat {sua} m_Crc ve 0")
    if sua != 1:
        sys.exit("Mong dung 1 m_Crc khac 0 (do tren ban 1.723 bundle); catalog da doi, xem lai")
    zi = zipfile.ZipFile(ipa_vao)
    app = sorted({n.split("/")[1] for n in zi.namelist() if n.startswith("Payload/") and n.split("/")[1].endswith(".app")})
    if len(app) != 1:
        sys.exit("Khong thay .app duy nhat trong IPA")
    base = f"Payload/{app[0]}/Data/Raw/aa/"
    cat_name = base + "catalog.json"
    if cat_name not in zi.namelist():
        sys.exit("IPA khong co " + cat_name)
    os.makedirs(os.path.dirname(os.path.abspath(ipa_ra)), exist_ok=True)
    with zipfile.ZipFile(ipa_ra, "w", zipfile.ZIP_DEFLATED, allowZip64=True) as zo:
        for info in zi.infolist():
            if info.filename.startswith(base + "StandaloneWindows64/") and info.filename.endswith(".bundle"):
                continue
            data = cat if info.filename == cat_name else zi.read(info)
            ni = zipfile.ZipInfo(info.filename, info.date_time)
            ni.external_attr = info.external_attr
            ni.compress_type = info.compress_type
            zo.writestr(ni, data)
        tong = 0
        for f in can_them:
            p = os.path.join(bdir, f)
            ni = zipfile.ZipInfo(base + "StandaloneWindows64/" + f, (2026, 1, 1, 0, 0, 0))
            ni.external_attr = 0o100644 << 16
            ni.compress_type = zipfile.ZIP_STORED
            with open(p, "rb") as s, zo.open(ni, "w", force_zip64=True) as d:
                while True:
                    b = s.read(1 << 22)
                    if not b:
                        break
                    d.write(b)
            tong += os.path.getsize(p)
        if can_them:
            print(f"them {len(can_them)} bundle, {tong / 1e6:.1f} MB")
    # Kiểm lại
    zk = zipfile.ZipFile(ipa_ra)
    ten = {i.filename: i.file_size for i in zk.infolist()}
    for f in can_them:
        if ten.get(base + "StandaloneWindows64/" + f) != os.path.getsize(os.path.join(bdir, f)):
            sys.exit("Sai co bundle trong IPA: " + f)
    if zk.read(cat_name) != cat:
        sys.exit("catalog trong IPA khac ban da sua")
    hong = zk.testzip()
    if hong:
        sys.exit("Zip hong o " + hong)
    if chi_app:
        if any("/StandaloneWindows64/" in n for n in ten):
            sys.exit("--chi-app nhung IPA van co bundle")
        print(f"kiem OK (chi app, bundle doc tu Documents/RoR2Bundles): catalog dung, zip doc lai duoc; {os.path.getsize(ipa_ra) / 1e6:.0f} MB")
        return
    if bo_sung:
        print(f"kiem OK (bo sung {len(can_them)} bundle uu tien trong app): dung co, catalog dung, zip doc lai duoc; {os.path.getsize(ipa_ra) / 1e6:.0f} MB")
        return
    print(f"kiem OK: {len(goc)}/{len(goc)} bundle dung co, catalog dung, zip doc lai duoc; {os.path.getsize(ipa_ra) / 1e9:.2f} GB")


if __name__ == "__main__":
    main(sys.argv[1:])
