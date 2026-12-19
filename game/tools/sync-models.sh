#!/usr/bin/env bash
# Copy the shared art into the Godot project (Godot writes .import files beside
# its sources, so it must not import straight out of public/models).
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
src="$here/../public/models"
dst="$here/models"
mkdir -p "$dst"
for f in cinder-lane.glb furniture.glb garage.glb driveway.glb person.glb human.bin; do
  cp -u "$src/$f" "$dst/$f"
done
# Workplace shells past the baked lane (clinic, reading room), authored in art/sculta.
mkdir -p "$dst/shells"
cp -u "$src/shells/"*.glb "$dst/shells/"
mkdir -p "$dst/props"
cp -ru "$src/props/." "$dst/props/"
# The building kit (src/building/assets): walls, roofs, openings, stairs, floors and the pieces
# build mode places. Copied whole so a new kit file needs no change here.
mkdir -p "$dst/building"
cp -u "$here/../src/building/assets/"*.glb "$dst/building/"
