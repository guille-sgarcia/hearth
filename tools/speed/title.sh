#!/bin/bash
# Supply one diagnostic export and a new run label. Keep local caches private to each arm.
set -euo pipefail
D=$(cd "$(dirname "$0")" && pwd)
cd "$D"
src=${1:?export}
arm=${2:?cold, second, engine, driver, figures or all}
reference=${3:-title-cold}
run="title-$arm"
mkdir "$run"
ln "$src"/{Hearth.x86_64,Hearth.pck} "$run/"
ln -s "$PWD/$src"/data_* "$run/"
export XDG_CACHE_HOME=$PWD/$run/cache __GL_SHADER_DISK_CACHE_PATH=$PWD/$run/driver
base=home/godot/app_userdata/Hearth
mkdir -p "$run/$base" "$XDG_CACHE_HOME"
case "$arm" in
  cold) ;;
  second) cp -r "$reference/$base/." "$run/$base/";;
  engine) cp -r "$reference/$base/shader_cache" "$run/$base/";;
  driver) cp -r "$reference/$base/vulkan" "$run/$base/";;
  figures) cp -r "$reference/$base/figures" "$run/$base/";;
  all) cp -r "$reference/$base/"{vulkan,shader_cache} "$run/$base/";;
  *) exit 2;;
esac
if [[ $arm == second || $arm == driver || $arm == all ]]; then
  cp -r "$reference/driver" "$run/"
  cp -r "$reference/cache/." "$run/cache/"
fi
mkdir -p "$__GL_SHADER_DISK_CACHE_PATH"
bash measure.sh "$run/medium/title-$arm"
