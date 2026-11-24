"""Extract AR-15 part groups from the vector source into cropped PNGs.

The source (``ar15.svg``) holds one top-level group per rifle variant and one
labelled child group per part, already placed as an assembled rifle. Each part
is rendered alone inside the fixed ``AREA`` frame, cropped to its visible pixels, and its
crop rectangle is written to ``manifest.json`` so the game can place it back
at its assembled position. Outlines are not exported: the game draws them.

Usage:
    python -I extract_parts.py <path-to-ar15.svg> [--size 2.0] [--icons-only]

Also writes one assembled item image per rifle (no outline) for the item graphic.
"""
import argparse
import copy
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT_TEX = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "AR15")
SVG_NS = "http://www.w3.org/2000/svg"
INK_NS = "http://www.inkscape.org/namespaces/inkscape"
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.exe"
# All variants sit off-page at the same spot; this frame (document px) covers them.
AREA = (-1350.0, 800.0, -110.0, 1160.0)

ET.register_namespace("", SVG_NS)
ET.register_namespace("inkscape", INK_NS)
ET.register_namespace("sodipodi", "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd")
ET.register_namespace("xlink", "http://www.w3.org/1999/xlink")
ET.register_namespace("svg", SVG_NS)

# Variant group label -> texture key. mk18 is still unfinished in the source.
VARIANTS = {"m4a1": "M4A1", "m16a1": "M16A1", "m16a2": "M16A2"}

# Sub-groups exported separately so the game can animate them.
SPLIT_CHILDREN = {"hammer", "trigger m16", "barrel cap", "handguard cap"}

# Shifted copies of parts already exported from another variant; the game moves the
# original with its parent socket instead.
SKIP = {("m16a1", "m4a1 FSB"), ("m16a2", "m4a1 FSB"), ("m16a2", "colt a2 pistol grip"),
        ("m16a2", "stanag30"), ("m16a2", "USGI A2 flash hider")}


def label(e):
    return e.get("{%s}label" % INK_NS)


def hidden(e):
    return "display:none" in (e.get("style") or "").replace(" ", "")


def set_visible(e, visible):
    style = re.sub(r"display\s*:\s*[a-z]+;?", "", e.get("style") or "").strip(";")
    style = ("display:inline;" if visible else "display:none;") + style
    e.set("style", style)


def key_of(text):
    words = re.sub(r"[^0-9a-zA-Z.]+", " ", text).replace(".", "_").split()
    return "".join(w[:1].upper() + w[1:] for w in words)


def collect_parts(root):
    parts = []
    for variant in root.findall("{%s}g" % SVG_NS):
        vlabel = label(variant)
        if vlabel not in VARIANTS:
            continue
        for child in variant.findall("{%s}g" % SVG_NS):
            if hidden(child) or not label(child) or (vlabel, label(child)) in SKIP:
                continue
            split = [g for g in child.findall("{%s}g" % SVG_NS) if label(g) in SPLIT_CHILDREN]
            parts.append((vlabel, child, label(child), None))
            for sub in split:
                parts.append((vlabel, sub, label(child) + " " + label(sub), child))
    return parts


