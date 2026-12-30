#!/usr/bin/env bash
# Does an exported build end well every time? game/tools/quits.sh TIMES PROGRAM [its first arguments...]
# Saves and quits TIMES times: in turn a new game that ends as a script does, and its save opened and closed by the window's
# button, soon after the start, while plants and people are still being made. Fails on any exit code but 0, on a step that failed, and when
# the next start would say that the game stopped without closing. QUITS_FLAGS: more flags for the game.
# A run counts only with proof that it was one: the game says that it has its day, that the steps up to the save (the purse of the new game, or the one the run before
# saved), the key and the close were done, and that nothing was left to save; and a save written since lies in its folder.
# QUITS_LIMIT: seconds one may take. QUITS_DRAW: how it draws, instead of --headless. Only a real renderer says anything about a player's game: the one headless runs have keeps its
# lists of meshes without a lock (the real ones lock theirs), and falls over now and then as it closes because figures are made on several threads. It also hands one mesh's number out twice now and then
# ("Initializing already initialized RID", then "Parameter "m" is null" in servers/rendering/dummy): said at the end, and a failure only with a real renderer.
set -uo pipefail
times="${1:?how often}"; shift
logs="$(mktemp -d)"
bad=0; odd=0; proven=0
broken='already initialized RID|uninitialized RID|wrong RID|Parameter "(m|mesh)" is null'
kept() { for at in "$HOME/Library/Application Support" "${XDG_DATA_HOME:-$HOME/.local/share}" "${APPDATA:-}"; do
  [ -z "$at" ] || [ ! -d "$at" ] || find "$at" -name 'running*.txt' -path '*earth*' 2> /dev/null; done; }
written() { for at in "$HOME/Library/Application Support" "${XDG_DATA_HOME:-$HOME/.local/share}" "${APPDATA:-}"; do
  [ -z "$at" ] || [ ! -d "$at" ] || find "$at" -path "*scripted/saves/$1-*.json" ! -name '*.card.json' ! -name '*.previous.json' -newer "$logs/began" -size +10k 2> /dev/null; done; }
# What a run does not show, a line each: nothing when it was a whole one.
missing() { # log, purse, how it ends, kind of save
  local want
  for want in 'Sim: [0-9]+ agents, day' "PASS [0-9]+ expect purse $2\\b" 'PASS [0-9]+ key F5' "$3" 'Closed: nothing is left to save'; do
    grep -qaE "^$want" "$1" || echo "it never said \"$want\""
  done
  [ -n "$(written "$4")" ] || echo "it wrote no $4 save"
}
for n in $(seq "$times"); do
  # (A little later each time, so that it ends in the middle of different work.)
  wait=$((n * 7 % 60 + 1))
  if [ $((n % 2)) = 1 ]; then purse=$((n + 70)); kind=quick; ends="Script: 5 passed, 0 failed"
    how=(--new "--script=given purse $purse;wait $wait;expect purse $purse;key F5;expect saved")
  else purse=$((n + 69)); kind=auto; ends="PASS [0-9]+ close"
    how=(--load "--script=expect purse $purse;wait $wait;key F5;close;wait 6000"); fi
  code=0; began=$SECONDS; touch "$logs/began"
  "$@" ${QUITS_DRAW:---headless} -- --watch ${QUITS_FLAGS:-} "${how[@]}" > "$logs/$n" 2>&1 & pid=$!
  ( sleep "${QUITS_LIMIT:-120}"; kill -9 "$pid" ) > /dev/null 2>&1 & guard=$!
  wait "$pid" 2> /dev/null || code=$?
  kill "$guard" 2> /dev/null; wait "$guard" 2> /dev/null
  marks="$(kept)"
  mesh=""; if grep -qaE "$broken" "$logs/$n"; then odd=$((odd + 1)); [ -z "${QUITS_DRAW:-}" ] || mesh=yes; fi
  gaps="$(missing "$logs/$n" "$purse" "$ends" "$kind")"
  [ -n "$gaps" ] || proven=$((proven + 1))
  if [ "$code" != 0 ] || [ -n "$gaps" ] || [ -n "$marks" ] || [ -n "$mesh" ] || grep -q '^FAIL' "$logs/$n"; then
    bad=$((bad + 1))
    echo "$n (${how[0]}, $wait frames): exit $code after $((SECONDS - began)) s${marks:+, left $marks}"
    [ -z "$gaps" ] || sed 's/^/  /' <<< "$gaps"
    grep -nE '^FAIL|Fatal|Exception|^ +at |handle_crash|Thread object|Way out' "$logs/$n" | head -40
    [ -z "$mesh" ] || grep -aE -m3 -A12 "$broken" "$logs/$n" | cut -c1-200
    grep -a -m1 -B8 'Fatal error' "$logs/$n" | cut -c1-120
    [ -z "$marks" ] || printf '%s\n' "$marks" | while IFS= read -r one; do rm -f "$one"; done
  fi
done
echo "Ended badly: $bad of $times; shown to have started, played, saved and closed: $proven of $times (mesh errors in $odd, logs in $logs)"
[ "$bad" = 0 ] && [ "$proven" = "$times" ]
