"""Compose the item icon of an M14 graph rifle from its frame's default parts.

The parts are laid out at rest on the 2860x620 canvas as the game paints them (draw order by
layer, source rects cut out) and centred on the frame's reference centre, the middle of all
layer rectangles. The game's picture is 0.4 picture pixels per canvas pixel and grows past one
cell (1024 px) when the rifle and its outline are longer than that; the M14 is 1.10 cells. The
icon is one cell, so a longer rifle is shrunk by the same factor the picture would be to fit.

Usage:
    python -I ArtSource/M14Vector/compose_icon.py HDG_Frame_M14_M14 HDG_M14_Assembled
"""
import math
import os
import sys
import xml.etree.ElementTree as ET

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from publish_textures import SCALE as SHRINK, full_path  # noqa: E402

GRAPH = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")
OUT_TEX = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M14")
CELL = 1024
SCALE = 0.4                      # picture pixels per canvas pixel (GraphWeaponWorldRenderer.CellsPerPixel * 1024)
OUTLINE = 16 / SCALE + 2         # outline radius in canvas pixels plus the picture's 2 px margin (GraphWeaponImage.Paint)


def pair(text):
    return [float(v) for v in text.split(",")]


def main():
    frame_name, icon_name = sys.argv[1], sys.argv[2]
    parts = {d.findtext("defName"): d for d in ET.parse(os.path.join(GRAPH, "GraphParts_M14.xml")).getroot()}
    frame = next(d for d in ET.parse(os.path.join(GRAPH, "GraphWeapons_M14.xml")).getroot() if d.findtext("defName") == frame_name)
    layers = []
    for li in frame.find("defaultParts"):
        for layer in parts[li.text].find("layers"):
            if layer.findtext("rotation"):
                raise SystemExit("rotated layers are not handled: " + li.text)
            x, y = pair(layer.findtext("offset"))
            w, h = pair(layer.findtext("size"))
            rect = layer.findtext("sourceRect")
            layers.append((float(layer.findtext("layer")), layer.findtext("texPath"), x, y, w, h, rect and [int(v) for v in pair(rect)]))
    left, top = min(l[2] for l in layers), min(l[3] for l in layers)
    right, bottom = max(l[2] + l[4] for l in layers), max(l[3] + l[5] for l in layers)
    cx, cy = (left + right) / 2, (top + bottom) / 2
    half = max(max(abs(l[2] + l[4] / 2 - cx) + l[4] / 2, abs(l[3] + l[5] / 2 - cy) + l[5] / 2) for l in layers) + OUTLINE
    picture = max(CELL, math.ceil(2 * half * SCALE))
    scale = SCALE * CELL / picture

    canvas = Image.new("RGBA", (int(right) + 1, int(bottom) + 1), (0, 0, 0, 0))
    for _, tex, x, y, w, h, rect in sorted(layers, key=lambda l: l[0]):
        image = Image.open(full_path(tex)).convert("RGBA")
        if rect:
            image = image.crop(tuple(round(v / SHRINK) for v in (rect[0], rect[1], rect[0] + rect[2], rect[1] + rect[3])))   # the Def's box is in the game's small picture
        if image.size != (int(w), int(h)):
            image = image.resize((int(w), int(h)), Image.LANCZOS)
        canvas.alpha_composite(image, (int(x), int(y)))
    rifle = canvas.resize((round(canvas.width * scale), round(canvas.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    icon.alpha_composite(rifle, (round(CELL / 2 - cx * scale), round(CELL / 2 - cy * scale)))
    path = os.path.join(OUT_TEX, icon_name + ".png")
    icon.save(path, optimize=True)
    print("icon", icon_name, "picture", picture, "px, scale %.4f" % scale, icon.getchannel("A").getbbox())


if __name__ == "__main__":
    main()
