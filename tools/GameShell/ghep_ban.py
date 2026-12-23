"""Ghép bản chạy thử: project Xcode do Unity xuất từ GameShell (code IL2CPP của cả game) + dữ liệu game đã chuyển sang iOS.

Gọi:
  python -I tools/GameShell/ghep_ban.py <project Xcode của GameShell> <thư mục dữ liệu đã chuyển> \
      <thư mục Risk of Rain 2_Data của bản cài> <thư mục ra> [--bundle <thư mục bundle đã chuyển>] [--ban 1.13] [--zip]

- <thư mục dữ liệu đã chuyển>: kết quả DataConv + ShaderGraft --kho (globalgamemanagers, *.assets, level0, .resS,
  Resources/unity_builtin_extra).
- Thay vào Data/ của project: các file trên. GIỮ của project: Managed/ (metadata IL2CPP khớp code đã biên dịch),
  Resources/"unity default resources" (bản iOS của Unity), boot.config, ScriptingAssemblies.json, RuntimeInitializeOnLoads.json.
- Data/Raw (= StreamingAssets trên iOS): chép StreamingAssets của game, BỎ *.bundle (không có --bundle) và Audio
  (âm thanh Wwise, chưa có thư viện Wwise iOS).
- Đổi tên app thành "Risk of Rain 2", bundle id local.ror2.ios (giữ cố định từ bản này để Documents không đổi chỗ).
- Thư mục ra phải chưa tồn tại hoặc rỗng. Không bao giờ ghi vào thư mục game.
- --ban: số phiên bản (CFBundleShortVersionString), in ở dòng đầu ror2_log.txt để biết log của bản nào.
- Chuyển hướng malloc của Unity sang RoR2Swap.m (doi_huong_malloc.py) trên bản chép ở <thư mục ra>.
- --zip: nén thành <thư mục ra>.zip (xcode.zip cho workflow build-ipa).
Icon: chạy tools/GameShell/icon.ps1 -Xcode <thư mục ra> trước khi nén (script này tự gọi nếu có ảnh).
"""
import os, shutil, subprocess, sys, zipfile
sys.stdout.reconfigure(encoding="utf-8")

BUNDLE_ID = "local.ror2.ios"
TEN_APP = "Risk of Rain 2"
FILE_THAY = ["globalgamemanagers", "globalgamemanagers.assets", "level0", "level0.resS", "resources.assets",
             "resources.assets.resS", "sharedassets0.assets", "sharedassets0.assets.resS", "Resources/unity_builtin_extra"]


def tu_choi(p):
    if "epic games" in os.path.abspath(p).lower():
        sys.exit("Từ chối ghi vào thư mục game: " + p)


