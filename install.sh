#!/bin/bash

# DRBASH_VERSION. Found next to this file, so that install-dev.sh (which sources this file) gets it too.
source "$(dirname "$(realpath "${BASH_SOURCE[0]}")")/lib/version.sh"

Help() {
  tabs 4
  echo "Dr. Bash v$DRBASH_VERSION installation utility"
  echo
  echo "Usage: ./install [-a[=REPO]] [-M]"
  echo "       ./install -u[p]"
  echo
  echo -e "\t-a, --auto, -q, --quiet [=REPO]"
  echo -e "\t\tFully automated installation: no questions. You get the media module, with REPO as your media repository"
  echo -e "\t\t(default: ~/Videos), and we add the lines to your ~/.bashrc that read your settings."
  echo -e "\t-M\tDo not install the media module (no question). Works with -a too."
  echo -e "\t-u\tUninstall Dr. Bash. We ask before we delete your settings in DRB_DATA (~/.config/DrBash)."
  echo -e "\t-up\tUninstall and purge: the settings go too, no questions asked."
  echo -e "\t-h\tDisplay this help text."
  echo
  echo "Your Dr. Bash settings and environment variables go in global.conf and media-scripts.conf in ~/.config/DrBash. Your"
  echo "~/.bashrc needs a few lines to read them: we offer to add them (-a adds them without asking). We never touch your"
  echo "~/.bashrc otherwise."
  echo
  echo "With the media module, the installer asks where you watch your videos: on other computers (client/server), on this one"
  echo "(stand-alone workstation), or both. It also asks which user and group own your media files, and creates them if they"
  echo "don't exist. Unless it's a stand-alone workstation, it installs Samba if you don't have it yet, and offers to share your"
  echo "videos with your Windows workstations, so that they can play the playlists findvideo makes. If you do have Samba, we"
  echo "don't touch it. With -a, you get client/server with you as the owner (or whatever you chose before), and Samba is"
  echo "skipped, because a share needs a password."
  echo
  echo "Should I install the media module?"
  echo "The core libraries and the standard utilities are always installed. The media module is optional: the installer asks whether you want it."
  echo "Pragmatically, it's all about whether or not you want the media library module. If your situation is anything other than a Linux server hosting videos to client workstations (ideally running Windows for full feature compatability) then you might as well say no because the media module is huge and complex and will get in your way if you don't want it. For example, if you say yes, the very next prompt will ask for the location of your media repository. If you don't have one, this question might be distressing. But we don't want to distress you. So if you just press <enter> when you see that question, we quietly skip the media module because we're helpful like that."
  echo
  echo "Media Module FAQ:"
  echo "1. I have movies on my server, but they are sorted by genre or year or whatever, so do I just point to the root directory of that structure?"
  echo "Answer: Sadly, no. The media module assumes that no organization has been done with your video collection and you want it to organize things for you. The state of the module currently is that it will make a vast repository of movies in a single directory very navigable so you can easily create genre listings on the fly without the need for moving them into subdirectories. But later releases will include options to create actual hierarchies for compatability with other media tools."
  echo 
  echo "2. Will the media module help me to manage my collection of audio files or is it only for videos?"
  echo "Answer: There is nothing about the media module that limits it to only working with videos (that we know of). But it's written for video collections. So the question isn't whether it will curate your audio files, but whether it will do so in the way you want or expect."
  echo
  echo "3. I have a directory full of videos for ya, but it's HUGE! I'm talking about easily over 1,000 videos in the one directory alone. Are you sure this video module is up to the challenge?"
  echo "Answer: *yawn* The test dataset we use to develop the media module contains over 10,000 videos and we can list every one containing any actor you choose in button-press time."
  echo
  echo "4. Is there a client-side UI? How does the workstation user interact with the media module?"
  echo "Answer: It's called Dr. Bash for a reason. You interact with it via SSH and run the bash scripts described in the manpage. Just type: 'man drbash' and scroll to the Media Module section. It'll explain all of the commands and how they are used. But the main way that the barrier is crossed between client and server beyond just information you can read is by using the 'findvideo' command (which is really the heart of the whole thing) to create a playlist out of your search results that can then be played on Windows Media Player (new or classic), VLC, and probably others. That being said, there's nothing preventing a GUI client from being constructed for it. But that's out of scope for what started out as a demo of a bash scripting platform."
  echo
  echo "5. I'm running Plex Media Server, do I need the media module?"
  echo "Answer: If Plex is providing you with all of the functionality you require, then I'd have to say that you don't. If you find that it's ability to tag and sort videos is woefully inadequate for your needs and you're willing to give up the snazzy web interface (for now), then you might want to give the media module a try."
  echo
  echo "6. I'd like to try the media module, but I'm nervous that a bug might delete all my files. Are you sure it's safe?"
  echo "Answer: Am I sure it's safe? No. But I'll say that in the 5 years it's been developed, there hasn't been any unintentional media-deleting incidents. But that doesn't mean that there couldn't be. The media module does include a utility (setperms) specifically for the paranoid that tightly manages file permissions so that the main repository is read-only to the user except in special circumstances where sudo is used to gain write permissions only when absolutely necessary. That doesn't eliminate the possibility of catastrophe, and you should always have backups of any critical data, but it drastically reduces the possibility."
}

