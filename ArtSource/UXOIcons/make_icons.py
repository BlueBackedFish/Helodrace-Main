"""Designation/gizmo icons for unexploded ordnance (Docs/Cluster_Munitions_and_White_Phosphorus.md).

python ArtSource/UXOIcons/make_icons.py  ->  Textures/UI/Designations/HD_MarkUXO.png, HD_DetonateUXO.png
Drawn at 4x and downsampled for anti-aliasing; 64 px like the vanilla designation icons.
"""
import math
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Textures/UI/Designations"
S = 256


def finish(image, name):
    OUT.mkdir(parents=True, exist_ok=True)
    image.resize((64, 64), Image.LANCZOS).save(OUT / name)


def mark():
    # Red-bordered warning triangle with an exclamation mark, as on mine-field marker signs.
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    outer = [(128, 14), (246, 230), (10, 230)]
    inner = [(128, 62), (206, 204), (50, 204)]
    d.polygon(outer, fill=(20, 20, 20, 255))
    d.polygon([(128, 26), (234, 222), (22, 222)], fill=(214, 38, 30, 255))
    d.polygon(inner, fill=(250, 246, 236, 255))
    d.rounded_rectangle((116, 100, 140, 166), 10, fill=(20, 20, 20, 255))
    d.ellipse((114, 174, 142, 198), fill=(20, 20, 20, 255))
    finish(im, "HD_MarkUXO.png")


def detonate():
    # Orange burst around a dark charge block with a fuse.
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    points = []
    for i in range(24):
        r = 118 if i % 2 == 0 else 66
        a = math.pi * 2 * i / 24 - math.pi / 2
        points.append((128 + r * math.cos(a), 128 + r * math.sin(a)))
    d.polygon(points, fill=(20, 20, 20, 255))
    d.polygon([(128 + (x - 128) * 0.88, 128 + (y - 128) * 0.88) for x, y in points], fill=(245, 140, 30, 255))
    d.ellipse((76, 76, 180, 180), fill=(255, 220, 90, 255))
    d.rounded_rectangle((92, 108, 164, 160), 8, fill=(40, 40, 36, 255))
    d.line((128, 108, 150, 80), fill=(40, 40, 36, 255), width=8)
    finish(im, "HD_DetonateUXO.png")


if __name__ == "__main__":
    mark()
    detonate()
