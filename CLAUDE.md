# Notes for Claude

## Current task: port media.shd/findvideo.sh to C# (started 2026-12-06)

Moved from a Windows machine to Debian to do this work, because the scripts and the port must be tested on Debian.

### Decisions the owner made
- This is a straight port. Do not change behavior, except where the owner said to.
- Name: the C# program is `findvideo.net`. `findvideo.sh` stays too, for the 0.7 release. The C# one may take over the name `findvideo` in 0.8.
- Layout and names (decided 2026-12-06):
  - `lib/*.sh` → `dotnet/Lib/`: one project (`DrDotNet.Lib.csproj`), no solution file.
  - `media.lib/*.sh` → `media.net/Lib/`: one project (`DrMedia.Lib.csproj`).
  - Each `media.shd/` script → `media.net/<Name>/`: one console-app project with one source file (`media.net/FindVideo/FindVideo.cs`)
    and its references. VideoDeduper follows the same rule: `media.net/VideoDeduper/VideoDeduper.csproj` + `VideoDeduper.cs`.
  - No other `*.shd/` directory is ported. A dependency in any other place: talk to the owner first.
  - Port whole scripts, not only the functions that findvideo calls. Unit tests cover the functions that nothing calls yet.
  - One `.sh` file → one `.cs` file. If a script splits naturally into more files, put them in a subdirectory with a short
    name for the job (logging.sh → `dotnet/Lib/Log/`). Tell the owner when a script does not fit one file.
  - Folders, files and classes use PascalCase. Namespaces follow the folders: `dotnet/` = `DrDotNet`, `media.net/` = `DrMedia`
    (`media.net/Lib/Video/` = `DrMedia.Lib.Video`). Not `DrBash`: .NET is not Bash. Assembly names are the full namespace
    (`DrDotNet.Lib.dll`, `DrMedia.Lib.dll`), so that the two `Lib` projects do not collide; programs keep their program name.
  - Tests: a sibling folder `<Name>.Tests/` next to the project folder, with its own project: `media.net/FindVideo/` and
    `media.net/FindVideo.Tests/`, `media.net/Lib.Tests/`, `dotnet/Lib.Tests/`. Never a folder inside the project folder.
  - `media.net/DrMedia.slnx` lists the projects in `media.net/` (test projects too). `dotnet/Lib.Tests` runs on its own in CI (dotnet/Lib is a foreign reference, not in the solution).
  - Server-side code only: Linux. No Windows or Mac code (the Windows event log journal was removed).
  - `DrMedia.Video` → `media.net/Lib/Video/`, `DrMedia.Dedupe` → `media.net/Lib/Dedupe/`, `DrMedia.Log` → `dotnet/Lib/Log/`.
- Port the scripts that findvideo needs into those libraries. If something is already in .NET (for example ffprobe properties in `DrMedia.Lib.Video`), use it.
- Programs that findvideo runs (media-fixtitle, trashcan, and so on) stay as they are. Do not port them in this pass unless you must.
- Privileges: keep the current logic. If the user can sudo, file operations use sudo (`runParam=-r`). Do not change to "retry with sudo when it fails".
  The owner is considering a later change: remove all sudo from the code, and the user runs the program with sudo or not. Give an opinion on that when asked.
