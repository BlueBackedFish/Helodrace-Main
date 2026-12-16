"""Build the M3A1 Grease Gun family SVG from the legacy Krita shapes (method K).

The legacy shapes are copied as they are (same element, fill, stroke and layer opacity), moved and
scaled uniformly onto the graph canvas (BUTT_X, BORE_Y, 24.04592 px/cm) and grouped into graph parts
by kra_parts.json. Only the hidden bolt extension behind the ejection port (so open-bolt travel
closes and opens cleanly), the receiver's inner wall behind the port, and a swinging front sling
loop (replacing the legacy fixed tab) are added.

Usage:
    python -I ArtSource/M3A1SMGVector/build_svg.py
then svg_extract.py M3A1SMG and check_art.py M3A1SMG.
"""
import copy
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from dimensions import Dimensions  # noqa: E402
from kra_shapes import load_shapes  # noqa: E402
from svg_body import body_gaps, body_parts, merge_body  # noqa: E402
from svg_extract import INK_NS, SODI_NS, XLINK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M3A1SMG"
KRA = os.path.join(REPO, "..", ".texture", "HD_m3a1.kra")
SPAN_KRA = (31.7, 741.3)    # wire buttstock left edge to muzzle in .kra px (outline excluded)
BORE_KRA_Y = 288.55         # barrel (shape 11) centre line in .kra px

# Graph parts, bottom first, with their legacy shape numbers (kra_parts.json names them).
PARTS = [
    ("trigger", [5]),
    ("barrel", [11, 12]),
    ("magazine", [3, 4]),
    ("receiver_inner", []),          # the legacy ejection port (34) fill, seen through the cut hole
    ("bolt", []),                    # closed-bolt base + finger cocking recess (36 shifted forward by travel)
    ("receiver", [7, 8, 9, 10, 13, 14, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 39, 40, 41, 42]),
    ("trigger_guard", [6]),
    ("sling_base_front", []),        # small mounting boss under front collar
    ("sling_loop_front", []),        # swinging front sling loop (SlingSwivel), replaces legacy tab 15
    ("stock", [37, 38]),
]
# Animation-only gun (not moddable): the parts that never move are one body texture (svg_body.py),
# placed where the receiver was; trigger, bolt, magazine and the loop keep their own.
BODY = ["barrel", "receiver", "trigger_guard", "sling_base_front", "stock"]
DROPPED = {
    0: "baked outline",
    1: "baked outline of the trigger guard opening",
    2: "baked outline of the wire buttstock buttplate",
    15: "legacy fixed front sling tab; replaced by swinging sling_loop_front",
}
PORT = 34
CUT_FROM = [20]

# Bolt geometry in .kra px: in the legacy art the bolt is shown open (rear half 428.2..474.9, recess 428.5..449.0).
# For the closed rest pose (carrierTravel = 0) we draw the bolt covering the full port (428.0..539.0) with the
# finger recess shifted forward by BOLT_TRAVEL_KRA (64.0 px), so at carrierTravel = 1 it matches the legacy open pose.
BOLT_TRAVEL_KRA = 64.0
BOLT_X_KRA = (428.0, 539.0)
BOLT_Y_KRA = (268.8, 285.8)
BOLT_FILL = "#828282"

# Swinging front sling loop under the receiver front collar.
LOOPS = {"front": (569.0, 315.0)}
LOOP_W, LOOP_H, LOOP_PIN_R = 13.0, 49.0, 3.0
LOOP_FILL, LOOP_PIN_FILL = "#5e5e5e", "#262626"
BASE_FILL = "#6a6a6a"
KRA_PER_CM = (SPAN_KRA[1] - SPAN_KRA[0]) / 75.7
GROW = {}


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


