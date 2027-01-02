#!/usr/bin/env bash
# The crime trial: how many cases are solved, by whom, and whether anybody innocent pays for it. game/tools/crime-trial.sh OUT FROM COUNT [PARTS]
# Works FROM .. FROM+COUNT-1, PARTS at a time (4), and writes its lines to the folder OUT; then: game/tools/crime-trial.py OUT [OUT of another version].
# The seeds used so far are in docs/swarm/crime-trial.md. About 10 minutes for 90 seeds with 4 parts.
set -uo pipefail
here="$(cd "$(dirname "$0")/../.." && pwd)"
[ $# -ge 3 ] || { sed -n '2,5p' "$0"; exit 2; }
mkdir -p "$1"; out="$(cd "$1" && pwd)"; from=$2; count=$3; parts=${4:-4}
cd "$here"
dotnet build game/tests -c Release -p:WarningLevel=0 -v q || exit 1
one() { # the reviewer's trial (seven days; the patient player ten), and by which day a killing is solved
  REVIEW_TRIAL="$1 $2" HEARTH_OPEN="$(seq -s, "$1" $(($1 + $2 - 1)) | sed 's/,$//')" dotnet test game/tests -c Release --no-build \
    --filter 'FullyQualifiedName~ReviewTrial|FullyQualifiedName~WhyOpen' --logger "console;verbosity=detailed" | grep -E "OUT (JUST|ASK)|OPEN [0-9]|Exception" > "$out/$1.txt"
}
export -f one; export out
for ((n = 0; n < count; n += 5)); do echo "$((from + n)) $((count - n < 5 ? count - n : 5))"; done | xargs -P "$parts" -L 1 bash -c 'one $0 $1'
