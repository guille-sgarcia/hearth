#!/usr/bin/env bash
# Does an exported build stay up after a first start? game/tools/cold.sh TIMES SECONDS PROGRAM [its arguments...]
# Starts it TIMES times as on a machine that never saw it (no saves, no figures cut, no shaders kept), lets a new game run for SECONDS and
# ends it. It has a data folder of its own, a new one each time. Fails if it ended by itself before that, or had not drawn the house by then.
set -uo pipefail
times="${1:?how often}"; seconds="${2:?how long}"; shift 2
. "$(cd "$(dirname "$0")" && pwd)/apart.sh"
logs="$(mktemp -d)"
bad=0
for n in $(seq "$times"); do
  apart "$logs/data"; alone
  # (On a Mac through a terminal of its own: what is printed is then written at once, and is there although the game is killed.)
  if [ "$(uname)" = Darwin ]; then script -q "$logs/$n" "$@" > /dev/null 2>&1 < /dev/null & else "$@" > "$logs/$n" 2>&1 & fi
  pid=$!
  for _ in $(seq "$seconds"); do sleep 1; kill -0 "$pid" 2> /dev/null || break; done
  if kill -0 "$pid" 2> /dev/null; then pkill -9 -P "$pid" 2> /dev/null; kill -9 "$pid" 2> /dev/null; wait "$pid" 2> /dev/null; how="up"
  else code=0; wait "$pid" 2> /dev/null || code=$?; bad=$((bad + 1)); how="ENDED, exit $code"; tail -n 25 "$logs/$n"; fi
  # (Up but still at its first shaders proves nothing.)
  if [ "$how" = up ] && ! grep -aq 'the house is drawn' "$logs/$n"; then bad=$((bad + 1)); how="up, but never got to the house"; fi
  [ "$n" != 1 ] || grep -aE '^(Metal|Vulkan|D3D12|OpenGL)' "$logs/$n" | head -1
  echo "$n: $how; $(grep -aoE 'the house is drawn [^,]*|all [0-9]+ are there[^:]*' "$logs/$n" | tr '\n' ';')"
done
echo "Bad: $bad of $times (logs in $logs)"
[ "$bad" = 0 ]
