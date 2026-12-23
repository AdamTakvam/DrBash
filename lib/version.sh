# vim: filetype=bash

# The Dr. Bash release version. config.sh (GetDrBashVersion) and install.sh read it from here.
# The C# port keeps a copy: change Config.DrBashVersion in dotnet/Lib/Config.cs with it.
# Safe to source before Dr. Bash is installed (install.sh does).

[[ $__version ]] && return 0
declare -g __version=1

declare -g DRBASH_VERSION="0.7"
