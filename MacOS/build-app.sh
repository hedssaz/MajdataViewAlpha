#!/bin/zsh
# Builds Build/MacOS/MajdataAlpha.app, the complete program for Apple Silicon. Needs the .NET 10 SDK and the
# Xcode command line tools; Unity and ffmpeg's sources only if MajdataView.app or the encoders are missing.
#
#   MajdataAlpha.app/Contents/MacOS/MajdataLauncher                       the desktop pet
#   MajdataAlpha.app/Contents/Helpers/App/MajdataEdit.app                 the editor
#     Contents/Resources/Program                                          editor, launcher and their .NET runtime
#   MajdataAlpha.app/Contents/Helpers/App/MajdataView.app                 the player with ffmpeg
set -e
set -o pipefail
root="${0:A:h:h}"
out="$root/Build/MacOS"
work="$out/AppStage"
version="$(sed -n 's/^  bundleVersion: //p' "$root/ProjectSettings/ProjectSettings.asset")"

[[ -x "$out/ffmpeg/bin/ffmpeg" && -x "$out/ffmpeg/bin/ffprobe" ]] || "$root/MacOS/build-ffmpeg.sh"
[[ -d "$out/MajdataView.app" ]] || "$root/MacOS/build-view.sh"

for old in publish app; do [[ ! -d "$work/$old" ]] || rm -r "$work/$old"; done
app="$work/app/MajdataAlpha.app"
edit="$app/Contents/Helpers/App/MajdataEdit.app"
view="$app/Contents/Helpers/App/MajdataView.app"
program="$edit/Contents/Resources/Program"
mkdir -p "$app/Contents/"{MacOS,Resources} "$edit/Contents/"{MacOS,Resources}

publish() { # project host path-from-the-host-to-the-program-folder
    echo "Publishing $1"
    dotnet publish "$root/MacOS/$1/$1.csproj" -c Release -v quiet -nologo --self-contained --artifacts-path "$work/dotnet" \
        -o "$work/publish/$1" -p:DebugType=none -p:PublishReadyToRun=true -p:PathMap="$root/=/MajdataAlpha/" \
        -p:BundleHost="$2" -p:BundleAssembly="$3/$1.dll" >"$work/$1.log" 2>&1 ||
        { grep -E "error" "$work/$1.log" | sort -u | head -40; exit 1; }
    rm "$work/publish/$1/$1" # This one expects the assembly beside it.
}
publish MajdataEdit "$edit/Contents/MacOS/MajdataEdit" ../Resources/Program
publish MajdataLauncher "$app/Contents/MacOS/MajdataLauncher" ../Helpers/App/MajdataEdit.app/Contents/Resources/Program

# Both programs run from one folder, which only works while they agree on every library.
mv "$work/publish/MajdataEdit" "$program"
( cd "$work/publish/MajdataLauncher" && find . -type f -print0 ) | while IFS= read -r -d '' file; do
    if [[ -e "$program/$file" ]]; then
        cmp -s "$work/publish/MajdataLauncher/$file" "$program/$file" || { echo "Launcher and editor need different versions of $file" >&2; exit 1; }
    else
        mkdir -p "$program/${file:h}"
        mv "$work/publish/MajdataLauncher/$file" "$program/$file"
    fi
done

cp -cR "$out/MajdataView.app" "$view"
"$root/MacOS/add-encoders.sh" "$view" 2>/dev/null

swift "$root/MacOS/make-icon.swift" "$root/MajdataEdit/bear-3.ico" "$work/app/AppIcon.iconset"
iconutil -c icns "$work/app/AppIcon.iconset" -o "$app/Contents/Resources/AppIcon.icns"
cp "$app/Contents/Resources/AppIcon.icns" "$edit/Contents/Resources/AppIcon.icns"
cp "$app/Contents/Resources/AppIcon.icns" "$view/Contents/Resources/PlayerIcon.icns"

licenses="$app/Contents/Resources/Licenses"
cp -R "$root/Licenses/MacOS" "$licenses"
cp -R "$root/Licenses/WebRTC" "$licenses/WebRTC"
cp "$root/Licenses/GenSenRounded-OFL.txt" "$root/Fonts/MajdataUIRounded-OFL.txt" "$licenses/"

