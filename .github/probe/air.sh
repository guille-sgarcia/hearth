#!/usr/bin/env bash
# air.sh TREE BASE OUT: on a Mac, in a clone of the repository, with GODOT set to the 4.7.2 .NET program and dotnet 8 on the path.
# Builds both sides, then base tree tree base: ten ground edits, five undos, five redos, and 900 quiet frames over the ten hills.
set -euo pipefail
here=$(cd "$(dirname "$0")"; pwd); mkdir -p "$3"; out=$(cd "$3"; pwd)
for one in tree=$1 base=$2; do
  side=$out/${one%%=*}; [ -d "$side" ] || git worktree add --detach "$side" "${one#*=}"
  python3 "$here/patch.py" "$side"; python3 "$here/phases.py" "$side"
  (cd "$side/game"; bash tools/sync-models.sh; dotnet build Hearth.csproj --no-incremental -v q -p:WarningLevel=0
   echo "${one}"; shasum -a 256 .godot/mono/temp/bin/Debug/Hearth.dll .godot/mono/temp/bin/Debug/Hearth.Core.dll
   "$GODOT" --headless --import > "$out/import-${one%%=*}.log" 2>&1 || echo "import: exit $?")
done
export FIXED=1; QUIET=${QUIET:-900}   # quiet frames a view
ops="wait:120;walls:up;focus:10,27;view:0.2,0.9,42;marks:1;marks:1;marks:1;tool:terrain;wait:60;mark:settle"
i=0; for p in 0,27 5,32 10,27 15,32 20,27 0,34 7,25 12,33 17,25 22,33; do i=$((i+1)); ops="$ops;click:$p;wait:30;mark:edit$i"; done
for i in 1 2 3 4 5; do ops="$ops;undo;wait:30;mark:undo$i"; done
for i in 1 2 3 4 5; do ops="$ops;redo;wait:30;mark:redo$i"; done
ops="$ops;tool:move;hud:off;focus:10,28;view:0.2,0.35,16;wait:200;mark:warm;wait:$QUIET;mark:close;view:1.4,0.25,12;wait:200;mark:warm;wait:$QUIET;mark:low;shot:"
for n in base1 tree1 tree2 base2; do
  (cd "$out/${n%?}/game"; "$GODOT" --path . --disable-vsync --audio-driver Dummy --resolution 1280x720 -- --shot="$out/$n.png" --weather=clear --sync-builds --picture=medium --hour=10 --pace=0 --hud=off --build="$ops$out/$n-end.png;print;wait:5" > "$out/$n.log" 2>&1) || echo "$n: exit $?"
  grep -a "toasts" "$out/$n.log" | cut -c1-200; grep -aE "^MARK (close|low)" "$out/$n.log" | cut -c1-110
done
python3 "$here/phases_table.py" "$out"/{base1,tree1,tree2,base2}.log | tee "$out/table.txt"
