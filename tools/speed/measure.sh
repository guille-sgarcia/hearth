#!/bin/bash
set -euo pipefail
D=$(cd "$(dirname "$0")" && pwd)
T=/srv/bulk/artifacts/hearth-tools
source "$T/env.sh"
export DISP=114
if [[ ! ${DISPLAY:-} || ${DISPLAY:-} != :114 ]]; then
  touch "$T/timing.on"
  trap 'rm -f "$T/timing.on"' EXIT
  "$T/xrun.sh" bash "$D/measure.sh" "$@"
  exit
fi
ulimit -c 0
cd "$D"
for run in "$@"; do
  if [[ $run != *:* ]]; then run=${run//\//:}; fi

  IFS=: read -r side quality index <<< "$run"
  dir="$D/$side"
  export XDG_DATA_HOME="$dir/home" TMPDIR="$dir/tmp"
  mkdir -p "$dir/home" "$dir/tmp"
  stem="$dir/$quality-$index"
  tower-load > "$stem.load"
  date +%s >> "$stem.load"
  python3 -B "$D/load.py" "$$" > "$stem.cpu" &
  monitor=$!
  flags=()
  args=("--bench=$stem.json" "--picture=$quality")
  case "$index" in
    twelve-*|ash-*)
      export SPEED_PRESETS=low,medium,high
      args+=("--bench-stops=${index%-*}" --bench-frames=80,240 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off)
      ;;
    rain-pair*) flags+=(--gpu-profile); args+=("--bench-shots=$stem" --bench-stops=rain);;
    effect-*) args+=(--bench-effects "--bench-stops=${index#effect-}" --bench-frames=90,60);;
    auto) flags+=(--gpu-profile); args+=(--bench-auto "--bench-shots=$stem");;
    profile) flags+=(--gpu-profile); args+=("--bench-shots=$stem");;
    play-*) for i in {1..100}; do cat "$D/play-pattern.txt"; done > "$dir/play.txt"; export HEARTH_TRACE="$stem.csv"; args=(--new --hour=11 "--picture=$quality" "--script=$dir/play.txt");;
  esac
  timeout -k 3 285 "$dir/Hearth.x86_64" --audio-driver Dummy --resolution 1920x1080 "${flags[@]}" -- "${args[@]}" > "$stem.log" 2>&1
  kill "$monitor" 2>/dev/null || true
  wait "$monitor" 2>/dev/null || true
  date +%s >> "$stem.load"
  tower-load >> "$stem.load"
  unset HEARTH_TRACE SPEED_PRESETS
done
