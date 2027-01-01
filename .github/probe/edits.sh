# edits.sh SIDE NAME: what the main thread does for each of ten ground edits, five undos, five redos (run in SIDE/game).
cd "$1/game"
ops="wait:40;walls:up;focus:10,27;view:0.2,0.9,42;marks:1;marks:1;marks:1;tool:terrain;wait:20;mark:settle"
i=0; for p in 0,27 5,32 10,27 15,32 20,27 0,34 7,25 12,33 17,25 22,33; do i=$((i+1)); ops="$ops;click:$p;wait:20;mark:edit$i"; done
for i in 1 2 3 4 5; do ops="$ops;undo;wait:20;mark:undo$i"; done
for i in 1 2 3 4 5; do ops="$ops;redo;wait:20;mark:redo$i"; done
timeout 900 xvfb-run -a "$GODOT" --path . --audio-driver Dummy --resolution 1280x720 -- --shot="$SHOTS/$2.png" --weather=clear --sync-builds --picture=low --hour=10 --pace=0 --hud=off --build="$ops;print;shot:$SHOTS/$2-end.png;wait:5" > "$SHOTS/$2.log" 2>&1 || echo "$2: exit $?"
grep -a "toasts" "$SHOTS/$2.log" | cut -c1-240
