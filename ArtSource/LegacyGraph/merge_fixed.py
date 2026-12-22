"""Merge the parts that never move of a gun that is not taken apart in the game.

    PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/merge_fixed.py <Family> [--edge PX]
    PYTHONUTF8=1 python3 -P -B ArtSource/LegacyGraph/legacy_anim.py art <Family>
    PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/merge_fixed.py <Family> --defs

First run: reads the separated drawing (<family>.svg), GraphParts, GraphWeapons and the clips, and rewrites the fixed parts
of anim_spec.json. Every shape is rendered alone and every moving part is taken through its whole movement (carrier, bolt
handle, lever, hammer, trigger, sling loops, magazine clips), with the case in the chamber and the loose rounds of the
clips. A shape that no pose shows is dropped (springs, followers, the far side). The others go into as few pictures as the
moving parts between them allow: usually one behind and one in front of the bolt. ``--edge``: overlaps smaller than this
many pixels do not force another picture.

``--defs`` after ``art``: writes the new pictures and draw order into GraphParts_<Family>.xml; everything else there stays.

A built-in magazine's Def must have a picture, so it takes the far fixed one (part "magazine"), or with ``picture`` "body"
in the spec the only fixed one, and the body's Def then holds just the moving parts. ``front_boxes`` and
``front_layer`` in the spec (M1903): the shapes of ``body`` also stand in front of the bolt inside those boxes.
Run it once on a separated drawing: a spec script (M1941 build_spec.py, Henry make_henry.py, WinM1873 finish_art.py,
wog_auto.py anim-spec) writes the separated parts again, and needs its art, its Defs and this after it.
"""
import argparse
import copy
import glob
import json
import os
import re
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from publish_textures import full_path  # noqa: E402
from svg_extract import INK_NS, INKSCAPE, q  # noqa: E402

LABEL = "{%s}label" % INK_NS
SEEN = 8        # a shape showing no more pixels than this in any pose is not seen
ROUND_EDGE = 150   # the same for the case and the loose rounds, whose way is only roughly known
LOOP_EDGE = 10     # and for the small sling loops
Image.MAX_IMAGE_PIXELS = None


def point(text):
    return tuple(float(v) for v in text.split(","))


def snake(name):
    return re.sub(r"(?<!^)(?<!_)([A-Z]|\d+$)", r"_\1", name).lower()


def solid(im):
    return np.array(im.getchannel("A") if im.mode == "RGBA" else im) > 127


