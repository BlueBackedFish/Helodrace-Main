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
from svg_body import body_gaps, body_parts, merge_body  # noqa: E402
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
    ("receiver_inner", []),          # the legacy port (17) and slot (20) fills, seen through the holes
    ("bolt", []),                    # added: the bolt seen in the port and the cocking slot
    ("receiver", [9, 10, 12, 16, 18, 19, 28, 38, 39, 40, 41]),   # + added port bevel
    ("frame", [3, 11, 13, 14, 15, 23, 24, 25, 26, 27]),
    ("cocking_knob", [21, 22]),
    ("sling_base_rear", [29]),
    ("sling_base_front", [30]),
    ("sling_loop_rear", []),          # added: swinging loops (SlingSwivel motion), simple shapes as on the M14
    ("sling_loop_front", []),
    ("stock", [32, 35]),             # + added buttplate
    ("grip", [33]),
    ("forend", [34, 36, 37]),
]
# Animation-only gun (not moddable): the parts that never move are one body texture (svg_body.py),
# placed where the receiver was; trigger, bolt, cocking knob, magazine and loops keep their own.
BODY = ["barrel", "receiver", "frame", "sling_base_rear", "sling_base_front", "stock", "grip", "forend"]
DROPPED = {0: "baked outline", 1: "baked outline of the trigger guard opening",
           31: "front swivel loop seen edge-on as a post; replaced by the swinging loop"}
