# black.sh: in game/, with GODOT. The station by the recipe: setting changed while running, set at the start, and with a probe of its own.
OUT=$PWD/../../shots; mkdir -p "$OUT"; OUT=$(cd "$OUT"; pwd); export HEARTH_SHOTS=$OUT
see="see 76.2,-15.8,2.6,0.55,4.5"
one() { # NAME PICTURELINE ARGS...
  local n=$1 line=$2; shift 2
  export HOME=$RUNNER_TEMP/home-$n; U="$HOME/Library/Application Support/Godot/app_userdata/Hearth"; mkdir -p "$U/scripted"
  [ ! -d /tmp/hh/saves0 ] || { cp -R /tmp/hh/saves0/ "$U/"; cp -R /tmp/hh/saves0/ "$U/scripted/"; }
  { [ -z "$line" ] || echo "$line"; echo "$see"; echo "wait 120"; echo "shot $n-120.png"; echo "wait 200"; echo "shot $n-320.png"; } > "$OUT/$n.txt"
  "$GODOT" --path . --audio-driver Dummy --resolution 1600x900 -- --script="$OUT/$n.txt" --hud=off --passers=off "$@" > "$OUT/$n.log" 2>&1 & p=$!
  for i in $(seq 360); do kill -0 $p 2>/dev/null || break; sleep 1; done; kill -9 $p 2>/dev/null; wait $p; echo "$n: exit $?"
  grep -aE "^(FAIL|Script|STATIONPROBE)|Metal|Vulkan|Forward|ERROR" "$OUT/$n.log" | sort | uniq -c | head -8
}
new="--new --seed=71001 --hour=7.92 --weather=clear"
one new-running "picture medium" $new
one new-start "" $new --picture=medium
STATIONPROBE=1 one new-probe "picture medium" $new
if [ -d /tmp/hh/saves0 ]; then
  one save-running "picture medium" --load=uniform
  one save-start "" --load=uniform --picture=medium
  STATIONPROBE=1 one save-probe "picture medium" --load=uniform
fi
