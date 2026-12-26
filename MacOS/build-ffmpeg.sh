#!/bin/zsh
# Builds self-contained arm64 ffmpeg and ffprobe into Build/MacOS/ffmpeg/bin.
# Sources come from each project's own server and are pinned by SHA-256 or commit.
set -e
set -o pipefail
root="${0:A:h:h}"
work="$root/Build/MacOS/ffmpeg"
prefix="$work/deps"
jobs="${JOBS:-4}"
export MACOSX_DEPLOYMENT_TARGET=12.0
export CFLAGS="-arch arm64 -O2" LDFLAGS="-arch arm64"
export PKG_CONFIG_LIBDIR="$prefix/lib/pkgconfig"
mkdir -p "$work/src" "$work/log" "$prefix"

fetch() { # name url sha256
    local archive="$work/src/${2:t}"
    [[ -f "$archive" ]] || { curl -fsSL --retry 3 -o "$archive.part" "$2" && mv "$archive.part" "$archive"; }
    echo "$3  $archive" | shasum -a 256 -c - >/dev/null || { echo "Checksum mismatch: $archive"; exit 1; }
    [[ -d "$work/src/$1" ]] || { mkdir "$work/src/$1.new" && tar xf "$archive" --strip-components 1 -C "$work/src/$1.new" && mv "$work/src/$1.new" "$work/src/$1"; }
}
build() { # name configure-arguments...
    local name="$1"; shift
    [[ -f "$work/log/$name.done" ]] && return
    echo "Building $name"
    (
        cd "$work/src/$name" && ./configure "$@" || exit 1
        # These files put the options into the programs, which must not name folders of this machine.
        for config in config.h vpx_config.c; do [[ ! -f $config ]] || sed -i '' "s|$root/||g" $config; done
        make -j"$jobs" && make install
    ) >"$work/log/$name.log" 2>&1 ||
        { echo "$name failed:"; tail -25 "$work/log/$name.log"; exit 1; }
    touch "$work/log/$name.done"
}

fetch lame https://downloads.sourceforge.net/project/lame/lame/4.1/lame-4.1.tar.gz 9e429838b6f7d222c1c8b13aba22adf51a3dbb5e85ef835a1a9dc3d17967bb11
fetch ogg https://ftp.osuosl.org/pub/xiph/releases/ogg/libogg-1.3.6.tar.gz 83e6704730683d004d20e21b8f7f55dcb3383cdf84c0daedf30bde175f774638
fetch vorbis https://ftp.osuosl.org/pub/xiph/releases/vorbis/libvorbis-1.3.7.tar.xz b33cc4934322bcbf6efcbacf49e3ca01aadbea4114ec9589d1b1e9d20f72954b
fetch opus https://ftp.osuosl.org/pub/xiph/releases/opus/opus-1.6.1.tar.gz 6ffcb593207be92584df15b32466ed64bbec99109f007c82205f0194572411a1
fetch vpx https://github.com/webmproject/libvpx/archive/refs/tags/v1.17.0.tar.gz 1020f184046187baa2985dbde38e0691f49c44088bca7a1842b0236c6081dc0a
fetch ffmpeg https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz 1a4d394ae63d190a526cd052eb4415c156b5c5e2df37efab41a7de0b8fde2433
x264=b35605ace3ddf7c1a5d67a2eb553f034aef41d55
if [[ ! -d "$work/src/x264" ]]; then
    git init -q "$work/src/x264"
    git -C "$work/src/x264" fetch -q --depth 1 https://code.videolan.org/videolan/x264.git "$x264"
    git -C "$work/src/x264" checkout -q FETCH_HEAD
fi
[[ "$(git -C "$work/src/x264" rev-parse HEAD)" == "$x264" ]] || { echo "Unexpected x264 commit"; exit 1; }

# Current linkers reject this PowerPC-era flag.
sed -i '' 's/-force_cpusubtype_ALL//g' "$work/src/vorbis/configure"

static=(--prefix="$prefix" --enable-static --disable-shared)
build x264 $static --disable-cli --enable-pic
build lame $static --disable-frontend --disable-decoder
build ogg $static
build vorbis $static --with-ogg="$prefix" --disable-examples --disable-docs
build opus $static --disable-doc --disable-extra-programs
build vpx $static --target=arm64-darwin21-gcc --disable-examples --disable-tools --disable-docs --disable-unit-tests --enable-pic --enable-vp9-highbitdepth
build ffmpeg --prefix="$work" --arch=arm64 --cc=clang --pkg-config-flags=--static \
    --extra-cflags="-I$prefix/include" --extra-ldflags="-L$prefix/lib" \
    --disable-autodetect --enable-videotoolbox --enable-audiotoolbox --enable-zlib --disable-ffplay --disable-doc --disable-debug \
    --enable-gpl --enable-libx264 --enable-libmp3lame --enable-libvorbis --enable-libopus --enable-libvpx
if otool -L "$work/bin/ffmpeg" "$work/bin/ffprobe" | grep -E '^\s' | grep -vE '^\s+(/usr/lib|/System)/'; then
    echo "ffmpeg links outside the system"; exit 1
fi
if grep -qF "$root" "$work/bin/ffmpeg" "$work/bin/ffprobe"; then echo "ffmpeg contains the path of this folder"; exit 1; fi
echo "Built $work/bin/ffmpeg"
