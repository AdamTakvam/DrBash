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
  echo -e "\t\t(default: ~/Videos), and we add the lines to your ~/.bashrc that read ~/.bashrc.d."
  echo -e "\t-M\tDo not install the media module (no question). Works with -a too."
  echo -e "\t-u\tUninstall Dr. Bash. We ask before we delete your settings in DRB_DATA (~/.DrBash)."
  echo -e "\t-up\tUninstall and purge: the settings go too, no questions asked."
  echo -e "\t-h\tDisplay this help text."
  echo
  echo "Your Dr. Bash environment variables go in ~/.bashrc.d/drbash.sh. Your ~/.bashrc needs a few lines to read the files"
  echo "in ~/.bashrc.d: we offer to add them (-a adds them without asking). We never touch your ~/.bashrc otherwise."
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
  DRB_DATA="$HOME/.DrBash"
  # mkbinlink reads these. Without the export, it looks for scripts in /usr/local, not /usr/local/src.
  export DRB_SRC DRB_SRC_NET DRB_LIB DRB_ENV DRB_BIN DRB_DATA

  if MediaInstall; then
    DRB_MEDIA_LIB="${DRB_SRC%/}/media.lib"
    DRB_MEDIA_NET="${DRB_SRC%/}/media.net"
    export DRB_MEDIA_LIB DRB_MEDIA_NET DRB_MEDIA_REPO
  fi
}

