#!/usr/bin/env bash
# Is lit mist kept off on a card that cannot draw it, and on where it can? game/tools/mist.sh PROGRAM [its first arguments...]
set -uo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
. "$here/tools/apart.sh"
work="$(mktemp -d)"; log="$work/log"; bad=0
apart "$work/data"; alone
for one in "--no-mist mist" "--new mist-can"; do
  code=0; "$@" --headless -- --new --picture=high "${one% *}" "--script=$(own "$here/scripts/${one#* }.txt")" > "$log" 2> "$log.err" || code=$?
  grep -aE '^(PASS|FAIL|Script: .* passed|Picture: this card)' "$log"
  [ "$code" = 0 ] && grep -qaE '^Script: [1-9][0-9]* passed, 0 failed' "$log" || { echo "${one#* }: exit $code"; tail -n 20 "$log" "$log.err"; bad=1; }
  shaders "$log" "$log.err" || bad=1
done
rm -rf "$work/data"
exit $bad
