#!/bin/bash

# Functional tests for the media scripts (media-fixname and others) and the
#   media data files the installer creates.
# Every test runs the real scripts against throwaway files in a temp directory.
# Run from anywhere: bash media.lib/test.media.sh
# Note: media-fixname Requires libimage-exiftool-perl and will install it if it's missing.

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

export DRB_LIB="$REPO/lib"
export DRB_SRC="$REPO"
export DRB_EDITION=Full

source "$DRB_LIB/test.sh"

# A throwaway config directory, set up the way the installer would
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
export DRB_DATA="$TMP/data"
mkdir -p "$DRB_DATA"
touch "$DRB_DATA/global.conf" "$DRB_DATA/media-scripts.conf"

# Never the real media library: the shell that runs the tests can have its folders in these variables
unset "${!DRB_MEDIA_@}"
export DRB_MEDIA_LIB="$REPO/media.lib" DRB_MEDIA_NET="$REPO/media.net" DRB_MEDIA_REPO="$TMP/repo" DRB_BIN="$TMP/bin"
mkdir -p "$DRB_MEDIA_REPO"

# Load the installer's functions without running the installer
eval "$(sed -n '/^WriteMediaList()/,/^}/p;/^InstallMediaConfig()/,/^}/p;/^MoveOldConfig()/,/^}/p;/^WarnOldDataExport()/,/^}/p;/^SetConfigDefault()/,/^}/p;/^SetConfigValue()/,/^}/p;/^GetMediaConfigValue()/,/^)/p;/^AskName()/,/^}/p;/^AskMediaSetup()/,/^}/p;/^SetupMediaOwner()/,/^}/p;/^SambaInstalled()/,/^}/p;/^SetupSamba()/,/^}/p;/^AllowPath()/,/^}/p;/^AddMediaShare()/,/^}/p;/^InstallGlobalConfig()/,/^}/p;/^RemoveRetiredFiles()/,/^}/p;/^RemoveOldStartupFile()/,/^}/p;/^declare -r BASHRC_/p;/^declare -ra BASHRC_LOOP=(/,/^)/p' "$REPO/install.sh")"

TAGFIXES_FILE="$DRB_DATA/media-fixtags-tagfixes.shdata"

# Creates a fresh, empty media directory, makes it current, and touches the files named
NewMediaDir() {
  MEDIA="$(mktemp -d -p "$TMP")"
  cd "$MEDIA" || exit 99
  local f
  for f in "$@"; do touch "$f"; done
}

# Runs a media script in the current directory. Output in $OUT, return code in $RC.
RunMedia() {
  local script="$1"; shift
  OUT="$(bash "$REPO/media.shd/$script.sh" "$@" </dev/null 2>&1)"
  RC=$?
}

# Applies the title rules of media-fixname to one file name; the tags stay as they are
NormalizeTitle() {
  bash -c 'source "$1"; ReadConfig; SplitMediaName "$2" title tags ext && JoinName "$(NormalizeTitle "$title")" "$tags" "$ext"' \
    _ "$REPO/media.shd/media-fixname.sh" "$1" 2>/dev/null
}

# ---------- Installer: moving ~/.DrBash to ~/.config/DrBash ----------

# Runs MoveOldConfig with a throwaway home folder ($1). Output in $OUT, return code in $RC.
RunMoveOldConfig() {
  OUT="$(HOME="$1"; DRB_DATA="$1/.config/DrBash"; MoveOldConfig 2>&1)"
  RC=$?
}

SetTestName "Installer moves ~/.DrBash to ~/.config/DrBash, and creates ~/.config"
home="$(mktemp -d -p "$TMP")"; mkdir "$home/.DrBash"; echo "mine" > "$home/.DrBash/global.conf"
RunMoveOldConfig "$home"
AssertEqual "0|mine|gone" "$RC|$(cat "$home/.config/DrBash/global.conf")|$([[ -e "$home/.DrBash" ]] || echo gone)"

SetTestName "Installer leaves both folders alone if ~/.config/DrBash is already there, and says so"
mkdir "$home/.DrBash"; echo "old" > "$home/.DrBash/global.conf"
RunMoveOldConfig "$home"
AssertEqual "0|mine|old|1" "$RC|$(cat "$home/.config/DrBash/global.conf")|$(cat "$home/.DrBash/global.conf")|$(grep -c 'not used' <<< "$OUT")"

SetTestName "Installer without an old ~/.DrBash only creates ~/.config"
home="$(mktemp -d -p "$TMP")"
RunMoveOldConfig "$home"
AssertEqual "0||.config" "$RC|$OUT|$(ls -A "$home")"

SetTestName "Installer warns about a ~/.bashrc that sets DRB_DATA to ~/.DrBash, but not about a comment or the new folder"
echo 'export DRB_DATA="$HOME/.DrBash"  # ***' > "$home/.bashrc"
old="$(HOME="$home"; WarnOldDataExport | grep -c 'DRB_DATA')"
printf '%s\n' '#export DRB_DATA="$HOME/.DrBash"' 'export DRB_DATA="$HOME/.config/DrBash"' > "$home/.bashrc"
AssertEqual "1|" "$old|$(HOME="$home"; WarnOldDataExport)"

# ---------- Installer: the environment variables are in the .conf files ----------

# Runs the installer's config functions with a throwaway home folder ($1) and edition ($2)
RunInstallConfig() {
  ( HOME="$1"; DRB_DATA="$1/.config/DrBash"; edition="$2"; DRB_MEDIA_REPO="/my/films"
    mkdir -p "$DRB_DATA"
    InstallGlobalConfig
    [[ "$2" == Full ]] && InstallMediaConfig ) 2>&1
}
# Starts a shell with the lines for ~/.bashrc and prints the variables ($2...) it exports
ShellVars() {
  local home="$1"; shift
  printf '%s\n' "${BASHRC_LOOP[@]}" > "$home/.bashrc"
  env -i HOME="$home" PATH="$PATH" bash -c 'source ~/.bashrc; printenv "$@"' _ "$@" | paste -sd'|'
}
declare -a allVars=(DRB_EDITION DRB_DATA DRB_BIN DRB_SRC DRB_SRC_NET DRB_LIB DRB_ENV)

SetTestName "A new shell gets every variable from global.conf and media-scripts.conf"
home="$(mktemp -d -p "$TMP")"; RunInstallConfig "$home" Full
full="Full|$home/.config/DrBash|/usr/local/bin|/usr/local/DrBash|/usr/local/DrBash/dotnet|/usr/local/DrBash/lib|/usr/local/DrBash/env"
AssertEqual "$full|/usr/local/DrBash/media.lib|/usr/local/DrBash/media.net|/my/films|/my/films/Staging" \
  "$(ShellVars "$home" "${allVars[@]}" DRB_MEDIA_LIB DRB_MEDIA_NET DRB_MEDIA_REPO DRB_MEDIA_STAGING)"

SetTestName "Installing again changes nothing in the .conf files"
before="$(cat "$home/.config/DrBash/"*.conf)"; RunInstallConfig "$home" Full
AssertEqual "$before" "$(cat "$home/.config/DrBash/"*.conf)"

SetTestName "Installing without the media module changes only the edition"
RunInstallConfig "$home" Lite
AssertEqual "${before/DRB_EDITION=\"Full\"/DRB_EDITION=\"Lite\"}" "$(cat "$home/.config/DrBash/"*.conf)"

SetTestName "An older installation's .conf files get the missing variables, and keep the user's settings"
home="$(mktemp -d -p "$TMP")"; mkdir -p "$home/.config/DrBash"
printf '# mine\nDRB_LOG_COLOR=no' > "$home/.config/DrBash/global.conf"      # No final line break
printf 'DRB_MEDIA_REPO=/old/films\n' > "$home/.config/DrBash/media-scripts.conf"
RunInstallConfig "$home" Full
AssertEqual "Full|/usr/local/DrBash/lib|/usr/local/DrBash/media.lib|1|1|0" "$(ShellVars "$home" DRB_EDITION DRB_LIB DRB_MEDIA_LIB)|$(grep -cx 'DRB_LOG_COLOR=no' "$home/.config/DrBash/global.conf")|$(grep -cx 'DRB_MEDIA_REPO=/old/films' "$home/.config/DrBash/media-scripts.conf")|$(grep -c '/my/films' "$home/.config/DrBash/media-scripts.conf")"