def main(a):
    flags = [x for x in a if x.startswith("--")]
    bundle_dir = None
    if "--bundle" in a:
        bundle_dir = a[a.index("--bundle") + 1]
        a = [x for i, x in enumerate(a) if x != "--bundle" and (i == 0 or a[i - 1] != "--bundle")]
    ban = None
    if "--ban" in a:
        ban = a[a.index("--ban") + 1]
        a = [x for i, x in enumerate(a) if x != "--ban" and (i == 0 or a[i - 1] != "--ban")]
    a = [x for x in a if not x.startswith("--")]
    xcode, conv, game, out = a
    tu_choi(out)
    if os.path.exists(out) and os.listdir(out):
        sys.exit("Thư mục ra đã có dữ liệu: " + out)
    for f in FILE_THAY:
        if not os.path.isfile(os.path.join(conv, f)):
            sys.exit("Thiếu file đã chuyển: " + f)

    print("chép project Xcode ...")
    shutil.copytree(xcode, out, dirs_exist_ok=True)
    data = os.path.join(out, "Data")
    # Bỏ dữ liệu cảnh/asset của GameShell (scene trống), thay bằng của game.
    for f in ["level0", "level0.resS", "sharedassets0.assets", "sharedassets0.assets.resS", "globalgamemanagers",
              "globalgamemanagers.assets", "globalgamemanagers.assets.resS", "resources.assets", "resources.assets.resS"]:
        p = os.path.join(data, f)
        if os.path.exists(p):
            os.remove(p)
    for f in FILE_THAY:
        d = os.path.join(data, f)
        os.makedirs(os.path.dirname(d), exist_ok=True)
        shutil.copyfile(os.path.join(conv, f), d)

    # Data/Config: file .cfg game đọc qua RoR2Application.fileSystem (gốc ở Application.dataPath = <app>/Data).
    shutil.copytree(os.path.join(game, "Config"), os.path.join(data, "Config"), dirs_exist_ok=True)

    sa = os.path.join(game, "StreamingAssets")
    raw = os.path.join(data, "Raw")
    n = bo = 0
    for root, dirs, files in os.walk(sa):
        rel = os.path.relpath(root, sa)
        if rel.split(os.sep)[0] == "Audio":
            continue
        for f in files:
            if f.endswith(".bundle") and bundle_dir is None:
                bo += 1
                continue
            src = os.path.join(root, f)
            if f.endswith(".bundle"):
                src = os.path.join(bundle_dir, f)
                if not os.path.isfile(src):
                    sys.exit("Thiếu bundle đã chuyển: " + f)
            d = os.path.join(raw, rel, f)
            os.makedirs(os.path.dirname(d), exist_ok=True)
            shutil.copyfile(src, d)
            n += 1
    print(f"Data/Raw: {n} file, bỏ {bo} bundle và thư mục Audio")

    plist = os.path.join(out, "Info.plist")
    s = open(plist, encoding="utf-8").read()
    k = "<key>CFBundleDisplayName</key>"
    i = s.index(k)
    j0 = s.index("<string>", i)
    j1 = s.index("</string>", j0)
    s = s[:j0] + "<string>" + TEN_APP + s[j1:]
    if ban:
        j0 = s.index("<string>", s.index("<key>CFBundleShortVersionString</key>"))
        s = s[:j0] + "<string>" + ban + s[s.index("</string>", j0):]
        print("phiên bản", ban)
    open(plist, "w", encoding="utf-8", newline="\n").write(s)
    pbx = os.path.join(out, "Unity-iPhone.xcodeproj", "project.pbxproj")
    s = open(pbx, encoding="utf-8").read()
    cu = "PRODUCT_BUNDLE_IDENTIFIER = local.ror2shell.ios;"
    if s.count(cu) == 0:
        sys.exit("project.pbxproj: không thấy bundle id cũ")
    s = s.replace(cu, f"PRODUCT_BUNDLE_IDENTIFIER = {BUNDLE_ID};")
    open(pbx, "w", encoding="utf-8", newline="\n").write(s)
    print(f"tên app {TEN_APP}, bundle id {BUNDLE_ID}")

    # Bộ nhớ có file phía sau (RoR2Swap.m): Unity gọi r2sw_* thay cho malloc.
    if not os.path.isfile(os.path.join(out, "Libraries", "Plugins", "iOS", "RoR2Swap.m")):
        sys.exit("project Xcode thiếu RoR2Swap.m")
    subprocess.run([sys.executable, "-I", os.path.join(os.path.dirname(os.path.abspath(__file__)), "doi_huong_malloc.py"),
                    os.path.join(out, "Libraries", "libiPhone-lib.a")], check=True)

    icon = os.path.join(os.path.dirname(os.path.abspath(__file__)), "icon.ps1")
    subprocess.run(["powershell", "-ExecutionPolicy", "Bypass", "-File", icon, "-Xcode", out], check=True)

    if "--zip" in flags:
        z = out.rstrip("/\\") + ".zip"
        tu_choi(z)
        print("nén", z, "...")
        with zipfile.ZipFile(z, "w", zipfile.ZIP_DEFLATED, compresslevel=6, allowZip64=True) as zf:
            for root, dirs, files in os.walk(out):
                for f in files:
                    p = os.path.join(root, f)
                    zf.write(p, os.path.relpath(p, out).replace(os.sep, "/"))
        print("xong", os.path.getsize(z) // (1 << 20), "MB")


if __name__ == "__main__":
    main(sys.argv[1:])
