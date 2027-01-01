# after.sh: in game/, with GODOT. The station of this very commit, set to medium while running (twice) and started on medium; then other buildings that open.
OUT=$PWD/../../shots; mkdir -p "$OUT"; OUT=$(cd "$OUT"; pwd); export HEARTH_SHOTS=$OUT
run() { # NAME VIEW start|running EXTRA...
  local n=$1 v=$2 how=$3; shift 3; export HOME=$RUNNER_TEMP/home-$n; U="$HOME/Library/Application Support/Godot/app_userdata/Hearth"; X=; [ "$(uname)" = Darwin ] || { unset XDG_DATA_HOME; U="$HOME/.local/share/godot/app_userdata/Hearth"; X="xvfb-run -a"; }; mkdir -p "$U/scripted"
  case " $* " in *load=*) cp -R /tmp/hh/saves0/. "$U/"; cp -R /tmp/hh/saves0/. "$U/scripted/";; esac
  { if [ "$how" = running ]; then echo "picture medium"; fi; printf '%s\n' "see $v" "wait 60" "shot $n-060.png" "wait 260" "shot $n-320.png" "wait 400" "shot $n-720.png"; } > "$OUT/$n.txt"
  $X "$GODOT" --path . --audio-driver Dummy --resolution 1600x900 -- --script="$OUT/$n.txt" --hud=off --passers=off "$@" $([ "$how" = running ] || echo --picture=medium) > "$OUT/$n.log" 2>&1 & p=$!
  for i in $(seq 1000); do kill -0 $p 2>/dev/null || break; sleep 1; done; kill -9 $p 2>/dev/null; wait $p; echo "$n: exit $? after ${i}s"
}
export DUMP=1
B=61.6,5.9,2.6,0.75,6
run bakery-running $B running --load=uniform; run bakery-start $B start --load=uniform; run bakery-running2 $B running --load=uniform; run bakery-new $B running --new
for l in "$OUT"/bakery*.log; do echo "== $l"; grep -a ^DUMP $l | tail -30; grep -aE "Lane batches|ERROR: [^E]" $l | sort | uniq -c | head; done
