#!/usr/bin/env bash
# Does the game keep the day when the player logs off? game/tools/logoff.sh PROGRAM [its first arguments...]
# Its window gets the very messages Windows sends at a log-off (on a Mac, the event of a log-out), from outside; nobody's session is ended. When the
# message is answered the day must be on the disk, the game must end by itself with 0, and the next start must not say that it broke off.
# Before that, what is no log-off: on Windows one that is called off, after which nothing is saved and play goes on; on a Mac the player's own Quit,
# in a game of its own, which must still go the way of the window's button.
# LOGOFF_FLAGS: more flags for the game.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
. "$here/apart.sh"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
at_home="${HOME:-}"
logs="$(mktemp -d)"; pid=
trap '[ -z "$pid" ] || kill -9 "$pid" 2> /dev/null; rm -rf "$logs/data"' EXIT
save() { find "$logs/data" -path "*scripted/saves/$1-*.json" ! -name '*.card.json' ! -name '*.previous.json' -size +10k 2> /dev/null; }
no() { # (Whole: what matters was above the last thirty lines.)
  echo "$1"
  if [ -n "$(save auto)" ]; then echo "The day is on the disk"; else echo "The day is not on the disk"; fi
  tail -n 200 "$logs/out"; head -n 60 "$logs/err"; echo "($(wc -l < "$logs/err") lines of errors in all)"; exit 1
}
SYSTEM='^The system ends the game: the day is saved'

play() { # program...: a new game, up to its quick save
  apart "$logs/data"; alone
  "$@" --resolution 1280x720 -- ${LOGOFF_FLAGS:-} --watch --new --picture=low "--script=given purse 77;wait 30;key F5;wait 100000" > "$logs/out" 2> "$logs/err" & pid=$!
  local at=0; until [ -n "$(save quick)" ]; do
    kill -0 "$pid" 2> /dev/null && [ "$at" -lt 600 ] || no "It never got to its day"
    sleep 1; at=$((at + 1)); done
  sleep 3
}
gone() { # it saves and ends well by itself
  local at=0 code=0
  while kill -0 "$pid" 2> /dev/null; do
    [ "$at" -lt 120 ] || no "It should have ended, and was still there after 30 s"
    sleep 0.25; at=$((at + 1)); done
  wait "$pid" 2> /dev/null || code=$?
  pid=
  [ "$code" = 0 ] || no "It ended with $code"
  [ -n "$(save auto)" ] || no "The day was not saved"
  [ -z "$(find "$logs/data" -name 'running*.txt')" ] || no "The next start would say that it never closed"
  ! cat "$logs/out" "$logs/err" | grep -aE "$FAULTS|was not saved|will not be heard|will be asked about" || no "Something broke on the way"
}

case "$(uname)" in
  Linux) echo "Linux says it with a signal: told.sh"; exit 2 ;;
  Darwin)
    say() { HOME="$at_home" swift "$here/logoff.swift" "$pid" "$1"; }
    play "$@"
    say off || no "It did not answer the player's own Quit"
    gone
    ! grep -qa "$SYSTEM" "$logs/out" || no "It took the player's own Quit for a log-out"
    play "$@" ;;
  *)
    say() { powershell -NoProfile -ExecutionPolicy Bypass -File "$(own "$here/logoff.ps1")" "$(cat "/proc/$pid/winpid")" "$1"; }
    play "$@"
    say off || no "Asked whether the session may end, it did not answer as it should"
    sleep 8
    kill -0 "$pid" 2> /dev/null || no "The log-off was called off, and the game went all the same"
    [ -z "$(save auto)" ] || no "The log-off was called off, and the day was saved all the same" ;;
esac
say on || no "Told that the session ends, it did not answer in time"
[ -n "$(save auto)" ] || no "It answered before the day was on the disk"
gone
grep -qa "$SYSTEM" "$logs/out" || no "It ended, but not as at a log-off"
echo "At a log-off it saves and goes"
