#!/bin/bash

source "${DRB_LIB:-/usr/local/lib}/drbash.sh"

declare -r SCRIPT_NAME="mkbinlink"

PrintHelp()
{
  tabs 4
  Log "Creates a softlink in the user bin directory to the specified user script file."
  Log
  Log "Usage: $SCRIPT_NAME [FLAGS] [FILE]"
  Log
  Log "FLAGS\t(optional) Operational flags."
  Log "\t-h\t\tDisplay this help text."
  Log "\t-i\t\tInteractive mode. Prompt before each link is created."
  Log "\t-q\t\tQuiet mode. Suppress output and assume the default response for any prompts. Overrides -v and -vv."
  Log "\t\t\t\tNote: Output to stderr and log files is not suppressed."
  Log "\t-v\t\tEnable verbose logging. -q disables this parameter."
  Log "\t-vv\t\tEnable more verbose logging (simulation-only mode). -q disables this parameter."
  Log
  Log "FILE\t(optional) The name of the script file to link. (default: ./*.sh)."
  Log "\t\t\tFile names containing a version in the form <name>-<Maj>.<min>.sh (e.g. myscript-1.0.sh) are ignored."
#  Log "\t\t\tLink files named <name>-latest will be linked as <name>-dev"
#  Log "\t\t\tLink files named <name>-stable will be linked as <name>"
  Log
  Log "\t\t\tWith no FILE, the .NET programs are linked too: each link at the top of DRB_SRC_NET and DRB_MEDIA_NET that"
  Log "\t\t\tpoints into a bin directory (the Release build, else the Debug build). Existing links are replaced."
  Log "\t\t\tThe media scripts and programs are linked only if DRB_EDITION is Full."
  Log
  Log "Environment Variables:"
  Log "\tDRB_SRC\tUser scripts directory (default: /usr/local)"
  Log "\tDRB_SRC_NET\t.NET programs directory"
  Log "\tDRB_MEDIA_NET\t.NET programs directory of the media module"
  Log "\tDRB_BIN\tUser binaries directory (default: /usr/local/bin)"
  Log
}

ParseCLI() {
  # Parse command line args
  while  [[ "$1" =~ ^-   ]]; do
    if   [[ "$1" =~ ^-h  ]]; then PrintHelp; exit 1 
    elif [[ "$1" =~ ^-i  ]]; then interactive=1; shift
    elif [[ "$1" =~ ^-vv ]]; then LogEnableDebug; shift
    elif [[ "$1" =~ ^-v  ]]; then LogEnableVerbose; shift
    elif [[ "$1" =~ ^-q  ]]; then LogEnableQuiet; shift
    else LogError "ERROR: Option not recognized: $1"; exit 1
    fi
  done

  declare -gr scriptFile="$1"
} 

# Create symlink in binDir to a library script
# + $1 = script file name [mandatory]
# + $srcDir = User scripts directory
# + $binDir = User binary directory
# - Return Values:
# 0 = Link created successfully.
# 1 = No parameter supplied in function call.
# 2 = Specified script file does not exist.
# 3 = Link already exists.
# Other? = See return codes for ln command.
LinkScript()
{
  declare -r FILE_EXT="sh"

  [ -z "$1" ] && { LogError "Script error: Missing parameter calling LinkScript()"; return 1; }

  # Create a softlink to the executable in the real lib path (if ~/lib is
  # a softlink) in the ~/bin directory with the same name except without the
  # '.sh' extension.
  local libFile="$(realpath "$1")"
  if [[ "$libFile" != "$1" ]]; then
    LogDebug "Expanding '$1' to '$libFile"
  fi

  local libFileName="$(basename "$libFile")"
  LogDebug "libFileName = $libFileName"
  
  local libFileDir="$(dirname "$libFile")"
  LogDebug "libFileDir = $libFileDir"

  # Remove file extension
  local linkFileName="${libFileName%.$FILE_EXT}"
  LogDebug "linkFileName = $linkFileName"
  
  # Don't create links to versioned files
  # These files will have softlinks referring to their stable and dev versions
  local vlibFileName="$(echo "$libFileName" | grep "\-[0-9]\.[0-9].sh$")"
  if [ "$vlibFileName" ]; then
    LogError "Ignoring versioned script: $libFileName"
    unset vlibFileName 
    return 20
  fi
  
  # Don't make links to backup files
  local blibFileName="$(echo "$libFileName" | grep -E ".bak$|~$")"
  if [ "$blibFileName" ]; then
    LogError "Ignoring backup script: $libFileName"
    unset blibFileName 
    return 21
  fi

  # Make a few substitutions for reserved words/symbols in names 
#  linkFileName="$(echo "$linkFileName" | sed 's/latest$/dev/')"
#  linkFileName="$(echo "$linkFileName" | sed 's/\-stable$//')"
  linkFileName="$(echo "$linkFileName" | sed 's/^_//')"

  # Reassemble fully-qualified paths
  local libFile="$libFileDir/$libFileName"
  LogDebug "libFile = $libFile"

  local linkFile="$binDir/$linkFileName"
  LogDebug "linkFile = $linkFile"

  # Sanity checking
  if [ ! -f "$libFile" ]; then
    LogError "The specified library file $libFile does not appear to exist."
    return 2
  elif [ ! -x "$libFile" ]; then
    LogVerbose "Making $libFile executable."
    Run -r chmod +x "$libFile"
  fi

  CreateLink "$libFile" "$linkFile"
}

