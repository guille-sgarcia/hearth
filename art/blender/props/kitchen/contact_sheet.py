"""Stitch catalog renders into one labeled contact sheet."""

from __future__ import annotations

import json
import os
import sys

from PIL import Image, ImageDraw, ImageFont

COLUMNS = 6
CELL_W = 520
CELL_H = 580
PAD = 16
LABEL_BAND = 58
PAPER = (244, 239, 230, 255)
INK = (62, 48, 38, 255)
RULE = (214, 196, 174, 255)


def main():
    manifest_path, sheet_path = sys.argv[1], sys.argv[2]
    with open(manifest_path, encoding="utf-8") as handle:
        items = json.load(handle)
    rows = (len(items) + COLUMNS - 1) // COLUMNS
    sheet = Image.new("RGBA", (COLUMNS * CELL_W, rows * CELL_H), PAPER)
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 26)
    photo_size = CELL_W - PAD * 2
    for index, item in enumerate(items):
        col, row = index % COLUMNS, index // COLUMNS
        x0, y0 = col * CELL_W, row * CELL_H
        if col:
            draw.line((x0, y0 + 8, x0, y0 + CELL_H - 8), fill=RULE, width=1)
        photo = Image.open(item["shot"]).convert("RGBA")
        photo.thumbnail((photo_size, photo_size), Image.Resampling.LANCZOS)
        px = x0 + (CELL_W - photo.width) // 2
        py = y0 + PAD + (photo_size - photo.height) // 2
        sheet.alpha_composite(photo, (px, py))
        text = item["label"]
        box = draw.textbbox((0, 0), text, font=font)
        tw = box[2] - box[0]
        tx = x0 + (CELL_W - tw) // 2
        ty = y0 + CELL_H - LABEL_BAND + 8
        draw.text((tx, ty), text, font=font, fill=INK)
    os.makedirs(os.path.dirname(sheet_path), exist_ok=True)
    sheet.convert("RGB").save(sheet_path, "PNG", optimize=True)
    print(f"wrote {sheet_path} {sheet.size[0]}x{sheet.size[1]} ({len(items)} props)")


if __name__ == "__main__":
    main()