class Gun:
    """The gun as the game has it: layers of its Defs, frame and clips."""

    def __init__(self, family):
        self.family = family
        self.spec_path = os.path.join(REPO, "ArtSource", family + "Vector", "anim_spec.json")
        with open(self.spec_path, encoding="utf-8") as f:
            self.spec = json.load(f)
        folder = os.path.join(REPO, self.spec["out_dir"])
        self.parts_path = os.path.join(folder, "GraphParts_%s.xml" % family)
        weapon = ET.parse(os.path.join(folder, "GraphWeapons_%s.xml" % family)).getroot()
        self.frame = next(d for d in weapon if d.tag.endswith("GraphWeaponFrameDef"))
        self.clips = ET.parse(os.path.join(folder, "Animations", "GraphAnims_%s.xml" % family)).getroot()
        self.travel = float(self.frame.findtext("carrierTravel") or 0)
        self.layers = []
        for part in ET.parse(self.parts_path).getroot():
            slot = part.findtext("slot")
            if slot == "receiver":
                self.chamber = point(part.findtext("chamberRound") or part.findtext("ejectionPort"))
            for tag in ("layers", "liftedLayers"):
                for li in part.find(tag) if part.find(tag) is not None else []:
                    tex = li.findtext("texPath")
                    self.layers.append(dict(
                        tex=tex, name=snake(tex.split("/")[-1][len("HDG_%s_" % family):]), layer=float(li.findtext("layer")),
                        motion=li.findtext("motion"), pivot=point(li.findtext("pivot")) if li.findtext("pivot") else None,
                        swing=float(li.findtext("swing") or 0), offset=point(li.findtext("offset")), size=point(li.findtext("size")),
                        slot=slot, lifted=tag == "liftedLayers"))
        self.layers.sort(key=lambda d: d["layer"])
        with open(os.path.join(REPO, "ArtSource", family + "Vector", "dimensions.json"), encoding="utf-8") as f:
            w, h = json.load(f)["canvas_px"]
        self.size = (max(w, *(int(d["offset"][0] + d["size"][0]) + 2 for d in self.layers)),
                     max(h, *(int(d["offset"][1] + d["size"][1]) + 2 for d in self.layers)))

    def picture(self, layer):
        canvas = Image.new("RGBA", self.size)
        canvas.paste(Image.open(full_path(layer["tex"])).convert("RGBA"), tuple(int(v) for v in layer["offset"]))
        return canvas

    def tracks(self, target):
        """[{channel: [(time, value)]}] of the clips that move the target."""
        out = []
        for clip in self.clips:
            t = {li.findtext("channel"): [tuple(float(v) for v in k.text.split()[:2]) for k in li.find("keys")]
                 for li in clip.iter("li") if li.findtext("target") == target and li.find("keys") is not None}
            if t:
                out.append(t)
        return out

    def way(self, target, steps):
        """(x, y, rot) of the target all through the clips, while it is visible."""
        for t in self.tracks(target):
            end = max(k[-1][0] for k in t.values())
            for x in sorted({*np.linspace(0, end, steps), *(k[0] for keys in t.values() for k in keys)}):
                at = {c: np.interp(x, *zip(*keys)) for c, keys in t.items()}
                if at.get("visible", 1) > 0.01:
                    yield at.get("x", 0), at.get("y", 0), at.get("rot", 0)

    def magazine_moves(self):
        return bool(self.tracks("slot:magazine") or self.tracks("spare:magazine"))

    def poses(self, d):
        """[(dx, dy, clockwise degrees, pivot)] a moving layer takes."""
        back = [(-self.travel * i / 12, 0, 0, None) for i in range(13)]
        turn = lambda angles: [(0, 0, a, d["pivot"]) for a in angles]
        motion = d["motion"]
        if d["slot"] == "magazine":
            centre = (d["offset"][0] + d["size"][0] / 2, d["offset"][1] + d["size"][1] / 2)
            return [(0, 0, 0, None)] + [(x, y, r, centre) for t in ("slot:magazine", "spare:magazine") for x, y, r in self.way(t, 28)]
        if motion in ("BoltCarrier", "Spring", "ChargingHandle"):
            return back
        if motion == "BoltHandle":
            return turn(d["swing"] * i / 6 for i in range(7)) + [(x, 0, d["swing"], d["pivot"]) for x, *_ in back]
        if motion == "Lever":
            return turn(d["swing"] * i / 12 for i in range(13))
        if motion == "Trigger":
            return turn((0, 4, 8, 12))
        if motion == "Hammer":   # GraphWeaponAnimator.HammerDrawAngle: 38 fallen, 0 cocked
            low = min([v for t in self.tracks("pose") for _, v in t.get("hammer", [])] + [0])
            return turn((a / 38 - 1) * (d["swing"] or 90) for a in np.linspace(low, 38, 9))
        if motion == "SlingSwivel":   # GraphSlingPhysics
            return turn(range(-72, 73, 12))
        raise SystemExit("%s: motion %s is not known here" % (d["name"], motion))


def moved(im, dx, dy, angle, pivot):
    if angle:
        im = im.rotate(-angle, center=pivot, resample=Image.BILINEAR)
    return im.transform(im.size, Image.AFFINE, (1, 0, -dx, 0, 1, -dy)) if dx or dy else im