DoInstallCommon() {
  SetInstallVariables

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

# Writes the Dr. Bash environment variables to ~/.bashrc.d/drbash.sh, and offers to add the loop that reads ~/.bashrc.d
# to ~/.bashrc (-a adds it without asking).
#
# TODO: Just because this was once necessary doesn't mean that it is still necessary. We wrote these variable to .bashrc when there wasn't any other option. But now we have global.conf and media-scripts.conf just sitting there with their thumbs up their asses. We should try writing these values there and then make sure everything still works without any of these being defined in the terminal environment. If so, then we can drop this whole .bashrc mess entirely. 
ShowSalutation() {
  # The scripts run as child processes, so the variables must be exported.
  declare -a setvars
  setvars+=("export DRB_LIB=\"$DRB_LIB\"")
  setvars+=("export DRB_SRC=\"$DRB_SRC\"")
  setvars+=("export DRB_SRC_NET=\"$DRB_SRC_NET\"")
  setvars+=("export DRB_ENV=\"$DRB_ENV\"")
  setvars+=("export DRB_BIN=\"$DRB_BIN\"")
  setvars+=("export DRB_DATA=\"$DRB_DATA\"")
  setvars+=("export DRB_EDITION=\"$edition\"")
  if MediaInstall; then
    setvars+=("export DRB_MEDIA_NET=\"$DRB_MEDIA_NET\"")
    setvars+=("export DRB_MEDIA_LIB=\"$DRB_MEDIA_LIB\"")
    setvars+=("export DRB_MEDIA_REPO=\"$DRB_MEDIA_REPO\"")
    setvars+=("export DRB_MEDIA_STAGING=\"\$DRB_MEDIA_REPO/Staging\"")
    setvars+=("export DRB_MEDIA_EXTS=\"mp4 avi\"")
#    setvars+=("export MEDIAUSER=\"$MEDIAUSER\"")
#    setvars+=("export MEDIAGROUP=\"$MEDIAGROUP\"")
  fi

  mkdir -p "$BASHRC_DIR"
  { echo "$BASHRC_FILE_HEADER"; printf "%s\n" "${setvars[@]}"; } > "$BASHRC_FILE"

  printf "%b\n" "We're done here, but you're not quite done yet."
  if MediaInstall; then
    printf "%b\n" "Regarding the media scripts specifically, you've still got some configuring to do."
    printf "%b\n" "See the README.md file for all of the details about the configuration settings you can monkey with using drbashctl."
  fi
  echo
  printf "%b\n" "Your Dr. Bash environment variables are in $BASHRC_FILE."

  if grep -qs '\.bashrc\.d' ~/.bashrc; then
    printf "%b\n" "Your ~/.bashrc already reads ~/.bashrc.d, so you're all set."
  else
    printf "%b\n" "For your shell to see them, your ~/.bashrc needs these lines at the end:"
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
      printf "%b\n" "Add them yourself, or put the export lines from $BASHRC_FILE wherever you like to keep that sort of thing."
    fi
  fi
  printf "%b\n" "However, there is still one last thing we cannot do, and that is to reload that file into your environment."
  printf "%b\n" "So you either need to run: source ~/.bashrc or log out and log back in. Then you can play with all of our dangly bits!"
}

# Creates the global configuration file, unless there already is one.
InstallGlobalConfig() {
  local config_file="${DRB_DATA%/}/global.conf"
  [[ -e "$config_file" ]] && return 0

  cat > "$config_file" <<'CONF'
# Dr. Bash global configuration. This file is sourced, so it's plain Bash.
# View or change a setting with: drbashctl global KEY [VALUE]
# Booleans accept true/false, yes/no, or 1/0 (any case).

# Colored text in log messages
DRB_LOG_COLOR=yes

# Timestamp on each log message
DRB_LOG_TIMESTAMPS=no

# Log level label (e.g. ERROR) on each log message
DRB_LOG_LABELS=no
CONF
}

# The Dr. Bash environment variables go in a file of their own, which ~/.bashrc reads. The uninstaller deletes the file
# and never touches ~/.bashrc.
declare -r BASHRC_DIR="$HOME/.bashrc.d"
declare -r BASHRC_FILE="$BASHRC_DIR/drbash.sh"
declare -r BASHRC_FILE_HEADER="# Dr. Bash environment variables, written by the installer. ./install -u deletes this file."
# The lines that the installer offers to add to ~/.bashrc.
declare -ra BASHRC_LOOP=(
  "# Source the files in ~/.bashrc.d (added by the Dr. Bash installer)"
  "if [ -d ~/.bashrc.d ]; then"
  "  for rc in ~/.bashrc.d/*; do"
  "    [ -f \"\$rc\" ] && . \"\$rc\""
  "  done"
  "  unset rc"
  "fi"
)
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
    printf 'DRB_MEDIA_REPO=%q\n' "$DRB_MEDIA_REPO"
    echo
    echo "# Where new media lands before it's processed"
    printf 'DRB_MEDIA_STAGING=%q\n' "${DRB_MEDIA_REPO%/}/Staging"
    echo
    echo "# File extensions of media files (case doesn't matter). The media scripts leave every other file alone."
    echo "DRB_MEDIA_EXTS='mp4 avi'"
    echo
    echo "# Where findvideo saves playlists"
    printf 'DRB_MEDIA_PLAYLISTS=%q\n' "$HOME/Videos/Playlists"
    echo
    echo "# Maps a server path to the path your client machines use, for playlists: PATH=DRIVE_LETTER|UNC|URL"
    echo "#DRB_MEDIA_MAP='/share/videos/=Z'"
    echo
    echo "# Display media properties in compact (one line) form"
    echo "DRB_MEDIA_COMPACT=true"
    echo
    echo "# findvideo searches the media repository (true) or the current directory (false)"
    echo "DRB_MEDIA_REPOSEARCH=true"
    echo
    echo "# The owner and group that setperms gives media files. Default: whoever runs it, and users"
    echo "#DRB_MEDIA_USER=$(whoami)"
    echo "#DRB_MEDIA_GROUP=users"
  } > "$data/media-scripts.conf"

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
    if [[ -z "$DRB_MEDIA_REPO" ]]; then
      printf "%b\n" "No media repo? No problem. We'll just skip the media module..."
      media="no"
    fi
  fi

  MediaInstall && edition="Full" || edition="Lite"
  # mkbinlink reads it.
  export DRB_EDITION="$edition"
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
  MediaInstall && InstallMediaConfig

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

  ShowSalutation
}

# Removes what the installer put on the system: the links in DRB_BIN that point into DRB_SRC, the man pages,
# DRB_SRC (for a developer installation, only the link: the repository stays) and ~/.bashrc.d/drbash.sh.
# DRB_DATA (the settings) goes too if the user says so, or with -p (purge). ~/.bashrc is never changed.
# Not removed: .NET and the package repositories (other programs may use them), and from a developer installation the
# drbash group and the group permissions of /usr/local and /usr/local/bin.
DoUninstall() {
  local src="${DRB_SRC:-/usr/local/DrBash}" bin="${DRB_BIN:-/usr/local/bin}" data="${DRB_DATA:-$HOME/.DrBash}"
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

  if [[ -f "$BASHRC_FILE" ]]; then
    rm -f "$BASHRC_FILE"
    rmdir --ignore-fail-on-non-empty "$BASHRC_DIR"
    echo "Removed $BASHRC_FILE. The lines in your ~/.bashrc that read ~/.bashrc.d stay: they don't hurt anybody."
  fi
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
  echo "Not removed: .NET and the package repositories that the installer added (other programs may use them)."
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
