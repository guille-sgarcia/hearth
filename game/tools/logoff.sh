#!/usr/bin/env bash
# Does the game keep the day when the player logs off? game/tools/logoff.sh PROGRAM [its first arguments...]
# Its window gets the very messages Windows sends at a log-off (on a Mac, the event of a log-out), from outside; nobody's session is ended.
# First one that is called off: nothing may be saved, and play goes on (on a Mac: the player's own Quit, which asks). Then a real one: when the
# message is answered the day must be on the disk, the game must end by itself with 0, and the next start must not say that it broke off.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
. "$here/apart.sh"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
at_home="${HOME:-}"
logs="$(mktemp -d)"; apart "$logs/data"; alone
"$@" --resolution 1280x720 -- --watch --new --picture=low "--script=given purse 77;wait 30;key F5;wait 100000" > "$logs/out" 2> "$logs/err" & pid=$!
trap 'kill -9 "$pid" 2> /dev/null; rm -rf "$logs/data"' EXIT
save() { find "$logs/data" -path "*scripted/saves/$1-*.json" ! -name '*.card.json' ! -name '*.previous.json' -size +10k 2> /dev/null; }
no() { echo "$1"; tail -n 30 "$logs/out" "$logs/err"; exit 1; }
case "$(uname)" in
  Darwin) say() { HOME="$at_home" swift "$here/logoff.swift" "$pid" "$1"; } ;;
  Linux) echo "Linux says it with a signal: told.sh"; exit 2 ;;
  *) say() { powershell -NoProfile -ExecutionPolicy Bypass -File "$(own "$here/logoff.ps1")" "$(cat "/proc/$pid/winpid")" "$1"; } ;;
esac
at=0; until [ -n "$(save quick)" ]; do
  kill -0 "$pid" 2> /dev/null && [ "$at" -lt 600 ] || no "It never got to its day"
  sleep 1; at=$((at + 1)); done
sleep 3
say off || no "Asked whether the session may end, it did not answer as it should"
sleep 8
kill -0 "$pid" 2> /dev/null || no "The log-off was called off, and the game went all the same"
[ -z "$(save auto)" ] || no "The log-off was called off, and the day was saved all the same"
say on || no "Told that the session ends, it did not answer in time"
[ -n "$(save auto)" ] || no "It answered before the day was on the disk"
at=0; while kill -0 "$pid" 2> /dev/null; do
  [ "$at" -lt 120 ] || no "The session was over, and the game was still there after 30 s"
  sleep 0.25; at=$((at + 1)); done
code=0; wait "$pid" 2> /dev/null || code=$?
[ "$code" = 0 ] || no "It ended with $code"
[ -z "$(find "$logs/data" -name 'running*.txt')" ] || no "The next start would say that it never closed"
! cat "$logs/out" "$logs/err" | grep -aE "$FAULTS|was not saved|will not be heard" || no "Something broke on the way"
echo "At a log-off it saves and goes: $((at / 4)) s"
