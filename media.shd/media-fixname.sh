#!/bin/bash

source "${DRB_LIB:-/usr/local/lib}/drbash.sh"
source "$DRB_MEDIA_LIB/media-props.sh"

# Do not rely on $0 for multiple reasons:
# 1. It doesn't exist in all cases (just trust me on this one)
# 2. It may reflect the name of symlinks to the command which may differ from what is intended or desired.
# 3. If the file is sourced $0 will be the function name.
declare -r APPNAME="media-fixname"

# The title and the tags are fixed together, on purpose: one new name, one question, one rename. If either part fails,
#   the file fails and keeps its name. Two scripts could leave a file half done, and asked everything twice.

PrintHelp () {
  tabs 4
  Log
  Log "Normalizes the names of media files: the title and the tags, including automatic resolution tagging.
  Each file gets one new name and one question. If the title or the tags can't be fixed, the file keeps its name.
  This tool does not recurse through subdirectories.
  This tool is intended to be one step in a pipeline of automated media file processing."
  Log
  Log "$(Header "Concept:") This utility is only intended to operate on media files named according to the following convention:"
  LogTable "\t<title> [<tags>].<ext>
    \tWhere:
    \t\t<tags> = <media_attributes> <resolution>
    \t\t<media_attributes> = Whatever you define
    \t\t<resolution> = Exactly one of: 240p, 360p, 480p, 720p, 1080p, 2k, 4k, 6k, 8k"
  Log "Example: 12 Angry Men [classic.movie 2.rank court.drama bob.favorite 720p].mp4"
  Log
  Log "$(Header "Usage:") $APPNAME [OPTION...] [FILE...]"
  Log
  Log "$(Header "OPTION")\t(optional; do not combine)"
  LogTable "\t-h\tDisplay this help text.
    \t-s\tSimulate what would be done in a real run (implies -v).
    \t-v\tVerbose output.
    \t-vv\tEquivalent to -s.
    \t-r\tReevaluate the resolution tags of all files.
    \t-y\tUnattended mode: rename without asking. Deletions still ask.
    \t-st\tDeveloper testing mode."
  Log
  LogTable "$(Header "FILE")\t(optional) One or more files or glob pattern to process. They can be in other directories.
    \tIf not specified, all media files in the current directory will be processed."
  Log
  LogHeader "Title Normalization:"
  LogTable "\t* Replaces '-' in titles with space if title contains no natural spaces.
    \t* Replaces all occurances of '+' and '_' in the title with spaces.
    \t* Capitalizes the first letter of every word in the title.
    \t* Capitalizes certain common initialisms in the title.
    \t* Lower-cases certain common words in the title (e.g: a, or, the, etc).
    \t* Reduces multiple sequential space characters to just one space character."
  Log
  LogHeader "Tag Normalization:"
  LogTable "\t* Ensures all tags are lower-case.
    \t* Adds the autotags whose pattern is found in the (normalized) title.
    \t* Normalizes abbreviated tags, and removes duplicate tags.
    \t* Adds the resolution, as the last tag, if there isn't one.
    \t* Any text after the close bracket will be removed."
  Log
  LogHeader "Return Codes:"
  LogTable "\t0\tSuccess
    \t1\tOne or more files failed, or an invalid command-line parameter was supplied
    \t2\tThe user quit
    \t99\tCoding error; failed sanity check. File a bug report."
  Log
  Log "$(Header "Removal Expressions:") (source: $FILE_PATTERNS):"
  if [ -r "$FILE_PATTERNS" ]; then
    ReadDataList "$FILE_PATTERNS" patterns patterns
    Log "\t(Any text matching the following expresions will be removed from the title portion of the file name)"
    for p in "${patterns[@]}"; do
      # Log -n "\t"
      LogLiteral "    > $p"
    done
    Log
    unset patterns
  else
    Log "\t$(ColorText YELLOW ">> File does not exist or is not readable <<")"
  fi

  Log "$(Header "Abbreviations:") (source: $FILE_ABBR):"
  if [ -r "$FILE_ABBR" ]; then
    ReadDataList "$FILE_ABBR" abbr abbr
    Log "\t(To be capitalized exactly as shown)"
    Log "\t> $(ColorText LBLUE "${abbr[*]}")\n"
    unset abbr
  else
    Log "\t$(ColorText YELLOW ">> File does not exist or is not readable <<")"
  fi
  
  Log "$(Header "Filler Words:") (source: $FILE_FILLER):"
  if [ -r "$FILE_FILLER" ]; then
    ReadDataList "$FILE_FILLER" filler filler
    Log "\t(These words will be set to lower-case)"
    Log "\t> $(ColorText LPURPLE "${filler[*]}")\n"
    unset filler
  else
    Log "\t$(ColorText YELLOW ">> File does not exist or is not readable <<")"
  fi

  Log "$(ColorText RED "File Deletion:") (source: $FILE_DELETE):"
  Log "\tAt the end of the run, you will prompted to confirm whether you want to delete certain temporary or possibly duplicate files in the directory. 
  \tAll files matching any of these patterns will be marked for deletion:"
  if [ -r "$FILE_DELETE" ]; then
    ReadDataList "$FILE_DELETE" delete deletes
    for d in "${deletes[@]}"; do
      Log -n "\t"
      LogLiteral "> $d"
    done
    unset deletes
  else
    Log "\t$(ColorText YELLOW ">> File does not exist or is not readable <<")"
  fi
  

  Log
  Log "$(Header "Tag Fixes:") (source: $FILE_TAGS):"
  LogTable "\tAssociative array of extended regular expressions to match with tags (key)
    \tand values to replace them with (value)
    \tTest with: sed -E s/key/value/
    \tEach fix runs on one tag at a time, with a space on both sides of it.
    \tDuplicate tags are removed after the fixes run.
    \tThe file is Bash: it declares the associative array tagfixes. For example:
    \tdeclare -A tagfixes=(
    \t  ['(^|\\s)favourite(\\s|$)']='\\\\1fav\\\\2'
    \t  [scifi]='sci.fi'
    \t)"
  Log
  Log "$(Header "Autotags:") (source: $FILE_AUTOTAGS):"
  LogTable "\tAssociative array of extended regular expressions to look for in the title (key)
    \tand the tag to add when one is found (value). Matching ignores case.
    \tAutotags are added before the tag fixes run, so the fixes apply to them too.
    \tThe file is Bash: it declares the associative array autotags. For example:
    \tdeclare -A autotags=(
    \t  ['star ?trek']='scifi'
    \t  ['\\\\blive\\\\b']='concert'
    \t)"
  Log
  Log "Note: Set the DRB_DATA environment variable to the desired path of the preceding data files."
  Log
  Log "$(Header "Usage Examples:")"
  Log "\tTo process every media file in the current directory with verbose logging, do:
  \t\t$(ColorText LGREEN "$APPNAME -v")
  \tProcess only files with mp4 extension, tag their resolutions again, and don't ask:
  \t\t$(ColorText LGREEN "$APPNAME -r -y *.mp4")"
  Log
}

