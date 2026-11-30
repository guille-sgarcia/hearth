"""Build, export, and catalog-render the Rowan kitchen set.

    blender --background --python art/blender/props/kitchen/build_kitchen.py

HEARTH_ONLY=sink,stove limits the run. HEARTH_SAMPLES and HEARTH_RES tune the sheet.
"""

from __future__ import annotations

import json
import os
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from lib import enable_gltf, export_glb, frame_and_render, fresh, realize
from pieces import CATALOG

ROOT = os.environ.get("HEARTH_ROOT", os.getcwd())
OUT = os.path.join(ROOT, "public", "models", "props", "kitchen")
SHEET = os.environ.get(
    "HEARTH_KITCHEN_SHEET",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/props/kitchen.png",
)
SHOTS = os.environ.get("HEARTH_SHOTS", "/tmp/hearth-kitchen-shots")


def main():
    only = {item for item in os.environ.get("HEARTH_ONLY", "").split(",") if item}
    enable_gltf()
    fresh()
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(SHOTS, exist_ok=True)
    manifest = []
    for builder in CATALOG:
        prop = builder()
        if only and prop.pid not in only:
            for part in prop.parts:
                part.bm.free()
            continue
        obj = realize(prop)
        path = os.path.join(OUT, f"{prop.pid}.glb")
        export_glb(obj, path)
        if os.path.getsize(path) < 1500:
            raise SystemExit(f"{path} is too small to be a finished prop")
        manifest.append({"id": prop.pid, "label": prop.label, "shot": os.path.join(SHOTS, f"{prop.pid}.png")})
        print("exported", path)
        if os.environ.get("HEARTH_RENDER", "1") != "0":
            frame_and_render(obj, manifest[-1]["shot"])
    manifest_path = os.path.join(SHOTS, "manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as handle:
        json.dump(manifest, handle)
    if os.environ.get("HEARTH_RENDER", "1") == "0" or only:
        print("sheet left for a full catalog pass" if only else "render skipped")
        return
    sheet_script = os.path.join(os.path.dirname(os.path.abspath(__file__)), "contact_sheet.py")
    subprocess.check_call(["/usr/bin/python3", sheet_script, manifest_path, SHEET])
    print("sheet", SHEET)


if __name__ == "__main__":
    main()
