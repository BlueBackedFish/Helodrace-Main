"""Shared SVG helpers and the per-family part extractor for graph weapon art.

Two users:
* ArtSource/AR15Vector/extract_parts.py imports the element helpers and ``inkscape_png``.
* Families converted from legacy art (Docs/ModularWeapon_LegacyConversion_Rules.md) keep one SVG per
  family laid out by svg_scaffold.py. ``extract_family`` renders every part group alone on the full
  canvas, crops it to its visible pixels and writes the textures and manifest.json.

Family SVG layout (made by svg_scaffold.py):
* layers ``ref_legacy``, ``ref_photo``, ``datums`` and any ``draft_*`` layer are references only and
  are never rendered;
* every group labelled ``g_<family>_<part>`` (any depth) is one exported image. A part group nested
  inside another is exported on its own and left out of its parent's image (split layers such as a
  slide's lower half, or a trigger inside its group).

Usage:
    python -I ArtSource/LegacyGraph/svg_extract.py <Family>
"""
import argparse
import copy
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
SVG_NS = "http://www.w3.org/2000/svg"
INK_NS = "http://www.inkscape.org/namespaces/inkscape"
SODI_NS = "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd"
XLINK_NS = "http://www.w3.org/1999/xlink"
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.exe"

SCALE_PX_PER_CM = 24.04592
PICATINNY_PITCH_PX = 24.0
REFERENCE_LAYERS = ("ref_legacy", "ref_photo", "datums")
REFERENCE_PREFIX = ("draft_", "ref_")
PART_PREFIX = "g_"
ALPHA_CUT = 2

ET.register_namespace("", SVG_NS)
ET.register_namespace("inkscape", INK_NS)
ET.register_namespace("sodipodi", SODI_NS)
ET.register_namespace("xlink", XLINK_NS)
ET.register_namespace("svg", SVG_NS)


def q(tag):
    return "{%s}%s" % (SVG_NS, tag)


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


def keep_only(node, target_id):
    """Remove every branch of ``node`` that neither is nor contains ``target_id``."""
    for child in list(node):
        if child.get("id") == target_id:
            continue
        if any(e.get("id") == target_id for e in child.iter()):
            keep_only(child, target_id)
        else:
            node.remove(child)


def inkscape_png(svg_path, area, width, out_path):
    """Render ``area`` (x0, y0, x1, y1 in document units) of ``svg_path`` to a transparent PNG ``width`` px wide."""
    subprocess.run([INKSCAPE, svg_path, "--export-type=png",
                    "--export-area=%g:%g:%g:%g" % area,
                    "--export-width=%d" % width, "--export-background-opacity=0",
                    "--export-filename=" + out_path], check=True,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)


def alpha_box(image, cut=ALPHA_CUT):
    """Bounding box of pixels with alpha above ``cut`` (None when the image is empty)."""
    return image.getchannel("A").point(lambda a: 255 if a > cut else 0).getbbox()


# ---------------------------------------------------------------- family SVGs

def save_png(image, path, **options):
    """Save through a temporary file and swap it in, retrying while another program briefly holds the file."""
    tmp = path + ".tmp.png"
    image.save(tmp, **options)
    swap_in(tmp, path)


def save_text(text, path):
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    swap_in(tmp, path)


def swap_in(tmp, path):
    import time
    for attempt in range(20):
        try:
            os.replace(tmp, path)
            return
        except OSError:
            if attempt == 19:
                raise
            time.sleep(0.25)


def family_paths(family):
    vector = os.path.join(REPO, "ArtSource", family + "Vector")
    return {
        "dir": vector,
        "svg": os.path.join(vector, family.lower() + ".svg"),
        "dimensions": os.path.join(vector, "dimensions.json"),
        "palette": os.path.join(vector, "palette.json"),
        "tex_dir": os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", family),
        "manifest": os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", family, "manifest.json"),
    }


def is_reference(e):
    name = label(e) or ""
    return name in REFERENCE_LAYERS or name.startswith(REFERENCE_PREFIX)


def part_groups(root):
    """Every ``g_`` part group outside the reference layers, in document order."""
    found = []

    def walk(node):
        for child in node:
            if child.tag != q("g") or is_reference(child):
                continue
            if (label(child) or "").startswith(PART_PREFIX):
                found.append(child)
            walk(child)

    walk(root)
    return found


def canvas_size(root):
    return round(float(root.get("width").replace("px", ""))), round(float(root.get("height").replace("px", "")))


def file_name(family, key):
    """Texture name for part key ``g_<family>_<rest>``: HDG_<Family>_<Rest in CamelCase>."""
    rest = key[len(PART_PREFIX):]
    prefix = family.lower() + "_"
    if rest.lower().startswith(prefix):
        rest = rest[len(prefix):]
    return "HDG_%s_%s.png" % (family, key_of(rest.replace("_", " ")))


