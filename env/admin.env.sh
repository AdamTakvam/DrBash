# Administrative tools
# Sourced in .bashrc to use from command line

# source "${DRB_ENV:-.}/env-common.sh"

# Runs a command as root with your Dr. Bash settings, HOME and language, but without the rest of your environment.
# Not every sudo has -E (sudo-rs, in Ubuntu 26.04, doesn't). The list is the same as in lib/run.sh (_Run_RootEnv).
# + $@ = The command and its parameters
sudoenv() {
  local var
  local -a vars
  vars=()
  while IFS= read -r -d '' var; do
    case "${var%%=*}" in
      DRB_* | MEDIAUSER | MEDIAGROUP | HOME | XDG_DATA_HOME | XDG_CONFIG_HOME | LANG | LANGUAGE | LC_* | COLOR | VERBOSE | DEBUG | QUIET)
        vars+=("$var") ;;
    esac
  done < <(env -0)
  sudo env "${vars[@]}" "$@"
}

# Run vim as root, but still use the current user settings
# $1 = File you wish to edit
sudovim() {
  sudoenv vim -u "$HOME/.vimrc" "$@"
}
# export -f sudovim

# Delete files as root (workaround for not having env variables set correctly)
sudorm() {
  sudoenv rm "$@"
}

sudomv() {
  # Future: detect glob pattern or regex in destination
  #   and launch better tools to handle intelligent moves/renames
  sudoenv mv "$@"
}

sudocp() {
  sudoenv cp "$@"
}

killproc() {
  process="$1"
  [ -z "$process" ] && { echo "Error: No process name specified"; return 1; }

  sudo bash -c "ps -ef | grep "$process" | awk '{ print $2 }' | xargs kill"
}

# Kill and restart KDE Plasma when some plugin goes crazy and eats up all your memory.
# Waits for the old one to quit (only one can run at a time). If it hasn't after 10 seconds, it gets killed the hard way.
restart-kde() {
  timeout 10 killall -q -w -u "$(id -un)" plasmashell
  [[ $? == 124 ]] && killall -q -w -KILL -u "$(id -un)" plasmashell
  nohup plasmashell >/dev/null 2>&1 &
}


# Limit how much CPU time is allocated to the specified process
# $1 = Process name or regex or PID
throttle() {
  declare -i pid=$(high_cpu_pid "$1")
  sudo nohup cpulimit -p $pid -l 50 -m -b
}
# export -f throttle

# Print the PID of the process currently consuming the most CPU
# $1 = (optional) Process name or regex or PID
# stdout = PID of process matching the given expression using the most CPU 
high_cpu_pid() {
  if [ -z "$1" ]; then
    ps -eo pcpu,pid,args | sort -n -r | head -n 1 | awk '{ print $2 }'
  else
    ps -eo pcpu,pid,args | grep -i "$1" | sort -n -r | head -n 1 | awk '{ print $2 }'
  fi
}
# export -f high_cpu_pid

# Prints the package that a given executable was installed from.
# Inspired by Fedora's dnf
# + $1 = An unqualified executable filename
# - stdout: The package it was installed from
whatprovides() {
  dpkg -S "$(/usr/bin/which "$1")" | cut -d: -f1
}
# export -f whatprovides