SetTestName "The installer deletes its old ~/.bashrc.d/drbash.sh, but not somebody else's"
mkdir "$home/.bashrc.d"; echo "$BASHRC_FILE_HEADER" > "$home/.bashrc.d/drbash.sh"
RemoveOldStartupFile "$home/.bashrc.d" >/dev/null
r1="$([[ -e "$home/.bashrc.d" ]] || echo gone)"
mkdir "$home/.bashrc.d"; echo "# mine" > "$home/.bashrc.d/drbash.sh"
RemoveOldStartupFile "$home/.bashrc.d" >/dev/null
AssertEqual "gone|# mine" "$r1|$(cat "$home/.bashrc.d/drbash.sh")"

SetTestName "The installer removes the retired scripts and their links, and nothing else"
old="$(mktemp -d -p "$TMP")"; mkdir -p "$old/src/media.shd" "$old/bin" "$old/man/man1"
touch "$old/src/media.shd/"{media-fixtitle.sh,media-fixtags.sh,mine.sh} "$old/man/man1/"{media-fixtitle,paste}.1.gz
ln -s "$old/src/media.shd/media-fixtitle.sh" "$old/bin/media-fixtitle"; ln -s "$old/src/media.shd/mine.sh" "$old/bin/mine"
ln -s /elsewhere/media-fixtags "$old/bin/media-fixtags"
( sudo() { "$@"; }; DRB_SRC="$old/src" DRB_BIN="$old/bin" MAN_DIR="$old/man" RemoveRetiredFiles )
AssertEqual "media-fixtags mine|mine.sh|paste.1.gz" "$(ls "$old/bin" | paste -sd' ')|$(ls "$old/src/media.shd")|$(ls "$old/man/man1")"

# ---------- Installer: the owner of the media files, and the Samba share ----------

# Runs $2... with the settings in the throwaway home folder $1. Nothing touches the system: the fake sudo, getent and
# testparm only write what they were asked to do to $1/calls. Only the user "old" and the group "oldgroup" exist.
RunSamba() {
  ( HOME="$1"; DRB_DATA="$1/.config/DrBash"; auto=''; shift
    sudo() { echo "$*" >> "$HOME/calls"; case "$1" in cp | tee) "$@" ;; esac; }
    getent() { [[ "$2" == old || "$2" == oldgroup ]] || grep -qsE "^(useradd|groupadd) .*$2\$" "$HOME/calls"; }
    testparm() { [[ ! -e "$HOME/badconf" ]]; }
    hostname() { echo "mediabox"; }
    "$@" ) 2>&1
}
Setting() { ( source "$home/.config/DrBash/media-scripts.conf"; printf '%s' "${!1}" ); }

SetTestName "The installer saves where the videos are played; Enter keeps it, and a workstation gets no Samba"
home="$(mktemp -d -p "$TMP")"; RunInstallConfig "$home" Full
r1="$(Setting DRB_MEDIA_SETUP)"
RunSamba "$home" AskMediaSetup <<< "x2" >/dev/null; r2="$(Setting DRB_MEDIA_SETUP)"
RunSamba "$home" AskMediaSetup <<< "" >/dev/null; r3="$(Setting DRB_MEDIA_SETUP)"
NoSamba() { SambaInstalled() { false; }; SetupSamba; }
RunSamba "$home" NoSamba <<< "y" >/dev/null; r4="$(cat "$home/calls" 2>/dev/null)"
RunSamba "$home" AskMediaSetup <<< "3" >/dev/null; r4+="$(Setting DRB_MEDIA_SETUP)"
RunSamba "$home" AskMediaSetup <<< "" >/dev/null; r4+=" $(Setting DRB_MEDIA_SETUP)"
RunSamba "$home" AskMediaSetup <<< "1" >/dev/null
AssertEqual "server|workstation|workstation|both both|server|1" "$r1|$r2|$r3|$r4|$(Setting DRB_MEDIA_SETUP)|$(grep -c 'DRB_MEDIA_SETUP=' "$home/.config/DrBash/media-scripts.conf")"

SetTestName "The installer creates the owner and group that don't exist, and saves them"
home="$(mktemp -d -p "$TMP")"; RunInstallConfig "$home" Full
RunSamba "$home" SetupMediaOwner <<< $'Bad Name\nsmbadmin\nsmbusers' >/dev/null
AssertEqual "smbadmin|smbusers|groupadd useradd|1" "$(Setting DRB_MEDIA_USER)|$(Setting DRB_MEDIA_GROUP)|$(cut -d' ' -f1 "$home/calls" | paste -sd' ')|$(grep -c 'DRB_MEDIA_USER=' "$home/.config/DrBash/media-scripts.conf")"

SetTestName "The installer doesn't create an owner and group that exist; Enter keeps the saved ones"
: > "$home/calls"
RunSamba "$home" SetupMediaOwner <<< $'old\noldgroup' >/dev/null
RunSamba "$home" SetupMediaOwner <<< $'\n' >/dev/null
AssertEqual "old|oldgroup|" "$(Setting DRB_MEDIA_USER)|$(Setting DRB_MEDIA_GROUP)|$(cat "$home/calls")"

SetTestName "The installer leaves an installed Samba alone"
WithSamba() { SambaInstalled() { true; }; SetupSamba; }
RunSamba "$home" WithSamba <<< "y" >/dev/null
AssertEqual "" "$(cat "$home/calls")"

SetTestName "The media share is read-only, and its comment and DRB_MEDIA_MAP have the UNC path"
mkdir "$home/My Videos"; echo "[global]" > "$home/smb.conf"
SetConfigValue "$home/.config/DrBash/media-scripts.conf" DRB_MEDIA_REPO "$home/My Videos"
RunSamba "$home" AddMediaShare "$home/smb.conf" >/dev/null
AssertEqual "[global]|   map to guest = never|# DriveLetter: \\\\MEDIABOX\\My Videos|[My Videos]|   path = $home/My Videos|   valid users = old @oldgroup|   read only = yes|$home/My Videos/=\\\\MEDIABOX\\My Videos" \
  "$(grep -E '^(\[|# Drive|  )' "$home/smb.conf" | paste -sd'|')|$(Setting DRB_MEDIA_MAP)"

SetTestName "playlist.sh reads the UNC path from the comment"
AssertEqual "\\\\MEDIABOX\\My Videos\\sub\\a.mp4" "$(source "$REPO/media.lib/playlist.sh"
  eval "$(declare -f _GetShareMap | sed "s|/etc/samba/smb.conf|$home/smb.conf|")"
  declare -A map; _GetShareMap map >/dev/null; GetWinPath map "$home/My Videos/sub/a.mp4")"

SetTestName "No second share with the same name, none without an owner, and none that Samba rejects"
before="$(cat "$home/smb.conf")"
RunSamba "$home" AddMediaShare "$home/smb.conf" >/dev/null; r1=$?
echo "[global]" > "$home/smb2.conf"; touch "$home/badconf"
RunSamba "$home" AddMediaShare "$home/smb2.conf" >/dev/null; r2=$?
rm "$home/badconf"; SetConfigValue "$home/.config/DrBash/media-scripts.conf" DRB_MEDIA_USER ""
: > "$home/calls"
RunSamba "$home" AddMediaShare "$home/smb2.conf" >/dev/null; r3=$?
AssertEqual "1 1 1|$before|[global]|" "$r1 $r2 $r3|$(cat "$home/smb.conf")|$(cat "$home/smb2.conf")|$(cat "$home/calls")"