# Sets the Dr. Bash environment variables. install-dev.sh uses this too.
SetInstallVariables() {
  DRB_SRC="/usr/local/DrBash"
  DRB_SRC_NET="$DRB_SRC/dotnet"
  DRB_LIB="$DRB_SRC/lib"
  DRB_ENV="$DRB_SRC/env"
  DRB_BIN="/usr/local/bin"
  DRB_DATA="$HOME/.config/DrBash"   # Must match _DATA_DEF in lib/config.sh
  # mkbinlink reads these. Without the export, it looks for scripts in /usr/local, not /usr/local/src.
  export DRB_SRC DRB_SRC_NET DRB_LIB DRB_ENV DRB_BIN DRB_DATA

  if MediaInstall; then
    DRB_MEDIA_LIB="${DRB_SRC%/}/media.lib"
    DRB_MEDIA_NET="${DRB_SRC%/}/media.net"
    export DRB_MEDIA_LIB DRB_MEDIA_NET DRB_MEDIA_REPO
  fi
}

# Dr. Bash kept its settings in ~/.DrBash before version 0.7. Moves that folder to DRB_DATA, unless DRB_DATA is already
# there. Also creates the parent folder as the user: DoInstallCommon creates DRB_DATA with sudo.
# install-dev.sh uses this too.
MoveOldConfig() {
  local old="$HOME/.DrBash"
  mkdir -p "$(dirname "$DRB_DATA")" || return 1
  [[ -d "$old" ]] || return 0

  if [[ -e "$DRB_DATA" ]]; then
    echo "Your settings are in $DRB_DATA. The old folder $old is not used anymore: we leave it alone."
  else
    mv "$old" "$DRB_DATA" || return 1
    echo "Moved your settings from $old to $DRB_DATA."
  fi
}

# A DRB_DATA line in ~/.bashrc (from an earlier installer, or from bonus/bashrc) can still point to the old folder.
# We don't edit ~/.bashrc, so tell the user.
WarnOldDataExport() {
  grep -qsE '^[^#]*DRB_DATA=.*/\.DrBash\b' ~/.bashrc || return 0
  echo
  echo "Warning: your ~/.bashrc sets DRB_DATA to the old folder, ~/.DrBash. Your settings are in $DRB_DATA now."
  echo "Change that line, or the scripts won't find them."
}

DoInstallCommon() {
  SetInstallVariables
  MoveOldConfig || exit 1

  for dir in "$DRB_SRC" "$DRB_SRC_NET" "$DRB_LIB" "$DRB_ENV" "$DRB_BIN" "$DRB_DATA"; do 
    sudo mkdir -p "$dir"
    sudo chown -R $(whoami):users "$dir"
    sudo find "$dir" -type d -exec chmod 775 '{}' \;
  done
}

InstallCorrupted() {
  echo "Error: The installation source is corrupt. We're sorry. We screwed up. Check our GitHub for a new edition soon!"
  exit 1
}

# The environment variables are in the .conf files in DRB_DATA. Offers to add the loop that reads them to ~/.bashrc (-a adds
# it without asking).
ShowSalutation() {
  printf "%b\n" "We're done here, but you're not quite done yet."
  if MediaInstall; then
    printf "%b\n" "Regarding the media scripts specifically, you've still got some configuring to do."
    printf "%b\n" "See the README.md file for all of the details about the configuration settings you can monkey with using drbashctl."
  fi
  echo
  printf "%b\n" "Your Dr. Bash settings and environment variables are in $DRB_DATA."

  if grep -qsE '^[^#]*\.config/DrBash.*\*\.conf' ~/.bashrc; then
    printf "%b\n" "Your ~/.bashrc already reads them, so you're all set."
  else
    printf "%b\n" "For your shell to see them, your ~/.bashrc needs these lines:"
    printf "\t%s\n" "${BASHRC_LOOP[@]}"
    echo
    printf "%b\n" "We don't edit people's startup files automatically because a lot of folks are picky about how their shit is set up."
    echo
    local choice
    if [[ "$auto" == "yes" ]]; then
      printf "%b\n" "But you said -a, so you don't care. Cramming them in..."
      choice='y'
    else
      read -n1 -p "But would you like us to just cram those lines onto the end of your ~/.bashrc, no questions asked (y/N)? " choice; echo
    fi
    if [[ "${choice,,}" == 'y' ]]; then
      { echo; printf "%s\n" "${BASHRC_LOOP[@]}"; } >> ~/.bashrc
      printf "%b\n" "We told you it wouldn't hurt! You let us stuff those lines right up your boot file like pro! We're proud of you!"
    else
      printf "%b\n" "We don't blame you. We're liable to shove things just any old place. It could get awkward!"
      printf "%b\n" "Add them yourself, wherever you like to keep that sort of thing."
    fi
  fi
  WarnOldDataExport
  printf "%b\n" "However, there is still one last thing we cannot do, and that is to reload that file into your environment."
  printf "%b\n" "So you either need to run: source ~/.bashrc or log out and log back in. Then you can play with all of our dangly bits!"
}

