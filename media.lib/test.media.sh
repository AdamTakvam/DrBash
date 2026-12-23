#!/bin/bash

# Functional tests for the media scripts (media-fixtags, media-fixtitle) and the
#   media data files the installer creates.
# Every test runs the real scripts against throwaway files in a temp directory.
# Run from anywhere: bash media.lib/test.media.sh
# Note: media-fixtags Requires libimage-exiftool-perl and will install it if it's missing.

REPO="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

export DRB_LIB="$REPO/lib"
export DRB_SRC="$REPO"
export DRB_MEDIA_LIB="$REPO/media.lib"
export DRB_EDITION=Full

source "$DRB_LIB/test.sh"

# A throwaway config directory, set up the way the installer would
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
export DRB_DATA="$TMP/data"
mkdir -p "$DRB_DATA"
touch "$DRB_DATA/global.conf" "$DRB_DATA/media-scripts.conf"

# Load the installer's functions without running the installer
eval "$(sed -n '/^WriteMediaList()/,/^}/p;/^InstallMediaConfig()/,/^}/p' "$REPO/install.sh")"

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

# Runs NormalizeTitle() from media-fixtitle on one file name
NormalizeTitle() {
  bash -c 'source "$1"; ReadConfig; NormalizeTitle "$2"' _ "$REPO/media.shd/media-fixtitle.sh" "$1" 2>/dev/null
}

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
RunMedia media-fixtags -y "Movie [favorite 1080p].mp4"
AssertEqual "0 Movie [fav 1080p].mp4|declare -A tagfixes=(|same" "$RC $(ls)|$(sed -n 2p "$TAGFIXES_FILE")|$(cmp -s "$TAGFIXES_FILE.old" "$TMP/tagfixes.oldformat" && echo same)"

SetTestName "A converted tag fixes file reads back the same in a fresh shell"
AssertEqual '(^|\s)(favorite)(\s|$)=\1fav\3' "$(bash -c 'source "$1"; for k in "${!tagfixes[@]}"; do echo "$k=${tagfixes[$k]}"; done' _ "$TAGFIXES_FILE")"

SetTestName "A dictionary file without declare -A is reported"
echo "tagfixes=([a]='b')" > "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixtags -y "Movie [favorite 480p].mp4"
AssertEqual "1|Movie [favorite 480p].mp4" "$(grep -c 'Tag Fixes file is not a valid associative array' <<< "$OUT")|$(ls)"

SetTestName "A new-format dictionary file with a syntax error is reported"
printf '%s\n' "declare -A tagfixes=(" "  [bad" > "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixtags -y "Movie [favorite 480p].mp4"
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

SetTestName "media-fixtitle help shows the list entries, not the Bash syntax"
RunMedia media-fixtitle -h
AssertEqual "0|1" "$(grep -c 'abbr=(\|filler=(\|patterns=(\|delete=(' <<< "$OUT")|$(grep -c 'HD VHS DVD' <<< "$OUT")"

# ---------- media-fixtags ----------
# Every test file already has a resolution tag, so the resolution never has to be probed.

SetTestName "media-fixtags applies a tag fix"
NewMediaDir "Movie [favorite 1080p].mp4"
RunMedia media-fixtags -y "Movie [favorite 1080p].mp4"
AssertEqual "0 Movie [fav 1080p].mp4" "$RC $(ls)"

SetTestName "media-fixtags doesn't report a successful rename as an error"
AssertSubstring "No errors detected!" "$OUT"

SetTestName "media-fixtags counts the rename"
AssertSubstring "Files renamed: 1" "$OUT"

SetTestName "media-fixtags leaves tags without a fix alone"
NewMediaDir "Other [classic 720p].mp4"
RunMedia media-fixtags -y "Other [classic 720p].mp4"
AssertEqual "0 Other [classic 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags simulation (-s) doesn't rename"
NewMediaDir "Movie [favorite 1080p].mp4"
RunMedia media-fixtags -s -y "Movie [favorite 1080p].mp4"
AssertEqual "Movie [favorite 1080p].mp4" "$(ls)"