# Checks whether a file is a duplicate or other junk, per the deletion patterns (DELETEPATTERNS)
# +$1 = file name
# -retVal = 0 if the file name, with or without its extension, matches a deletion pattern
MatchesDeletePattern() {
  local file="$1"
  local filename="${file%.*}"
  local dPattern

  for dPattern in "${DELETEPATTERNS[@]}"; do
    if grep -Eiq -- "$dPattern" <<< "$file" || grep -Eiq -- "$dPattern" <<< "$filename"; then
      return 0
    fi
  done
  return 1
}

# Applies static normalization rules to a title
# +$1 = title
# -stdout = Normalized title
NormalizeTitle() {
  local title="$1"

  # Perform the requested deletions
  local newTitle="$title"
  local -r d=$'\x1f'   # sed delimiter: unit separator never appears in a pattern, so patterns can use | and /
  for pattern in "${TRIMPATTERNS[@]}"; do
    newTitle="$(sed -E "s${d}${pattern}${d}${d}ig" <<< "$newTitle")"
  done

  # Sanity check
  if [ -z "$newTitle" ]; then
    LogVerboseError "WARN: Requested deletions removed entire title. Undoing deletions and proceeding with normalization"
    newTitle="$title"
  fi

  # Force title to all lower-case
  newTitle="${newTitle,,}"

  
  # Replace '-' in titles with space if title contains no natural spaces.
  if [[ ! "$newTitle" =~ [^[:space:]][[:space:]]+[^[:space:]] ]]; then
    newTitle="${newTitle//-/ }"
  fi

  
  # Replace any + or _ chars with spaces & remove multiple spaces
  newTitle="$(echo "$newTitle" | sed -E 's/([+_]|\s+)/ /g' | sed -E 's/\s$//g')"

  
  # Capitalize the first letter of every word
  #   For some obnoxious reason, \b thinks that apostrophes are not a part of words and underscores are!
  #   So the second sed statement is a fix for that bug.
  newTitle="$(echo "$newTitle" | sed -E 's/\b(.)/\u\1/g' | sed -E "s/'(.)/'\l\1/g")"

  # Capitalize certain common initialisms
  for capital in "${ABBREVIATIONS[@]}"; do
    newTitle="$(echo "$newTitle" | sed "s/\b$capital\b/$capital/ig")"
  done

  
  # Enforce lower-case for certain words 
  for lower in "${FILLERWORDS[@]}"; do
    newTitle="$(echo "$newTitle" | sed "s/\b$lower\b/$lower/ig")"
  done

  # Capitalize the first word of every title
  newTitle="$(echo "$newTitle" | sed -E 's/^(.)/\u\1/')"

  
  echo -n "$newTitle"
}

