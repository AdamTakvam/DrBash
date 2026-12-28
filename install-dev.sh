#!/bin/bash

# Dr. Bash developer installation: an alternative to ./install.
# Dr. Bash runs from this repository (DRB_SRC is a link to it), so a change in the repository takes effect at once.
# Developer machines are assumed to be single-user systems with sudo.
# A developer has the media module's code, so it is always installed, with the media repository ~/Videos (change it in
# $DRB_DATA/media-scripts.conf, or give it with -a=REPO). Everything the installation writes goes to the screen and to
# install.log. With -a, there are no questions: Visual Studio Code is installed, and ~/.bashrc gets the lines that read the settings.

repo="$(dirname "$(realpath "$0")")"
cd "$repo" || exit 1

# ParseAutoOption, SetInstallVariables, MoveOldConfig, InstallGlobalConfig, InstallMediaConfig, InstallManpages, ShowSalutation
source "$repo/install.sh"

Help() {
  tabs 4
  echo "Dr. Bash developer installation utility"
  echo
  echo "Usage: ./install-dev.sh [-a[=REPO]]"
  echo
  echo -e "\t-a, --auto, -q, --quiet [=REPO]"
  echo -e "\t\tFully automated installation: no questions. REPO is your media repository (default: ~/Videos)."
  echo -e "\t\tVisual Studio Code is installed, and we add the lines to your ~/.bashrc that read your settings."
  echo -e "\t-h\tDisplay this help text."
  echo
  echo "Dr. Bash runs from this repository: /usr/local/DrBash links to it."
  echo "The installer makes /usr/local and /usr/local/bin writable for the drbash group, installs the .NET 10 SDK if"
  echo "necessary, builds the .NET programs, and links the scripts and programs in /usr/local/bin. The media module is"
  echo "always installed, with the media repository ~/Videos: change it in ~/.config/DrBash/media-scripts.conf. It also"
  echo "offers to install Visual Studio Code, and to add the lines to your ~/.bashrc that read the .conf files in"
  echo "~/.config/DrBash (settings and environment variables). Everything goes to the screen and to install.log in the"
  echo "repository."
  echo
  echo "To uninstall: ./install -u"
}

# Writes the name of an installation step, with the time.
Step() {
  printf "\n[%(%F %T)T] %s\n" -1 "$*"
}

ParseDevCLI() {
  while [[ -n "$1" ]]; do
    ParseAutoOption "$1" || case "$1" in
      -h | --help | [^-]*) Help; exit 0 ;;
      *)                   echo "Error: Option not recognized: $1"; exit 1 ;;
    esac
    shift
  done
}

# The steps in the "Dr. Bash developer installation procedure" in bonus/bashrc.
# The drbash group can write to /usr/local and /usr/local/bin, and $DRB_SRC is a link to the repository.
SetupDeveloperAccess() {
  getent group drbash >/dev/null || sudo addgroup drbash
  id -nG "$USER" | grep -qw drbash || sudo usermod -aG drbash "$USER"
  sudo chown :drbash /usr/local /usr/local/bin
  sudo chmod 775 /usr/local /usr/local/bin

  if [[ -L "$DRB_SRC" ]]; then
    sudo ln -sfn "$repo" "$DRB_SRC"
  elif [[ -e "$DRB_SRC" ]]; then
    echo "Error: $DRB_SRC is there, and it is not a link (a regular installation?). Remove it, then run this installer again."
    exit 1
  else
    sudo ln -s "$repo" "$DRB_SRC"
  fi
}

# Adds the Visual Studio Code package repository if necessary, and installs Code if the user wants it (-a: yes).
InstallCode() {
  if ! grep -rqs 'packages.microsoft.com/repos/code' /etc/apt/sources.list /etc/apt/sources.list.d/; then
    echo "Adding the Visual Studio Code package repository..."
    command -v curl >/dev/null || sudo apt-get install -y -qq curl ca-certificates
    command -v gpg >/dev/null || sudo apt-get install -y -qq gnupg
    # The same key file and sources file that the code package itself writes, so that they do not conflict.
    curl -fsSL https://packages.microsoft.com/keys/microsoft.asc | sudo gpg --dearmor --yes -o /usr/share/keyrings/microsoft.gpg
    printf "%s\n" "Types: deb" "URIs: https://packages.microsoft.com/repos/code" "Suites: stable" "Components: main" \
      "Architectures: $(dpkg --print-architecture)" "Signed-By: /usr/share/keyrings/microsoft.gpg" \
      | sudo tee /etc/apt/sources.list.d/vscode.sources >/dev/null
    sudo apt-get update -qq
  fi

  command -v code >/dev/null && return 0
  local choice='y'
  [[ "$auto" == "yes" ]] || { read -n1 -p "Do you want to install Visual Studio Code (y/N)? " choice; echo; }
  [[ "${choice,,}" == 'y' ]] && sudo apt-get install -y code
}

DoInstallDev() {
  Step "Installing Dr. Bash (developer installation from $repo)"

  # The media module, with the repository of -a=REPO or the default.
  media="yes"
  edition="Full"
  export DRB_EDITION="$edition"
  DRB_MEDIA_REPO="${mediaRepo:-$HOME/Videos}"
  DRB_MEDIA_REPO="${DRB_MEDIA_REPO/#\~/$HOME}"
  SetInstallVariables

  Step "The drbash group, /usr/local permissions, and the link $DRB_SRC -> $repo"
  SetupDeveloperAccess

  Step "Configuration files in $DRB_DATA (existing files stay as they are)"
  MoveOldConfig || exit 1
  mkdir -p "$DRB_DATA"
  InstallGlobalConfig
  InstallMediaConfig
  AskMediaSetup
  Step "The owner and group of the media files"
  SetupMediaOwner
  RemoveOldStartupFile
  RemoveRetiredFiles

  Step "The .NET 10 SDK"
  dotnet/dotnet-apt.sh sdk || exit 1
  dotnet --list-sdks

  Step "Building the .NET programs (Release)"
  ./build-dotnet.sh --configuration Release || exit 1

  Step "Visual Studio Code"
  InstallCode

  Step "Links in $DRB_BIN"
  # The answer to mkbinlink's question: link them All.
  "$DRB_SRC/mkbinlink" <<< "a"

  Step "Man pages"
  InstallManpages

  Step "Samba"
  SetupSamba

  Step "Done"
  ShowSalutation
}

ParseDevCLI "$@"
{ DoInstallDev; } 2>&1 | tee -a "$repo/install.log"
exit "${PIPESTATUS[0]}"
