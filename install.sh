#!/bin/bash

Help() {
  tabs 4
  echo "Dr. Bash v0.6 installation utility"
  echo
  echo "Usage: ./install [edition]"
  echo
  echo "edition"
  echo -e "\tfull\tFull installation (includes all optional modules) [Default]"
  echo -e "\ylite\tIncludes only the core libraries and some standard utilities."
  echo
  echo "Which edition should I choose?"
  echo "The general guidance is that users should install the full edition and people wanting to write their own modules using Dr. Bash as a development platform only need a lite install."
  echo "But, pragmatically, where things sit right now, it's all about whether or not you want the media library module. If your situation is anything other than a Linux server hosting videos to client workstations (ideally running Windows for full feature compatability) then you might as well just go with the lite edition because the media module is huge and complex and will get in your way if you don't want it. For example, if you perform a full install right now, the very first prompt will ask for the location of your media repository. If you don't have one, this question might be distressing. But we don't want to distress you. So if you just press <enter> when you see that question, we quietly switch you to the lite install because we're helpful like that."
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

DoInstallCommon() {
  DRB_LIB="/usr/local/lib/"
  DRB_SRC="/usr/local/src/"
  DRB_ENV="/usr/local/env/"
  DRB_BIN="/usr/local/bin"
  DRB_DATA="$HOME/.DrBash"
  # mkbinlink reads these. Without the export, it looks for scripts in /usr/local, not /usr/local/src.
  export DRB_LIB DRB_SRC DRB_ENV DRB_BIN DRB_DATA

  for dir in "$DRB_LIB" "$DRB_SRC" "$DRB_ENV" "$DRB_BIN" "$DRB_DATA"; do 
    sudo mkdir -p "$dir"
    sudo chown -R $(whoami):users "$dir"
    find . -type d -exec sudo chmod 775 '{}' \;
  done
}

InstallCorrupted() {
  echo "Error: The installation source is corrupt. We're sorry. We screwed up. Check our GitHub for a new edition soon!"
  exit 1
}

ShowSalutation() {
  # The scripts run as child processes, so the variables must be exported.
  declare -a setvars
  setvars+=("export DRB_LIB=\"$DRB_LIB\"")
  setvars+=("export DRB_SRC=\"$DRB_SRC\"")
  setvars+=("export DRB_ENV=\"$DRB_ENV\"")
  setvars+=("export DRB_BIN=\"$DRB_BIN\"")
  setvars+=("export DRB_DATA=\"$DRB_DATA\"")
  setvars+=("export DRB_EDITION=\"$edition\"")
  if FullInstall; then
    setvars+=("export DRB_MEDIA_LIB=\"$DRB_MEDIA_LIB\"")
    setvars+=("export DRB_MEDIA_REPO=\"$DRB_MEDIA_REPO\"")
  fi

  printf "%b\n" "We're done here, but you're not quite done yet."
  if FullInstall; then
    printf "%b\n" "Regarding the media scripts specifically, you've still got some configuring to do."
    printf "%b\n" "See the README.md file for all of the details about the configuration settings you can monkey with using drbashctl."
  fi
  echo
  printf "%b\n" "Additionally, you're going to want to add these lines, exactly as shown, anywhere you want in your ~/.bashrc file:"
  printf "\t%s\n" "${setvars[@]}"
  echo
  printf "%b\n" "Lastly, run \"source ~/.bashrc\" (without quotes) to reinitialize your environment and complete the installation process."
  echo
  printf "%b\n" "We don't edit people's startup files automatically because a lot of folks are picky about how their shit is set up."
  echo
  read -n1 -p "But would you like us to just cram those lines onto the end of your ~/.bashrc, no questions asked (y/N)? " choice; echo
  if [[ "${choice,,}" == 'y' ]]; then
    # A line that is already in the file (from an earlier installation) is not added again.
    declare -a newvars=()
    local line
    for line in "${setvars[@]}"; do
      grep -qxF -- "$line" ~/.bashrc 2>/dev/null || newvars+=("$line")
    done
    if [[ ${#newvars[@]} -gt 0 ]]; then
      { echo; echo "# Dr. Bash (added by the installer)"; printf "%s\n" "${newvars[@]}"; } >> ~/.bashrc
    fi
    printf "%b\n" "We told you it wouldn't hurt! You let us stuff those lines right up your boot file like pro! We're proud of you!"
    printf "%b\n" "However, there is still one last thing we cannot do, and that is to reload that file into your environment."
    printf "%b\n" "So you either need to run: source ~/.bashrc or log out and log back in. Then you can play with all of our dangly bits!"
  else
    printf "%b\n" "We don't blame you. We're liable to shove things just any old place. It could get awkward!"
  fi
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

# Creates the media module's data files, skipping any that already exist.
# Line 1 of each is a comment saying what the file is for (the scripts skip # lines).
# The lists are one entry per line: media-config.sh reads them with ReadDataFile().
InstallMediaConfig() {
  local data="${DRB_DATA%/}"

  [[ -e "$data/media-fixtitle-abbr.shdata" ]] || printf '%s\n' \
    "# Set of abbreviations or other words that should appear in all caps in media titles." \
    HD VHS DVD HD-DVD VOD PG PG-13 XXX > "$data/media-fixtitle-abbr.shdata"

  [[ -e "$data/media-fixtitle-filler.shdata" ]] || printf '%s\n' \
    "# Set of words that should appear in lowercase in media titles." \
    a an the and but or nor for so yet as at by in of on per to up via with from into onto upon over off out \
    > "$data/media-fixtitle-filler.shdata"

  [[ -e "$data/media-fixtitle-delete.shdata" ]] || printf '%s\n' \
    "# Set of words or regex patterns that if matched in a media file's title will cause it to be deleted. This is usually only used for backup and temporary files." \
    '~$' \
    '\.part$' \
    > "$data/media-fixtitle-delete.shdata"

  [[ -e "$data/media-fixtitle-patterns.shdata" ]] || printf '%s\n' \
    "# Set of words or regex patterns that will be removed from media titles." \
    "()" > "$data/media-fixtitle-patterns.shdata"

  # There's no sensible default for tags (they're whatever you made up), so this is just an example of the syntax
  [[ -e "$data/media-fixtags-tagfixes.shdata" ]] || printf '%s\n' \
    "# Set of replacement patterns used to normalize media tags." \
    "([favorite]='fav')" > "$data/media-fixtags-tagfixes.shdata"

  [[ -e "$data/media-fixtags-autotags.shdata" ]] || printf '%s\n' \
    "# Set of words or regex patterns that, if found in a media title, add the tag given as the value." \
    "()" > "$data/media-fixtags-autotags.shdata"
}

# True if the .NET 10 runtime is where a .NET program looks for it.
HasDotnetRuntime() {
  local root
  for root in "${DOTNET_ROOT:-}" "$(cat /etc/dotnet/install_location 2>/dev/null)" /usr/lib/dotnet /usr/share/dotnet; do
    [[ -n "$root" ]] || continue
    compgen -G "${root%/}/shared/Microsoft.NETCore.App/10.*" >/dev/null && return 0
  done
  return 1
}

# The media module includes VideoDeduper (media-dedupe) and findvideo.net, which need the .NET 10 runtime and ffmpeg.
# The runtime comes from the distribution's packages if they have it, or else from the Microsoft package repository.
InstallMediaRequirements() {
  if ! command -v apt-get >/dev/null; then
    HasDotnetRuntime && command -v ffmpeg >/dev/null && return 0
    printf "%b\n" "Error: The media module needs the .NET 10 runtime and ffmpeg, and we can only install them with apt."
    printf "%b\n" "Install them yourself, then run this installer again."
    return 1
  fi

  local -a packages=()
  command -v ffmpeg >/dev/null || packages+=(ffmpeg)
  HasDotnetRuntime || packages+=(dotnet-runtime-10.0)
  [[ ${#packages[@]} -eq 0 ]] && return 0

  printf "%b\n" "Installing ${packages[*]}..."
  sudo apt-get update -qq

  if [[ " ${packages[*]} " == *" dotnet-runtime-10.0 "* ]] && ! apt-cache show dotnet-runtime-10.0 >/dev/null 2>&1; then
    # The Microsoft repository has a configuration package for each distribution and version.
    local id version_id deb
    id="$(. /etc/os-release && echo "$ID")"
    version_id="$(. /etc/os-release && echo "$VERSION_ID")"
    printf "%b\n" "Adding the Microsoft package repository for $id $version_id..."
    command -v curl >/dev/null || sudo apt-get install -y -qq curl ca-certificates
    deb="$(mktemp --suffix=.deb)"
    if ! curl -fsSL -o "$deb" "https://packages.microsoft.com/config/$id/$version_id/packages-microsoft-prod.deb"; then
      rm -f "$deb"
      printf "%b\n" "Error: Microsoft has no package repository for $id $version_id. Install the .NET 10 runtime yourself, then run this installer again."
      return 1
    fi
    sudo dpkg -i "$deb"
    rm -f "$deb"
    sudo apt-get update -qq
  fi

  sudo apt-get install -y "${packages[@]}" || return 1
  if ! HasDotnetRuntime; then
    printf "%b\n" "Error: The .NET 10 runtime is still not found after the installation."
    return 1
  fi
}

# Copies the compiled VideoDeduper and links it as media-dedupe. Run from the build directory.
# A new installation keeps the user's appsettings.json, and puts the new defaults in appsettings.json.default.
InstallVideoDeduper() {
  local dir="${DRB_SRC%/}/media.net/VideoDeduper"
  local saved_settings=""

  if [[ -f "$dir/appsettings.json" ]]; then
    saved_settings="$(mktemp)"
    sudo cp "$dir/appsettings.json" "$saved_settings" || return 1
  fi

  sudo rm -rf "$dir"
  sudo mkdir -p "$dir"
  sudo cp -r media.net/VideoDeduper/. "$dir/"

  if [[ -n "$saved_settings" ]]; then
    sudo mv "$dir/appsettings.json" "$dir/appsettings.json.default"
    # mktemp made the saved copy readable only by its owner. All users must be able to read the settings.
    sudo install -m 644 "$saved_settings" "$dir/appsettings.json"
    rm -f "$saved_settings"
    printf "%b\n" "Kept your VideoDeduper settings. The new defaults are in $dir/appsettings.json.default."
  fi

  # -q replaces an earlier link without a prompt.
  "$DRB_SRC/mkbinlink" -q "$dir/media-dedupe"
}

# Copies the compiled findvideo.net and links it as findvideo.net. Run from the build directory.
InstallFindVideo() {
  local dir="${DRB_SRC%/}/media.net/FindVideo"

  sudo rm -rf "$dir"
  sudo mkdir -p "$dir"
  sudo cp -r media.net/FindVideo/. "$dir/"

  # -q replaces an earlier link without a prompt.
  "$DRB_SRC/mkbinlink" -q "$dir/findvideo.net"
}

InstallManpages() {
  local MAN_REPO="/usr/local/share/man/man1"
  sudo mkdir -p "$MAN_REPO"
  sudo mv *.gz "$MAN_REPO"
  sudo mandb 1>/dev/null
}

VerifyInstallerIntegrity() {
  case "${edition,,}" in     # edition is "Full" or "Lite"
    full) 
      [[ -d full && -x full/media.net/VideoDeduper/media-dedupe && -x full/media.net/FindVideo/findvideo.net ]] || InstallCorrupted ;;
    lite) 
      [[ -d lite ]] || InstallCorrupted ;;
    *)
      Help
      exit 1 ;;
  esac
}

FullInstall() {
  [[ "$edition" == "Full" ]] && return 0 || return 1
}

DoInstall() {

  printf "%b\n" "Installing Dr. Bash ($edition)..."
  
  if FullInstall; then
    
    read -p "Where is your media repository located? " DRB_MEDIA_REPO

    if [[ -z "$DRB_MEDIA_REPO" ]]; then
      printf "%b\n" "No media repo? No problem. We'll just switch you to the lite install..."
      edition="Lite"
      read -n1 -s -r -p "Press any key to continue..."; echo
      read -n1 -p "Are you feeling confused and getting panicky right now, afraid that you've made a mistake? (Y/n)? " mistake; echo
      if [[ "${mistake,,}" != 'n' ]]; then   # Y is the default
        printf "%b\n" "Yeah, we thought so. We're just going to let you out of the installer without any harm done."
        printf "%b\n" "The next thing you want to do is run: ./install -h"
        printf "%b\n" "That should thoroughly explain what's going on so that you can complete this installation confidently."
        exit 1
      fi
    fi
  fi

  # Before any change, so that a failure leaves the system as it was.
  if FullInstall; then
    InstallMediaRequirements || exit 1
  fi

  DoInstallCommon
  InstallGlobalConfig
  FullInstall && InstallMediaConfig

  FullInstall && cd full || cd lite 
  sudo cp -r lib/* "$DRB_LIB"
  sudo cp -r env/* "$DRB_ENV"
  sudo cp -r *.shd "$DRB_SRC" 2>/dev/null || true
  sudo cp * "$DRB_SRC"

  # The media scripts load their libraries from $DRB_MEDIA_LIB
  if FullInstall; then
    DRB_MEDIA_LIB="${DRB_SRC%/}/media.lib"
    sudo cp -r media.lib "$DRB_MEDIA_LIB"
  fi

  "$DRB_SRC/mkbinlink"
  FullInstall && InstallVideoDeduper
  FullInstall && InstallFindVideo

  InstallManpages

  ShowSalutation
}

declare -g edition
[[ "${1,,}" == full ]] && edition="Full" || edition="Lite"

VerifyInstallerIntegrity

DoInstall
