# Media Data Files as Valid Bash Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The six media `.shdata` files each become a valid Bash script that assigns one variable, and every reader and writer (Bash readers, drbashctl, installer, C# MediaConfig) uses that format; old files convert on first read.

**Architecture:** media.lib/media-config.sh gets generic `ReadDataList`/`ReadDataDict`/`WriteDataList`/`ConvertDataFile` functions; the six `ConfigFile_*` readers and drbashctl call them. The installer writes the new text. The C# ShellSyntax learns `name=(...)` and `declare -A name=(...)`; MediaConfig reads both formats (no conversion in C#).

**Tech Stack:** Bash 5.2 (Debian), lib/test.sh assertions; C# 8 / .NET 10, xUnit.

**Spec:** docs/superpowers/specs/2026-12-23-data-files-as-bash-design.md

## Global Constraints

- Variable names, fixed: `abbr`, `filler`, `patterns`, `delete` (lists, `name=(...)`); `tagfixes`, `autotags` (dictionaries, `declare -A name=(...)`).
- File names and locations do not change.
- One entry per line inside the parentheses, indented two spaces; list values single-quoted (`'` written `'\''`); dictionary entries keep their current text.
- Old format = the file has no line matching `^[[:space:]]*(declare[[:space:]]+-A[[:space:]]+)?NAME=\(`.
- Conversion keeps the original as `FILE.old`, never overwriting an existing `.old`, and logs one line naming the file and the backup.
- Error texts that exist today stay word for word: `Configuration file not found: FILE`, `Configuration file cannot be read: FILE`, `Tag Fixes file is not a valid associative array: FILE`, `Autotags file is not a valid associative array: FILE`, `Ignoring deletion pattern that would match every file: P`.
- Bash: the Bash feature freeze allows this (format change approved by the owner). lib conventions: dependencies listed as commented `# source` lines.
- C#: Directory.Build.props rules (C# 8 features only, nullable, warnings are errors, XML doc comments on public members).
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Never commit the owner's unrelated working-tree edits.

## Review Focus

1. A list value with a `'` (e.g. `don't`) or a backslash regex (`\bhd\s`) converts and reads back byte-identical. (Task 1 test.)
2. The file can't be written during conversion (read-only file or folder): the reader logs an error and still returns the entries read the old way, so the scripts keep working. (Task 1 test.)
3. A `.old` backup already exists from an earlier conversion: it is kept, and the new conversion still happens. (Task 1 test.)
4. A file in the new format with a syntax error, or a dictionary file whose variable is a plain array (no `declare -A`): reported as invalid, never half-loaded, script doesn't crash. (Task 2 test.)
5. Values with leading spaces or that are empty after comments (a list with only comments): kept exactly / read as an empty list. (Task 1 and Task 4 tests.)

---

### Task 1: Bash lists: read, convert, write

**Files:**
- Modify: `media.lib/media-config.sh` (new functions; `ConfigFile_ABBR`, `_FILLER`, `_PATTERNS`, `_DELETE` use `ReadDataList`)
- Modify: `install.sh` `InstallMediaConfig` (the four list files in the new format)
- Test: `media.lib/test.media.sh`

**Interfaces:**
- Produces (media-config.sh):
  - `QuoteDataValue VALUE` → stdout: VALUE single-quoted (`'` as `'\''`).
  - `IsOldDataFile FILE NAME` → 0 if FILE has no assignment line for NAME (rule in Global Constraints), else 1.
  - `ConvertDataFile FILE NAME list|dict` → 0 when converted or already new; 1 when it failed (logged).
  - `ReadDataList FILE NAME OUTREF` → fills the indexed array named OUTREF; returns 0, 1 (not found), 2 (unreadable), 3 (not a valid list). Logs the Global Constraints texts for 1 and 2.
  - `WriteDataList FILE NAME INREF` → writes FILE: every comment line of the current FILE on top (as drbashctl does today), then `NAME=(`, each entry of INREF quoted on its own line, `)`.
- Consumes: `ReadDataFile` (stays, used for old files).