# Applies the tag fixes to each tag on its own, then removes duplicate tags (the first one stays).
# Each tag gets a space on both sides while the fixes run, so a rule can mark a whole tag with
#   (^|\s)...(\s|$) or with \s...\s. A rule can't match across two tags.
# A fix that puts a space in a tag splits it into two tags.
# +$1 = tags, separated by spaces
# -stdout = fixed tags, separated by single spaces
FixTagList() {
  local fixed
  fixed="$(tr -s '[:space:]' '\n' <<< "$1" | sed 's/.*/ & /')"
  if (( ${#TAGFIX_SED[@]} )); then
    fixed="$(sed -E "${TAGFIX_SED[@]}" <<< "$fixed")" || return 1
  fi
  tr -s '[:space:]' '\n' <<< "$fixed" | awk 'NF && !seen[$0]++' | paste -sd' '
}

# Lists the tags to add because a pattern in AUTOTAGS was found in the title. Matching ignores case.
# +$1 = title
# -stdout = tags to add, separated by spaces
AutoTags() {
  local title="$1" pattern restore
  local -a found=()
  restore="$(shopt -p nocasematch)"
  shopt -s nocasematch
  for pattern in "${!AUTOTAGS[@]}"; do
    [[ "$title" =~ $pattern ]] && found+=("${AUTOTAGS[$pattern]}")
  done
  eval "$restore"
  local IFS=' '
  echo -n "${found[*]}"
}

# A resolution tag: a whole tag such as 720p, 1080p60 or 4k, but not 4kids
declare -r REZ_TAG='^([0-9]{3,4}p[0-9]{0,3}|[2468]k)$'

# Adds tags to a tag list, before the resolution tag if the list ends with one (the resolution stays last)
# +$1 = tags, separated by spaces
# +$2 = tags to add, separated by spaces
# -stdout = combined tags
AddTags() {
  local tags="$1" add="$2" last="${1##* }"
  if [[ "$last" =~ $REZ_TAG ]]; then
    [[ "$tags" == *" "* ]] && echo -n "${tags% *} $add $last" || echo -n "$add $last"
  else
    echo -n "${tags:+$tags }$add"
  fi
}

# If tag list does not contain the file resolution,
#   this method will add it, as the last tag.
# With the override flag, it replaces the resolution tags that are there.
# +$1 = file name
# +$2 = tags list
# +$3 = override flag (any value)
# -stdout = tags array with resolution
EnsureRezTag() {
  local filename="$1"
  local tags="$2"
  local override="$3"
  
  local IFS=$' \t\n' tag rez
  local -a words others=()
  read -ra words <<< "$tags"
  for tag in "${words[@]}"; do
    [[ "$tag" =~ $REZ_TAG ]] || others+=("$tag")
  done

  if (( ${#others[@]} < ${#words[@]} )) && [ -z "$override" ]; then
    echo -n "$tags"
    return 0
  fi

  rez="$(GetResolution "$filename")" || return
  others+=("$rez")
  echo -n "${others[*]}"
}

# Applies the autotags, the tag fixes and the resolution tag
# +$1 = file name (with its path, to read the resolution)
# +$2 = title
# +$3 = tags, separated by spaces
# -stdout = Normalized tags
NormalizeTags() {
  local file="$1" title="$2" tags="$3" autotags

  # Add tags for patterns found in the title. Before the fixes, so they apply to these too.
  autotags="$(AutoTags "$title")"
  [ "$autotags" ] && tags="$(AddTags "$tags" "$autotags")"

  # Perform tag substitutions and remove duplicate tags
  if [ "$tags" ]; then
    tags="$(FixTagList "$tags")" || { LogErrorTee "ERROR: Tag fixes failed on: $file"; return 1; }
  fi

  # Add a resolution tag if one doesn't already exist
  tags="$(EnsureRezTag "$file" "$tags" "$rezOverride")" && [ "$tags" ] ||
    { LogErrorTee "ERROR: Cannot read the resolution of: $file"; return 1; }

  echo -n "$tags"
}

# Puts a file name together, without duplicated spaces
# +$1 = title
# +$2 = tags
# +$3 = file extension
JoinName() {
  echo -n "$1${2:+ [$2]}.${3:-mp4}" | sed -E 's/\s+/ /g; s/(^\s+|\s+$)//g'
}

# Works out the new name of a file: title and tags. Fails if either of them fails.
# +$1 = file name (with or without a path)
# -stdout = Normalized file name (without the path)
NormalizeName() {
  local file="$1"
  local title tags fileExt newTitle newTags
  if ! SplitMediaName "${file##*/}" title tags fileExt; then
    LogErrorTee "$(ColorText RED "ERROR: Invalid file name: $file")
    The only square braces permitted in file names are the ones around the tags.
    Manual intervention required to remove extra square braces!"
    return 1
  fi

  LogDebugError "\nFile  = $file"
  LogDebugError "Title = $title"
  LogDebugError "Tags  = $tags"
  LogDebugError "Ext   = $fileExt"

  newTitle="$(NormalizeTitle "$title")" && [ "$newTitle" ] || return 1
  newTags="$(NormalizeTags "$file" "$newTitle" "$tags")" || return 1
  JoinName "$newTitle" "$newTags" "$fileExt"
}

ReadConfig() {
  # Common capitalized initialisms used in media filenames
  # Data files contain only one ewntry per line
  # Abbreviations should be capitalized exactly how you want to see them (e.g TX for Texas)
  ConfigFile_ABBR ABBREVIATIONS; declare -gra ABBREVIATIONS
  
  # Filler words are words like: a, in, to, it
  # If you prefer having every word capitalized, then don't include any filler words
  ConfigFile_FILLER FILLERWORDS; declare -gra FILLERWORDS
  
  # Trim patterns are extended regular expressions. All text matching any of these patters is removed from the title only (not tags)
  ConfigFile_PATTERNS TRIMPATTERNS; declare -gra TRIMPATTERNS 
  
  # DELETEPATTERNS is a collection of regexes run (grep'd) on the full filename.
  # Any filename that matches one of these patterns gets marked for deletion
  ConfigFile_DELETE DELETEPATTERNS; declare -gra DELETEPATTERNS

  # Load the tagfixes data file
  declare -gA TAGFIXES    # -g: NormalizeTags() uses it after this function returns
  ConfigFile_TAGFIXES TAGFIXES || exit 1    # Without them, every file would get only half of its new name
  LogVerbose "TagFixes: ${#TAGFIXES[@]}"

  # Load the autotags data file. A pattern bash can't compile is reported and left out.
  declare -gA AUTOTAGS
  ConfigFile_AUTOTAGS AUTOTAGS || exit 1
  local pattern
  local -i rc
  for pattern in "${!AUTOTAGS[@]}"; do
    rc=0
    [[ "" =~ $pattern ]] || rc=$?    # Inside || so a non-match (1) doesn't set off the ERR trap; 2 = bad regex
    if (( rc == 2 )); then
      LogError "Ignoring autotag that isn't a valid regex: [$pattern]='${AUTOTAGS[$pattern]}'"
      unset 'AUTOTAGS[$pattern]'
    fi
  done

  # Turn the fixes into one sed script, so each file needs one sed run instead of one per fix.
  # A fix sed rejects is reported and left out, rather than failing every file.
  declare -ga TAGFIX_SED=()
  local tag
  for tag in "${!TAGFIXES[@]}"; do
    if sed -E "s/$tag/${TAGFIXES[$tag]}/g" </dev/null 2>/dev/null; then
      TAGFIX_SED+=(-e "s/$tag/${TAGFIXES[$tag]}/g")
    else
      LogError "Ignoring tag fix that sed rejects: [$tag]='${TAGFIXES[$tag]}'"
    fi
  done
}

# deleteFiles is a collection of the files marked for deletion.
# This way, we can do all of the renames first and then bug the user for 
#   confirmation of the deletions at the end 
#   so they have time to go grab a mug of coffee while the renames run
declare -a deleteFiles=()

# targetFiles is an array of file names specified on the command line that overrides 
#   the default behavior of acting on the entire repository directory.
declare -a targetFiles=()

declare testMode='' rezOverride='' unattended=''

ParseCLI() {
  # Parse command line args
  for p in "$@"; do
    case "$p" in
      -h | --help | \?)
        PrintHelp; exit 0 ;;
      -st)
        LogEnableDebug
        testMode=1 ;;
      -s)
        LogEnableDebug ;;
      -r)
        rezOverride=1 ;;
      -y)
        unattended=1 ;;
      -v | -vv | -q)
        ;; # Handled by drbash.sh
      -*)
        LogError "ERROR: Option not recognized: $p"
        exit 1 ;;
      *)
        targetFiles+=("$p") ;;
    esac
  done
  
  # You can't shut me up that easily!
  if LogQuietEnabled; then
    unset QUIET
    LogError "Quiet mode is not supported!"
    exit 1
  fi
  
  [ "$rezOverride" ] && Log "Overriding resolution tags on all files."
  LogDebug "Simulation Mode: No changes will be written to disk."
}

