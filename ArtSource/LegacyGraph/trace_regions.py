"""Draft vector shapes from legacy raster art.

Quantizes the legacy picture to a small palette, traces the outline of every colour region along
pixel edges, simplifies it and writes the result as a locked, hidden ``draft_<name>`` layer in the
family SVG, placed at the legacy art's graph scale. The palette goes to palette.json.

The drafts are a starting point only: they still carry the legacy art's perspective and rough
512 px proportions. Parts are redrawn on the datums (Docs/ModularWeapon_LegacyConversion_Rules.md
§3-§5); a draft is never exported (svg_extract skips draft_* layers).

Usage:
    python -I ArtSource/LegacyGraph/trace_regions.py <Family> [--png legacy.png ...] [--colors 12]
        [--strip-outline 3]
"""
import argparse
import json
import os
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

from dimensions import Dimensions  # noqa: E402
from svg_extract import INK_NS, SODI_NS, family_paths, label, q  # noqa: E402

OPAQUE = 128
DARK = 40  # max channel of a baked black outline pixel


def load_rgba(path):
    return np.array(Image.open(path).convert("RGBA"), dtype=np.int32)


def strip_outline(rgba, width):
    """Drop up to ``width`` rings of near-black pixels from the edge inwards (baked outlines)."""
    rgba = rgba.copy()
    for _ in range(width):
        opaque = rgba[..., 3] >= OPAQUE
        pad = np.pad(opaque, 1, constant_values=False)
        edge = opaque & ~(pad[:-2, 1:-1] & pad[2:, 1:-1] & pad[1:-1, :-2] & pad[1:-1, 2:])
        dark = rgba[..., :3].max(axis=2) <= DARK
        rgba[edge & dark, 3] = 0
    return rgba


def palette(rgbas, count, iterations=12):
    """Deterministic k-means over the opaque pixels of all pictures."""
    pixels = np.concatenate([r[r[..., 3] >= OPAQUE][:, :3] for r in rgbas]).astype(np.float64)
    if len(pixels) == 0:
        return np.zeros((0, 3)), np.zeros(0)
    coarse = (pixels // 8).astype(np.int64)
    keys, inverse, counts = np.unique(coarse[:, 0] * 1024 + coarse[:, 1] * 32 + coarse[:, 2],
                                      return_inverse=True, return_counts=True)
    order = np.argsort(-counts, kind="stable")
    centres = []
    for i in order:
        c = pixels[inverse == i].mean(axis=0)
        if all(np.abs(c - d).max() > 12 for d in centres):
            centres.append(c)
        if len(centres) == count:
            break
    centres = np.array(centres)
    for _ in range(iterations):
        nearest = np.argmin(((pixels[:, None, :] - centres[None, :, :]) ** 2).sum(axis=2), axis=1)
        for j in range(len(centres)):
            members = pixels[nearest == j]
            if len(members):
                centres[j] = members.mean(axis=0)
    nearest = np.argmin(((pixels[:, None, :] - centres[None, :, :]) ** 2).sum(axis=2), axis=1)
    share = np.bincount(nearest, minlength=len(centres)) / len(pixels)
    order = np.argsort(-share, kind="stable")
    return np.round(centres[order]).astype(int), share[order]


def label_map(rgba, centres):
    labels = np.full(rgba.shape[:2], -1, dtype=np.int32)
    opaque = rgba[..., 3] >= OPAQUE
    rgb = rgba[..., :3][opaque].astype(np.float64)
    labels[opaque] = np.argmin(((rgb[:, None, :] - centres[None, :, :]) ** 2).sum(axis=2), axis=1)
    # Single pixels unlike all four neighbours are antialiasing: give them the commonest neighbour.
    pad = np.pad(labels, 1, constant_values=-1)
    n = np.stack([pad[:-2, 1:-1], pad[2:, 1:-1], pad[1:-1, :-2], pad[1:-1, 2:]])
    lonely = opaque & np.all(n != labels[None], axis=0)
    for r, c in zip(*np.nonzero(lonely)):
        values = [v for v in n[:, r, c] if v >= 0]
        if values:
            labels[r, c] = max(set(values), key=values.count)
    return labels


def boundary_loops(mask):
    """Closed loops along pixel edges around ``mask``, inside on the right (y down)."""
    pad = np.pad(mask, 1, constant_values=False)
    inner = pad[1:-1, 1:-1]
    out = {}

    def add(rows, cols, d):
        for r, c in zip(rows.tolist(), cols.tolist()):
            if d == "E":
                a, b = (c, r), (c + 1, r)
            elif d == "S":
                a, b = (c + 1, r), (c + 1, r + 1)
            elif d == "W":
                a, b = (c + 1, r + 1), (c, r + 1)
            else:
                a, b = (c, r + 1), (c, r)
            out.setdefault(a, []).append(b)

    add(*np.nonzero(inner & ~pad[:-2, 1:-1]), "E")
    add(*np.nonzero(inner & ~pad[1:-1, 2:]), "S")
    add(*np.nonzero(inner & ~pad[2:, 1:-1]), "W")
    add(*np.nonzero(inner & ~pad[1:-1, :-2]), "N")

    loops = []
    while out:
        start = next(iter(out))
        loop = [start]
        prev, cur = None, start
        while True:
            nexts = out[cur]
            if len(nexts) == 1:
                nxt = nexts.pop()
            else:
                # Saddle corner: take the sharpest right turn so diagonal pixels stay apart.
                dx, dy = (cur[0] - prev[0], cur[1] - prev[1]) if prev else (1, 0)
                right = (-dy, dx)
                nxt = max(nexts, key=lambda p: ((p[0] - cur[0]) * right[0] + (p[1] - cur[1]) * right[1],
                                                (p[0] - cur[0]) * dx + (p[1] - cur[1]) * dy))
                nexts.remove(nxt)
            if not nexts:
                del out[cur]
            prev, cur = cur, nxt
            if cur == start:
                break
            loop.append(cur)
        loops.append(loop)
    return loops


def simplify(loop, epsilon):
    """Ramer-Douglas-Peucker on a closed loop."""
    pts = np.array(loop, dtype=np.float64)
    if len(pts) < 4:
        return loop
    far = int(np.argmax(((pts - pts[0]) ** 2).sum(axis=1)))

    def rdp(seg):
        if len(seg) < 3:
            return seg
        a, b = seg[0], seg[-1]
        ab = b - a
        norm = np.hypot(*ab)
        rel = seg - a
        d = (np.abs(ab[0] * rel[:, 1] - ab[1] * rel[:, 0]) / norm) if norm else np.hypot(*rel.T)
        i = int(np.argmax(d))
        if d[i] <= epsilon:
            return np.array([a, b])
        return np.vstack([rdp(seg[:i + 1])[:-1], rdp(seg[i:])])

    first = rdp(pts[:far + 1])
    second = rdp(np.vstack([pts[far:], pts[:1]]))
    return [tuple(p) for p in np.vstack([first[:-1], second[:-1]])]


def area(loop):
    x = np.array([p[0] for p in loop], dtype=np.float64)
    y = np.array([p[1] for p in loop], dtype=np.float64)
    return 0.5 * abs(np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1)))


