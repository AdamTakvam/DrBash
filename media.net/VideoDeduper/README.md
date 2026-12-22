# VideoDeduper

VideoDeduper decides if two video files are duplicates. It writes the result of each check to the
system log and to standard output.

```
$ VideoDeduper movie1.mp4 movie2.mp4
Dedupe: "movie1.mp4" "movie2.mp4"
Sanity: Match
Size: <disabled>
Runtime: Match [0:42:10.033 / 0:42:10.100]
Frame Rate: Match [30000/1001 (29.97) / 30000/1001 (29.97)]
Aspect Ratio: Match [1.778 / 1.778]
Video Codec: <disabled>
Bitrate: <disabled>
Frames: Match(98) [start 98 at +0.03 s, end 99 at -0.07 s, compared at 427x240]
Audio: No Match(17) [file 2 is shifted +0.12 s]
Decision: Not a duplicate
```

## Install

VideoDeduper is part of the media module of Dr. Bash. The installer installs it as the
`media-dedupe` command if you say yes to the media module:

- `media.net/media-dedupe` is a link to the program (`VideoDeduper/bin/Release/net10.0/VideoDeduper`).
- `build.sh package` compiles VideoDeduper (the .NET 10 SDK is necessary) into that folder, and puts
  only the compiled program in the package.
- `install.sh` installs the .NET 10 runtime if it is missing. It installs from the distribution's
  packages, or else from the Microsoft package repository. It then copies `media.net` to
  `$DRB_MEDIA_NET`, and `mkbinlink` links `media-dedupe` in `$DRB_BIN`.
- `install-dev.sh` (for developers) compiles it in the repository, and links it in the same way.
- A new installation replaces `appsettings.json`: save your settings before you install again.

## Build and test

Requirements: the .NET 10 SDK (source `dotnet/dotnet.env.sh`), and `ffmpeg`. In this directory:

```
dotnet build -c Release
bin/Release/net10.0/VideoDeduper --help
dotnet test ../DrMedia.slnx
```

The `media-dedupe` link in this directory points to the Release build of the program. It works
after `dotnet build -c Release`.

Exit status: 0 = duplicate, 1 = not a duplicate, 2 = usage or settings error, 3 = a file cannot be read.

The results go to the first log that is available:

1. If the `DRMEDIA_LOG` environment variable is set, the file in that location. If it is a
   directory, the file is `DRMEDIA.log` in it.
2. The systemd journal. See earlier results with `journalctl -t VideoDeduper`. Each entry also
   has structured fields, for example `journalctl -t VideoDeduper DEDUPE_DECISION=duplicate`.
3. `DRMEDIA.log` in the home directory, if the journal does not accept the entry.

In a log file, each entry starts with a line that has the time, and the report and the fields
follow, indented by two spaces.

## How the checks work

The checks are done from the fastest to the slowest. The first check that fails stops the comparison,
and the remaining checks show `<skipped>`. A false "not a duplicate" costs some disk space, but a false
"duplicate" can cause a unique video to be deleted. Thus each doubtful case is "not a duplicate".

| Check | Default | What it does |
|---|---|---|
| Sanity | always on | Both files have video. Both or neither have audio. Both are at least 2 minutes long. |
| Size | disabled | File sizes are within `ToleranceBytes`. |
| Runtime | enabled | Runtimes are within `ToleranceSeconds` (2). |
| Frame Rate | enabled | Frame rates are exactly the same fraction. |
| Aspect Ratio | enabled | Display aspect ratios are within `TolerancePercent` (1). |
| Video Codec | disabled | Video codecs are the same. |
| Bitrate | disabled | Video stream bit rates are within `TolerancePercent` (5). |
| Frames | threshold 90 | SSIM of the frames at 1:00 from the start and 1:00 from the end, with a search for the best-aligned frame. |
| Audio | threshold 70 | Chromaprint fingerprints of 10 seconds from the middle of the audio. |

**Frames.** ffmpeg reads the two frames of each file, scales both files' frames to the size of the
smaller frame, and makes them smaller again so that the shorter side is approximately 256 pixels.
The Structural Similarity Index (SSIM) then compares brightness, contrast, and structure in small
windows, so compression artifacts and noise have only a small effect. Two copies often start or end a
few frames apart, and in a fast scene two adjacent frames can look quite different. Thus the frame
of file 1 is compared with each frame of file 2 from 1 second before to 1 second after the same time
(plus the runtime difference, to a maximum of 5 seconds), and the best score is used. The report shows
where file 2 matched best ("at -0.03 s"). The score is the lower of the start and end scores.

**Audio.** ffmpeg makes a Chromaprint fingerprint (the AcoustID library) of 10 seconds of audio from
the middle of file 1, and of a slightly longer part from the middle of file 2. Chromaprint mixes the
audio to mono and resamples it to 11025 Hz, so volume, normalization, sample rate, and lossy
compression have only a small effect. The matcher tries each alignment and counts the different bits.
The score is 0 for unrelated audio and 100 for identical audio.

The fingerprint of silence, noise, or hum is too uniform to compare. In that case ffmpeg measures
the peak level of both samples. If both are silent (−60 dBFS or less), the audio is a match.
Any other uniform sound is not a match.

Settings are in `appsettings.json` next to the program (or give a different file with `--config`).
The file contains comments that explain each value.

## Code

| Location | Namespace | Contents |
|---|---|---|
| `media.net/VideoDeduper/` | `DrMedia.VideoDeduper` | The command-line interface only. |
| `media.net/Lib/Dedupe/` | `DrMedia.Lib.Dedupe` | The checks, the settings, the decision, and the report. |
| `media.net/Lib/Video/` | `DrMedia.Lib.Video` | ffprobe metadata, frame extraction, SSIM, Chromaprint fingerprints, and audio levels. |
| `dotnet/Lib/Log/` | `DrDotNet.Lib.Log` | Writes entries to the systemd journal, or to a file. |

The tests are in `media.net/Lib.Tests/` and `dotnet/Lib.Tests/`. The code targets `net10.0`,
but the language version is limited to C# 8.0 (see `Directory.Build.props` in the repository root).