# Adds "export NAME=VALUE" to a .conf file, unless the file sets NAME already.
# + $1 = the file
# + $2 = the variable name
# + $3 = the value, as Bash code (between double quotes in the file)
SetConfigDefault() {
  grep -qsE "^[[:space:]]*(export[[:space:]]+)?$2=" "$1" && return 0
  [[ -s "$1" && -n "$(tail -c1 "$1")" ]] && echo >> "$1"    # The last line has no line break
  printf 'export %s="%s"\n' "$2" "$3" >> "$1"
}

# Sets NAME in a .conf file: changes the line that sets it, else a commented line (#export NAME=...), else adds a line.
# + $1 = the file
# + $2 = the variable name
# + $3 = the value (as is: this function quotes it)
SetConfigValue() {
  local value="$3" live line new='' done=''
  value="${value//\\/\\\\}"; value="${value//\"/\\\"}"; value="${value//\$/\\\$}"; value="${value//\`/\\\`}"
  grep -qsE "^[[:space:]]*(export[[:space:]]+)?$2=" "$1" && live='(export[[:space:]]+)?' || live='#[[:space:]]*(export[[:space:]]+)?'
  while IFS= read -r line || [[ "$line" ]]; do
    if [[ ! "$done" && "$line" =~ ^[[:space:]]*$live$2= ]]; then
      line="export $2=\"$value\""
      done=1
    fi
    new+="$line"$'\n'
  done < "$1"
  [[ "$done" ]] || new+="export $2=\"$value\""$'\n'
  printf '%s' "$new" > "$1"
}

# Prints the value of a variable in the media configuration file, or nothing.
# + $1 = the variable name
GetMediaConfigValue() (
  unset "$1"
  source "${DRB_DATA%/}/media-scripts.conf" >/dev/null 2>&1
  printf '%s' "${!1}"
)

# Creates the global configuration file, unless there already is one. ~/.bashrc reads it, so it has the environment
# variables too: a file from an earlier version gets the ones it doesn't have. Only DRB_EDITION is ever changed.
InstallGlobalConfig() {
  local config_file="${DRB_DATA%/}/global.conf"
  [[ -e "$config_file" ]] || cat > "$config_file" <<'CONF'
# Dr. Bash global configuration. This file is sourced, so it's plain Bash.
# View or change a setting with: drbashctl global KEY [VALUE]
# Booleans accept true/false, yes/no, or 1/0 (any case).

# Colored text in log messages
export DRB_LOG_COLOR=yes

# Timestamp on each log message
export DRB_LOG_TIMESTAMPS=no

# Log level label (e.g. ERROR) on each log message
export DRB_LOG_LABELS=no

# Environment variables: Full (with the media module) or Lite, and where everything is
CONF

  SetConfigValue "$config_file" DRB_EDITION "$edition"
  SetConfigDefault "$config_file" DRB_DATA '$HOME/.config/DrBash'
  SetConfigDefault "$config_file" DRB_BIN '/usr/local/bin'
  SetConfigDefault "$config_file" DRB_SRC '/usr/local/DrBash'
  SetConfigDefault "$config_file" DRB_SRC_NET '$DRB_SRC/dotnet'
  SetConfigDefault "$config_file" DRB_LIB '$DRB_SRC/lib'
  SetConfigDefault "$config_file" DRB_ENV '$DRB_SRC/env'
}

# The lines that the installer offers to add to ~/.bashrc.
declare -ra BASHRC_LOOP=(
  "# Dr. Bash settings and environment variables (added by the Dr. Bash installer)"
  "for conf in \"\$HOME/.config/DrBash\"/*.conf; do"
  "  [[ -r \"\$conf\" ]] && source \"\$conf\""
  "done"
  "unset conf"
)

# Earlier installers wrote the variables to this file in ~/.bashrc.d.
declare -r BASHRC_FILE_HEADER="# Dr. Bash environment variables, written by the installer. ./install -u deletes this file."

# Deletes the drbash.sh of an earlier installer, and its folder if nothing else is in it. A file that the installer did
# not write stays. install-dev.sh uses this too.
# + $1 = the folder (default: ~/.bashrc.d)
RemoveOldStartupFile() {
  local dir="${1:-$HOME/.bashrc.d}"
  grep -qsxF "$BASHRC_FILE_HEADER" "$dir/drbash.sh" || return 0
  rm -f "$dir/drbash.sh"
  rmdir --ignore-fail-on-non-empty "$dir"
  echo "Removed $dir/drbash.sh: the environment variables are in the .conf files in ~/.config/DrBash."
}

# Earlier installers wrote the variables into ~/.bashrc itself, below this line.
declare -r OLD_BASHRC_MARKER="# Dr. Bash (added by the installer)"

# Creates the media module's data files, skipping any that already exist.
# Line 1 of each is a comment saying what the file is for (the scripts skip # lines).
# The lists are one entry per line: media-config.sh reads them with ReadDataFile().
# Writes a media list data file: the comment, then NAME=( one single-quoted entry per line )
# + $1 = The file
# + $2 = The variable name
# + $3 = The comment line
# + $4... = The entries
WriteMediaList() {
  local file="$1" name="$2" comment="$3" entry q="'\''"
  shift 3
  {
    echo "$comment"
    echo "$name=("
    for entry in "$@"; do printf "  '%s'\n" "${entry//\'/$q}"; done
    echo ")"
  } > "$file"
}

