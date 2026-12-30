#!/usr/bin/env bash
# Is lit mist kept off on a card that cannot draw it, and on where it can? game/tools/mist.sh PROGRAM [its first arguments...]
set -uo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
own() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
log="$(mktemp)"; bad=0
for one in "--no-mist mist" "--new mist-can"; do
  code=0; "$@" --headless -- --new --picture=high "${one% *}" "--script=$(own "$here/scripts/${one#* }.txt")" > "$log" 2> "$log.err" || code=$?
  grep -aE '^(PASS|FAIL|Script: .* passed|Picture: this card)' "$log"
  [ "$code" = 0 ] && grep -qaE '^Script: [1-9][0-9]* passed, 0 failed' "$log" || { echo "${one#* }: exit $code"; tail -20 "$log" "$log.err"; bad=1; }
done
exit $bad
