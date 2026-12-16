"""Build the M1A1 Harrington family SVG from the legacy Krita shapes (method K).

The legacy shapes are copied as they are (same element, fill, stroke and layer opacity), moved and
scaled uniformly onto the graph canvas (BUTT_X, BORE_Y, 24.04592 px/cm) and grouped into graph parts
by kra_parts.json. Only the exposed parts the legacy art lacks are added (the bolt behind the
ejection port and the buttplate), plus what a moving part uncovers (the receiver's inner wall behind
the port). Docs/ModularWeapon_LegacyConversion_ShapeIntent.md.

Usage:
    python -I ArtSource/M1A1SMGVector/build_svg.py
then svg_extract.py M1A1SMG and check_art.py M1A1SMG.
"""
import copy
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from dimensions import Dimensions  # noqa: E402
from kra_shapes import load_shapes, path_points  # noqa: E402
from svg_extract import INK_NS, SODI_NS, XLINK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M1A1SMG"
KRA = os.path.join(REPO, "..", ".texture", "HD_Thompsonm1a1.kra")
SPAN_KRA = (129.4, 895.5)   # butt end to barrel band in .kra px (outline excluded)
BORE_KRA_Y = 425.25         # barrel (shape 5) centre line in .kra px

# graph parts, bottom first, with their legacy shape numbers (kra_parts.json names them)
PARTS = [
    ("trigger", [2]),
    ("barrel", [4, 5, 6]),
    ("magazine", [7, 8]),
    ("receiver_inner", []),          # added: the wall behind the ejection port
    ("bolt", []),                    # added: the bolt side face in the port
    ("receiver", [9, 10, 12, 16, 18, 19, 20, 28, 38, 39, 40, 41]),
    ("frame", [3, 11, 13, 14, 15, 23, 24, 25, 26, 27]),
    ("cocking_knob", [21, 22]),
    ("sling_swivels", [29, 30, 31]),
    ("stock", [32, 35]),             # + added buttplate
    ("grip", [33]),
    ("forend", [34, 36, 37]),
]
DROPPED = {0: "baked outline", 1: "baked outline of the trigger guard opening"}
PORT = 17                  # ejection port: becomes the inner wall, cut out of the receiver
PORT_CUT_FROM = [12, 16]   # receiver shapes drawn over the port area
BOLT_KRA = (509.0, 413.6, 603.6, 426.4)   # closed bolt side face, .kra px (x0, y0, x1, y1)
BOLT_FILL, BOLT_GROOVE = "#5c5c5c", "#474747"
GROW = {}   # shape number -> canvas px of same-colour stroke, to close a seam between parts
BUTTPLATE_CM = 0.5
BUTT_REACH_KRA = 13   # rows whose butt edge lies within this of the rearmost point (heel to toe)
BUTTPLATE_FILL = "#3a3a3a"


def affine(dims):
    k = (dims.datum("MUZZLE_X") - dims.datum("BUTT_X")) / (SPAN_KRA[1] - SPAN_KRA[0])
    return np.array([[k, 0, dims.datum("BUTT_X") - SPAN_KRA[0] * k],
                     [0, k, dims.datum("BORE_Y") - BORE_KRA_Y * k], [0, 0, 1]]), k


def matrix_attr(m):
    return "matrix(%.6f %.6f %.6f %.6f %.4f %.4f)" % (m[0, 0], m[1, 0], m[0, 1], m[1, 1], m[0, 2], m[1, 2])