# ---------- Installer: media data files ----------

InstallMediaConfig

SetTestName "Installer writes the filler word list as Bash: a comment, then filler=(...)"
source "$DRB_DATA/media-fixtitle-filler.shdata"
AssertEqual "# Set of words that should appear in lowercase in media titles.|28|a|out" "$(head -n1 "$DRB_DATA/media-fixtitle-filler.shdata")|${#filler[@]}|${filler[0]}|${filler[-1]}"

SetTestName "Installer writes the abbreviation list as Bash: a comment, then abbr=(...)"
source "$DRB_DATA/media-fixtitle-abbr.shdata"
AssertEqual "# Set of abbreviations or other words that should appear in all caps in media titles.|HD VHS DVD HD-DVD VOD PG PG-13 XXX" "$(head -n1 "$DRB_DATA/media-fixtitle-abbr.shdata")|${abbr[*]}"

SetTestName "Installer writes the removal patterns file: a comment and an empty patterns=()"
AssertEqual $'# Set of words or regex patterns that will be removed from media titles.\npatterns=(\n)' "$(cat "$DRB_DATA/media-fixtitle-patterns.shdata")"

SetTestName "Installer writes the deletion patterns file: backup files (~), partial downloads (.part)"
source "$DRB_DATA/media-fixtitle-delete.shdata"
AssertEqual "# Set of words or regex patterns that if matched in a media file's title will cause it to be deleted. This is usually only used for backup and temporary files.|2|~\$|\\.part\$" "$(head -n1 "$DRB_DATA/media-fixtitle-delete.shdata")|${#delete[@]}|${delete[0]}|${delete[1]}"

SetTestName "Installer writes the tag fixes example as Bash: a comment and declare -A tagfixes=(...)"
AssertEqual $'# Set of replacement patterns used to normalize media tags.\ndeclare -A tagfixes=(\n  [favorite]=\'fav\'\n)' "$(cat "$TAGFIXES_FILE")"

SetTestName "Installer writes the autotags file as Bash: a comment and an empty declare -A autotags=()"
AssertEqual $'# Set of words or regex patterns that, if found in a media title, add the tag given as the value.\ndeclare -A autotags=(\n)' "$(cat "$DRB_DATA/media-fixtags-autotags.shdata")"

SetTestName "Installer doesn't overwrite existing data files"
echo "mine" > "$DRB_DATA/media-fixtitle-abbr.shdata"
InstallMediaConfig
AssertEqual "mine" "$(cat "$DRB_DATA/media-fixtitle-abbr.shdata")"
rm "$DRB_DATA/media-fixtitle-abbr.shdata"
InstallMediaConfig

# The tests set the repository themselves (a .conf file wins over the environment)
sed -i '/DRB_MEDIA_REPO=/d' "$DRB_DATA/media-scripts.conf"

# ---------- Data file format ----------

# Runs Bash code with the Dr. Bash libraries loaded (media-config.sh among them). Output in $OUT, return code in $RC.
DataShell() {
  OUT="$(bash -c 'source "$DRB_LIB/drbash.sh"; '"$1" 2>&1)"
  RC=$?
}

DATA="$TMP/datafiles"
mkdir -p "$DATA"
OLDLIST="$DATA/old.shdata"
WriteOldList() {
  /bin/rm -f "$OLDLIST" "$OLDLIST.old"
  printf '%s\n' '# head' 'HD' "don't" '\bhd\s' '# mid' '  VHS' > "$OLDLIST"
}

SetTestName "ReadDataList converts an old list and reads the entries"
WriteOldList
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; rc=$?; printf "%s|" "$rc" "${#out[@]}" "${out[1]}" "${out[2]}" "${out[3]}"'
AssertSubstring "0|4|don't|\bhd\s|  VHS|" "$OUT"

SetTestName "ReadDataList logs the conversion"
AssertSubstring "converted" "$OUT"

SetTestName "A converted list keeps its comments where they were"
AssertEqual "# head|abbr=(|  'HD'|  'don'\''t'|  '\bhd\s'|  # mid|  '  VHS'|)" "$(paste -sd'|' "$OLDLIST")"

SetTestName "A converted list keeps the original as FILE.old"
AssertEqual $'# head\nHD\ndon\'t\n\\bhd\\s\n# mid\n  VHS' "$(cat "$OLDLIST.old")"

SetTestName "A converted list reads back the same in a fresh shell"
AssertEqual $'HD\ndon\'t\n\\bhd\\s\n  VHS' "$(bash -c 'source "$1"; printf "%s\n" "${abbr[@]}"' _ "$OLDLIST")"

SetTestName "ReadDataList doesn't convert a new file again"
echo "first" > "$OLDLIST.old"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; echo "${#out[@]}"'
AssertEqual "4|first|0" "$(tail -n1 <<< "$OUT")|$(cat "$OLDLIST.old")|$(grep -c converted <<< "$OUT")"

SetTestName "An existing .old is kept, and the conversion still happens"
WriteOldList
echo "keep" > "$OLDLIST.old"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out'
AssertEqual "keep|abbr=(" "$(cat "$OLDLIST.old")|$(sed -n 2p "$OLDLIST")"

SetTestName "A list that can't be written still reads, and the error is logged"
WriteOldList
chmod a-w "$OLDLIST" "$DATA"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; rc=$?; printf "%s|" "$rc" "${#out[@]}" "${out[3]}"'
chmod u+w "$OLDLIST" "$DATA"
AssertEqual "0|4|  VHS||1|HD" "$(tail -n1 <<< "$OUT")|$(grep -c 'Cannot convert' <<< "$OUT")|$(sed -n 2p "$OLDLIST")"

SetTestName "A comments-only list is empty, and converts to an empty array"
/bin/rm -f "$OLDLIST" "$OLDLIST.old"
echo "# only" > "$OLDLIST"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; echo "${#out[@]}"'
AssertEqual "0|# only|abbr=(|)" "$(tail -n1 <<< "$OUT")|$(paste -sd'|' "$OLDLIST")"

SetTestName "ReadDataList reports a missing file"
DataShell 'ReadDataList "'"$DATA"'/missing.shdata" abbr out; echo "rc=$?"'
AssertEqual "1|1" "$(grep -c "Configuration file not found: $DATA/missing.shdata" <<< "$OUT")|$(grep -c 'rc=1' <<< "$OUT")"

SetTestName "ReadDataList reports a new-format file with a syntax error and returns 3"
printf '%s\n' "abbr=(" "  'x'" > "$OLDLIST"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; echo "rc=$?"'
AssertSubstring "rc=3" "$OUT"

SetTestName "ReadDataList logs the invalid list"
AssertSubstring "Configuration file is not a valid list: $OLDLIST" "$OUT"

SetTestName "WriteDataList keeps the comments on top and quotes the entries"
printf '%s\n' '# head' 'old' > "$OLDLIST"
DataShell 'list=(b "a'\''x"); WriteDataList "'"$OLDLIST"'" abbr list'
AssertEqual "# head|abbr=(|  'b'|  'a'\''x'|)" "$(paste -sd'|' "$OLDLIST")"

SetTestName "An old tag fixes file converts and still applies"
cp "$TAGFIXES_FILE" "$TMP/tagfixes.new"
printf '%s\n' '# c' '(' "  ['(^|\s)(favorite)(\s|\$)']='\1fav\3'" ')' > "$TAGFIXES_FILE"
cp "$TAGFIXES_FILE" "$TMP/tagfixes.oldformat"
NewMediaDir "Movie [favorite 1080p].mp4"
RunMedia media-fixname -y "Movie [favorite 1080p].mp4"
AssertEqual "0 Movie [fav 1080p].mp4|declare -A tagfixes=(|same" "$RC $(ls)|$(sed -n 2p "$TAGFIXES_FILE")|$(cmp -s "$TAGFIXES_FILE.old" "$TMP/tagfixes.oldformat" && echo same)"

