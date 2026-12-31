#!/usr/bin/env bash
# Write down the shaders the game draws with, for the export to compile ahead: game/tools/gather-shaders.sh
# They go to game/warm (made anew), which is kept in git: run this when a material's shader or a kind of mesh is new, and commit what changed. It plays through what a player may see on the first days: the street, the house, build mode, the
# people maker, rain, snow and night. It needs a screen and a real renderer ($GODOT without --headless: only there does a material have a shader).
# What is missed is no fault in the game, only a wait on the player's machine: `Hearth --verbose` says "Shader cache miss" for each.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
. "$here/tools/apart.sh"
godot="${GODOT:-godot}"
to="$here/warm"
rm -rf "$to"; mkdir -p "$to"
logs="$(mktemp -d)"
apart "$logs/data"
look() { # name, script, flags...: one start of the game
  local name="$1" steps="$2" code=0; shift 2
  alone
  GODOT_MTL_SHADER_LOAD_STRATEGY=lazy "$godot" --path "$here" --resolution 640x360 --audio-driver Dummy -- "$@" "--script=$steps" > "$logs/$name.log" 2>&1 & local pid=$!
  ( sleep "${GATHER_LIMIT:-300}"; kill -9 "$pid" ) > /dev/null 2>&1 & local guard=$!
  wait "$pid" 2> /dev/null || code=$?
  kill "$guard" 2> /dev/null || true; wait "$guard" 2> /dev/null || true
  grep -aE '^(Shaders:|FAIL)' "$logs/$name.log" || true
  [ "$code" = 0 ] || { echo "$name ended with $code"; tail -30 "$logs/$name.log"; exit 1; }
}
all="gather res://warm"
look house "wait 60;$all;key B;wait 60;$all" --new
look low "wait 60;$all" --new --picture=low
look high "wait 60;$all" --new --picture=high
look title "wait 60;$all;click hud Newgame;wait 90;$all" --title
look rain "wait 90;$all" --new --weather=rain
look snow "wait 90;$all" --new --snow=1
look night "wait 90;$all" --new --hour=22
count="$(find "$to" -name '*.tres' | wc -l | tr -d ' ')"
echo "Shaders to compile ahead: $count, on $(find "$to" -name '*.res' | wc -l | tr -d ' ') layouts of vertices"
[ "$count" -ge 20 ] || { echo "That cannot be all of them"; exit 1; }
rm -rf "$logs"