def transform_d(d, m):
    """Path d with every point mapped by m (absolute output; Bezier control points map exactly)."""
    toks = re.findall(r"[MLHVCQZmlhvcqz]|-?\d*\.?\d+(?:[eE][-+]?\d+)?", d)
    out, i, cmd, pos, start = [], 0, None, np.zeros(2), np.zeros(2)

    def num():
        nonlocal i
        i += 1
        return float(toks[i - 1])

    def put(p):
        v = m @ [p[0], p[1], 1]
        return "%.3f,%.3f" % (v[0], v[1])

    while i < len(toks):
        if re.match(r"[A-Za-z]", toks[i]):
            cmd = toks[i]
            i += 1
            if cmd in "Zz":
                out.append("Z")
                pos = start.copy()
                continue
        rel, c = cmd.islower(), cmd.upper()
        base = pos if rel else np.zeros(2)
        if c == "M":
            pos = start = base + [num(), num()]
            out.append("M " + put(pos))
            cmd = "l" if rel else "L"
        elif c == "L":
            pos = base + [num(), num()]
            out.append("L " + put(pos))
        elif c == "H":
            pos = np.array([(pos[0] if rel else 0) + num(), pos[1]])
            out.append("L " + put(pos))
        elif c == "V":
            pos = np.array([pos[0], (pos[1] if rel else 0) + num()])
            out.append("L " + put(pos))
        elif c in "CQ":
            pts = [base + [num(), num()] for _ in range(3 if c == "C" else 2)]
            out.append(c + " " + " ".join(put(p) for p in pts))
            pos = pts[-1]
    return " ".join(out)


def copy_shape(el, m, opacity, n):
    """The legacy element with its whole transform baked into one matrix on a wrapper group."""
    e = copy.deepcopy(el)
    e.attrib.pop("transform", None)
    e.set("id", "kra_%d" % n)
    for k in list(e.attrib):
        if k.startswith("{http://krita.org") or k.startswith("{%s}" % SODI_NS):
            del e.attrib[k]
    g = ET.Element(q("g"), {"id": "kra_%d_place" % n, "transform": matrix_attr(m)})
    if opacity < 0.999:
        g.set("opacity", "%.3f" % opacity)
    e.tag = q(e.tag.split("}")[-1])
    g.append(e)
    return g