SetTestName "A converted tag fixes file reads back the same in a fresh shell"
AssertEqual '(^|\s)(favorite)(\s|$)=\1fav\3' "$(bash -c 'source "$1"; for k in "${!tagfixes[@]}"; do echo "$k=${tagfixes[$k]}"; done' _ "$TAGFIXES_FILE")"

SetTestName "A dictionary file without declare -A is reported"
echo "tagfixes=([a]='b')" > "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixname -y "Movie [favorite 480p].mp4"
AssertEqual "1|Movie [favorite 480p].mp4" "$(grep -c 'Tag Fixes file is not a valid associative array' <<< "$OUT")|$(ls)"

SetTestName "A new-format dictionary file with a syntax error is reported"
printf '%s\n' "declare -A tagfixes=(" "  [bad" > "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixname -y "Movie [favorite 480p].mp4"
AssertEqual "1|Movie [favorite 480p].mp4" "$(grep -c 'Tag Fixes file is not a valid associative array' <<< "$OUT")|$(ls)"
cp "$TMP/tagfixes.new" "$TAGFIXES_FILE"
/bin/rm -f "$TAGFIXES_FILE.old"

SetTestName "A symlinked data file stays a link, and its target is converted"
WriteOldList
mv "$OLDLIST" "$DATA/target.shdata"
ln -s "$DATA/target.shdata" "$OLDLIST"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; echo "${#out[@]}"'
AssertEqual "4|link|abbr=(" "$(tail -n1 <<< "$OUT")|$([[ -L "$OLDLIST" ]] && echo link)|$(sed -n 2p "$DATA/target.shdata")"
/bin/rm -f "$OLDLIST" "$DATA/target.shdata" "$OLDLIST.old"

SetTestName "A read-only list in a writable folder is not converted, and still reads"
WriteOldList
chmod a-w "$OLDLIST"
DataShell 'ReadDataList "'"$OLDLIST"'" abbr out; echo "${#out[@]}"'
chmod u+w "$OLDLIST"
AssertEqual "4|HD|1" "$(tail -n1 <<< "$OUT")|$(sed -n 2p "$OLDLIST")|$(grep -c 'Cannot convert' <<< "$OUT")"

SetTestName "An old dictionary file with only comments converts to an empty declare -A"
OLDDICT="$DATA/dict.shdata"
echo "# c" > "$OLDDICT"
DataShell 'declare -A d; ReadDataDict "'"$OLDDICT"'" autotags d; echo "rc=$? ${#d[@]}"'
AssertEqual "rc=0 0|# c|declare -A autotags=(|)" "$(tail -n1 <<< "$OUT")|$(paste -sd'|' "$OLDDICT")"

SetTestName "media-fixname help shows the list entries, not the Bash syntax"
RunMedia media-fixname -h
AssertEqual "0|1" "$(grep -c 'abbr=(\|filler=(\|patterns=(\|delete=(' <<< "$OUT")|$(grep -c 'HD VHS DVD' <<< "$OUT")"

# ---------- media-fixname ----------
# Every test file already has a resolution tag, so the resolution never has to be probed.

SetTestName "media-fixname applies a tag fix"
NewMediaDir "Movie [favorite 1080p].mp4"
RunMedia media-fixname -y "Movie [favorite 1080p].mp4"
AssertEqual "0 Movie [fav 1080p].mp4" "$RC $(ls)"

SetTestName "media-fixname doesn't report a successful rename as an error"
AssertSubstring "Files failed: 0" "$OUT"

SetTestName "media-fixname counts the rename"
AssertSubstring "Files renamed: 1" "$OUT"

SetTestName "media-fixname leaves tags without a fix alone"
NewMediaDir "Other [classic 720p].mp4"
RunMedia media-fixname -y "Other [classic 720p].mp4"
AssertEqual "0 Other [classic 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname simulation (-s) doesn't rename"
NewMediaDir "Movie [favorite 1080p].mp4"
RunMedia media-fixname -s -y "Movie [favorite 1080p].mp4"
AssertEqual "Movie [favorite 1080p].mp4" "$(ls)"

SetTestName "media-fixname applies several regex tag fixes from a multi-line file"
cp "$TAGFIXES_FILE" "$TMP/tagfixes.bak"
cat > "$TAGFIXES_FILE" <<'EOF'
( \
  ["compilation"]="comp" \
  ["(adam\.fav|fav\.adam)"]="fav" \
)
EOF
NewMediaDir "Clip [compilation adam.fav 720p].mp4"
RunMedia media-fixname -y "Clip [compilation adam.fav 720p].mp4"
AssertEqual "0 Clip [comp fav 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname creates the default tag fixes file when it's missing, same as the installer's"
rm "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixname -y "Movie [favorite 480p].mp4"
AssertEqual "$(cat "$TMP/tagfixes.bak")" "$(cat "$TAGFIXES_FILE" 2>&1)"

SetTestName "media-fixname applies the default it just created"
AssertEqual "Movie [fav 480p].mp4" "$(ls)"

SetTestName "media-fixname reports a malformed tag fixes file"
echo "([oops]='x'" > "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixname -y "Movie [favorite 480p].mp4"
AssertSubstring "not a valid associative array" "$OUT"

SetTestName "media-fixname leaves files alone when the tag fixes file is malformed"
AssertEqual "Movie [favorite 480p].mp4" "$(ls)"

cat > "$TAGFIXES_FILE" <<'EOF'
(
  ['(^|\s)(scifi|sf)(\s|$)']='\1sci.fi\3'
  ['\sdocumentary\s']=' doc '
  ['(^|\s)(noir)(\s|$)']='\1film.noir\3'
  ['(^|\s)(romcom)(\s|$)']='\1romance comedy\3'
  ['bad(']='x'
)
EOF

SetTestName "media-fixname fixes neighbouring tags in one run, with either whole-tag style"
NewMediaDir "Clip [scifi documentary noir 720p].mp4"
RunMedia media-fixname -y "Clip [scifi documentary noir 720p].mp4"
AssertEqual "0 Clip [sci.fi doc film.noir 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname removes duplicate tags, keeping the first, including ones a fix splits off"
NewMediaDir "Clip [classic comedy classic romcom 720p].mp4"
RunMedia media-fixname -y "Clip [classic comedy classic romcom 720p].mp4"
AssertEqual "0 Clip [classic comedy romance 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname reports a fix sed rejects and still applies the others"
AssertSubstring "Ignoring tag fix that sed rejects: [bad(]='x'" "$OUT"

SetTestName "media-fixname finds tagged files on a full scan (no file names given)"
# Tag brackets are glob syntax; with nullglob on, a word-split file list used to drop them
NewMediaDir "One [scifi 720p].mp4" "Two [sf 1080p].mp4"
RunMedia media-fixname -y
AssertEqual $'0 One [sci.fi 720p].mp4\nTwo [sci.fi 1080p].mp4' "$RC $(ls)"

SetTestName "media-fixname won't overwrite another file that already has the new name"
NewMediaDir "One [scifi 720p].mp4" "One [sci.fi 720p].mp4"
echo "keep me" > "One [sci.fi 720p].mp4"
RunMedia media-fixname -y
AssertEqual $'One [sci.fi 720p].mp4\nOne [scifi 720p].mp4|keep me' "$(ls)|$(cat "One [sci.fi 720p].mp4")"

SetTestName "media-fixname reports the file it didn't rename"
AssertSubstring "Not renamed, because another file already has the new name (duplicate?): One [scifi 720p].mp4" "$OUT"

SetTestName "media-fixname leaves files that aren't media (DRB_MEDIA_EXTS) alone"
NewMediaDir "One [scifi 720p].mp4" "Notes [scifi 720p].txt" "swapfile.sys"
RunMedia media-fixname -y
AssertEqual $'0 Notes [scifi 720p].txt\nOne [sci.fi 720p].mp4\nswapfile.sys' "$RC $(ls)"

