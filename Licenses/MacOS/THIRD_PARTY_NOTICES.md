# MajdataAlpha for macOS: licences of the bundled software

MajdataAlpha (launcher, MajdataEdit and MajdataView) is free software under the GNU General Public License,
version 3: GPL-3.0.txt. It is based on MajdataView and MajdataEdit 4.4.0 by bbben (LingFeng-bbben) and
contributors, https://github.com/LingFeng-bbben/MajdataView. Alpha author: Jian04, https://github.com/Jian04.
Parts of the editor are Copyright (c) Moying-moe, MIT License. The noise zone rendering follows Phira-Pro,
https://github.com/Phira-Pro/Phira-Pro, GPL-3.0.

## ffmpeg and ffprobe

MajdataView.app/Contents/Resources/Data/StreamingAssets/Encoders/macos-arm64. Separate programs, built without
changes to the sources by MacOS/build-ffmpeg.sh in the MajdataAlpha sources; that script holds the exact build
options and checksums. The build enables GPL parts, so both programs are under the GNU General Public License,
version 2 or later: GPL-2.0.txt. "ffmpeg -version" prints the configuration.

| Component | Version | Licence | Source |
| --- | --- | --- | --- |
| FFmpeg | 9.1 | GPL 2 or later as built (LGPL-2.1.txt for most files) | https://ffmpeg.org/releases/ffmpeg-9.1.tar.xz |
| x264 | commit b35605ace3ddf7c1a5d67a2eb553f034aef41d55 | GPL 2 or later: GPL-2.0.txt | https://code.videolan.org/videolan/x264 |
| LAME | 4.1 | LGPL 2 or later: LGPL-2.0.txt | https://downloads.sourceforge.net/project/lame/lame/4.1/lame-4.1.tar.gz |
| libogg | 1.3.6 | BSD: libogg.txt | https://ftp.osuosl.org/pub/xiph/releases/ogg/libogg-1.3.6.tar.gz |
| libvorbis | 1.3.7 | BSD: libvorbis.txt | https://ftp.osuosl.org/pub/xiph/releases/vorbis/libvorbis-1.3.7.tar.xz |
| Opus | 1.6.1 | BSD: libopus.txt | https://ftp.osuosl.org/pub/xiph/releases/opus/opus-1.6.1.tar.gz |
| libvpx | 1.17.0 | BSD, with a patent grant: libvpx.txt | https://github.com/webmproject/libvpx/archive/refs/tags/v1.17.0.tar.gz |

H.264, AAC and other formats may be covered by patents in some countries. These licences grant no rights to them.

## BASS

libbass.dylib 2.4.18.3 and libbass_fx.dylib 2.4.12.6 are proprietary libraries, not covered by the GPL.
BASS: Copyright (c) Un4seen Developments Ltd., https://www.un4seen.com. BASS FX: Copyright (c)
JOBnik! (Arthur Aminov), https://www.jobnik.org. BASS is free for non-commercial use: by someone who makes no money
from the product, through sales, advertising or otherwise. Any other use needs a licence from Un4seen Developments.
BASS FX is free to use together with BASS.

The files were copied unchanged from MajdataPlay 2.0.3 for macOS (MajdataPlay.app/Contents/PlugIns). SHA-256:

    2f5b02406d42e94b13bf1faf32cf7c6c70dc0b0ab476b6830284cb998d01f974  libbass.dylib
    f0139521ee0928c397d7a600a0deb1ef8c5d4b1ac84bbbaf082f236c36ea087a  libbass_fx.dylib

BASS.NET (Bass.Net.dll) 2.4.17.5, Copyright (c) radio42, is freeware for personal, non-commercial use: BASS.NET.txt.

## Unity

MajdataView.app contains the Unity 6000.5 player runtime, Copyright (c) Unity Technologies, under the Unity terms
of service, https://unity.com/legal, and the Mono runtime, MIT License. Json.NET for Unity: MIT License, see below.

## Fonts