SetTestName "media-fixtags applies several regex tag fixes from a multi-line file"
cp "$TAGFIXES_FILE" "$TMP/tagfixes.bak"
cat > "$TAGFIXES_FILE" <<'EOF'
( \
  ["compilation"]="comp" \
  ["(adam\.fav|fav\.adam)"]="fav" \
)
EOF
NewMediaDir "Clip [compilation adam.fav 720p].mp4"
RunMedia media-fixtags -y "Clip [compilation adam.fav 720p].mp4"
AssertEqual "0 Clip [comp fav 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags creates the default tag fixes file when it's missing, same as the installer's"
rm "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixtags -y "Movie [favorite 480p].mp4"
AssertEqual "$(cat "$TMP/tagfixes.bak")" "$(cat "$TAGFIXES_FILE" 2>&1)"

SetTestName "media-fixtags applies the default it just created"
AssertEqual "Movie [fav 480p].mp4" "$(ls)"

SetTestName "media-fixtags reports a malformed tag fixes file"
echo "([oops]='x'" > "$TAGFIXES_FILE"
NewMediaDir "Movie [favorite 480p].mp4"
RunMedia media-fixtags -y "Movie [favorite 480p].mp4"
AssertSubstring "not a valid associative array" "$OUT"

SetTestName "media-fixtags leaves files alone when the tag fixes file is malformed"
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

SetTestName "media-fixtags fixes neighbouring tags in one run, with either whole-tag style"
NewMediaDir "Clip [scifi documentary noir 720p].mp4"
RunMedia media-fixtags -y "Clip [scifi documentary noir 720p].mp4"
AssertEqual "0 Clip [sci.fi doc film.noir 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags removes duplicate tags, keeping the first, including ones a fix splits off"
NewMediaDir "Clip [classic comedy classic romcom 720p].mp4"
RunMedia media-fixtags -y "Clip [classic comedy classic romcom 720p].mp4"
AssertEqual "0 Clip [classic comedy romance 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags reports a fix sed rejects and still applies the others"
AssertSubstring "Ignoring tag fix that sed rejects: [bad(]='x'" "$OUT"

SetTestName "media-fixtags finds tagged files on a full scan (no file names given)"
# Tag brackets are glob syntax; with nullglob on, a word-split file list used to drop them
NewMediaDir "One [scifi 720p].mp4" "Two [sf 1080p].mp4"
RunMedia media-fixtags -y
AssertEqual $'0 One [sci.fi 720p].mp4\nTwo [sci.fi 1080p].mp4' "$RC $(ls)"

SetTestName "media-fixtags won't overwrite another file that already has the new name"
NewMediaDir "One [scifi 720p].mp4" "One [sci.fi 720p].mp4"
echo "keep me" > "One [sci.fi 720p].mp4"
RunMedia media-fixtags -y
AssertEqual $'One [sci.fi 720p].mp4\nOne [scifi 720p].mp4|keep me' "$(ls)|$(cat "One [sci.fi 720p].mp4")"

SetTestName "media-fixtags reports the file it didn't rename"
AssertSubstring "Not renamed, because another file already has the new name (duplicate?): One [scifi 720p].mp4" "$OUT"

SetTestName "media-fixtags leaves files that aren't media (DRB_MEDIA_EXTS) alone"
NewMediaDir "One [scifi 720p].mp4" "Notes [scifi 720p].txt" "swapfile.sys"
RunMedia media-fixtags -y
AssertEqual $'0 Notes [scifi 720p].txt\nOne [sci.fi 720p].mp4\nswapfile.sys' "$RC $(ls)"

SetTestName "media-fixtags works on extensions added to DRB_MEDIA_EXTS, in any case (and lower-cases them)"
NewMediaDir "One [scifi 720p].MKV"
DRB_MEDIA_EXTS="mp4 .mkv" RunMedia media-fixtags -y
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

