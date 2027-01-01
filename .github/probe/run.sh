set -euo pipefail
# run.sh: trees next glass mend join; GODOT, SHOTS, RUNNER_TEMP, HERE set
for one in next=0f08b27fd40af9eff7c1b4ca1854c7d7b45314a0 glass=f1ab95784e35194383416013a3a2d40b306b08fe mend=f1ab95784e35194383416013a3a2d40b306b08fe join=182211164bcffddf0f42e471a390c24d0a24f1e0; do
  n=${one%%=*}; git -C "$HERE" worktree add -q --detach "$RUNNER_TEMP/$n" "${one#*=}"; cd "$RUNNER_TEMP/$n/game"
  [ $n != mend ] || python3 "$HERE/.github/probe/mend.py" .
  python3 "$HERE/.github/probe/patch.py" .
  bash tools/sync-models.sh > /dev/null; dotnet build Hearth.csproj --no-incremental -v q -p:WarningLevel=0
  "$GODOT" --headless --import > "$SHOTS/import-$n.log" 2>&1 || echo "import: exit $?"
done
go() { # NAME TREE PROBE ARGS
  local name=$1 tree=$2 probe=$3; shift 3; cd "$RUNNER_TEMP/$tree/game"
  PROBE=$probe perl -e 'alarm 420; exec @ARGV' $WRAP "$GODOT" --path . res://scenes/BuildPreview.tscn --audio-driver Dummy --resolution 1280x720 -- "$@" > "$SHOTS/$name.log" 2>&1 || echo "$name: exit $?"
  echo "== $name"; grep -aE "^(PROBE|Lane batches: ready)|gate. (FAIL|SUMM)|A5_80" "$SHOTS/$name.log" | cut -c1-240 | sort -u || true
  grep -aE "^(EDIT|GATE)" "$SHOTS/$name.log" | awk '{printf "%s ",$3} END {print ""}' || true
}
for k in 1 2; do
  for t in next glass mend join; do go $t-early-$k $t early; done
  for t in join glass next; do go $t-late-$k $t late; done
  for t in glass mend join; do go $t-gate-$k $t off --verify-gate; done
done
