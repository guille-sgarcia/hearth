"""Build Hearth's study catalog and render a contact sheet.

Author and export from Blender only:

  blender --background --python art/blender/props/study/build_study.py

Set STUDY_ONLY=writing-desk,globe to build a subset.
"""

from __future__ import annotations

import json
import os
import sys
import traceback

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", "..", ".."))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import bpy

from curios import (
    build_abacus,
    build_desk_clock,
    build_desk_fan,
    build_desk_radio,
    build_globe,
    build_guitar,
    build_hourglass,
    build_microscope,
    build_music_stand,
    build_pinboard,
    build_telescope,
    build_typewriter,
)
from furniture import (
    build_bookshelf,
    build_desk_lamp,
    build_easel,
    build_filing_cabinet,
    build_office_chair,
    build_trash_bin,
    build_writing_desk,
)
from kit import frame_camera, prepare_studio, reset_scene, walk
from paper import (
    build_book_stack,
    build_bookends,
    build_dictionary_stand,
    build_document_tray,
    build_inkwell,
    build_open_book,
    build_pen_cup,
)
from tech import (
    build_computer,
    build_headphones,
    build_keyboard,
    build_laptop,
    build_monitor,
    build_mouse,
    build_printer,
    build_speakers,
)

OUT_DIR = os.path.join(ROOT, "public", "models", "props", "study")
RENDER_DIR = os.environ.get("STUDY_RENDERS", "/tmp/hearth-study-renders")
CONTACT = os.environ.get(
    "STUDY_CONTACT",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/props/study.png",
)

CATALOG = (
    ("writing-desk", "Writing desk", build_writing_desk),
    ("office-chair", "Office chair", build_office_chair),
    ("bookshelf", "Bookshelf", build_bookshelf),
    ("filing-cabinet", "Filing cabinet", build_filing_cabinet),
    ("desk-lamp", "Desk lamp", build_desk_lamp),
    ("desk-clock", "Desk clock", build_desk_clock),
    ("computer", "Computer", build_computer),
    ("monitor", "Monitor", build_monitor),
    ("keyboard", "Keyboard", build_keyboard),
    ("mouse", "Mouse", build_mouse),
    ("laptop", "Laptop", build_laptop),
    ("printer", "Printer", build_printer),
    ("speakers", "Speakers", build_speakers),
    ("headphones", "Headphones", build_headphones),
    ("typewriter", "Typewriter", build_typewriter),
    ("desk-radio", "Desk radio", build_desk_radio),
    ("globe", "Globe", build_globe),
    ("telescope", "Telescope", build_telescope),
    ("microscope", "Microscope", build_microscope),
    ("hourglass", "Hourglass", build_hourglass),
    ("abacus", "Abacus", build_abacus),
    ("easel", "Easel", build_easel),
    ("guitar", "Guitar", build_guitar),
    ("music-stand", "Music stand", build_music_stand),
    ("open-book", "Open book", build_open_book),
    ("book-stack", "Book stack", build_book_stack),
    ("bookends", "Bookends", build_bookends),
    ("dictionary-stand", "Dictionary stand", build_dictionary_stand),
    ("pen-cup", "Pen cup", build_pen_cup),
    ("inkwell", "Inkwell", build_inkwell),
    ("document-tray", "Document tray", build_document_tray),
    ("pinboard", "Pinboard", build_pinboard),
    ("desk-fan", "Desk fan", build_desk_fan),
    ("trash-bin", "Trash bin", build_trash_bin),
)


def selected_catalog():
    only = os.environ.get("STUDY_ONLY", "").strip()
    if not only:
        return CATALOG
    wanted = {item.strip() for item in only.split(",") if item.strip()}
    return tuple(item for item in CATALOG if item[0] in wanted)


def enable_gltf() -> None:
    import addon_utils

    addon_utils.enable("io_scene_gltf2")


def select_tree(root) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    for obj in walk(root):
        obj.select_set(True)
    bpy.context.view_layer.objects.active = root


def export_prop(root) -> str:
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, root.name + ".glb")
    select_tree(root)
    bpy.ops.export_scene.gltf(
        filepath=path,
        export_format="GLB",
        use_selection=True,
        export_apply=True,
        export_extras=True,
        export_yup=True,
        export_materials="EXPORT",
        export_image_format="AUTO",
        export_lights=False,
        export_cameras=False,
    )
    return path


def hide_tree(root, hidden: bool) -> None:
    for obj in walk(root):
        obj.hide_render = hidden


def main() -> None:
    reset_scene()
    enable_gltf()
    catalog = selected_catalog()
    built = []
    for prop_id, label, builder in catalog:
        print(f"building {prop_id}", flush=True)
        root = builder()
        if root.name != prop_id:
            root.name = prop_id
        path = export_prop(root)
        print(f"exported {path}", flush=True)
        built.append((prop_id, label, root))

    os.makedirs(RENDER_DIR, exist_ok=True)
    cam = prepare_studio(bpy.context.scene)
    manifest = []
    for prop_id, label, root in built:
        for other_id, _other_label, other in built:
            hide_tree(other, other is not root)
        frame_camera(cam, root)
        filepath = os.path.join(RENDER_DIR, f"{prop_id}.png")
        bpy.context.scene.render.filepath = filepath
        print(f"rendering {prop_id}", flush=True)
        bpy.ops.render.render(write_still=True)
        manifest.append({"id": prop_id, "label": label, "file": filepath})

    manifest_path = os.path.join(RENDER_DIR, "manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as handle:
        json.dump(manifest, handle)

    if os.environ.get("STUDY_SKIP_CONTACT") == "1":
        return
    sheet = os.path.join(HERE, "contact_sheet.py")
    import subprocess

    subprocess.check_call(["/usr/bin/python3", sheet, manifest_path, CONTACT])
    print(f"contact {CONTACT}", flush=True)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        traceback.print_exc()
        sys.exit(1)
