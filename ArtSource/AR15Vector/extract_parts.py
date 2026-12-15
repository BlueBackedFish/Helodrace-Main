"""Extract AR-15 part groups from the vector source into cropped PNGs.

The source (``ar15.svg``) holds one top-level group per rifle variant and one
labelled child group per part, already placed as an assembled rifle. Each part
is rendered alone inside the fixed ``AREA`` frame, cropped to its visible pixels, and its
crop rectangle is written to ``manifest.json`` so the game can place it back
at its assembled position. Outlines are not exported: the game draws them.

Usage:
    python -I extract_parts.py <path-to-ar15.svg> [--size 2.0] [--icons-only | --rounds-only]

Also writes one assembled item image per rifle (no outline) for the item graphic.
"""
import argparse
import copy
import hashlib
import json
import os
import re
import shutil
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
# The canvas origin stays at AREA's top-left corner; parts are rendered with MARGIN extra
# document px above it (optics stand tall), so their offsets can be negative.
# The variants sit in one unlabelled wrapper group (transform translate(-38.568728, -189.41642) over
# the earlier layout), so the frame moved by the same amount; the canvas is unchanged.
AREA = (-1388.568728, 610.58358, -148.568728, 970.58358)
MARGIN = 40.0
RENDER_AREA = (AREA[0], AREA[1] - MARGIN, AREA[2], AREA[3])

ET.register_namespace("", SVG_NS)
ET.register_namespace("inkscape", INK_NS)
ET.register_namespace("sodipodi", "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd")
ET.register_namespace("xlink", "http://www.w3.org/1999/xlink")
ET.register_namespace("svg", SVG_NS)

# Variant group label -> texture key.
VARIANTS = {"m4a1": "M4A1", "m16a1": "M16A1", "m16a2": "M16A2", "mk18": "MK18",
            "m16a4(inprogress)": "M16A4"}

# Sub-groups exported separately so the game can animate them.
SPLIT_CHILDREN = {"hammer", "trigger m16", "barrel cap", "handguard cap", "exps3", "G33"}
# Unlabelled sub-groups exported separately: the first child group of a labelled part.
# The buffer sits at the back of the bolt group and moves with the carrier on its own part.
SPLIT_FIRST_GROUP = {"bolt": "buffer"}
# Labelled sub-groups of the "bolt" group exported on their own: the bolt itself and its carrier.
BOLT_SPLIT = {"bolt": "head", "bolt carrier": "carrier", "boltcarrier": "carrier"}

# Parts hidden in the source that still belong in the game: the suppressor stays a separate
# part now that the MK18 is drawn with its flash hider, and the lower half of the M5 RAS is
# drawn under the grenade launcher.
SHOW_HIDDEN = {("mk18", "RC2 Suppresor"), ("m16a4(inprogress)", "m5 ras under"),
               ("m16a4(inprogress)", "stanag30EPM")}
# The M203 launcher is drawn as separate parts so the barrel can slide for loading. Its
# cartridges come from the dedicated 40x46mm art source in ArtSource/Ammo40.
# The launcher's own cartridge group, hidden when the launcher is exported (the cartridges come from Ammo40).
M203_ROUNDS = "40x46mm"
M203_SPLIT = {"barrel back": "back", "trigger": "trigger", "body": "body", "barrel": "barrel"}
GRENADE_ART = ("M381HE", "M441", "XM1060", "M433HEDP", "M576MP", "M651CS", "Sponge")

# Loose shapes (not groups) of a variant exported as parts of their own: the part of the
# charging handle that is drawn over the upper receiver.
LOOSE_SUFFIX = "charge handle upper"

# Shifted copies of parts already exported from another variant; the game moves the
# original with its parent socket instead.
SKIP = {("m16a1", "m4a1 FSB"), ("m16a2", "m4a1 FSB"), ("m16a2", "colt a2 pistol grip"),
        ("m16a2", "stanag30"), ("m16a2", "USGI A2 flash hider"), ("mk18", "USGI A2 flash hider")}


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


def container(root):
    """The group that holds the variants: the unlabelled wrapper group when the source has one."""
    tops = root.findall("{%s}g" % SVG_NS)
    if len(tops) == 1 and label(tops[0]) is None:
        return tops[0]
    return root


def variant_groups(root):
    """The first group of each variant label; later copies are leftovers."""
    seen = {}
    for variant in container(root).findall("{%s}g" % SVG_NS):
        if label(variant) not in seen:
            seen[label(variant)] = variant
    return seen


