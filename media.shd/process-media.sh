#!/bin/bash

set -o pipefail

[[ -z "$DRB_LIB" ]] && { echo "Fatal Error: \$DRB_LIB is undefined. Run ./install.sh"; exit 1; }

source "${DRB_LIB}/drbash.sh"

declare APPNAME="process-media"

PrintHelp() {
  tabs 4
  Log "Wrapper script to run media filename normalization and tagging scripts on all files in the current directory (your staging directory)."
  Log
  Log "$(Header "Usage:") $APPNAME [FLAG]"
  Log
  LogHeader "FLAGS: (optional)"
  LogTable "\t-v\tVerbose logging
    \t-vv\tDebug mode (same as -s)
    \t-s\tSimulate: show what would be renamed. Nothing is changed or merged.
    \t-r\tReevaluate the resolution tags of all files (media-fixtags)
    \t-y\tDon't ask about tag changes (media-fixtags). Titles, deletions and the merge still ask.
    \t-*\tAnything else that is valid for both media-fixtitle and media-fixtags."
  Log
  LogHeader "Environment Variables:"
  LogTable "\tDRB_MEDIA_STAGING\tThe directory where new files are kept for processing. Run this script from there: it works on the current directory.
  \tDRB_MEDIA_REPO\tThe path of the media archive for this type of media.
  \t\tIf not set, will be set to the parent of the \$DRB_MEDIA_STAGING directory.
  \tDRB_MEDIA_EXTS\tThe extensions of your media files (without the dot). 
  \t\tIf not set, will be set to 'mp4 avi'."
  Log
}

declare -a titleFlags=() tagFlags=()
declare -i simulate=0

ParseCLI() {
  for p in "$@"; do
    case "$p" in
      -h | \? | --help | --WTF)
        PrintHelp
        exit 0 ;;
      -y | -r)      # Only media-fixtags knows these
        tagFlags+=("$p") ;;
      -*)
        [[ "$p" == -s || "$p" == -st ]] && simulate=1
        titleFlags+=("$p")
        tagFlags+=("$p") ;;
    esac
  done
}

ParseCLI "$@"
LogDebugEnabled && simulate=1     # -vv, alone or combined with other flags

if ! CanRun media-fixtitle; then
  LogError "Error: Cannot resolve dependency: media-fixtitle"
  exit 1
fi

if ! CanRun media-fixtags; then
  LogError "Error: Cannot resolve dependency: media-fixtags"
  exit 1
fi

if ! CanRun media-merge; then
  LogError "Error: Cannot resolve dependency: media-merge"
  exit 1
fi

### Filename normalization and compliance
Log "---------------- File Permissions --------------------"

if (( simulate )); then
  Log "Simulation: ownership and permissions stay as they are."
elif [ -z "$DRB_MEDIA_USER" ] || [ -z "$DRB_MEDIA_GROUP" ]; then
  LogError "Warning: Your DRB_MEDIA_USER and/or DRB_MEDIA_GROUP variable is not set. File ownership will remain as-is.
  To best ensure success with media processing, set DRB_MEDIA_USER=\"$(whoami)\" and DRB_MEDIA_GROUP=\"users\"
  But if you're sharing these files via Samba, you need to set them to the user and/or group that Samba runs as.
  For example: If your smbd service runs as \"smbadmin\" and that user is in the group \"smbusers\",
    then you can elect to set your user, \"$(whoami)\", as the owner and \'smbusers\' as the group.
    That way, you can process the files and Samba can still share them.
  To not have to do this every time, assign these variables in your media-scripts.conf file.
    export DRB_MEDIA_USER=<username>
    export DRB_MEDIA_GROUP=<groupname>

Do you want to continue with the file ownership as-is [y/N]: "
  read -n1 choice; echo
  if [ "${choice,,}" != 'y' ]; then
    exit 0
  fi
else
  Log "Setting ownership of all files in this directory to $DRB_MEDIA_USER:$DRB_MEDIA_GROUP"
  sudo chown "$DRB_MEDIA_USER:$DRB_MEDIA_GROUP" -- *
fi

if (( ! simulate )); then
  Log "Setting file permissions in $PWD to (u+rw,g+r,o+r)"
  chmodt f u+rw,g+r,o+r
fi

Log "-------------------- Fix Titles -----------------------"
# Not through Run: in debug mode, Run doesn't run anything, but these two know how to simulate
media-fixtitle "${titleFlags[@]}" || exit $?

Log "--------------------- Fix Tags ------------------------"
media-fixtags "${tagFlags[@]}" || exit $?

# TODO: Auto-tagging via keywords in title

### Deduplication
# TODO: Dedupe by name
# TODO: Dedupe by length

### Indexing
# TODO: Add normalized & deduped title + tags to database for fast searching

Log "---------------- Merge Files Into Repo --------------------"
### Merge files from staging area into main archive
if (( simulate )); then
  Log "Simulation: nothing is merged."
  exit 0
else
  Run -r media-merge
fi