InstallMediaConfig() {
  local data="${DRB_DATA%/}"

  # The paths are written out in full: the media scripts do not expand a ~ in them.
  [[ -e "$data/media-scripts.conf" ]] || {
    echo "# Dr. Bash media module configuration. This file is sourced, so it's plain Bash."
    echo "# View or change a setting with: drbashctl media KEY [VALUE]"
    echo
    echo "# Your main media repository"
    printf 'export DRB_MEDIA_REPO=%q\n' "${DRB_MEDIA_REPO%/}"
    echo
    echo "# Where new media lands before it's processed"
    echo 'export DRB_MEDIA_STAGING="$DRB_MEDIA_REPO/Staging"'
    echo
    echo "# File extensions of media files (case doesn't matter). The media scripts leave every other file alone."
    echo 'export DRB_MEDIA_EXTS="mp4 avi"'
    echo
    echo "# Where findvideo saves playlists"
    echo 'export DRB_MEDIA_PLAYLISTS="$DRB_MEDIA_REPO/Playlists"'
    echo
    echo "# Maps a server path to the path your client machines use, for playlists: PATH=DRIVE_LETTER|UNC|URL"
    echo "#export DRB_MEDIA_MAP='/share/videos/=Z'"
    echo
    echo "# Display media properties in compact (one line) form"
    echo "export DRB_MEDIA_COMPACT=true"
    echo
    echo "# findvideo searches the media repository (true) or the current directory (false)"
    echo "export DRB_MEDIA_REPOSEARCH=true"
    echo
    echo "# Where you watch your videos: server = on other computers, over the network; workstation = on this"
    echo "# computer; both. findvideo makes the playlists to match."
    echo "export DRB_MEDIA_SETUP=server"
    echo
    echo "# What findvideo (v) plays videos with on this computer. xdg-open = the default player of your desktop"
    echo "export DRB_MEDIA_PLAYER=xdg-open"
    echo
    echo "# The owner and group that process-media and setperms give media files"
    echo "#export DRB_MEDIA_USER=$(whoami)"
    echo "#export DRB_MEDIA_GROUP=users"
    echo
    echo "# Where the media libraries and .NET programs are"
  } > "$data/media-scripts.conf"
  # A file from an earlier version gets the variables it doesn't have.
  SetConfigDefault "$data/media-scripts.conf" DRB_MEDIA_LIB '$DRB_SRC/media.lib'
  SetConfigDefault "$data/media-scripts.conf" DRB_MEDIA_NET '$DRB_SRC/media.net'
  SetConfigDefault "$data/media-scripts.conf" DRB_MEDIA_REPO "${DRB_MEDIA_REPO%/}"

  # The data files are Bash: each one assigns one list, one quoted entry per line.
  [[ -e "$data/media-fixtitle-abbr.shdata" ]] || WriteMediaList "$data/media-fixtitle-abbr.shdata" abbr \
    "# Set of abbreviations or other words that should appear in all caps in media titles." \
    HD VHS DVD HD-DVD VOD PG PG-13 XXX

  [[ -e "$data/media-fixtitle-filler.shdata" ]] || WriteMediaList "$data/media-fixtitle-filler.shdata" filler \
    "# Set of words that should appear in lowercase in media titles." \
    a an the and but or nor for so yet as at by in of on per to up via with from into onto upon over off out

  [[ -e "$data/media-fixtitle-delete.shdata" ]] || WriteMediaList "$data/media-fixtitle-delete.shdata" delete \
    "# Set of words or regex patterns that if matched in a media file's title will cause it to be deleted. This is usually only used for backup and temporary files." \
    '~$' '\.part$'

  [[ -e "$data/media-fixtitle-patterns.shdata" ]] || WriteMediaList "$data/media-fixtitle-patterns.shdata" patterns \
    "# Set of words or regex patterns that will be removed from media titles."

  # There's no sensible default for tags (they're whatever you made up), so this is just an example of the syntax
  [[ -e "$data/media-fixtags-tagfixes.shdata" ]] || printf '%s\n' \
    "# Set of replacement patterns used to normalize media tags." \
    "declare -A tagfixes=(" "  [favorite]='fav'" ")" > "$data/media-fixtags-tagfixes.shdata"

  [[ -e "$data/media-fixtags-autotags.shdata" ]] || printf '%s\n' \
    "# Set of words or regex patterns that, if found in a media title, add the tag given as the value." \
    "declare -A autotags=(" ")" > "$data/media-fixtags-autotags.shdata"
}

# The media module's .NET programs need the .NET 10 runtime.
InstallDotnetRuntime() {
  dotnet/dotnet-apt.sh runtime
}

declare -r MAN_DIR="/usr/local/share/man"

