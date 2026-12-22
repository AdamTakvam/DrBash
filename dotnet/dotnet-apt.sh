#!/bin/bash

# Installs .NET 10 with apt, if it is not installed.
# The package comes from the distribution if it has it, or else from the Microsoft package repository.
# The packages install .NET in /usr/share/dotnet (or /usr/lib/dotnet), where the .NET programs look for it.
# Usage: dotnet-apt.sh runtime|sdk

case "$1" in
  runtime) package="dotnet-runtime-10.0" ;;
  sdk)     package="dotnet-sdk-10.0" ;;
  *)       echo "Usage: $(basename "$0") runtime|sdk" >&2; exit 1 ;;
esac

# True if .NET 10 (the runtime, or the SDK) is installed where a .NET program looks for it.
IsInstalled() {
  local root subdir="shared/Microsoft.NETCore.App"
  [[ "$package" == dotnet-sdk-* ]] && subdir="sdk"
  for root in "${DOTNET_ROOT:-}" "$(cat /etc/dotnet/install_location 2>/dev/null)" /usr/lib/dotnet /usr/share/dotnet; do
    [[ -n "$root" ]] || continue
    compgen -G "${root%/}/$subdir/10.*" >/dev/null && return 0
  done
  return 1
}

IsInstalled && exit 0

if ! command -v apt-get >/dev/null; then
  echo "Error: .NET 10 ($package) is not installed, and we can only install it with apt. Install it yourself." >&2
  exit 1
fi

echo "Installing $package..."
sudo apt-get update -qq

if ! apt-cache show "$package" >/dev/null 2>&1; then
  # The Microsoft repository has a configuration package for each distribution and version.
  id="$(. /etc/os-release && echo "$ID")"
  version_id="$(. /etc/os-release && echo "$VERSION_ID")"
  echo "Adding the Microsoft package repository for $id $version_id..."
  command -v curl >/dev/null || sudo apt-get install -y -qq curl ca-certificates
  deb="$(mktemp --suffix=.deb)"
  if ! curl -fsSL -o "$deb" "https://packages.microsoft.com/config/$id/$version_id/packages-microsoft-prod.deb"; then
    rm -f "$deb"
    echo "Error: Microsoft has no package repository for $id $version_id. Install .NET 10 ($package) yourself." >&2
    exit 1
  fi
  sudo dpkg -i "$deb"
  rm -f "$deb"
  sudo apt-get update -qq
fi

sudo apt-get install -y "$package" || exit 1

if ! IsInstalled; then
  echo "Error: .NET 10 ($package) is still not found after the installation." >&2
  exit 1
fi
