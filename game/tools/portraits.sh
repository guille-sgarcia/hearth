#!/usr/bin/env bash
# Draws the portraits the game ships with (six moods of everyone who lives in the lane) and puts them in game/portraits.
# Again after a change of the figures, the light or the cut; raise PortraitName.Art then, or players keep their old ones.
# Needs a graphics card. Usage: GODOT=/path/to/godot game/tools/portraits.sh
set -e
cd "$(dirname "$0")/.."
script=$(mktemp --suffix=.txt); trap 'rm -f "$script"' EXIT
# (As they are when a new game begins, in the clothes of that hour: the day is held, since by eleven some have changed.)
printf 'key Space\nexpect held\nportraits all ship\n' > "$script"
"${GODOT:-godot}" --path . --resolution 1280x720 -- --script="$script" --new --picture=medium --max-people=1 --passers=off
ls portraits | wc -l; du -sh portraits
