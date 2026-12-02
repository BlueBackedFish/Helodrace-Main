"""Fired 5.56 case for the AR-15 graph rifles (HDG_AR15_Case_556), made from the chamber round.

The chamber round textures (HDG_AR15_Round_*) are cut from the ``ammos`` group of ``ar15.svg`` by
extract_parts.py. This script takes the same group's M855A1 round, drops the bullet polygons, and
marks it as fired: carbon on the neck and the top of the shoulder and a dark ring at the open mouth.
It is rendered with the same frame and pixel size as the rounds and cropped to the case, so the case
texture is the left (base) part of the round texture pixel for pixel: same height, same scale, the
head at x = 0. The game draws it from the chamberRound point of the upper receiver.

The primer face is on the head and does not show in this side view.

    python -I make_fired_case.py <path-to-ar15.svg>

Also writes fired_case_556.svg (the case group alone, in the round's own coordinates) next to this script.
"""
import copy
import os
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import extract_parts as xp  # noqa: E402

ROUND = "m855a1"
TEXTURE = "HDG_AR15_Case_556"
SOOT = (0x3a, 0x2e, 0x20)
MOUTH = "#2b2116"


def blend(hex_colour, k):
    c = [int(hex_colour[i:i + 2], 16) for i in (1, 3, 5)]
    return "#%02x%02x%02x" % tuple(round(a + (b - a) * k) for a, b in zip(c, SOOT))


def ys(poly):
    return [float(p.split(",")[1]) for p in poly.get("points").split()]


def xs(poly):
    return [float(p.split(",")[0]) for p in poly.get("points").split()]


def make_fired(round_group):
    """Turns a round group (axis vertical, bullet up) into its fired case, in place."""
    polys = list(round_group.iter("{%s}polygon" % xp.SVG_NS))
    brass = [p for p in polys if p.get("fill", "").lower() in ("#aa8411", "#d5a515", "#d9ad2a", "#99770f", "#b58c12",
                                                                 "#d1a215", "#91700e", "#c89b14")]
    mouth_y = min(min(ys(p)) for p in brass)
    for parent in list(round_group.iter()):
        for p in list(parent):
            if p.tag == "{%s}polygon" % xp.SVG_NS and p not in brass:
                parent.remove(p)                     # the bullet
    neck_bottom = max(max(ys(p)) for p in brass if abs(min(ys(p)) - mouth_y) < 0.01 and max(ys(p)) - mouth_y < 20)
    for p in brass:
        top, bottom = min(ys(p)), max(ys(p))
        if abs(top - mouth_y) < 0.01 and bottom <= neck_bottom + 0.01:
            p.set("fill", blend(p.get("fill"), 0.5))        # neck: carbon from the powder gas
        elif abs(top - neck_bottom) < 0.01 and bottom - top < 10:
            p.set("fill", blend(p.get("fill"), 0.22))       # shoulder: lighter carbon
    neck = [p for p in brass if abs(min(ys(p)) - mouth_y) < 0.01 and max(ys(p)) <= neck_bottom + 0.01]
    left, right = min(min(xs(p)) for p in neck), max(max(xs(p)) for p in neck)
    ring = ET.SubElement(round_group, "{%s}polygon" % xp.SVG_NS)
    depth = 0.7                                             # about 0.3 mm of the mouth's inner edge
    ring.set("points", "%g,%g %g,%g %g,%g %g,%g" % (left, mouth_y, right, mouth_y, right, mouth_y + depth, left, mouth_y + depth))
    ring.set("fill", MOUTH)


def isolate(tree, group_label, round_label):
    work = copy.deepcopy(tree)
    root = work.getroot()
    group = xp.variant_groups(root)[group_label]
    holder = xp.container(root)
    for g in list(holder.findall("{%s}g" % xp.SVG_NS)):
        if g is not group:
            holder.remove(g)
    for e in list(root) + list(holder):
        if e.tag in ("{%s}path" % xp.SVG_NS, "{%s}rect" % xp.SVG_NS, "{%s}image" % xp.SVG_NS):
            (root if e in list(root) else holder).remove(e)
    xp.set_visible(group, True)
    target = [g for g in group.findall("{%s}g" % xp.SVG_NS) if xp.label(g) == round_label][0]
    for g in list(group):
        if g is not target:
            group.remove(g)
    xp.set_visible(target, True)
    return work, target


def render(work, tmpdir, name, size):
    svg = os.path.join(tmpdir, name + ".svg")
    raw = os.path.join(tmpdir, name + ".png")
    work.write(svg, xml_declaration=True, encoding="utf-8")
    subprocess.run([xp.INKSCAPE, svg, "--export-type=png", "--export-area=%g:%g:%g:%g" % xp.RENDER_AREA,
                    "--export-width=%d" % round((xp.AREA[2] - xp.AREA[0]) * size),
                    "--export-background-opacity=0", "--export-filename=" + raw], check=True,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    image = Image.open(raw).convert("RGBA")
    box = image.getchannel("A").point(lambda a: 255 if a > 2 else 0).getbbox()
    return image.crop(box), box


def main():
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    ET.register_namespace("", xp.SVG_NS)
    ET.register_namespace("inkscape", xp.INK_NS)
    tree = ET.parse(sys.argv[1])
    size = 2.0
    with tempfile.TemporaryDirectory() as tmpdir:
        work, _ = isolate(tree, "ammos", ROUND)
        live, live_box = render(work, tmpdir, "round", size)
        work, target = isolate(tree, "ammos", ROUND)
        make_fired(target)
        case, case_box = render(work, tmpdir, "case", size)
    if case_box[0] != live_box[0] or case_box[1] != live_box[1] or case_box[3] != live_box[3]:
        sys.exit("fired case does not line up with the round: %s vs %s" % (case_box, live_box))
    case.save(os.path.join(xp.OUT_TEX, TEXTURE + ".png"), optimize=True)
    # The SVG source of the case alone: the group in the round's own coordinates, in a viewBox around it.
    svg = ET.Element("{%s}svg" % xp.SVG_NS, {"viewBox": "110 70 36 112", "width": "36", "height": "112"})
    g = copy.deepcopy(target)
    g.attrib.pop("transform", None)
    svg.append(g)
    ET.ElementTree(svg).write(os.path.join(HERE, "fired_case_556.svg"), xml_declaration=True, encoding="utf-8")
    print("round", live.size, "at", live_box[:2], "-> case", case.size, "(%.1f%% of the round)" % (100.0 * case.width / live.width))


if __name__ == "__main__":
    main()
