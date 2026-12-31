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
    resident-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_LIVE="$stem"
      size=160x90
      args=("--picture=$quality" --faces=sculpt --walls=cut --max-people=12 --autosave=0)
      flags+=(--quit-after 510)
      if [[ $index == resident-new ]]; then export SPEED_SAVE=1; args+=(--new); fi;;
    steps-*|edges-*|comparegi-*|sillproof-*|fixedtour-*|autotour-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PRESETS=medium SPEED_CUTS=fullgi
      size=160x90
      frames=180,135
      case "$index" in
        fixedtour-*) if [[ -n ${SPEED_VK:-} ]]; then flags+=(--gpu-profile); fi;;
        steps-*) export SPEED_CUTS=steps; frames=360,720;;
        edges-*) export SPEED_PRESETS=medium,medium,medium,medium SPEED_CUTS=fullgi,edge,edge,fullgi;;
        comparegi-*) export SPEED_PRESETS=medium,medium,medium,medium,medium,medium SPEED_CUTS=fullgi,half,fullgi,half,half,fullgi;;
        sillproof-*) export SPEED_PRESETS=medium,medium SPEED_CUTS=fullgi,half SPEED_PROOF=1; args+=("--bench-shots=$stem"); frames=140,15;;
        autotour-*) export SPEED_CUTS=player; frames=360,150; flags+=(--gpu-profile);;
      esac
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    storm-*)
      flags+=(--gpu-profile)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PRESETS=medium,low SPEED_GI4=1
      size=160x90
      export SPEED_RAIN=${index#storm-}
      if [[ $SPEED_RAIN == control* ]]; then SPEED_RAIN=control; fi
      export SPEED_CUTS="storm-$SPEED_RAIN,storm-$SPEED_RAIN"
      args+=(--bench-stops=rain --bench-frames=160,150 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    stormfilm-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PRESETS=medium SPEED_GI4=1 SPEED_PAN=1
      size=160x90
      export SPEED_RAIN=${index#stormfilm-}
      export SPEED_CUTS="storm-$SPEED_RAIN"
      flags+=(--fixed-fps 30)
      args+=("--bench-shots=$stem" --bench-stops=rain --bench-frames=150,90 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    giA*|giB*|gap*)
      if [[ $index == gap*-ash-night,twelve ]]; then index+=,rain; fi
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PRESETS=medium SPEED_CUTS=lamp-guard4two
      size=160x90
      frames=130,130
      if [[ $index == gi*5-night ]]; then frames=450,140; fi
      if [[ $index == giA* ]]; then export SPEED_CUTS=lamp-guard; fi
      if [[ $index == gap* ]]; then
        frames=120,390
        flags+=(--gpu-profile)
        if [[ $index == gapwindow* ]]; then export SPEED_TINY=0; size=1920x1080; fi
        if [[ $index == gapthread* ]]; then flags+=(--render-thread separate); fi
        if [[ $index == gapnative* ]]; then export SPEED_NATIVE=1; fi
      fi
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    title-*)
      export SPEED_BOOT=1
      flags+=(--quit-after 90)
      args=(--title "--picture=$quality");;
    sum-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      # Warm both paths before ABBA. Keep all people in place when changing presets.
      export SPEED_PRESETS=medium,medium,medium,medium,medium,medium,low,low,low,low,low,low
      export SPEED_CUTS=pair-base,pair-all,pair-base,pair-all,pair-all,pair-base,pair-base,pair-all,pair-base,pair-all,pair-all,pair-base
      if [[ $index == sum-ash-night ]]; then
        SPEED_PRESETS+=,medium,medium,medium,medium
        SPEED_CUTS+=,pair-base,pair-lamps,pair-lamps,pair-base
      fi
      args+=("--bench-stops=${index#*-}" --bench-frames=72,90 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    tile-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PROOF=1 SPEED_CUTS=lamp-guard-tile-0,lamp-guard-tile-1,lamp-guard-tile-2,lamp-guard-tile-3 SPEED_PRESETS=medium,medium,medium,medium
      size=160x90
      args+=("--bench-shots=$stem" "--bench-stops=${index#*-}" --bench-frames=90,10 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    sweep16-*|sweep4-*|glide16-*|glide4-*|loft-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PAN=1 SPEED_ZOOM=house SPEED_CUTS=lamp-guard SPEED_PRESETS=medium
      if [[ $index == sweep4-* || $index == glide4-* ]]; then export SPEED_CUTS=lamp-guard4two; fi
      if [[ $index == glide* ]]; then unset SPEED_ZOOM; fi
      if [[ $index == loft-* ]]; then export SPEED_ZOOM=loft; fi
      size=160x90
      flags+=(--fixed-fps 30)
      args+=("--bench-shots=$stem" "--bench-stops=${index#*-}" --bench-frames=96,96 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    fogpan-*|rainfirst-*|equal-*|maple16-*|maple4-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      args+=("--bench-stops=${index#*-}" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off)
      case "$index" in
        fogpan-*)
          export SPEED_PAN=1 SPEED_CUTS=lamp-guard-study-base,lamp-guard-study-small,lamp-guard-study-atlas SPEED_PRESETS=medium,medium,medium
          flags+=(--fixed-fps 30)
          args+=("--bench-shots=$stem" --bench-frames=96,72);;
        rainfirst-*)
          export SPEED_CUTS=lamp-guard-study-small SPEED_PRESETS=medium
          flags+=(--fixed-fps 60)
          args+=("--bench-shots=$stem" --bench-frames=240,60);;
        equal-*)
          export SPEED_PROOF=1
          variants=()
          for cut in atlas small; do variants+=(lamp-guard-study-base lamp-guard-study-$cut lamp-guard-study-$cut lamp-guard-study-base); done
          SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
          SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
          export SPEED_CUTS SPEED_PRESETS
          args+=(--bench-frames=100,100);;
        maple*)
          export SPEED_CUTS=lamp-guard SPEED_PRESETS=medium
          if [[ $index == maple4-* ]]; then export SPEED_CUTS=lamp-guard4two; fi
          flags+=(--fixed-fps 60)
          args+=("--bench-shots=$stem" --bench-frames=120,60);;
      esac;;
    trial-*|proof-*|pan-*|busy-*|angles-*|lighting-*|resume-*|indoor-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      stop=${index#*-}
      variants=()
      frames=55,85
      if [[ $index == resume-* ]]; then
        variants=(m60-reenter)
        frames=90,130
      elif [[ $index == indoor-* ]]; then
        variants=(m60 m60-fxaa m60-fxaa m60 m60 m60-split-fxaa m60-split-fxaa m60)
        frames=65,160
      elif [[ $index == trial-* ]]; then
        variants=(full shadows shadows full)
        for next in m60-split m60-flora m60-fxaa m60-glow m60-split-flora-fxaa-glow; do
          variants+=(m60 "$next" "$next" m60)
        done
        if [[ $stop == twelve ]]; then
          variants+=(m60 m60-split-flora-fxaa-glow-outdoor m60-split-flora-fxaa-glow-outdoor m60)
        fi
      elif [[ $index == busy-* ]]; then
        export SPEED_NATIVE=1
        variants=(m60)
        frames=85,480
      else
        export SPEED_PROOF=1
        args+=("--bench-shots=$stem")
        variants=(m60 m60-split m60-flora m60-fxaa m60-glow m60-split-flora-fxaa-glow)
        if [[ $stop == twelve ]]; then variants+=(m60-split-flora-fxaa-glow-outdoor); fi
        frames=70,10
        if [[ $index == pan-* ]]; then
          export SPEED_PAN=1
          variants=(m60 m60-fxaa)
          frames=65,96
        elif [[ $index == angles-* ]]; then
          variants=(m60 m60-split m60-split-wide m60-split-hard m60-split-bias m60-split-wide-hard)
        elif [[ $index == lighting-* ]]; then
          variants=(m60 m60-split-wide m60-fxaa m60-outdoor m60-split-wide-fxaa-outdoor)
        elif [[ $stop == ash-night ]]; then
          variants=(m60 m60-fxaa m60-split-fxaa)
        fi
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=$stop" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    home-*)
      export SPEED_STAGES=1 SPEED_PRESETS=medium SPEED_NATIVE=1 EARLIER=0
      if [[ $index == home-tiny* ]]; then export SPEED_TINY=1; size=160x90; fi
      args+=(--bench-stops=ash-home --bench-frames=51,480 --passers=off --walls=cut --hud=off);;
    final-*|scaleproof-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      frames=85,110
      variants=()
      if [[ $index == final-* ]]; then
        variants=(lamp-guard-final-before lamp-guard-final-after lamp-guard-final-after lamp-guard-final-before)
        for cut in fsr260 fsr255 fsr250; do
          variants+=(lamp-guard-final-after "lamp-guard-final-$cut" "lamp-guard-final-$cut" lamp-guard-final-after)
        done
      else
        variants=(lamp-guard-final-before lamp-guard-final-after lamp-guard-final-fsr260 lamp-guard-final-fsr255 lamp-guard-final-fsr250)
        export SPEED_PROOF=1
        args+=("--bench-shots=$stem")
        frames=90,10
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    masks-*|mist-*|wall-*|weather-*|atlas-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      frames=65,90
      variants=()
      if [[ $index == masks-* || $index == mist-* ]]; then
        groups=(ceiling bed spots sky dual)
        if [[ $index == mist-* ]]; then groups=(small depth atlas levels); fi
        for cut in "${groups[@]}"; do
          variants+=(lamp-guard-study-base "lamp-guard-study-$cut" "lamp-guard-study-$cut" lamp-guard-study-base)
        done
      else
        variants=(lamp-guard-study-base lamp-guard-study-dual)
        if [[ $index == weather-* ]]; then variants=(lamp-guard-study-base lamp-guard-study-small lamp-guard-study-depth); fi
        if [[ $index == atlas-* ]]; then variants=(lamp-guard-study-base lamp-guard-study-atlas lamp-guard-study-levels); fi
        export SPEED_PROOF=1
        args+=("--bench-shots=$stem")
        frames=80,10
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    avatar-*|feet-*|upper-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      frames=65,85
      if [[ $index == upper-* ]]; then
        variants=(lamp-guard-avatar-base lamp-guard-avatar-nonecast lamp-guard-avatar-nonecast lamp-guard-avatar-base)
        frames=90,180
      elif [[ $index == avatar-* ]]; then
        for cut in coarse bias coarsest minor nonecast; do
          variants+=(lamp-guard-avatar-base "lamp-guard-avatar-$cut" "lamp-guard-avatar-$cut" lamp-guard-avatar-base)
        done
      else
        variants=(lamp-guard-avatar-base lamp-guard-avatar-coarse lamp-guard-avatar-coarsest)
        export SPEED_PROOF=1
        args+=("--bench-shots=$stem")
        frames=80,10
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    casters-*|parts1-*|parts2-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      frames=58,70
      if [[ $index == casters-* ]]; then
        frames=66,45
        for cut in normal skin normal cast normal people normal plants normal empty normal door normal batch normal decor normal probes normal all normal; do
          variants+=("lamp-still-guard-$cut")
        done
      else
        if [[ $index == parts1-* ]]; then groups=(room moon street people plants glass); else groups=(gi ssao fog glow probes hud); fi
        for cut in "${groups[@]}"; do variants+=(lamp-guard "lamp-guard-$cut" "lamp-guard-$cut" lamp-guard); done
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    first-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_FIRST=1 SPEED_PRESETS=medium
      size=160x90
      args+=("--bench-stops=${index#*-}" --bench-frames=120,60 --passers=off --walls=cut --hud=off);;
    walkfilm-*)
      export SPEED_TINY=1 SPEED_STAGES=1 SPEED_PRESETS=medium SPEED_CUTS=lamp-guard4two
      size=160x90
      flags+=(--fixed-fps 60)
      args+=("--bench-shots=$stem" "--bench-stops=${index#*-}" --bench-frames=90,300 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    probes-*|bounce-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      frames=90,75
      if [[ $index == probes-* ]]; then
        for cut in guard8 guard4 guardtwo guardslow guardopen guard4two; do
          variants+=(lamp-guard "lamp-$cut" "lamp-$cut" lamp-guard)
        done
      else
        variants=(lamp-guard lamp-guard4 lamp-guard4two)
        export SPEED_PROOF=1
        args+=("--bench-shots=$stem")
        frames=100,10
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    guard-*|moon-*|splitcost-*|zoom-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      frames=65,105
      if [[ $index == guard-* ]]; then
        variants=(lamp-none lamp-guard lamp-guard lamp-none lamp-still lamp-still-guard lamp-still-guard lamp-still lamp-walk lamp-walk-guard lamp-walk-guard lamp-walk lamp-guard lamp-guard-single lamp-guard-single lamp-guard)
      elif [[ $index == moon-* ]]; then
        variants=(lamp-guard lamp-guard-single)
        export SPEED_PROOF=1
        args+=("--bench-shots=$stem")
        frames=70,10
      elif [[ $index == splitcost-* ]]; then
        variants=(m60-fxaa m60-split-wide-hard-fxaa m60-split-wide-hard-fxaa m60-fxaa)
        frames=70,160
      else
        variants=(m60-split-wide-hard-fxaa)
        export SPEED_PROOF=1 SPEED_PAN=1 SPEED_ZOOM=1
        args+=("--bench-shots=$stem")
        frames=65,96
      fi
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#*-}" "--bench-frames=$frames" --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    lamps-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      for cut in street room remote moon still; do
        variants+=(lamp-none "lamp-$cut" "lamp-$cut" lamp-none)
      done
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#lamps-}" --bench-frames=65,90 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    leaves-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      for cut in cast afar flat skip; do
        variants+=(plant-none "plant-$cut" "plant-$cut" plant-none)
      done
      for cut in depth clip scissor; do
        variants+=(leaf-none "leaf-$cut" "leaf-$cut" leaf-none)
      done
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#leaves-}" --bench-frames=55,70 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
    plant-*)
      export SPEED_TINY=1 SPEED_STAGES=1
      size=160x90
      variants=()
      for cut in cast afar canopy gardens beds flat skip; do
        variants+=(plant-none "plant-$cut" "plant-$cut" plant-none)
      done
      SPEED_CUTS=$(IFS=,; echo "${variants[*]}")
      SPEED_PRESETS=$(printf 'medium,%.0s' "${variants[@]}")
      export SPEED_CUTS SPEED_PRESETS
      args+=("--bench-stops=${index#plant-}" --bench-frames=40,65 --faces=sculpt --walls=cut --passers=off --max-people=12 --hud=off);;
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
  unset SPEED_LIVE SPEED_SAVE SPEED_RAIN SPEED_GI4 SPEED_FIRST SPEED_ZOOM EARLIER HEARTH_TRACE SPEED_PRESETS SPEED_STAGES SPEED_TINY SPEED_NATIVE SPEED_CUTS SPEED_PROOF SPEED_PAN
done
