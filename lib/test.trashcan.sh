#!/bin/bash

# Runs the real system.shd/trashcan.sh on throwaway files.
# trash and apt are stand-ins, so this never touches your trash can and installs nothing.

source "${DRB_LIB:-.}/test.sh"

lib="$(realpath "${DRB_LIB:-.}")"
testDir="$(mktemp -d)"
trap '/bin/rm -rf "$testDir"' EXIT

mkdir "$testDir/bin" "$testDir/data"
touch "$testDir/data/global.conf"
printf '#!/bin/bash\n/bin/rm -r -- "$@"\n' > "$testDir/bin/trash"
printf '#!/bin/bash\necho "trash-cli/stable"\n' > "$testDir/bin/apt"
chmod +x "$testDir/bin/"*

# Runs trashcan with the given parameters in a folder that has files (a, "b c", -rvv), an empty folder (e), and a folder with a file (d/f).
# + $1 = What trashcan reads from stdin
# + $2+ = The parameters
# + $WRAP = (opt) Command to run it with
# + $SETUP = (opt) Function that makes other files instead
# + $DIR = (opt) Folder below the test folder to run it in
# Prints: exit code | what is left. Output in $testDir/out. A trashcan that hangs is stopped: exit code 124.
Trashcan() {
  local stdin="$1" rc; shift
  /bin/rm -rf "$testDir/work"
  mkdir "$testDir/work"
  ( cd "$testDir/work" && ${SETUP:-Files} )
  ( cd "$testDir/work/$DIR" && printf '%s' "$stdin" | env -u VERBOSE -u DEBUG -u QUIET PATH="$testDir/bin:$PATH" DRB_LIB="$lib" \
    DRB_BIN="$testDir/bin" DRB_DATA="$testDir/data" DRB_EDITION=Lite \
    timeout 10 "${WRAP[@]}" bash "$lib/../system.shd/trashcan.sh" "$@" > "$testDir/out" 2>&1 )
  rc=$?
  printf "%s|%s" "$rc" "$(cd "$testDir/work" && find . -mindepth 1 -printf '%P\n' | LC_ALL=C sort | paste -sd,)"
}

Files() { mkdir d e; touch a "b c" d/f ./-rvv; }

# + $1 = Extended regex. Prints yes if the last run wrote it, else no
Wrote() { grep -Eq -- "$1" "$testDir/out" && printf yes || printf no; }

declare -a WRAP=()
all="-rvv,a,b c,d,d/f,e"

# ---------- What gets deleted ----------

SetTestName "a file"
AssertEqual "0|-rvv,b c,d,d/f,e" "$(Trashcan '' a)"

SetTestName "a file with a space in its name"
AssertEqual "0|-rvv,a,d,d/f,e" "$(Trashcan '' 'b c')"

SetTestName "-r: an empty folder"
AssertEqual "0|-rvv,a,b c,d,d/f" "$(Trashcan '' -r e)"

SetTestName "-r: a folder with a file in it"
AssertEqual "0|-rvv,a,b c,e" "$(Trashcan '' -r d)"

SetTestName "-d: an empty folder"
AssertEqual "0|-rvv,a,b c,d,d/f" "$(Trashcan '' -d e)"

SetTestName "-d: a folder with a file in it stays"
AssertEqual "0|$all" "$(Trashcan '' -d d)"

SetTestName "a folder without -r or -d stays"
AssertEqual "0|$all" "$(Trashcan '' e)"

SetTestName "-rf: flags that it doesn't need are ignored"
AssertEqual "0|-rvv,a,b c,d,d/f" "$(Trashcan '' -rf e)"

SetTestName "./-rvv is a file name, not flags"
AssertEqual "0|a,b c,d,d/f,e" "$(Trashcan '' ./-rvv)"

# A second filesystem, like a cloud drive in the home folder. trashcan searched it too, which could take minutes.
declare -a unshare=(unshare -rm)
"${unshare[@]}" true 2>/dev/null || unshare=(sudo -n unshare -m)
cat > "$testDir/mount.sh" <<EOF2
#!/bin/bash
# sudo resets the environment, and sudo-rs (Ubuntu 26.04) has no -E
export PATH="$testDir/bin:\$PATH" DRB_LIB="$lib" DRB_BIN="$testDir/bin" DRB_DATA="$testDir/data" DRB_EDITION=Lite
mkdir m && mount -t tmpfs none m && mkdir m/e || exit 99
"\$@"
rc=\$?
ls m > "$testDir/mounted"
exit \$rc
EOF2
WRAP=("${unshare[@]}" bash "$testDir/mount.sh")
SetTestName "a search doesn't go into other filesystems below the folder"
AssertEqual "0|-rvv,a,b c,d,d/f,m|e" "$(Trashcan '' -rsf 'e*')|$(cat "$testDir/mounted")"
WRAP=()

