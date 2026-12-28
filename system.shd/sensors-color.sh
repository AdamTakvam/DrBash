#!/bin/bash

set -eo pipefail

source "${DRB_LIB}/drbash.sh"
declare -r APPNAME="sensors-color"

Require lm-sensors

Help() {
  tabs 4
  Log "Displays the output of 'sensors', and NVIDIA GPU data from 'nvidia-smi' if it is installed. Readings are color-coded to show which sensors need attention."
  Log
  Log "$(Header "Usage:") $APPNAME [OPTS]"
  Log
  Log "$(Header "OPTS:")"
  LogTable "\t-a\tAlarm: Only display if a reading is in its high or critical ranges.
  $(LogParamsHelp)"
  Log
  LogTable \
"\tNo Color\t=\tThe reading is within the normal operating range.
\t$(ColorText YELLOW Yellow)\t=\tA temperature is at or above its high limit and should be reduced.
\t$(ColorText LRED Red)\t=\tA temperature is at or above its critical limit, or the chip reports ALARM. Fix this immediately to prevent permanent hardware damage."
  Log
  Log "Exit status: 0 = normal, 1 = high, 2 = critical or ALARM."
  Log
}

testData="coretemp-isa-0000
Adapter: ISA adapter
Package id 0:  +96.0°C   (high = +96.0°C, crit = +102.0°C)
Core 0:        +103.0°C  (high = +96.0°C, crit = +102.0°C)
Core 1:        +97.0°C   (high = +96.0°C, crit = +102.0°C)
Core 2:        +55.0°C   (high = +96.0°C, crit = +102.0°C)

jc42-i2c-0-18
Adapter: SMBus I801 adapter at efa0
DIMM:          +38.8°C  (low  =  +0.0°C)                  ALARM (HIGH, CRIT)
                       (high =  +0.0°C, hyst =  +0.0°C)
                       (crit =  +0.0°C, hyst =  +0.0°C)

nct6798-isa-0290
Adapter: ISA adapter
+12V:          12.38 V  (min = +11.42 V, max = +12.58 V)
AUXTIN4:       +82.0°C  (high = +80.0°C, hyst = +75.0°C)
                        (crit = +100.0°C)

nvidia-gpu-0
Adapter: nvidia-smi (NVIDIA GeForce RTX 2070)
GPU core:      +92.0°C  (high = +91.0°C, crit = +94.0°C)
Fan:           70 %
Power:         180.00 W  (max = 220.00 W)"

# Writes the data of each NVIDIA GPU in the format of 'sensors'.
# Writes nothing if nvidia-smi is not installed or cannot reach the driver
#   (for example, when the GPU is passed through to a VM).
NvidiaData() {
  command -v nvidia-smi >/dev/null || return 0
  local gpus
  gpus="$(nvidia-smi --query-gpu=index,name,temperature.gpu,fan.speed,power.draw,power.limit \
    --format=csv,noheader,nounits 2>/dev/null)" || return 0

  local index name temp fan power limit slowdown shutdown
  while IFS=',' read -r index name temp fan power limit; do
    read -r slowdown shutdown < <(nvidia-smi -i "$index" -q -d TEMPERATURE 2>/dev/null | \
      awk -F: '/Slowdown Temp/ { s = $2+0 } /Shutdown Temp/ { d = $2+0 } END { print s, d }')
    printf "\n\nnvidia-gpu-%s\nAdapter: nvidia-smi (%s)\n" "$index" "${name# }"
    printf "%-14s +%.1f°C  (high = +%.1f°C, crit = +%.1f°C)\n" "GPU core:" "$temp" "$slowdown" "$shutdown"
    printf "%-14s %s %%\n" "Fan:" "${fan# }"
    printf "%-14s %s W  (max = %s W)\n" "Power:" "${power# }" "${limit# }"
  done <<< "$gpus"
}

# Writes a status and a tab in front of each line of sensors output:
#   0 = normal, 1 = high, 2 = critical or ALARM.
# A reading and the indented lines below it are one group: 'sensors'
#   often puts the crit limit or the ALARM text on a second line.
# The status of a temperature comes from the "high" and "crit" limits
#   in its group. No limit, no color.
ClassifyLines() {
  awk '
    function num(s) { gsub(/[^0-9.+-]/, "", s); return s + 0 }
    function flush(   i, st) {
      if (n == 0) return
      st = 0
      if (grp ~ /ALARM/) st = 2
      else if (temp != "") {
        if (crit != "" && temp >= crit) st = 2
        else if (high != "" && temp >= high) st = 1
      }
      for (i = 1; i <= n; i++) printf "%d\t%s\n", st, line[i]
      n = 0; grp = ""; temp = ""; high = ""; crit = ""
    }
    !/^[[:space:]]/ { flush() }
    {
      line[++n] = $0; grp = grp " " $0
      if (n == 1 && match($0, /:[[:space:]]+[+-]?[0-9.]+°C/)) temp = num(substr($0, RSTART, RLENGTH))
      if (match($0, /high = +[+-]?[0-9.]+°C/)) high = num(substr($0, RSTART + 4, RLENGTH - 4))
      if (match($0, /crit = +[+-]?[0-9.]+°C/)) crit = num(substr($0, RSTART + 4, RLENGTH - 4))
    }
    END { flush() }'
}

if [ "$1" == "-h" ] || [ "$1" == "--help" ]; then
  Help
  exit 0
fi

if LogDebugEnabled; then
  sensorData="$testData"
else
  sensorData="$(sensors)$(NvidiaData)"
fi

declare -i worst=0
output=""
while IFS=$'\t' read -r status text; do
  case "$status" in
    2) text="$(ColorText LRED "$text")"; worst=2 ;;
    1) text="$(ColorText YELLOW "$text")"; (( worst < 1 )) && worst=1 ;;
  esac
  output+="$text"$'\n'
done < <(echo "$sensorData" | ClassifyLines)

if [[ "$1" != "-a" || $worst != 0 ]]; then
  Log "${output%$'\n'}"
fi

exit $worst
