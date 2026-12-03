"""Compose catalog renders into one labeled contact sheet. Run with system Python."""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

FONT = "/usr/share/fonts/truetype/macos/Inter-Medium.ttf"
SHEET = Path("/cursor/stores/bc-0809c7d1-2fce-4d79-8b0b-aa14e1490bae/media/props/living.png")


ORDER = [
    ("sofa", "Rolled sofa"),
    ("loveseat", "Track loveseat"),
    ("armchair", "Club chair"),
    ("ottoman", "Tufted ottoman"),
    ("pillow-square", "Piped pillow"),
    ("pillow-lumbar", "Banded lumbar"),
    ("pillow-round", "Round pillow"),
    ("pouf", "Stitched pouf"),
    ("coffee-table", "Oval coffee table"),
    ("side-table", "Fluted side table"),
    ("media-console", "Reeded console"),
    ("television", "Pane television"),
    ("bookshelf", "Open bookshelf"),
    ("floor-lamp", "Arc floor lamp"),
    ("table-lamp", "Gourd table lamp"),
    ("rug", "Medallion rug"),
    ("curtains", "Tied curtains"),
    ("plant", "Broadleaf plant"),
    ("fireplace", "Mantel fireplace"),
    ("media-wall", "Slat media wall"),
    ("throw", "Knit throw"),
    ("picture-frame", "Framed study"),
]


def main() -> None:
    shot_dir = Path(sys.argv[1] if len(sys.argv) > 1 else "/tmp/living-shots")
    items = [{"file": str(shot_dir / f"{stem}.png"), "label": label} for stem, label in ORDER]
    cols = 6
    rows = (len(items) + cols - 1) // cols
    thumb = 500
    label_h = 58
    gap = 22
    margin = 36
    width = margin * 2 + cols * thumb + (cols - 1) * gap
    height = margin * 2 + rows * (thumb + label_h) + (rows - 1) * gap
    sample = Image.open(items[0]["file"]).convert("RGB")
    paper = sample.getpixel((8, 8))
    sheet = Image.new("RGB", (width, height), paper)
    draw = ImageDraw.Draw(sheet)
    font = ImageFont.truetype(FONT, 28)
    ink = (62, 44, 36)
    for index, item in enumerate(items):
        col, row = index % cols, index // cols
        x = margin + col * (thumb + gap)
        y = margin + row * (thumb + label_h + gap)
        image = Image.open(item["file"]).convert("RGB")
        image.thumbnail((thumb, thumb), Image.Resampling.LANCZOS)
        sheet.paste(image, (x + (thumb - image.width) // 2, y + thumb - image.height))
        text = item["label"]
        box = draw.textbbox((0, 0), text, font=font)
        draw.text((x + (thumb - (box[2] - box[0])) / 2, y + thumb + 12), text, fill=ink, font=font)
    SHEET.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(SHEET, "PNG")
    print(SHEET, sheet.size)


if __name__ == "__main__":
    main()