SetTestName "media-fixname works on extensions added to DRB_MEDIA_EXTS, in any case (and lower-cases them)"
NewMediaDir "One [scifi 720p].MKV"
DRB_MEDIA_EXTS="mp4 .mkv" RunMedia media-fixname -y
AssertEqual "0 One [sci.fi 720p].mkv" "$RC $(ls)"

AUTOTAGS_FILE="$DRB_DATA/media-fixtags-autotags.shdata"
cp "$AUTOTAGS_FILE" "$TMP/autotags.bak"
cat > "$AUTOTAGS_FILE" <<'EOF2'
# Test autotags
(
  ['star ?trek']='scifi'
  ['\blive\b']='concert'
  ['bad(']='x'
)
EOF2

SetTestName "media-fixname adds autotags whatever the case, and the tag fixes apply to them"
NewMediaDir "STAR TREK Marathon [classic 720p].mp4"
RunMedia media-fixname -y "STAR TREK Marathon [classic 720p].mp4"
AssertEqual "0 Star Trek Marathon [classic sci.fi 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname doesn't duplicate a tag the file already has, and keeps the resolution last"
NewMediaDir "Startrek Live [sci.fi 720p].mp4"
RunMedia media-fixname -y "Startrek Live [sci.fi 720p].mp4"
AssertEqual "0 Startrek Live [sci.fi concert 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname autotag patterns are regexes (\\b stops 'live' matching inside 'Delivery')"
NewMediaDir "Delivery Day [720p].mp4"
RunMedia media-fixname -y "Delivery Day [720p].mp4"
AssertEqual "0 Delivery Day [720p].mp4" "$RC $(ls)"

SetTestName "media-fixname adds autotags to a file whose only tag is the resolution"
NewMediaDir "Live at Home [1080p].mp4"
RunMedia media-fixname -y "Live at Home [1080p].mp4"
AssertEqual "0 Live at Home [concert 1080p].mp4" "$RC $(ls)"

SetTestName "media-fixname reports an autotag that isn't a valid regex"
AssertSubstring "Ignoring autotag that isn't a valid regex: [bad(]='x'" "$OUT"

SetTestName "media-fixname doesn't log an error for valid autotags"
AssertEqual 0 "$(grep -c 'ERROR:' <<< "$OUT")"

SetTestName "media-fixname creates the default autotags file when it's missing, same as the installer's"
rm "$AUTOTAGS_FILE"
NewMediaDir "Movie [classic 480p].mp4"
RunMedia media-fixname -y "Movie [classic 480p].mp4"
AssertEqual "$(cat "$TMP/autotags.bak")" "$(cat "$AUTOTAGS_FILE" 2>&1)"
cp "$TMP/tagfixes.bak" "$TAGFIXES_FILE"

# ---------- media-fixname: NormalizeTitle() ----------

SetTestName "NormalizeTitle capitalizes words and keeps filler words lowercase"
AssertEqual "The Lord of the Rings [fav 1080p].mp4" "$(NormalizeTitle "the lord of the rings [fav 1080p].mp4")"

SetTestName "NormalizeTitle turns underscores into spaces"
AssertEqual "Lord of the Rings [fav 1080p].mp4" "$(NormalizeTitle "lord_of_the_rings [fav 1080p].mp4")"

SetTestName "NormalizeTitle turns hyphens into spaces when the title has no spaces"
AssertEqual "Star Wars [fav 720p].mp4" "$(NormalizeTitle "star-wars [fav 720p].mp4")"

SetTestName "NormalizeTitle capitalizes the first word even if it's a filler word"
AssertEqual "A Tale of Two Cities [x 480p].mp4" "$(NormalizeTitle "a tale of two cities [x 480p].mp4")"

SetTestName "NormalizeTitle upper-cases abbreviations, hyphenated ones too"
AssertEqual "PG-13 Rated VHS Rip on HD-DVD [t 480p].mp4" "$(NormalizeTitle "pg-13 rated vhs rip on hd-dvd [t 480p].mp4")"

SetTestName "NormalizeTitle squeezes repeated spaces"
AssertEqual "Movie with Spaces [t 720p].mp4" "$(NormalizeTitle "movie   with  spaces [t 720p].mp4")"

SetTestName "NormalizeTitle lower-cases the extension"
AssertEqual "Loud [t 720p].mp4" "$(NormalizeTitle "loud [t 720p].MP4")"

SetTestName "NormalizeTitle handles a name without tags"
AssertEqual "No Tags Here.mp4" "$(NormalizeTitle "no tags here.mp4")"

SetTestName "NormalizeTitle removal patterns can use | and / (the sed delimiter is a control character)"
cp "$DRB_DATA/media-fixtitle-patterns.shdata" "$TMP/patterns.bak"
printf '%s\n' '\bdemo(\s|$)' 'a/b ' > "$DRB_DATA/media-fixtitle-patterns.shdata"
AssertEqual "Space Opera [t 720p].mp4" "$(NormalizeTitle "demo a/b space opera demo [t 720p].mp4")"
cp "$TMP/patterns.bak" "$DRB_DATA/media-fixtitle-patterns.shdata"

SetTestName "NormalizeTitle ignores the comment lines in the word lists"
# Every word here is in the abbreviation or filler file's comment line
AssertEqual "Set All Other Words That Should Appear Media Titles [t 720p].mp4" "$(NormalizeTitle "set all other words that should appear media titles [t 720p].mp4")"

# ---------- media-fixname: whole script ----------

SetTestName "media-fixname renames a file that needs it and leaves a correct one alone"
NewMediaDir "the lord of the rings [fav 1080p].mp4" "Already Fine [x 720p].mp4"
RunMedia media-fixname "the lord of the rings [fav 1080p].mp4" "Already Fine [x 720p].mp4"
AssertEqual $'Already Fine [x 720p].mp4\nThe Lord of the Rings [fav 1080p].mp4' "$(ls)"

SetTestName "media-fixname exits 0 when every file succeeds"
AssertEqual 0 "$RC"

SetTestName "media-fixname doesn't count a successful rename as a failure"
AssertSubstring "Files failed: 0" "$OUT"

SetTestName "media-fixname deletes backup (~) and partial (.part) files and keeps the rest"
# No input means the deletion prompt takes its default: yes
NewMediaDir "Keeper [x 720p].mp4" "Keeper [x 720p].mp4~" "Download [x 720p].mp4.part"
RunMedia media-fixname "Keeper [x 720p].mp4" "Keeper [x 720p].mp4~" "Download [x 720p].mp4.part"
AssertEqual "0 Keeper [x 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname counts the deletions"
AssertSubstring "Files deleted: 2" "$OUT"

SetTestName "media-fixname ignores a deletion pattern that would match every file"
cp "$DRB_DATA/media-fixtitle-delete.shdata" "$TMP/delete.bak"
echo "()" > "$DRB_DATA/media-fixtitle-delete.shdata"
NewMediaDir "Keeper [x 720p].mp4"
RunMedia media-fixname "Keeper [x 720p].mp4"
AssertEqual "0 Keeper [x 720p].mp4" "$RC $(ls)"

SetTestName "media-fixname warns about the ignored pattern"
AssertSubstring "Ignoring deletion pattern that would match every file: ()" "$OUT"
cp "$TMP/delete.bak" "$DRB_DATA/media-fixtitle-delete.shdata"

SetTestName "media-fixname finds tagged files on a full scan (no file names given)"
NewMediaDir "the lord of the rings [fav 1080p].mp4"
RunMedia media-fixname
AssertEqual "0 The Lord of the Rings [fav 1080p].mp4" "$RC $(ls)"