# Lists the man pages (NAME.SECTION.gz) in the top folder, lib/ and the *.shd folders.
# $1 = the Dr. Bash folder
ListManpages() {
  local page
  for page in "$1"/*.[1-9].gz "$1"/lib/*.[1-9].gz "$1"/*.shd/*.[1-9].gz; do
    [[ -f "$page" ]] && printf "%s\n" "$page"
  done
}

# Removes the scripts of earlier versions that media-fixname replaced, with their links and man page. Otherwise mkbinlink
# would link the old copies again. install-dev.sh uses this too.
RemoveRetiredFiles() {
  local name link real
  real="$(realpath "$DRB_SRC")"
  for name in media-fixtitle media-fixtags; do
    link="$DRB_BIN/$name"
    if [[ -L "$link" && ( "$(readlink "$link")" == "$DRB_SRC"/* || "$(readlink "$link")" == "$real"/* ) ]]; then
      sudo rm -f "$link"
    fi
    sudo rm -f "$DRB_SRC/media.shd/$name.sh" "$DRB_SRC/media.shd/$name.1.gz" "$MAN_DIR/man1/$name.1.gz"
  done
}

# Prints the man folder for a man page: $MAN_DIR/man1 for NAME.1.gz
# $1 = the man page file
ManpageDir() {
  local section="${1%.gz}"
  printf "%s\n" "$MAN_DIR/man${section##*.}"
}

# Copies the man pages (media.shd's only with the media module). install-dev.sh uses this too.
InstallManpages() {
  local page dir
  while IFS= read -r page; do
    [[ "$page" == */media.shd/* ]] && ! MediaInstall && continue
    dir="$(ManpageDir "$page")"
    sudo mkdir -p "$dir"
    sudo cp "$page" "$dir/"
    echo "Man page installed: $dir/$(basename "$page")"
  done < <(ListManpages .)
  sudo mandb 1>/dev/null
}

VerifyInstallerIntegrity() {
  [[ -f lib/drbash.sh ]] || InstallCorrupted
  if MediaInstall; then
    local app
    for app in media.net/*; do
      [[ -L "$app" && ! -x "$app" ]] && InstallCorrupted
    done
  fi
}

MediaInstall() {
  [[ "$media" == "yes" ]]
}

# Asks whether to install the media module (unless -m or -M answered it), and where the media repository is.
# Sets media (yes or no), edition and DRB_MEDIA_REPO. DRB_EDITION stays, because other code reads it.
# Asks whether to install the media module (unless -a or -M answered it), and where the media repository is (-a: the
# =REPO of -a, else ~/Videos). Sets media (yes or no), edition and DRB_MEDIA_REPO. DRB_EDITION stays, because other code
# reads it.
AskMediaModule() {
  if [[ -z "$media" ]]; then
    if [[ "$auto" == "yes" ]]; then
      media="yes"
    else
      read -n1 -p "Do you want to install the media module (y/N)? " media; echo
      [[ "${media,,}" == 'y' ]] && media="yes" || media="no"
    fi
  fi

  if MediaInstall; then
    DRB_MEDIA_REPO="$mediaRepo"
    if [[ -z "$DRB_MEDIA_REPO" ]]; then
      if [[ "$auto" == "yes" ]]; then
        DRB_MEDIA_REPO="$HOME/Videos"
      else
        read -p "Where is your media repository located? " DRB_MEDIA_REPO
      fi
    fi
    DRB_MEDIA_REPO="${DRB_MEDIA_REPO/#\~/$HOME}"
    [[ -z "$DRB_MEDIA_REPO" || "$DRB_MEDIA_REPO" == /* ]] || DRB_MEDIA_REPO="$PWD/$DRB_MEDIA_REPO"
    if [[ -z "$DRB_MEDIA_REPO" ]]; then
      printf "%b\n" "No media repo? No problem. We'll just skip the media module..."
      media="no"
    fi
  fi

  MediaInstall && edition="Full" || edition="Lite"
  # mkbinlink reads it.
  export DRB_EDITION="$edition"
}

# Asks for a user or group name until it is one that Linux accepts. Sets the variable named $1.
# + $1 = the variable
# + $2 = the question
# + $3 = the default (Enter)
AskName() {
  local -n _name="$1"
  while true; do
    _name="$3"
    [[ "$auto" == "yes" ]] && return 0
    read -r -p "$2 [$3]? " _name || { _name="$3"; return 0; }    # No terminal: the default
    _name="${_name:-$3}"
    # findvideo reads these in lower case
    [[ "$_name" =~ ^[a-z_][a-z0-9_-]{0,31}$ ]] && return 0
    echo "That's not a name Linux will accept. Lower-case letters, digits, - and _ only, and start with a letter."
  done
}

# Asks where the videos are played, and saves the answer in media-scripts.conf as DRB_MEDIA_SETUP: server (on other
# computers), workstation (on this one) or both. The default is the saved answer, else server. install-dev.sh uses this too.
AskMediaSetup() {
  local conf="${DRB_DATA%/}/media-scripts.conf" setup choice=''
  setup="$(GetMediaConfigValue DRB_MEDIA_SETUP)"
  case "$setup" in workstation | both) ;; *) setup="server" ;; esac

  if [[ "$auto" != "yes" ]]; then
    echo
    echo "Where do you watch your videos?"
    echo "  1) Client/server: they're on this computer, and you watch them on other ones over the network"
    echo "  2) Stand-alone workstation: right here"
    echo "  3) Both: sometimes here, sometimes on another one"
    while true; do
      read -n1 -p "Pick one [$(case "$setup" in server) echo 1 ;; workstation) echo 2 ;; *) echo 3 ;; esac)]: " choice || choice=''; echo
      case "$choice" in
        '') ;;
        1)  setup="server" ;;
        2)  setup="workstation" ;;
        3)  setup="both" ;;
        *)  echo "It's 1, 2 or 3. You can do this."; continue ;;
      esac
      break
    done
  fi
  SetConfigValue "$conf" DRB_MEDIA_SETUP "$setup"
}

# Asks for the owner and group of the media files, creates the ones that don't exist, and saves them in
# media-scripts.conf. The defaults are the saved ones, else the current user and users. install-dev.sh uses this too.
SetupMediaOwner() {
  local conf="${DRB_DATA%/}/media-scripts.conf" user group
  user="$(GetMediaConfigValue DRB_MEDIA_USER)"
  group="$(GetMediaConfigValue DRB_MEDIA_GROUP)"

  [[ "$auto" == "yes" ]] || {
    echo
    echo "Your media files need an owner and a group. Press <enter> to keep it simple, or make up new ones (for example,"
    echo "smbadmin and smbusers) if you're the paranoid type. We create whatever doesn't exist yet."
  }
  AskName DRB_MEDIA_USER "Which user should own your media files" "${user:-$(whoami)}"
  AskName DRB_MEDIA_GROUP "Which group should they belong to" "${group:-users}"

  if ! getent group "$DRB_MEDIA_GROUP" >/dev/null; then
    sudo groupadd "$DRB_MEDIA_GROUP" || return 1
    echo "Created the group $DRB_MEDIA_GROUP."
  fi
  if ! getent passwd "$DRB_MEDIA_USER" >/dev/null; then
    # Nobody logs in to Linux as this user, so no home folder, shell or password
    sudo useradd --system --gid "$DRB_MEDIA_GROUP" --no-create-home --home-dir /nonexistent --shell /usr/sbin/nologin "$DRB_MEDIA_USER" || return 1
    echo "Created the user $DRB_MEDIA_USER."
  fi

  SetConfigValue "$conf" DRB_MEDIA_USER "$DRB_MEDIA_USER"
  SetConfigValue "$conf" DRB_MEDIA_GROUP "$DRB_MEDIA_GROUP"
}

SambaInstalled() {
  [[ -x /usr/sbin/smbd ]] || command -v smbd >/dev/null
}

# Installs Samba, and offers to share the media repository. Not for a stand-alone workstation (AskMediaSetup). If Samba is there already, this does nothing at all. With -a
# neither: a share needs a password, so somebody has to be there. install-dev.sh uses this too.
SetupSamba() {
  [[ "$(GetMediaConfigValue DRB_MEDIA_SETUP)" == workstation ]] && return 0
  SambaInstalled && { echo "Samba is already installed, so we're keeping our hands off it."; return 0; }
  if [[ "$auto" == "yes" ]]; then
    echo "Samba (for playing your videos on other computers) was not installed, because it needs you to make up a password."
    echo "Run the installer again without -a if you want it."
    return 0
  fi

  echo
  echo "Installing Samba, so that your workstations can get to your videos..."
  sudo apt-get update -qq
  if ! sudo env DEBIAN_FRONTEND=noninteractive apt-get install -y -qq samba acl >/dev/null || ! SambaInstalled; then
    echo "Error: Samba could not be installed. Everything else still works, except playlists for other computers."
    return 1
  fi

  local choice
  echo "Samba is installed. We can share your media repository, $(GetMediaConfigValue DRB_MEDIA_REPO), with your Windows workstations (read-only)."
  echo "Then findvideo can make playlists that play on them."
  read -n1 -p "Do you want that (y/N)? " choice; echo
  [[ "${choice,,}" == 'y' ]] || { echo "No share, then. Not our business what you do with your videos."; return 0; }
  AddMediaShare
}

# Lets a user through to a folder: gives them the x permission (nothing else) on each parent folder that stops them, for
# example a private home folder.
# + $1 = the user
# + $2 = the folder
AllowPath() {
  local dir="$2"
  local -a parents=()
  while [[ "$dir" != / ]]; do
    dir="$(dirname "$dir")"
    parents=("$dir" "${parents[@]}")
  done
  for dir in "${parents[@]}"; do
    sudo -u "$1" test -x "$dir" && continue
    sudo setfacl -m "u:$1:x" "$dir" && echo "Gave $1 permission to pass through $dir (not to look around in it)."
  done
}

# Adds a read-only share of the media repository to smb.conf, with the comment that tells findvideo how clients see it
# (see PlaylistHelp in playlist.sh), and saves the same mapping as DRB_MEDIA_MAP.
# + $1 = the Samba configuration file (default: /etc/samba/smb.conf)
AddMediaShare() {
  local smbConf="${1:-/etc/samba/smb.conf}" conf="${DRB_DATA%/}/media-scripts.conf"
  local repo user group name unc newConf i

  # The saved settings: a new installation keeps the ones that were there
  repo="$(GetMediaConfigValue DRB_MEDIA_REPO)"; repo="${repo%/}"
  user="$(GetMediaConfigValue DRB_MEDIA_USER)"
  group="$(GetMediaConfigValue DRB_MEDIA_GROUP)"
  if [[ -z "$user" || -z "$group" ]] || ! getent passwd "$user" >/dev/null; then
    echo "Error: Your media files have no owner (DRB_MEDIA_USER and DRB_MEDIA_GROUP in $conf). No share was added."
    return 1
  fi
  if [[ -z "$repo" || "$repo" == *[%\\\"=]* || "$repo" == *$'\n'* ]]; then
    echo "Error: Samba can't share a folder with that name: $repo. No share was added."
    return 1
  fi
  mkdir -p "$repo" || return 1

  # The share is named after the folder, without the characters that Windows and smb.conf don't like
  name="$(basename "$repo" | tr -cd '[:alnum:] ._-')"
  case "${name,,}" in '' | global | homes | printers | ipc | admin) name="Videos" ;; esac
  if grep -qiE "^[[:space:]]*\[$name\]" "$smbConf"; then
    echo "Error: $smbConf already has a share named $name. We left it alone."
    return 1
  fi
  unc="\\\\$(hostname -s | tr '[:lower:]' '[:upper:]')\\$name"

  # Debian's Samba logs an unknown user name in as a guest. Windows tries its own user name first, and gives up when it is
  # a guest, so it might never ask for a password. With "never", Samba says no, and Windows asks.
  # Test the new configuration before it replaces the old one.
  newConf="$(mktemp)"
  {
    if grep -qiE '^[[:space:]]*map to guest[[:space:]]*=' "$smbConf"; then
      sed -E 's/^([[:space:]]*map to guest[[:space:]]*=).*/\1 never/I' "$smbConf"
    else
      sed -E 's/^[[:space:]]*\[global\].*/&\n   map to guest = never/I' "$smbConf"
    fi
    echo
    echo "# Your media repository, shared by the Dr. Bash installer. The next line tells findvideo how clients see the share:"
    echo "# a UNC path, or the letter of the network drive if they all map it to the same one (# DriveLetter: Z)."
    printf '# DriveLetter: %s\n' "$unc"
    printf '[%s]\n' "$name"
    printf '   path = %s\n' "$repo"
    printf '   valid users = %s @%s\n' "$user" "$group"
    printf '   read only = yes\n'
  } > "$newConf"
  if ! testparm -s "$newConf" >/dev/null 2>&1; then
    echo "Error: Samba doesn't like the new share, so $smbConf stays as it was."
    rm -f "$newConf"
    return 1
  fi
  sudo cp "$smbConf" "$smbConf.before-drbash" && sudo tee "$smbConf" < "$newConf" >/dev/null || { rm -f "$newConf"; return 1; }
  rm -f "$newConf"

  # The folder, and what it links to if it is a link
  AllowPath "$user" "$repo"
  AllowPath "$user" "$(realpath "$repo")"
  sudo -u "$user" test -r "$repo/" ||
    echo "Warning: $user can't read $repo. Fix its permissions, or the share will look empty."

  echo "Windows wants a password for the share. Make one up for $user (it's only for the share):"
  for i in 1 2 3; do
    sudo smbpasswd -a "$user" && break
    (( i < 3 )) || echo "Still no password. Set it later with: sudo smbpasswd -a $user"
  done
  sudo systemctl restart smbd 2>/dev/null || sudo service smbd restart >/dev/null ||
    echo "Warning: Samba did not restart. Try it yourself: sudo systemctl restart smbd"

  # findvideo's u and l don't have to ask for the mapping. A mapping that the user made stays.
  [[ "$(GetMediaConfigValue DRB_MEDIA_MAP)" ]] || SetConfigValue "$conf" DRB_MEDIA_MAP "$repo/=$unc"

  echo
  echo "Your videos are shared as $unc. Do this once on each Windows workstation:"
  echo "  1. Open $unc in Windows Explorer."
  echo "  2. Log in as $user, with the password you just made up."
  echo "  3. Tick \"Remember my credentials\". Otherwise, playlists may not play after you restart Windows."
  echo "Playlists go in $(GetMediaConfigValue DRB_MEDIA_PLAYLISTS). If Windows can't find the name, try the IP address of this computer."
}

