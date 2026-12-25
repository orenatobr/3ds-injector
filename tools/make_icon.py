#!/usr/bin/env python3
"""Draws the app icon (a cartridge with an arrow) into src/Injector.App/Assets: app.png (1024) and app.ico. Needs Pillow."""
import pathlib
from PIL import Image, ImageDraw

OUT = pathlib.Path(__file__).resolve().parent.parent / "src/Injector.App/Assets"
S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
bg = Image.new("RGBA", (S, S))
px = bg.load()
for y in range(S):
    for x in range(S):
        t = (x + y) / (2 * S)
        px[x, y] = (int(44 * t), int(144 + 67 * t), int(192 + 40 * t), 255)
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle([60, 60, S - 60, S - 60], radius=210, fill=255)
img.paste(bg, (0, 0), mask)
d = ImageDraw.Draw(img)
white = (255, 255, 255, 255)
d.rounded_rectangle([290, 250, 734, 760], radius=60, outline=white, width=44)
d.rectangle([380, 250, 644, 360], fill=white)
d.rounded_rectangle([360, 420, 664, 600], radius=28, fill=white)
d.rectangle([400, 690, 624, 760], fill=white)
d.polygon([(512, 120), (610, 230), (414, 230)], fill=white)
img.save(OUT / "app.png")
img.resize((256, 256), Image.LANCZOS).save(OUT / "app.ico", sizes=[(16, 16), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
