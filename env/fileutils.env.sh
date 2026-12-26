cdls () {
  cd "$1"
  ls
}

cdll () {
  cd "$1"
  ll
}

cdla () {
  cd "$1"
  la
}

cdlla () {
  cd "$1"
  lla
}

# List the dot-files in the specified directory
# $1 = path (default=CWD)
lsdot() {
  ls -a "$1" | cut -d ' ' -f2 |  grep '^[.]'
}

# Find out which subdirectories are hogging all of the disk space.
hog() {
  du -hc -d1 . | grep -vE '\s\.$' | sort -hr 
}

# Show the filesystem of all mounted volumes
shfs() {
  df -Th
}

#
# Check for potentially problematic filenames
#

# Just in case you actually wanted to be able to make sense of the value returned from FilenameContainsSpecialChars() 
bin() { echo "obase=2; $1" | bc; }

# Checks whether the specified string (intended for filenames) contains special characters
# + $1 = The filename to check (use quotes!)
# + $2 = (opt) the literal value 'q' or '-q' to suppress stdout
# - stdout = The bitfield in binary, a colon, and a space-delimited list of the types of special characters found (e.g. 11: spaces newlines)
#             The exact names of the special chars are in single-quotes in the retval description below
#             If none are found: 0:No special characters. If $2 is specified, then nothing
# - FILENAME_SPECIAL_CHARS = Bitfield reflecting the types of special characters detected (table below)
# - retval =  0 if $1 contains special characters
#             1 if it doesn't
#     Binary      Dec   Meaning                             Comment
#                0 0     $1 contains no special characters
#                1 1     $1 contains 'spaces'               Will we ever get to a point where this just works?
#               10 2     $1 contains 'newlines'             Just because you can doesn't mean that you should!
#              100 4     $1 contains 'nulls'                Masochistic
#             1000 8     $1 contains 'double-quotes'        Potential bash hazard
#            10000 16    $1 contains 'single-quotes'        Potential bash hazard
#           100000 32    $1 contains 'pipes'                Potential bash hazard
#          1000000 64    $1 contains 'colons'               Will get you into trouble on NTFS
#         10000000 128   $1 contains 'slashes'              The only character forbidden in Linux
#        100000000 256   $1 contains 'backslashes'          FAT, FAT32, and NTFS will never speak to you again
#       1000000000 512   $1 contains 'less-thans'           Potential bash hazard
#      10000000000 1024  $1 contains 'greater-thans'        Potential bash hazard
#     100000000000 2048  $1 contains 'asterisks'            Respect the glob
#    1000000000000 4096  $1 'ends_in_a_space_or_a_dot'      Windows interop
#   10000000000000 8192  $1 is just a 'single_dot'          What kind of twisted freak would...
#  100000000000000 16384 $1 is just 'two_dots'              ...the guy who implemented 'for' loops in Bash
# 1000000000000000 32768 $1 contains 'unprintable_ASCII'    (codes 0-31) Not implemented yet
FilenameContainsSpecialChars() {
  local file="$1"
  local -i retval=0 bit=1 i
  local echoStr=''

  # In bit order (see the table above). Bash strings can't hold a NUL byte, so $1 can never
  #   contain one: 'nulls' (bit 4) keeps its place but is never set.
  local -a chars=(' ' $'\n' '' '"' "'" '|' ':' '/' '\' '<' '>' '*')
  local -a names=(spaces newlines nulls double-quotes single-quotes pipes colons slashes backslashes less-thans greater-thans asterisks)

  declare -gi FILENAME_SPECIAL_CHARS=0
  [[ -z "$file" ]] && return 1

  for (( i=0; i < ${#chars[@]}; i++, bit*=2 )); do
    if [[ -n "${chars[$i]}" && "$file" == *"${chars[$i]}"* ]]; then
      echoStr+=" ${names[$i]}"
      (( retval |= bit ))
    fi
  done

  if [[ "${file: -1}" == ' ' || "${file: -1}" == '.' ]]; then
    echoStr+=' ends_in_a_space_or_a_dot'
    (( retval |= bit ))
  fi
  (( bit *= 2 ))

  if [[ "$file" == '.' ]]; then
    echoStr+=' single_dot'
    (( retval |= bit ))
  fi
  (( bit *= 2 ))

  if [[ "$file" == '..' ]]; then
    echoStr+=' two_dots'
    (( retval |= bit ))
  fi

  FILENAME_SPECIAL_CHARS=$retval
  [[ -z "$2" ]] && echo "$(bin $retval):${echoStr:-No special characters}"
  (( retval == 0 )) && return 1 || return 0 	# No, it's not backwards...
}

### Example of how to use FilenameContainsSpecialChars by returned variable value.
#
# Checks whether the specified filename contains newlines 
# + $1 = The filename to check (use quotes!)
# + $2 = (opt) the literal value 'q' or '-q' to suppress stdout
# - stdout = "true" if $1 contains newlines and $2 not specified; otherwise nothing
# - retval =  0 if $1 contains newlines
#             1 if $1 does not contain newlines
FilenameContainsNewlines_Ex1() {
  if FilenameContainsSpecialChars "$1" >/dev/null; then
    if (( $FILENAME_SPECIAL_CHARS & 2 )); then
      [ -z "$2" ] && echo -n "true"
      return 0
    fi
  fi
  return 1
}

### Example of how to use FilenameContainsSpecialChars by standard output
#
# Checks whether the specified filename contains newlines 
# + $1 = The filename to check (use quotes!)
# + $2 = (opt) the literal value 'q' or '-q' to suppress stdout
# - stdout = "true" if $1 contains newlines and $2 not specified; otherwise nothing
# - retval =  0 if $1 contains newlines
FilenameContainsNewlines_Ex2() {
  specChars="$(FilenameContainsSpecialChars "$1")"
  if grep -q 'newlines' <<< "$specChars"; then
    [[ -z "$2" ]] && echo -n "true"
    return 0
  else
    return 1
  fi
}

#
# Grepland
#

FindInFiles() {
  FindInFiles_Help() {
    tabs 4
    echo "Returns a list of files that contains the specified regular expression."
    echo
    echo "Usage: FindInFiles PATTERN [FILES]"
    echo 
    echo -e "PATTERN\t\tA regular expression"
    echo -e "[FILES]\t\t(optional) A path and/or filename glob"
    echo -e "\t\t\tBy default, search the current directory."
    echo -e "\t\t\tNote: Search recurses into subdirectories."
    echo
  }

  if [[ "$1" == "-h" ]]; then
    FindInFiles_Help
  else
    grep -EIHinr --context=1 --devices=skip --exclude="*.mp4" --color=auto "$1" "${2:-.}"
  fi
}
alias search=FindInFiles

alias egrep='grep -e' # Extended regular expression matching
alias ngrep='grep -v' # iNverse matching grep
alias lgrep='grep -l' # Read match patterns from a fiLe (e.g. echo "stuff" | lgrep patterns.txt)
alias fgrep='grep -f' # Show only File names containing matching text
alias igrep='grep -i' # Case-Insensitive pattern matching

grep-help() {
  tabs 4
  echo "Forms of grep available:"
  echo -e "> egrep\tExtended regular expression matching"
  echo -e "> ngrep\tiNverse matching grep"
  echo -e "> lgrep\tread match patterns from a fiLe (e.g. echo "stuff" | lgrep patterns.txt)"
  echo -e "> fgrep\tshow only File names containing matching text"
  echo -e "> igrep\tcase-Insensitive pattern matching"
}
