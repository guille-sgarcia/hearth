#!/usr/bin/env bash
# Write down the shaders the game draws with, for the export to translate ahead: game/tools/gather-shaders.sh
# They go to game/warm (made anew), which is kept in git: run this when a material's shader or a kind of mesh is new, and after branches that bring some are merged;
# then commit what changed. With --check it writes nothing and fails when one is missing there, naming it: so does the workflow before it makes a build.
# It plays through what a player may see on the first days: the street, the house, build mode, the people maker, rain, snow and night.
# It needs something that draws ($GODOT without --headless: only there does a material have a shader): a card, or mesa's lavapipe; and a screen, or xvfb-run in its place.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
. "$here/tools/apart.sh"
godot="${GODOT:-godot}"
to="$here/warm"
check=; [ "${1:-}" != --check ] || check=1
screen=(); [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] || [ "$(uname)" != Linux ] || screen=(xvfb-run -a -s "-screen 0 1280x720x24")
if [ -n "$check" ]; then all="gathered"; else all="gather res://warm"; rm -rf "$to"; mkdir -p "$to"; fi
logs="$(mktemp -d)"
apart "$logs/data"
look() { # name, script, flags...: one start of the game
  local name="$1" steps="$2" code=0; shift 2
  alone
  # (`timeout` is no part of a Mac.)
  GODOT_MTL_SHADER_LOAD_STRATEGY=lazy ${screen[@]+"${screen[@]}"} "$godot" --path "$here" --resolution 640x360 --audio-driver Dummy -- "$@" "--script=$steps" > "$logs/$name.log" 2>&1 & local pid=$!
  ( sleep "${GATHER_LIMIT:-300}"; kill -9 "$pid" ) > /dev/null 2>&1 & local guard=$!
  wait "$pid" 2> /dev/null || code=$?
  kill "$guard" 2> /dev/null || true; wait "$guard" 2> /dev/null || true
  echo "$name: $(grep -aE '^Shaders: [0-9]+ new|^Shaders: all of these' "$logs/$name.log" | tr '\n' ';' || true) ${SECONDS} s"
  grep -a '^FAIL' "$logs/$name.log" || true
  grep -aqE '^Shaders: ' "$logs/$name.log" && [ "$code" = 0 ] || { echo "$name ended with $code"; tail -30 "$logs/$name.log"; exit 1; }
}
look house "wait 60;$all;key B;wait 60;$all" --new
look low "wait 60;$all" --new --picture=low
look high "wait 60;$all" --new --picture=high
look title "wait 60;$all;click hud Newgame;wait 90;$all" --title
look rain "wait 90;$all" --new --weather=rain
look snow "wait 90;$all" --new --snow=1
look night "wait 90;$all" --new --hour=22
if [ -n "$check" ]; then
  missing="$(cat "$logs"/*.log | tr -d '\r' | sed -n 's/^Shaders: not in game\/warm: //p' | sort -u)"
  rm -rf "$logs"
  [ -n "$missing" ] || { echo "Every shader the game draws with is in game/warm"; exit 0; }
  echo "Not in game/warm, so every player's first start would be longer by them ($(wc -l <<< "$missing" | tr -d ' ')). Run game/tools/gather-shaders.sh and commit what changed:"
  sed 's/^/  /' <<< "$missing"
  exit 1
fi
count="$(find "$to" -name '*.tres' | wc -l | tr -d ' ')"
echo "Shaders to translate ahead: $count, on $(find "$to" -name '*.res' | wc -l | tr -d ' ') layouts of vertices"
[ "$count" -ge 20 ] || { echo "That cannot be all of them"; exit 1; }
rm -rf "$logs"