def shape_masks(gun, work):
    """{part: [(shape id, object label, mask)]} of the drawing, every shape rendered alone (many to one tall sheet)."""
    f = gun.family.lower()
    root = ET.parse(os.path.join(REPO, "ArtSource", gun.family + "Vector", f + ".svg")).getroot()
    w, h = (int(float(v)) for v in root.get("viewBox").split()[2:])
    found = [(g.get(LABEL)[len("g_%s_" % f):], c) for g in root.iter(q("g")) if (g.get(LABEL) or "").startswith("g_%s_" % f)
             for c in g if c.get("id")]
    out = {}
    for i in range(0, len(found), 30):
        batch = found[i:i + 30]
        sheet = ET.Element(q("svg"), {"width": str(w), "height": str(h * len(batch)), "viewBox": "0 0 %d %d" % (w, h * len(batch))})
        sheet.extend(copy.deepcopy(d) for d in root.findall(q("defs")))
        for j, (_, c) in enumerate(batch):
            ET.SubElement(sheet, q("g"), {"transform": "translate(0,%d)" % (j * h)}).append(copy.deepcopy(c))
        svg, png = os.path.join(work, "sheet.svg"), os.path.join(work, "sheet.png")
        ET.ElementTree(sheet).write(svg)
        subprocess.run([INKSCAPE, svg, "--export-area-page", "--export-type=png", "--export-filename=" + png], check=True, capture_output=True)
        im = Image.open(png).convert("RGBA")
        for j, (part, c) in enumerate(batch):
            mask = Image.new("RGBA", gun.size)
            mask.paste(im.crop((0, j * h, w, j * h + h)), (0, 0))
            named = next((e.get(LABEL) for e in c.iter() if e.get(LABEL)), c.get("id"))
            out.setdefault(part, []).append((c.get("id"), named, solid(mask)))
    return out


def fixed_shapes(gun, masks):
    """The shapes of the layers that never move, bottom first."""
    boxes = gun.spec.get("front_boxes")
    out = []
    for d in gun.layers:
        if d["motion"] or d["lifted"] or (d["slot"] == "magazine" and gun.magazine_moves()):
            continue
        for sid, name, mask in masks[d["name"]]:
            m = re.match(r"kra_(\d+)_place", sid)
            s = dict(shape=int(m.group(1)) if m else None, part=d["name"], name=name, layer=d["layer"], mask=mask, slot=d["slot"], front=False)
            if boxes and d["name"] == "body":
                near = np.zeros(mask.shape, bool)
                for x0, y0, x1, y1 in boxes:
                    near[y0:y1, x0:x1] = True
                out.append(dict(s, mask=mask & near, front=True, layer=gun.spec["front_layer"]))
                s["mask"] = mask & ~near
            out.append(s)
    return sorted(out, key=lambda s: s["layer"])


def moving_parts(gun):
    """The moving layers, the case in the chamber (``~case``) and the loose rounds (``~round``), with all they pass over."""
    out = []
    lifts = any(d["lifted"] for d in gun.layers)
    for d in gun.layers:
        magazine = d["slot"] == "magazine" and gun.magazine_moves()
        if not (d["motion"] or d["lifted"] or magazine):
            continue
        im = gun.picture(d).getchannel("A")
        views = [solid(moved(im, *p)) for p in gun.poses(d)]
        gone = magazine or d["lifted"] or (lifts and d["motion"] in ("BoltCarrier", "BoltHandle"))   # not drawn in some poses
        out.append(dict(name=d["name"], layer=d["layer"], motion=d["motion"], mask=np.logical_or.reduce(views),
                        always=np.logical_and.reduce(views) & (not gone)))
    casing = point(gun.frame.findtext("casingSize") or "24,120")
    im = Image.new("L", gun.size)
    x, y = gun.chamber
    half = max(casing) / 2 + 20
    ImageDraw.Draw(im).rectangle((x - half, y - min(casing) / 2, x + half, y + min(casing) / 2), fill=255)
    out.append(dict(name="~case", layer=float(gun.frame.findtext("chamberLayer") or 10.5), motion=None, mask=solid(im)))
    rounds = gun.frame.find("loadRounds")
    if rounds is not None and len(rounds) and gun.tracks("hand:round"):
        w, h = point(rounds[0].findtext("size"))
        im = Image.new("L", gun.size)
        for x, y, r in gun.way("hand:round", 40):
            c, s = np.cos(np.radians(r)), np.sin(np.radians(r))
            ImageDraw.Draw(im).polygon([(x + a * c - b * s, y + a * s + b * c)
                                        for a, b in ((-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2))], fill=255)
        out.append(dict(name="~round", layer=float(gun.frame.findtext("loadRoundLayer") or 100), motion=None, mask=solid(im)))
    return sorted(out, key=lambda m: m["layer"])


