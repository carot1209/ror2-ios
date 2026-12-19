"""Dựng project Unity "GameShell": project rỗng chứa nguyên 56 DLL dựng sẵn của RoR2 (loại 16 trong ScriptingAssemblies.json).

Vì sao: bản PC đóng toàn bộ code game (kể cả Assembly-CSharp) thành DLL dựng sẵn, nên chỉ cần chép
các DLL đó vào Assets/Plugins là có đúng bộ code của bản gốc cho IL2CPP. Không phải dịch ngược hay dựng lại script.

Gọi (Git Bash):
  python -I tools/GameShell/tao_project.py "<thư mục Risk of Rain 2_Data của bản cài>" C:/port/ror2/data/spike/GameShell
  "/c/Program Files/Unity 2021.3.45f2/Editor/Unity.exe" -batchmode -quit -buildTarget iOS \\
    -projectPath C:/port/ror2/data/spike/GameShell -executeMethod ShellBuild.IOS -logFile C:/port/ror2/data/spike/out/shell_ios.log
Chỉ đọc thư mục game. Từ chối ghi vào thư mục có "Epic Games"."""
import json, os, shutil, sys

UNITY = "C:/Program Files/Unity 2021.3.45f2/Editor/Data/Resources/PackageManager/BuiltInPackages"
game, proj = sys.argv[1], os.path.abspath(sys.argv[2])
if "epic games" in proj.lower():
    sys.exit("Tu choi ghi vao thu muc game")

j = json.load(open(os.path.join(game, "ScriptingAssemblies.json")))
pre = [n for n, t in zip(j["names"], j["types"]) if t == 16]
plug = os.path.join(proj, "Assets/Plugins/Game")
os.makedirs(plug, exist_ok=True)
for n in pre:
    shutil.copy2(os.path.join(game, "Managed", n), os.path.join(plug, n))

# Giữ toàn bộ DLL game: kiểu chỉ được dùng qua reflection hoặc qua dữ liệu trong bundle sẽ bị IL2CPP strip,
# vì bundle không nằm trong project nên Unity không thấy chúng được dùng.
with open(os.path.join(proj, "Assets/link.xml"), "w") as f:
    f.write("<linker>\n" + "".join('  <assembly fullname="%s" preserve="all"/>\n' % n[:-4] for n in pre) + "</linker>\n")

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
shutil.copy2(os.path.join(here, "../../native/ios_plugins/RoR2IOSPlugins.m"), os.path.join(ios, "RoR2IOSPlugins.m"))
print("dll", len(pre), "module", len(mods))
