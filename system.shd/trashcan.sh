#!/bin/bash

source "${DRB_LIB:-/usr/local/lib}/drbash.sh" 

Require "trash-cli"

declare -r APPNAME="trashcan"
declare -r APPVERSION="1.0"

Help() {
  tabs 4
  Log "Doing our best to provide an rm-like interface to the recycle / trash bin."
  Log
  Log "Usage: $APPNAME [FLAGS] FILE..."
  Log "       $APPNAME [FLAGS] [FILE...] --"
  Log
  Log "FLAGS:\t(optional) May be specified individually or run together or any combination."
  LogTable "\t-h\tPrint this help screen
  \t-f | -F\tForce: Don't ask before deleting what a search (-s) found
  \t-i | -I\tInteractive mode: Prompt before every removal
  \t-r | -R\tDelete directories, with everything in them. The same as rm -r (see notes)
  \t-s | -S\tSearch: Delete every FILE in the target path and in all directories below it (see notes)
  \t-d | -D\tRemove empty files and directories only (overrides -r)
  \t-v\tVerbose logging. Also asks before deleting each item that a search (-s) found
  \t-vv\tDebug/Simulation mode (implies -v): Additional verbosity.
  \t-q\tQuiet mode (overrides -v and -vv): Suppress all output.
  \t--\tRead more parameters (FLAGS and FILEs) from stdin. Must be the last parameter."
  Log
  Log "FILE\tOne or more filenames or a glob pattern with relative or absolute paths (e.g. media/*.mp4)"
  Log
  Log "Detailed Behavioral Description:"
  Log "* Default behavior:"
  Log "\t- FILE is matched only against the files and symbolic links in the target path. Directories need -r or -d. Only -s looks in the directories below."
  Log "\t- The target path is indicated by FILE. If FILE doesn't contain a path, the current directory (./) is assumed."
  Log "\t- FILE may be a name or a glob pattern. If something with that exact name exists, then it's a name, even if it looks like a pattern"
  Log "\t  (e.g. \"Movie [720p].mp4\")."
  Log "\t- FILE may be quoted or unquoted, but be careful as subtle differences may exist!"
  Log "\t- For example:"
  Log "\t    $APPNAME -s \"*.txt\"\tDeletes all .txt files here and in all directories below."
  Log "\t                !="
  Log "\t    $APPNAME -s *.txt"
  Log "\t  Without the quotes, the shell replaces *.txt before $APPNAME ever sees it:"
  Log "\t    - If there are .txt files here, you get a search for each of their names, but not for other .txt files in the directories below."
  Log "\t    - If there are none here, the pattern stays as it is, and you get the same search as with the quotes."
  Log "\t  ProTip: Shell parameter expansion is the stuff nightmares are made of. Avoid it by always enclosing patterns in quotes."
  Log "* Delete directories (-r):"
  Log "\t- This does the same as rm -r. Nothing is searched for: FILE is what it says, where it says."
  Log "\t- dir or dir/ deletes the directory and everything in it."
  Log "\t- dir/* deletes everything in the directory, but not the directory itself. Hidden files stay."
  Log "\t- dir/. and dir/.. are errors."
  Log "\t- If a quoted pattern (\"*.txt\") also matches files in the directories below, they stay, but you get to know how many there are."
  Log "* Search (-s):"
  Log "\t- FILE is a name (readme.txt or dir/readme.txt) or a quoted pattern (\"*.txt\" or \"dir/*.txt\")."
  Log "\t- Every file with that name is deleted, at every level below the target path. With -rs, directories with that name are deleted too."
  Log "\t- For example, this cleans up all of your projects: $APPNAME -rs node_modules"
  Log "\t- The search doesn't go into other filesystems that are mounted below the target path (e.g. cloud or network drives)."
  Log "\t- Before anything is deleted, you see how many were found, and you are asked:"
  Log "\t    Y = Delete all of them; n = Don't delete anything; v = Ask before deleting each one."
  Log "\t  -v goes straight to asking for each one. -f and -q don't ask."
  Log "* Remove empty files and directories (-d):"
  Log "\t- FILE is only deleted if it is empty: a file without contents, or a directory without anything in it (including hidden files)."
  Log "\t- If combined with -s, then this applies to every level below the target path: $APPNAME -ds \"dir/*\""
  Log "* Interactive mode:"
  Log "\t- Prompts for confirmation before every deletion and whenever there is possibly a choice to be made."
  Log "\t- Confirmation responses include y = Yes; n = No; a = All." 
  Log "\t- Responses are just one letter. Avoid the temptation to press <enter> as that could have unintended consequences."
  Log "\t- The letter in caps is the default if you make any other selection or none (by only pressing <enter>)."
  Log "\t- The default options are what will be chosen if you do not specify interactive mode."
  Log "\t- Note: If you reply with "a" (all), then interactive mode will be disabled for the remainder of the run."
  Log "* Verbose logging:"
  Log "\t- Displays a list of all files to be deleted (after resolving glob patterns). One per line."
  Log "\t- If -i is also specified, a confirmation prompt is included."
  Log "\t- If the file list is more than 50 items long, the list will be truncated with a notice of how many remain undisplayed."
  Log "* Debug/Simulation mode:"
  Log "\t- In addition to maximizing verbosity, simulation mode will prevent any changes to the file system from occurring."
  Log "\t- Instead of deleting files, a notice will be printed detailing the action would have been performed."
  Log "\t- That notice will start with a '>' character and what follows is literally what would be executed in the shell."
  Log "* FILE must be resolvable to real files or links to real files."
  Log "\tTherefore, paths starting with /dev, /proc, /sys, etc are invalid and will be ignored."
  Log "\t\"$APPNAME -r /\" isn't valid either. If you want to wipe out an entire filesystem, go fdisk yourself!"
  Log "* The force parameter (-f) only turns off the question after a search (-s)."
  Log "\t- The other effects of rm's -f have been integrated into the default behavior. Use the -i flag to override them."
  Log "* Regarding the other parameters accepted by rm that do not appear here:"
  Log "\t--one-file-system\tThis is always on when searching for FILE."
  Log "\t---no-preserve-root\tI don't see any compelling reason to implement this."
  Log "\t- Whatever remains is either already covered or excluded by the behaviors described above or it's just odds and ends."
  Log "\t\tNone of it looks like anything that will make or break usability, so consider them low-priority for inclusion here."
  Log "\t\t"Prompt on every third deletion" - What sort of madness is that even?!"
  Log "* To delete a FILE that begins with a hyphen, prefix it with a path, even if it's only ./ (e.g. ./-myfile)."
  Log "\tUnlike with rm, -- doesn't help here. In Dr. Bash, it always means: read more parameters from stdin."
  Log "* Reading parameters from stdin (--):"
  Log "\t- They are treated just like the ones on the command line, and are separated by spaces or line breaks."
  Log "\t- So a FILE with spaces or quotes in its name must be quoted. If a quote doesn't have a partner, nothing is deleted."
  Log "\t- If -i is also specified, you answer the prompts on the terminal, as usual."
  Log "\t- For example:"
  Log "\t    find . -name '*.bak' -printf '\"%p\"\\\\n' | $APPNAME --"
}