def split(fixed, moving, edge):
    """({fixed index: picture number, 0 the farthest}, {moving index: (lowest, highest picture it may lie over)})."""
    layer = np.array([s["layer"] for s in fixed] + [-9.0])

    def top_of(which):
        top = np.full(fixed[0]["mask"].shape, -1)
        for i in which:
            top[fixed[i]["mask"]] = i
        return top

    top = top_of(range(len(fixed)))
    cover = np.full(top.shape, -1.0)
    for m in moving:
        if m["name"][0] != "~":
            cover[m["always"]] = np.maximum(cover[m["always"]], m["layer"])
    shown = np.bincount(top[(top >= 0) & (cover < layer[top])], minlength=len(fixed))
    keep = [i for i in range(len(fixed)) if shown[i] > SEEN]
    top = top_of(keep)
    # (a, b): a lies under b; a fixed shape over a moving part needs a picture above it
    under = set()
    active = []
    for j, m in enumerate(moving):
        above = m["mask"] & (top >= 0) & (layer[top] > m["layer"])
        if m["name"][0] != "~" and (m["mask"] & ~above).sum() <= SEEN:
            print("  %s is never seen: remove it from the spec by hand" % m["name"])
        active.append(j)
        least = ROUND_EDGE if m["name"][0] == "~" else min(edge, LOOP_EDGE) if m["motion"] == "SlingSwivel" else edge
        under |= {(("m", j), ("f", int(i))) for i in np.nonzero(np.bincount(top[above], minlength=len(fixed)) > least)[0]}
        open_ = m["mask"] & ~above
        under |= {(("f", i), ("m", j)) for i in keep if layer[i] < m["layer"] and (fixed[i]["mask"] & open_).sum() > least}
    for a in keep:
        for t, n in zip(*np.unique(top[fixed[a]["mask"]], return_counts=True)):
            if t > a and n > SEEN:
                under.add((("f", a), ("f", int(t))))
    for x, a in enumerate(active):
        for b in active[x + 1:]:
            if moving[a]["name"][0] == moving[b]["name"][0] == "~" or (moving[a]["mask"] & moving[b]["mask"]).sum() > edge:
                under.add((("m", a), ("m", b)))
    step = lambda a, b: 1 if a[0] == "m" and b[0] == "f" else 0
    low = {**{("f", i): 0 for i in keep}, **{("m", j): 0 for j in active}}
    while any(low[b] < low[a] + step(a, b) for a, b in under):
        for a, b in under:
            low[b] = max(low[b], low[a] + step(a, b))
    count = max(low.values())
    high = dict.fromkeys(low, count)
    while any(high[a] > high[b] - step(a, b) for a, b in under):
        for a, b in under:
            high[a] = min(high[a], high[b] - step(a, b))
    # As far forward as each shape may go, but a built-in magazine with all that lies under it as far back as it may.
    back = {("f", i) for i in keep if fixed[i]["slot"] == "magazine"}
    size = -1
    while len(back) != size:
        size = len(back)
        back |= {a for a, b in under if b in back and a[0] == "f"}
    lowest = min(high[("f", i)] for i in keep)
    at = {i: max(low[("f", i)], lowest) if ("f", i) in back else high[("f", i)] for i in keep}
    room = {}
    for j in active:
        lo = max([at[a[1]] for a, b in under if b == ("m", j) and a[0] == "f"] or [0])
        hi = min([at[b[1]] - 1 for a, b in under if a == ("m", j) and b[0] == "f"] or [count])
        assert lo <= hi, "%s fits between no two pictures" % moving[j]["name"]
        room[j] = (lo, hi)
    return at, room


