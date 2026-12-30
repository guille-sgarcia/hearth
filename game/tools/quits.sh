#!/usr/bin/env bash
# Does an exported build end well every time? game/tools/quits.sh TIMES PROGRAM [its first arguments...]
# Saves and quits TIMES times: in turn a new game that ends as a script does, and its save opened and closed by the window's
# button, soon after the start, while plants and people are still being made. Fails on any exit code but 0, on a step that failed, and when
# the next start would say that the game stopped without closing. QUITS_FLAGS: more flags for the game.
# QUITS_LIMIT: seconds one may take. QUITS_DRAW: how it draws, instead of --headless. Only a real renderer says anything about a player's game: the one headless runs have keeps its
# lists of meshes without a lock (the real ones lock theirs), and falls over now and then as it closes because figures are made on several threads. It also hands one mesh's number out twice now and then
# ("Initializing already initialized RID", then "Parameter "m" is null" in servers/rendering/dummy): said at the end, and a failure only with a real renderer.
set -uo pipefail
times="${1:?how often}"; shift
logs="$(mktemp -d)"
bad=0; odd=0
broken='already initialized RID|uninitialized RID|wrong RID|Parameter "(m|mesh)" is null'
kept() { for at in "$HOME/Library/Application Support" "${XDG_DATA_HOME:-$HOME/.local/share}" "${APPDATA:-}"; do
  [ -z "$at" ] || [ ! -d "$at" ] || find "$at" -name 'running*.txt' -path '*earth*' 2> /dev/null; done; }
for n in $(seq "$times"); do
  # (A little later each time, so that it ends in the middle of different work.)
  wait=$((n * 7 % 60 + 1))
  if [ $((n % 2)) = 1 ]; then how=(--new "--script=given purse $((n + 70));wait $wait;key F5;expect saved")
  else how=(--load "--script=wait $wait;key F5;close;wait 6000"); fi
  code=0; began=$SECONDS
  "$@" ${QUITS_DRAW:---headless} -- --watch ${QUITS_FLAGS:-} "${how[@]}" > "$logs/$n" 2>&1 & pid=$!
  ( sleep "${QUITS_LIMIT:-120}"; kill -9 "$pid" ) > /dev/null 2>&1 & guard=$!
  wait "$pid" 2> /dev/null || code=$?
  kill "$guard" 2> /dev/null; wait "$guard" 2> /dev/null
  marks="$(kept)"
  mesh=""; if grep -qaE "$broken" "$logs/$n"; then odd=$((odd + 1)); [ -z "${QUITS_DRAW:-}" ] || mesh=yes; fi
  if [ "$code" != 0 ] || [ -n "$marks" ] || [ -n "$mesh" ] || grep -q '^FAIL' "$logs/$n"; then
    bad=$((bad + 1))
    echo "$n (${how[0]}, $wait frames): exit $code after $((SECONDS - began)) s${marks:+, left $marks}"
    grep -nE '^FAIL|Fatal|Exception|^ +at |handle_crash|Thread object|Way out' "$logs/$n" | head -40
    [ -z "$mesh" ] || grep -aE -m3 -A12 "$broken" "$logs/$n" | cut -c1-200
    grep -a -m1 -B8 'Fatal error' "$logs/$n" | cut -c1-120
    [ -z "$marks" ] || printf '%s\n' "$marks" | while IFS= read -r one; do rm -f "$one"; done
  fi
done
echo "Ended badly: $bad of $times (mesh errors in $odd, logs in $logs)"
[ "$bad" = 0 ]