[ -z "$1" ] && { Help; exit 1; }

declare -a targetPatterns=()

ParseCLI() {
  local -a flags=()
  local -A named=()
  local p

  ParseParameters flags named targetPatterns "$@" || exit 1

  # Guessing what somebody meant is a bad idea in a program that deletes things
  if (( ${#named[@]} )); then
    LogError "Unknown parameter: ${!named[*]}. FLAGS don't take values."
    exit 1
  fi

  # Note: -v, -vv, and -q are handled by logging.sh
  for p in "${flags[@]}"; do
    case "$p" in
      h | help)
        Help
        exit 0 ;;
      version)
        Log "$APPNAME $APPVERSION"
        trash --version
        exit 0 ;;
      i | I)
        declare -g interactive=1 ;;
      r | R)
        declare -g recurse=1 ;;
      d | D)
        declare -g dir=1 ;;
      f | F)
        declare -g force=1 ;;
      s | S)
        declare -g search=1 ;;
      ??*)
        LogError "Unknown flag: --$p"
        exit 1 ;;
    esac
  done

  for p in "${targetPatterns[@]}"; do
    [ -z "$p" ] && { Help; exit 0; }
  done

  # The list of files used up stdin, so the answers have to come from the terminal
  if IsPipedDataParam "${@: -1}"; then
    if { : < /dev/tty; } 2>/dev/null; then
      exec < /dev/tty
    elif [[ "$interactive" == 1 ]]; then
      LogError "Interactive mode (-i) needs a terminal when the FILEs come from stdin (--)."
      exit 1
    fi
  fi

  LogVerbose "Flag.Interactive = ${interactive:-0}"
  LogVerbose "Flag.Recurse = ${recurse:-0}"
  LogVerbose "Flag.Search = ${search:-0}"
}

