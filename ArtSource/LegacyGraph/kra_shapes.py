"""Inventory of the vector shapes in a legacy Krita file, numbered for part identification.

The legacy gun art was drawn as Krita vector (shape) layers: every part is a primitive the artist
placed on purpose (a rectangle-like body, an ellipse for a screw head, a stroked line for a groove).
This tool reads those shapes back instead of tracing the raster, so the conversion keeps the
artist's shapes (Docs/ModularWeapon_LegacyConversion_ShapeIntent.md, rules §8 method K).

For every visible shape it writes: layer, element kind, fill/stroke, bounding box in canvas px and
the form hints below, then a numbered review sheet. Which gun part each number is (and which exposed
parts are missing) is decided from the sheet and kept per gun in ArtSource/<Family>Vector/kra_parts.json.

Form hints (reported, never applied here):
  outline     stroke-only shape much wider than the details, black: the baked outline (dropped,
              the graph draws outlines)
  axis_rect   closed straight-edged shape with 4 corners whose edges are within AXIS_DEG of the axes:
              meant as an axis-aligned rectangle (snap the corners)
  tilt        straight edges 0.15..AXIS_DEG off horizontal/vertical: meant to be axis-parallel
              (perspective or hand placement); listed with the angle
  ellipse_end ellipse or circle squashed to rx/ry < END_RATIO: a cylinder end drawn in perspective;
              an orthographic side view shows it as a straight line (rules §4)
  circle      ellipse with rx ~ ry: a round part (screw, pin, sight hole), keep as <circle>
  line        open stroked path: a groove or panel line detail

Usage:
    python -I ArtSource/LegacyGraph/kra_shapes.py <file.kra> --out <dir>
"""
import argparse
import json
import math
import os
import re
import zipfile
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageDraw

SVG = "{http://www.w3.org/2000/svg}"
AXIS_DEG = 4.0      # straight edges this close to an axis are taken as meant axis-parallel
TILT_MIN_DEG = 0.15
END_RATIO = 0.6     # ellipse rx/ry (or ry/rx) below this: a perspective cylinder end
CIRCLE_RATIO = 0.92
OUTLINE_STROKE = 3.0  # px, a stroke this wide in black is the baked outline


def mat(t):
    """3x3 matrix of an SVG transform attribute (matrix/translate/scale/rotate, chained)."""
    m = np.eye(3)
    for name, args in re.findall(r"(\w+)\s*\(([^)]*)\)", t or ""):
        a = [float(v) for v in re.split(r"[ ,]+", args.strip()) if v]
        if name == "matrix":
            n = np.array([[a[0], a[2], a[4]], [a[1], a[3], a[5]], [0, 0, 1]])
        elif name == "translate":
            n = np.array([[1, 0, a[0]], [0, 1, a[1] if len(a) > 1 else 0], [0, 0, 1]])
        elif name == "scale":
            sx = a[0]
            sy = a[1] if len(a) > 1 else sx
            n = np.diag([sx, sy, 1.0])
        elif name == "rotate":
            r = math.radians(a[0])
            n = np.array([[math.cos(r), -math.sin(r), 0], [math.sin(r), math.cos(r), 0], [0, 0, 1]])
            if len(a) == 3:
                n = mat("translate(%g,%g)" % (a[1], a[2])) @ n @ mat("translate(%g,%g)" % (-a[1], -a[2]))
        else:
            continue
        m = m @ n
    return m


