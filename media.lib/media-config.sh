# This script reads the Dr Bash media configuration file: media-scripts.conf
# This file doesn't usually have to be sourced directly because it's sourced from other common include files.

[[ $__mediaconfig ]] && return 0 
declare -g __mediaconfig=1

# source "${DRB_LIB:-/usr/local/lib}/config.sh"
# source "${DRB_LIB:-/usr/local/lib}/logging.sh"

SourceMediaConfigFile() {
  declare -rg MEDIA_CONFIG_FILE="$(ConfigGet_DATA)/media-scripts.conf"
  
  if [ -r "$MEDIA_CONFIG_FILE" ]; then
    source "$MEDIA_CONFIG_FILE"
  else
    LogError "Configuration file does not exist or is not readable: $MEDIA_CONFIG_FILE
Note: The location of the configuration file can be controlled via the DRB_DATA environment variable.

\t2. To suppress this warning, just create an empty file at that location.\n"
  fi
}

MediaConfigFile() {
  printf "%s" "$MEDIA_CONFIG_FILE"
}

# --------------- media-scripts.conf -----------------------

# Default values
declare -rg _MEDIA_USER_DEF="$(whoami)"
declare -rg _MEDIA_GROUP_DEF="users"
declare -rg _MEDIA_REPO_DEF='~/Videos'
declare -rg _MEDIA_STAGING_DEF="$_MEDIA_REPO_DEF/Staging"
declare -rg _MEDIA_EXTS_DEF='mp4 avi'
declare -rg _MEDIA_COMPACT_DEF=true
declare -rg _MEDIA_REPOSEARCH_DEF=true
declare -rg _MEDIA_SETUP_DEF=server      # server = the videos play on other computers; workstation = on this one; both
declare -rg _MEDIA_PLAYER_DEF=xdg-open   # The default player of the desktop
declare -rg _MEDIA_PLAYLISTS_DEF='~/Videos/Playlists'

# The user to save new media files under
ConfigGet_MEDIA_USER() {
  ConfigGet MEDIA_USER
}

# The group to save new media files under
ConfigGet_MEDIA_GROUP() {
  ConfigGet MEDIA_GROUP
}

# Where you keep your processed media files
ConfigGet_MEDIA_REPO() {
  ConfigGet MEDIA_REPO
}

# Where you put new media files before they've been processed
ConfigGet_MEDIA_STAGING() {
  ConfigGet MEDIA_STAGING
}

# Files containing these strings will be considered media files
#   otherwise, they will not be acted upon by media scripts
ConfigGet_MEDIA_EXTS() {
  ConfigGet MEDIA_EXTS
}

# Succeeds if the file's extension is one of DRB_MEDIA_EXTS (case doesn't matter; a leading dot in the list is fine)
# + $1 = File name
IsMediaFile() {
  [[ "$1" == *.* ]] || return 1
  local -l ext="${1##*.}" e
  local -a exts
  IFS=$' \t\n' read -ra exts <<< "$(ConfigGet_MEDIA_EXTS)"
  for e in "${exts[@]}"; do
    [[ "$ext" == "${e#.}" ]] && return 0
  done
  return 1
}

