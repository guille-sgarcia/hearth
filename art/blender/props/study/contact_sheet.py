"""Composite catalog renders into one labeled contact sheet.

Runs in system Python (Pillow), after Blender has written the stills.
"""

from __future__ import annotations

import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont

CELL_W = 520
CELL_H = 440
LABEL_H = 46
GAP = 26
MARGIN = 36
COLUMNS = 6
BACKGROUND = (244, 239, 230, 255)
LABEL = (58, 42, 34, 255)


def main() -> None:
    manifest_path, dest = sys.argv[1], sys.argv[2]
    with open(manifest_path, encoding="utf-8") as handle:
        items = json.load(handle)
    font_path = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
    font = ImageFont.truetype(font_path, 26)
    columns = COLUMNS if len(items) >= COLUMNS else max(1, len(items))
    rows = (len(items) + columns - 1) // columns
    width = MARGIN * 2 + columns * CELL_W + (columns - 1) * GAP
    height = MARGIN * 2 + rows * (CELL_H + LABEL_H) + (rows - 1) * GAP
    sheet = Image.new("RGBA", (width, height), BACKGROUND)
    draw = ImageDraw.Draw(sheet)
    for index, item in enumerate(items):
        col = index % columns
        row = index // columns
        x = MARGIN + col * (CELL_W + GAP)
        y = MARGIN + row * (CELL_H + LABEL_H + GAP)
        image = Image.open(item["file"]).convert("RGBA")
        image.thumbnail((CELL_W, CELL_H), Image.Resampling.LANCZOS)
        paste_x = x + (CELL_W - image.width) // 2
        paste_y = y + CELL_H - image.height
        sheet.alpha_composite(image, (paste_x, paste_y))
        text = item["label"]
        bbox = draw.textbbox((0, 0), text, font=font)
        text_w = bbox[2] - bbox[0]
        draw.text((x + (CELL_W - text_w) / 2, y + CELL_H + 8), text, fill=LABEL, font=font)
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    sheet.convert("RGB").save(dest, "PNG")
    print(dest, sheet.size)


if __name__ == "__main__":
    main()
