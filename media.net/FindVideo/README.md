# findvideo.net

findvideo.net finds video files by name, and runs actions on the results at a prompt: show the
properties, rename, delete, filter, make a playlist, and more. It is the C# port of
`media.shd/findvideo.sh`. Both are installed: `findvideo` is the Bash script and `findvideo.net`
is this program. The C# program may take over the name `findvideo` in a later release.

```
$ findvideo.net narnia
Searching recursively in: /share/videos/

Matches:
0) Narnia/Prince Caspian [fantasy].mp4
1) The Lion, The Witch [fantasy].mp4

Enter a command, or h for help, or q to quit: p
```

Run `findvideo.net -h` for the options, and `h` at the prompt for the commands. The options, the
commands and the output are the same as those of `findvideo`, except for the bugs that the port fixes.

## Differences from findvideo.sh

- When the output goes to a file or a pipe, there is no prompt: the program writes the results and
  exits. (findvideo.sh always showed the prompt.)
- `p` reads the properties with ffprobe, not mediainfo. Files have the same size only if they have
  the same number of bytes, and the durations are in seconds also for files that are longer than an hour.
- The line editor has a history (Up and Down) and lets you edit the file name for `e`, but it has no
  vi mode.
- `n` (normalize) is not implemented yet, as in findvideo.sh.

## Install

findvideo.net is part of the media module of Dr. Bash. The full edition installs it:

- `build.sh full` compiles it (the .NET 10 SDK is necessary), and puts only the compiled program in
  the package.
- `install.sh full` installs the .NET 10 runtime and ffmpeg if they are missing, copies the program
  to `$DRB_SRC/media.net/FindVideo`, and links it as `findvideo.net` with `mkbinlink`.

The program uses the Dr. Bash settings: `~/.DrBash/global.conf` and `~/.DrBash/media-scripts.conf`
(DRB_MEDIA_REPO, DRB_MEDIA_REPOSEARCH, DRB_MEDIA_COMPACT, DRB_MEDIA_MAP and the others).

## Build and test

Requirements: the .NET 10 SDK (source `dotnet/dotnet.env.sh`), and `ffmpeg`. In this directory:

```
dotnet build -c Release
bin/Release/net10.0/findvideo.net -h
dotnet test ../DrMedia.slnx
```

The tests in `../FindVideo.Tests` compare the program with the output of findvideo.sh for the same
files (`Expected/`), and test the bugs that the port fixes.
