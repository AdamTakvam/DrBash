#!/usr/bin/env bash
set -euo pipefail

# Compiles a .NET program into a folder of the build directory, without debug files and documentation.
# $1 = the project file, $2 = the output folder
PublishProgram() {
  dotnet publish "$1" --configuration Release \
    --runtime linux-x64 --self-contained false --output "$2" --verbosity quiet
  rm -f "$2"/*.pdb "$2"/*.xml
}

# Replaces the .NET source in a build directory with the compiled programs.
# $1 = the build directory (for example ../build/full)
PublishDotnet() {
  local build_dir="$1"

  # The .NET SDK is necessary to build. dotnet.env.sh finds an SDK in ~/.dotnet.
  if ! command -v dotnet >/dev/null; then
    source dotnet/dotnet.env.sh
  fi

  rm -rf "$build_dir/media.net"

  PublishProgram media.net/VideoDeduper/VideoDeduper.csproj "$build_dir/media.net/VideoDeduper"
  # mkbinlink names the link after the file, so the program file gets the command name.
  # The program finds VideoDeduper.dll by the name that is inside the program file.
  mv "$build_dir/media.net/VideoDeduper/VideoDeduper" "$build_dir/media.net/VideoDeduper/media-dedupe"

  # The program file already has the command name: findvideo.net (findvideo.sh stays findvideo).
  PublishProgram media.net/FindVideo/FindVideo.csproj "$build_dir/media.net/FindVideo"
}


BuildTarget() {
  case "$1" in
    clean)
      rm -rf ../build
      ;;
    full)
      rm -rf ../build/full
      mkdir -p ../build/full
      cp -r * ../build/full
      rm -f ../build/full/CLAUDE.md      # Notes for Claude, not part of the release
      PublishDotnet ../build/full
      chmod +x ../build/full/install.sh
      (cd ../build && tar czf DrBash-full.tar.gz full/)
      rm -rf ../build/full
      echo "Full build created at ../build/DrBash-full.tar.gz"
      ;;
    lite)
      rm -rf ../build/lite
      mkdir -p ../build/lite
      cp -r * ../build/lite
      rm -f ../build/lite/CLAUDE.md
      rm -rf ../build/lite/media.shd ../build/lite/media.net
      chmod +x ../build/lite/install.sh
      (cd ../build && tar czf DrBash-lite.tar.gz lite/)
      rm -rf ../build/lite
      echo "Lite build created at ../build/DrBash-lite.tar.gz"
      ;;
    install)
      chmod +x ./install
      ./install
      ;;
    *)
      echo "Usage: $0 [clean|all|full|lite|install]"
      exit 1
      ;;
  esac
}

if [ "${1,,}" == 'all' ]; then
  BuildTarget clean
  BuildTarget lite
  BuildTarget full
else
  BuildTarget "$1"
fi
