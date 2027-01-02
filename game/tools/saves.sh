#!/usr/bin/env bash
# What the menus do when the saves are not as they were shown: game/tools/saves.sh PROGRAM [its first arguments...]
# A save that another copy of the game changed while a question about it was open is left alone; a folder that cannot be listed is said on the
# title screen; --load with nothing to open fails and says so, and never begins a new game.
set -uo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
. "$here/tools/apart.sh"
[ $# -gt 0 ] || { echo "Say what to start"; exit 2; }
work="$(mktemp -d)"; bad=0
play() { # name, flag, program...
  local name="$1" flag="$2" code=0; shift 2
  alone
  "$@" --headless -- $flag "--script=$(own "$here/scripts/$name.txt")" > "$work/$name.log" 2> "$work/$name.err" || code=$?
  echo "== $name: exit $code"; grep -aE '^(FAIL|Opened|Script: .* passed)' "$work/$name.log"
  [ "$code" = 0 ] && grep -qaE '^Script: [1-9][0-9]* passed, 0 failed' "$work/$name.log" || { tail -n 20 "$work/$name.log" "$work/$name.err"; bad=1; }
  shaders "$work/$name.log" "$work/$name.err" || bad=1
}
apart "$work/stale"; play saves-stale --new "$@"
apart "$work/continue"; play saves-made --new "$@"; play saves-continue --title "$@"

apart "$work/shut"; play saves-made --new "$@"
folder="$(find "$work/shut" -type d -path '*scripted/saves' | head -1)"
[ -n "$folder" ] || { echo "No folder with saves"; exit 1; }
if command -v cygpath > /dev/null; then
  # (Taking the right to list away does nothing here: what this shell starts may read everything, as a backup does. SaveCheckTests has that case. Here the
  # folder leads to a place that is gone, as to a drive that was pulled out.)
  shut() { mv "$folder" "$folder-kept"; mkdir "$work/gone"; powershell -NoProfile -Command "cmd /c mklink /J '$(cygpath -w "$folder")' '$(cygpath -w "$work/gone")'"; rmdir "$work/gone"; }
  free() { powershell -NoProfile -Command "[IO.Directory]::Delete('$(cygpath -w "$folder")')"; mv "$folder-kept" "$folder"; }
else shut() { chmod 300 "$folder"; }; free() { chmod 700 "$folder"; }; fi
shut
# (Asked as the game asks.)
seen() { if command -v cygpath > /dev/null; then powershell -NoProfile -Command "try { [IO.Directory]::GetFiles('$(cygpath -w "$folder")') | Out-Null; exit 0 } catch { exit 1 }"; else ls "$folder" > /dev/null 2>&1; fi; }
if seen; then echo "The folder can still be listed: nothing is shown by this"; bad=1; fi
play saves-shut --title "$@"
free

apart "$work/none"; alone; code=0
"$@" --headless -- --load "--script=expect purse 1" > "$work/none.log" 2> "$work/none.err" || code=$?
echo "== --load with nothing saved: exit $code"; grep -ah '^Opened' "$work/none.log" "$work/none.err"
[ "$code" = 1 ] && grep -qa '^Opened: nothing' "$work/none.err" && ! grep -qa '^Sim: ' "$work/none.log" || { tail -n 20 "$work/none.log" "$work/none.err"; bad=1; }
[ "$bad" = 0 ] && rm -rf "$work"
exit $bad