HIDE_IN_PARENT = {}


def collect_parts(root):
    parts = []
    chosen = variant_groups(root)
    for variant in container(root).findall("{%s}g" % SVG_NS):
        vlabel = label(variant)
        if vlabel not in VARIANTS or chosen[vlabel] is not variant:
            continue
        for child in variant.findall("{%s}g" % SVG_NS):
            if not label(child) or (vlabel, label(child)) in SKIP:
                continue
            if hidden(child) and (vlabel, label(child)) not in SHOW_HIDDEN:
                continue
            groups = child.findall("{%s}g" % SVG_NS)
            split = [(g, label(g)) for g in groups if label(g) in SPLIT_CHILDREN]
            if label(child) == "m203":
                split = [(g, M203_SPLIT[label(g)]) for g in groups if label(g) in M203_SPLIT]
                HIDE_IN_PARENT[child.get("id")] = [g for g in groups if label(g) == M203_ROUNDS]
            if label(child) in SPLIT_FIRST_GROUP and groups:
                split.append((groups[0], SPLIT_FIRST_GROUP[label(child)]))
                if label(child) == "bolt":
                    split.extend((g, BOLT_SPLIT[label(g)]) for g in groups[1:] if label(g) in BOLT_SPLIT)
                    print("bolt group", vlabel, [label(g) for g in groups])
            parts.append((vlabel, child, label(child), None))
            for sub, sub_label in split:
                parts.append((vlabel, sub, label(child) + " " + sub_label, child))
        for shape in variant:
            if shape.tag != "{%s}g" % SVG_NS and (label(shape) or "").endswith(LOOSE_SUFFIX):
                parts.append((vlabel, shape, label(shape), None))
    return parts


