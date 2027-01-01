# after.sh: in game/, with GODOT. The station of this very commit, set to medium while running (twice) and started on medium; then other buildings that open.
OUT=$PWD/../../shots; mkdir -p "$OUT"; OUT=$(cd "$OUT"; pwd); export HEARTH_SHOTS=$OUT
run() { # NAME VIEW start|running EXTRA...
  local n=$1 v=$2 how=$3; shift 3; export HOME=$RUNNER_TEMP/home-$n; U="$HOME/Library/Application Support/Godot/app_userdata/Hearth"; mkdir -p "$U/scripted"
  case " $* " in *load=*) cp -R /tmp/hh/saves0/. "$U/"; cp -R /tmp/hh/saves0/. "$U/scripted/";; esac
  { if [ "$how" = running ]; then echo "picture medium"; fi; printf '%s\n' "see $v" "wait 320" "shot $n.png"; } > "$OUT/$n.txt"
  "$GODOT" --path . --audio-driver Dummy --resolution 1600x900 -- --script="$OUT/$n.txt" --hud=off --passers=off "$@" $([ "$how" = running ] || echo --picture=medium) > "$OUT/$n.log" 2>&1 & p=$!
  for i in $(seq 1000); do kill -0 $p 2>/dev/null || break; sleep 1; done; kill -9 $p 2>/dev/null; wait $p; echo "$n: exit $? after ${i}s"
}
S=76.2,-15.8,2.6,0.55,4.5
run station-running $S running --load=uniform; run station-start $S start --load=uniform
run ash-running 9,9,2.6,0.75,7 running --load=uniform; run ash-start 9,9,2.6,0.75,7 start --load=uniform
run bakery-running 61.6,5.9,2.6,0.75,6 running --load=uniform; run bakery-start 61.6,5.9,2.6,0.75,6 start --load=uniform
run station-running2 $S running --load=uniform
ls "$OUT"/*.png