SetTestName "media-fixtags adds autotags whatever the case, and the tag fixes apply to them"
NewMediaDir "STAR TREK Marathon [classic 720p].mp4"
RunMedia media-fixtags -y "STAR TREK Marathon [classic 720p].mp4"
AssertEqual "0 STAR TREK Marathon [classic sci.fi 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags doesn't duplicate a tag the file already has, and keeps the resolution last"
NewMediaDir "Startrek Live [sci.fi 720p].mp4"
RunMedia media-fixtags -y "Startrek Live [sci.fi 720p].mp4"
AssertEqual "0 Startrek Live [sci.fi concert 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags autotag patterns are regexes (\\b stops 'live' matching inside 'Delivery')"
NewMediaDir "Delivery Day [720p].mp4"
RunMedia media-fixtags -y "Delivery Day [720p].mp4"
AssertEqual "0 Delivery Day [720p].mp4" "$RC $(ls)"

SetTestName "media-fixtags adds autotags to a file whose only tag is the resolution"
NewMediaDir "Live at Home [1080p].mp4"
RunMedia media-fixtags -y "Live at Home [1080p].mp4"
AssertEqual "0 Live at Home [concert 1080p].mp4" "$RC $(ls)"

SetTestName "media-fixtags reports an autotag that isn't a valid regex"
AssertSubstring "Ignoring autotag that isn't a valid regex: [bad(]='x'" "$OUT"

SetTestName "media-fixtags doesn't log an error for valid autotags"
AssertEqual 0 "$(grep -c 'ERROR:' <<< "$OUT")"

SetTestName "media-fixtags creates the default autotags file when it's missing, same as the installer's"
rm "$AUTOTAGS_FILE"
NewMediaDir "Movie [classic 480p].mp4"
RunMedia media-fixtags -y "Movie [classic 480p].mp4"
AssertEqual "$(cat "$TMP/autotags.bak")" "$(cat "$AUTOTAGS_FILE" 2>&1)"
cp "$TMP/tagfixes.bak" "$TAGFIXES_FILE"

# ---------- media-fixtitle: NormalizeTitle() ----------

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

# ---------- media-fixtitle: whole script ----------

SetTestName "media-fixtitle renames a file that needs it and leaves a correct one alone"
NewMediaDir "the lord of the rings [fav 1080p].mp4" "Already Fine [x 720p].mp4"
RunMedia media-fixtitle "the lord of the rings [fav 1080p].mp4" "Already Fine [x 720p].mp4"
AssertEqual $'Already Fine [x 720p].mp4\nThe Lord of the Rings [fav 1080p].mp4' "$(ls)"

SetTestName "media-fixtitle exits 0 when every file succeeds"
AssertEqual 0 "$RC"

SetTestName "media-fixtitle doesn't count a successful rename as a failure"
AssertSubstring "Files failed: 0" "$OUT"

SetTestName "media-fixtitle deletes backup (~) and partial (.part) files and keeps the rest"
# No input means the deletion prompt takes its default: yes
NewMediaDir "Keeper [x 720p].mp4" "Keeper [x 720p].mp4~" "Download [x 720p].mp4.part"
RunMedia media-fixtitle "Keeper [x 720p].mp4" "Keeper [x 720p].mp4~" "Download [x 720p].mp4.part"
AssertEqual "0 Keeper [x 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtitle counts the deletions"
AssertSubstring "Files deleted: 2" "$OUT"

SetTestName "media-fixtitle ignores a deletion pattern that would match every file"
cp "$DRB_DATA/media-fixtitle-delete.shdata" "$TMP/delete.bak"
echo "()" > "$DRB_DATA/media-fixtitle-delete.shdata"
NewMediaDir "Keeper [x 720p].mp4"
RunMedia media-fixtitle "Keeper [x 720p].mp4"
AssertEqual "0 Keeper [x 720p].mp4" "$RC $(ls)"

SetTestName "media-fixtitle warns about the ignored pattern"
AssertSubstring "Ignoring deletion pattern that would match every file: ()" "$OUT"
cp "$TMP/delete.bak" "$DRB_DATA/media-fixtitle-delete.shdata"

SetTestName "media-fixtitle finds tagged files on a full scan (no file names given)"
NewMediaDir "the lord of the rings [fav 1080p].mp4"
RunMedia media-fixtitle
AssertEqual "0 The Lord of the Rings [fav 1080p].mp4" "$RC $(ls)"

