"""Draw the MOE pistol grip, export its texture and enter it in manifest.json.

The body keeps the outline of the grip traced from the World of Guns barrett_mrad model, moved onto the AR-15 canvas (top
edge y 322, front edge x 812, the lines every AR-15 grip meets the lower receiver on). The beavertail, the pebbled side
panel, the ribs down both straps, the name plate and the cap in the base follow the maker's photograph
(https://www.opticsplanet.com/v/mag415-blk-magpul-moe-ar-grip-black-mpimag415blk.html).

Usage:
    python -P ArtSource/AR15Vector/make_grip_moe.py
"""
import json
import math
import os
import random
import sys
import tempfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from svg_extract import alpha_box, inkscape_png, save_png, save_text  # noqa: E402

NAME = "HDG_AR15_Grip_MOE"
SVG = os.path.join(HERE, NAME + ".svg")
PNG = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15", NAME + ".png")
AREA = (600, 260, 840, 600)
BASE, EDGE, PANEL, PEBBLE, LIGHT, DARK = "#313234", "#28292b", "#252628", "#2c2d2f", "#3b3c3f", "#1b1c1d"

BODY = ("M734,322 H804 Q812,322 812,330 V389.5 L799,395 L795.5,397.5 L792,403 L778.5,434 L731.5,534 Q726,546 730.75,554.5 "
        "A9.74,9.74 0 0 1 716,563.75 L633,525 A10.76,10.76 0 0 1 623.75,516.75 L638.5,488.25 L655.5,458 L673.75,428 L694,398 "
        "Q706,378 706,353 Q705,321 678,305 Q669,300 669,292 Q669,281 681,280 Q722,281 734,322 Z")
# Centre lines of the straps, for the ribs: front from under the lip to the toe, back from the web to the heel.
FRONT = [(789, 410), (778.5, 434), (734, 528.5)]
BACK = [(684, 412.7), (673.75, 428), (655.5, 458), (638.5, 488.25), (630, 504.5)]
PANEL_AT = [(708, 398), (768, 411), (712, 535), (645, 503)]


def along(line, step):
    """Points every ``step`` px along a polyline, with the direction there."""
    left = 0.0
    for (x0, y0), (x1, y1) in zip(line, line[1:]):
        run = math.hypot(x1 - x0, y1 - y0)
        dx, dy = (x1 - x0) / run, (y1 - y0) / run
        while left <= run:
            yield x0 + dx * left, y0 + dy * left, dx, dy
            left += step
        left -= run


def ribs(line, side):
    """Grooves cut square across a strap, from its outer edge ``side`` * 8 px inward."""
    out = []
    for x, y, dx, dy in along(line, 7.5):
        nx, ny = -dy * side, dx * side
        out.append("M%.1f,%.1f L%.1f,%.1f" % (x - nx, y - ny, x + nx * 8, y + ny * 8))
    return '<path d="%s" fill="none" stroke="%s" stroke-width="2.6"/>' % (" ".join(out), DARK)


def rounded(points, r):
    d = []
    for i, p in enumerate(points):
        a, b = points[i - 1], points[(i + 1) % len(points)]
        ends = []
        for q in (a, b):
            run = math.hypot(q[0] - p[0], q[1] - p[1])
            ends.append((p[0] + (q[0] - p[0]) * r / run, p[1] + (q[1] - p[1]) * r / run))
        d.append("%s%.1f,%.1f Q%.1f,%.1f %.1f,%.1f" % ("L" if i else "M", *ends[0], *p, *ends[1]))
    return " ".join(d) + " Z"


