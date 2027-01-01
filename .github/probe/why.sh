# why.sh: in game/, with GODOT. Which of four causes: the same view after the stored light was filled with the station open, closed, switched off, made anew.
OUT=$PWD/../../shots; mkdir -p "$OUT"; OUT=$(cd "$OUT"; pwd); export HEARTH_SHOTS=$OUT
V=76.2,-15.8; X=; [ "$(uname)" = Darwin ] || X="xvfb-run -a"
run() { # NAME WHAT
  local n=$1; export HOME=$RUNNER_TEMP/home-$n U; if [ "$(uname)" = Darwin ]; then U="$HOME/Library/Application Support/Godot/app_userdata/Hearth"; else unset XDG_DATA_HOME; U="$HOME/.local/share/godot/app_userdata/Hearth"; fi
  mkdir -p "$U/scripted"; cp -R /tmp/hh/saves0/. "$U/"; cp -R /tmp/hh/saves0/. "$U/scripted/"
  { [ "$2" = start ] || echo "picture medium"
    printf '%s\n' "see $V,2.6,0.55,4.5" "wait 320" "shot $n-A.png"
    [ "$2" != full ] || printf '%s\n' "see $V,2.6,0.55,28" "wait 90" "see $V,-0.54,0.55,28" "wait 30" "see $V,2.6,0.55,28" "wait 30" "see $V,2.6,0.55,4.5" "wait 200" "shot $n-B.png" \
      "see 10,8" "wait 60" "see $V,2.6,0.55,4.5" "wait 200" "shot $n-C.png" "recipe preset=medium,bounce=0" "wait 20" "shot $n-D.png" "picture medium" "wait 200" "shot $n-E.png"
  } > "$OUT/$n.txt"
  $X "$GODOT" --path . --audio-driver Dummy --resolution 1600x900 -- --script="$OUT/$n.txt" --hud=off --passers=off --load=uniform $([ "$2" != start ] || echo --picture=medium) > "$OUT/$n.log" 2>&1 & p=$!
  for i in $(seq 1100); do kill -0 $p 2>/dev/null || break; sleep 1; done; kill -9 $p 2>/dev/null; wait $p; echo "$n: exit $? after ${i}s"
  grep -aE "^(FAIL|ROOFDYN)|Forward|Script" "$OUT/$n.log" | sort | uniq -c | head -6
}
run a1 full; ROOFDYN=1 run roof1 full; run a2 full; ROOFDYN=1 run roof2 full; run s1 start; ROOFDYN=1 run rs1 start
ls "$OUT"/*.png
