# Media data files as valid Bash

Approved by the owner on 2026-12-23. First of three pieces: (1) this, (2) the C# port of the process-media workflow
(process-media, media-fixtitle, media-fixtags, media-merge, videocomp, videoinfo; not setperms), (3) the tag
vocabulary (JSON, C# only). Pieces 2 and 3 get their own designs.

## Why

The six media data files in `$DRB_DATA` (`media-fixtitle-abbr`, `-filler`, `-patterns`, `-delete`,
`media-fixtags-tagfixes`, `-autotags`, all `.shdata`) are read with Bash tricks (grep, then `readarray` or `eval`).
The files themselves are not valid Bash, so another language can't just source them. With one variable assignment in
each file, any language that can source shell (or parse its assignments, as the C# ShellSyntax does) can read them.
This also lets the C# port (piece 2) read them without porting the tricks.

## Goals

- Each file is a valid Bash script that assigns exactly one variable.
- Every current reader and writer works with the new format: the Bash readers, drbashctl, the installer, the C#
  MediaConfig.
- The owner's existing files convert without manual work.

Non-goals: new settings, new files, renaming or moving files, changing what any setting does.
Anti-goal: a format change that silently loses entries or comments from a user's file.

## Format

Lists (`abbr`, `filler`, `patterns`, `delete`):

```bash
# Set of words or regex patterns that will be removed from media titles.
patterns=(
  '\bxvideos(\.com)?\b'
  '\bhd\s'
)
```

Dictionaries (`tagfixes`, `autotags`):

```bash
# Set of replacement patterns used to normalize media tags.
declare -A tagfixes=(
  # ---------- Typos ----------
  ['\.\.+']='.'
  ['(^|\s)(meth)(\s|$)']='\1meth.drugs\3'
)
```

| File | Variable | Type |
|------|----------|------|
| media-fixtitle-abbr.shdata | abbr | list |
| media-fixtitle-filler.shdata | filler | list |
| media-fixtitle-patterns.shdata | patterns | list |
| media-fixtitle-delete.shdata | delete | list |
| media-fixtags-tagfixes.shdata | tagfixes | dictionary |
| media-fixtags-autotags.shdata | autotags | dictionary |

- One entry per line inside the parentheses; `#` comments stay, at the top and between entries.
- Every list value is single-quoted (`'` inside a value is written `'\''`). Dictionary entries keep the form they
  have today, which is already Bash.
- Dictionaries need `declare -A`: without it, `name=([key]=value)` makes a numbered array (Bash evaluates the key as
  arithmetic).

## Approaches considered

- **Everything on one line** (`patterns=(a b c)`), as the owner first described: valid, but comments between entries
  are lost and one long line is hard to edit or diff. Rejected (the owner agreed): one entry per line.
- **Plain `tagfixes=(...)`** for dictionaries, as the owner first described: makes a numbered array. Rejected:
  `declare -A`.
- **Conversion only by the installer**: a developer setup (install-dev.sh) or someone who doesn't rerun the installer
  keeps old files that no longer load. Chosen instead: the readers convert old files on first use (below).

## Behavior

- **Bash readers** (`ConfigFile_ABBR`, `_FILLER`, `_PATTERNS`, `_DELETE`, `_TAGFIXES`, `_AUTOTAGS` in
  media.lib/media-config.sh): keep their interface (a nameref to fill). They source the file inside the function, so
  the variable is local, and copy it to the caller. Everything else stays: the error messages for a missing or
  unreadable file, dropping a delete pattern that matches every file, creating a default tagfixes or autotags file
  when there is none (now in the new format).
- **Old-format detection and conversion**: a file is old when it has no line that starts an assignment of its
  variable (`name=(` or `declare -A name=(`). The reader converts it in place: comments keep their position, list
  entries are quoted, the dictionary body is wrapped. The original is kept as `NAME.shdata.old` (never overwritten if
  it already exists), and one line is logged: the file was converted and where the original is.
  An old dictionary file that isn't a valid array body (the eval fails today too) is not converted; the reader
  reports it as today.
- **drbashctl** (system.shd/drbashctl.sh, adding a word to a list): reads the entries with the Bash reader, adds and
  sorts, writes the file in the new format with the leading comment lines kept on top, and shows the result as today.
  Opening a file in the editor is unchanged.
- **Installer** (install.sh `InstallMediaConfig`): writes new files in the new format, with the same default entries.
- **C#** (media.net/Lib/MediaConfig.cs, dotnet/Lib/ShellSyntax.cs): reads the new format. ShellSyntax gains numbered
  array assignments (`name=(...)`) and `declare -A name=(...)`. Old files: the C# reader reads them too (it does
  today) and does not convert; conversion is Bash's job until the port replaces the Bash scripts.
- **Callers** (media-fixtitle.sh, media-fixtags.sh) don't change: they use the readers.

## Tests

- test.media.sh: each reader with a new-format file; conversion of each old file (lists with regex, quotes and
  comments; dictionaries), the `.old` backup, no conversion of a new file, a second run doesn't convert again;
  drbashctl adding a word keeps the format and the comments (the existing test, updated).
- C#: ShellSyntax for numbered and `declare -A` arrays; MediaConfig reading both formats.
- By hand: the owner's own files in ~/.DrBash convert and media-fixtitle/media-fixtags `-s` give the same results
  before and after.

## Left to the builder

The quoting helper, the exact log text, the order of steps in the readers.