def butt_profile(found, a):
    """Canvas polygon of the buttplate: the stock's butt end (union of shapes 32 and 35), BUTTPLATE_CM
    deep, along the rows where the wood reaches its rearmost line."""
    ss = 8
    w, h = 400, 260   # .kra window x 100..150, y 430..610 is enough; drawn at ss
    x0, y0 = 100.0, 430.0
    img = Image.new("L", (w * ss // 8 * 8, h * ss // 8 * 8), 0)
    dr = ImageDraw.Draw(img)
    for n in (32, 35):
        layer, op, el, m = found[n]
        for sub in path_points(el.get("d")):
            pts = [tuple(((p @ m[:2, :2].T + m[:2, 2]) - [x0, y0]) * ss) for p in np.asarray(sub["pts"])]
            dr.polygon(pts, fill=255)
    mask = np.asarray(img) > 0
    rows = np.nonzero(mask.any(1))[0]
    left = np.array([np.argmax(mask[r]) for r in rows])
    keep = left <= left.min() + BUTT_REACH_KRA * ss
    rows, left = rows[keep], left[keep]
    k = a[0, 0]
    depth = BUTTPLATE_CM * 24.04592 / k * ss
    step = max(1, len(rows) // 24)
    rs = list(rows[::step]) + [rows[-1]]
    ls = [left[list(rows).index(r)] for r in rs]
    outer = [(x0 + l / ss, y0 + r / ss) for r, l in zip(rs, ls)]
    inner = [(x0 + (l + depth) / ss, y0 + r / ss) for r, l in reversed(list(zip(rs, ls)))]
    return [tuple((a @ [x, y, 1])[:2]) for x, y in outer + inner]


def main():
    paths = family_paths(FAMILY)
    dims = Dimensions(paths["dimensions"])
    a, k = affine(dims)
    _, found, _ = load_shapes(KRA)
    assigned = {n for _, ns in PARTS for n in ns} | set(DROPPED) | {PORT}
    missing = set(range(len(found))) - assigned
    if missing:
        raise SystemExit("shapes not assigned to a part: %s" % sorted(missing))

    for prefix, uri in (("", "http://www.w3.org/2000/svg"), ("inkscape", INK_NS), ("sodipodi", SODI_NS),
                        ("xlink", XLINK_NS)):
        ET.register_namespace(prefix, uri)
    tree = ET.parse(paths["svg"])
    root = tree.getroot()
    layer = next(g for g in root.findall(q("g")) if label(g) == "parts")
    for child in list(layer):
        layer.remove(child)

    port_layer, port_op, port_el, port_m = found[PORT]
    defs = root.find(q("defs"))
    if defs is None:
        defs = ET.Element(q("defs"))
        root.insert(0, defs)
    for old in [e for e in defs if e.get("id") == "port_cut"]:
        defs.remove(old)
    w, h = dims.canvas
    mask = ET.SubElement(defs, q("mask"), {"id": "port_cut", "maskUnits": "userSpaceOnUse",
                                           "x": "0", "y": "0", "width": str(w), "height": str(h)})
    ET.SubElement(mask, q("rect"), {"x": "0", "y": "0", "width": str(w), "height": str(h), "fill": "#ffffff"})
    ET.SubElement(mask, q("path"), {"d": transform_d(port_el.get("d"), a @ port_m), "fill": "#000000"})
    for part, shapes in PARTS:
        gid = "g_%s_%s" % (FAMILY.lower(), part)
        g = ET.SubElement(layer, q("g"), {"id": gid, "{%s}label" % INK_NS: gid})
        for n in shapes:
            _, op, el, m = found[n]
            sub = copy_shape(el, a @ m, op, n)
            if n in GROW:
                scale = float(np.sqrt(abs(np.linalg.det((a @ m)[:2, :2]))))
                sub[0].set("stroke", sub[0].get("fill"))
                sub[0].set("stroke-width", "%.4f" % (GROW[n] / scale))
                sub[0].set("stroke-linejoin", "round")
            if n in PORT_CUT_FROM:
                # the port is open: the receiver shapes over it are masked by its outline
                wrap = ET.SubElement(g, q("g"), {"id": "kra_%d_port_cut" % n, "mask": "url(#port_cut)"})
                wrap.append(sub)
            else:
                g.append(sub)
        if part == "receiver_inner":
            g.append(copy_shape(port_el, a @ port_m, port_op, PORT))
        if part == "bolt":
            x0, y0, x1, y1 = BOLT_KRA
            p0, p1 = a @ [x0, y0, 1], a @ [x1, y1, 1]
            ET.SubElement(g, q("rect"), {"id": "bolt_side", "x": "%.2f" % p0[0], "y": "%.2f" % p0[1],
                                         "width": "%.2f" % (p1[0] - p0[0]), "height": "%.2f" % (p1[1] - p0[1]),
                                         "fill": BOLT_FILL})
            gy = (p0[1] + p1[1]) / 2
            ET.SubElement(g, q("rect"), {"id": "bolt_groove", "x": "%.2f" % p0[0], "y": "%.2f" % (gy - 1.5),
                                         "width": "%.2f" % (p1[0] - p0[0] - 8), "height": "3",
                                         "fill": BOLT_GROOVE})
        if part == "stock":
            pts = butt_profile(found, a)
            ET.SubElement(g, q("path"), {"id": "buttplate", "fill": BUTTPLATE_FILL,
                                         "d": "M " + " L ".join("%.2f,%.2f" % p for p in pts) + " Z"})
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")

    raw = dims.raw
    raw["assemblies"] = {"default": ["g_%s_%s" % (FAMILY.lower(), p) for p, _ in PARTS],
                         "note": "drawing order, bottom first; the legacy layer order (build_svg.py)"}
    added = {"receiver_inner": "added: the receiver wall behind the ejection port (legacy shape 17)",
             "bolt": "added: the bolt side face seen in the ejection port, moves with the cocking knob",
             "stock": "legacy shapes plus an added steel buttplate"}
    raw["parts"] = {"g_%s_%s" % (FAMILY.lower(), p): {
        "method": "C" if p in ("receiver_inner", "bolt") else "K",
        "notes": added.get(p, "legacy shapes %s" % ns)} for p, ns in PARTS}
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("scale k=%.4f, %d parts" % (k, len(PARTS)))


if __name__ == "__main__":
    main()