- [ ] **Step 1: Write the failing tests** in test.media.sh, after the installer tests (new section `# ---------- Data file format ----------`), each with `SetTestName` and `AssertEqual`:
  - "Installer writes the lists as Bash": `source "$DRB_DATA/media-fixtitle-abbr.shdata"; AssertEqual "HD VHS DVD HD-DVD VOD PG PG-13 XXX" "${abbr[*]}"`; same pattern for `filler` (29 entries, first `a`, last `out`), `patterns` (0 entries), `delete` (`~$` and `\.part$`).
  - "ReadDataList converts an old list and keeps comments": write an old file with lines `# head`, `HD`, `don't`, `\bhd\s`, `# mid`, `  VHS`; call `ReadDataList FILE abbr out`; assert `${#out[@]}|${out[1]}|${out[2]}|${out[3]}` is `4|don't|\bhd\s|  VHS`; assert the file's first line is `# head`, it contains a line `abbr=(`, a line `  # mid`... (comments keep position), `FILE.old` equals the original text, and the log output has `converted`.
  - "A converted list reads back the same in a fresh shell": `bash -c "source FILE; printf '%s\n' \"\${abbr[@]}\""` equals the four entries.
  - "ReadDataList doesn't convert a new file again": run twice; the second run leaves `FILE.old` unchanged and logs nothing about conversion.
  - "An existing .old is kept": create `FILE.old` with `keep`; convert; `FILE.old` still `keep`; FILE is new format.
  - "A list that can't be written still reads": old file, `chmod a-w` file and folder; `ReadDataList` returns 0 with the entries and logs an error; restore permissions.
  - "A comments-only list is empty": `# only` → 0 entries, file becomes `# only` / `abbr=(` / `)`.
  - "WriteDataList keeps the comments on top and quotes": entries `b` `a'x`; file is `# head` / `abbr=(` / `  'b'` / `  'a'\''x'` / `)` (no sorting in the writer).
  - Update the existing installer tests (lines 54-66) to the new text.

- [ ] **Step 2: Run** `bash media.lib/test.media.sh 2>&1 | grep -E 'Failed|Passed' | tail -20`. Expected: the new tests FAIL (functions not defined, installer text old).

- [ ] **Step 3: Implement** the five functions in media-config.sh (above the `ConfigFile_*` readers) and switch the four `ConfigFile_*` list readers to `ReadDataList "$FILE_X" x _out` (keep `ConfigFile_DELETE`'s empty-match filter after it). `ReadDataList`: check exists/readable (same messages), `IsOldDataFile` → `ConvertDataFile` (on failure, log and fall back to `ReadDataFile`), then in the function `local -a NAME; source FILE 2>/dev/null` and copy with a nameref; 3 if NAME isn't an indexed array afterwards. Conversion of an old list: lines before the first entry (comments, blank) stay on top; then `NAME=(`; entries as `  'quoted'`; later comment/blank lines kept in place, comments indented two spaces; `)`. Write to a temp file in the same folder, then `cp FILE FILE.old` (only if missing) and `mv` the temp over FILE. Installer: the four list files as `# comment` / `NAME=(` / quoted entries / `)` (`patterns=(` / `)` when empty).

- [ ] **Step 4: Run** the same command. Expected: all tests PASS (`exit` status 0: `bash media.lib/test.media.sh >/dev/null 2>&1; echo $?` prints 0).

- [ ] **Step 5: Commit** `media.lib/media-config.sh install.sh media.lib/test.media.sh` — "media data files: lists are Bash arrays; old files convert on first read".

### Task 2: Bash dictionaries (tagfixes, autotags)

**Files:**
- Modify: `media.lib/media-config.sh` (`ReadDataDict`; `ConfigFile_TAGFIXES`, `ConfigFile_AUTOTAGS` use it; their default files in the new format)
- Modify: `install.sh` (the two dictionary files)
- Test: `media.lib/test.media.sh`

**Interfaces:**
- Consumes: `IsOldDataFile`, `ConvertDataFile FILE NAME dict` (Task 1; this task adds the `dict` branch).
- Produces: `ReadDataDict FILE NAME OUTREF` → fills the associative array OUTREF; returns 0, 1 (not found), 2 (unreadable), 3 (not a valid associative array). The `ConfigFile_*` callers keep logging their own "is not a valid associative array" text on 3.

- [ ] **Step 1: Write the failing tests:**
  - Installer and the readers' defaults: tagfixes file is exactly `# Set of replacement patterns used to normalize media tags.` / `declare -A tagfixes=(` / `  [favorite]='fav'` / `)`; autotags file is `# Set of words or regex patterns that, if found in a media title, add the tag given as the value.` / `declare -A autotags=(` / `)`. Update the existing tests at lines 68-72 and 117-124 (the default the reader creates still equals the installer's).
  - "An old tag fixes file converts and still applies": write `# c` / `(` / `  ['(^|\s)(favorite)(\s|$)']='\1fav\3'` / `)`; run media-fixtags on `Movie [favorite 1080p].mp4`; file renamed to `Movie [fav 1080p].mp4`; tagfixes file's second line is `declare -A tagfixes=(`; `.old` holds the original.
  - "A malformed new-format tag fixes file is reported": `declare -A tagfixes=( [bad` → output contains `not a valid associative array`, files untouched (the existing malformed test, kept passing).
  - "A dictionary file without declare -A is reported": `tagfixes=([a]='b')` → `not a valid associative array`.
  - The existing autotags tests (from line 183) pass with new-format files.

