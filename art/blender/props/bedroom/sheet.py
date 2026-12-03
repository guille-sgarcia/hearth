"""Compose catalog tiles into one labeled contact sheet.

Tiles are the PNGs Blender wrote. This step only adds captions.
"""

from __future__ import annotations

import os
import sys

from PIL import Image, ImageDraw, ImageFont

TILE_DIR = os.environ.get("HEARTH_BEDROOM_TILES", os.path.join("/tmp", "hearth-bedroom-tiles"))
DEST = os.environ.get(
    "HEARTH_BEDROOM_SHEET",
    "/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/props/bedroom.png",
)

COLUMNS = 7
TILE_W, TILE_H = 640, 560
CAPTION_H = 54
GAP = 18
MARGIN = 28
PAPER = (243, 235, 223)
INK = (62, 44, 34)
RULE = (214, 196, 172)


def main() -> None:
    entries = [
        ("double-bed", "Double bed"),
        ("single-bed", "Single bed"),
        ("nightstand", "Nightstand"),
        ("dresser", "Dresser"),
        ("wardrobe", "Wardrobe"),
        ("desk", "Desk"),
        ("desk-chair", "Desk chair"),
        ("vanity", "Vanity"),
        ("mirror", "Mirror"),
        ("bedside-lamp", "Bedside lamp"),
        ("rug", "Rug"),
        ("curtains", "Curtains"),
        ("laundry-hamper", "Laundry hamper"),
        ("crib", "Crib"),
        ("loft-bed", "Loft bed"),
        ("blanket-chest", "Blanket chest"),
        ("bookcase", "Bookcase"),
        ("vanity-stool", "Vanity stool"),
        ("floor-lamp", "Floor lamp"),
        ("bed-bench", "Bed bench"),
        ("framed-print", "Framed print"),
    ]
    missing = [slug for slug, _label in entries if not os.path.exists(os.path.join(TILE_DIR, f"{slug}.png"))]
    if missing:
        raise SystemExit(f"missing tiles: {', '.join(missing)}")
    rows = (len(entries) + COLUMNS - 1) // COLUMNS
    width = MARGIN * 2 + COLUMNS * TILE_W + (COLUMNS - 1) * GAP
    height = MARGIN * 2 + rows * (TILE_H + CAPTION_H) + (rows - 1) * GAP
    sheet = Image.new("RGB", (width, height), PAPER)
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype("/usr/share/fonts/truetype/macos/Inter-SemiBold.ttf", 28)
    for index, (slug, label) in enumerate(entries):
        column = index % COLUMNS
        row = index // COLUMNS
        x = MARGIN + column * (TILE_W + GAP)
        y = MARGIN + row * (TILE_H + CAPTION_H + GAP)
        tile = Image.open(os.path.join(TILE_DIR, f"{slug}.png")).convert("RGB")
        if tile.size != (TILE_W, TILE_H):
            tile = tile.resize((TILE_W, TILE_H), Image.Resampling.LANCZOS)
        sheet.paste(tile, (x, y))
        draw.rectangle((x, y + TILE_H, x + TILE_W, y + TILE_H + CAPTION_H), fill=(250, 246, 239))
        draw.line((x, y + TILE_H, x + TILE_W, y + TILE_H), fill=RULE, width=2)
        box = draw.textbbox((0, 0), label, font=font)
        text_w = box[2] - box[0]
        text_h = box[3] - box[1]
        draw.text(
            (x + (TILE_W - text_w) / 2, y + TILE_H + (CAPTION_H - text_h) / 2 - 2),
            label,
            fill=INK,
            font=font,
        )
    os.makedirs(os.path.dirname(DEST), exist_ok=True)
    sheet.save(DEST, "PNG")
    print(f"wrote {DEST} ({width}x{height})")


if __name__ == "__main__":
    sys.exit(main())
