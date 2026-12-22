"""Compose the item icon of a graph rifle from the parts of its frame.

The icons of the rifles that have a group in ``ar15.svg`` are rendered from that group
(``extract_parts.py``). A rifle without one (the M16A4) is composed here from its frame's default
parts, laid out like the window draws them at rest, at the same scale on the same 1024 canvas.

Usage:
    python compose_icon.py HDG_Frame_AR15_M16A4 M16A4
"""
import os
import sys
import xml.etree.ElementTree as ET

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from publish_textures import full_path  # noqa: E402

GRAPH = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")
OUT_TEX = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15")
CANVAS_WIDTH, CANVAS_HEIGHT, MARGIN = 2480, 720, 80
# Source canvas pixels (2 per document unit) to icon pixels: the extractor's icon scale is 0.8 per unit.
SCALE = 0.4


def main():
    frame_name, key = sys.argv[1], sys.argv[2]
    parts = {d.findtext("defName"): d for d in ET.parse(os.path.join(GRAPH, "GraphParts_AR15.xml")).getroot()}
    frame = next(d for d in ET.parse(os.path.join(GRAPH, "GraphWeapons_AR15.xml")).getroot() if d.findtext("defName") == frame_name)
    layers = []
    for li in frame.find("defaultParts"):
        part = parts[li.text]
        for layer in part.find("layers"):
            x, y = [int(float(v)) for v in layer.findtext("offset").split(",")]
            layers.append((float(layer.findtext("layer")), layer.findtext("texPath"), x, y))
    canvas = Image.new("RGBA", (CANVAS_WIDTH, CANVAS_HEIGHT + 2 * MARGIN), (0, 0, 0, 0))
    for _, tex, x, y in sorted(layers):
        image = Image.open(full_path(tex)).convert("RGBA")
        canvas.alpha_composite(image, (x, y + MARGIN))
    rifle = canvas.crop(canvas.getchannel("A").getbbox())
    rifle = rifle.resize((round(rifle.width * SCALE), round(rifle.height * SCALE)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.paste(rifle, ((1024 - rifle.width) // 2, (1024 - rifle.height) // 2), rifle)
    path = os.path.join(OUT_TEX, "HDG_AR15_%s_Assembled.png" % key)
    icon.save(path, optimize=True)
    print("icon", key, rifle.size)


if __name__ == "__main__":
    main()