def pebbles():
    """Irregular grains on a jittered grid inside the panel."""
    rng = random.Random(415)
    a, b, c, e = PANEL_AT
    out = []
    rows, cols = 17, 8
    for i in range(rows):
        for j in range(cols):
            v = (i + 0.5 + rng.uniform(-.2, .2)) / rows * .93 + .035
            u = (j + 0.5 + (.25 if i % 2 else -.25) + rng.uniform(-.15, .15)) / cols * .9 + .05
            x = (a[0] * (1 - u) + b[0] * u) * (1 - v) + (e[0] * (1 - u) + c[0] * u) * v
            y = (a[1] * (1 - u) + b[1] * u) * (1 - v) + (e[1] * (1 - u) + c[1] * u) * v
            ring = [(x + rng.uniform(1.9, 3.1) * math.cos(t), y + rng.uniform(1.9, 3.1) * math.sin(t))
                    for t in (k * math.tau / 5 + rng.uniform(-.3, .3) for k in range(5))]
            out.append("M" + " L".join("%.1f,%.1f" % p for p in ring) + " Z")
    return '<path d="%s" fill="%s"/>' % (" ".join(out), PEBBLE)


def drawing():
    x0, y0, x1, y1 = AREA
    letters = "M751,350 V341 L754.5,346 L758,341 V350 M762.5,341 H769.5 V350 H762.5 Z M781,341 H774 V350 H781 M774,345.5 H780"
    return "\n".join([
        '<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="%d %d %d %d">' % (x1 - x0, y1 - y0, x0, y0, x1 - x0, y1 - y0),
        '<clipPath id="body"><path d="%s"/></clipPath>' % BODY,
        '<g id="g_ar15_grip_moe" clip-path="url(#body)">',
        '<path d="%s" fill="%s"/>' % (BODY, BASE),
        # straps, darker: back one runs up into the web under the beavertail
        '<path d="M669,292 Q669,300 678,305 Q705,321 706,353 Q706,378 694,398 L673.75,428 L655.5,458 L638.5,488.25 L623,517 L633,522 '
        'L648,490 L664,463 L682,433.5 L703,402.5 Q716,381 716,352 Q714,313 681,296 Z" fill="%s"/>' % EDGE,
        '<path d="M799,395 L792,403 L778.5,434 L731.5,534 L720,529 L769,425 L781,397 Z" fill="%s"/>' % EDGE,
        ribs(FRONT, 1), ribs(BACK, -1),
        '<path d="%s" fill="%s"/>' % (rounded(PANEL_AT, 9), PANEL), pebbles(),
        # name plate
        '<rect x="744" y="336" width="43" height="19" rx="6" fill="%s"/>' % EDGE,
        '<path d="%s" fill="none" stroke="%s" stroke-width="2"/>' % (letters, LIGHT),
        # base: the storage cap and its latch
        '<path d="M660,527.5 L700,546 L696,555 L656,536.5 Z" fill="%s"/>' % DARK,
        '<path d="M664,532.5 L696,547.3 L694,551.8 L662,537 Z" fill="%s"/>' % LIGHT,
        '</g>', '</svg>', ''])


def main():
    save_text(drawing(), SVG)
    with tempfile.TemporaryDirectory() as tmp:
        raw = os.path.join(tmp, "raw.png")
        size = AREA[2] - AREA[0], AREA[3] - AREA[1]
        inkscape_png(SVG, (0, 0) + size, size[0], raw)
        image = Image.open(raw).convert("RGBA")
        box = alpha_box(image)
        save_png(image.crop(box), PNG, optimize=True)
    entry = {"variant": "MOE", "label": "g_ar15_grip_moe", "svgId": "g_ar15_grip_moe", "texture": NAME,
             "x": AREA[0] + box[0], "y": AREA[1] + box[1], "width": box[2] - box[0], "height": box[3] - box[1]}
    path = os.path.join(HERE, "manifest.json")
    with open(path, encoding="utf-8") as f:
        text = f.read()
    manifest = json.loads(text)
    manifest["parts"] = [p for p in manifest["parts"] if p["texture"] != NAME] + [entry]
    save_text(json.dumps(manifest, indent=2, ensure_ascii=False) + ("\n" if text.endswith("\n") else ""), path)
    print(entry)


if __name__ == "__main__":
    main()