# Create symlink $2 -> $1. In "do them all" mode ($overwrite), an earlier link is replaced without a prompt.
# + $1 = the file to link to (fully-qualified)
# + $2 = the link file (fully-qualified)
# - Return Values:
# 0 = Link created successfully.
# 1 = The link was not created.
# 3 = The user kept the file that was there.
# 10 = The user skipped the link (interactive mode).
CreateLink()
{
  local libFile="$1" linkFile="$2"
  local -l choice

  if [ -L "$linkFile" ] && [ $overwrite ]; then
    LogVerbose "Replacing the link $linkFile"
  elif [ -e "$linkFile" ] || [ -L "$linkFile" ]; then
    Log -n "The link $linkFile already exists. Do you want to overrwrite it [Y/n] (10s)? "
    [ $QUIET ] || read -N 1 -t 10 choice; echo
    [ "$choice" == 'n' ] && return 3
  fi
  
  if [ ! $QUIET ] && [ $interactive ]; then
    read -N 1 -p "Do you want to create a link $linkFile to $libFile (Y/n/a/q)? " choice; echo
    case "$choice" in
      n) return 10 ;;
      a) unset interactive ;;
      q) exit 0 ;;
    esac
  fi

  Run -r /usr/bin/ln -sfn "$libFile" "$linkFile"

  if [ -f "$linkFile" ]; then
    Log "Link created: $linkFile -> $libFile"
    return 0
  else
    LogError "Failed to create link $linkFile -> $libFile"
    return 1
  fi
}

# Create symlink in binDir to a .NET program.
# Each .NET program has a link at the top of its .NET directory, for example
# media.net/media-dedupe -> VideoDeduper/bin/Release/net10.0/VideoDeduper. The link in binDir has the same name.
# The program comes from the Release build. If there is no Release build, it comes from the Debug build.
# + $1 = the link at the top of the .NET directory
# - Return Values:
# 0 = Link created successfully, or $1 is not a link to a program in a bin directory (ignored).
# 2 = The program does not exist (not built).
# Other? = See return codes for CreateLink.
LinkDotnetApp()
{
  local appLink="$1"
  local target="$(readlink "$appLink")"

  if [[ "/$target" != */bin/* ]]; then
    LogDebug "Ignoring $appLink: it does not point into a bin directory"
    return 0
  fi

  local appFile="$target"
  [[ "$appFile" == /* ]] || appFile="$(dirname "$appLink")/$target"

  if [ ! -f "$appFile" ] && [[ "$appFile" == */bin/Release/* ]]; then
    appFile="${appFile/\/bin\/Release\//\/bin\/Debug\/}"
  fi

  if [ ! -x "$appFile" ]; then
    LogError "The program for $appLink does not exist (build it first): $appFile"
    return 2
  fi

  CreateLink "$(realpath "$appFile")" "$binDir/$(basename "$appLink")"
}

ParseCLI "$@"

declare -r srcDir="$(realpath "${DRB_SRC:-/usr/local}")"
declare -r binDir="${DRB_BIN:-/usr/local/bin}"
  
LogDebug "srcDir=$srcDir"
LogDebug "binDir=$binDir"
  
# Create binDir if it does not exist
[ ! -e $binDir ] && mkdir -p "$binDir"

if [ -z "$scriptFile" ]; then
  Log -n "No script file specified. Do you want to do them All, get Help, or Quit [A,h,q] (10s)? " 
  [ "$QUIET" ] || read -N 1 -t 10 nextstep; echo
  [ "${nextstep,,}" == 'h' ] && { PrintHelp; exit 0; }
  [ "${nextstep,,}" == 'q' ] && { exit 0; }
  
  overwrite=1

  # The media module is installed only if DRB_EDITION is Full.
  [[ "$DRB_EDITION" == "Full" ]] && mediaModule=1

  declare -a srcDirs
  IFS=$'\n' srcDirs=($(find "$srcDir/" -maxdepth 1 -type d -name "*.shd"))

  for dir in "${srcDirs[@]}"; do
    [[ "$(basename "$dir")" == media.shd ]] && [ ! $mediaModule ] && continue
    for script in $(find "$dir/" -maxdepth 1 -executable -type f); do
      LinkScript "$script"
    done
  done

  declare -a netDirs=("$DRB_SRC_NET")
  [ $mediaModule ] && netDirs+=("$DRB_MEDIA_NET")

  for dir in "${netDirs[@]}"; do
    [ -d "$dir" ] || continue
    for appLink in $(find "$dir/" -maxdepth 1 -type l); do
      LinkDotnetApp "$appLink"
    done
  done
else
  LinkScript "$scriptFile"
fi
exit $?
