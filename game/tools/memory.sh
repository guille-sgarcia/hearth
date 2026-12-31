#!/usr/bin/env bash
# Does the game keep more and more memory? game/tools/memory.sh MINUTES PROGRAM [its first arguments...]
# Plays that many minutes at the highest speed, then prints what it held at the start, in the middle and at the end, each time after everything
# that can be freed was. MEMORY_DRAW: how it draws, instead of --headless. Fails when it did not play and close to the end.
# It has a data folder of its own, thrown away at the end.
set -uo pipefail
. "$(cd "$(dirname "$0")" && pwd)/apart.sh"
minutes="${1:?how many minutes}"; shift
work="$(mktemp -d)"; log="${MEMORY_LOG:-$work/log}"; code=0
apart "$work/data"; alone
# (Two files: written into one, an error lands in the middle of a line that is looked for.)
"$@" ${MEMORY_DRAW:---headless} -- --new "--script=wait 200;play $minutes;close;wait 6000" > "$log" 2> "$log.err" || code=$?
rm -rf "$work/data"
grep -aE '^Binding|^Sim:|^FAIL|^Closed' "$log"
lines="$(grep -a '^Soak: minute' "$log" | tr -d '\r')"; count="$(wc -l <<< "$lines")"
# (The first minutes fill caches: the fifth is the start.)
for at in 1 $((count > 6 ? 6 : 1)) $((count / 2 + 1)) "$count"; do sed -n "${at}p" <<< "$lines"; done
echo "Exit $code, all of it in $log"
[ "$code" = 0 ] && [ "$count" -gt "$minutes" ] && grep -qaE '^PASS [0-9]+ play' "$log" && grep -qa '^Closed: nothing is left to save' "$log"