- The `x` command (show or set the program's state variables, for debugging) is ported too. In C#, it works on the program's state.
- Tests: write many. xUnit, as VideoDeduper does. Add them to CI (`.github/workflows/tests.yml`, `test-dotnet` job).
- C# rules: `Directory.Build.props` in the repository root (all .NET projects): net10.0, C# 8.0 only, nullable enabled, warnings are errors, XML doc comments.

### Line editor
Bash uses `read -e` (readline) with `set -o vi`, a private history (up/down), and pre-filled text (rename with `e`).
.NET `Console.ReadLine` has none of this. Decision: use an existing NuGet package; do not write an editor.
- Required: up/down command history, and pre-filled text that the user can edit.
- Not required: vi mode and other readline features.
- No Qt requirement (the owner dropped it on 2026-12-06: a client would be for Windows, and a separate effort).
- Package tests (2026-12-06, in a pty with real keys: pre-fill "abc", Backspace, X, Enter, then Up, Enter):
  - ReadLine.Reboot 3.4.1: pre-fill and history both work, C# 8 is fine (static API). MIT, no dependencies, deprecated (2022).
  - RadLine 0.10 (preview, MIT, needs Spectre.Console, released 2026-06): pre-fill and history both work, but the Up and Down
    keys must be bound to history (by default they move between lines; history is Ctrl+Up/Down):
    `editor.KeyBindings.Add<PreviousHistoryCommand>(ConsoleKey.UpArrow, (ConsoleModifiers?)null);` (needs `using RadLine;`),
    the same for `NextHistoryCommand` and DownArrow. Its `Prompt` and `Text` are `init` properties, so the calling project
    needs LangVersion 9.0 (C# 8 gives CS8400). Set them in an object initializer: `new LineEditor { Prompt = ..., Text = ... }`.
    One editor per pre-fill; history is per editor (`editor.History.Add`).
  - Terminaux 8.10 (19 MB, many unrelated dependencies): failed the quick test. UglyPrompt 0.4: no pre-fill.
    ReadLine 2.0.1 (2018): the default is not editable. PrettyPrompt 7.0: needs net11.0.
  - The owner (2026-12-06): "I don't give a shit about running C# 9 or 10. But I still don't want to see you use any of that
    garbage." So a higher LangVersion is OK only to use such a package; our code stays C# 8 style.
- Decided 2026-12-09: RadLine, with LangVersion 9.0 only in `DrDotNet.Lib.csproj` (only for RadLine's `init` properties;
  the root Directory.Build.props stays 8.0). Rule: no C# 9+ features in our code.
- input.sh port: done 2026-12-09, `dotnet/Lib/Input.cs` (`Input`, `ITerminal`, `ConsoleTerminal`, `PromptType`).
  RadLine is used only in `ConsoleTerminal`; tests use a scripted `ITerminal`. Tested in a pty with real keys (pre-fill,
  Up, a `[x]` prompt, ReadChar, TriggerLine, EditFilename -r). Prompts go to stderr (as `read -p`); the prompt is escaped
  for Spectre markup. If stdin or stderr is not a terminal, EditorLine reads a plain line (as `read -e` does).
  - Results are return values (EditFilename and Prompt: an out parameter and the Bash status). `set -o vi` and the extra
    read options that the Bash functions pass on (`$3+`/`$4+`: -n, -s, -t) are not ported. EditFilename -r: RunMode.Auto.
  - Bash bugs fixed (the owner approved Prompt and TriggerLine; the rest are clear): Prompt read `$ptype` but set `$pType`
    (always 99); Selection needs 2+ options and shows `Y/n/q`; Integer tested `$p` and took text as 0. TriggerLine tested
    `$triggerChars` (unset), matched keys as a regex (with a literal `\n`, so `n` was a trigger) and wrote the prompt before
    every key. EditFilename: an empty name renamed the file to `.mp4`; a name without an extension became `b.a`; `/a` gave
    `//b`. GetFileExtension: no dot gave the whole name, a dot in a folder name gave `d/b`. The Bash script is not changed.

### findvideo.sh bugs
- Fixed on 2026-12-06 (help and option names only):
  1. Option names are now `-r`/`-R` (was `-s`/`-S`), as the help says.
  6. Prompt help: removed the `c` command examples, the `a del` example, and the VALUE/EXPR/MODULE parameter types. The code is correct, not the help.
  7. Help now explains `^` and `$`. `$` is supported: FormatRegex makes a trailing `$` match before ` [tags]`.
- Not fixed, by decision:
  2. (Done 2026-12-28.) `n` (normalize) runs media-fixname on the results, in both versions.
  4. The search regex can match directory names, not only file names (`.*` can match `/`). Keep this behavior.
- Fixed on 2026-12-06 in `lib/input.sh` `EditFilename` (not tested):
  3. `mv` used `$filename`, which was the caller's variable, not its own. It worked only because of Bash dynamic scope; it now uses `$_filename`.
     `-e` (edit the extension) set `_extEdit` but read `extEdit`, so it had no effect; it now uses `_extension`. findvideo does not use `-e`.
     Also fixed: `media.shd/media-merge.sh` passed the text "file1" to `EditFilename -r` instead of `"$file1"`.
- Fixed on 2026-12-06 (the owner: do not port bugs; fix them if the fix is clear). Tested on Debian with findvideo.sh end to end:
  5. Drive mappings. Before, only a drive letter worked (`/share/videos/=Z` gave `Z:a.mp4`); URL and UNC mappings gave
     `https:\\myserver\videos\:a.mp4` and `\myserverVideos:a.mp4`, and `u` showed only the first character (`h:a.mp4`).
     Now `GetWinPath` (media.lib/playlist.sh) builds the client path from the kind of value, and `GetURL` (findvideo.sh) uses it.
     File `/share/videos/sub/a.mp4`; PATH may end in `/` or not:
     | mapping value (as typed after `l T /share/videos/=`) | playlist line and `u` output |
     |-----------------------------------------------------|------------------------------|
     | `Z`, `Z:`, `Z:\\` (typed `Z:\\\\`)                    | `Z:\sub\a.mp4` (the letter case is kept) |
     | `https://myserver/videos/` or without the last `/`  | `https://myserver/videos/sub/a.mp4` (no URL encoding, as before) |
     | `\\\\myserver\\Videos\\` (help example 6; the prompt `eval` halves the backslashes) | `\\myserver\Videos\sub\a.mp4` |
     PATH matches only at a folder boundary (`/share/videos` does not match `/share/videos2/x.mp4`); `/` matches every file.
     Also fixed: `_GetShareMap` returned at once when it was given its argument (`[ "$1" ] && return`), so the smb.conf
     `# DriveLetter:` fallback for `l` never worked. `Playlist created:` showed nothing when the playlist folder is not on a
     mapped share; it now shows the server path. `u PATH=...` now sets the mapping for this session and turns on URL output,
     as the help says; `u` alone still toggles. The `u` output is logged with `Log -l` (without it, `\a` in `Z:\a.mp4` is a bell).
     A drive letter or UNC mapping needs a Samba share on this server, so `l` (CreatePlaylist) and `u` now run `Require samba`
     for those (new `RequireSamba` in playlist.sh; not for URLs). Not inside GetWinPath: Require logs to stdout, which would
     go into the playlist lines.
- Fixed on 2026-12-09 (the owner): `p` showed results on a black background. It must use text colors and effects only, never
  a background color. Cause: findvideo calls `LogColorCSB $color $style 0`, and CreateFontCode changed the out-of-range
  background 0 to 40 (black). Now a background of 0 means none (`\e[style;colorm`), in `lib/logging.sh` and
  `dotnet/Lib/Log/Colors.cs`. findvideo is the only caller with 0; ShowAllFontStyles output is unchanged.
  (Code 40 is the theme's "black": the owner saw it as blue.)
- Fixed on 2026-12-09 (the owner agreed): `p` used styles 4 and 5 where the comments say italics and underline; 4 is
  underline and 5 is blink, which terminals do not show. Now 3 (italics: the same duration as the one before) and 4
  (underline: the same duration and size). Tested with findvideo.sh on Debian.
- To fix in the port only (the owner, 2026-12-09; findvideo.sh stays as it is): `p`'s "the same size" compares mediainfo's
  rounded "File size" text (`6.23 KiB`), so different files can match. The port compares the exact size in bytes.
- Fixed on 2026-12-06: findvideo.sh sourced media-props.sh before media-config.sh, but media-props.sh calls
  `ConfigGet_MEDIA_REPO` when it loads. This only showed when `DRB_EDITION` is not `Full` (then drbash.sh does not load the media
  libs itself, in alphabetical order): `MEDIA_ROOT` was empty and the search ran in `/`. Normal installs set `DRB_EDITION`
  (install.sh), so the owner has never seen it; this Debian machine's ~/.bashrc does not set it. findvideo.sh now sources
  media-config.sh first. New (the owner asked): ParseCLI exits with an error if the search folder resolves to `/`
  (`realpath -m`, so `//`, `/mnt/..` and a link to `/` count too), from DRB_MEDIA_REPO or `-d`. Port this check too.

### Plan
1. Move code to the layout above. Make `dotnet/Lib` and `media.net/Lib` projects, and put the shared .NET libraries in place.
   Done 2026-12-06, with logging.sh ported (`dotnet/Lib/Log/`, see "logging.sh port" below).
2. Port the dependencies. Done 2026-12-09 (config, media-config, logging, cli, general, run, files, help, input,
   media-props, playlist). Next: step 3: config (`lib/config.sh`, `media.lib/media-config.sh`), logging and colors, `media.lib/media-props.sh`
   (FormatFilename, resolution names, properties display), `media.lib/playlist.sh`, input (EditorLine, history, EditFilename).
3. `media.net/FindVideo/` program (`findvideo.net`): options, search/filter, result list, prompt loop, all actions.
   Done 2026-12-09 (not committed yet), with its tests (step 4 for the program). See "findvideo port" below.
4. Tests for each library and the program. Use `findvideo.sh` results on Debian as the expected results.
5. build.sh / install.sh: publish it and link it as `findvideo.net`. Add a README, and update the main README.
   Done 2026-12-09, redone 2026-12-21 (the owner rejected bespoke installers per program):
   - Each .NET program has a link at the top of its .NET folder: `media.net/findvideo.net` ->
     `FindVideo/bin/Release/net10.0/findvideo.net`, `media.net/media-dedupe` -> `VideoDeduper/bin/Release/net10.0/VideoDeduper`
     (the alias only; the old `media.net/VideoDeduper/media-dedupe` link is gone). A new program must add such a link.
   - mkbinlink (no FILE) links each such link of DRB_SRC_NET and DRB_MEDIA_NET in DRB_BIN with the same name
     (`LinkDotnetApp`): only targets with `bin` in the path; Release, else Debug, never both. No more backup of the
     whole bin folder: links are replaced one by one (`ln -sfn`). media.shd and DRB_MEDIA_NET only if DRB_EDITION=Full.
   - build.sh: one target `package` (../build/DrBash.tar.gz). PublishDotnet publishes each linked program into the
     folder its link points to, so the links work in the installed copy.
   - install.sh: no editions (one package, one folder, always the whole thing). It asks for the media module (`-M`
     answers no); DRB_EDITION is Full or Lite from that answer (other code reads it). `-a`/`--auto`/`-q`/`--quiet`
     with an optional `=REPO` (the owner, 2026-12-22; replaced `-m[=REPO]`): no questions at all: media module (unless
     -M) with REPO or ~/Videos, the ~/.bashrc.d loop added to ~/.bashrc (install-dev.sh: also installs Code). A word (`./install full`) shows
     the help, as -h does. The media module writes `$DRB_DATA/media-scripts.conf` with every DRB_MEDIA_* default (full
     paths: the Bash defaults keep a literal `~`); DRB_MEDIA_REPO is there, and (the owner, 2026-12-23) also exported in ~/.bashrc.d/drbash.sh.
     The owner's original file used `DRB_MEDIA_REPO=${DRB_MEDIA_REPO:-/path}`; the C# ShellSyntax rejects `${X:-y}`.
   - ~/.bashrc (the owner, 2026-12-28): it sources `~/.config/DrBash/*.conf`, so every DRB_* variable is in global.conf or
     media-scripts.conf (`export`), and nowhere else. ShowSalutation offers to append that loop (`BASHRC_LOOP`; skipped if
     ~/.bashrc already reads the .conf files; -a adds it without asking). `SetConfigDefault` adds the variables that an older
     .conf file does not have; the only value the installer changes is DRB_EDITION. `RemoveOldStartupFile` deletes the
     ~/.bashrc.d/drbash.sh of earlier installers. The uninstaller never edits ~/.bashrc.
     InstallManpages copies NAME.N.gz from the top folder, lib/ and *.shd/ (media.shd only with media) to manN.
   - Media owner and Samba (the owner, 2026-12-28; `SetupMediaOwner`, `SetupSamba`, `AddMediaShare` in install.sh, both
     installers): asks for DRB_MEDIA_USER/GROUP, creates only what does not exist (system user, nologin), saves them. Samba
     already installed: never touch it. Else install it and offer a share of DRB_MEDIA_REPO: always read-only, with a UNC path
     in the `# DriveLetter:` comment and in DRB_MEDIA_MAP, so findvideo asks nothing. -a skips Samba (it needs a password).
     `AllowPath` gives the owner an x ACL on private parent folders (a 700 home). smb.conf is checked with testparm first,
     and kept as smb.conf.before-drbash. `_GetShareMap`/`GetShareMap` accept a UNC path or URL in the comment.
     The share also sets `map to guest = never`: with Debian's `bad user`, Windows (which tries its own user name first) becomes
     a guest and may never ask for a password. Windows logs in once per server; the user must save the password in Explorer.
     Tested in a debian:13 container with smbclient. The uninstaller leaves Samba, the share, the user and the group.
   - DRB_MEDIA_SETUP=server|workstation|both (the owner, 2026-12-28 and 2027-01-01; `AskMediaSetup`; default server, -a keeps the
     saved one): where the videos are played. A workstation gets no Samba. findvideo `l` (both versions): server = client paths,
     workstation = local paths (`CreateLocalPlaylist`: LF, no BOM), both = TITLE.local.m3u8 and TITLE.m3u8; a mapping on the
     command line always means another computer. `v [#...]` (`WatchMedia`) plays the results with DRB_MEDIA_PLAYER (a command
     with parameters, default xdg-open), detached with setsid; several files as $XDG_RUNTIME_DIR/findvideo.m3u8.
   - Fixed in Bash 2027-01-01: GetParamName/GetParamValue with a - or = in the value (`-d=-`): plain `l` never worked.
   - Settings folder (the owner, 2026-12-27): DRB_DATA is ~/.config/DrBash (was ~/.DrBash; everything in it moved, literal
     path, not XDG_CONFIG_HOME). `MoveOldConfig` (install.sh, both installers) moves an old folder if the new one does not
     exist; `WarnOldDataExport` reports a ~/.bashrc that still sets the old path. The scripts have no fallback to ~/.DrBash.
   - `./install -u` (2026-12-22): removes the DRB_BIN links into DRB_SRC (or its real path), the man pages, DRB_SRC
     (only the link for a developer installation) and an old ~/.bashrc.d/drbash.sh (and the folder if empty). Asks before it
     deletes DRB_DATA (default: keep); `-up` (or -pu; purge) deletes it without asking. If ~/.bashrc has the block of
     an earlier installer (`# Dr. Bash (added by the installer)`), it tells the user to remove it. Keeps .NET, package
     repositories, the drbash group and /usr/local permissions.
   - `dotnet/dotnet-apt.sh runtime|sdk` installs .NET 10 with apt (Microsoft repository if the distribution has no
     package); install.sh uses it for the runtime (media only), install-dev.sh and build-dotnet.sh for the SDK.
     No ffmpeg: scripts `Require` it. install.sh only runs when executed, so that install-dev.sh can source its functions.
   - install-dev.sh (new; the owner, 2026-12-22: no git/gh, no media or repository question): always the media module
     with DRB_MEDIA_REPO=~/Videos, the drbash group and /usr/local steps from bonus/bashrc, link /usr/local/DrBash -> the
     repository, `dotnet-apt.sh sdk`, `build-dotnet.sh -c Release`, Code repository (asks before it installs Code),
     mkbinlink (answers "a"), man pages, the .bashrc lines. Each step is logged with the time; all output goes to the
     screen and to `install.log` in the repository (ignored by *.log; build.sh leaves it out of the package). Options: -h, -a[=REPO] (see install.sh).
   - appsettings.json: an installation replaces it (the owner: settings merge later, if anybody ever installs it).
   - Tested 2026-12-21 with scratch folders and a sudo stub (install.sh -m=, -M; install-dev.sh; mkbinlink Release/
     Debug/missing), and 2026-12-22 (install-dev.sh steps and `-u` on scratch folders). The owner does the real test.
   - DOTNET_ROOT: not set anywhere (the owner, 2026-12-22). dotnet.env.sh only adds ~/.dotnet/tools to the PATH;
     dotnet-install.sh (the old ~/.dotnet route) sets it from `which dotnet`. A DOTNET_ROOT without .NET in it makes
     the programs say "You must install .NET" (the SDK itself creates ~/.dotnet for tools and sentinel files).
     build.sh and build-dotnet.sh run `dotnet-apt.sh sdk` (installs the SDK only if it is missing).
   NuGet DLLs (RadLine, Spectre.Console) come with execute bits. Directory.Build.props clears the
   execute bits of every DLL after build and publish (2026-12-19), so only the program files stay executable.

### media-props.sh port (`media.net/Lib/MediaProps.cs`, class `MediaProps`)
- ffprobe (`IMediaProber`, DrMedia.Lib.Video) replaces exiftool (GetResolution) and mediainfo (the text that findvideo passes
  to DisplayMediaProperties). `FormatDuration` writes durations as mediainfo does (checked against mediainfo on Debian:
  two largest units, rounded down; "45 s 120 ms", "1 min 59 s", "1 h 0 min", "300 ms"). Heights and widths: "1,080 pixels".
  GetResolution runs `Require ffmpeg` (Bash: libimage-exiftool-perl). `_GetResolution` is the overload `GetResolution(w, h)`.
- MEDIA_ROOT and DISPLAY_FULL_PATH are properties (`MediaRoot` starts as MediaConfig.Repo, as when the Bash file loads).
  FormatFilename returns an empty string where Bash returned 99 or 1.
- Bash bugs fixed: DisplayMediaProperties read the caller's `$file` (dynamic scope; now `MediaInfo.Path`); the duration had
  a space in front (`Duration   45 s`, `6 KB |  45 s`); FormatFilename removed MEDIA_ROOT as a regex anywhere in the name
  (now only a prefix); the verbose `Resolution:` message gave height x width.
- The full table is indented by 8 spaces, as in Bash (there it comes from the source indentation of the LogTable lines).
- For step 3 (findvideo): `LogColor LGREEN "$(FormatFilename "$file") deleted"` runs after the file is deleted, so
  FormatFilename gives nothing and the message is " deleted". Format the name before the delete in the port.

### findvideo port (`media.net/FindVideo/FindVideo.cs`, assembly `findvideo.net`, namespace `DrMedia.FindVideo`)
- The Bash globals are fields; `x` shows and sets them by their Bash names in `declare -p` format (it does not create
  variables). Test hooks (internal): HasSudo, CanSudo, CanRun. `FindVideo.Tests/Expected/` holds findvideo.sh output for
  the files in `FindVideoTests.CreateFiles` (searches, a whole interactive session with piped input, -h, the prompt help).
- Search: `find -type f | grep -Ei "^.*/[^/]*${FormatRegex}[^/]*$"` with ExtendedRegex; symlinks no.
  Hidden files and everything in hidden folders under the search folder are left out (the owner, 2026-12-22; both:
  `find ROOT -mindepth 1 -name '.*' -prune -o -type f -print`; a hidden search folder itself is still searched).
  Sort as glibc `sort` in en_US (`SortCompare`: culture compare with IgnoreSymbols, ties by the full compare): checked.
- Prompt parameters: `ShellSyntax.SplitWords` (as `eval`: quotes, backslashes, $NAME, ~; no commands or globs).
- p/o: ffprobe; FormatMediaProperties gives the text that is colored as one block (as Bash).
- Bash bugs fixed (each has a test): a filter that left nothing hung the program (no prompt, busy loop); AddSearchTerm
  used a substring test ("ar" was not added after "narnia"); the history got the terms without spaces (`printf "%q"`);
  piped output stayed interactive (IsInteractive bug, see below: the port uses "stdout is redirected"); delete messages
  lost the name, and the y/n answer had no line break; Ctrl+D at the prompt looped; p with a bad index used an empty
  name (or result 0 for text); the first p file was compared with duration 0 (italics); p durations over an hour had
  only minutes (mediainfo text), now real seconds; p sizes are exact bytes (the owner); GetURL with a bad DRB_MEDIA_MAP
  gave an empty line; `a` without PATH used the shell variable $DRB_MEDIA_REPO (now MediaConfig.Repo); "Searching  in"
  (two spaces); `-dfoo` set MEDIA_ROOT to "-dfoo" (now an invalid-parameter warning); help example 6 showed single
  backslashes (Log halved them; the port shows what to type); `tabs 4` wrote codes into pipes (now only on a terminal).
- Kept as in Bash: the first p group is an empty group when the first duration is over 2 s (a blank line, and red is
  skipped, so the first color is green); `refreshResults` is never cleared (every redisplay searches again, so r refreshes);
  EditorLine writes its line break in quiet mode too.
- Small differences: e (edit) writes a blank line before each file (EditorLine), Bash one blank line for all; prompts
  (delete, overwrite, w) go to stderr (Input.ReadChar); the n command says that it is not implemented.
- RadLine writes a space after the prompt: ConsoleTerminal removes one trailing space (tested in a pty).
- 2026-12-22 (the owner): the help no longer shows `findvideo --version` (both). The version belongs to
  `drbashctl -v|--version` (GetDrBashVersion in lib/config.sh; DRBASH_VERSION in lib/version.sh,
  which config.sh needs sourced first; install.sh sources it by its own path; C#: Config.DrBashVersion).
- 2026-12-28: `o` without duplicates printed nothing, which looked broken: both versions now say "No duplicates found."
  The `o` help now says "Show duplicates only" (the owner: the old text read as the same results in another grouping).
  The port groups `p` and `o` within 2 seconds, findvideo.sh passes 0 (same whole second): leave it (the owner). Finding
  duplicates is the first feature where the C# version will diverge from Bash.
- Decided by the owner (2026-12-09), fixed in findvideo.sh and the port:
  (a) `p #...` results are sorted and color-grouped by runtime (as the code did); the help now says so.
  (b) The search folder: `-d=PATH` takes precedence; if it does not exist: error, exit 1 (`-d=.` is the current folder).
      Else DRB_MEDIA_REPOSEARCH true or unset: DRB_MEDIA_REPO; if it is unset or does not exist: `Warning: ...` and the
      current folder. Else (false): the current folder. Before, the repository was searched unless -d was given, and -d=.
      gave the repository. "Unset" means DRB_MEDIA_REPO itself (environment or media-scripts.conf), not ConfigGet: its
      default ~/Videos is not a configured repository (in Bash the default is the literal text, never a folder; in C# it
      is expanded and may exist). The help says "true or unset" and describes the fallback.
  (c) "Unsufficient permissions" is now "Insufficient" (both).
  In the port, `-dfoo` (no =) is an invalid-parameter warning; in Bash, `-d*` takes it as the path "-dfoo" (an error).

### media-fixname (2026-12-28)
- The owner: media-fixtitle and media-fixtags are one script again, `media.shd/media-fixname.sh`. For each file, the title and
  the tags are worked out first; if either fails, the file fails and keeps its name; else one question and one rename. The port
  (one program instead of two) must do the same. The .shdata files kept their media-fixtitle-/media-fixtags- names.
- A malformed tagfixes or autotags file stops the run (before, it ran without them: that would be half a name).
- FILE can have a path (findvideo `n` passes full paths); only the name changes. Exit codes: 1 = files failed, 2 = the user quit.
- `-y` renames without asking; deletions still ask. process-media passes all its flags on.
- `RemoveRetiredFiles` (install.sh) removes the old scripts, links and man page from an existing installation.
- Tests of the media scripts must never see the real library: test.media.sh unsets DRB_MEDIA_* and stops if the repository is
  not its own folder (on 2026-12-28 a run put five test files in the owner's library; they were removed).

### media script fixes in Bash (2026-12-24, the owner: "fix what you can fix"); the port must match
- Tests: `media.lib/test.media.sh` ("videoinfo, videocomp, media-merge, process-media" and "prompts and odd names").
- `-v`, `-vv`, `-q`: every script that sources drbash.sh ignored them since October 2025 (`media-fixtitle -vv` really renamed,
  `trashcan -vv` really deleted): the `=` loader (cli.sh) gives the loaded file `^^^sourced^^^` instead of the script's command line.
  Fixed 2026-12-25 (the owner) in drbash.sh, which now calls `_ParseCLI "$@"` itself; scripts must not call it. A script that uses these
  letters for something else sources `drbash.sh ""` (`drbashctl -v`). Tests: lib/test.logging.sh. They also count
  inside combined flags in every script (`-rvv` simulates; before, `trashcan -rvv` deleted): `_ParseCLI` with `IsSimpleFlagParam` (cli.sh).
  Parameter parsing belongs in the framework, never in one script (the owner). In Dr. Bash, `--` always means "read the rest of the
  parameters from stdin" and must be the last parameter, never "end of flags". trashcan.sh was the last script with the
  GNU meaning; it now uses `ParseParameters` (its first caller). Parameters from stdin count like the command line, also `-vv`
  (`ParseParameters` calls `_ParseCLI`), and an unbalanced quote on stdin is an error (before, the list was cut short).
- trashcan (the owner's rules, 2026-12-25): `-r` does the same as `rm -r`, without a search (tests compare with the real rm; before, it
  deleted everything with that name at any depth). `-s` searches all folders below: files only, with `-rs` also folders, with `-ds` only
  empty ones. It asks Y/n/v first; v and `-v` ask for each one; `-f` and `-q` don't ask; no answer (no terminal) deletes nothing. A search
  stays on one filesystem (`find -xdev`): the rclone cloud drives in ~ made it look like a hang. `-r "*.txt"` says how many more there are
  below. An existing name is always literal: `[tags]` in names were taken as a pattern, so findvideo fell back to `/bin/rm` for tagged files.
  Not fixed: `Log "-x..."` (first word like an unknown option) calls itself forever; don't start a message with a flag.
- `LogParamsCase` gives an extended glob, so it matches.
- `SplitMediaName` (media-config.sh) splits TITLE [TAGS].EXT for media-fixtitle and media-fixtags, without globbing.
- media-fixtitle: N and Q at the delete prompt work as n and q; a simulation asks and counts nothing; a cancelled edit renames nothing.
- media-fixtags: a resolution is a whole tag (`4kids` is not); `-r` replaces it and puts it last; exit 1 if a file failed.
- media-merge: FILE works (and skips the junk question); an unknown name stops it; extensions in any case; junk is files only,
  never folders or media files; -vv only lists.
- process-media: -s, -st and -vv change nothing (no chown, chmodt or merge); -y and -r go to media-fixtags only.
- The scripts work on the current folder, never on DRB_MEDIA_STAGING; the help now says so.
- (The three entries on media-fixtitle and media-fixtags above are now in media-fixname.)
- Not fixed in Bash: tag fixes and autotags run in hash order (a Bash associative array has no order). The port uses the file order.

### playlist.sh port (`media.net/Lib/Playlist.cs`, class `Playlist`)
- PLAYLIST_STRICT/TITLE/FILE/WINFILE are properties (the first three start from the environment). Files and maps are
  collections, not array names. `_GetShareMap` is `GetShareMap`; the smb.conf path is a constructor parameter (tests).
  `RequirePackage` (internal) lets tests skip installing samba. `tabs 4` runs only when the output is a terminal (Bash also
  wrote the codes into files and pipes). The overwrite question uses `Input.ReadChar` (stderr; Bash: stdout).
- `Lib.Tests/Expected/PlaylistHelp.txt` is the Bash help output (HOME=/home/u, without the `tabs` codes); the port matches it.
  The playlist bytes match Bash (od -c): BOM, CRLF, `#title.m3u8`.
- Bash bugs fixed: GetWinPath took the first match in the random order of the associative array (now the longest path);
  smb.conf path values kept trailing spaces; PLAYLIST_STRICT left a partial playlist; when no file was mapped, an
  existing playlist that the user agreed to overwrite was deleted. The playlist is now written in one step at the end.
- Help typos fixed in both (the owner, 2026-12-09): "betwwen", "save the playlist is", and a stray ")" after `$PLAYLIST_TITLE.m3u8`.

### logging.sh port (`dotnet/Lib/Log/`, namespace `DrDotNet.Lib.Log`)
- `Logger` (instance: Output, Error, journal, Columns; the Bash globals QUIET/VERBOSE/DEBUG are properties), `LogFormat`, `Colors`.
  The journal classes are the former `DrMedia.Log`. Every Bash function has a C# member with the same name; its doc says "Bash: NAME".
- Differences, because they are Bash idioms: no escape interpretation (`printf %b`) — C# literals already have the characters,
  and runtime interpretation caused the `Z:\a.mp4` bell bug; the `-l` options are then the same as the others. No `--` (stdin).
  No `-e` option of ColorText (it was for sed). Inline functions (`$(Header ...)`, `$(LogParamsHelp)`) return strings.
  Journal options for the logger command are not ported (the identifier is set when the journal opens).
- Bash bugs fixed in the port (each has a test): LogError/LogVerbose lost the color if the first argument had an `l`; quiet mode
  also hid stderr output; LogColor added a space; LogHeaderError wrote `--`; LogTableLiteral width, right-aligned column 2, and a
  text comparison of row counts; CreateFontCode corrected only the first value out of range; LogParamsHelp -vv=0 failed;
  Log with a color and an empty message did not end the color; LogUnderline and LogTableLiteral ignored quiet mode;
  ColorText's invalid-color branch and GetColorCode's error check were dead code (`[ $? ]` is always true).
- Expected Bash output for PrintColorHelp and ShowAllFontStyles is in `dotnet/Lib.Tests/Log/Expected/`.
- 2026-12-22 (the owner): Bash `FormatTable` (LogTable) no longer uses `column -t`. It word-wraps the last cell of each row
  to the terminal width (continuation lines indented to that cell, plus a hanging indent past leading spaces and a list
  marker: `- `, `* `, `+ `, `1. `, `1) `), color codes do not count toward widths, and blank lines (also lines of only
  spaces and tabs) are kept as empty lines (drbashctl.sh no longer needs its `\b` rows; help.sh PrintHelp no longer
  passes a trailing empty row). Ported to C# (`Logger.FormatTable(text, width)`; the width is `Columns`, 0 for 80 as
  tput cols gives without a terminal). The help files in `Expected/` were updated with the difference between Bash
  captures with the old and the new logging.sh (COLUMNS=80), so the port differences in them stay.

### sudo without -E (2026-12-26)
- Never use `sudo -E`: sudo-rs (the sudo of Ubuntu 26.04, also in CI) does not have it. `Run` (lib/run.sh, `_Run_RootEnv`), `Runner.cs`
  (`RootEnvironment`) and `sudoenv` (env/admin.env.sh) run `sudo env NAME=VALUE... command` with the same list of variables: DRB_*, MEDIAUSER,
  MEDIAGROUP, HOME, XDG_DATA_HOME, XDG_CONFIG_HOME, language, COLOR and the logging mode. Keep the three lists the same. The logged command
  leaves the variables out.

### Bash plumbing that is not ported (the owner decided 2026-12-06)
- `lib/arrays.sh`, `lib/string.sh`, `lib/datatypes.sh` and the `=` loader of `lib/cli.sh` are not ported: .NET has them.
  Ported code uses .NET directly where Bash used them. The argument parsing of `cli.sh` is ported (`dotnet/Lib/Cli.cs`).

### cli.sh, general.sh, run.sh, files.sh and help.sh port (`dotnet/Lib/`)
- `Cli.cs`, `General.cs`, `Files.cs`, `Help.cs`, `Runner.cs` (run.sh: a C# class cannot have a member `Run.Run`).
- Not ported (Bash only): `IsSourced`, `RunMain`, `unset CDPATH`. Run finds and runs files only (no shell functions,
  aliases or builtins). `Run "$@"` = `Run`, `$(Run ...)` = `RunRead`, the stdin form = `RunLine` (bash -c).
  `Require` throws `RequireException` (Bash: exit); the program must exit with its ExitCode.
- Bash bugs fixed: GetParamName took the text after the last `-` (`-d=/a-b` gave `b`); GetParamValue took the text after
  the last `=`; Require used the package name as a grep pattern; quiet mode emptied `$(Run ...)` output; help.sh did not end
  the Usage line, did not write HelpUsage, and wrote sample text for HelpParams. The logging port's FormatTable kept rows of
  only spaces and tabs (column -t removes them).
- Not fixed yet (findvideo, step 3): `IsInteractive` checks PS1, which a script never sees (not exported), so it is always
  false. findvideo.sh calls it the wrong way round (`if IsInteractive; then interactive=0`), so the two bugs cancel out and
  interactive mode never turns off, even when the output is piped. The port keeps IsInteractive as it is.

### config.sh and media-config.sh port (`dotnet/Lib/Config.cs`, `media.net/Lib/MediaConfig.cs`)
- `Config` holds the shell variables: the environment first, then each sourced file (a file wins, as in Bash). `ConfigGet`
  gives the default for an unset or empty setting. Modules add their file and defaults with `AddConfigFile` (Bash: the media
  module defines MediaConfigFile). global.conf missing: `ConfigException` (Bash: exit 1); the program must exit 1.
- Support files with no .sh of their own: `ShellSyntax.cs` (reads Bash assignments and associative arrays, quotes values;
  Bash `source`/`eval` do this natively) and `ExtendedRegex.cs` (POSIX ERE → .NET: [[:classes:]], `\` in brackets, `\<\>`).
  A config line that is not an assignment is logged and skipped (Bash would run it). The real tag files parse identically.
- Bash bugs fixed: media defaults were the literal text `~/Videos` (never expanded); data file paths used `${DRB_DATA:-.}`
  (the current directory) instead of the DRB_DATA default; IsMediaFile did not lower-case the list entries; ConfigSet appended
  to the last line of a file without a final line break; GetDrBashModules used `$DRB_SRC` without its default.
- 2026-12-23 (the owner): the six media `.shdata` files are Bash scripts that assign one variable: lists `abbr`,
  `filler`, `patterns`, `delete` (`name=(` one single-quoted entry per line `)`), dictionaries `tagfixes`, `autotags`
  (`declare -A name=(...)`). Old format = no line `^\s*(declare -A )?NAME=\(`. Bash (`ReadDataList`/`ReadDataDict` in
  media-config.sh) converts an old file on first read (original kept as `FILE.old`, never overwritten; one line on
  stderr) and reads it in a child bash (`declare -p`). drbashctl writes the new format; so does the installer
  (`WriteMediaList`). C# (`ShellSyntax.HasArrayAssignment`, `ParseArrayAssignment`, `ParseAssociativeArrayAssignment`)
  reads both formats and never converts. A new-format list that does not parse: `Configuration file is not a valid list: FILE`.
- `[assembly: SupportedOSPlatform("linux")]` for all projects (Directory.Build.props): server-side code is Linux only.
- In the interactive shell of the owner, `grep` is a function that runs ugrep. Scripts use GNU grep (/usr/bin/grep).
  Use /usr/bin/grep when you take expected results from grep.