def render_part(tree, target, out_path, width, height):
    """Render ``target`` alone (its nested part groups left out) on the whole canvas."""
    work = copy.deepcopy(tree)
    root = work.getroot()
    target_id = target.get("id")
    for e in list(root):
        if e.tag == q("g") and is_reference(e):
            root.remove(e)

    def isolate(node):
        # Shapes reused through <use> live in <defs>; definitions and editor metadata stay as they are.
        for child in list(node):
            if child.tag in (q("defs"), q("metadata"), "{%s}namedview" % SODI_NS):
                continue
            if child.get("id") == target_id:
                set_visible(child, True)
            elif any(d.get("id") == target_id for d in child.iter()):
                set_visible(child, True)  # on the path: draws even if hidden while editing
                isolate(child)
            else:
                node.remove(child)

    isolate(root)
    target_node = next(e for e in root.iter() if e.get("id") == target_id)
    for g in target_node.iter(q("g")):
        if g is not target_node and (label(g) or "").startswith(PART_PREFIX):
            set_visible(g, False)  # nested parts are exported on their own
    with tempfile.NamedTemporaryFile("wb", suffix=".svg", delete=False) as f:
        work.write(f, xml_declaration=True, encoding="utf-8")
        tmp = f.name
    try:
        inkscape_png(tmp, (0, 0, width, height), width, out_path)
    finally:
        os.remove(tmp)


def extract_family(family, svg_path=None, tex_dir=None, manifest_path=None, only=None, dims_path=None):
    paths = family_paths(family)
    svg_path = svg_path or paths["svg"]
    tex_dir = tex_dir or paths["tex_dir"]
    manifest_path = manifest_path or paths["manifest"]
    tree = ET.parse(svg_path)
    root = tree.getroot()
    width, height = canvas_size(root)
    meta, legacy_scale = {}, None
    if os.path.exists(dims_path or paths["dimensions"]):
        sys.path.insert(0, HERE)
        from dimensions import Dimensions
        dims = Dimensions(dims_path or paths["dimensions"])
        meta = dims.raw
        if "legacy" in meta:
            legacy_scale = round(dims.legacy_placement()[0], 4)
    old = {}
    if only and os.path.exists(manifest_path):
        with open(manifest_path, encoding="utf-8") as f:
            old = json.load(f).get("parts", {})
    os.makedirs(tex_dir, exist_ok=True)
    parts = dict(old)
    part_meta = meta.get("parts", {})
    with tempfile.TemporaryDirectory() as tmpdir:
        for group in part_groups(root):
            key = label(group)
            if only and key not in only:
                continue
            raw = os.path.join(tmpdir, "raw.png")
            render_part(tree, group, raw, width, height)
            image = Image.open(raw).convert("RGBA")
            box = alpha_box(image)
            if box is None:
                print("empty:", key, file=sys.stderr)
                parts.pop(key, None)
                continue
            name = file_name(family, key)
            save_png(image.crop(box), os.path.join(tex_dir, name), optimize=True)
            entry = {"file": name, "x": box[0], "y": box[1], "w": box[2] - box[0], "h": box[3] - box[1]}
            for field in ("method", "notes"):
                if field in part_meta.get(key, {}):
                    entry[field] = part_meta[key][field]
            parts[key] = entry
            print(key, "->", name, entry["x"], entry["y"], entry["w"], entry["h"])
    manifest = {
        "weapon": family,
        "source": os.path.relpath(svg_path, REPO).replace("\\", "/"),
        "canvas_px": [width, height],
        "scale_px_per_cm": SCALE_PX_PER_CM,
        "picatinny_pitch_px": PICATINNY_PITCH_PX,
        "reference": meta.get("reference", {}),
        "legacyScale": legacy_scale,
        "parts": dict(sorted(parts.items())),
    }
    save_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", manifest_path)
    return manifest


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family", help="family name, e.g. M1Rifle (reads ArtSource/<Family>Vector/<family>.svg)")
    ap.add_argument("--svg", help="render this SVG instead of the family's own")
    ap.add_argument("--out", help="write textures and manifest.json here instead of ArtSource/FullTextures/Weapons/ModularGraph/<Family>")
    ap.add_argument("--only", nargs="+", metavar="KEY", help="re-export just these part groups into the existing manifest")
    ap.add_argument("--dims", help="read this dimensions.json instead of the family's own")
    args = ap.parse_args()
    out = args.out
    extract_family(args.family, svg_path=args.svg, tex_dir=out,
                   manifest_path=os.path.join(out, "manifest.json") if out else None,
                   only=set(args.only) if args.only else None, dims_path=args.dims)


if __name__ == "__main__":
    main()