def path_points(d):
    """Subpaths of an SVG path d as lists of (points, is_curve_segment) per vertex, plus closed flags.
    Curves are sampled; corners keep their exact positions."""
    toks = re.findall(r"[MLHVCSQTAZmlhvcsqtaz]|-?\d*\.?\d+(?:[eE][-+]?\d+)?", d)
    subs, cur, pos, start, cmd, i = [], None, np.zeros(2), np.zeros(2), None, 0

    def num():
        nonlocal i
        v = float(toks[i])
        i += 1
        return v

    while i < len(toks):
        if re.match(r"[A-Za-z]", toks[i]):
            cmd = toks[i]
            i += 1
            if cmd in "Zz":
                if cur:
                    cur["closed"] = True
                    subs.append(cur)
                cur, pos = None, start.copy()
                continue
        rel = cmd.islower()
        c = cmd.upper()
        base = pos if rel else np.zeros(2)
        if c == "M":
            p = base + [num(), num()]
            if cur:
                subs.append(cur)
            cur = {"pts": [p], "curve": [False], "closed": False}
            start = pos = p
            cmd = "l" if rel else "L"
        elif c == "L":
            pos = base + [num(), num()]
            cur["pts"].append(pos)
            cur["curve"].append(False)
        elif c == "H":
            pos = np.array([(pos[0] if rel else 0) + num(), pos[1]])
            cur["pts"].append(pos)
            cur["curve"].append(False)
        elif c == "V":
            pos = np.array([pos[0], (pos[1] if rel else 0) + num()])
            cur["pts"].append(pos)
            cur["curve"].append(False)
        elif c in "CQ":
            n = 3 if c == "C" else 2
            ctrl = [base + [num(), num()] for _ in range(n)]
            p0 = pos
            for t in np.linspace(0, 1, 9)[1:]:
                if c == "C":
                    q = ((1 - t) ** 3 * p0 + 3 * (1 - t) ** 2 * t * ctrl[0] + 3 * (1 - t) * t * t * ctrl[1]
                         + t ** 3 * ctrl[2])
                else:
                    q = (1 - t) ** 2 * p0 + 2 * (1 - t) * t * ctrl[0] + t * t * ctrl[1]
                cur["pts"].append(q)
                cur["curve"].append(True)
            pos = ctrl[-1]
        elif c == "A":
            rx, ry, rot, la, sw = num(), num(), num(), num(), num()
            pos = base + [num(), num()]
            cur["pts"].append(pos)
            cur["curve"].append(True)
        else:  # S/T: rare in Krita output; take the end point
            n = 2 if c == "S" else 1
            vals = [base + [num(), num()] for _ in range(n)]
            pos = vals[-1]
            cur["pts"].append(pos)
            cur["curve"].append(True)
    if cur:
        subs.append(cur)
    return subs


def walk(el, m, out, layer):
    m = m @ mat(el.get("transform"))
    tag = el.tag.replace(SVG, "")
    if tag in ("g", "svg"):
        for ch in el:
            walk(ch, m, out, layer)
        return
    if tag not in ("path", "rect", "ellipse", "circle", "line", "polyline", "polygon"):
        return
    out.append((layer, el, m))


def apply(m, pts):
    p = np.c_[np.asarray(pts, float), np.ones(len(pts))] @ m.T
    return p[:, :2]


def analyse(layer, el, m):
    tag = el.tag.replace(SVG, "")
    fill = el.get("fill", "#000000")
    stroke = el.get("stroke", "none")
    sw = float(el.get("stroke-width", 0) or 0) * math.sqrt(abs(np.linalg.det(m[:2, :2])))
    info = {"layer": layer, "id": el.get("id"), "element": tag, "fill": fill, "stroke": stroke,
            "stroke_px": round(sw, 2), "form": []}
    if tag in ("ellipse", "circle"):
        cx, cy = float(el.get("cx", 0)), float(el.get("cy", 0))
        rx = float(el.get("rx", el.get("r", 0)))
        ry = float(el.get("ry", el.get("r", 0)))
        a = np.linspace(0, 2 * math.pi, 48)
        pts = apply(m, np.c_[cx + rx * np.cos(a), cy + ry * np.sin(a)])
        sx = np.hypot(*m[:2, 0])
        sy = np.hypot(*m[:2, 1])
        r1, r2 = rx * sx, ry * sy
        ratio = min(r1, r2) / max(r1, r2) if max(r1, r2) else 1
        info["radii_px"] = [round(r1, 2), round(r2, 2)]
        info["form"].append("circle" if ratio >= CIRCLE_RATIO else
                              "ellipse_end" if ratio < END_RATIO else "ellipse")
        subs = [{"pts": list(pts), "curve": [True] * len(pts), "closed": True}]
    elif tag == "rect":
        x, y, w, h = (float(el.get(k, 0)) for k in ("x", "y", "width", "height"))
        subs = [{"pts": list(apply(m, [[x, y], [x + w, y], [x + w, y + h], [x, y + h]])),
                 "curve": [False] * 4, "closed": True}]
    elif tag == "line":
        subs = [{"pts": list(apply(m, [[float(el.get("x1", 0)), float(el.get("y1", 0))],
                                       [float(el.get("x2", 0)), float(el.get("y2", 0))]])),
                 "curve": [False, False], "closed": False}]
    elif tag in ("polyline", "polygon"):
        v = [float(t) for t in re.split(r"[ ,]+", el.get("points", "").strip()) if t]
        p = apply(m, np.reshape(v, (-1, 2)))
        subs = [{"pts": list(p), "curve": [False] * len(p), "closed": tag == "polygon"}]
    else:
        subs = path_points(el.get("d", ""))
        for s in subs:
            s["pts"] = list(apply(m, s["pts"]))
    allp = np.array([p for s in subs for p in s["pts"]]) if subs else np.zeros((1, 2))
    info["bbox"] = [round(float(v), 1) for v in (*allp.min(0), *allp.max(0))]
    info["subpaths"] = len(subs)
    info["nodes"] = int(sum(len(s["pts"]) for s in subs))
    closed = any(s["closed"] for s in subs)
    if stroke not in ("none", None) and fill == "none" and not closed:
        info["form"].append("line")
    if stroke not in ("none", None) and stroke.lower() in ("#000000", "#000") and sw >= OUTLINE_STROKE:
        info["form"].append("outline")
    tilts, straight = [], 0
    for s in subs:
        p, cv = s["pts"], s["curve"]
        n = len(p)
        segs = range(n) if s["closed"] else range(n - 1)
        for k in segs:
            if cv[(k + 1) % n]:
                continue
            a, b = p[k], p[(k + 1) % n]
            dx, dy = b[0] - a[0], b[1] - a[1]
            ln = math.hypot(dx, dy)
            if ln < 3:
                continue
            straight += 1
            ang = math.degrees(math.atan2(dy, dx)) % 180
            off = min(ang, abs(ang - 90), 180 - ang)
            if TILT_MIN_DEG < off < AXIS_DEG:
                tilts.append({"from": [round(a[0], 1), round(a[1], 1)], "to": [round(b[0], 1), round(b[1], 1)],
                              "deg_off_axis": round(off, 2), "len_px": round(ln, 1)})
    if tilts:
        info["form"].append("tilt")
        info["tilts"] = tilts
    if (len(subs) == 1 and subs[0]["closed"] and not any(subs[0]["curve"][1:]) and
            len(subs[0]["pts"]) in (4, 5) and straight >= 4):
        if all(t["deg_off_axis"] < AXIS_DEG for t in tilts):
            info["form"].append("axis_rect")
    return info, subs