- [ ] **Step 2: Run** `bash media.lib/test.media.sh 2>&1 | grep -E 'Failed' `. Expected: the new tests FAIL.

- [ ] **Step 3: Implement** `ReadDataDict` (like `ReadDataList`, with `source` creating the `declare -A` local; 3 unless NAME is an associative array) and the `dict` branch of `ConvertDataFile`: only when today's check passes (`eval "x=$(grep -Ev '^[[:space:]]*#' FILE)"` into a `local -A x`); replace the first line starting with `(` (after spaces) with `declare -A NAME=(` plus the rest of that line; other lines unchanged. Defaults and installer as in Step 1.

- [ ] **Step 4: Run** the full suite. Expected: exit status 0.

- [ ] **Step 5: Commit** the three files — "media data files: tag fixes and autotags are declare -A arrays".

### Task 3: drbashctl writes the new format

**Files:**
- Modify: `system.shd/drbashctl.sh` (`AccessConfig` sets `listName` next to `configFile`: `abbr`, `filler`, `patterns`, `delete`, `tagfixes`; `DoConfigOperation` type 1 uses `ReadDataList`/`WriteDataList`)
- Test: `media.lib/test.media.sh` (existing test at line 343)

**Interfaces:**
- Consumes: `ReadDataList`, `WriteDataList` (Task 1).

- [ ] **Step 1: Update the failing test** "drbashctl adds a word to a list and keeps the comment on top": after `drbashctl upper 4K`, `source` the file and assert `${abbr[*]}` is `4K DVD HD HD-DVD PG PG-13 VHS VOD XXX` and line 1 is the comment; add "drbashctl converts an old list when it adds a word" (old abbr file → new format, `.old` kept, word added).
- [ ] **Step 2: Run** the suite. Expected: those tests FAIL.
- [ ] **Step 3: Implement:** type 1: `ReadDataList "$configFile" "$listName" list`, add if missing (`ArrayContains` as today), sort (`readarray -t list < <(printf '%s\n' "${list[@]}" | sort)`), `WriteDataList "$configFile" "$listName" list`, then print the file (`cat`) as today's `tee` did.
- [ ] **Step 4: Run** the suite. Expected: exit status 0.
- [ ] **Step 5: Commit** `system.shd/drbashctl.sh media.lib/test.media.sh` — "drbashctl: add list words in the new data file format".

### Task 4: C# ShellSyntax reads array assignments

**Files:**
- Modify: `dotnet/Lib/ShellSyntax.cs`
- Test: `dotnet/Lib.Tests/ShellSyntaxTests.cs`

**Interfaces:**
- Produces:
  - `public static bool HasArrayAssignment(string text, string name)` — the old/new rule of Global Constraints.
  - `public static IReadOnlyList<string>? ParseArrayAssignment(string text, string name, Func<string, string?> lookup, IList<string> errors)` — whole-line comments removed first (as `ParseAssociativeArray`); then exactly `name=(` words `)`; null and an error otherwise.
  - `public static IReadOnlyDictionary<string, string>? ParseAssociativeArrayAssignment(string text, string name, Func<string, string?> lookup, IList<string> errors)` — exactly `declare -A name=(` … `)`; the body parsed as `ParseAssociativeArray` does (extract the body loop into a private method both use).

