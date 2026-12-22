"""Make or refresh a family's SVG source from its dimensions.json.

Creates ArtSource/<Family>Vector/<family>.svg when it does not exist: the graph canvas
(1 SVG unit = 1 canvas px = 1/24.04592 cm), a locked hidden ``ref_legacy`` layer with the legacy
picture at its graph scale, an empty locked ``ref_photo`` layer, a hidden ``datums`` layer and a
``parts`` layer with one empty group per part listed in dimensions.json.

On an existing SVG only ``ref_legacy`` and ``datums`` are rebuilt; ``ref_photo``, ``draft_*``
layers and every part group are left exactly as they are. Missing part groups are added.

Usage:
    python -I ArtSource/LegacyGraph/svg_scaffold.py <Family>
"""
import argparse
import os
import sys
import xml.etree.ElementTree as ET

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

from dimensions import Dimensions  # noqa: E402
from svg_extract import INK_NS, SODI_NS, SVG_NS, XLINK_NS, family_paths, label, q  # noqa: E402

DATUM_COLOUR = "#00b0ff"


def layer(root, name, locked=False, visible=True):
    g = ET.SubElement(root, q("g"), {
        "id": name, "{%s}label" % INK_NS: name, "{%s}groupmode" % INK_NS: "layer",
        "style": "display:inline" if visible else "display:none"})
    if locked:
        g.set("{%s}insensitive" % SODI_NS, "true")
    return g


def find_layer(root, name):
    return next((g for g in root.findall(q("g")) if label(g) == name), None)


def fill_legacy(g, dims, svg_dir):
    for child in list(g):
        g.remove(child)
    if "legacy" not in dims.raw:
        return
    png = dims.legacy_path(REPO)
    k, tx, ty = dims.legacy_placement()
    w, h = Image.open(png).size
    href = os.path.relpath(png, svg_dir).replace("\\", "/")
    ET.SubElement(g, q("image"), {
        "id": "ref_legacy_image", "{%s}href" % XLINK_NS: href, "preserveAspectRatio": "none",
        "x": "%g" % tx, "y": "%g" % ty, "width": "%g" % (w * k), "height": "%g" % (h * k),
        "style": "image-rendering:optimizeSpeed;opacity:0.6"})
    desc = ET.SubElement(g, q("desc"))
    desc.text = "legacy art at k=%.4f (canvas = legacy * k + (%.2f, %.2f))" % (k, tx, ty)


def fill_datums(g, dims):
    for child in list(g):
        g.remove(child)
    w, h = dims.canvas
    for name, value in dims.datums().items():
        if name.endswith("_X"):
            x1 = x2 = value
            y1, y2 = 0, h
        elif name.endswith("_Y"):
            y1 = y2 = value
            x1, x2 = 0, w
        else:
            continue
        ET.SubElement(g, q("line"), {
            "id": "datum_" + name, "{%s}label" % INK_NS: name,
            "x1": "%g" % x1, "y1": "%g" % y1, "x2": "%g" % x2, "y2": "%g" % y2,
            "style": "stroke:%s;stroke-width:0.5;stroke-dasharray:6,3;fill:none" % DATUM_COLOUR})


def scaffold(family, svg_path=None, dims_path=None):
    paths = family_paths(family)
    svg_path = svg_path or paths["svg"]
    dims = Dimensions(dims_path or paths["dimensions"])
    svg_dir = os.path.dirname(os.path.abspath(svg_path))
    w, h = dims.canvas
    created = not os.path.exists(svg_path)
    if not created:
        tree = ET.parse(svg_path)
        root = tree.getroot()
        # the drawing's canvas follows dimensions.json: an old size would cut off what reaches past it
        for k, v in (("width", "%dpx" % w), ("height", "%dpx" % h), ("viewBox", "0 0 %d %d" % (w, h))):
            root.set(k, v)
    else:
        root = ET.Element(q("svg"), {"width": "%dpx" % w, "height": "%dpx" % h, "viewBox": "0 0 %d %d" % (w, h)})
        ET.SubElement(root, q("defs"), {"id": "defs"})
        ET.SubElement(root, "{%s}namedview" % SODI_NS, {"id": "namedview", "{%s}document-units" % INK_NS: "px"})
        tree = ET.ElementTree(root)
    for name, locked, visible in (("ref_legacy", True, False), ("ref_photo", True, False), ("datums", True, False),
                                  ("parts", False, True)):
        if find_layer(root, name) is None:
            g = layer(root, name, locked, visible)
            if name != "parts":
                # Reference layers sit under the parts.
                root.remove(g)
                parts_layer = find_layer(root, "parts")
                index = list(root).index(parts_layer) if parts_layer is not None else len(root)
                root.insert(index, g)
    fill_legacy(find_layer(root, "ref_legacy"), dims, svg_dir)
    fill_datums(find_layer(root, "datums"), dims)
    parts_layer = find_layer(root, "parts")
    existing = {label(g) for g in root.iter(q("g"))}
    for key in dims.part_meta():
        if key not in existing:
            ET.SubElement(parts_layer, q("g"), {"id": key, "{%s}label" % INK_NS: key})
    os.makedirs(svg_dir, exist_ok=True)
    if created:
        ET.indent(tree, space="  ")  # never on an existing file: hand-drawn groups keep their whitespace
    tree.write(svg_path, xml_declaration=True, encoding="utf-8")
    k_str = "k=%.4f" % dims.legacy_placement()[0] if "legacy" in dims.raw else "no legacy"
    print("scaffold", os.path.relpath(svg_path, REPO), "canvas %dx%d" % (w, h), k_str)
    return svg_path


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family")
    ap.add_argument("--svg", help="write this SVG instead of the family's own")
    ap.add_argument("--dims", help="read this dimensions.json instead of the family's own")
    args = ap.parse_args()
    scaffold(args.family, args.svg, args.dims)


if __name__ == "__main__":
    main()
