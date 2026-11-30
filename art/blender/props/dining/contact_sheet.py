"""Compose the Marlow dining contact sheet from Blender cell renders."""

from __future__ import annotations

import json
import math
import sys

from PIL import Image, ImageDraw, ImageFont

PAPER = (246, 241, 232, 255)
INK = (60, 46, 36, 255)
MUTED = (120, 96, 74, 255)
RULE = (214, 196, 172, 255)
FONT = "/usr/share/fonts/truetype/macos/Inter-Medium.ttf"
FONT_REG = "/usr/share/fonts/truetype/macos/Inter-Regular.ttf"
SERIF = "/usr/share/fonts/truetype/croscore/Tinos-Bold.ttf"


def grid_shape(count: int) -> tuple[int, int]:
    if count <= 16:
        cols = 4
    else:
        cols = 6
    return cols, math.ceil(count / cols)


def main() -> None:
    manifest = json.loads(open(sys.argv[1], encoding="utf-8").read())
    out_path = sys.argv[2]
    cells = manifest["cells"]
    cols, rows = grid_shape(len(cells))
    cell = 520 if cols <= 4 else 440
    label_h = 58
    gap = 22
    margin = 36
    header = 88
    width = margin * 2 + cols * cell + (cols - 1) * gap
    height = margin * 2 + header + rows * (cell + label_h) + (rows - 1) * gap
    sheet = Image.new("RGBA", (width, height), PAPER)
    draw = ImageDraw.Draw(sheet)
    title_font = ImageFont.truetype(SERIF, 36)
    sub_font = ImageFont.truetype(FONT_REG, 16)
    label_font = ImageFont.truetype(FONT, 20 if cols <= 4 else 18)
    draw.text((margin, margin), manifest.get("title", "Marlow dining"), fill=INK, font=title_font)
    draw.text((margin, margin + 44), "Original dining catalog", fill=MUTED, font=sub_font)
    draw.line((margin, margin + header - 16, width - margin, margin + header - 16), fill=RULE, width=1)

    for index, cell_info in enumerate(cells):
        col = index % cols
        row = index // cols
        x = margin + col * (cell + gap)
        y = margin + header + row * (cell + label_h + gap)
        image = Image.open(cell_info["file"]).convert("RGBA")
        image = image.resize((cell, cell), Image.Resampling.LANCZOS)
        frame = Image.new("RGBA", (cell, cell), PAPER)
        frame.alpha_composite(image)
        sheet.alpha_composite(frame, (x, y))
        label = cell_info["label"]
        box = draw.textbbox((0, 0), label, font=label_font)
        text_w = box[2] - box[0]
        draw.text((x + (cell - text_w) / 2, y + cell + 16), label, fill=INK, font=label_font)

    sheet.convert("RGB").save(out_path, "PNG")
    print(f"contact sheet {out_path} {width}x{height}")


if __name__ == "__main__":
    main()
