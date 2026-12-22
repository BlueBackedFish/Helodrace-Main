"""Compose a family SVG from groups traced off a WOG model, legacy Krita shapes and drawn primitives.

Used by the build_svg.py of guns whose model is a near variant (M1A1 from an M1928A1, M3A1 from an M3):
the traced SVG gives the shared parts, the family script adds what the variant has of its own.
"""
import copy
import re
import xml.etree.ElementTree as ET

import numpy as np

from svg_extract import INK_NS, SODI_NS, XLINK_NS, label, q

SVG_NS = "http://www.w3.org/2000/svg"
STEEL = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]   # parkerized ladder, far to near
WOOD = ["#5c3a29", "#683f2e", "#764a37", "#845440", "#925e48", "#a06951"]


def register():
    for prefix, uri in (("", SVG_NS), ("inkscape", INK_NS), ("sodipodi", SODI_NS), ("xlink", XLINK_NS)):
        ET.register_namespace(prefix, uri)


def traced_groups(path):
    """{group id: element} of the part groups of a wog_trace.py drawing."""
    root = ET.parse(path).getroot()
    return {label(g): g for g in root.iter(q("g")) if (label(g) or "").startswith("g_")}


def take(groups, gid, drop=(), only=None):
    """Copies of a traced group's object sub-groups, without the objects named in drop (or just those in only)."""
    out = []
    for g in groups[gid]:
        name = (label(g) or "").split(" z ")[0]
        if name in drop or (only is not None and name not in only):
            continue
        out.append(copy.deepcopy(g))
    if not out:
        raise SystemExit("nothing taken from %s" % gid)
    return out


def flat(elements, fill):
    """Traced elements with every depth step in one fill: the object's outline as a single tone."""
    for e in elements:
        for p in e.iter(q("path")):
            p.set("style", re.sub(r"fill:#[0-9a-fA-F]{6}", "fill:" + fill, p.get("style")))
    return elements


def regions(root, parent, name, outline, parts):
    """An outline painted by region: parts is a list of (path data, fill), later ones on top, each cut to the outline.

    outline() returns fresh traced elements; the regions may reach past it freely."""
    defs = root.find(q("defs"))
    for i, (d, fill) in enumerate(parts):
        cid = "%s_region_%d" % (name, i)
        for old in [e for e in defs if e.get("id") == cid]:
            defs.remove(old)
        clip = ET.SubElement(defs, q("clipPath"), {"id": cid, "clipPathUnits": "userSpaceOnUse"})
        ET.SubElement(clip, q("path"), {"d": d})
        g = ET.SubElement(parent, q("g"), {"id": cid + "_fill", "clip-path": "url(#%s)" % cid})
        for e in flat(outline(), fill):
            for n in e.iter():
                if n.get("id"):
                    n.set("id", "%s_r%d" % (n.get("id"), i))
            g.append(e)


def box(x0, y0, x1, y1):
    return "M %g,%g H %g V %g H %g Z" % (x0, y0, x1, y1, x0)


def shape(parent, tag, sid, fill, **attrs):
    a = {"id": sid, "fill": fill}
    a.update({k.replace("_", "-"): v if isinstance(v, str) else "%.2f" % v for k, v in attrs.items()})
    return ET.SubElement(parent, q(tag), a)


def poly(parent, sid, fill, pts):
    return shape(parent, "path", sid, fill, d="M " + " L ".join("%.2f,%.2f" % tuple(p) for p in pts) + " Z")


def legacy_shape(found, n, m, fill, dx=0.0, dy=0.0):
    """Legacy shape n (kra_shapes.load_shapes) on the canvas by matrix m, moved by dx, dy and in one fill."""
    _, _, el, own = found[n]
    e = copy.deepcopy(el)
    e.attrib.pop("transform", None)
    for k in list(e.attrib):
        if k.startswith("{http://krita.org") or k.startswith("{%s}" % SODI_NS):
            del e.attrib[k]
    e.set("id", "kra_%d" % n)
    e.set("fill", fill)
    for k in ("style", "fill-opacity", "opacity"):
        e.attrib.pop(k, None)
    t = np.array([[1, 0, dx], [0, 1, dy], [0, 0, 1]]) @ m @ own
    g = ET.Element(q("g"), {"id": "kra_%d_place" % n, "transform": "matrix(%.6f %.6f %.6f %.6f %.4f %.4f)" % (
        t[0, 0], t[1, 0], t[0, 1], t[1, 1], t[0, 2], t[1, 2])})
    e.tag = q(e.tag.split("}")[-1])
    g.append(e)
    return g


def hole_mask(root, mid, canvas, holes):
    """A mask that cuts the given shapes (list of (tag, attributes)) out of what it is put on."""
    defs = root.find(q("defs"))
    if defs is None:
        defs = ET.Element(q("defs"))
        root.insert(0, defs)
    for old in [e for e in defs if e.get("id") == mid]:
        defs.remove(old)
    w, h = (str(v) for v in canvas)
    mask = ET.SubElement(defs, q("mask"), {"id": mid, "maskUnits": "userSpaceOnUse", "x": "0", "y": "0",
                                           "width": w, "height": h})
    ET.SubElement(mask, q("rect"), {"x": "0", "y": "0", "width": w, "height": h, "fill": "#ffffff"})
    for tag, attrs in holes:
        ET.SubElement(mask, q(tag), dict({k: str(v) for k, v in attrs.items()}, fill="#000000"))


def masked(parent, gid, mid):
    return ET.SubElement(parent, q("g"), {"id": gid, "mask": "url(#%s)" % mid})


def sling_loop(g, name, pin, w=13.0, h=49.0):
    """A swinging loop seen edge-on: a rounded bar hanging from its pin (SlingSwivel)."""
    shape(g, "rect", name + "_bar", STEEL[5], x=pin[0] - w / 2, y=pin[1] - w / 2, width=w, height=h, rx=w / 2)
    shape(g, "circle", name + "_pin", STEEL[1], cx=pin[0], cy=pin[1], r=3.0)
