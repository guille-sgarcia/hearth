#!/usr/bin/env bash
# Copy the shared art into the Godot project (Godot writes .import files beside
# its sources, so it must not import straight out of public/models).
set -euo pipefail
# macOS's own cp has no -u (copy only what is newer).
if touch "${TMPDIR:-/tmp}/hearth-cp.$$" && cp -u "${TMPDIR:-/tmp}/hearth-cp.$$" "${TMPDIR:-/tmp}/hearth-cp.$$.b" 2>/dev/null
then newer() { cp -ru "$@"; }
else newer() { cp -Rp "$@"; }
fi
rm -f "${TMPDIR:-/tmp}/hearth-cp.$$" "${TMPDIR:-/tmp}/hearth-cp.$$.b"
here="$(cd "$(dirname "$0")/.." && pwd)"
src="$here/../public/models"
dst="$here/models"
mkdir -p "$dst"
for f in cinder-lane.glb furniture.glb garage.glb driveway.glb person.glb human.bin; do
  newer "$src/$f" "$dst/$f"
done
# Workplace shells past the baked lane (clinic, reading room), authored in art/sculta.
mkdir -p "$dst/shells"
newer "$src/shells/"*.glb "$dst/shells/"
mkdir -p "$dst/props"
newer "$src/props/." "$dst/props/"
# Give the generated copy its screen material at import. Godot fills in the
# other defaults and caches the result even when only the script changes.
laptop="$dst/props/study/laptop.glb.import"
if [[ "$here/tools/laptop.gd" -nt "$laptop" ]] || ! grep -qF 'import_script/path="res://tools/laptop.gd"' "$laptop"; then
  cat > "$laptop" <<'EOF'
[remap]
importer="scene"
type="PackedScene"

[params]
import_script/path="res://tools/laptop.gd"
EOF
fi
# The building kit (src/building/assets): walls, roofs, openings, stairs, floors and the pieces
# build mode places. Copied whole so a new kit file needs no change here.
mkdir -p "$dst/building"
newer "$here/../src/building/assets/"*.glb "$dst/building/"