# ---------- -r: the same as rm, no search and no questions ----------

Tree() { mkdir -p tmp/s other/tmp; touch x.txt y.log tmp/x.txt tmp/s/z.txt tmp/s/.h other/tmp/k "M [fav 720p].mp4" "M f.mp4" 'q"t'; }
SETUP=Tree
# What is left is easier to read as: what is gone. Folders aren't listed on their own.
Gone() {
  local rc left
  left="$(Trashcan "$@")"; rc="${left%%|*}"
  ( cd "$(mktemp -d -p "$testDir")" && Tree && find . -type f -printf '%P\n' | LC_ALL=C sort > "$testDir/before" )
  printf "%s|%s" "$rc" "$(cd "$testDir/work" && find . -type f -printf '%P\n' | LC_ALL=C sort | LC_ALL=C comm -23 "$testDir/before" - | paste -sd,)"
}
notice='This will delete every'

for flags in -r -rv -rf; do
  SetTestName "$flags tmp: only that folder, not other/tmp"
  AssertEqual "0|tmp/s/.h,tmp/s/z.txt,tmp/x.txt|no" "$(Gone '' $flags tmp)|$(Wrote "$notice|Are you sure")"

  SetTestName "$flags x.txt: only that file, not tmp/x.txt"
  AssertEqual "0|x.txt|no" "$(Gone '' $flags x.txt)|$(Wrote "$notice|Are you sure")"
done

SetTestName "-r s: not found, although there is a folder tmp/s"
AssertEqual "0||yes" "$(Gone '' -r s)|$(Wrote 'not found')"

for flags in "" -r; do
  SetTestName "${flags:-no flags}: a name with [tags] is a name, not a pattern"
  AssertEqual "0|M [fav 720p].mp4" "$(Gone '' $flags 'M [fav 720p].mp4')"
done

SetTestName "a name with a double quote in it"
AssertEqual '0|q"t' "$(Gone '' 'q"t')"

DIR=tmp/s
for name in . .. ../ /; do
  SetTestName "-r $name: an error, deletes nothing"
  AssertEqual "1||yes" "$(Gone '' -r "$name")|$(Wrote "Can't delete")"
done
DIR=''

SetTestName "-r '*.txt': only this folder, but it mentions the ones below"
AssertEqual "0|x.txt|no|yes" "$(Gone '' -r '*.txt')|$(Wrote "$notice")|$(Wrote '2 more .* -s')"

SetTestName "-r '*.log': there are none below, so nothing to mention"
AssertEqual "0|y.log|no" "$(Gone '' -r '*.log')|$(Wrote '[-]s')"

SetTestName "'*.txt' without -r: only this folder"
AssertEqual "0|x.txt|no" "$(Gone '' '*.txt')|$(Wrote "$notice")"