| Font | Rights |
| --- | --- |
| MajdataUIRounded, based on GenSenRounded 2 TW; GenSenRounded 2 TW | SIL Open Font License 1.1: MajdataUIRounded-OFL.txt, GenSenRounded-OFL.txt |
| Noto Sans SC, Copyright 2014-2021 Adobe | SIL Open Font License 1.1: OFL-1.1.txt |
| GenJyuuGothic Monospace, Copyright 2014, 2015 Adobe; 2015 M+ FONTS PROJECT | SIL Open Font License 1.1: OFL-1.1.txt |
| Liberation Sans, Copyright 2010 Google, 2012 Red Hat | SIL Open Font License 1.1: OFL-1.1.txt |
| Allerta, Copyright 2009 Matt McInerney | SIL Open Font License 1.1: OFL-1.1.txt |
| Aileron | No rights reserved, as the font file states |

The following fonts came with the original project and belong to their makers. They are not covered by the GPL, and
the project holds no document that permits passing them on:

| Font | Owner |
| --- | --- |
| FOT-NewRodin Pro EB, FOT-Rodin Pro EB, FOT-Seurat Pro DB | Fontworks Inc. |
| Microsoft YaHei Bold | Microsoft Corporation, Founder |
| Albany W01 Bold, Helvetica Now Text Black | Monotype Imaging Inc. and affiliates |
| Minimoon | not stated in the font file |

## .NET libraries

.NET 10 runtime, Copyright (c) .NET Foundation and Contributors: MIT License; its own notices are in
dotnet-third-party.txt. SkiaSharp 3.119.4 and HarfBuzzSharp 8.3.1.3, Copyright (c) 2015-2016 Xamarin, Inc.,
Copyright (c) 2017-2018 Microsoft Corporation: MIT License; Skia, HarfBuzz and the libraries inside them:
SkiaSharp-HarfBuzz-third-party.txt.

MIT License, text below:

- Avalonia 12.2.2, Copyright (c) 2013-2026 The AvaloniaUI Project
- AvaloniaEdit 12.0.0, Copyright (c) 2017-2026 The AvaloniaUI Project, based on AvalonEdit, Copyright (c) AlphaSierraPapa for the SharpDevelop Team
- MicroCom.Runtime 0.11.7, Copyright (c) 2021 Nikita Tsukanov
- Newtonsoft.Json 13.0.3, Copyright (c) 2007 James Newton-King
- DiscordRichPresence 1.2.1.24, Copyright (c) Lachee
- Semver 2.3.0, Copyright (c) 2013 Max Hauser, Jeff Walker
- Makaretu.Dns 2.0.1 and Makaretu.Dns.Multicast 0.27.0, Copyright (c) 2018-2019 Richard Schneider
- websocket-sharp (SIPSorcery.WebSocketSharp 0.0.1), Copyright (c) sta.blockhead
- BouncyCastle.Cryptography 2.7.0, Copyright (c) 2000-2026 The Legion of the Bouncy Castle Inc.
- Microsoft.Extensions.Logging.Abstractions and Microsoft.Extensions.DependencyInjection.Abstractions 10.0.11, Copyright (c) Microsoft Corporation

Other licences:

- SIPSorcery and SIPSorceryMedia.Abstractions 10.0.17, Copyright (c) 2010-2026 Aaron Clauson: WebRTC/SIPSorcery-LICENSE.md
- Concentus 2.2.2, Copyright (c) Xiph.Org Foundation, Skype Limited, CSIRO, Microsoft Corp.: WebRTC/Concentus-LICENSE
- TagLibSharp 2.3.0, Copyright (c) 2006-2007 Brian Nickel, 2009-2020 other contributors: LGPL 2.1, LGPL-2.1.txt; source: https://github.com/mono/taglib-sharp. TagLibSharp.dll is a separate file and can be replaced.
- DnsClient 1.8.0, Copyright (c) 2024 Michael Conrad: Apache-2.0.txt
- Common.Logging 3.4.1, by Aleksandar Seovic, Mark Pollack, Erich Eichinger and Stephen Bohlen: Apache-2.0.txt
- SimpleBase 1.3.1, Copyright (c) 2014-2017 Sedat Kapanoglu: Apache-2.0.txt
- IPNetwork2 2.1.2, Copyright (c) 2017 Luc Dvchosal: BSD 2-Clause, https://github.com/lduchosal/ipnetwork/blob/master/LICENSE

The folder WebRTC lists the packages of the collaboration feature in full.

### MIT License

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit
persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## MaiMuriDX

tools/MaiMuriDX/lib holds the chart checker's Python sources as they came with the original project, which names no
licence for them. Python itself is not included.
