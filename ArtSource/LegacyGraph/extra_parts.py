"""Draw replacement parts that no model has and add them to a family's textures.

A family's ``extra_art.py`` fills a dict of part name -> SVG shapes in canvas pixels, using the helpers below, and calls
``export``. That writes ``ArtSource/<Family>Vector/extra.svg``, renders only those parts into the family's texture folder and
adds them to its manifest.json; the parts drawn from the model stay as they are.

House style: one flat tone per face, darker the further it lies from the viewer, no outlines, no gradients.
"""
import json
import os
import re

import numpy as np
from PIL import Image

from svg_extract import REPO, extract_family, file_name

STEEL = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]      # Parkerized steel and anodized aluminum
POLYMER = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]
PITCH, TOOTH = 24.05, 11.5              # MIL-STD-1913 slot pitch and tooth width, px


def path(d, fill):
    return '<path fill-rule="evenodd" style="fill:%s" d="%s"/>' % (fill, d)


def poly(fill, *rings):
    """Polygon; rings after the first are holes. Each ring is "x,y x,y ..." or a list of points."""
    points = lambda r: [tuple(map(float, p.split(","))) for p in r.split()] if isinstance(r, str) else r
    return path("".join("M" + "L".join("%.2f,%.2f" % p for p in points(r)) + "Z" for r in rings), fill)


def box(fill, x0, y0, x1, y1, r=0):
    return '<rect x="%.2f" y="%.2f" width="%.2f" height="%.2f" rx="%g" style="fill:%s"/>' % (x0, y0, x1 - x0, y1 - y0, r, fill)


def dot(fill, x, y, r):
    return '<circle cx="%.2f" cy="%.2f" r="%.2f" style="fill:%s"/>' % (x, y, r, fill)


def inside(name, outline, faces):
    """``outline`` (one path) with ``faces`` drawn on it; whatever a face draws beyond the outline is cut off."""
    d = re.search(r' d="([^"]*)"', outline).group(1)
    return ['<clipPath id="in_%s"><path clip-rule="evenodd" d="%s"/></clipPath>' % (name, d), outline, '<g clip-path="url(#in_%s)">' % name, *faces, "</g>"]


def line(fill, points, width):
    """A seam or a wire: an open line of points, drawn ``width`` wide."""
    d = "M" + "L".join("%.2f,%.2f" % tuple(map(float, p.split(","))) for p in points.split())
    return '<path style="fill:none;stroke:%s;stroke-width:%g;stroke-linejoin:round;stroke-linecap:round" d="%s"/>' % (fill, width, d)


def rail(first, count, top, base, tooth, body, down=False):
    """Picatinny rail of ``count`` teeth, the first one starting at ``first``; ``top`` is the outer face, ``base`` the seat."""
    sign = -1 if down else 1
    foot = top + sign * 7
    spans = [(first + PITCH * k, first + PITCH * k + TOOTH) for k in range(count)]
    flat = lambda a, b: (min(a, b), max(a, b))
    y0, y1 = flat(foot - sign, base)
    t0, t1 = flat(top, foot)
    return [box(body, first - 2, y0, spans[-1][1] + 2, y1)] + [box(tooth, a, t0, b, t1) for a, b in spans]


def slot_x(first, k):
    """Middle of slot ``k`` of a rail whose first tooth starts at ``first``."""
    return round(first + TOOTH + (PITCH - TOOTH) / 2 + PITCH * k, 1)


def rail_plate(x, y, slots, body, tooth):
    """A rail facing the viewer: its first tooth starts at ``x``, its middle lies at ``y``."""
    end = x + PITCH * slots + TOOTH
    return [box(body, x - 6, y - 25, end + 6, y + 25, 3), *(box(tooth, x + PITCH * k, y - 20, x + PITCH * k + TOOTH, y + 20) for k in range(slots + 1))]


def rib(x0, x1, top, seat, fill):
    """The ventilated rib of a field barrel: a flat strip on short posts."""
    return [box(fill, x0, top, x1, top + 7), *(box(fill, x, top + 6, x + 10, seat + 1) for x in range(int(x0) + 8, int(x1) - 10, 64))]


def shell_cuff(outline, x, y, count=5):
    """An elastic sleeve around the butt with 12-gauge shells in its loops, brass down; ``y`` is the top of the first shell."""
    out = [poly(POLYMER[0], outline)]
    for k in range(count):
        a, b = x + 42 * k, y - 4 * k
        out += [box("#8a3226", a, b, a + 34, b + 96, 3), box("#b08d4a", a, b + 78, a + 34, b + 100), box("#8f7038", a - 2, b + 98, a + 36, b + 104)]
    return out + [poly(POLYMER[2], [(x - 6, y + 30), (x + 42 * count - 2, y + 30 - 4 * count), (x + 42 * count - 2, y + 62 - 4 * count), (x - 6, y + 62)])]


def recolor(family, source, name, ramp):
    """Copy a part's picture in other colors: ``ramp`` maps each flat color of the source to its new one."""
    folder = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", family)
    prefix, rgb = "g_%s_" % family.lower(), lambda h: [int(h[i:i + 2], 16) for i in (1, 3, 5)]
    with open(os.path.join(folder, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    entry = man["parts"][prefix + source]
    a = np.array(Image.open(os.path.join(folder, entry["file"])).convert("RGBA")).astype(float)
    old, new = (np.array([rgb(h) for h in side], float) for side in (ramp.keys(), ramp.values()))
    # A pixel on the edge of two faces mixes their colors: keep the mixture, change what is mixed.
    best, out = np.full(a.shape[:2], np.inf), a[..., :3].copy()
    for i in range(len(old)):
        for j in range(i, len(old)):
            step = old[j] - old[i]
            t = np.clip(((a[..., :3] - old[i]) @ step) / max(step @ step, 1), 0, 1)[..., None]
            miss = ((a[..., :3] - old[i] - t * step) ** 2).sum(-1)
            closer = miss < best - 1e-6
            best[closer] = miss[closer]
            out[closer] = (new[i] + t * (new[j] - new[i]))[closer]
    a[..., :3] = out
    file = file_name(family, prefix + name)
    Image.fromarray(a.round().astype("uint8")).save(os.path.join(folder, file), optimize=True)
    man["parts"][prefix + name] = {**entry, "file": file, "notes": "%s in other colors" % source}
    man["parts"] = dict(sorted(man["parts"].items()))
    with open(os.path.join(folder, "manifest.json"), "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(man, indent=2, ensure_ascii=False) + "\n")


def export(family, parts):
    prefix = "g_%s_" % family.lower()
    man_path = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", family, "manifest.json")
    with open(man_path, encoding="utf-8") as f:
        before = json.load(f)
    svg = os.path.join(REPO, "ArtSource", family + "Vector", "extra.svg")
    out = ['<?xml version="1.0" encoding="UTF-8"?>', "<!-- Generated by ArtSource/%sVector/extra_art.py. Edit the script, not this file. -->" % family,
           '<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" '
           'width="{0}px" height="{1}px" viewBox="0 0 {0} {1}">'.format(*before["canvas_px"])]
    for name, shapes in parts.items():
        out += ['<g id="{0}" inkscape:groupmode="layer" inkscape:label="{0}">'.format(prefix + name), *shapes, "</g>"]
    with open(svg, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out + ["</svg>"]) + "\n")
    after = extract_family(family, svg_path=svg, only={prefix + n for n in parts})
    # The header describes the family's own drawing, not this one.
    after = {**before, "extra": "ArtSource/%sVector/extra.svg" % family, "parts": after["parts"]}
    with open(man_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(after, indent=2, ensure_ascii=False) + "\n")
