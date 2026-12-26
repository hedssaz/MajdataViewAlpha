#!/bin/zsh
# add-encoders.sh [MajdataView.app]: copies the encoders made by build-ffmpeg.sh into the app,
# where View's recorder and the editor look for them.
set -e
root="${0:A:h:h}"
app="${1:-$root/Build/MacOS/MajdataView.app}"
source="$root/Build/MacOS/ffmpeg/bin"
[[ -x "$source/ffmpeg" && -x "$source/ffprobe" ]] || { echo "Run MacOS/build-ffmpeg.sh first; View cannot record without ffmpeg." >&2; exit 1; }
target="$app/Contents/Resources/Data/StreamingAssets/Encoders/macos-arm64"
mkdir -p "$target"
cp -c "$source/ffmpeg" "$source/ffprobe" "$target/"
# The new files are not covered by the signature Unity made.
codesign --force --sign - --preserve-metadata=entitlements,flags "$app"
codesign --verify --strict "$app"
