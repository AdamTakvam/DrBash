#!/bin/bash

source ${DRB_LIB}/drbash.sh
declare -r APPNAME="rename"

HelpSummary() {
  Log "Bulk moves/renames files based on regex matching and substring substitution."
}

HelpUsage() {
  Log "Usage: $APPNAME <match-pattern> <replacement>"
}

HelpParameters() {
  LogHeader "match-pattern"
  LogTable "\tAn extended regular expression, not a glob. Know the difference!
  \tOnly files where some substring of the name matches this expression will be renanmed. Like grep."
  Log
  LogHeader "replacement"
  Log "\tThe text that the matching substring should become. Supports backreferences. Like sed -E."
}

HelpExamples() {
  Log "$(Header 'Example 1'): Rename all files with .data extension to .txt"
  LogTable "\tFiles:\tcmd.data stuff.data
  \tCommand:\t$APPNAME .data .txt
  \tResult:\tcmd.txt stuff.txt"
  Log
  Log "$(Header 'Example 2'): Rename "
}

PrintHelp()
{
  tabs 4
  Log
  HelpSummary
  Log
  HelpUsage
  Log
  HelpParameters
  Log
  HelpExamples
}

PrintHelp
