#!/bin/bash
# cold-games.sh GAMES OUT LOADS PROGRAM [its first arguments...]: first games after a cold start, as a small busy Mac has them.
#   GAMES   how many;  OUT  a folder for results.txt and the logs of games that failed
#   LOADS   the game/tools/loads.sh that fits the build;  PROGRAM  Hearth.app/Contents/MacOS/Hearth, or godot --path game
# Each is loads.sh 1 in a data folder of its own. Three cores for .NET, utility priority, CROWD (6) busy threads beside it. With LOCK (a folder's path)
# set, that lock is held for ten games at a time. Started again it goes on from where results.txt ends.
set -uo pipefail
want="${1:?games}"; out="${2:?where to}"; loads="${3:?which loads.sh}"; shift 3
mkdir -p "$out"; touch "$out/results.txt"; have=; busy=
quiet() { [ -n "$busy" ] && { kill $busy; wait $busy; } 2> /dev/null; busy=; }
trap 'quiet; [ -n "$have" ] && rmdir "$LOCK" 2> /dev/null' EXIT; trap 'exit 1' INT TERM
export DOTNET_PROCESSOR_COUNT=3
done_() { grep -c . "$out/results.txt"; }
while [ "$(done_)" -lt "$want" ]; do
  if [ -n "${LOCK:-}" ]; then until mkdir "$LOCK" 2> /dev/null; do sleep 0.5; done; have=1; fi
  for i in $(seq "${CROWD:-6}"); do (while :; do :; done) & busy="$busy $!"; done
  for i in $(seq 10); do
    n=$(($(done_) + 1)); [ "$n" -gt "$want" ] && break
    d="$out/game-$n"; mkdir -p "$d"; began=$SECONDS; code=0
    LOADS_LIMIT=240 LOADS_LOG="$d/log" taskpolicy -c utility bash "$loads" 1 "$@" > "$d/out.txt" 2>&1 || code=$?
    first="$(grep -aE '^FAIL' "$d/log" | head -1)"
    case "$first" in
      *"the click was lost"*) what=lost-click ;;
      *"hud Savegame "*"no such control"*) what=savegame-not-there ;;
      *"Page/Save "*"no such control"*) what=page-not-there ;;
      *) [ "$code" = 0 ] && what=good || what=other ;;
    esac
    echo "$n $what exit $code $((SECONDS - began)) s | $first" >> "$out/results.txt"; [ "$what" = good ] && rm -rf "$d"
  done
  quiet; [ -z "$have" ] || { rmdir "$LOCK"; have=; sleep 3; }
done
awk '{ print $2 }' "$out/results.txt" | sort | uniq -c