# Checks whether something can be trashed or deleted, without trying it.
# Trying is not harmless: when the move fails, trash leaves a copy in the trash and the original where it was.
# + $1 = File, directory, or symbolic link
# - stdout = If it can't be deleted, the reason why
# - Returns:  0  It can be deleted
#           1  It can't
# Note: Files made immutable with chattr +i are not detected.
CanDelete() {
  local -r target="$1"
  local dir
  dir="$(dirname -- "$target")"

  # Deleting changes the directory that a file is in, so the permissions of the file itself don't matter
  if [[ ! -w "$dir" || ! -x "$dir" ]]; then
    if findmnt -T "$dir" -O ro >/dev/null; then
      echo "the filesystem is read-only"
    else
      echo "you don't have write permission in $dir"
    fi
    return 1
  fi

  # Sticky directories (e.g. /tmp): anyone can write, but you can only delete what you own
  if [[ -k "$dir" && $EUID -ne 0 && ! -O "$dir" && "$(stat -c %u -- "$target")" -ne $EUID ]]; then
    echo "it belongs to someone else and $dir is a sticky directory"
    return 1
  fi

  # Moving a directory (unlike a file) also changes the directory itself
  if [[ -d "$target" && ! -L "$target" && ! -w "$target" ]]; then
    echo "you don't have write permission in it"
    return 1
  fi

  return 0
}

Delete() {
  local target="$1"
  [ -z "$target" ] && return 0

  # Handrails...
  inodeType=$(stat -c %F -- "$target")

  local reason
  if [ "$inodeType" ] && ! reason="$(CanDelete "$target")"; then
    LogError "Can't delete $target: $reason"
    return 1
  fi
  
  case "$inodeType" in
    "regular file"|"regular empty file"|"directory")
      if [ "$interactive" == 1 ]; then
        Log -n "Are you sure you want to recycle $inodeType $target [Y/n/a]? "
        read -n1 choice || choice=n; echo     # No more input isn't a yes
        case "${choice,,}" in
          n)
            return 2 ;;
          a)
            unset interactive ;;
        esac
      fi

      LogVerbose "Recycling $inodeType: $target\n"
      Run -u trash "$target" ;;
    "symbolic link")
      if [ "$interactive" == 1 ]; then
        Run -u /bin/rm -i "$target"
      else
        LogVerbose "$target is a symlink, deleting permanently.\n"
        Run -u /bin/rm -f "$target"
      fi ;;
    *)
      LogError "Error: Unsupported inode type: $inodeType – skipping $target"
      return 1 ;;
  esac
}