# Compares with the real rm. For patterns: with what rm does without quotes, with or without quotes for trashcan.
# + $@ = The parameters, as the shell passes them on
SameAsRm() {
  local ours theirs rc
  ours="$(Trashcan '' -r "$@")"
  /bin/rm -rf "$testDir/rm"; mkdir "$testDir/rm"
  ( cd "$testDir/rm" && $SETUP && /bin/rm -r "$@" 2>/dev/null ); rc=$?
  theirs="$rc|$(cd "$testDir/rm" && find . -mindepth 1 -printf '%P\n' | LC_ALL=C sort | paste -sd,)"
  AssertEqual "$theirs|no" "$ours|$(Wrote "$notice")"
}
Same() { mkdir -p t/s/u other/t .ht; touch a.b x .hx .ht/x t/a t/s/a t/.hid t/s/.h t/b.txt other/a other/t/k; }
SETUP=Same
ref="$testDir/ref"; mkdir "$ref"; ( cd "$ref" && Same )
for pattern in t t/ ./t x t/a t/. t/.. . 't/*' 't/*.*' 't/**' '*' './*' '*.*' 'other/*' 't*' '?' '.h*' 't/[ab]*'; do
  names=()
  mapfile -t names < <(cd "$ref" && shopt -u nullglob && printf '%s\n' $pattern)
  SetTestName "-r $pattern: the same as rm"
  SameAsRm "${names[@]}"
  if [[ "$pattern" == *[*?[]* ]]; then
    expected="$(Trashcan '' -r "${names[@]}")"
    SetTestName "-r '$pattern': quotes make no difference"
    AssertEqual "$expected|no" "$(Trashcan '' -r "$pattern")|$(Wrote "$notice")"
  fi
done
SETUP=Tree

# ---------- -s: search all folders below ----------

for flags in -s -S; do
  SetTestName "$flags '*.txt': y deletes all of them"
  AssertEqual "0|tmp/s/z.txt,tmp/x.txt,x.txt|yes" "$(Gone y $flags '*.txt')|$(Wrote "$notice")"
done

SetTestName "-s '*.txt': <enter> is yes"
AssertEqual "0|tmp/s/z.txt,tmp/x.txt,x.txt" "$(Gone $'\n' -s '*.txt')"

SetTestName "-s 'tmp/*.txt': only below tmp"
AssertEqual "0|tmp/s/z.txt,tmp/x.txt" "$(Gone y -s 'tmp/*.txt')"

SetTestName "-s '*.txt': n deletes nothing"
AssertEqual "2|" "$(Gone n -s '*.txt')"

SetTestName "-s '*.txt': v asks for each one"
AssertEqual "2|3" "$(Gone vyny -s '*.txt' | tr , '\n' | grep -c txt)|$(grep -o 'Are you sure' "$testDir/out" | wc -l)"

SetTestName "-s '*.txt': no answer (no terminal) deletes nothing"
AssertEqual "1||yes" "$(Gone '' -s '*.txt')|$(Wrote '[-]f')"

for flags in -sf -sq -sfv; do
  SetTestName "$flags '*.txt': doesn't ask"
  AssertEqual "0|tmp/s/z.txt,tmp/x.txt,x.txt|no" "$(Gone '' $flags '*.txt')|$(Wrote "$notice|Are you sure")"
done

SetTestName "-sv '*.txt': asks for each one, without the question first"
AssertEqual "2||3" "$(Gone nnn -sv '*.txt')|$(grep -o 'Are you sure' "$testDir/out" | wc -l)"

SetTestName "-sv '*.txt': no more answers means no"
AssertEqual "1" "$(Gone y -sv '*.txt' | tr , '\n' | grep -c txt)"

SetTestName "-svv '*.txt': simulation mode doesn't ask"
AssertEqual "0||yes|no" "$(Gone '' -svv '*.txt')|$(Wrote "$notice")|$(Wrote 'Are you sure|\[Y/n')"

SetTestName "-s x.txt: a name works too"
AssertEqual "0|tmp/x.txt,x.txt" "$(Gone y -s x.txt)"

SetTestName "-s k: a name that is only in a folder below"
AssertEqual "0|other/tmp/k" "$(Gone y -s k)"

SetTestName "-s tmp: only files, so no folder named tmp"
AssertEqual "0||yes" "$(Gone y -s tmp)|$(Wrote 'not found')"

for flags in -rs "-r -s"; do
  SetTestName "$flags tmp: with -r also folders, all of them"
  AssertEqual "0|other/tmp/k,tmp/s/.h,tmp/s/z.txt,tmp/x.txt|yes" "$(Gone y $flags tmp)|$(Wrote "$notice")"
done

SetTestName "-rs 'tmp/t*': the folder's own name doesn't count"
AssertEqual "0||yes" "$(Gone y -rs 'tmp/t*')|$(Wrote 'not found')"

for name in '/zz_nothing*' . ..; do
  SetTestName "-s $name: an error, deletes nothing"
  AssertEqual "1||yes" "$(Gone y -s "$name")|$(Wrote "Can't delete")"
done

Nested() { mkdir -p b1/b2; touch b1/b3 k; }
SETUP=Nested
SetTestName "-rs 'b*': things inside a folder that is already gone aren't errors"
AssertEqual "0|k|no" "$(Trashcan y -rs 'b*')|$(Wrote 'rror')"

Empties() { mkdir -p t/e1 t/s/e2; touch t/s/f0; echo x > t/f; }
SETUP=Empties
SetTestName "-ds 't/*': all empty things below t"
AssertEqual "0|t,t/f,t/s|yes" "$(Trashcan y -ds 't/*')|$(Wrote "$notice")"

for flags in -d -rd; do
  SetTestName "$flags t: isn't empty, so it stays"
  AssertEqual "0|t,t/e1,t/f,t/s,t/s/e2,t/s/f0" "$(Trashcan '' $flags t)"

  SetTestName "$flags 't/*': only the empty things in t itself"
  AssertEqual "0|t,t/f,t/s,t/s/e2,t/s/f0" "$(Trashcan '' $flags 't/*')"
done

Tags() { mkdir s; touch "M [fav].mp4" "s/M [fav].mp4" "s/M f.mp4"; }
SETUP=Tags
SetTestName "-s with [tags]: takes the name literally"
AssertEqual "0|s,s/M f.mp4" "$(Trashcan y -s 'M [fav].mp4')"

Odd() { mkdir '(1) x' '!y'; touch '(1) x/a' '!y/a' $'n\nl'; }
SETUP=Odd
SetTestName "folders that look like find expressions, and a line break in a name"
AssertEqual "0|!y,(1) x" "$(Trashcan '' '(1) x/a' '!y/a' $'n\nl')"

Links() { mkdir real; touch real/a; ln -s real link; }
SETUP=Links
SetTestName "-r link: only the link, not what it points to"
AssertEqual "0|real,real/a" "$(Trashcan '' -r link/)"
SETUP=''

# ---------- Logging and simulation ----------

for flags in "-vv -r" "-r -vv" -rvv -vvr -vrv -Rvv -rdvv; do
  SetTestName "$flags: simulation mode, deletes nothing"
  AssertEqual "0|$all|yes" "$(Trashcan '' $flags e)|$(Wrote '^> .*trash')"
done

SetTestName "-rv: verbose, deletes"
AssertEqual "0|-rvv,a,b c,d,d/f|yes" "$(Trashcan '' -rv e)|$(Wrote 'Verbose logging enabled')"

for flags in -rq -rvq; do
  SetTestName "$flags: quiet, deletes"
  AssertEqual "0|-rvv,a,b c,d,d/f|no" "$(Trashcan '' $flags e)|$(Wrote .)"
done

# ---------- -- : more parameters from stdin ----------

SetTestName "--: reads files from stdin"
AssertEqual "0|-rvv,d,d/f,e" "$(Trashcan $'a\n"b c"\n' --)"

SetTestName "-r --: flags on the command line, folders from stdin"
AssertEqual "0|-rvv,a,b c" "$(Trashcan 'd e' -r --)"

SetTestName "--: flags from stdin count, also -vv"
AssertEqual "0|$all|yes" "$(Trashcan '-rvv e' --)|$(Wrote '^> .*trash')"

SetTestName "--: nothing on stdin, nothing deleted"
AssertEqual "0|$all" "$(Trashcan '' --)"

SetTestName "--: an unbalanced quote is an error, deletes nothing"
AssertEqual "1|$all|yes" "$(Trashcan $'a\nBob\'s file\n' --)|$(Wrote 'Error')"

for file in a -rvv; do
  SetTestName "-- $file: -- must be last, deletes nothing"
  AssertEqual "1|$all|yes" "$(Trashcan '' -- $file)|$(Wrote 'can only appear as the last')"
done

SetTestName "-i --: can't ask without a terminal, deletes nothing"
WRAP=(setsid -w)
AssertEqual "1|$all|yes" "$(Trashcan 'a' -i --)|$(Wrote 'Error')"
WRAP=()

# ---------- Everything else ----------

for param in --interactive --recursive -i=1 --one-file-system; do
  SetTestName "$param: unknown, so it's an error and nothing is deleted"
  AssertEqual "1|$all|yes" "$(Trashcan '' $param a)|$(Wrote 'Error')"
done

SetTestName "-i: n keeps the file"
AssertEqual "2|$all" "$(Trashcan n -i a)"

SetTestName "-i: y deletes it"
AssertEqual "0|-rvv,b c,d,d/f,e" "$(Trashcan y -i a)"

for param in -h --help -rh; do
  SetTestName "$param: prints the help, deletes nothing"
  AssertEqual "0|$all|yes" "$(Trashcan '' $param e)|$(Wrote '^Usage: trashcan')"
done

exit $fail
