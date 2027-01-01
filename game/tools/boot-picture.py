#!/usr/bin/env python3
"""The picture behind the loading page, game/ui/boot/hearth.png, from a still of the lane: boot-picture.py STILL OUT. Needs pillow, fonttools, brotli and numpy.
The engine shows it before any of our code runs, and LoadingPage.cs draws its words and its bar on the same one; so the sheet stands here, and the numbers below
are LoadingPage's (Wide, High, Down, Bar0, Track, Thick, and the name's place). The engine reads only PNG there: 256 colours keep it small.
The still: 1920x1080, without people or the interface, for example
Hearth --resolution 1920x1080 -- --new --hour=17.3 --weather=clear --picture=high --hud=off --passers=off --max-people=0 --walls=up --frames=120 --shot=STILL --at=10,-9 --yaw=-1.45 --pitch=0.13 --distance=32"""
import io, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

here = os.path.dirname(os.path.abspath(__file__))
W, H, WIDE, HIGH, DOWN, ROUND = 1920, 1080, 640, 264, 136, 26
BAR0, TRACK, THICK, NAME = 36, 520, 16, -42
INK = (0x17, 0x32, 0x4d)
FINE = 3

def font(weight, size):
    face = instancer.instantiateVariableFont(TTFont(here + "/../ui/fonts/Outfit.woff2"), {"wght": weight})
    face.flavor = None
    out = io.BytesIO(); face.save(out); out.seek(0)
    return ImageFont.truetype(out, size)

def shape(box, round_, grow=0, soft=0):
    """A rounded box as a mask, its edge drawn finely."""
    x, y, w, h = box
    mask = Image.new("L", (W * FINE, H * FINE))
    ImageDraw.Draw(mask).rounded_rectangle([(x - grow) * FINE, (y - grow) * FINE, (x + w + grow) * FINE - 1, (y + h + grow) * FINE - 1], (round_ + grow) * FINE, fill=255)
    mask = mask.resize((W, H), Image.LANCZOS)
    return np.asarray(mask.filter(ImageFilter.GaussianBlur(soft)) if soft else mask, float)[..., None] / 255

still = Image.open(sys.argv[1]).convert("RGB").resize((W, H), Image.LANCZOS)
back = np.asarray(still.filter(ImageFilter.GaussianBlur(float(os.environ.get("SOFT", 0.6)))), float)
hazy = np.asarray(still.filter(ImageFilter.GaussianBlur(26)), float)
# (A breath of the page's old pale sky over all of it, so that the sheet stays the first thing seen.)
back = back * 0.95 + np.array([0xd6, 0xe8, 0xf6]) * 0.05
box = ((W - WIDE) // 2, H // 2 + DOWN - HIGH // 2, WIDE, HIGH)
x, y, w, h = box
shadow = np.roll(shape(box, ROUND, 2, 15), 10, axis=0) * 0.34
back = back * (1 - shadow) + np.array(INK) * shadow
# The interface's panel glass (Glaze.Panel): what is behind it blurred, white over it, a bright rim.
down = np.clip((np.arange(H) - y) / h, 0, 1)[:, None, None]
tint = np.array([255, 255, 255]) * (1 - down) + np.array([0xea, 0xf3, 0xfc]) * down
thick = 0.88 * (1 - down) + 0.78 * down
glass = hazy * (1 - thick) + tint * thick
whole, inner = shape(box, ROUND), shape(box, ROUND, -2)
rim = (whole - inner) * 0.9
back = back * (1 - whole) + glass * whole
back = back * (1 - rim) + 255 * rim
groove = shape(((W - TRACK) // 2, H // 2 + DOWN + BAR0, TRACK, THICK), THICK / 2)
back = back * (1 - groove) + np.array([0xaf, 0xba, 0xc6]) * groove
page = Image.fromarray(np.clip(back + 0.5, 0, 255).astype("uint8"))
ImageDraw.Draw(page).text((W / 2, H / 2 + DOWN + NAME), "Hearth", font=font(690, 58), fill=INK, anchor="ms")
page.save(sys.argv[2].replace(".png", "-full.png")) if os.environ.get("FULL") else None
# (A weave finer than one of the 256 steps, so that the sheet and the glow of a lamp do not fall into bands.)
weave = np.tile(np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 4 - 1.9, (H // 4, W // 4))[..., None]
woven = Image.fromarray(np.clip(np.asarray(page, float) + weave, 0, 255).astype("uint8"))
woven.quantize(palette=page.quantize(256, method=Image.MEDIANCUT, kmeans=6), dither=Image.Dither.NONE).save(sys.argv[2], optimize=True)
print(sys.argv[2], os.path.getsize(sys.argv[2]) // 1000, "kB")