SetTestName "media-fixname won't overwrite another file that already has the new name"
NewMediaDir "the movie [x 720p].mp4" "The Movie [x 720p].mp4"
echo "keep me" > "The Movie [x 720p].mp4"
RunMedia media-fixname
AssertEqual $'1 The Movie [x 720p].mp4\nthe movie [x 720p].mp4|keep me' "$RC $(LC_ALL=C ls)|$(cat "The Movie [x 720p].mp4")"

SetTestName "media-fixname reports the file it didn't rename"
AssertSubstring "Not renamed, because another file already has the new name (duplicate?): the movie [x 720p].mp4" "$OUT"

SetTestName "media-fixname leaves files that aren't media (DRB_MEDIA_EXTS) alone"
NewMediaDir "the lord of the rings [fav 1080p].mp4" "Read me [x 720p].txt" "Swapfile.sys"
RunMedia media-fixname
AssertEqual $'0 Read me [x 720p].txt\nSwapfile.sys\nThe Lord of the Rings [fav 1080p].mp4' "$RC $(ls)"

SetTestName "media-fixname simulation (-s) doesn't rename"
NewMediaDir "the lord of the rings [fav 1080p].mp4"
RunMedia media-fixname -s "the lord of the rings [fav 1080p].mp4"
AssertEqual "the lord of the rings [fav 1080p].mp4" "$(ls)"

# ---------- videoinfo, videocomp, media-merge, process-media ----------

