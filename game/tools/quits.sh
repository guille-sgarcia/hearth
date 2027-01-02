#!/usr/bin/env bash
# Does an exported build end well every time? game/tools/quits.sh TIMES PROGRAM [its first arguments...]
# Saves and quits TIMES times: in turn a new game that ends as a script does, and its save opened and closed by the window's
# button, soon after the start, while plants and people are still being made. Fails on any exit code but 0, on an exception nobody caught, on a shader that does not compile, on an end that hung and was cut short (exit 86, WayOut.cs), on a step that failed, and when
# the next start would say that the game stopped without closing.
# A run counts only with proof that it was one. Each new game and the opening of its save have an empty data folder of their own, and must say that the day began and the house
# was drawn, which save was opened (the one just made, with the marks it was given), that the key and the close were done and nothing was left to save; and the save must be on the disk,
# the one made on closing with a later clock than the one that was opened.
# QUITS_FLAGS: more flags for the game. QUITS_LIMIT: seconds one may take. QUITS_LOGS: keep every log and save there. QUITS_DRAW: how it draws, instead of --headless.
# Only a real renderer says anything about a player's game: the one headless runs have keeps its lists of meshes without a lock (Godot 4.7.2, servers/rendering/dummy/storage/mesh_storage.h:50;
# the real one's have one, renderer_rd/storage_rd/mesh_storage.h:181), and falls over now and then as it closes because figures are made on several threads. It also hands one mesh's number
# out twice now and then ("Initializing already initialized RID", then "Parameter "m" is null" in servers/rendering/dummy): said at the end, and a failure only with a real renderer.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
. "$here/apart.sh"
times="${1:?how often}"; shift
logs="${QUITS_LOGS:-$(mktemp -d)}"; mkdir -p "$logs"; logs="$(cd "$logs" && pwd)"
bad=0; odd=0; proven=0; cut=0; thrown=0
broken='already initialized RID|uninitialized RID|wrong RID|Parameter "(m|mesh)" is null'
save() { find "$data" -path "*scripted/saves/$1-*.json" ! -name '*.card.json' ! -name '*.previous.json' -size +10k 2> /dev/null | head -1; }
clock() { # a save: its day and minute as one number of minutes
  grep -aoE '"clock":\{[^}]*\}' "$1" | head -1 | sed -E 's/.*"day":([0-9.]+).*"minute":([0-9.]+).*/\1 \2/' | awk '{ printf "%.4f", $1 * 1440 + $2 }'
}
# What a run does not show, a line each: nothing when it was a whole one.
missing() { # log
  local want at then
  for want in 'Sim: [0-9]+ agents, day' '.*the house is drawn' "PASS [0-9]+ expect purse $purse\\b" 'PASS [0-9]+ key F5' "$ends" 'Closed: nothing is left to save'; do
    grep -qaE "^$want" "$1" || echo "it never said \"$want\""
  done
  at="$(save quick)"; [ -n "$at" ] || { echo "it wrote no quick save"; return; }
  if [ "$kind" = new ]; then grep -qa '^Opened: a new game' "$1" || echo "it never said that this is a new game"; return; fi
  grep -qa "^Opened: $(basename "$at" .json), day" "$1" || echo "it did not open $(basename "$at" .json)"
  then="$(grep -aoE '^Opened: [a-z0-9-]+, day [0-9]+, minute [0-9.]+' "$1" | head -1 | sed -E 's/.*day ([0-9]+), minute ([0-9.]+)/\1 \2/' | awk '{ printf "%.4f", $1 * 1440 + $2 }')"
  at="$(save auto)"; [ -n "$at" ] || { echo "it saved nothing on closing"; return; }
  awk -v a="${then:-none}" -v b="$(clock "$at")" 'BEGIN { exit !(a + 0 > 0 && b + 0 > a + 0) }' || echo "the save made on closing is no later than the one opened (${then:-none}, then $(clock "$at"))"
}
for n in $(seq "$times"); do
  # (A little later each time, so that it ends in the middle of different work.)
  wait=$((n * 7 % 60 + 1))
  if [ $((n % 2)) = 1 ]; then
    data="$logs/data-$n"; apart "$data"
    kind=new; purse=$((n + 70)); ends="Script: 5 passed, 0 failed"
    how=(--new "--script=given purse $purse;wait $wait;expect purse $purse;key F5;expect saved")
  else
    kind=load; ends="PASS [0-9]+ close"
    how=(--load "--script=expect purse $purse;wait 0.5 minutes;wait $wait;key F5;close;wait 6000")
  fi
  alone; code=0; began=$SECONDS
  # (Two files: written into one, an error lands in the middle of a line that is looked for.)
  "$@" ${QUITS_DRAW:---headless} -- --watch ${QUITS_FLAGS:-} "${how[@]}" > "$logs/$n" 2> "$logs/$n.err" & pid=$!
  ( sleep "${QUITS_LIMIT:-120}"; kill -9 "$pid" ) > /dev/null 2>&1 & guard=$!
  wait "$pid" 2> /dev/null || code=$?
  kill "$guard" 2> /dev/null; wait "$guard" 2> /dev/null
  marks="$(find "$data" -name 'running*.txt' 2> /dev/null)"
  mesh=""; if grep -qaE "$broken" "$logs/$n" "$logs/$n.err"; then odd=$((odd + 1)); [ -z "${QUITS_DRAW:-}" ] || mesh=yes; fi
  gaps="$(missing "$logs/$n")"
  # (Counted by what it says as well: whoever starts the game may hand on another code.)
  hung=""; if [ "$code" = 86 ] || grep -qa '^Way out: cut short' "$logs/$n" "$logs/$n.err"; then hung=yes; cut=$((cut + 1)); fi
  [ -n "$gaps" ] || proven=$((proven + 1))
  faults="$(cat "$logs/$n" "$logs/$n.err" | grep -caE "$FAULTS")"; [ "$faults" = 0 ] || thrown=$((thrown + 1))
  if [ "$code" != 0 ] || [ "$faults" != 0 ] || [ -n "$hung" ] || [ -n "$gaps" ] || [ -n "$marks" ] || [ -n "$mesh" ] || grep -qa '^FAIL' "$logs/$n"; then
    bad=$((bad + 1))
    echo "$n (${how[0]}, $wait frames): exit $code after $((SECONDS - began)) s${marks:+, left $marks}"
    [ -z "$gaps" ] || sed 's/^/  /' <<< "$gaps"
    grep -anE '^FAIL|SHADER ERROR|Fatal|Exception|^ +at |handle_crash|Thread object|Way out' "$logs/$n" "$logs/$n.err" | head -40
    [ -z "$mesh" ] || grep -ahE -m3 -A12 "$broken" "$logs/$n" "$logs/$n.err" | cut -c1-200
    grep -a -m1 -B8 'Fatal error' "$logs/$n.err" | cut -c1-120
    [ -z "$marks" ] || printf '%s\n' "$marks" | while IFS= read -r one; do rm -f "$one"; done
  fi
  # (A pair is a dozen megabytes: figures cut, shaders kept.)
  [ -n "${QUITS_LOGS:-}" ] || [ "$kind" = new ] || rm -rf "$data"
done
echo "Ended badly: $bad of $times; shown to have started, played, saved and closed: $proven of $times; hung and cut short: $cut; with exceptions nobody caught or shaders that do not compile: $thrown (mesh errors in $odd, logs in $logs)"
[ "$bad" = 0 ] && [ "$proven" = "$times" ]
