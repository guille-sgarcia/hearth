"""Stitch catalog tiles into one contact sheet. Meshes are authored in Blender."""

from __future__ import annotations

import argparse
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
BACK = (244, 236, 226, 255)
INK = (58, 44, 36, 255)


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--tiles", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--columns", type=int, default=7)
    args = parser.parse_args()
    folder = Path(args.tiles)
    entries = json.loads((folder / "index.json").read_text())
    sample = Image.open(folder / entries[0]["file"]).convert("RGBA")
    tile_w, tile_h = sample.size
    label_h = 72
    gap = 22
    margin = 36
    columns = args.columns
    rows = (len(entries) + columns - 1) // columns
    sheet_w = margin * 2 + columns * tile_w + (columns - 1) * gap
    sheet_h = margin * 2 + rows * (tile_h + label_h) + (rows - 1) * gap
    sheet = Image.new("RGBA", (sheet_w, sheet_h), BACK)
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype(FONT, 26)
    for index, entry in enumerate(entries):
        col = index % columns
        row = index // columns
        x = margin + col * (tile_w + gap)
        y = margin + row * (tile_h + label_h + gap)
        image = Image.open(folder / entry["file"]).convert("RGBA")
        under = Image.new("RGBA", image.size, BACK)
        under.alpha_composite(image)
        sheet.alpha_composite(under, (x, y))
        text = entry["label"]
        box = draw.textbbox((0, 0), text, font=font)
        tw = box[2] - box[0]
        tx = x + (tile_w - tw) / 2
        ty = y + tile_h + 18
        draw.text((tx, ty), text, font=font, fill=INK)
    args_out = Path(args.out)
    args_out.parent.mkdir(parents=True, exist_ok=True)
    sheet.convert("RGB").save(args_out, "PNG")
    print(f"contact sheet {args_out} {sheet_w}x{sheet_h} ({len(entries)} objects)")


if __name__ == "__main__":
    main()