def trace(rgba, centres, epsilon=0.75, min_area=4.0):
    """[(hex colour, path d)] from the largest colour region to the smallest."""
    labels = label_map(rgba, centres)
    shapes = []
    for j, colour in enumerate(centres):
        loops = [simplify(l, epsilon) for l in boundary_loops(labels == j)]
        loops = [l for l in loops if len(l) >= 3 and area(l) >= min_area]
        if not loops:
            continue
        d = " ".join("M" + " L".join("%g,%g" % p for p in l) + " Z" for l in loops)
        shapes.append(("#%02x%02x%02x" % tuple(colour), d, int((labels == j).sum())))
    shapes.sort(key=lambda s: -s[2])
    return [(c, d) for c, d, _ in shapes]


def write_draft(root, name, shapes, k, tx, ty):
    """Replace layer ``draft_<name>`` with the traced shapes (legacy px, scaled by k onto the canvas)."""
    layer_name = "draft_" + name
    for g in root.findall(q("g")):
        if label(g) == layer_name:
            root.remove(g)
    g = ET.Element(q("g"), {"id": layer_name, "{%s}label" % INK_NS: layer_name,
                            "{%s}groupmode" % INK_NS: "layer", "{%s}insensitive" % SODI_NS: "true",
                            "style": "display:none", "transform": "matrix(%g,0,0,%g,%g,%g)" % (k, k, tx, ty)})
    for i, (colour, d) in enumerate(shapes):
        ET.SubElement(g, q("path"), {"id": "%s_%d" % (layer_name, i), "d": d,
                                      "style": "fill:%s;fill-rule:evenodd;stroke:none" % colour})
    # Drafts sit under the parts layer.
    parts = next((i for i, e in enumerate(root) if label(e) == "parts"), len(root))
    root.insert(parts, g)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family")
    ap.add_argument("--png", nargs="+", help="legacy pictures on the legacy canvas (default: dimensions.json legacy.png)")
    ap.add_argument("--colors", type=int, default=12)
    ap.add_argument("--strip-outline", type=int, default=0, metavar="PX", help="rings of baked black outline to drop")
    ap.add_argument("--epsilon", type=float, default=0.75, help="simplification tolerance in legacy px")
    ap.add_argument("--svg")
    ap.add_argument("--dims")
    args = ap.parse_args()
    paths = family_paths(args.family)
    dims = Dimensions(args.dims or paths["dimensions"])
    svg_path = args.svg or paths["svg"]
    pngs = args.png or [dims.legacy_path(REPO)]
    rgbas = [strip_outline(load_rgba(p), args.strip_outline) for p in pngs]
    centres, share = palette(rgbas, args.colors)
    palette_path = os.path.join(os.path.dirname(os.path.abspath(svg_path)), "palette.json")
    with open(palette_path, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"source": [os.path.relpath(p, REPO).replace("\\", "/") for p in pngs],
                   "colors": [{"hex": "#%02x%02x%02x" % tuple(c), "share": round(float(s), 4)}
                              for c, s in zip(centres, share)]}, f, indent=2)
        f.write("\n")
    tree = ET.parse(svg_path)
    root = tree.getroot()
    k, tx, ty = dims.legacy_placement()
    for path, rgba in zip(pngs, rgbas):
        shapes = trace(rgba, centres, args.epsilon)
        name = os.path.splitext(os.path.basename(path))[0]
        write_draft(root, name, shapes, k, tx, ty)
        print("draft", name, len(shapes), "colour regions")
    tree.write(svg_path, xml_declaration=True, encoding="utf-8")
    print("palette", palette_path, len(centres), "colours")


if __name__ == "__main__":
    main()
