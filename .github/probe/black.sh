# black.sh: in game/, with GODOT. The station by the recipe: setting changed while running, set at the start, and with a probe of its own.
OUT=$PWD/../../shots; mkdir -p "$OUT"; OUT=$(cd "$OUT"; pwd); export HEARTH_SHOTS=$OUT
see="see 76.2,-15.8,2.6,0.55,4.5"
one() { # NAME PICTURELINE ARGS...
  local n=$1 line=$2; shift 2
  export HOME=$RUNNER_TEMP/home-$n; U="$HOME/Library/Application Support/Godot/app_userdata/Hearth"; mkdir -p "$U/scripted"
  [ ! -d /tmp/hh/saves0 ] || { cp -R /tmp/hh/saves0/ "$U/"; cp -R /tmp/hh/saves0/ "$U/scripted/"; }
  { [ -z "$line" ] || printf "%b\n" "$line"; echo "$see"; echo "wait 120"; echo "shot $n-120.png"; echo "wait 200"; echo "shot $n-320.png"; echo "wait 700"; echo "shot $n-1020.png"; } > "$OUT/$n.txt"
  "$GODOT" --path . --audio-driver Dummy --resolution 1600x900 -- --script="$OUT/$n.txt" --hud=off --passers=off "$@" > "$OUT/$n.log" 2>&1 & p=$!
  for i in $(seq 480); do kill -0 $p 2>/dev/null || break; sleep 1; done; kill -9 $p 2>/dev/null; wait $p; echo "$n: exit $?"
  grep -aE "^(FAIL|Script|STATIONPROBE)|Metal|Vulkan|Forward|ERROR" "$OUT/$n.log" | sort | uniq -c | head -8
}
# Three rounds in turning order, each run from a fresh home: chance shows as a variant that is not the same three times.
world="--new --seed=71001 --hour=7.92 --weather=clear"; [ ! -d /tmp/hh/saves0/uniform ] && [ -z "$(ls /tmp/hh/saves0 2>/dev/null | grep uniform)" ] || world="--load=uniform"
echo "world: $world"
v() { case $1 in
  running) one $2-running "picture medium" $world;;
  start) one $2-start "" $world --picture=medium;;
  probe) STATIONPROBE=1 one $2-probe "picture medium" $world;;
  again) one $2-again "picture medium\nwait 60\npicture low\nwait 20\npicture medium" $world;;
esac; }
for x in running start probe again; do v $x r1; done
for x in again probe start running; do v $x r2; done
for x in start running again probe; do v $x r3; done
