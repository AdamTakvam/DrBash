#!/bin/bash

# Unit tests for logging.sh

source "${DRB_LIB:-.}/cli.sh"
source "${DRB_LIB:-.}/logging.sh"
source "${DRB_LIB:-.}/test.sh"

declare -r TEST_STR='This is a test'

SetTestName "Log()"
AssertEqual "" "$(Log)"

SetTestName "Log('$TEST_STR')"
AssertEqual "$TEST_STR" "$(Log "$TEST_STR")"

declare -r TEST_HYPHENS='-----------'
SetTestName "Log($TEST_HYPHENS)"
AssertEqual "$TEST_HYPHENS" "$(Log "$TEST_HYPHENS")"

declare ML_TEST_STR1='This
is
a
test'
SetTestName "Log(<natural multiline input>)"
AssertEqual "$ML_TEST_STR1" "$(Log "$ML_TEST_STR1")"

ML_TEST_STR2="This\nis\na\ntest"
SetTestName "Log(<symbolic multiline input>)"
AssertEqual "$ML_TEST_STR1" "$(Log "$ML_TEST_STR1")"

SetTestName "Log(-c=WHITE -n $TEST_STR)"
AssertSubstring "$TEST_STR" "$(Log -c=WHITE -n "$TEST_STR")"

SetTestName "LogError('$TEST_STR')"
AssertSubstring "$TEST_STR" "$(LogError "$TEST_STR" 2>&1)"

SetTestName "LogVerbose('$TEST_STR') verbose logging disabled"
AssertEqual "" "$(LogVerbose "$TEST_STR")"

SetTestName "LogVerboseError('$TEST_STR') verbose logging disabled"
AssertEqual "" "$(LogVerboseError "$TEST_STR" 2>&1)"

LogEnableVerbose >/dev/null
SetTestName "LogVerbose('$TEST_STR') verbose logging enabled"
AssertSubstring "$TEST_STR" "$(LogVerbose "$TEST_STR")"

SetTestName "LogVerboseError('$TEST_STR') verbose logging enabled"
AssertSubstring "$TEST_STR" "$(LogVerboseError "$TEST_STR" 2>&1)"

SetTestName "LogDebug('$TEST_STR') debug logging disabled"
AssertEqual "" "$(LogDebug "$TEST_STR")"

SetTestName "LogDebugError('$TEST_STR') debug logging disabled"
AssertEqual "" "$(LogDebugError "$TEST_STR" 2>&1)"

LogEnableDebug >/dev/null
SetTestName "LogDebug('$TEST_STR') debug logging enabled"
AssertSubstring "$TEST_STR" "$(LogDebug "$TEST_STR")"

SetTestName "LogDebugError('$TEST_STR') debug logging enabled"
AssertSubstring "$TEST_STR" "$(LogDebugError "$TEST_STR" 2>&1)"

SetTestName "LogLiteral('$TEST_STR')"
AssertEqual "$TEST_STR\n" "$(LogLiteral "$TEST_STR\n")"

SetTestName "LogLiteral(-n '$TEST_STR')"
AssertEqual "$TEST_STR\b" "$(LogLiteral -n "$TEST_STR\b")"

SetTestName "Log(--) ['$TEST_STR' from stdin]"
AssertEqual "$TEST_STR" "$(printf "%s" "$TEST_STR" | Log --)"

SetTestName "LogHeader('$TEST_STR')"
AssertSubstring "$TEST_STR" "$(LogHeader "$TEST_STR")"

SetTestName "Header('$TEST_STR')"
AssertSubstring "$TEST_STR" "$(Log "$(LogHeader "$TEST_STR")")"

TABLE_TEST="log\ttable\ttest"
SetSubtestName "LogTable('$TABLE_TEST') 'log'" 'a'
AssertSubstring "log" "$(LogTable "$TABLE_TEST")"

SetSubtestName "LogTable('$TABLE_TEST') 'table'" 'b'
AssertSubstring "table" "$(LogTable "$TABLE_TEST")"