# Finds the files and directories that a FILE parameter stands for:
#   Without -s: The same as rm. A pattern means what the shell makes of it: matches in its directory, but no hidden ones.
#   With -s:    Everything with that name, or that matches that pattern, in its directory and all directories below it
# Directories need -r or -d. If something with that exact name exists, then it's a name, even if it looks like a pattern (e.g. "Movie [720p].mp4").
# + $1 = FILE
# - $targets = The list of files and directories
# - $searchDir = The directory that was searched (only with -s)
# - $moreBelow = Without -s: The number of files in the directories below that match the same pattern
# - Returns:  0  Success, also when there is nothing to delete
#           1  FILE isn't something that we delete
ResolveTargets() {
  local -r path="$1"
  local name folder exists=''
  name="$(basename -- "$path")"
  folder="$(dirname -- "$path")"
  folder="${folder%/}/"
  [[ "$folder" == [\!\(]* ]] && folder="./$folder"    # find would take it for an expression
  [[ -e "$folder$name" || -L "$folder$name" ]] && exists=1

  targets=()
  searchDir=""
  moreBelow=0

  LogVerboseError "path = $path"
  LogVerboseError "folder = $folder"
  LogVerboseError "name = $name"

  if [[ "$name" == . || "$name" == .. || "$name" == / ]] ||
     [[ ( $search || ( $recurse && ! $exists ) ) && "$(realpath -m -- "$folder")" == / ]]; then
    LogError "Can't delete $path: . and .. and / are off limits."
    return 1
  fi

  local -a types=(-type f,l)
  [[ $recurse || $dir ]] && types=(-type f,d,l)
  [[ $dir ]] && types+=(-empty)

  if [[ $search ]]; then
    searchDir="$folder"
    [[ $exists ]] && name="$(sed 's/[][\\*?]/\\&/g' <<< "$name")"     # Not a pattern, so find must take it literally
    # -xdev: Don't search other filesystems below the folder. A cloud drive mounted there takes minutes, and nobody asked to delete from it.
    mapfile -d '' -t targets < <(find "$folder" -mindepth 1 -xdev "${types[@]}" -name "$name" -print0)

  elif [[ $exists ]]; then
    mapfile -d '' -t targets < <(find "$folder$name" -maxdepth 0 "${types[@]}" -print0)

  else
    local -a hidden=()
    [[ "$name" == .* ]] || hidden=(! -name '.*')
    mapfile -d '' -t targets < <(find "$folder" -mindepth 1 -maxdepth 1 "${types[@]}" -name "$name" "${hidden[@]}" -print0)

    # -r "*.txt" isn't a search, but maybe it was meant to be one. Not for * and the like: they match everything.
    if [[ $recurse && "$name" == *[*?[]* && "$name" == *[^*?.]* ]] && ! LogQuietEnabled; then
      moreBelow="$(find "$folder" -mindepth 2 -xdev -type f,l -name "$name" -printf . 2>/dev/null | wc -c)"
    fi
  fi
  return 0
}

# Reminds the user that a search (-s) finds files in all directories below, and asks whether that's OK
# + $1 = FILE
# + $targets, $searchDir = See ResolveTargets
# - $interactive = 1 if the user wants to be asked for each file
# - Returns:  0  Go ahead
#           1  There was no answer
#           2  The user said no
ConfirmSearch() {
  LogQuietEnabled && return 0
  [[ $force ]] && return 0

  local what="file"
  [[ $recurse || $dir ]] && what="file and directory"
  [[ $dir ]] && what="empty $what"
  Log -l "This will delete every $what named $(basename -- "$1") in $searchDir and in all directories below it (${#targets[@]} found)."

  LogDebugEnabled && return 0         # Simulation: nothing gets deleted
  LogVerboseEnabled && interactive=1
  [[ $interactive ]] && return 0

  local choice
  Log "Y = Delete all of them, n = Don't delete anything, v = Ask before deleting each one (the same as -v)"
  Log -n "Do you want to continue [Y/n/v]? "
  if ! read -n1 choice; then
    echo
    LogError "There was no answer, so nothing was deleted. Use -f if you don't want to be asked."
    return 1
  fi
  echo

  case "${choice,,}" in
    n)
      return 2 ;;
    v)
      interactive=1 ;;
  esac
  return 0
}

# Tells the user about the matches that a search would have found
# + $moreBelow = See ResolveTargets
MentionSearch() {
  (( moreBelow )) && Log "$moreBelow more in the directories below. Use -s to include them."
  return 0
}

# - Returns:  The result of the last FILE
DeletePatterns() {
  local targetPattern target searchDir moreBelow
  local -a targets
  local -i rc=0
  local -r askAlways="$interactive"

  for targetPattern in "${targetPatterns[@]}"; do
    LogVerbose "Resolving target pattern: $targetPattern"

    ResolveTargets "$targetPattern" || { rc=$?; continue; }

    if [ "${#targets[@]}" == 0 ]; then
      LogError "$targetPattern not found."
      MentionSearch
      rc=0
      continue
    fi

    if [[ "$searchDir" ]]; then
      ConfirmSearch "$targetPattern" || { rc=$?; continue; }
    fi

    # Display the target list
    if [ "$(LogVerboseEnabled)" ]; then
      if (( ${#targets[@]} > 1 )); then
        LogVerbose "Preparing to delete:"
        let imax=${#targets[@]}
        (( $imax > 50 )) && imax=50
        for (( i=0; i<$imax; i++ )); do
          LogVerbose "${targets[$i]}"
        done
      
        if (( ${#targets[@]} > 50 )); then
          let remaining=$(( ${#targets[@]} - 50 ))
          if [ "$interactive" == 1 ]; then
            Log -n "Do you want to see all $remaining files queued for deletion [y/N]? "
            read -n1 choice; echo
            if [ "${choice,,}" == 'y' ]; then
              for (( i=51; i<${#targets[@]}; i++ )); do
                LogVerbose "${targets[$i]}"
              done
            fi
          else
            Log "Plus $remaining more..."
            return 0
          fi
        fi
      fi
    fi
    
    for target in "${targets[@]}"; do
      [[ -e "$target" || -L "$target" ]] || continue    # Already gone, together with the folder that it was in
      Delete "$target"
      rc=$?
    done

    MentionSearch

    # -v only asks when there was a search
    [[ $askAlways ]] || unset interactive
  done

  return $rc
}

ParseCLI "$@"
DeletePatterns || exit $?
