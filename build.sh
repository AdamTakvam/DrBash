#!/usr/bin/env bash
set -euo pipefail

# Compiles a .NET program into a folder of the build directory, without debug files and documentation.
# $1 = the project file, $2 = the output folder
PublishProgram() {
  dotnet publish "$1" --configuration Release \
    --runtime linux-x64 --self-contained false --output "$2" --verbosity quiet
  rm -f "$2"/*.pdb "$2"/*.xml
}

# Replaces the .NET programs' source in a build directory with the compiled programs.
# Each program has a link at the top of its .NET directory (for example media.net/media-dedupe ->
# VideoDeduper/bin/Release/net10.0/VideoDeduper). The program is published into the folder that the link points to,
# so the link works in the installed copy too. mkbinlink then links it in DRB_BIN.
# $1 = the build directory (for example ../build/DrBash)
PublishDotnet() {
  local build_dir="$1"

  # The .NET 10 SDK is necessary to build.
  dotnet/dotnet-apt.sh sdk || exit 1

  # The media module has only programs: its libraries and tests are not part of the release.
  rm -rf "$build_dir/media.net"
  mkdir -p "$build_dir/media.net"

  local dir link target
  for dir in dotnet media.net; do
    for link in "$dir"/*; do
      [[ -L "$link" ]] || continue
      target="$(readlink "$link")"
      [[ "/$target" == */bin/* ]] || continue
      PublishProgram "$dir/${target%%/*}"/*.csproj "$build_dir/$dir/$(dirname "$target")"
      cp -P "$link" "$build_dir/$dir/"
    done
  done
}


BuildTarget() {
  case "$1" in
    clean)
      rm -rf ../build
      ;;
    package)
      rm -rf ../build/DrBash
      mkdir -p ../build/DrBash
      cp -r * ../build/DrBash
      rm -f ../build/DrBash/CLAUDE.md ../build/DrBash/AGENTS.md    # Notes for Claude and Codex, not part of the release
      rm -f ../build/DrBash/install.log                              # The log of install-dev.sh
      PublishDotnet ../build/DrBash
      chmod +x ../build/DrBash/install.sh
      (cd ../build && tar czf DrBash.tar.gz DrBash/)
      rm -rf ../build/DrBash
      echo "Package created at ../build/DrBash.tar.gz"
      ;;
    install)
      chmod +x ./install
      ./install
      ;;
    *)
      echo "Usage: $0 [clean|all|package|install]"
      exit 1
      ;;
  esac
}

if [ "${1,,}" == 'all' ]; then
  BuildTarget clean
  BuildTarget package
else
  BuildTarget "$1"
fi
