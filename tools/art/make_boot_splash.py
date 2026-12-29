#!/usr/bin/env python3
"""Boot splash (all platforms): the game's cover art on a dark red field with a LOADING panel, in the game's own 5x7 pixel font.
Godot shows it from the moment the engine is up until the game's own loading screen takes over (about 30 s on a phone, shorter on a PC).
Writes assets/ui/boot_splash.png. Run from the repository root: python3 tools/art/make_boot_splash.py"""
import re
from PIL import Image, ImageDraw

W, H = 1920, 1080
BG = (58, 8, 6)
src = open("src/UI/PixelFont.cs", encoding="utf-8").read()
glyphs = {m.group(1): m.group(2).split() for m in re.finditer(r"\['(.)'\] = \"([.# ]+)\"", src)}

def text_width(s, scale): return len(s) * 6 * scale - scale
def draw_text(d, s, cx, y, scale, fill, shadow=None):
    x = cx - text_width(s, scale) // 2
    for ch in s:
        g = glyphs.get(ch.upper())
        if g:
            for r, row in enumerate(g):
                for c, v in enumerate(row):
                    if v == "#":
                        if shadow: d.rectangle([x + c*scale + scale, y + r*scale + scale, x + c*scale + 2*scale - 1, y + r*scale + 2*scale - 1], fill=shadow)
        x += 6 * scale
    x = cx - text_width(s, scale) // 2
    for ch in s:
        g = glyphs.get(ch.upper())
        if g:
            for r, row in enumerate(g):
                for c, v in enumerate(row):
                    if v == "#": d.rectangle([x + c*scale, y + r*scale, x + c*scale + scale - 1, y + r*scale + scale - 1], fill=fill)
        x += 6 * scale

img = Image.new("RGB", (W, H), BG)
cover = Image.open("assets/ui/loading_cover.jpg").convert("RGB")
ch = H; cw = round(cover.width * ch / cover.height)
cover = cover.resize((cw, ch), Image.NEAREST)
img.paste(cover, ((W - cw) // 2, 0))
d = ImageDraw.Draw(img, "RGBA")
# the panel over the cover's lower third
px0, px1, py0, py1 = W // 2 - 620, W // 2 + 620, 650, 945
d.rectangle([px0, py0, px1, py1], fill=(10, 4, 4, 225), outline=(200, 40, 30, 255), width=4)
draw_text(d, "LOADING", W // 2, py0 + 28, 14, (255, 205, 60), shadow=(120, 20, 10))
draw_text(d, "THIS MIGHT TAKE A WHILE", W // 2, py0 + 28 + 7*14 + 30, 7, (240, 236, 220))
draw_text(d, "PLEASE WAIT, TOVARISH", W // 2, py0 + 28 + 7*14 + 30 + 7*7 + 22, 5, (170, 165, 150))
img.save("assets/ui/boot_splash.png")
print("wrote assets/ui/boot_splash.png", img.size)
