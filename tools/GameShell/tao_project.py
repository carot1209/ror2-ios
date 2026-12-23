"""Dựng project Unity "GameShell": project rỗng chứa nguyên 56 DLL dựng sẵn của RoR2 (loại 16 trong ScriptingAssemblies.json).

Vì sao: bản PC đóng toàn bộ code game (kể cả Assembly-CSharp) thành DLL dựng sẵn, nên chỉ cần chép
các DLL đó vào Assets/Plugins là có đúng bộ code của bản gốc cho IL2CPP. Không phải dịch ngược hay dựng lại script.

Gọi (Git Bash):
  python -I tools/GameShell/tao_project.py "<thư mục Risk of Rain 2_Data của bản cài>" C:/port/Risk of Rain 2/data/spike/GameShell [<thư mục DLL đã vá> <thư mục RoR2iOS riêng>]
  "/c/Program Files/Unity 2021.3.45f2/Editor/Unity.exe" -batchmode -quit -buildTarget iOS \\
    -projectPath C:/port/Risk of Rain 2/data/spike/GameShell -executeMethod ShellBuild.IOS -logFile C:/port/Risk of Rain 2/data/spike/out/shell_ios.log
<thư mục DLL đã vá>: kết quả R2Patcher (RoR2.dll có móc iOS); DLL trong đó thay bản gốc. Kèm theo, assembly RoR2iOS
(tools/GameShell/RoR2iOS: hệ thống chơi offline thay EOS) được chép vào Assets/RoR2iOS.
<thư mục RoR2iOS riêng>: các file .cs viết theo code game đã dịch ngược (NetworkManagerSystemIOS.cs). KHÔNG để ở repo mở;
nằm ở data/ios_private/RoR2iOS trên máy và trong release của ror2-assets.
Chỉ đọc thư mục game. Từ chối ghi vào thư mục có "Epic Games"."""
import json, os, shutil, sys

UNITY = "C:/Program Files/Unity 2021.3.45f2/Editor/Data/Resources/PackageManager/BuiltInPackages"
game, proj = sys.argv[1], os.path.abspath(sys.argv[2])
patched = sys.argv[3] if len(sys.argv) > 3 else None
private = sys.argv[4] if len(sys.argv) > 4 else None
if patched and not private:
    sys.exit("can ca <thu muc RoR2iOS rieng> khi dung DLL da va")
if "epic games" in proj.lower():
    sys.exit("Tu choi ghi vao thu muc game")

j = json.load(open(os.path.join(game, "ScriptingAssemblies.json")))
pre = [n for n, t in zip(j["names"], j["types"]) if t == 16]
plug = os.path.join(proj, "Assets/Plugins/Game")
os.makedirs(plug, exist_ok=True)
for n in pre:
    src = os.path.join(patched, n) if patched and os.path.isfile(os.path.join(patched, n)) else os.path.join(game, "Managed", n)
    if src.startswith(patched or "\0"):
        print("dung ban da va:", n)
    shutil.copy2(src, os.path.join(plug, n))

# Giữ toàn bộ DLL game: kiểu chỉ được dùng qua reflection hoặc qua dữ liệu trong bundle sẽ bị IL2CPP strip,
# vì bundle không nằm trong project nên Unity không thấy chúng được dùng.
with open(os.path.join(proj, "Assets/link.xml"), "w") as f:
    keep = [n[:-4] for n in pre] + (["RoR2iOS"] if patched else [])
    f.write("<linker>\n" + "".join('  <assembly fullname="%s" preserve="all"/>\n' % n for n in keep) + "</linker>\n")

# Chỉ bật các module của engine. Không thêm gói ugui, TextMeshPro, Timeline...: game đã có bản DLL dựng sẵn,
# thêm gói sẽ sinh assembly thứ hai trùng tên.
mods = sorted(d for d in os.listdir(UNITY) if d.startswith("com.unity.modules."))
os.makedirs(os.path.join(proj, "Packages"), exist_ok=True)
json.dump({"dependencies": {m: "1.0.0" for m in mods}}, open(os.path.join(proj, "Packages/manifest.json"), "w"), indent=1)

ed = os.path.join(proj, "Assets/Editor")
os.makedirs(ed, exist_ok=True)
here = os.path.dirname(os.path.abspath(__file__))
for n in ("ShellBuild.cs", "ShellBuild.Editor.asmdef"):
    shutil.copy2(os.path.join(here, "Editor", n), os.path.join(ed, n))
pr = os.path.join(proj, "Assets/Probe")
os.makedirs(pr, exist_ok=True)
for n in ("ShellProbe.cs", "ShellProbe.asmdef"):
    shutil.copy2(os.path.join(here, "Probe", n), os.path.join(pr, n))
# Plugin native (log vào Documents, đo RAM): Unity chép mọi file trong Assets/Plugins/iOS vào project Xcode.
ios = os.path.join(proj, "Assets/Plugins/iOS")
os.makedirs(ios, exist_ok=True)
for n in ("RoR2IOSPlugins.m", "RoR2Swap.m"):
    shutil.copy2(os.path.join(here, "../../native/ios_plugins", n), os.path.join(ios, n))
# Wwise rỗng do R2Patcher sinh (cùng với AK.Wwise.Unity.API.dll đã đổi DllImport sang __Internal).
if patched:
    shutil.copy2(os.path.join(patched, "AkStub.c"), os.path.join(ios, "AkStub.c"))
    print("chep AkStub.c")
if patched:
    r2 = os.path.join(proj, "Assets/RoR2iOS")
    os.makedirs(r2, exist_ok=True)
    for d in (os.path.join(here, "RoR2iOS"), private):
        for n in os.listdir(d):
            if n.endswith((".cs", ".asmdef")):
                shutil.copy2(os.path.join(d, n), os.path.join(r2, n))
    print("RoR2iOS:", sorted(os.listdir(r2)))
print("dll", len(pre), "module", len(mods))
