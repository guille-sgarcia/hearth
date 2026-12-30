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
  size=1920x1080
  args=("--bench=$stem.json" "--picture=$quality")
  case "$index" in
    cuts-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      for cut in shadows ssao fog probes glass grass trees msaa post gi scale60; do variants+=(full "$cut" "$cut" full); done
      variants+=(auto)
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#cuts-}" --bench-frames=46,60 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off "--bench-shots=$stem");;
    large-*|tiny-*)
      export SPEED_STAGES=1 SPEED_PRESETS=medium SPEED_NATIVE=1 SPEED_TINY=0
      if [[ $index == tiny-* ]]; then export SPEED_TINY=1; size=160x90; fi
      args+=(--bench-stops=twelve --bench-frames=80,560 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    trace-*) export SPEED_STAGES=1 SPEED_PRESETS=medium; args+=(--bench-stops=twelve --bench-frames=80,480 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    warm) args+=(--bench-stops=street --bench-frames=45,5);;
    *,*|night-*)
      export SPEED_STAGES=1 SPEED_PRESETS="$quality"
      args+=("--bench-stops=${index%-*}" --bench-frames=75,180);;
    twelve-*|ash-*)
      export SPEED_PRESETS=low,medium,high
      args+=("--bench-stops=${index%-*}" --bench-frames=65,180 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off)
      ;;
    rain-pair*) flags+=(--gpu-profile); args+=("--bench-shots=$stem" --bench-stops=rain);;
    effect-*) args+=(--bench-effects "--bench-stops=${index#effect-}" --bench-frames=90,60);;
    auto) flags+=(--gpu-profile); args+=(--bench-auto "--bench-shots=$stem");;
    profile) flags+=(--gpu-profile); args+=("--bench-shots=$stem");;
    play-*) for i in {1..100}; do cat "$D/play-pattern.txt"; done > "$dir/play.txt"; export HEARTH_TRACE="$stem.csv"; args=(--new --hour=11 "--picture=$quality" "--script=$dir/play.txt");;
  esac
  timeout -k 3 285 "$dir/Hearth.x86_64" --audio-driver Dummy --resolution "$size" "${flags[@]}" -- "${args[@]}" > "$stem.log" 2>&1
  kill "$monitor" 2>/dev/null || true
  wait "$monitor" 2>/dev/null || true
  date +%s >> "$stem.load"
  tower-load >> "$stem.load"
  unset HEARTH_TRACE SPEED_PRESETS SPEED_STAGES SPEED_TINY SPEED_NATIVE SPEED_CUTS
done
