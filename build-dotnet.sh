#!/usr/bin/env bash
set -euo pipefail

# Compiles all .NET code in dotnet/ and media.net/.
# A folder with a solution file (*.slnx or *.sln) is built by its solutions.
# A folder without one (dotnet/: no solution file, by decision) is built by each of its projects.
# Arguments are passed on to every `dotnet build` (for example: --configuration Release).

cd "$(dirname "$(realpath "$0")")"

# The .NET 10 SDK is necessary to build. If it is missing, it is installed with apt.
if ! dotnet --list-sdks 2>/dev/null | grep -q '^10\.'; then
  dotnet/dotnet-apt.sh sdk || exit 1
fi

failed=()

# $1 = a solution or project file; the other arguments go to dotnet build
Build() {
  local target="$1"
  shift
  echo "=== $target"
  if ! dotnet build "$target" "$@"; then
    failed+=("$target")
  fi
}

for dir in dotnet media.net; do
  mapfile -t solutions < <(find "$dir" -maxdepth 1 -name '*.slnx' -o -name '*.sln' | sort)
  if (( ${#solutions[@]} )); then
    targets=("${solutions[@]}")
  else
    mapfile -t targets < <(find "$dir" -name '*.csproj' -not -path '*/bin/*' -not -path '*/obj/*' | sort)
  fi
  for target in "${targets[@]}"; do
    Build "$target" "$@"
  done
done

if (( ${#failed[@]} )); then
  echo "Build failed: ${failed[*]}" >&2
  exit 1
fi
echo "All .NET builds succeeded."