# The scripts by their command names, and a mediainfo with a fixed answer
BIN="$TMP/bin"; STUBS="$TMP/stubs"
mkdir -p "$BIN" "$STUBS"
for script in "$REPO"/media.shd/*.sh; do ln -s "$script" "$BIN/$(basename "$script" .sh)"; done
cat > "$BIN/mediainfo" <<'EOF3'
#!/bin/bash
printf '%s\n' "Duration : 45 s 120 ms" "Width : 1 280 pixels" "Height : 720 pixels"
EOF3
# sudo runs the command as the user (chown is only logged); chmodt is only logged
cat > "$STUBS/sudo" <<EOF3
#!/bin/bash
while [[ "\$1" == -* ]]; do shift; done
[[ "\$1" ]] || exit 0
[[ "\$(basename "\$1")" == chown ]] && { echo "chown" >> "$TMP/calls"; exit 0; }
exec "\$@"
EOF3
printf '#!/bin/bash\necho chmodt >> "%s"\n' "$TMP/calls" > "$STUBS/chmodt"
chmod +x "$BIN/mediainfo" "$STUBS"/*

# Runs a media script by its command name, with the stubs. Output in $OUT, return code in $RC.
# + $1 = The text to type (stdin)
RunCmd() {
  local input="$1"; shift
  : > "$TMP/calls"
  OUT="$(printf '%s' "$input" | DRB_MEDIA_REPO="$ARCHIVE" DRB_MEDIA_USER=u DRB_MEDIA_GROUP=g PATH="$STUBS:$BIN:$PATH" timeout 60 "$@" 2>&1)"
  RC=$?
}
NewArchive() { ARCHIVE="$(mktemp -d -p "$TMP")"; }

SetTestName "The tests can't reach the real media library"
NewArchive
RunCmd "" bash -c 'source "$DRB_LIB/drbash.sh"; echo "repo=$(ConfigGet_MEDIA_REPO)"'
if [[ "$OUT" != *"repo=$ARCHIVE"* ]]; then echo "The media repository is not the test archive. Stopping: $OUT"; exit 1; fi
AssertSubstring "repo=$ARCHIVE" "$OUT"

SetTestName "videoinfo shows the properties of a file"
NewMediaDir "a.mp4"
# The real sudo: Require may have to install mediainfo
OUT="$(PATH="$BIN:$PATH" videoinfo a.mp4 lbl </dev/null 2>&1)"; RC=$?
AssertEqual "0|1|1|1" "$RC|$(grep -c 'lbl) a.mp4' <<< "$OUT")|$(grep -c '45 s 120 ms' <<< "$OUT")|$(grep -c '1,280 pixels' <<< "$OUT")"

SetTestName "videoinfo takes -v as a flag, not as the file"
NewArchive
RunCmd "" videoinfo -v -c a.mp4
AssertEqual "0|1" "$RC|$(grep -c '1280 x 720 (720p)' <<< "$OUT")"

SetTestName "videoinfo exits 2 for a file that mediainfo can't read"
printf '#!/bin/bash\nexit 1\n' > "$STUBS/mediainfo"; chmod +x "$STUBS/mediainfo"
RunCmd "" videoinfo a.mp4
/bin/rm "$STUBS/mediainfo"
AssertEqual "2|1" "$RC|$(grep -c 'Failed to get media info for: a.mp4' <<< "$OUT")"

SetTestName "videocomp shows both files, numbered, without errors"
NewMediaDir "a.mp4" "b.mp4"
RunCmd "" videocomp a.mp4 b.mp4
AssertEqual "0|1|1|0" "$RC|$(grep -c '1) a.mp4' <<< "$OUT")|$(grep -c '2) b.mp4' <<< "$OUT")|$(grep -ci 'command not found\|error' <<< "$OUT")"

SetTestName "media-merge moves every media file, whatever the case of its extension"
NewMediaDir "a.mp4" "b.MP4"; NewArchive
RunCmd "yn" media-merge
AssertEqual "|a.mp4 b.MP4" "$(ls -A)|$(LC_ALL=C ls "$ARCHIVE" | paste -sd' ')"

SetTestName "media-merge moves only the files named"
NewMediaDir "a.mp4" "b.mp4" "notes.txt"; NewArchive
RunCmd "yy" media-merge a.mp4
AssertEqual "b.mp4 notes.txt|a.mp4" "$(ls | paste -sd' ')|$(ls "$ARCHIVE")"

SetTestName "media-merge stops at a name that doesn't exist, instead of merging everything"
NewMediaDir "a.mp4"; NewArchive
RunCmd "y" media-merge typo.mp4
AssertEqual "1|a.mp4|" "$RC|$(ls)|$(ls "$ARCHIVE")"

SetTestName "media-merge takes -v as a flag"
NewMediaDir "a.mp4"; NewArchive
RunCmd "yn" media-merge -v
AssertEqual "0|a.mp4" "$(grep -c 'Missing object' <<< "$OUT")|$(ls "$ARCHIVE")"

SetTestName "media-merge -vv changes nothing"
NewMediaDir "a.mp4" "b.mp4" "notes.txt"; NewArchive; echo old > "$ARCHIVE/a.mp4"
RunCmd "y1y1y" media-merge -vv
AssertEqual "a.mp4 b.mp4 notes.txt|a.mp4|old" "$(ls | paste -sd' ')|$(ls "$ARCHIVE")|$(cat "$ARCHIVE/a.mp4")"

SetTestName "media-merge deletes the other files on request, but never folders"
NewMediaDir "a.mp4" "notes 1.txt"; mkdir sub; NewArchive
RunCmd "yy" media-merge
AssertEqual "sub|a.mp4|0" "$(ls)|$(ls "$ARCHIVE")|$(grep -c '\* sub' <<< "$OUT")"

SetTestName "media-merge keeps the other files without a yes"
NewMediaDir "a.mp4" "notes.txt"; NewArchive
RunCmd "yn" media-merge
AssertEqual "notes.txt" "$(ls)"

SetTestName "media-merge conflict: 1 keeps the new file"
NewMediaDir "a.mp4"; echo new > a.mp4; NewArchive; echo old > "$ARCHIVE/a.mp4"
RunCmd "y1" media-merge
AssertEqual "|new" "$(ls)|$(cat "$ARCHIVE/a.mp4")"

SetTestName "media-merge conflict: the properties of both files are shown"
AssertEqual "1|1" "$(grep -c '1) a.mp4' <<< "$OUT")|$(grep -c '^2) ' <<< "$OUT")"

SetTestName "media-merge conflict: 2 keeps the file in the archive"
NewMediaDir "a.mp4"; echo new > a.mp4; NewArchive; echo old > "$ARCHIVE/a.mp4"
RunCmd "y2" media-merge
AssertEqual "|old" "$(ls)|$(cat "$ARCHIVE/a.mp4")"

SetTestName "media-merge conflict: b renames the new file and keeps both, for a named file too"
NewMediaDir "a.mp4" "z.mp4"; echo new > a.mp4; NewArchive; echo old > "$ARCHIVE/a.mp4"
RunCmd $'ybc\n' media-merge a.mp4
AssertEqual "z.mp4|a.mp4 c.mp4|old new" "$(ls)|$(ls "$ARCHIVE" | paste -sd' ')|$(cat "$ARCHIVE"/*.mp4 | paste -sd' ')"

SetTestName "process-media runs the whole chain"
NewMediaDir "the movie [favorite 720p].mp4"; NewArchive
RunCmd "yy" process-media
AssertEqual "0||The Movie [fav 720p].mp4|chown chmodt" "$RC|$(ls)|$(ls "$ARCHIVE")|$(paste -sd' ' "$TMP/calls")"

for flag in -s -vv; do
  SetTestName "process-media $flag changes nothing: no chown, chmod, rename or merge"
  NewMediaDir "the movie [favorite 720p].mp4"; NewArchive
  RunCmd "yyyy" process-media $flag
  AssertEqual "0|the movie [favorite 720p].mp4|||1" "$RC|$(ls)|$(ls "$ARCHIVE")|$(cat "$TMP/calls")|$(grep -c '^Rename: ' <<< "$OUT")"
done

SetTestName "process-media -y renames without asking"
NewMediaDir "Movie [favorite 720p].mp4"; NewArchive
RunCmd "y" process-media -y
AssertEqual "0|Movie [fav 720p].mp4" "$RC|$(ls "$ARCHIVE")"

SetTestName "findvideo takes -v as a flag"
NewArchive; touch "$ARCHIVE/A Movie [fav 720p].mp4"
RunCmd "" findvideo -I -v movie
AssertEqual "1|0" "$(grep -c '> .*find\|Verbose' <<< "$OUT" | sed 's/^[1-9][0-9]*$/1/')|$(grep -c 'Invalid parameter' <<< "$OUT")"

# ---------- media-fixname: prompts and odd names ----------

SetTestName "media-fixname keeps the file for N, as for n, at the delete prompt"
NewMediaDir "Download [x 720p].mp4.part"; NewArchive
RunCmd "N" media-fixname
r1="$(ls)"
RunCmd "n" media-fixname
AssertEqual "Download [x 720p].mp4.part|Download [x 720p].mp4.part" "$r1|$(ls)"

SetTestName "media-fixname stops deleting at Q"
NewMediaDir "One.part" "Two.part"
RunCmd "Q" media-fixname
AssertEqual "One.part Two.part" "$(ls | paste -sd' ')"

SetTestName "media-fixname -s doesn't delete, ask, or count anything"
NewMediaDir "One.part" "the movie.mp4"
RunCmd "yyy" media-fixname -s
AssertEqual "One.part the movie.mp4|0|1|1" "$(ls | paste -sd' ')|$(grep -c 'Y/n\|YES/No' <<< "$OUT")|$(grep -c 'Files renamed: 0' <<< "$OUT")|$(grep -c 'Files deleted: 0' <<< "$OUT")"

SetTestName "media-fixname reject -q"
NewMediaDir "One.part" "the movie.mp4"
RunCmd "" media-fixname -q
AssertEqual "1|One.part the movie.mp4" "$RC|$(ls | paste -sd' ')"

SetTestName "media-fixname renames to the edited name, and a cancelled edit changes nothing"
NewMediaDir "the movie [720p].mp4"
RunCmd $'eMy Name\n' media-fixname
r1="$RC|$(ls)"
NewMediaDir "the movie [720p].mp4"
RunCmd $'e\n' media-fixname
AssertEqual "0|My Name.mp4|0|the movie [720p].mp4" "$r1|$RC|$(ls)"

SetTestName "media-fixname: -vv changes nothing, as -s"
NewMediaDir "the movie [favorite 720p].mp4"
RunCmd "yyy" media-fixname -vv
AssertEqual "the movie [favorite 720p].mp4" "$(ls)"

SetTestName "NormalizeTitle: an upper-case extension on a name without tags"
AssertEqual "Loud Movie.mp4" "$(NormalizeTitle "loud movie.MP4")"

SetTestName "NormalizeTitle: ? and * in a title"
AssertEqual "What Now? [x 720p].mp4|Star * Wars.mp4" "$(NormalizeTitle "what now? [x 720p].mp4")|$(NormalizeTitle "star * wars.mp4")"

SetTestName "NormalizeTitle still rejects extra square brackets"
AssertEqual "" "$(NormalizeTitle "bad [a] [b 720p].mp4")"

SetTestName "media-fixname -r replaces the resolution wherever it is, and puts it last"
cat > "$STUBS/exiftool" <<'EOF3'
#!/bin/bash
printf '%s\n' "Image Height                    : 720" "Image Width                     : 1280"
EOF3
chmod +x "$STUBS/exiftool"
NewMediaDir "A [1080p classic].mp4" "B [classic 1080p].mp4" "C [4k].mp4"
RunCmd "" media-fixname -r -y
AssertEqual "0|A [classic 720p].mp4,B [classic 720p].mp4,C [720p].mp4" "$RC|$(ls | paste -sd,)"

SetTestName "media-fixname: a tag like 4kids is not a resolution"
NewMediaDir "B [4kids].mp4"
RunCmd "" media-fixname -y
r1="$(ls)"
RunCmd "" media-fixname -r -y
AssertEqual "B [4kids 720p].mp4|B [4kids 720p].mp4" "$r1|$(ls)"

SetTestName "media-fixname works on a title with ?"
NewMediaDir "What Now? [favorite 720p].mp4"
RunCmd "" media-fixname -y
AssertEqual "0|What Now? [fav 720p].mp4" "$RC|$(ls)"

SetTestName "media-fixname exits 1 if a file failed"
NewMediaDir "Bad [a] [b 720p].mp4"
RunCmd "" media-fixname -y
AssertEqual "1|1" "$RC|$(grep -c 'Processing failed for: Bad' <<< "$OUT")"

SetTestName "media-fixname fixes the title and the tags with one question"
NewMediaDir "the movie [favorite 720p].mp4"
RunCmd "yn" media-fixname      # The n would answer a second question
AssertEqual "0|The Movie [fav 720p].mp4|1" "$RC|$(ls)|$(grep -c '^Rename: ' <<< "$OUT")"

SetTestName "media-fixname: N keeps the whole name, and isn't a failure"
NewMediaDir "the movie [favorite 720p].mp4"
RunCmd "N" media-fixname
AssertEqual "0|the movie [favorite 720p].mp4" "$RC|$(ls)"

SetTestName "media-fixname: All asks once for all files"
NewMediaDir "one a [720p].mp4" "one b [720p].mp4"
RunCmd "ann" media-fixname     # An n would answer a second question
AssertEqual "0|One B [720p].mp4 One a [720p].mp4" "$RC|$(LC_ALL=C ls | paste -sd' ')"

SetTestName "media-fixname: Quit exits 2, and renames and deletes nothing more"
NewMediaDir "the movie [720p].mp4" "One.part"
RunCmd "qyy" media-fixname
AssertEqual "2|One.part the movie [720p].mp4" "$RC|$(LC_ALL=C ls | paste -sd' ')"

SetTestName "media-fixname: if the tags fail, the title stays too, and the other files go on"
printf '#!/bin/bash\nexit 1\n' > "$TMP/exiftool.bad"; cp "$STUBS/exiftool" "$TMP/exiftool.good"
cp "$TMP/exiftool.bad" "$STUBS/exiftool"
NewMediaDir "the movie [favorite].mp4" "zed film [favorite 720p].mp4"
RunCmd "" media-fixname -y
cp "$TMP/exiftool.good" "$STUBS/exiftool"
AssertEqual "1|Zed Film [fav 720p].mp4 the movie [favorite].mp4|1" "$RC|$(LC_ALL=C ls | paste -sd' ')|$(grep -c 'Processing failed for: the movie' <<< "$OUT")"

SetTestName "media-fixname renames nothing if the tag fixes file is malformed"
cp "$TAGFIXES_FILE" "$TMP/tagfixes.ok"; echo "([oops]='x'" > "$TAGFIXES_FILE"
NewMediaDir "the movie [favorite 720p].mp4"
RunCmd "" media-fixname -y
cp "$TMP/tagfixes.ok" "$TAGFIXES_FILE"
AssertEqual "1|the movie [favorite 720p].mp4" "$RC|$(ls)"

SetTestName "media-fixname works on a file in another directory, and leaves the directory name alone"
NewMediaDir; mkdir "my_dir [x]" ; touch "my_dir [x]/the movie [favorite 720p].mp4"
RunCmd "" media-fixname -y "$MEDIA/my_dir [x]/the movie [favorite 720p].mp4"
AssertEqual "0|my_dir [x]|The Movie [fav 720p].mp4" "$RC|$(ls)|$(ls "my_dir [x]")"

SetTestName "media-fixname reports a file that doesn't exist"
RunCmd "" media-fixname -y "typo.mp4"
AssertEqual "1|1" "$RC|$(grep -c 'File does not exist: typo.mp4' <<< "$OUT")"

SetTestName "findvideo n fixes only the chosen results"
NewArchive; NewMediaDir "untouched movie [720p].mp4"
touch "$ARCHIVE/the movie [favorite 720p].mp4" "$ARCHIVE/the other movie [favorite 720p].mp4"
RunCmd $'s movie\nn 0\nyq\n' findvideo
AssertEqual "The Movie [fav 720p].mp4|the other movie [favorite 720p].mp4|untouched movie [720p].mp4" "$(LC_ALL=C ls "$ARCHIVE" | paste -sd'|')|$(ls)"

# ---------- findvideo: playlists for this computer, and watching ----------

# A player that only writes down what it was asked to play, and the contents if it is a playlist
printf '%s\n' '#!/bin/bash' 'printf "%s|" "$@" > "$0.tmp"; [[ "${!#}" == *.m3u8 ]] && paste -sd"|" "${!#}" >> "$0.tmp"; mv "$0.tmp" "$0.log"' > "$TMP/player"
chmod +x "$TMP/player"
# Runs findvideo with the input $1 and the variables $2...; what the player got is in $PLAYED
RunWatch() {
  local input="$1" i; shift
  rm -f "$TMP/player.log"; PLAYED=''
  ( unset DISPLAY WAYLAND_DISPLAY DRB_MEDIA_MAP; export DRB_MEDIA_PLAYLISTS="$TMP/lists" XDG_RUNTIME_DIR="$TMP/run" "$@"
    RunCmd "$input" findvideo; printf '%s' "$OUT" ) > "$TMP/watch.out" 2>&1
  OUT="$(cat "$TMP/watch.out")"
  [[ "$*" == *DISPLAY=* ]] || return
  for i in {1..50}; do [[ -e "$TMP/player.log" ]] && break; sleep 0.1; done
  PLAYED="$(cat "$TMP/player.log" 2>/dev/null)"
}
mkdir -p "$TMP/run"
NewArchive; NewMediaDir; touch "$ARCHIVE/movie a.mp4" "$ARCHIVE/movie b.mp4"

SetTestName "findvideo l on a workstation makes a playlist of local paths"
/bin/rm -rf "$TMP/lists"; RunWatch $'s movie\nl\nq\n' DRB_MEDIA_SETUP=workstation
AssertEqual "movie.m3u8|#EXTM3U|$ARCHIVE/movie a.mp4|$ARCHIVE/movie b.mp4" "$(ls "$TMP/lists")|$(paste -sd'|' "$TMP/lists/movie.m3u8")"

SetTestName "findvideo l makes one playlist for here and one for elsewhere if the setup is both"
/bin/rm -rf "$TMP/lists"; RunWatch $'s movie\nl\nq\n' DRB_MEDIA_SETUP=both DRB_MEDIA_MAP="$ARCHIVE=https://me/v"
AssertEqual "movie.local.m3u8 movie.m3u8|$ARCHIVE/movie b.mp4|https://me/v/movie b.mp4" \
  "$(LC_ALL=C ls "$TMP/lists" | paste -sd' ')|$(tail -n1 "$TMP/lists/movie.local.m3u8")|$(tail -n1 "$TMP/lists/movie.m3u8" | tr -d '\r')"

SetTestName "findvideo l with a mapping is for another computer, also on a workstation"
/bin/rm -rf "$TMP/lists"; RunWatch $'s movie\nl x '"$ARCHIVE"$'=https://me/v\nq\n' DRB_MEDIA_SETUP=workstation
AssertEqual "x.m3u8|https://me/v/movie b.mp4" "$(ls "$TMP/lists")|$(tail -n1 "$TMP/lists/x.m3u8" | tr -d '\r')"

SetTestName "findvideo v # plays one file, with the player's own parameters"
RunWatch $'s movie\nv 1\nq\n' DISPLAY=:9 DRB_MEDIA_PLAYER="$TMP/player --fs"
AssertEqual "--fs|$ARCHIVE/movie b.mp4|" "$PLAYED"

SetTestName "findvideo v plays all results as a playlist"
RunWatch $'s movie\nv\nq\n' DISPLAY=:9 DRB_MEDIA_PLAYER="$TMP/player"
AssertEqual "$TMP/run/findvideo.m3u8|#EXTM3U|$ARCHIVE/movie a.mp4|$ARCHIVE/movie b.mp4" "$PLAYED"

SetTestName "findvideo v without a screen or a player says so"
RunWatch $'s movie\nv\nq\n' DRB_MEDIA_PLAYER="$TMP/player"; r1="$(grep -c "no screen here" <<< "$OUT")"
touch "$TMP/player.log"
( export DISPLAY=:9 DRB_MEDIA_PLAYER=no-such-player; RunCmd $'s movie\nv\nq\n' findvideo; printf '%s' "$OUT" ) > "$TMP/watch.out" 2>&1
AssertEqual "1|1" "$r1|$(grep -c 'no-such-player is not installed' "$TMP/watch.out")"

# ---------- drbashctl: word lists ----------

SetTestName "drbashctl adds a word to a list and keeps the comment on top"
ABBR_FILE="$DRB_DATA/media-fixtitle-abbr.shdata"
cp "$ABBR_FILE" "$TMP/abbr.bak"
bash "$REPO/system.shd/drbashctl.sh" upper 4K </dev/null >/dev/null 2>&1
AssertEqual "# Set of abbreviations or other words that should appear in all caps in media titles.|4K DVD HD HD-DVD PG PG-13 VHS VOD XXX" "$(head -n1 "$ABBR_FILE")|$(bash -c 'source "$1"; echo "${abbr[*]}"' _ "$ABBR_FILE")"

SetTestName "drbashctl converts an old list when it adds a word"
printf '%s\n' '# old' 'HD' "Don't" > "$ABBR_FILE"
/bin/rm -f "$ABBR_FILE.old"
bash "$REPO/system.shd/drbashctl.sh" upper 4K </dev/null >/dev/null 2>&1
AssertEqual "# old|abbr=(|  '4K'|  'Don'\''t'|  'HD'|)|# old HD Don't" "$(paste -sd'|' "$ABBR_FILE")|$(paste -sd' ' "$ABBR_FILE.old")"
cp "$TMP/abbr.bak" "$ABBR_FILE"
/bin/rm -f "$ABBR_FILE.old"

exit $fail