def main():
    paths = family_paths(FAMILY)
    dims = Dimensions(paths["dimensions"])
    a, k = affine(dims)
    _, found, _ = load_shapes(KRA)
    assigned = {n for _, ns in PARTS for n in ns} | set(DROPPED) | {PORT, 35, 36}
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

    defs = root.find(q("defs"))
    if defs is None:
        defs = ET.Element(q("defs"))
        root.insert(0, defs)
    for old in [e for e in defs if e.get("id") in ("port_cut", "receiver_body")]:
        defs.remove(old)
    w, h = dims.canvas
    mask = ET.SubElement(defs, q("mask"), {"id": "port_cut", "maskUnits": "userSpaceOnUse",
                                           "x": "0", "y": "0", "width": str(w), "height": str(h)})
    ET.SubElement(mask, q("rect"), {"x": "0", "y": "0", "width": str(w), "height": str(h), "fill": "#ffffff"})
    ET.SubElement(mask, q("path"), {"d": transform_d(found[PORT][2].get("d"), a @ found[PORT][3]), "fill": "#000000"})

    clip = ET.SubElement(defs, q("clipPath"), {"id": "receiver_body", "clipPathUnits": "userSpaceOnUse"})
    for n in CUT_FROM:
        ET.SubElement(clip, q("path"), {"d": transform_d(found[n][2].get("d"), a @ found[n][3])})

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
                wrap = ET.SubElement(g, q("g"), {"id": "kra_%d_port_cut" % n, "mask": "url(#port_cut)"})
                wrap.append(sub)
            else:
                g.append(sub)
        if part == "receiver_inner":
            g = ET.SubElement(g, q("g"), {"id": "receiver_inner_clip", "clip-path": "url(#receiver_body)"})
            sub = copy_shape(found[PORT][2], a @ found[PORT][3], found[PORT][1], PORT)
            sub[0].set("stroke", sub[0].get("fill"))
            sub[0].set("stroke-width", "%.4f" % (3.0 / k))
            g.append(sub)
        if part == "bolt":
            p0, p1 = a @ [BOLT_X_KRA[0], BOLT_Y_KRA[0], 1], a @ [BOLT_X_KRA[1], BOLT_Y_KRA[1], 1]
            ET.SubElement(g, q("rect"), {
                "id": "bolt_body", "x": "%.2f" % p0[0], "y": "%.2f" % p0[1],
                "width": "%.2f" % (p1[0] - p0[0]), "height": "%.2f" % (p1[1] - p0[1]),
                "fill": BOLT_FILL,
            })
            # Shift legacy finger cocking recess (36) forward by BOLT_TRAVEL_KRA so closed=0, open=1 matches legacy.
            shift_fwd = np.array([[1, 0, BOLT_TRAVEL_KRA], [0, 1, 0], [0, 0, 1]])
            _, op36, el36, m36 = found[36]
            g.append(copy_shape(el36, a @ shift_fwd @ m36, op36, 36))
        if part == "sling_base_front":
            px, py = (a @ [*LOOPS["front"], 1])[:2]
            ET.SubElement(g, q("rect"), {
                "id": "sling_base_front_boss",
                "x": "%.2f" % (px - 10.0), "y": "%.2f" % (py - 12.0),
                "width": "20.00", "height": "22.00", "rx": "4.00", "fill": BASE_FILL,
            })
        if part == "sling_loop_front":
            px, py = (a @ [*LOOPS["front"], 1])[:2]
            top = py - LOOP_W / 2
            ET.SubElement(g, q("rect"), {
                "id": part + "_bar", "x": "%.2f" % (px - LOOP_W / 2), "y": "%.2f" % top,
                "width": "%.2f" % LOOP_W, "height": "%.2f" % LOOP_H,
                "rx": "%.2f" % (LOOP_W / 2), "fill": LOOP_FILL,
            })
            ET.SubElement(g, q("circle"), {
                "id": part + "_pin", "cx": "%.2f" % px, "cy": "%.2f" % py,
                "r": "%.2f" % LOOP_PIN_R, "fill": LOOP_PIN_FILL,
            })

    order = merge_body(layer, FAMILY, BODY, "receiver", q, INK_NS)
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")

    raw = dims.raw
    raw["assemblies"] = {
        "default": order,
        "note": "drawing order, bottom first; the legacy layer order with the still parts merged into the body (build_svg.py)",
    }
    if raw.get("allowGaps"):
        raw["allowGaps"] = body_gaps(raw["allowGaps"], FAMILY, BODY)
    travel = BOLT_TRAVEL_KRA * k
    raw["dims"]["bolt_travel"] = {
        "cm": round(BOLT_TRAVEL_KRA / KRA_PER_CM, 2),
        "source": "closed bolt front (539.0) to legacy open bolt front (475.0) in .kra px",
    }

    def pin(name):
        return [round(v, 1) for v in (a @ [*LOOPS[name], 1])[:2]]

    raw["poses"] = [
        {"name": "bolt_open", "move": {"g_m3a1smg_bolt": [round(-travel, 1), 0]},
         "rotate": {"g_m3a1smg_trigger": [-12, 895, 372]}},
        {"name": "magazine_out", "move": {"g_m3a1smg_magazine": [0, 560]}},
        {"name": "loop_swung", "rotate": {"g_m3a1smg_sling_loop_front": [-45, *pin("front")]}},
    ]
    added = {
        "receiver_inner": "the legacy ejection port (34) fill, seen through the cut hole",
        "bolt": "full-length closed bolt body (#828282) + legacy finger cocking recess (36) shifted forward by bolt_travel",
        "receiver": "legacy shapes with the ejection port (34) masked out of upper receiver (20)",
        "sling_base_front": "added mounting boss under the front collar",
        "sling_loop_front": "added swinging front sling loop, pin at top centre (pivot); replaces legacy tab 15",
    }
    raw["parts"] = {
        "g_%s_%s" % (FAMILY.lower(), p): {
            "method": "C" if p in ("bolt", "sling_base_front", "sling_loop_front") else "K",
            "notes": added.get(p, "legacy shapes %s" % ns),
        }
        for p, ns in PARTS
    }
    raw["parts"] = body_parts(raw["parts"], FAMILY, BODY, order)
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("scale k=%.4f, %d parts, travel=%.1f px" % (k, len(PARTS), travel))


if __name__ == "__main__":
    main()
