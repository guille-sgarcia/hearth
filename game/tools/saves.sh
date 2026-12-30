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
  "$@" --headless -- $flag "--script=$(own "$here/scripts/$name.txt")" > "$work/$name.log" 2>&1 || code=$?
  echo "== $name: exit $code"; grep -aE '^(FAIL|Opened|Script: .* passed)' "$work/$name.log"
  [ "$code" = 0 ] && grep -qaE '^Script: [1-9][0-9]* passed, 0 failed' "$work/$name.log" || { tail -20 "$work/$name.log"; bad=1; }
}
apart "$work/stale"; play saves-stale --new "$@"
apart "$work/continue"; play saves-made --new "$@"; play saves-continue --title "$@"

apart "$work/shut"; play saves-made --new "$@"
folder="$(find "$work/shut" -type d -path '*scripted/saves' | head -1)"
[ -n "$folder" ] || { echo "No folder with saves"; exit 1; }
if command -v icacls > /dev/null; then shut() { MSYS2_ARG_CONV_EXCL='*' icacls "$(cygpath -w "$folder")" /deny '*S-1-1-0:(RD)' > /dev/null; }; free() { MSYS2_ARG_CONV_EXCL='*' icacls "$(cygpath -w "$folder")" /remove:d '*S-1-1-0' > /dev/null; }
else shut() { chmod 300 "$folder"; }; free() { chmod 700 "$folder"; }; fi
shut
# (On Windows asked as a program asks: `ls` there goes by an administrator's right to back everything up.)
seen() { if command -v cygpath > /dev/null; then powershell -NoProfile -Command "try { [IO.Directory]::GetFiles('$(cygpath -w "$folder")') | Out-Null; exit 0 } catch { exit 1 }"; else ls "$folder" > /dev/null 2>&1; fi; }
if seen; then echo "The folder can still be listed: nothing is shown by this"; bad=1; fi
play saves-shut --title "$@"
free

apart "$work/none"; code=0
"$@" --headless -- --load "--script=expect purse 1" > "$work/none.log" 2>&1 || code=$?
echo "== --load with nothing saved: exit $code"; grep -a '^Opened' "$work/none.log"
[ "$code" = 1 ] && grep -qa '^Opened: nothing' "$work/none.log" && ! grep -qa '^Sim: ' "$work/none.log" || { tail -20 "$work/none.log"; bad=1; }
[ "$bad" = 0 ] && rm -rf "$work"
exit $bad