- [ ] **Step 1: Write the failing tests:**
  - `ParseArrayAssignment_MatchesBash`: text `"# c\nabbr=(\n  'HD'\n  'don'\\''t'\n  '\\bhd\\s'\n  # mid\n  '  VHS'\n)\n"` → `{ "HD", "don't", "\\bhd\\s", "  VHS" }` (the values Bash gives for the same file; check with `bash -c 'source F; printf "%s\n" "${abbr[@]}"'` when writing the test).
  - `ParseArrayAssignment_Empty`: `"patterns=(\n)\n"` → empty list.
  - `ParseArrayAssignment_WrongName_IsAnError`: `"other=('a')"` with name `abbr` → null, one error.
  - `ParseAssociativeArrayAssignment_MatchesBash`: `"# c\ndeclare -A tagfixes=(\n  [favorite]='fav'\n  ['\\.\\.+']='.'\n)\n"` → `favorite=fav`, `\.\.+=.`.
  - `ParseAssociativeArrayAssignment_WithoutDeclare_IsAnError`: `"tagfixes=([a]='b')"` → null.
  - `HasArrayAssignment_TellsOldFromNew`: true for `"x\nabbr=("`, `"  declare -A tagfixes=("`; false for `"HD\nVHS"`, `"(\n[a]='b'\n)"`, `"# abbr=("`.
- [ ] **Step 2: Run** `cd dotnet/Lib.Tests && dotnet test --filter ShellSyntaxTests`. Expected: build FAILS (methods missing).
- [ ] **Step 3: Implement** the three methods with XML docs (`Bash: source FILE`).
- [ ] **Step 4: Run** `cd dotnet/Lib.Tests && dotnet test`. Expected: `Passed!`, 0 failed.
- [ ] **Step 5: Commit** — "ShellSyntax: read name=(...) and declare -A name=(...) assignments".

### Task 5: C# MediaConfig reads both formats

**Files:**
- Modify: `media.net/Lib/MediaConfig.cs` (`ReadConfigFile(path, name)`, `ReadArrayFile(path, name, title, defaultText)`; the two default texts as in Task 2)
- Test: `media.net/Lib.Tests/MediaConfigTests.cs`

**Interfaces:**
- Consumes: `ShellSyntax.HasArrayAssignment`, `ParseArrayAssignment`, `ParseAssociativeArrayAssignment` (Task 4).
- Public API unchanged (`ConfigFileAbbr()` … `ConfigFileAutoTags()`).

- [ ] **Step 1: Write the failing tests:** `ConfigFileAbbr_ReadsTheNewFormat` (the Task 4 list text → same four values); `ConfigFileAbbr_ReadsTheOldFormat` (existing behavior, kept); `ConfigFileTagFixes_ReadsTheNewFormat`; `ConfigFileTagFixes_MissingFile_MakesTheDefault` now expects the new default text exactly; `ConfigFileAbbr_InvalidNewFormat_LogsAndReturnsNull` (`abbr=( 'x'` → null, error logged with the file name); `ConfigFileDelete_NewFormat_DropsEmptyMatch` (`delete=( '' '~$' )` → `{ "~$" }` and the log line).
- [ ] **Step 2: Run** `cd media.net && dotnet test Lib.Tests --filter MediaConfigTests`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement:** pass the variable name (`abbr` … `autotags`) into the two private readers; new format → the ShellSyntax methods, else today's code. C# never converts files.
- [ ] **Step 4: Run** `cd media.net && dotnet test DrMedia.slnx`. Expected: all `Passed!`.
- [ ] **Step 5: Commit** — "MediaConfig: read the media data files in the Bash format".

### Task 6: Docs and a check on real files

**Files:**
- Modify: `README.md` (wherever it shows a data file's content or describes the format), `CLAUDE.md` and `AGENTS.md` (a note under "config.sh and media-config.sh port": the format, the variable names, conversion in Bash only; keep the two files identical after line 1)

- [ ] **Step 1:** `grep -n 'shdata\|one entry per line\|associative array' README.md` and update each place to the new format (README voice: keep the owner's jokes).
- [ ] **Step 2: Real files, on a copy:** `cp -r ~/.DrBash /tmp/.../drb-copy`; with `DRB_DATA` pointing at the copy, run `media-fixtitle -s` and `media-fixtags -s` in a scratch folder of tagged sample names (taken from `find /mnt/porn -name '*\[*'` names, empty files) before converting (with the old code: `git stash` not allowed — use a worktree of the commit before Task 1) and after; the two outputs must be identical, and every copied `.shdata` must now be new format with a `.old` next to it. Never touch the real `~/.DrBash`.
- [ ] **Step 3:** run every suite: `bash media.lib/test.media.sh`, `cd lib && for s in test.*.sh; do DRB_LIB=. bash $s; done`, both `dotnet test` commands. Expected: all pass.
- [ ] **Step 4: Commit** the docs — "docs: media data files are Bash".