def render(tree, variant_label, target, exclude, size, out_path):
    """Render only ``target`` (minus ``exclude`` sub-groups) on the full page."""
    work = copy.deepcopy(tree)
    root = work.getroot()
    ids = {target.get("id")} | {e.get("id") for e in exclude}
    for variant in root.findall("{%s}g" % SVG_NS):
        if label(variant) != variant_label:
            root.remove(variant)
            continue
        set_visible(variant, True)
        for e in variant.iter():
            if e.get("id") in ids and e.get("id") != target.get("id"):
                set_visible(e, False)
        _keep_only(variant, target.get("id"))
    for g in list(root.findall("{%s}g" % SVG_NS)):
        if label(g) != variant_label:
            root.remove(g)
    for e in list(root):
        if e.tag in ("{%s}path" % SVG_NS, "{%s}rect" % SVG_NS, "{%s}image" % SVG_NS):
            root.remove(e)
    with tempfile.NamedTemporaryFile("wb", suffix=".svg", delete=False) as f:
        work.write(f, xml_declaration=True, encoding="utf-8")
        tmp = f.name
    try:
        subprocess.run([INKSCAPE, tmp, "--export-type=png",
                        "--export-area=%g:%g:%g:%g" % AREA,
                        "--export-width=%d" % round((AREA[2] - AREA[0]) * size), "--export-background-opacity=0",
                        "--export-filename=" + out_path], check=True,
                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    finally:
        os.remove(tmp)


def _keep_only(node, target_id):
    """Hide every branch of ``node`` that neither is nor contains ``target_id``."""
    for child in list(node):
        if child.get("id") == target_id:
            continue
        if any(e.get("id") == target_id for e in child.iter()):
            _keep_only(child, target_id)
            # Siblings on the path that are not groups would draw too.
        else:
            node.remove(child)


# Item icons: whole rifles on the 1024 weapon canvas, at one scale so lengths compare.
ICON_PIXELS_PER_UNIT = 0.8
ICONS = {"m4a1": ["M4A1"], "m16a1": ["M16A1"], "m16a2": ["M16A2"]}


def render_icons(tree):
    with tempfile.TemporaryDirectory() as tmpdir:
        for variant_label, names in ICONS.items():
            work = copy.deepcopy(tree)
            root = work.getroot()
            for g in list(root.findall("{%s}g" % SVG_NS)):
                if label(g) == variant_label:
                    set_visible(g, True)
                else:
                    root.remove(g)
            for e in list(root):
                if e.tag in ("{%s}path" % SVG_NS, "{%s}rect" % SVG_NS, "{%s}image" % SVG_NS):
                    root.remove(e)
            svg = os.path.join(tmpdir, "variant.svg")
            raw = os.path.join(tmpdir, "variant.png")
            work.write(svg, xml_declaration=True, encoding="utf-8")
            subprocess.run([INKSCAPE, svg, "--export-type=png", "--export-area=%g:%g:%g:%g" % AREA,
                            "--export-width=%d" % round((AREA[2] - AREA[0]) * ICON_PIXELS_PER_UNIT),
                            "--export-background-opacity=0", "--export-filename=" + raw], check=True,
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            image = Image.open(raw).convert("RGBA")
            rifle = image.crop(image.getchannel("A").getbbox())
            canvas = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
            canvas.paste(rifle, ((1024 - rifle.width) // 2, (1024 - rifle.height) // 2), rifle)
            for name in names:
                canvas.save(os.path.join(OUT_TEX, "HDG_AR15_%s_Assembled.png" % name), optimize=True)
                print("icon", name, rifle.size)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("svg")
    ap.add_argument("--size", type=float, default=2.0, help="pixels per document px")
    ap.add_argument("--icons-only", action="store_true")
    args = ap.parse_args()
    tree = ET.parse(args.svg)
    root = tree.getroot()
    os.makedirs(OUT_TEX, exist_ok=True)
    render_icons(tree)
    if args.icons_only:
        return
    parts = collect_parts(root)
    split_ids = {}
    for v, e, name, parent in parts:
        if parent is not None:
            split_ids.setdefault(parent.get("id"), []).append(e)

    manifest = {"source": os.path.basename(args.svg), "pixelsPerUnit": args.size, "area": AREA,
                "canvasWidth": round((AREA[2] - AREA[0]) * args.size),
                "canvasHeight": round((AREA[3] - AREA[1]) * args.size), "parts": []}
    by_hash = {}
    with tempfile.TemporaryDirectory() as tmpdir:
        for v, element, name, parent in parts:
            raw = os.path.join(tmpdir, "raw.png")
            render(tree, v, element, split_ids.get(element.get("id"), []), args.size, raw)
            image = Image.open(raw).convert("RGBA")
            box = image.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
            if box is None:
                print("empty:", v, name, file=sys.stderr)
                continue
            cropped = image.crop(box)
            digest = hashlib.sha1(cropped.tobytes() + repr(box).encode()).hexdigest()
            if digest in by_hash:
                file_key = by_hash[digest]
            else:
                file_key = "HDG_AR15_%s_%s" % (VARIANTS[v], key_of(name))
                cropped.save(os.path.join(OUT_TEX, file_key + ".png"), optimize=True)
                by_hash[digest] = file_key
            manifest["parts"].append({
                "variant": VARIANTS[v], "label": name, "svgId": element.get("id"),
                "texture": file_key, "x": box[0], "y": box[1],
                "width": box[2] - box[0], "height": box[3] - box[1]})
            print(VARIANTS[v], name, "->", file_key, box)
    with open(os.path.join(HERE, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=1, ensure_ascii=False)


if __name__ == "__main__":
    main()