plist() { # bundle key type value ...
    local file="$1/Contents/Info.plist"; shift
    [[ -f "$file" ]] || plutil -create xml1 "$file"
    while (( $# )); do plutil -replace "$1" "-$2" "$3" "$file"; shift 3; done
}
common=(
    CFBundleShortVersionString string "$version" CFBundleVersion string "$version"
    CFBundleInfoDictionaryVersion string 6.0 CFBundlePackageType string APPL
    CFBundleDevelopmentRegion string en CFBundleLocalizations json '["en","zh-Hans","ja"]'
    LSMinimumSystemVersion string 14.0 LSArchitecturePriority json '["arm64"]'
    NSLocalNetworkUsageDescription string "Connects you directly to other people who edit the same chart on this network."
    NSHighResolutionCapable bool true NSHumanReadableCopyright string "GPL-3.0. Jian04, bbben and contributors."
)
# The pet belongs to no program in the Dock.
plist "$app" $common CFBundleName string MajdataAlpha CFBundleDisplayName string MajdataAlpha \
    CFBundleIdentifier string com.bbben.MajdataAlpha CFBundleExecutable string MajdataLauncher CFBundleIconFile string AppIcon \
    LSApplicationCategoryType string public.app-category.music LSUIElement bool true
# An editor started for a batch export must not take the focus or a Dock tile. The system decides that before
# the program runs, so every editor starts as an agent, and the ones with a window turn into regular apps.
plist "$edit" $common CFBundleName string MajdataEdit CFBundleDisplayName string MajdataEdit \
    CFBundleIdentifier string com.bbben.MajdataEdit CFBundleExecutable string MajdataEdit CFBundleIconFile string AppIcon \
    LSApplicationCategoryType string public.app-category.music LSUIElement bool true
plist "$view" $common CFBundleDisplayName string MajdataView CFBundleGetInfoString string "MajdataView $version"
for bundle in "$app" "$edit"; do
    mkdir -p "$bundle/Contents/Resources/"{zh-Hans,ja}.lproj
    print '"NSLocalNetworkUsageDescription" = "用于与同一网络中的其他谱师直接联机写谱。";' >"$bundle/Contents/Resources/zh-Hans.lproj/InfoPlist.strings"
    print '"NSLocalNetworkUsageDescription" = "同じネットワークの相手と直接つないで譜面を共同編集するために使います。";' >"$bundle/Contents/Resources/ja.lproj/InfoPlist.strings"
done

# From the inside out: a signature covers the finished state of everything below it.
xattr -cr "$app"
sign() { codesign --force --sign - --timestamp=none "$@" 2>/dev/null || { echo "Signing failed: $*" >&2; exit 1; } }
find "$program" -type f -print0 | while IFS= read -r -d '' file; do
    kind="$(file -b "$file")"
    # BASS is passed on as its makers signed it.
    [[ "$kind" == Mach-O* && "${file:t}" != libbass* ]] || continue
    [[ "$kind" != *universal* ]] || lipo "$file" -thin arm64 -output "$file"
    sign "$file"
done
sign --preserve-metadata=entitlements,flags "$view"
sign "$edit"
sign "$app"
codesign --verify --deep --strict "$app"

unwanted="$(find "$app" \( -iname '*.exe' -o -iname '*.pyd' -o -iname '*.bat' -o -name '*.pdb' -o -name '*.pyc' -o -name '*.meta' \
    -o -name __pycache__ -o -name '._*' -o -name .DS_Store -o -name 'bass*.dll' \) -print; grep -rlaF -e "$root" -e "$HOME/" "$app" || true)"
[[ -z "$unwanted" ]] || { echo "These files do not belong into the app:\n$unwanted" >&2; exit 1; }

if pgrep -qf "$out/MajdataAlpha.app/"; then
    echo "$out/MajdataAlpha.app is running and was left alone. The new build is $app"
    exit
fi
[[ ! -d "$out/MajdataAlpha.app" ]] || rm -r "$out/MajdataAlpha.app"
mv "$app" "$out/MajdataAlpha.app"
echo "Built $out/MajdataAlpha.app ($(du -sh "$out/MajdataAlpha.app" | cut -f1 | tr -d ' '))"