def draw_order(names, moving, room):
    """{part: draw order}: the moving parts keep theirs where they can; the case and the rounds keep it always."""
    items, last = [], 0
    for j, m in enumerate(moving):
        lo, hi = room[j]
        at = min(max(last, lo), hi)
        last = max(last, at) if at >= last else last
        items.append((at, m["layer"], m["name"]))
    row = []
    for level in range(max(names) + 1):
        row += [(names[level], None)] if level in names else []
        row += [(name, value) for at, value, name in sorted(items) if at == level]
    out, last = {}, 0.0
    for i, (name, value) in enumerate(row):
        stop = min([v for n, v in row[i + 1:] if n[0] == "~"] or [1e9])
        if name[0] == "~":
            assert value >= last, "the draw order of %s does not fit: %s" % (name, row)
        elif value is None or not last <= value < stop:
            later = min([v for n, v in row[i + 1:] if v is not None and v > last] or [last + 2])
            value = (last + min(later, stop)) / 2
        last = value = round(value, 3)
        if name[0] != "~":
            out[name] = value
    return out


def merge(family, edge):
    gun = Gun(family)
    spec, old = gun.spec, gun.spec["parts"]
    with tempfile.TemporaryDirectory() as work:
        fixed = fixed_shapes(gun, shape_masks(gun, work))
    moving = moving_parts(gun)
    at, room = split(fixed, moving, edge)
    levels = sorted(set(at.values()))
    area = {v: sum(int(fixed[i]["mask"].sum()) for i in at if at[i] == v) for v in levels}
    names = {max(levels, key=area.get): "body"}
    built_in = bool(old["magazine"].get("fixed")) and not gun.magazine_moves()
    for v in levels:
        if v not in names:
            names[v] = "magazine" if built_in and "magazine" not in names.values() else "fixed_%d" % (
                1 + sum(n.startswith("fixed_") for n in names.values()))
    assert not built_in or "magazine" in names.values(), "no picture for the magazine's Def"
    fixed_names = {s["part"] for s in fixed} | {"body"}

    shapes, drawn, order, drop = {v: [] for v in levels}, {}, [], dict(spec.get("drop", {}))
    for n in dict.fromkeys(s["shape"] for s in fixed):
        own = [i for i, s in enumerate(fixed) if s["shape"] == n]
        if n is None:   # shapes drawn in (draw_kra)
            drawn = {at[i]: old[fixed[i]["part"]] for i in own if i in at}
            continue
        far = next((i for i in own if not fixed[i]["front"]), None)
        front = next((i for i in own if fixed[i]["front"]), None)
        if far in at:
            shapes[at[far]].append(n)
            order.append((far, n))
        if front in at and at.get(far) != at[front]:
            assert names[at[front]] == "body"
            order.append((front, [n]))
        if far not in at:
            drop[str(n)] = ("only its front copy is seen: " if front in at else "never seen: ") + fixed[own[0]]["name"].split("/")[-1]
    parts = {n: p for n, p in old.items() if n not in fixed_names}
    if built_in:
        parts["magazine"] = {"fixed": True, "note": "fixed in the gun, so its Def carries the far fixed picture (merge_fixed.py)"}
    for v in levels:
        extra = {k: drawn[v][k] for k in ("draw_kra", "note") if k in drawn.get(v, {})}
        if names[v] == "body":
            if extra:
                spec["body_draw_kra"] = extra["draw_kra"]
        else:
            parts.setdefault(names[v], {}).update(shapes=shapes[v], **extra)
    order = [n for _, n in sorted(order, key=lambda t: t[0])]
    if any(isinstance(n, list) for n in order) or any([n for n in order if n in g] != sorted(g) for g in shapes.values()):
        spec["shape_order"] = order
    spec["layers"] = draw_order(names, moving, room)
    rank = list(spec["layers"])
    spec["order"] = sorted(rank, key=lambda n: (spec["layers"][n], rank.index(n)))
    spec["parts"], spec["drop"] = parts, drop
    key = "g_%s_" % family.lower()
    pairs = []
    for pair in spec.get("allowGaps", []):
        a, b = ([key + n for n in names.values()] if p[len(key):] in fixed_names else [p] for p in pair)
        pairs += [[x, y] for x in a for y in b if x != y and [x, y] not in pairs and [y, x] not in pairs]
    if pairs:
        spec["allowGaps"] = pairs
    with open(gun.spec_path, "w", encoding="utf-8") as f:
        json.dump(spec, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("%s: %d fixed layers -> %d; %d shapes never seen; draw order %s" % (
        family, len({s["part"] for s in fixed}), len(levels), len(drop), spec["layers"]))


def write_defs(family):
    """New pictures and draw order in GraphParts_<Family>.xml; a removable magazine only gets its draw order."""
    with open(os.path.join(REPO, "ArtSource", family + "Vector", "anim_spec.json"), encoding="utf-8") as f:
        spec = json.load(f)
    with open(os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", family, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)["parts"]
    path = os.path.join(REPO, spec["out_dir"], "GraphParts_%s.xml" % family)
    with open(path, encoding="utf-8", newline="") as f:
        text = f.read()
    end = "\r\n" if "\r\n" in text else "\n"
    text = text.replace("\r\n", "\n")

    def layer(name, old):
        e = manifest["g_%s_%s" % (family.lower(), name)]
        rows = ["<texPath>Weapons/ModularGraph/%s/%s</texPath>" % (family, os.path.splitext(e["file"])[0]),
                "<offset>%g,%g</offset>" % (e["x"], e["y"]), "<size>%g,%g</size>" % (e["w"], e["h"]), "<layer>%g</layer>" % spec["layers"][name]]
        if name != "body" and (spec["parts"][name].get("motion") or spec["parts"][name].get("lifted")):
            rows += re.findall(r"<(?:rotation|motion|pivot|swing|travel)>[^<]*</\w+>", old[name])
        return "      <li>\n" + "".join("        %s\n" % r for r in rows) + "      </li>\n"

    shared = spec["parts"]["magazine"].get("picture")

    def block(part):
        slot = re.search(r"<slot>(\w+)</slot>", part)
        for field in ("layers", "liftedLayers") if slot else ():
            m = re.search(r"    <%s>\n(.*?)    </%s>" % (field, field), part, re.S)
            if not m:
                continue
            old = {snake(re.search(r"HDG_%s_(\w+)</texPath>" % family, li).group(1)): li for li in re.findall(r"      <li>.*?</li>", m.group(1), re.S)}
            if slot.group(1) == "magazine" and not spec["parts"]["magazine"].get("fixed"):
                new = re.sub(r"<layer>[^<]*<", "<layer>%g<" % spec["layers"]["magazine"], m.group(1))
            elif slot.group(1) == "magazine":
                new = layer(shared or "magazine", old)
            else:
                new = "".join(layer(n, old) for n in spec["order"] if n not in ("magazine", shared)
                              and bool(spec["parts"].get(n, {}).get("lifted")) == (field == "liftedLayers"))
            part = part[:m.start(1)] + new + part[m.end(1):]
        return part

    text = "".join(block(p) for p in re.split(r"(?=  <Helodrace\.ModernWar\.ModularGraph\.GraphWeaponPartDef>)", text))
    ET.fromstring(text.encode("utf-8"))
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text.replace("\n", end))
    print("%s: %s written" % (family, os.path.relpath(path, REPO)))


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("family")
    ap.add_argument("--edge", type=int, default=40)
    ap.add_argument("--defs", action="store_true")
    a = ap.parse_args()
    write_defs(a.family) if a.defs else merge(a.family, a.edge)