PORT, SLOT = 17, 20        # ejection port and cocking slot: holes in the receiver, their fills the inside
CUT_FROM = [12, 16]        # receiver shapes drawn over the port and the slot
# Measured on a right-side photo of an M1A1 (IMFDB Tommy_m1.jpg, 21.2 px/cm): the port is dark inside
# for its upper part and shows the bolt's flat side only below 0.8 cm from the receiver top; its rear
# end is a lit bevel; the cocking slot shows the bolt. The legacy port and slot already match the
# photo in place and size (within 0.3 cm), so only what is seen through them is drawn.
RECEIVER_TOP_KRA = 413.2
BOLT_X_KRA = (518.0, 604.0)     # closed bolt, rear (behind the knob) to the chamber (past the port front)
BOLT_TOP_KRA = 416.0            # just below the receiver top line, which tilts down to the front
BOLT_SIDE_TOP_CM = 0.8          # flat side face starts this far below the receiver top
BOLT_BOTTOM_KRA = 437.5         # below the slot
BOLT_TOP_FILL, BOLT_SIDE_FILL = "#262626", "#646464"
BEVEL_KRA = 3.5                 # width of the lit bevel along the port's rear curve
BEVEL_FILL = "#626262"
# knob centre to the centre of the slot's rounded rear end
BOLT_TRAVEL_KRA = 527.4 - (436.5 + 3.6)
# Sling swivel loops: hinged on a pin in the legacy base and hanging straight down (the game swings
# them as pendulums). Drawn as the M14's: a rounded bar seen edge-on with the pin at its top.
# Pin centres in .kra px; loop size in canvas px (the M14's 13 x 49).
LOOPS = {"rear": (207.5, 580.5), "front": (812.3, 467.0)}
LOOP_W, LOOP_H, LOOP_PIN_R = 13.0, 49.0, 3.0
LOOP_FILL, LOOP_PIN_FILL = "#5e5e5e", "#262626"
KRA_PER_CM = (SPAN_KRA[1] - SPAN_KRA[0]) / 81.3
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
    assigned = {n for _, ns in PARTS for n in ns} | set(DROPPED) | {PORT, SLOT}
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
    for old in [e for e in defs if e.get("id") == "receiver_body"]:
        defs.remove(old)
    clip = ET.SubElement(defs, q("clipPath"), {"id": "receiver_body", "clipPathUnits": "userSpaceOnUse"})
    for n in CUT_FROM:   # the inside never shows past the receiver's own outline
        ET.SubElement(clip, q("path"), {"d": transform_d(found[n][2].get("d"), a @ found[n][3])})
    for n in (PORT, SLOT):
        ET.SubElement(mask, q("path"), {"d": transform_d(found[n][2].get("d"), a @ found[n][3]), "fill": "#000000"})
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
            if n in CUT_FROM:
                # the port is open: the receiver shapes over it are masked by its outline
                wrap = ET.SubElement(g, q("g"), {"id": "kra_%d_port_cut" % n, "mask": "url(#port_cut)"})
                wrap.append(sub)
            else:
                g.append(sub)
        if part == "receiver_inner":
            g = ET.SubElement(g, q("g"), {"id": "receiver_inner_clip", "clip-path": "url(#receiver_body)"})
            for n in (PORT, SLOT):
                sub = copy_shape(found[n][2], a @ found[n][3], found[n][1], n)
                # reach under the hole's anti-aliased edge (same-colour stroke)
                sub[0].set("stroke", sub[0].get("fill"))
                sub[0].set("stroke-width", "%.4f" % (3.0 / k))
                g.append(sub)
        if part == "bolt":
            side_top = RECEIVER_TOP_KRA + BOLT_SIDE_TOP_CM * KRA_PER_CM
            for bid, y0, y1, fill in (("bolt_top", BOLT_TOP_KRA, side_top, BOLT_TOP_FILL),
                                      ("bolt_side", side_top, BOLT_BOTTOM_KRA, BOLT_SIDE_FILL)):
                p0, p1 = a @ [BOLT_X_KRA[0], y0, 1], a @ [BOLT_X_KRA[1], y1, 1]
                ET.SubElement(g, q("rect"), {"id": bid, "x": "%.2f" % p0[0], "y": "%.2f" % p0[1],
                                             "width": "%.2f" % (p1[0] - p0[0]),
                                             "height": "%.2f" % (p1[1] - p0[1]), "fill": fill})
        if part == "receiver":
            # lit bevel at the port's rear end: the rear curve and the same curve moved forward
            pts = [np.asarray(sub["pts"]) for sub in path_points(port_el.get("d"))][0]
            pts = pts @ port_m[:2, :2].T + port_m[:2, 2]
            rear = pts[pts[:, 0] < pts[:, 0].min() + 7]
            rear = rear[np.argsort(rear[:, 1])]
            poly = list(rear) + [p + [BEVEL_KRA, 0] for p in rear[::-1]]
            ET.SubElement(g, q("path"), {"id": "port_bevel", "fill": BEVEL_FILL, "d": "M " + " L ".join(
                "%.2f,%.2f" % tuple((a @ [x, y, 1])[:2]) for x, y in poly) + " Z"})
        if part == "stock":
            pts = butt_profile(found, a)
            ET.SubElement(g, q("path"), {"id": "buttplate", "fill": BUTTPLATE_FILL,
                                         "d": "M " + " L ".join("%.2f,%.2f" % p for p in pts) + " Z"})
        if part.startswith("sling_loop_"):
            px, py = (a @ [*LOOPS[part.rsplit("_", 1)[1]], 1])[:2]
            top = py - LOOP_W / 2
            ET.SubElement(g, q("rect"), {"id": part + "_bar", "x": "%.2f" % (px - LOOP_W / 2), "y": "%.2f" % top,
                                         "width": "%.2f" % LOOP_W, "height": "%.2f" % LOOP_H,
                                         "rx": "%.2f" % (LOOP_W / 2), "fill": LOOP_FILL})
            ET.SubElement(g, q("circle"), {"id": part + "_pin", "cx": "%.2f" % px, "cy": "%.2f" % py,
                                           "r": "%.2f" % LOOP_PIN_R, "fill": LOOP_PIN_FILL})
    order = merge_body(layer, FAMILY, BODY, "receiver", q, INK_NS)
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")

    raw = dims.raw
    raw["assemblies"] = {"default": order,
                         "note": "drawing order, bottom first; the legacy layer order with the still parts merged into the body (build_svg.py)"}
    raw["allowGaps"] = body_gaps(raw.get("allowGaps", []), FAMILY, BODY)
    travel = BOLT_TRAVEL_KRA * k
    raw["dims"]["bolt_travel"] = {"cm": round(BOLT_TRAVEL_KRA / KRA_PER_CM, 2),
                                  "source": "legacy cocking slot (shape 20): knob centre to the centre of the slot's rear end"}
    def pin(name):
        return [round(v, 1) for v in (a @ [*LOOPS[name], 1])[:2]]
    raw["poses"] = [
        {"name": "bolt_back", "move": {"g_m1a1smg_bolt": [round(-travel, 1), 0],
                                       "g_m1a1smg_cocking_knob": [round(-travel, 1), 0]},
         "rotate": {"g_m1a1smg_trigger": [-12, 1062, 340]}},
        {"name": "magazine_out", "move": {"g_m1a1smg_magazine": [0, 560]}},
        # the swivel loops swung 45 degrees on their pins, as the game's pendulum does
        {"name": "loops_swung", "rotate": {"g_m1a1smg_sling_loop_rear": [45, *pin("rear")],
                                           "g_m1a1smg_sling_loop_front": [-45, *pin("front")]}},
    ]
    added = {"receiver_inner": "the legacy ejection port (17) and cocking slot (20) fills, seen through their holes",
             "bolt": "added: the bolt seen in the port (dark top, flat side below 0.8 cm) and the slot; moves with the cocking knob",
             "receiver": "legacy shapes, port and slot cut out (mask), plus a lit bevel at the port's rear end",
             "sling_loop_rear": "added: swinging rear sling loop, pin at the top centre (pivot)",
             "sling_loop_front": "added: swinging front sling loop, pin at the top centre (pivot); replaces the legacy edge-on loop 31",
             "stock": "legacy shapes plus an added steel buttplate"}
    raw["parts"] = {"g_%s_%s" % (FAMILY.lower(), p): {
        "method": "C" if p == "bolt" or p.startswith("sling_loop_") else "K",
        "notes": added.get(p, "legacy shapes %s" % ns)} for p, ns in PARTS}
    raw["parts"] = body_parts(raw["parts"], FAMILY, BODY, order)
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("scale k=%.4f, %d parts" % (k, len(PARTS)))


if __name__ == "__main__":
    main()
