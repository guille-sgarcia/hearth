#!/usr/bin/env bash
# Does an exported build really run? game/tools/starts.sh PROGRAM [its first arguments...]
# Without a window: a new game, a save, that save loaded; then once more from the save, and closed as its window's button does.
# On a Mac, OPEN=Hearth.app starts the second one the way Finder does. Fails when either does not start, a step
# fails, it does not end with 0, or the day was not saved on the way out.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
. "$here/tools/apart.sh"
logs="$(mktemp -d)"
# (What Finder starts gets the user's own folder, whatever is said here: that only where nobody plays.)
if [ -z "${OPEN:-}" ]; then apart "$logs/data"; alone
elif [ -z "${CI:-}" ]; then echo "OPEN starts it with your own data folder: only on a build machine"; exit 2; fi

ended() { # name, seconds, command...: run it, never longer than that
  local name="$1" limit="$2" code=0 at=0
  shift 2
  "$@" > "$logs/$name.out" 2> "$logs/$name.err" &
  local pid=$!
  while kill -0 "$pid" 2> /dev/null; do
    if [ "$at" -ge "$limit" ]; then echo "$name: not over after $limit s"; kill -9 "$pid" 2> /dev/null || true; fi
    sleep 1; at=$((at + 1))
  done
  wait "$pid" || code=$?
  echo "$name: exit $code after $at s"
  touch "$logs/$name.log"
  cat "$logs/$name.out" "$logs/$name.err" "$logs/$name.log" | grep -E '^(PASS|FAIL|Script|Hearth|Godot Engine|People: .* (came with the game|kept from before|cut here|s after it was opened))|ERROR|Unhandled|rror:' | sort -u | head -60 || true
  [ "$code" = 0 ] || { echo "$name did not run to its end"; tail -n 40 "$logs/$name.out" "$logs/$name.err"; exit 1; }
  ! grep -hq '^FAIL' "$logs/$name.out" "$logs/$name.log" || { echo "$name: a step failed"; exit 1; }
  shaders "$logs/$name.out" "$logs/$name.err" "$logs/$name.log" || exit 1
}

ended new 300 "$@" --headless --log-file "$(own "$logs/new.log")" -- --new "--script=$(own "$here/scripts/starts.txt")"
grep -hqE '^Script: [0-9]+ passed, 0 failed' "$logs/new.out" "$logs/new.log" || { echo "The script did not get to its end"; exit 1; }
grep -hqE '^Binding: kept alive' "$logs/new.out" "$logs/new.log" || { echo "It does not run on the GodotSharp.dll that tools/keep-alive makes"; exit 1; }
# The nine who live on the lane, and who drives the cabs, come ready-cut with the game. (Passers-by, pool-0 and on, are made on the machine.)
people="$(cat "$logs/new.out" "$logs/new.log" | grep -aE '^People: [a-z0-9_-]+ (came with the game|kept from before|cut here)' | grep -v '^People: pool-' | sed 's/:[^:]*$//; s/ms.*//' | sort -u || true)"
! grep -q 'cut here' <<< "$people" || { echo "A resident or a driver was cut anew: the figures that come with the game were not found or not taken"; exit 1; }
[ "$(grep -v '^People: driver-' <<< "$people" | grep -cE 'came with|kept from')" -ge 9 ] || { echo "Not everybody who lives on the lane was there"; exit 1; }

touch "$logs/before"; sleep 1
again=(--headless --log-file "$(own "$logs/again.log")" -- --load "--script=$(own "$here/scripts/starts-again.txt")")
if [ -n "${OPEN:-}" ]; then ended again 300 open -n -W "$OPEN" --args "${again[@]}"; else ended again 300 "$@" "${again[@]}"; fi
grep -hq '^PASS .*close' "$logs/again.out" "$logs/again.log" || { echo "It was never closed"; exit 1; }
! grep -hqE '^Script: [0-9]+ passed' "$logs/again.out" "$logs/again.log" || { echo "Closing it did not end it"; exit 1; }
saved="$(for at in "$HOME/Library/Application Support" "${XDG_DATA_HOME:-$HOME/.local/share}" "${APPDATA:-}"; do
  [ -z "$at" ] || [ ! -d "$at" ] || find "$at" -path '*scripted/saves/auto-*.json' -newer "$logs/before" 2> /dev/null; done)"
[ -n "$saved" ] || { echo "The day was not saved on the way out"; exit 1; }
echo "It starts, saves, loads and closes"
