#!/usr/bin/env bash
# Does a running game bear one world after another? game/tools/loads.sh ROUNDS PROGRAM [its first arguments...]
# In one run of the game and through its own menus, ROUNDS times over: a new game (with another household each time), save A, save B, out to the
# title, save A again, out to the title. In all three stretches of a round the day is played for some seconds.
# A round counts only with proof: the new game began, A and B were saved, A and no other was opened (it has A's money, not B's), and the clock went on after each.
# A click that reaches no button fails its step, and the first step that fails ends the run: what follows would only wait in vain, and look like a game that stands still.
# Each step says how long it took and how many frames that was.
# LOADS_DRAW: how it draws, instead of --headless. LOADS_LOG: keep the log there. LOADS_LIMIT: seconds it may take.
# A game that stands still is not waited for. It says something at every step, and every 20 s within one: when nothing new has come for LOADS_QUIET seconds (120; 300 before the
# first step), where.py writes down where it stands (all of it in the folder LOADS_KEEP), and it is ended. LOADS_STALL=1: it is made to stand still, for a test of this.
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
. "$here/apart.sh"
rounds="${1:?how many rounds}"; shift
work="$(mktemp -d)"; log="${LOADS_LOG:-$work/log}"; script="$work/loads.txt"
people=(mira jonah)
{ echo strict
for n in $(seq "$rounds"); do
  # (The first round makes the two saves, the others write over them.)
  if [ "$n" = 1 ]; then first="click hud Page/Save"; second="$first"
  else first=$'click hud Slot-save-1/Save here\nclick hud Question/Save here'; second=$'click hud Slot-save-2/Save here\nclick hud Question/Save here'; fi
  cat << STEPS
expect open Newgame
click hud Newgame
click hud Person-${people[$((n % ${#people[@]}))]}
click hud Page/Begin
expect not open Choices
expect playing ${people[$((n % ${#people[@]}))]}
wait 1.5 minutes
given purse $((1000 + n))
expect purse $((1000 + n))
key Escape
click hud Savegame
$first
expect text Saved.
key Escape
key Escape
expect not open Choices
wait 1.5 minutes
given purse $((2000 + n))
expect purse $((2000 + n))
key Escape
click hud Savegame
$second
expect text Saved.
key Escape
click hud Titlescreen
expect open Newgame
click hud Loadgame
click hud Slot-save-1/Play
expect not open Choices
expect purse $((1000 + n))
wait 1.5 minutes
key Escape
click hud Titlescreen
STEPS
  if [ -n "${LOADS_STALL:-}" ]; then echo "stall 900"; fi
done; echo "expect open Newgame"; } > "$script"
steps="$(wc -l < "$script" | tr -d ' ')"
apart "$work/data"; alone
code=0; began=$SECONDS
# (Two files: written into one, an error lands in the middle of a line that is looked for.)
"$@" ${LOADS_DRAW:---headless} -- --title --watch "--script=$(own "$script")" > "$log" 2> "$log.err" & pid=$!
keep="${LOADS_KEEP:-$work/kept}"
watch() {
  local said="" now since=$SECONDS may why="" real="$pid" py
  while sleep 5; kill -0 "$pid" 2> /dev/null; do
    now="$(grep -caE '^(PASS|FAIL|SKIP|Script:) ' "$log")"
    if [ "$now" != "$said" ]; then said="$now"; since=$SECONDS; fi
    if [ "$now" = 0 ]; then may=300; else may="${LOADS_QUIET:-120}"; fi
    if [ $((SECONDS - since)) -ge "$may" ]; then why="It stood still: nothing new for $((SECONDS - since)) s"
    elif [ $((SECONDS - began)) -ge "${LOADS_LIMIT:-1500}" ]; then why="The time was up after $((SECONDS - began)) s"
    else continue; fi
    # (Git Bash counts its processes its own way.)
    [ ! -r "/proc/$pid/winpid" ] || real="$(cat "/proc/$pid/winpid")"
    py="$(command -v python3 || command -v python)"; mkdir -p "$keep"
    { echo "$why. The last it said: $(grep -aE '^(PASS|FAIL|SKIP|Script:) ' "$log" | tail -n 1)"; "$py" "$(own "$here/where.py")" "$real" "$(own "$keep")"; } > "$work/stood" 2>&1
    kill -9 "$pid"; return
  done
}
watch > /dev/null 2>&1 & guard=$!
wait "$pid" 2> /dev/null || code=$?
wait "$guard" 2> /dev/null
if [ -s "$work/stood" ]; then cat "$work/stood"; cp "$log" "$keep/loads.log"; cp "$log.err" "$keep/loads.err"; fi
proven=0
for n in $(seq "$rounds"); do
  whole=yes
  [ "$(grep -caE "^PASS [0-9]+ expect purse $((1000 + n))\b" "$log")" = 2 ] && grep -qaE "^PASS [0-9]+ expect purse $((2000 + n))\b" "$log" || whole=
  [ -z "$whole" ] || proven=$((proven + 1))
done
news="$(grep -ca '^Opened: a new game' "$log")"; opened="$(grep -ca '^Opened: save-1, day' "$log")"; stretches="$(grep -caE '^PASS [0-9]+ wait 1.5 minutes' "$log")"; saves="$(grep -caE '^PASS [0-9]+ expect text Saved' "$log")"
echo "Loaded in a running game: $proven of $rounds rounds with the right money, $news new games, $saves saves, save A opened $opened times, $stretches of $((rounds * 3)) stretches played; exit $code after $((SECONDS - began)) s"
echo "Mesh errors: $(grep -caE 'already initialized RID|uninitialized RID|wrong RID|Parameter "(m|mesh)" is null' "$log" "$log.err" | sed 's/.*://' | awk '{ n += $1 } END { print n }')"
lost="$(grep -caE '^FAIL .*the click was lost' "$log")"; echo "Clicks lost: $lost"
hung="$(cat "$log" "$log.err" | grep -ca '^Way out: cut short')"; [ "$code" != 86 ] || hung=1; echo "Ends that hung and were cut short: $hung"
# (An exception nobody caught ends no game, but something did not get done. "!success" is an array freed under the engine: tools/keep-alive.)
faults="$(cat "$log" "$log.err" | grep -caE "$FAULTS")"; echo "Exceptions nobody caught, arrays gone too early, and shaders that do not compile: $faults"
# (The title's own street behind the menu is no new game of a player's, and says so as well at the start.)
if [ "$code" = 0 ] && [ "$proven" = "$rounds" ] && [ "$opened" = "$rounds" ] && [ "$news" -ge "$rounds" ] && [ "$stretches" = $((rounds * 3)) ] && [ "$saves" = $((rounds * 2)) ] && [ "$lost" = 0 ] && [ "$hung" = 0 ] && [ "$faults" = 0 ] \
  && grep -qaE "^Script: $steps passed, 0 failed" "$log" && grep -qa '^Closed: nothing is left to save' "$log" && [ -z "$(find "$work/data" -name 'running*.txt')" ]; then exit 0; fi
cat "$log.err" "$log" | grep -aE -A8 "$FAULTS" | cut -c1-200 | head -60
grep -aE '^FAIL|Way out|Fatal|Exception|handle_crash' "$log" "$log.err" | head -20; tail -n 40 "$log" | cut -c1-200
exit 1
