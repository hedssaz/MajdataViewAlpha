"""Copy Packages/ into the working project, matching package versions to the installed editor."""
import json
import re
import shutil
import sys
from pathlib import Path

unity, root, work = map(Path, sys.argv[1:4])
project_version = re.search(r"m_EditorVersion: (\S+)", (root / "ProjectSettings/ProjectVersion.txt").read_text()).group(1)
editor_version = unity.parents[3].name
if editor_version == project_version:
    for name in ("manifest.json", "packages-lock.json"):
        shutil.copy2(root / "Packages" / name, work / "Packages" / name)
    sys.exit()

packages = unity.parents[1] / "Resources/PackageManager"
bundled = json.loads((packages / "Editor/manifest.json").read_text())
bundled = bundled.get("packages", bundled)
built_in = {path.name for path in (packages / "BuiltInPackages").iterdir()}
manifest = json.loads((root / "Packages/manifest.json").read_text())
adapted = {}
for name, version in manifest["dependencies"].items():
    if name.startswith("com.unity.modules."):
        if name in built_in:
            adapted[name] = version
    elif bundled.get(name, {}).get("version"):
        adapted[name] = bundled[name]["version"]
manifest["dependencies"] = adapted
target = work / "Packages/manifest.json"
text = json.dumps(manifest, indent=2)
if not target.exists() or target.read_text() != text:
    target.write_text(text)
(work / "ProjectSettings/ProjectVersion.txt").write_text(f"m_EditorVersion: {editor_version}\n")
