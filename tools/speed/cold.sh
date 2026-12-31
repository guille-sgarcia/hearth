#!/bin/bash
# Run inside locked.sh using a diagnostic export. Each launch gets fresh engine and driver caches.
set -euo pipefail
D=$(cd "$(dirname "$0")" && pwd)
cd "$D"
dir=${1:?diagnostic export directory}
test -x "$dir/Hearth.x86_64"
shift
for frames in "$@"; do
  [[ $frames =~ ^[0-9]+$ ]]
  run=$(mktemp -d "cold-$frames-XXXXXX")
  ln "$PWD/$dir"/{Hearth.x86_64,Hearth.pck} "$run/"
  ln -s "$PWD/$dir"/data_* "$run/"
  export XDG_CACHE_HOME=$PWD/$run/cache __GL_SHADER_DISK_CACHE_PATH=$PWD/$run/driver
  mkdir -p "$XDG_CACHE_HOME" "$__GL_SHADER_DISK_CACHE_PATH"
  export SPEED_PREROLL=$frames
  bash measure.sh "$run:medium:first-street,ash,people,rain,night"
done
