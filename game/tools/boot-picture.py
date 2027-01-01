#!/usr/bin/env python3
"""The picture behind the loading page, game/ui/boot/hearth.png, from a still of the lane: boot-picture.py STILL OUT. Needs pillow, fonttools, brotli and numpy.
The engine shows it before any of our code runs, and LoadingPage.cs draws its words and its bar on the same one; so the sheet stands here, and the numbers below
are LoadingPage's (Wide, High, Down, Bar0, Track, Thick, and the name's place). The engine reads only PNG there: 256 colours keep it small.
The still: 1920x1080, without people or the interface, for example
Hearth --resolution 1920x1080 -- --new --hour=18.5 --weather=clear --picture=high --hud=off --passers=off --max-people=0 --walls=up --frames=120 --shot=STILL --at=X,Z --yaw=.. --pitch=.. --distance=.."""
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
back = np.asarray(still.filter(ImageFilter.GaussianBlur(float(os.environ.get("SOFT", 3)))), float)
hazy = np.asarray(still.filter(ImageFilter.GaussianBlur(26)), float)
# (A breath of the page's old pale sky over all of it, so that the sheet stays the first thing seen.)
back = back * 0.9 + np.array([0xd6, 0xe8, 0xf6]) * 0.1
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
back = back * (1 - groove) + np.array([0xc4, 0xcb, 0xd3]) * groove
page = Image.fromarray(np.clip(back + 0.5, 0, 255).astype("uint8"))
ImageDraw.Draw(page).text((W / 2, H / 2 + DOWN + NAME), "Hearth", font=font(690, 58), fill=INK, anchor="ms")
page.save(sys.argv[2].replace(".png", "-full.png")) if os.environ.get("FULL") else None
page.quantize(256, method=Image.MEDIANCUT, kmeans=4, dither=Image.Dither.FLOYDSTEINBERG if os.environ.get("DITHER") else Image.Dither.NONE).save(sys.argv[2], optimize=True)
print(sys.argv[2], os.path.getsize(sys.argv[2]) // 1000, "kB")