# Sets auto (and mediaRepo) for -a, --auto, -q or --quiet, with an optional =REPO. Fails for any other argument.
# install-dev.sh uses this too.
ParseAutoOption() {
  case "$1" in
    -a | --auto | -q | --quiet)         auto="yes" ;;
    -a=* | --auto=* | -q=* | --quiet=*) auto="yes"; mediaRepo="${1#*=}" ;;
    *)                                  return 1 ;;
  esac
}

ParseCLI() {
  while [[ "$1" =~ ^- ]]; do
    if ! ParseAutoOption "$1"; then
      case "$1" in
        -h | --help) Help; exit 0 ;;
        -M)          media="no" ;;
        -u)          uninstall="yes" ;;
        -up | -pu)   uninstall="yes"; purge="yes" ;;
        -p)          purge="yes" ;;
        *)           echo "Error: Option not recognized: $1"; exit 1 ;;
      esac
    fi
    shift
  done
  # A word (for example the old ./install full) shows the help, as -h does.
  [[ -z "$1" ]] || { Help; exit 0; }
  if [[ "$purge" == "yes" && "$uninstall" != "yes" ]]; then
    echo "Error: -p (purge) goes with -u (uninstall): ./install -up"
    exit 1
  fi
}

DoInstall() {
  printf "%b\n" "Installing Dr. Bash..."

  AskMediaModule
  VerifyInstallerIntegrity

  # Before any change, so that a failure leaves the system as it was.
  if MediaInstall; then
    InstallDotnetRuntime || exit 1
  fi

  DoInstallCommon
  InstallGlobalConfig
  MediaInstall && { InstallMediaConfig; AskMediaSetup; SetupMediaOwner; }
  RemoveOldStartupFile
  RemoveRetiredFiles

  sudo cp -r lib/* "$DRB_LIB"
  sudo cp -r env/* "$DRB_ENV"
  sudo cp -r dotnet/. "$DRB_SRC_NET"
  local dir
  for dir in *.shd; do
    [[ "$dir" == media.shd ]] && ! MediaInstall && continue
    sudo cp -r "$dir" "$DRB_SRC"
  done
  sudo cp * "$DRB_SRC"

  # The media scripts load their libraries from $DRB_MEDIA_LIB
  # .NET Apps live in $DRB_MEDIA_NET
  if MediaInstall; then
    sudo mkdir -p "$DRB_MEDIA_LIB" "$DRB_MEDIA_NET"
    sudo cp -r media.lib/. "$DRB_MEDIA_LIB"
    sudo cp -r media.net/. "$DRB_MEDIA_NET"
  fi

  "$DRB_SRC/mkbinlink"

  InstallManpages
  MediaInstall && SetupSamba

  ShowSalutation
}

# Removes what the installer put on the system: the links in DRB_BIN that point into DRB_SRC, the man pages,
# DRB_SRC (for a developer installation, only the link: the repository stays) and an old ~/.bashrc.d/drbash.sh.
# DRB_DATA (the settings) goes too if the user says so, or with -p (purge). ~/.bashrc is never changed.
# Not removed: .NET and the package repositories (other programs may use them), and from a developer installation the
# drbash group and the group permissions of /usr/local and /usr/local/bin.
DoUninstall() {
  local src="${DRB_SRC:-/usr/local/DrBash}" bin="${DRB_BIN:-/usr/local/bin}" data="${DRB_DATA:-$HOME/.config/DrBash}"
  src="${src%/}"

  if [[ ! -f "$src/lib/drbash.sh" || ! -f "$src/install.sh" ]]; then
    echo "Error: There is no Dr. Bash installation in $src (DRB_SRC). Nothing was removed."
    exit 1
  fi
  local real
  real="$(realpath "$src")"
  case "$real" in
    / | /usr | /usr/local | "$HOME")
      echo "Error: DRB_SRC is $real. We won't delete that. Nothing was removed."
      exit 1 ;;
  esac

  printf "%b\n" "Uninstalling Dr. Bash from $src..."

  # mkbinlink links to the real path of a file (for a developer installation, a path in the repository).
  local link target count=0
  for link in "$bin"/*; do
    [[ -L "$link" ]] || continue
    target="$(readlink "$link")"
    if [[ "$target" == "$src"/* || "$target" == "$real"/* ]]; then
      sudo rm -f "$link" && (( ++count ))
    fi
  done
  echo "Links removed from $bin: $count"

  local page
  while IFS= read -r page; do
    page="$(ManpageDir "$page")/$(basename "$page")"
    [[ -e "$page" ]] && sudo rm -f "$page" && echo "Removed $page"
  done < <(ListManpages "$src")
  sudo mandb 1>/dev/null

  if [[ -L "$src" ]]; then
    sudo rm -f "$src"
    echo "Removed the link $src. Your repository in $real stays, of course."
  else
    sudo rm -rf "$src"
    echo "Removed $src."
  fi

  RemoveOldStartupFile
  echo "The lines in your ~/.bashrc that read ~/.config/DrBash stay: we don't touch your ~/.bashrc."
  if grep -qxsF "$OLD_BASHRC_MARKER" ~/.bashrc; then
    echo "An earlier installer put DRB_* lines in your ~/.bashrc (below \"$OLD_BASHRC_MARKER\"). We don't touch"
    echo "your ~/.bashrc, so take them out yourself."
  fi

  if [[ -d "$data" ]]; then
    local choice='n'
    if [[ "$purge" == "yes" ]]; then
      choice='y'
    else
      read -n1 -p "Delete your settings and media data files in $data too (y/N)? " choice; echo
    fi
    if [[ "${choice,,}" == 'y' ]]; then
      rm -rf "$data"
      echo "Removed $data."
    else
      echo "Your settings stay in $data, in case you come crawling back."
    fi
  fi

  echo
  echo "Not removed: .NET and the package repositories that the installer added (other programs may use them), Samba and its"
  echo "share of your videos, and the user and group that own them."
  echo "After a developer installation (install-dev.sh), the drbash group and the group permissions of /usr/local and"
  echo "/usr/local/bin stay too."
  echo
  echo "Dr. Bash is gone. You're dead to us."
}

declare -g auto edition media mediaRepo purge uninstall

# install-dev.sh sources this file for its functions.
if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then
  ParseCLI "$@"
  cd "$(dirname "$(realpath "$0")")" || exit 1
  if [[ "$uninstall" == "yes" ]]; then
    DoUninstall
  else
    DoInstall
  fi
fi
