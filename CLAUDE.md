# Notes for Claude

## Current task: port media.shd/findvideo.sh to C# (started 2026-12-06)

Moved from a Windows machine to Debian to do this work, because the scripts and the port must be tested on Debian.

### Decisions the owner made
- This is a straight port. Do not change behavior, except where the owner said to.
- Name: the C# program is `findvideo.net`. `findvideo.sh` stays too, for the 0.7 release. The C# one may take over the name `findvideo` in 0.8.
- Layout, by where the Bash source is:
  - `media.shd/*` → `media.net/` (one project per program, like `media.net/VideoDeduper/`).
  - `media.lib/*` → `media.net/lib/` (one project; its .dll holds all the sources in that folder).
  - `lib/*` → `dotnet/lib/` (one project; its .dll holds all the sources in that folder).
  - A dependency in any other place: talk to the owner first.
  - Existing .NET code can be moved to match this layout. `DrMedia.Video` and `DrMedia.Log` are now in `media.net/VideoDeduper/src/`.
- Port the dependencies that findvideo needs into those libraries. If something is already in .NET (for example ffprobe properties in `DrMedia.Video`), use it.
- Programs that findvideo runs (media-fixtitle, trashcan, and so on) stay as they are. Do not port them in this pass unless you must.
- Privileges: keep the current logic. If the user can sudo, file operations use sudo (`runParam=-r`). Do not change to "retry with sudo when it fails".
  The owner is considering a later change: remove all sudo from the code, and the user runs the program with sudo or not. Give an opinion on that when asked.
- The `x` command (show or set the program's state variables, for debugging) is ported too. In C#, it works on the program's state.
- Tests: write many. xUnit, as VideoDeduper does. Add them to CI (`.github/workflows/tests.yml`, `test-dotnet` job).
- C# rules: `media.net/VideoDeduper/Directory.Build.props`: net10.0, C# 8.0 only, nullable enabled, warnings are errors, XML doc comments.

### Line editor
Bash uses `read -e` (readline) with `set -o vi`, a private history (up/down), and pre-filled text (rename with `e`).
.NET `Console.ReadLine` has none of this. Decision: use an existing NuGet package; do not write an editor.
- Required: up/down command history, and pre-filled text that the user can edit.
- Not required: vi mode and other readline features.
- If more than one package meets the requirements, choose the one that also supports Qt. The owner hinted that Qt is coming.

### findvideo.sh bugs
- Fixed on 2026-12-06 (help and option names only):
  1. Option names are now `-r`/`-R` (was `-s`/`-S`), as the help says.
  6. Prompt help: removed the `c` command examples, the `a del` example, and the VALUE/EXPR/MODULE parameter types. The code is correct, not the help.
  7. Help now explains `^` and `$`. `$` is supported: FormatRegex makes a trailing `$` match before ` [tags]`.
- Not fixed, by decision:
  2. `n` (normalize) calls `GetVirtualOutput`, which does not exist, and does not run media-fixtags. It is not implemented yet. Port it as not implemented and come back later.
  4. The search regex can match directory names, not only file names (`.*` can match `/`). Keep this behavior.
- Fixed on 2026-12-06 in `lib/input.sh` `EditFilename` (not tested):
  3. `mv` used `$filename`, which was the caller's variable, not its own. It worked only because of Bash dynamic scope; it now uses `$_filename`.
     `-e` (edit the extension) set `_extEdit` but read `extEdit`, so it had no effect; it now uses `_extension`. findvideo does not use `-e`.
     Also fixed: `media.shd/media-merge.sh` passed the text "file1" to `EditFilename -r` instead of `"$file1"`.
- To check again on Debian (the owner says that this works and has never seen this result):
  5. Drive mappings. In Git Bash on Windows, `GetWinPath` (media.lib/playlist.sh) gave:
     `/share/videos/=Z` → `Z:sub\a.mp4`; `=https://myserver/videos/` → `https:\\myserver\videos\:sub\a.mp4`;
     UNC → the backslashes were removed. Possibly the mapping must be entered in a different form than in this test. Run it again on Debian
     with the forms that the owner uses, and record the results as port tests. `GetURL` (the `u` action) uses only
     the first character of the mapping value (`${driveMap[1]::1}:`).

### Plan
1. Move code to the layout above. Make `dotnet/lib` and `media.net/lib` projects, and put the shared .NET libraries in place.
2. Port the dependencies: config (`lib/config.sh`, `media.lib/media-config.sh`), logging and colors, `media.lib/media-props.sh`
   (FormatFilename, resolution names, properties display), `media.lib/playlist.sh`, input (EditorLine, history, EditFilename).
3. `media.net/FindVideo` program (`findvideo.net`): options, search/filter, result list, prompt loop, all actions.
4. Tests for each library and the program. Use `findvideo.sh` results on Debian as the expected results.
5. build.sh / install.sh: publish it and link it as `findvideo.net` (full edition only). Add a README, and update the main README.
