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
mkdir -p "$dst/props"
cp -ru "$src/props/." "$dst/props/"