def load_shapes(path):
    """(canvas size, [(layer name, layer opacity 0..1, element, matrix to kra px)]) in shape-number
    order (bottom layer first, document order inside a layer)."""
    z = zipfile.ZipFile(path)
    mx = z.read("maindoc.xml").decode("utf-8", "replace")
    W = int(re.search(r'<IMAGE [^>]*width="(\d+)"', mx).group(1))
    H = int(re.search(r'<IMAGE [^>]*height="(\d+)"', mx).group(1))
    res = float(re.search(r'<IMAGE [^>]*x-res="([\d.]+)"', mx).group(1))
    root = next(n.split("/")[0] for n in z.namelist() if "/layers/" in n)
    items = []
    for t in re.findall(r"<layer [^>]*>", mx):
        g = lambda k, t=t: (re.search(" " + k + r'="([^"]*)"', t) or [None, ""])[1]
        if g("nodetype") == "shapelayer" and g("visible") == "1":
            items.append((g("name"), g("filename"), int(g("opacity") or 255) / 255.0))
    out = []
    k = res / 72.0  # Krita stores shape layers in pt
    for name, fn, opacity in reversed(items):  # maindoc lists the top layer first
        data = z.read("%s/layers/%s.shapelayer/content.svg" % (root, fn))
        if b"<svg" not in data:
            continue  # an emptied shape layer is saved as a bare closing tag
        svg = ET.fromstring(data)
        found = []
        walk(svg, np.diag([k, k, 1.0]), found, name)
        out += [(layer, opacity, el, m) for layer, el, m in found]
    return (W, H), out, len(items)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("kra")
    ap.add_argument("--out", required=True)
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    (W, H), found, n_layers = load_shapes(args.kra)
    items = range(n_layers)
    shapes = [analyse(layer, el, m) for layer, _, el, m in found]
    report = []
    sheet = Image.new("RGB", (W, H), (155, 162, 150))
    dr = ImageDraw.Draw(sheet)
    for i, (info, subs) in enumerate(shapes):
        info["n"] = i
        report.append(info)
        col = {"outline": (0, 0, 0), "tilt": (230, 60, 60), "ellipse_end": (240, 160, 0),
               "axis_rect": (40, 120, 220), "circle": (40, 180, 90), "line": (120, 120, 120)}
        c = next((col[t] for t in ("outline", "ellipse_end", "tilt", "axis_rect", "circle", "line")
                  if t in info["form"]), (90, 90, 90))
        for s in subs:
            p = [tuple(q) for q in s["pts"]]
            if len(p) > 1:
                dr.line(p + ([p[0]] if s["closed"] else []), fill=c, width=1)
        x0, y0 = info["bbox"][:2]
        dr.text((x0, y0 - 9), str(i), fill=c)
    sheet.save(os.path.join(args.out, "shapes_sheet.png"))
    with open(os.path.join(args.out, "shapes.json"), "w", encoding="utf-8") as f:
        json.dump({"kra": os.path.basename(args.kra), "canvas_px": [W, H], "shapes": report}, f,
                  indent=1, ensure_ascii=False)
    counts = {}
    for r in report:
        for t in r["form"] or ["plain"]:
            counts[t] = counts.get(t, 0) + 1
    print("%d shapes in %d layers; forms %s" % (len(report), len(items), counts))


if __name__ == "__main__":
    main()
