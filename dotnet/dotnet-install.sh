#!/bin/bash

source ./dotnet.env.sh

version="${1:-8.0}"

# install .NET SDK under ~/.dotnet
curl -sSL https://dot.net/v1/dotnet-install.sh | bash /dev/stdin -c "$version" -i "$HOME/.dotnet"

# The new .NET comes first in the PATH, and DOTNET_ROOT is where the dotnet that the shell finds lives
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_ROOT="$(dirname "$(realpath "$(which dotnet)")")"

# now install the tool
dotnet tool install -g dotnet-script