SetSubtestName "LogTable('$TABLE_TEST') 'test'" 'c'
AssertSubstring "test" "$(LogTable "$TABLE_TEST")"

SetTestName "LogQuote('$TEST_STR')"
AssertSubstring "$TEST_STR" "$(LogQuote "$TEST_STR")"

SetTestName "LogParamsCase works as a case pattern"
matched=""
for p in -v -vv -q -x "-v "; do
  case "$p" in
    $(LogParamsCase)) matched+="$p," ;;
  esac
done
AssertEqual "-v,-vv,-q," "$matched"

SetTestName "LogParamsHelp leaves out a flag that is turned off"
helpText="$(LogParamsHelp -q=0 -vv=0 2>&1)"
AssertEqual "1|0|0" "$(grep -c 'Verbose output' <<< "$helpText")|$(grep -c 'Quiet\|Debug mode' <<< "$helpText")|$(grep -c 'Unknown' <<< "$helpText")"

# A real script gets -v, -vv and -q just by sourcing drbash.sh: it doesn't have to pass them on
flagDir="$(mktemp -d)"
touch "$flagDir/global.conf"
cat > "$flagDir/script.sh" <<'EOF'
source "$DRB_LIB/drbash.sh"
Run -u touch "$FLAG_DIR/ran"
Log "message"
printf "%s|%s|%s|%s" "${VERBOSE:-0}" "${DEBUG:-0}" "${QUIET:-0}" "$*" > "$FLAG_DIR/state"
EOF

# Runs the script with the given parameters. Prints VERBOSE|DEBUG|QUIET|parameters|did Run() run it?|did Log write "message"?
RunFlagScript() {
  local out ran=no logged=no
  rm -f "$flagDir/ran" "$flagDir/state"
  out="$(env -u VERBOSE -u DEBUG -u QUIET DRB_LIB="$(realpath "${DRB_LIB:-.}")" DRB_DATA="$flagDir" DRB_EDITION=Lite \
    FLAG_DIR="$flagDir" bash "$flagDir/script.sh" "$@" 2>/dev/null)"
  [[ -e "$flagDir/ran" ]] && ran=yes
  grep -q '^message' <<< "$out" && logged=yes
  printf "%s|%s|%s" "$(cat "$flagDir/state")" "$ran" "$logged"
}

SetTestName "drbash.sh: no flags"
AssertEqual "0|0|0|a|yes|yes" "$(RunFlagScript a)"

SetTestName "drbash.sh: -v turns on verbose logging, and Run() still runs"
AssertEqual "1|0|0|-v a|yes|yes" "$(RunFlagScript -v a)"

SetTestName "drbash.sh: -vv is simulation mode: Run() doesn't run anything"
AssertEqual "1|1|0|-vv a|no|yes" "$(RunFlagScript -vv a)"

SetTestName "drbash.sh: -q turns off logging, and Run() still runs"
AssertEqual "0|0|1|-q a|yes|no" "$(RunFlagScript -q a)"

# Combined with other flags. -vv is two v's in the same parameter.
for flags in -rvv -vvr -vrv; do
  SetTestName "drbash.sh: $flags is simulation mode too"
  AssertEqual "1|1|0|$flags a|no|yes" "$(RunFlagScript $flags a)"
done

SetTestName "drbash.sh: -rv turns on verbose logging"
AssertEqual "1|0|0|-rv a|yes|yes" "$(RunFlagScript -rv a)"

SetTestName "drbash.sh: -v -v is verbose logging, not simulation mode"
AssertEqual "1|0|0|-v -v a|yes|yes" "$(RunFlagScript -v -v a)"

SetTestName "drbash.sh: -rvq is quiet: -q overrides -v"
AssertEqual "0|0|1|-rvq a|yes|no" "$(RunFlagScript -rvq a)"

SetTestName "drbash.sh: a v or q in anything else is not a flag"
AssertEqual "0|0|0|--verbose --quiet -d=vvq -d/vvq vvq ./-vvq|yes|yes" "$(RunFlagScript --verbose --quiet -d=vvq -d/vvq vvq ./-vvq)"

rm -rf "$flagDir"

exit $fail
