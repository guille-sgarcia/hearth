#!/usr/bin/env bash
# Does the game end well when the system tells it to? game/tools/told.sh PROGRAM [its first arguments...]
# Log-out, restart and `kill` send SIGTERM: the game must save the day and end by itself with 0 before the system's patience is over, and the next start
# must not say that the last one never closed. (Linux and macOS: Windows has no such word for a game with a window.)
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
. "$here/apart.sh"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
logs="$(mktemp -d)"; pid=
trap '[ -z "$pid" ] || kill -9 "$pid" 2> /dev/null; chmod -R u+w "$logs/data" 2> /dev/null; rm -rf "$logs/data"' EXIT
save() { find "$logs/data" -path "*scripted/saves/$1-*.json" ! -name '*.card.json' ! -name '*.previous.json' -size +10k 2> /dev/null; }
bad=0; no() { echo "$1"; bad=1; }
play() { # program...: a new game, up to its quick save
  apart "$logs/data"; alone
  "$@" --headless -- --watch --new "--script=given purse 77;wait 30;key F5;wait 100000" > "$logs/out" 2> "$logs/err" & pid=$!
  # (It plays once the quick save is on the disk.)
  at=0; until [ -n "$(save quick)" ]; do
    kill -0 "$pid" 2> /dev/null && [ "$at" -lt 240 ] || { echo "It never got to its day"; tail -n 20 "$logs/out" "$logs/err"; exit 1; }
    sleep 1; at=$((at + 1)); done
  sleep 2
}
told() { # the system's word, and its patience
  local at=0; code=0
  kill -TERM "$pid"
  while kill -0 "$pid" 2> /dev/null; do
    [ "$at" -lt 80 ] || { echo "Told to end, it was still there after 20 s"; exit 1; }
    sleep 0.25; at=$((at + 1)); done
  wait "$pid" 2> /dev/null || code=$?
  pid=; took=$((at / 4))
}
play "$@"; told
[ "$code" = 0 ] || no "Told to end, it ended with $code"
grep -qa '^Told to end$' "$logs/out" || no "It never said that it was told to end"
grep -qa '^Closed: nothing is left to save' "$logs/out" || no "It did not close"
[ -n "$(save auto)" ] || no "The day was not saved"
[ -z "$(find "$logs/data" -name 'running*.txt')" ] || no "The next start would say that it never closed"
! cat "$logs/out" "$logs/err" | grep -aE "$FAULTS|was not saved" || no "Something broke on the way"
whole=$took
[ "$bad" = 0 ] || { tail -n 30 "$logs/out" "$logs/err"; exit 1; }
# And when the day cannot be saved (here: nothing may be written where the saves are), it says so, by its code as well.
play "$@"; chmod a-w "$(dirname "$(save quick | head -1)")"; told
[ "$code" = 87 ] || no "The day could not be saved, and it ended with $code"
grep -qa '^Closed: the day could not be saved' "$logs/out" || no "It never said that the day could not be saved"
! grep -qa '^Closed: nothing is left to save' "$logs/out" || no "It says that nothing is left to save, and the day was not saved"
[ "$bad" = 0 ] || { tail -n 30 "$logs/out" "$logs/err"; exit 1; }
echo "Told to end, it saves and goes: $whole s; and says so when it cannot save"