def render(tree, variant_label, target, exclude, size, out_path):
    """Render only ``target`` (minus ``exclude`` sub-groups) on the full page."""
    work = copy.deepcopy(tree)
    root = work.getroot()
    ids = {target.get("id")} | {e.get("id") for e in exclude}
    keep = variant_groups(root).get(variant_label)
    holder = container(root)
    for variant in holder.findall("{%s}g" % SVG_NS):
        if variant is not keep:
            holder.remove(variant)
            continue
        set_visible(variant, True)
        for e in variant.iter():
            if e.get("id") in ids and e.get("id") != target.get("id"):
                set_visible(e, False)
            elif e.get("id") == target.get("id"):
                set_visible(e, True)
        _keep_only(variant, target.get("id"))
    for e in list(root) + list(holder):
        if e.tag in ("{%s}path" % SVG_NS, "{%s}rect" % SVG_NS, "{%s}image" % SVG_NS):
            (root if e in list(root) else holder).remove(e)
    with tempfile.NamedTemporaryFile("wb", suffix=".svg", delete=False) as f:
        work.write(f, xml_declaration=True, encoding="utf-8")
        tmp = f.name
    try:
        subprocess.run([INKSCAPE, tmp, "--export-type=png",
                        "--export-area=%g:%g:%g:%g" % RENDER_AREA,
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
ICONS = {"m4a1": ["M4A1"], "m16a1": ["M16A1"], "m16a2": ["M16A2"], "mk18": ["MK18"]}


def render_icons(tree):
    with tempfile.TemporaryDirectory() as tmpdir:
        for variant_label, names in ICONS.items():
            work = copy.deepcopy(tree)
            root = work.getroot()
            keep = variant_groups(root).get(variant_label)
            holder = container(root)
            for g in list(holder.findall("{%s}g" % SVG_NS)):
                if g is keep:
                    set_visible(g, True)
                else:
                    holder.remove(g)
            for e in list(root) + list(holder):
                if e.tag in ("{%s}path" % SVG_NS, "{%s}rect" % SVG_NS, "{%s}image" % SVG_NS):
                    (root if e in list(root) else holder).remove(e)
            # Parts the source hides while it is being edited (the MK18's suppressor) belong to the rifle.
            for child in keep.findall("{%s}g" % SVG_NS):
                if (variant_label, label(child)) in SHOW_HIDDEN:
                    set_visible(child, True)
            svg = os.path.join(tmpdir, "variant.svg")
            raw = os.path.join(tmpdir, "variant.png")
            work.write(svg, xml_declaration=True, encoding="utf-8")
            subprocess.run([INKSCAPE, svg, "--export-type=png", "--export-area=%g:%g:%g:%g" % RENDER_AREA,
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


# Action springs are not in the source yet; a stand-in coil is drawn from the buffer's
# position, running from the buffer back to the end of each buffer tube.
SPRINGS = {"Carbine": "HDG_AR15_M4A1_ColtStockTube", "Rifle": "HDG_AR15_M16A1_ColtStockTube"}
SPRING_TUBE_END = 14  # wall at the back of the tube, in canvas pixels at size 2


def draw_springs(parts, size):
    boxes = {p["texture"]: p for p in parts}
    buffer = boxes["HDG_AR15_M4A1_BoltBuffer"]
    alpha = Image.open(os.path.join(OUT_TEX, buffer["texture"] + ".png")).getchannel("A")
    # Bore line: middle of the buffer's rear face.
    column = [alpha.getpixel((2, y)) for y in range(alpha.height)]
    rows = [y for y, a in enumerate(column) if a > 128]
    centre = buffer["y"] + (rows[0] + rows[-1]) / 2.0
    diameter = (rows[-1] - rows[0]) * 0.78
    entries = []
    for kind, tube_key in SPRINGS.items():
        tube = boxes[tube_key]
        x0 = tube["x"] + round(SPRING_TUBE_END * size / 2.0)
        x1 = buffer["x"] + 6
        image = draw_coil(x1 - x0, diameter, coils=34 if kind == "Rifle" else 24)
        key = "HDG_AR15_ActionSpring_" + kind
        image.save(os.path.join(OUT_TEX, key + ".png"), optimize=True)
        entries.append({"variant": "drawn", "label": "action spring " + kind.lower(), "svgId": None,
                        "texture": key, "x": x0, "y": round(centre - image.height / 2.0),
                        "width": image.width, "height": image.height})
        print("spring", kind, (x0, x1), image.size)
    return entries


# Rail devices drawn only over the top rail, mirrored to hang under the bottom rail: the source picture,
# the mirrored picture and where it goes (top-left on the canvas). The top rail's surface (y 130) falls on
# the bottom rail's (y 262), one rail slot (24 px) further forward on the bottom rail's slot grid.
UNDER_RAIL = [("HDG_AR15_MK18_SureFireM600Top", "HDG_AR15_MK18_SureFireM600Bottom", 1361, 248),
              ("HDG_AR15_MK18_AnPeq15", "HDG_AR15_MK18_AnPeq15Bottom", 1493, 242)]


def mirror_under_rail():
    entries = []
    for source, key, x, y in UNDER_RAIL:
        image = Image.open(os.path.join(OUT_TEX, source + ".png")).transpose(Image.FLIP_TOP_BOTTOM)
        image.save(os.path.join(OUT_TEX, key + ".png"), optimize=True)
        entries.append({"variant": "drawn", "label": "under-rail " + source, "svgId": None, "texture": key,
                        "x": x, "y": y, "width": image.width, "height": image.height})
        print("mirrored", source, "->", key, (x, y), image.size)
    return entries


def draw_coil(length, diameter, coils):
    """Side view of a flat-wire coil: slanted turns in the source's dark steel palette."""
    from PIL import ImageDraw
    scale = 4
    w, h = int(length) * scale, int(round(diameter)) * scale + 2 * scale
    image = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    pitch = w / coils
    wire = max(scale * 2, int(pitch * 0.42))
    top, bottom = scale, h - scale
    for i in range(coils + 1):
        x = i * pitch
        # Far side of the turn first (darker), then the near side over it.
        draw.line([(x + pitch * 0.5, top), (x, bottom)], fill=(16, 18, 20, 255), width=wire)
        draw.line([(x, top), (x + pitch * 0.5, bottom)], fill=(41, 46, 54, 255), width=wire)
    return image.resize((w // scale, h // scale), Image.LANCZOS)


# Cartridges: the same six rounds drawn at the chamber (``ammos``) and at the top of the
# magazine (``ammosmag``). One texture per round; both positions go to the manifest.
ROUND_GROUPS = {"ammos": "chamber", "ammosmag": "magazine"}
ROUND_KEYS = {"m193": "M193", "m855": "M855", "m855a1": "M855A1", "m995": "M995", "mk262": "MK262", "mk318": "MK318"}


def render_rounds(tree, size):
    entries = []
    shapes = {}
    with tempfile.TemporaryDirectory() as tmpdir:
        for group_label, place in ROUND_GROUPS.items():
            for round_label, key in ROUND_KEYS.items():
                work = copy.deepcopy(tree)
                root = work.getroot()
                group = variant_groups(root)[group_label]
                holder = container(root)
                for g in list(holder.findall("{%s}g" % SVG_NS)):
                    if g is not group:
                        holder.remove(g)
                for e in list(root) + list(holder):
                    if e.tag in ("{%s}path" % SVG_NS, "{%s}rect" % SVG_NS, "{%s}image" % SVG_NS):
                        (root if e in list(root) else holder).remove(e)
                set_visible(group, True)
                target = [g for g in group.findall("{%s}g" % SVG_NS) if label(g) == round_label][0]
                for g in list(group):
                    if g is not target:
                        group.remove(g)
                set_visible(target, True)
                svg = os.path.join(tmpdir, "round.svg")
                raw = os.path.join(tmpdir, "round.png")
                work.write(svg, xml_declaration=True, encoding="utf-8")
                subprocess.run([INKSCAPE, svg, "--export-type=png", "--export-area=%g:%g:%g:%g" % RENDER_AREA,
                                "--export-width=%d" % round((AREA[2] - AREA[0]) * size),
                                "--export-background-opacity=0", "--export-filename=" + raw], check=True,
                               stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
                image = Image.open(raw).convert("RGBA")
                box = image.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
                cropped = image.crop(box)
                texture = "HDG_AR15_Round_" + key
                if place == "chamber":
                    cropped.save(os.path.join(OUT_TEX, texture + ".png"), optimize=True)
                    shapes[key] = cropped
                elif abs(cropped.width - shapes[key].width) > 1 or abs(cropped.height - shapes[key].height) > 1:
                    print("magazine round differs from chamber round:", key, cropped.size, shapes[key].size, file=sys.stderr)
                entries.append({"variant": place, "label": round_label, "svgId": target.get("id"), "texture": texture,
                                "x": box[0], "y": box[1] - round(MARGIN * size),
                                "width": box[2] - box[0], "height": box[3] - box[1]})
                print("round", place, key, entries[-1]["x"], entries[-1]["y"], cropped.size)
    return entries


def render_grenades():
    """Copy 40x46mm side views generated by the dedicated ammo art source."""
    entries = []
    source_dir = os.path.join(REPO, "ArtSource", "Ammo40", "output", "launcher")
    for name in GRENADE_ART:
        texture = "HDG_AR15_Grenade_" + name
        source = os.path.join(source_dir, texture + ".png")
        image = Image.open(source).convert("RGBA")
        width, height = image.size
        shutil.copyfile(source, os.path.join(OUT_TEX, texture + ".png"))
        entries.append({"variant": "grenade", "label": name, "svgId": "ammo40_" + name.lower(), "texture": texture,
                        "x": 1301, "y": 286, "width": width, "height": height})
        print("grenade", name, 1301, 286, width, height)
    return entries


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("svg", nargs="?")
    ap.add_argument("--size", type=float, default=2.0, help="pixels per document px")
    ap.add_argument("--icons-only", action="store_true")
    ap.add_argument("--rounds-only", action="store_true", help="re-export only the cartridges into the existing manifest")
    ap.add_argument("--only", nargs="+", metavar="LABEL", help="export just these M16A4 groups (e.g. ta11 ta51) into the existing manifest")
    ap.add_argument("--m203-only", action="store_true", help="re-export only the M203 parts and its cartridges into the existing manifest")
    ap.add_argument("--mirrored-only", action="store_true", help="redraw only the under-rail mirrors into the existing manifest (no SVG needed)")
    args = ap.parse_args()
    if args.mirrored_only:
        path = os.path.join(HERE, "manifest.json")
        with open(path, encoding="utf-8") as f:
            manifest = json.load(f)
        mirrored = {key for _, key, _, _ in UNDER_RAIL}
        manifest["parts"] = [p for p in manifest["parts"] if p["texture"] not in mirrored] + mirror_under_rail()
        with open(path, "w", encoding="utf-8") as f:
            json.dump(manifest, f, indent=2, ensure_ascii=False)
        return
    if args.svg is None:
        ap.error("the svg source is needed")
    tree = ET.parse(args.svg)
    root = tree.getroot()
    os.makedirs(OUT_TEX, exist_ok=True)
    if args.rounds_only:
        path = os.path.join(HERE, "manifest.json")
        with open(path, encoding="utf-8") as f:
            manifest = json.load(f)
        manifest["parts"] = [p for p in manifest["parts"] if p["variant"] not in ROUND_GROUPS.values()]
        manifest["parts"].extend(render_rounds(tree, args.size))
        with open(path, "w", encoding="utf-8") as f:
            json.dump(manifest, f, indent=1, ensure_ascii=False)
        return
    if args.only:
        path = os.path.join(HERE, "manifest.json")
        with open(path, encoding="utf-8") as f:
            manifest = json.load(f)
        wanted = set(args.only)
        added = []
        with tempfile.TemporaryDirectory() as tmpdir:
            for v, element, name, parent in collect_parts(root):
                if v != "m16a4(inprogress)" or name not in wanted:
                    continue
                raw = os.path.join(tmpdir, "raw.png")
                render(tree, v, element, [], args.size, raw)
                image = Image.open(raw).convert("RGBA")
                box = image.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
                file_key = "HDG_AR15_%s_%s" % (VARIANTS[v], key_of(name))
                image.crop(box).save(os.path.join(OUT_TEX, file_key + ".png"), optimize=True)
                added.append({"variant": VARIANTS[v], "label": name, "svgId": element.get("id"), "texture": file_key,
                              "x": box[0], "y": box[1] - round(MARGIN * args.size), "width": box[2] - box[0], "height": box[3] - box[1]})
                print(VARIANTS[v], name, "->", file_key, added[-1]["x"], added[-1]["y"], added[-1]["width"], added[-1]["height"])
        manifest["parts"] = [p for p in manifest["parts"] if not (p["variant"] == "M16A4" and p["label"] in wanted)] + added
        with open(path, "w", encoding="utf-8") as f:
            json.dump(manifest, f, indent=1, ensure_ascii=False)
        return
    if args.m203_only:
        path = os.path.join(HERE, "manifest.json")
        with open(path, encoding="utf-8") as f:
            manifest = json.load(f)
        keep = [p for p in manifest["parts"] if not (p["variant"] == "grenade" or (p["variant"] == "M16A4" and p["label"].startswith("m203")))]
        found = collect_parts(root)
        split_ids = {}
        for v, e, name, parent in found:
            if parent is not None:
                split_ids.setdefault(parent.get("id"), []).append(e)
        added = []
        with tempfile.TemporaryDirectory() as tmpdir:
            for v, element, name, parent in found:
                if v != "m16a4(inprogress)" or not name.startswith("m203"):
                    continue
                raw = os.path.join(tmpdir, "raw.png")
                render(tree, v, element, split_ids.get(element.get("id"), []) + HIDE_IN_PARENT.get(element.get("id"), []), args.size, raw)
                image = Image.open(raw).convert("RGBA")
                box = image.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
                if box is None:
                    print("empty:", v, name, file=sys.stderr)
                    continue
                file_key = "HDG_AR15_%s_%s" % (VARIANTS[v], key_of(name))
                image.crop(box).save(os.path.join(OUT_TEX, file_key + ".png"), optimize=True)
                added.append({"variant": VARIANTS[v], "label": name, "svgId": element.get("id"), "texture": file_key,
                              "x": box[0], "y": box[1] - round(MARGIN * args.size), "width": box[2] - box[0], "height": box[3] - box[1]})
                print(VARIANTS[v], name, "->", file_key, added[-1]["x"], added[-1]["y"], added[-1]["width"], added[-1]["height"])
        added.extend(render_grenades())
        manifest["parts"] = keep + added
        with open(path, "w", encoding="utf-8") as f:
            json.dump(manifest, f, indent=1, ensure_ascii=False)
        return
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
            render(tree, v, element, split_ids.get(element.get("id"), []) + HIDE_IN_PARENT.get(element.get("id"), []), args.size, raw)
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
                "texture": file_key, "x": box[0], "y": box[1] - round(MARGIN * args.size),
                "width": box[2] - box[0], "height": box[3] - box[1]})
            print(VARIANTS[v], name, "->", file_key, manifest["parts"][-1]["y"], box)
    manifest["parts"].extend(draw_springs(manifest["parts"], args.size))
    manifest["parts"].extend(mirror_under_rail())
    manifest["parts"].extend(render_rounds(tree, args.size))
    manifest["parts"].extend(render_grenades())
    with open(os.path.join(HERE, "manifest.json"), "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=1, ensure_ascii=False)
    # The PMAG's side window is see-through so the magazine's rounds show behind it.
    sys.path.insert(0, HERE)
    import magazine_stack
    magazine_stack.punch_window(os.path.join(OUT_TEX, "HDG_AR15_M16A4_Pmag30.png"), magazine_stack.PMAG_WINDOW_BOX)


if __name__ == "__main__":
    main()