# Splits a media file name: TITLE [TAGS].EXT. Any text after the ] is dropped.
# + $1 = File name
# + $2, $3, $4 = The names of the variables to fill: title (as is), tags and extension (both in lower case)
# - Return 1 = the name has no title, or more than one [
SplitMediaName() {
  local _file="$1"
  local -n _title="$2" _tags="$3" _ext="$4"
  local _base="$_file" _braces
  _ext=""
  [[ "$_file" == *.* ]] && { _ext="${_file##*.}"; _ext="${_ext,,}"; _base="${_file%.*}"; }

  _title="${_base%%\[*}"
  _tags=""
  [[ "$_base" == *\[* ]] && { _tags="${_base#*\[}"; _tags="${_tags%%\]*}"; _tags="${_tags,,}"; }

  _braces="${_base//[^\[]/}"
  [[ "$_title" ]] && (( ${#_braces} < 2 ))
}

# Succeeds if renaming file $1 to $2 would overwrite a different file
# + $1 = Current file name (with or without a path)
# + $2 = New file name (with the same path)
# Note: On a case-insensitive file system (e.g. a Windows share), -e finds the file under any
#   spelling, and -ef doesn't always see that it's the same file. So for a rename that only
#   changes case, only an entry listed with exactly the new spelling counts as a different file.
NameTaken() {
  [ -e "$2" ] || return 1
  [ "$1" -ef "$2" ] && return 1
  if [[ "${1,,}" == "${2,,}" ]]; then
    ls -1A -- "$(dirname -- "$2")" | grep -Fxq -- "${2##*/}" || return 1
  fi
  return 0
}

# Display media properties in compact (one line) form
ConfigGet_MEDIA_COMPACT() {
  ConfigEvalBool "${DRB_MEDIA_COMPACT:-$_MEDIA_COMPACT_DEF}" >/dev/null
  return $?
}

# Directs findvideo to search the media repo instead of $PWD
ConfigGet_MEDIA_REPOSEARCH() {
  ConfigEvalBool "${DRB_MEDIA_REPOSEARCH:-$_MEDIA_REPOSEARCH_DEF}" >/dev/null
  return $?
}

# Where the videos are played: server (on other computers), workstation (on this one) or both. Anything else is server.
ConfigGet_MEDIA_SETUP() {
  local -l _setup="$(ConfigGet MEDIA_SETUP)"
  case "$_setup" in
    workstation | both) printf '%s' "$_setup" ;;
    *)                  printf 'server' ;;
  esac
}

# The command that plays videos on this computer. It can have parameters (mpv --fs).
ConfigGet_MEDIA_PLAYER() {
  ConfigGet MEDIA_PLAYER
}

# This is the client-side drive mapping for playlist generation.
ConfigGet_MEDIA_MAP() {
  ConfigGet MEDIA_MAP
}

# Set the drive mapping value (temporary)
ConfigSet_MEDIA_MAP() {
  ConfigSet TEMP DRB_MEDIA_MAP "$1"
}

# The media playlists save directory
ConfigGet_MEDIA_PLAYLISTS() {
  ConfigGet MEDIA_PLAYLISTS
}

# Set the playlist save directory (temporary)
ConfigSet_MEDIA_PLAYLISTS() {
  ConfigSet TEMP DRB_MEDIA_PLAYLISTS "$1"
}

# --------------- Special Config Files -----------------------

declare -rg FILE_ABBR="${DRB_DATA:-.}/media-fixtitle-abbr.shdata"
declare -rg FILE_FILLER="${DRB_DATA:-.}/media-fixtitle-filler.shdata"
declare -rg FILE_PATTERNS="${DRB_DATA:-.}/media-fixtitle-patterns.shdata"
declare -rg FILE_DELETE="${DRB_DATA:-.}/media-fixtitle-delete.shdata"
declare -rg FILE_TAGS="${DRB_DATA:-.}/media-fixtags-tagfixes.shdata"
declare -rg FILE_AUTOTAGS="${DRB_DATA:-.}/media-fixtags-autotags.shdata"

# Reads a one-entry-per-line data file into an array, skipping blank lines and # comments
# + $1 = The name of the array to fill
# + $2 = The data file
ReadDataFile() {
  local -n _lines="$1"
  readarray -t _lines < <(grep -Ev '^[[:space:]]*(#|$)' "$2")
}

# The data files are Bash scripts that assign one variable: a list (NAME=( ... )) or a dictionary (declare -A NAME=( ... )).
# Files in the old format (one entry per line, or the bare ( ... ) of a dictionary) are converted on first read.

# Single-quotes a value for a data file
# + $1 = The value
# - stdout = The value in single quotes ('\'' for each ')
QuoteDataValue() {
  local q="'\''"
  printf "'%s'" "${1//\'/$q}"
}

# Tells whether a data file is in the old format: no line assigns the variable
# + $1 = The data file
# + $2 = The variable name
# - Return 0 = old format, 1 = new format
IsOldDataFile() {
  ! grep -Eq "^[[:space:]]*(declare[[:space:]]+-A[[:space:]]+)?$2=\\(" "$1"
}

# Converts an old data file to the new format. The original stays as FILE.old (an existing FILE.old is kept).
# + $1 = The data file
# + $2 = The variable name
# + $3 = list or dict
# - Return 0 = converted (or already new), 1 = failed (logged)
ConvertDataFile() {
  local file="$1" name="$2" kind="$3"
  IsOldDataFile "$file" "$name" || return 0

  local tmp line
  tmp="$(mktemp -p "$(dirname "$file")" .convert.XXXXXX 2>/dev/null)" || \
    { LogError "Cannot convert $file to the new format: its folder cannot be written"; return 1; }

  if [[ $kind == list ]]; then
    local open=false
    while IFS= read -r line || [[ $line ]]; do
      if [[ $line =~ ^[[:space:]]*(#|$) ]]; then
        if $open; then
          [[ $line =~ ^[[:space:]]*$ ]] && echo || echo "  ${line#"${line%%[![:space:]]*}"}"
        else
          echo "$line"
        fi
      else
        $open || { echo "$name=("; open=true; }
        echo "  $(QuoteDataValue "$line")"
      fi
    done < "$file" > "$tmp"
    $open || echo "$name=(" >> "$tmp"
    echo ")" >> "$tmp"
  else
    local -A _check
    eval "_check=$(grep -Ev '^[[:space:]]*#' "$file")" 2>/dev/null || { /bin/rm -f "$tmp"; return 1; }
    local done=false
    while IFS= read -r line || [[ $line ]]; do
      if ! $done && [[ $line =~ ^[[:space:]]*\( ]]; then
        echo "declare -A $name=(${line#*\(}"
        done=true
      else
        echo "$line"
      fi
    done < "$file" > "$tmp"
    # No ( line: a file of only comments (or nothing) is an empty dictionary
    $done || printf '%s\n' "declare -A $name=(" ")" >> "$tmp"
  fi

  if [[ ! -w "$file" ]]; then
    /bin/rm -f "$tmp"
    LogError "Cannot convert $file to the new format: it cannot be written"
    return 1
  fi
  if [[ ! -e "$file.old" ]] && ! cp -p "$file" "$file.old" 2>/dev/null; then
    /bin/rm -f "$tmp"
    LogError "Cannot convert $file to the new format: cannot write $file.old"
    return 1
  fi
  # Written in place, not moved over it: a link stays a link, and the owner, group and mode stay the same
  if ! cat "$tmp" > "$file" 2>/dev/null; then
    /bin/rm -f "$tmp"
    LogError "Cannot convert $file to the new format (the original is $file.old)"
    return 1
  fi
  /bin/rm -f "$tmp"
  # stderr: a conversion must not end up in the output of a command substitution
  Log "Data file converted to the new format: $file (the original is $file.old)" >&2
}

# Reads a list data file (NAME=( ... )) into an array. An old file is converted first.
# + $1 = The data file
# + $2 = The variable name in the file
# + $3 = The name of the array to fill
# - Return 0 = OK, 1 = not found, 2 = cannot be read, 3 = not a valid list
ReadDataList() {
  local _file="$1" _name="$2"
  local -n _list="$3"
  [[ -f "$_file" ]] || { LogError "Configuration file not found: $_file"; return 1; }
  [[ -r "$_file" ]] || { LogError "Configuration file cannot be read: $_file"; return 2; }

  if IsOldDataFile "$_file" "$_name" && ! ConvertDataFile "$_file" "$_name" list; then
    ReadDataFile _list "$_file"
    return 0
  fi

  _ReadDataVar "$_file" "$_name" a _list || { LogError "Configuration file is not a valid list: $_file"; return 3; }
}

# Reads a dictionary data file (declare -A NAME=( ... )) into an associative array. An old file is converted first.
# + $1 = The data file
# + $2 = The variable name in the file
# + $3 = The name of the associative array to fill
# - Return 0 = OK, 1 = not found, 2 = cannot be read, 3 = not a valid associative array
ReadDataDict() {
  local _file="$1" _name="$2"
  local -n _dict="$3"
  [[ -f "$_file" ]] || { LogError "Configuration file not found: $_file"; return 1; }
  [[ -r "$_file" ]] || { LogError "Configuration file cannot be read: $_file"; return 2; }

  if IsOldDataFile "$_file" "$_name" && ! ConvertDataFile "$_file" "$_name" dict; then
    # Not converted: read it the old way
    local -A _old
    eval "_old=$(grep -Ev '^[[:space:]]*#' "$_file")" 2>/dev/null || return 3
    local _k
    _dict=()
    for _k in "${!_old[@]}"; do _dict["$_k"]="${_old[$_k]}"; done
    return 0
  fi

  _ReadDataVar "$_file" "$_name" A _dict
}

# Sources a data file in a subshell and copies its variable to the caller. Nothing else in the file can touch the caller.
# + $1 = The data file
# + $2 = The variable name in the file
# + $3 = a (list) or A (dictionary)
# + $4 = The name of the array to fill
# - Return 0 = OK, 3 = the file failed or the variable isn't that kind of array
_ReadDataVar() {
  local _f="$1" _n="$2" _kind="$3"
  local -n _target="$4"
  local _decl
  _decl="$(bash -c 'source "$1" >/dev/null 2>&1 </dev/null || exit 3; declare -p "$2" 2>/dev/null' _ "$_f" "$_n")" || return 3
  [[ $_decl == "declare -$_kind"*" $_n=("* || $_decl == "declare -$_kind"*" $_n=()" ]] || return 3
  local -$_kind _copy
  eval "_copy=${_decl#*$_n=}"
  _target=()
  local _k
  for _k in "${!_copy[@]}"; do _target["$_k"]="${_copy[$_k]}"; done
}

# Writes a list data file: the comment lines of the current file on top, then NAME=( one quoted entry per line )
# + $1 = The data file
# + $2 = The variable name
# + $3 = The name of the array to write
WriteDataList() {
  local file="$1" name="$2"
  local -n _entries="$3"
  local text entry
  [[ -f "$file" ]] && text="$(grep -E '^[[:space:]]*#' "$file")"
  {
    [[ $text ]] && printf '%s\n' "$text"
    echo "$name=("
    for entry in "${_entries[@]}"; do echo "  $(QuoteDataValue "$entry")"; done
    echo ")"
  } > "$file"
}

# Common capitalized initialisms used in media filenames
# The data file assigns the list: abbr=( 'HD' ... ). Lines starting with # are comments
# Abbreviations should be capitalized exactly how you want to see them (e.g TX for Texas)
ConfigFile_ABBR() {
  local -n _out="$1"
  ReadDataList "$FILE_ABBR" abbr _out || return
}

# Filler words are words like: a, in, to, it
# If you prefer having every word capitalized, then don't include any filler words
ConfigFile_FILLER() {
  local -n _out="$1"
  ReadDataList "$FILE_FILLER" filler _out || return
}

# Trim patterns are extended regular expressions. All text matching any of these patters is removed from the title only (not tags)
# TRIMPATTERNS is not a read-only value because the user can supplement it via cli parameters.
ConfigFile_PATTERNS() {
  local -n _out="$1"
  ReadDataList "$FILE_PATTERNS" patterns _out || return
}

# DELETEPATTERNS is a collection of regexes run (grep'd) on the full filename.
# Any filename that matches one of these patterns gets marked for deletion
ConfigFile_DELETE() {
  local -n _out="$1"
  ReadDataList "$FILE_DELETE" delete _out || return

  # A pattern that matches an empty string (e.g. "()" or ".*") matches every file name. Drop it.
  local i
  for i in "${!_out[@]}"; do
    if grep -Eq -- "${_out[$i]}" <<< ""; then
      LogError "Ignoring deletion pattern that would match every file: ${_out[$i]}"
      unset "_out[$i]"
    fi
  done
  _out=("${_out[@]}")
}

# Dictionary of patterns of often mistaken tags to their proper tag name
# + $1 = The name of an associative array (declare -A) to load the tag fixes into
# The file declares the dictionary: declare -A tagfixes=( [regex]='replacement' ... ). Lines starting with # are comments.
ConfigFile_TAGFIXES() {
  local -n _out="$1"

  if [ ! -f "$FILE_TAGS" ]; then
    LogVerbose "Tag Fixes file does not exist. Creating default..."
    printf '%s\n' "# Set of replacement patterns used to normalize media tags." "declare -A tagfixes=(" "  [favorite]='fav'" ")" > "$FILE_TAGS"
  fi

  local -i rc
  ReadDataDict "$FILE_TAGS" tagfixes _out; rc=$?
  (( rc == 3 )) && LogError "Tag Fixes file is not a valid associative array: $FILE_TAGS"
  (( rc )) && return 1
  LogVerbose "Tag Fixes: ${#_out[@]}"
}

# Dictionary of title patterns to tags: a file whose title matches a key gets the value added to its tags
# + $1 = The name of an associative array (declare -A) to load the autotags into
# The file declares the dictionary: declare -A autotags=( [regex]='tag' ... )
#   Matching ignores case. Lines starting with # are comments.
ConfigFile_AUTOTAGS() {
  local -n _out="$1"

  if [ ! -f "$FILE_AUTOTAGS" ]; then
    LogVerbose "Autotags file does not exist. Creating default..."
    printf '%s\n' "# Set of words or regex patterns that, if found in a media title, add the tag given as the value." "declare -A autotags=(" ")" > "$FILE_AUTOTAGS"
  fi

  local -i rc
  ReadDataDict "$FILE_AUTOTAGS" autotags _out; rc=$?
  (( rc == 3 )) && LogError "Autotags file is not a valid associative array: $FILE_AUTOTAGS"
  (( rc )) && return 1
  LogVerbose "Autotags: ${#_out[@]}"
}

# ---------------------- Initialize ---------------------------

SourceMediaConfigFile
