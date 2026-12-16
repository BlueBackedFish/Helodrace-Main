"""Zoomed review sheet of a legacy gun's Krita shapes, for telling which shape is which part.

kra_shapes.py numbers the shapes on a full-canvas sheet that is too small to read for a gun drawn
across part of a large canvas. This crops the legacy picture to the shapes, enlarges it and draws
each shape's bounding box and number; a window (kra px) can be given to look closer.

Usage:
    python -I ArtSource/LegacyGraph/shape_zoom.py <shapes.json> <legacy.png> <out.png> [x0 y0 x1 y1] [--only n,n,...]
"""
import argparse
import colorsys
import json

from PIL import Image, ImageDraw, ImageFont


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("shapes")
    ap.add_argument("png")
    ap.add_argument("out")
    ap.add_argument("window", nargs="*", type=float)
    ap.add_argument("--only", default="")
    ap.add_argument("--width", type=int, default=2400)
    args = ap.parse_args()
    data = json.load(open(args.shapes, encoding="utf-8"))
    shapes = data["shapes"]
    only = {int(n) for n in args.only.split(",") if n}
    if only:
        shapes = [s for s in shapes if s["n"] in only]
    W, H = data["canvas_px"]
    pic = Image.open(args.png).convert("RGBA")
    sx, sy = pic.width / W, pic.height / H
    if args.window:
        x0, y0, x1, y1 = args.window
    else:
        x0 = min(s["bbox"][0] for s in shapes) - 6
        y0 = min(s["bbox"][1] for s in shapes) - 6
        x1 = max(s["bbox"][2] for s in shapes) + 6
        y1 = max(s["bbox"][3] for s in shapes) + 6
    crop = pic.crop((round(x0 * sx), round(y0 * sy), round(x1 * sx), round(y1 * sy)))
    z = args.width / crop.width
    big = Image.new("RGBA", (args.width, round(crop.height * z)), (150, 158, 146, 255))
    big.alpha_composite(crop.resize(big.size, Image.LANCZOS))
    d = ImageDraw.Draw(big)
    try:
        font = ImageFont.truetype("arial.ttf", 22)
    except OSError:
        font = ImageFont.load_default()
    for i, s in enumerate(shapes):
        if not (s["bbox"][2] > x0 and s["bbox"][0] < x1 and s["bbox"][3] > y0 and s["bbox"][1] < y1):
            continue
        r, g, b = colorsys.hsv_to_rgb((i * 0.137) % 1, 1, 1)
        col = (int(r * 255), int(g * 255), int(b * 255), 255)
        bx0, by0, bx1, by1 = [(v - o) * z for v, o in zip(s["bbox"], (x0, y0, x0, y0))]
        d.rectangle((bx0, by0, bx1, by1), outline=col, width=2)
        d.text((bx0 + 2, by0 + 1), str(s["n"]), fill=col, font=font, stroke_width=2, stroke_fill=(0, 0, 0, 255))
    big.save(args.out)
    print("window kra", round(x0, 1), round(y0, 1), round(x1, 1), round(y1, 1), "zoom", round(z, 2))


if __name__ == "__main__":
    main()
