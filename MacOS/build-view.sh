#!/bin/zsh
# Builds Build/MacOS/MajdataView.app. The project is built from a working copy, so an editor
# older than ProjectVersion.txt can be used without downgrading the tracked project.
set -e
root="${0:A:h:h}"
work="$root/Build/MacOS/UnityProject"
unity="${UNITY:-$(ls -d /Applications/Unity/Hub/Editor/6000.*/Unity.app/Contents/MacOS/Unity | sort -V | tail -1)}"
mkdir -p "$work"
rsync -a --delete --exclude 'StreamingAssets/ffmpeg.exe*' "$root/Assets" "$root/ProjectSettings" "$work/"
# Keeps the path of this folder out of the compiled scripts.
print -r -- "-pathmap:\"$work\"=MajdataView" >> "$work/Assets/csc.rsp"
mkdir -p "$work/Packages"
/usr/bin/python3 "$root/MacOS/adapt-unity-packages.py" "$unity" "$root" "$work"
"$unity" -batchmode -quit -projectPath "$work" -buildTarget StandaloneOSX \
    -executeMethod AlphaMacBuild.BuildView -logFile "$root/Build/MacOS/unity.log" >/dev/null || {
    grep -E 'error CS|Error building|Exception:|build failed' "$root/Build/MacOS/unity.log" | sort -u | head -40
    exit 1
}
burst="$work/Build/MacOS/MajdataView.app/Contents/PlugIns/lib_burst_generated.bundle"
if [[ -f "$burst" ]]; then
    install_name_tool -id @rpath/lib_burst_generated.bundle "$burst" 2>/dev/null
    codesign --force --sign - "$burst"
fi
# Batch workers must start without a Dock tile and without taking the focus; MacWindowBridge.cs
# turns every other View into a regular app.
plutil -replace LSUIElement -bool true "$work/Build/MacOS/MajdataView.app/Contents/Info.plist"
"$root/MacOS/add-encoders.sh" "$work/Build/MacOS/MajdataView.app"
rsync -a --delete "$work/Build/MacOS/MajdataView.app/" "$root/Build/MacOS/MajdataView.app/"
echo "Built $root/Build/MacOS/MajdataView.app"