# Lists the word lists and patterns, for the verbose and debug modes. Run it after ReadConfig.
LogConfig() {
  # Reminder: "${arr[*]}"  <-- Serialization
  #           "${arr[@]}"  <-- Iteration
  LogDebug "Abbreviations: ${ABBREVIATIONS[*]}"
  LogDebug "Filler Words:  ${FILLERWORDS[*]}"
  
  if LogVerboseEnabled; then
    LogVerbose "Patterns to remove:"
    for p in "${TRIMPATTERNS[@]}"; do
      printf '\t%s\n' "$p"  # Don't monkey with this!
    done
    unset p
  fi
}

# Get the set of files to act on
declare -a fileSet

BuildTargetList() {
  if [ "$testMode" ]; then
    # The sed part removes the leading ./ from the filename
    readarray -t fileSet < <(find . -maxdepth 1 -type f -name '=*' | sed 's/^\.\///')
    LogDebug "--- Running in Testing Mode ---"
  elif (( ${#targetFiles[@]} )); then
    fileSet=("${targetFiles[@]}")
  else
    readarray -t fileSet < <(find . -maxdepth 1 -type f | sed 's/^\.\///')
  fi

  LogVerbose "Found ${#fileSet[@]} files..."

  if (( ${#fileSet[@]} > 100 )) && [ ! "$unattended" ]; then
    local -l cont
    Log "Target file count: ${#fileSet[@]}"
    read -n1 -t10 -p "Are you sure you want to continue [Y/n] (10s)? " cont; echo
    [ "$cont" == 'n' ] && exit 2
  fi
  return 0
}

declare -i renameCount=0 deleteCount=0 quit=0

# Gives one file its new name (title and tags), after one question
# +$1 = file name
# +$2 = index in fileSet
# -retVal = 0 if the file was renamed or skipped, 1 if it failed
FixName() {
  local filename="$1" newName newFile
  local dir="" base="${1##*/}"
  local -i fileIndex="$2"
  [[ "$filename" == */* ]] && dir="${filename%/*}/"

  # There are some files we need to ignore
  [ -e "$filename" ] || { LogError "File does not exist: $filename"; return 1; }
  [ ${#base} -lt 5 ] && return 0

  # Junk files are queued for deletion at the end of the run instead of renamed.
  if MatchesDeletePattern "$base"; then
    LogVerboseError "$(ColorText LRED "Flagging $filename for deletion.")"
    deleteFiles+=("$filename")
    return 0
  fi

  # Only media files are renamed (DRB_MEDIA_EXTS). Junk files above are deleted whatever their extension.
  if ! IsMediaFile "$base"; then
    LogVerbose "Skipping (not a media file): $filename"
    return 0
  fi

  newName="$(NormalizeName "$filename")" || return 1    # NormalizeName() already said why
  [ "$newName" ] || { LogError "Internal Error: NormalizeName() returned a null filename!"; exit 99; }
  newFile="$dir$newName"

  LogDebug -l "Cur file name = $filename"
  LogDebug -l "New file name = $newFile"

  if [[ "$newName" == "$base" ]]; then
    Log -n '.'
    return 0
  fi

  local fileOpText="\nRename: ${filename}\n$(printf "%3d%%" $(( fileIndex * 100 / ${#fileSet[@]} ))) => $(ColorText LPURPLE "$newName")"
  Log "$fileOpText"
  LogDebugEnabled && return 0     # Simulation: say it, don't ask, don't do it

  if [ ! "$unattended" ]; then
    local -l choice
    read -n1 -p "Perform this file operation [YES/No/All/Edit/Quit]? " choice; echo
    case "$choice" in
      n)
        return 0 ;;
      a)
        unattended=1 ;;
      e)
        newFile="$(EditFilename "$newFile")" || return 0    # Cancelled (no name, or no change). Defined in input.sh
        newFile="${newFile#./}"
        [[ "$newFile" == "$filename" ]] && return 0 ;;
      q)
        quit=1
        return 0 ;;
    esac
  fi

  # Get down to business
  Journal "$fileOpText"

  # Never overwrite another file: two names that normalize the same are usually duplicates, and need a person.
  # A rename that only changes case is fine on a case-insensitive file system (see NameTaken).
  if NameTaken "$filename" "$newFile"; then
    LogError "Not renamed, because another file already has the new name (duplicate?): $filename"
    return 1
  fi

  # At long last... DO SOMETHING!
  Run mv "$filename" "$newFile" || return 1
  (( ++renameCount ))
}

DeleteFiles() {
  # Delete all of the files pending deletion
  # Always prompt for confirmation, even if they chose "all" previously
  # Do these last so that the renames can run unattended
  local deleteFile
  for file in "${deleteFiles[@]}"; do
    if LogDebugEnabled; then    # Simulation: say it, don't ask, don't do it
      Log "Would delete: $file"
      continue
    fi
    if [[ -f "$file" ]]; then
      fileOpText="Delete duplicate or extraneous media file: $file"
      read -n1 -p "$(ColorText LRED "$fileOpText") [Y/n/q]? " deleteFile; echo
      case ${deleteFile,,} in
        n)
          continue ;;
        q)
          break ;;
      esac
        
      Journal "$fileOpText" 
      Run rm "$file"
      [ $? == 0 ] && (( ++deleteCount ))
    fi
  done
}

PrintSummary() {
  local file
  Log "\nFiles renamed: $renameCount"
  Log "Files deleted: $deleteCount"
  Log "Files failed: ${#errorFiles[@]}"
  for file in "${errorFiles[@]}"; do
    LogError "Processing failed for: $file"
  done
}

# Begin script execution
if ! IsSourced; then

  # --- Setup ---
  ParseCLI "$@"
  Require libimage-exiftool-perl
  ReadConfig
  LogConfig
  BuildTargetList
  
  # --- File Loop ---
  declare -a errorFiles=()
  for (( fileIndex=0; fileIndex < ${#fileSet[@]} && ! quit; fileIndex++ )); do 
    currFile="${fileSet[$fileIndex]}"
    LogVerbose "Processing: $currFile"
    FixName "$currFile" $fileIndex || errorFiles+=("$currFile")
  done
  
  (( quit )) || DeleteFiles
  
  # --- Wrap Up ---
  PrintSummary

  (( quit )) && exit 2     # An error, so that the workflow pipeline knows to stop
  (( ${#errorFiles[@]} == 0 ))
  exit
fi
