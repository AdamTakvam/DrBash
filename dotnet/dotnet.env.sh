# Source me!

# Ensure your shell can find a .NET installed in ~/.dotnet (source from your .bashrc).
# Only if it is there: a DOTNET_ROOT that points to nothing hides a .NET installed from packages.
if [[ -d "$HOME/.dotnet" ]]; then
  export DOTNET_ROOT="$HOME/.dotnet"
  export PATH="$DOTNET_ROOT:$DOTNET_ROOT/tools:$PATH"
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1