SetTestName "media-fixtitle and media-fixtags silently ignore the obsolete -fl"
NewMediaDir "the lord of the rings [fav 1080p].mp4"
RunMedia media-fixtitle -fl
out1="$RC $OUT"
RunMedia media-fixtags -fl -y
AssertEqual "0|0|The Lord of the Rings [fav 1080p].mp4" "${out1%% *}|$RC|$(ls)"

SetTestName "media-fixtitle rejects -fs as an obsolete parameter"
RunMedia media-fixtitle -fs
AssertEqual "1|Obsolete parameter: -fs" "$RC|$(grep -o 'Obsolete parameter: -fs' <<< "$OUT")"

SetTestName "media-fixtags rejects -fs as an obsolete parameter"
RunMedia media-fixtags -fs -y
AssertEqual "1|Obsolete parameter: -fs" "$RC|$(grep -o 'Obsolete parameter: -fs' <<< "$OUT")"

SetTestName "media-fixtitle and media-fixtags leave no marker files behind"
NewMediaDir "the lord of the rings [fav 1080p].mp4"
RunMedia media-fixtitle
RunMedia media-fixtags -y
AssertEqual "The Lord of the Rings [fav 1080p].mp4" "$(ls -A)"

SetTestName "media-fixtitle won't overwrite another file that already has the new name"
NewMediaDir "the movie [x 720p].mp4" "The Movie [x 720p].mp4"
echo "keep me" > "The Movie [x 720p].mp4"
RunMedia media-fixtitle
AssertEqual $'1 The Movie [x 720p].mp4\nthe movie [x 720p].mp4|keep me' "$RC $(LC_ALL=C ls)|$(cat "The Movie [x 720p].mp4")"

SetTestName "media-fixtitle reports the file it didn't rename"
AssertSubstring "Not renamed, because another file already has the new name (duplicate?): the movie [x 720p].mp4" "$OUT"

SetTestName "media-fixtitle leaves files that aren't media (DRB_MEDIA_EXTS) alone"
NewMediaDir "the lord of the rings [fav 1080p].mp4" "Read me [x 720p].txt" "Swapfile.sys"
RunMedia media-fixtitle
AssertEqual $'0 Read me [x 720p].txt\nSwapfile.sys\nThe Lord of the Rings [fav 1080p].mp4' "$RC $(ls)"

SetTestName "media-fixtitle simulation (-s) doesn't rename"
NewMediaDir "the lord of the rings [fav 1080p].mp4"
RunMedia media-fixtitle -s "the lord of the rings [fav 1080p].mp4"
AssertEqual "the lord of the rings [fav 1080p].mp4" "$(ls)"

# ---------- drbashctl: word lists ----------

SetTestName "drbashctl adds a word to a list and keeps the comment on top"
ABBR_FILE="$DRB_DATA/media-fixtitle-abbr.shdata"
cp "$ABBR_FILE" "$TMP/abbr.bak"
bash "$REPO/system.shd/drbashctl.sh" upper 4K </dev/null >/dev/null 2>&1
AssertEqual "# Set of abbreviations or other words that should appear in all caps in media titles.|4K DVD HD HD-DVD PG PG-13 VHS VOD XXX" "$(head -n1 "$ABBR_FILE")|$(bash -c 'source "$1"; echo "${abbr[*]}"' _ "$ABBR_FILE")"

SetTestName "drbashctl converts an old list when it adds a word"
printf '%s\n' '# old' 'HD' "don't" > "$ABBR_FILE"
/bin/rm -f "$ABBR_FILE.old"
bash "$REPO/system.shd/drbashctl.sh" upper 4K </dev/null >/dev/null 2>&1
AssertEqual "# old|abbr=(|  '4K'|  'don'\''t'|  'HD'|)|# old HD don't" "$(paste -sd'|' "$ABBR_FILE")|$(paste -sd' ' "$ABBR_FILE.old")"
cp "$TMP/abbr.bak" "$ABBR_FILE"
/bin/rm -f "$ABBR_FILE.old"

exit $fail
