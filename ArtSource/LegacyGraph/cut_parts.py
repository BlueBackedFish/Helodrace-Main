"""Cut the pictures of a gun that is not taken apart in the game down to what is seen, pixel by pixel.

    PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/cut_parts.py <Family> --take    after its art and Defs were made anew
    PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/cut_parts.py <Family>           again, from the kept uncut pictures

``--take`` keeps the uncut pictures and their places (layers.json) in ArtSource/<Family>Vector/parts, the source of every
later run. The cut pictures go to Textures, their places to GraphParts_<Family>.xml.

* A fixed pixel is only ever seen in the topmost fixed picture, so the fixed parts are one flat picture. It is cut in two:
  the pixels the bolt and the like are seen in front of (back), and all others (front). Three only where two do not do.
* What moves is taken through its whole movement (merge_fixed.Gun.poses). Pixels of it no pose shows are cut away, and
  parts that move together become one picture. A magazine that comes out is left whole.
* Where a fixed pixel would have to lie both over and under what moves, the pixels of the moving part that would show
  wrongly are cut, or the pixel goes where it is wrong less. ``error`` in the output is that rest; parts are only joined
  while it stays under LIMIT.
* Sling loops of the same shape use one picture.

The cut follows the clips: after a clip moves a magazine or a loose round along another way, run it again.
"""
import argparse
import glob
import itertools
import json
import os
import re
import shutil
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
import merge_fixed as mf  # noqa: E402

LIMIT = 50       # pixels that may be wrong in the worst pose (patches at least 3 px wide, colour off by more than SHADE)
SHADE = 8
SPECK = 12       # a patch of a moving part that shows no more pixels than this is not worth a picture reaching there
MARGIN = 3       # px kept past a cut under what covers it, so that no seam shows when the picture is drawn smaller
REST = 10        # the gun at rest counts as this many poses
ROUGH = 150      # px the case and the loose rounds may be wrong: their way is only roughly known
WAYS = {"BoltCarrier", "BoltHandle", "Lever", "Trigger", "Hammer", "SlingSwivel"}
CLIPS = {"M1D": "M1Rifle"}          # family whose clips and magazine the gun uses
NAMESPACE = "Helodrace.ModernWar.ModularGraph."


def grow(mask, px):
    for _ in range(px):
        out = mask.copy()
        out[1:] |= mask[:-1]
        out[:-1] |= mask[1:]
        out[:, 1:] |= mask[:, :-1]
        out[:, :-1] |= mask[:, 1:]
        mask = out
    return mask


def thick(mask):
    return mask[1:-1, 1:-1] & mask[:-2, 1:-1] & mask[2:, 1:-1] & mask[1:-1, :-2] & mask[1:-1, 2:]


def specks(mask):
    """The mask without its patches of SPECK pixels or less."""
    out = mask.copy()
    left = mask.copy()
    ys, xs = np.nonzero(mask)
    h, w = mask.shape
    for y, x in zip(ys, xs):
        if not left[y, x]:
            continue
        left[y, x] = False
        patch, k = [(y, x)], 0
        while k < len(patch):
            cy, cx = patch[k]
            k += 1
            for ny, nx in ((cy + a, cx + b) for a in (-1, 0, 1) for b in (-1, 0, 1)):
                if 0 <= ny < h and 0 <= nx < w and left[ny, nx]:
                    left[ny, nx] = False
                    patch.append((ny, nx))
        if len(patch) <= SPECK:
            for c in patch:
                out[c] = False
    return out


class Gun(mf.Gun):
    def __init__(self, family):
        self.family = family
        self.dir = os.path.join(REPO, "ArtSource", family + "Vector")
        self.parts_dir = os.path.join(self.dir, "parts")
        self.parts_path = glob.glob(os.path.join(REPO, "Defs", "*", "ModularGraph", "GraphParts_%s.xml" % family))[0]
        folder = os.path.dirname(self.parts_path)
        root = ET.parse(os.path.join(folder, "GraphWeapons_%s.xml" % family)).getroot()
        self.frame = next(d for d in root if d.tag == NAMESPACE + "GraphWeaponFrameDef")
        self.clips = ET.parse(os.path.join(folder, "Animations", "GraphAnims_%s.xml" % CLIPS.get(family, family))).getroot()
        self.travel = float(self.frame.findtext("carrierTravel") or 0)
        receiver = next(p for p in ET.parse(self.parts_path).getroot() if p.findtext("slot") == "receiver")
        self.chamber = mf.point(receiver.findtext("chamberRound") or receiver.findtext("ejectionPort"))
        self.tex_dir = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", family)

    def take(self):
        """Keep the pictures of the Defs as the uncut source."""
        with open(os.path.join(self.tex_dir, "manifest.json"), encoding="utf-8") as f:
            assert "cut_parts.py" not in f.read(), "%s is cut already: make its art and Defs anew first" % self.family
        rows = []
        os.makedirs(self.parts_dir, exist_ok=True)
        for part in ET.parse(self.parts_path).getroot():
            for tag in ("layers", "liftedLayers"):
                for li in part.find(tag) if part.find(tag) is not None else []:
                    tex = li.findtext("texPath")
                    row = {"file": tex.split("/")[-1] + ".png", "slot": part.findtext("slot"), "lifted": tag == "liftedLayers",
                           "offset": [float(v) for v in mf.point(li.findtext("offset"))], "layer": float(li.findtext("layer"))}
                    if li.findtext("motion"):
                        row["motion"] = li.findtext("motion")
                        row["pivot"] = mf.point(li.findtext("pivot")) if li.findtext("pivot") else None
                        row["swing"] = float(li.findtext("swing") or 0)
                    shutil.copyfile(os.path.join(REPO, "Textures", tex + ".png"), os.path.join(self.parts_dir, row["file"]))
                    rows.append(row)
        shutil.copyfile(os.path.join(self.tex_dir, "manifest.json"), os.path.join(self.parts_dir, "manifest.json"))
        with open(os.path.join(self.tex_dir, "manifest.json"), encoding="utf-8") as f:
            for e in json.load(f)["parts"].values():    # check_art.py reads all of them
                shutil.copyfile(os.path.join(self.tex_dir, e["file"]), os.path.join(self.parts_dir, e["file"]))
        with open(os.path.join(self.parts_dir, "layers.json"), "w", encoding="utf-8", newline="\n") as f:
            f.write("[\n" + ",\n".join("  " + json.dumps(r) for r in rows) + "\n]\n")

    def load(self):
        rows = []
        for family in dict.fromkeys((self.family, CLIPS.get(self.family, self.family))):    # another gun's: its magazine only
            folder = os.path.join(REPO, "ArtSource", family + "Vector", "parts")
            with open(os.path.join(folder, "layers.json"), encoding="utf-8") as f:
                rows += [dict(r, file=os.path.join(folder, r["file"])) for r in json.load(f) if family == self.family or r["slot"] == "magazine"]
        self.layers = []
        for r in rows:
            im = Image.open(r["file"]).convert("RGBA")
            stem = os.path.basename(r["file"])[:-4]
            self.layers.append(dict(
                stem=stem, name=mf.snake(re.sub(r"^HDG_[^_]+_", "", stem)), layer=r["layer"], motion=r.get("motion"), slot=r["slot"], lifted=r["lifted"],
                pivot=tuple(r["pivot"]) if r.get("pivot") else None, swing=r.get("swing", 0), offset=tuple(r["offset"]), size=im.size, im=im))
        self.layers.sort(key=lambda d: d["layer"])
        self.size = tuple(max(int(d["offset"][i] + d["size"][i]) + 2 for d in self.layers) for i in (0, 1))

    def picture(self, d):
        canvas = Image.new("RGBA", self.size)
        canvas.paste(d["im"], tuple(int(v) for v in d["offset"]))
        return canvas


class Item:
    """Parts that move together: their pictures, and for every pose the pixel of them that lies on each canvas pixel."""

    def __init__(self, gun, members, still):
        self.members = members
        self.name = min((d["name"] for d in members), key=len)
        self.layer = max(d["layer"] for d in members)
        self.whole = members[0]["slot"] == "magazine"
        self.rough = False
        w, h = gun.size
        self.rgba = [np.array(gun.picture(d)) for d in members]
        solid = np.logical_or.reduce([a[..., 3] > 127 for a in self.rgba])
        ys, xs = np.nonzero(solid)
        self.views = []         # (canvas pixels, pixels of the picture), flat indices
        for dx, dy, angle, pivot in gun.poses(members[0]):
            dx, dy = round(dx), round(dy)
            if angle:
                c, s = np.cos(np.radians(angle)), np.sin(np.radians(angle))
                px, py = pivot
                cx = (xs - px) * c - (ys - py) * s + px + dx
                cy = (xs - px) * s + (ys - py) * c + py + dy
                gx, gy = np.meshgrid(np.arange(max(0, int(cx.min())), min(w, int(cx.max()) + 2)),
                                     np.arange(max(0, int(cy.min())), min(h, int(cy.max()) + 2)))
                ux, uy = gx - dx - px, gy - dy - py
                qx, qy = np.rint(ux * c + uy * s + px).astype(int), np.rint(-ux * s + uy * c + py).astype(int)
            else:
                gx, gy, qx, qy = xs + dx, ys + dy, xs, ys
            ok = (gx >= 0) & (gx < w) & (gy >= 0) & (gy < h) & (qx >= 0) & (qx < w) & (qy >= 0) & (qy < h)
            p, q = gy[ok] * w + gx[ok], qy[ok] * w + qx[ok]
            ok = solid.ravel()[q]
            self.views.append((p[ok], q[ok]))
        self.trim(still)

    def trim(self, still):
        """Cut the pixels no pose shows; ``over`` and ``under`` tell for the rest where they lie against the fixed picture."""
        level = still.level.ravel()
        n, k = level.size, len(self.members)
        seen = np.zeros((k, n), bool)
        for p, q in self.views:
            free = np.ones(p.size, bool)
            for i in reversed(range(k)):
                a = self.rgba[i][..., 3].ravel()[q] > 127
                over = a & free & (level[p] < self.members[i]["layer"])
                seen[i][q[over]] = True
                free &= ~over
        shape = still.level.shape
        seen = [specks(s.reshape(shape)) for s in seen]
        self.kept = [np.ones(shape, bool) if self.whole else grow(s, MARGIN) for s in seen]
        self.seen = seen
        self.settle(still)

    def settle(self, still):
        """The joined picture (``top``: which member each pixel shows) and per pose what of it is seen and what hidden."""
        self.flat = np.zeros(still.rgba.shape, np.uint8)
        layer = np.full(still.level.shape, -9.0)
        for d, a, keep in zip(self.members, self.rgba, self.kept):
            use = keep & (a[..., 3] > 127)
            self.flat[use] = a[use]
            layer[use] = d["layer"]
        level = still.level.ravel()
        self.over, self.under, self.bare = [], [], []
        for p, q in self.views:
            on = layer.ravel()[q] > -9
            p, q = p[on], q[on]
            hit = level[p] > -9
            above = layer.ravel()[q] > level[p]
            self.over.append((p[hit & above], q[hit & above]))
            self.under.append((p[hit & ~above], q[hit & ~above]))
            self.bare.append(q[~hit])
        n = level.size
        self.A, self.U = np.zeros(n, bool), np.zeros(n, bool)
        for p, _ in self.over:
            self.A[p] = True
        for p, _ in self.under:
            self.U[p] = True

    def picture(self):
        """The joined picture with its soft edge."""
        out = Image.new("RGBA", (self.flat.shape[1], self.flat.shape[0]))
        for a, keep in zip(self.rgba, self.kept):
            a = a.copy()
            soft = (a[..., 3] > 0) & (a[..., 3] <= 127)
            a[~(keep | (soft & grow(keep, 1)))] = 0
            out.alpha_composite(Image.fromarray(a))
        return out


class Rough:
    """The case in the chamber (~case) and the loose rounds (~round)."""

    def __init__(self, m, still):
        self.name, self.layer, self.rough, self.members = m["name"], m["layer"], True, []
        mask = m["mask"] & (still.level > -9)
        self.A, self.U = (mask & (still.level < self.layer)).ravel(), (mask & (still.level > self.layer)).ravel()
        self.over = self.under = []


class Still:
    """The fixed parts as one flat picture, with the draw order of the topmost part of every pixel."""

    def __init__(self, gun, fixed):
        canvas = Image.new("RGBA", gun.size)
        self.level = np.full(gun.size[::-1], -9.0)
        for d in fixed:
            im = gun.picture(d)
            canvas.alpha_composite(im)
            self.level[mf.solid(im)] = d["layer"]
        self.rgba = np.array(canvas)
        self.names = [d["name"] for d in fixed]


def off(a, b):
    """How far two colours lie apart, 0 within SHADE."""
    d = np.abs(a[..., :3].astype(int) - b[..., :3]).max(-1)
    return np.where(d > SHADE, d, 0)


def places(items, still, count):
    """The best place of every item among ``count`` pictures: 0 behind all of them, ``count`` in front of all."""
    n = len(items)
    bits = np.zeros(still.level.size, np.int64)
    for i, it in enumerate(items):
        bits |= (it.A.astype(np.int64) << i) | (it.U.astype(np.int64) << (n + i))
    kinds, pixels = np.unique(bits[bits > 0], return_counts=True)
    A = np.array([[(k >> i) & 1 for i in range(n)] for k in kinds], bool)
    U = np.array([[(k >> (n + i)) & 1 for i in range(n)] for k in kinds], bool)
    pairs = [(i, j) for i in range(n) for j in range(n) if items[i].layer < items[j].layer
             and ((items[i].A | items[i].U) & (items[j].A | items[j].U)).sum() > (ROUGH if items[i].rough or items[j].rough else mf.LOOP_EDGE)]
    top = still.level.max()
    best = None
    for at in itertools.product(range(count + 1), repeat=n):
        if any(at[i] > at[j] for i, j in pairs) or any(it.rough and it.A.any() and not a for it, a in zip(items, at)):
            continue
        at = np.array(at)
        fits = [~(A & (at <= k)).any(1) & ~(U & (at > k)).any(1) for k in range(count)]
        wrong = pixels[~np.logical_or.reduce(fits)].sum()
        moved = sum((a == count) != (it.layer > top) for a, it in zip(at, items)) + sum(at == 0) / 100
        key = (wrong // 20, moved, pixels[fits[0] & ~fits[-1]].sum())
        if best is None or key < best[0]:
            best = (key, at)
    return best[1]


def assign(items, still, at, count):
    """The picture each fixed pixel goes to; cuts the pixels of the moving parts that would show wrongly over the back one."""
    n = still.level.size
    fixed = still.rgba.reshape(-1, 4)
    colour = lambda it, p, q: 1 + off(it.flat.reshape(-1, 4)[q], fixed[p])
    for turn in (0, 1):
        wrong = np.zeros((count, n))
        for it, a in zip(items, at):
            for k in range(count):
                if it.rough:
                    wrong[k] += it.A if a <= k else it.U
                    continue
                for pose, (p, q) in enumerate(it.over if a <= k else it.under):
                    np.add.at(wrong[k], p, colour(it, p, q) * (1 if pose else REST))
        if turn or count > 2:
            break
        clash = wrong.min(0) > 0
        for it, a in zip(items, at):
            if it.rough or it.whole or a != 1 or not clash.any():
                continue
            gain, loss = np.zeros(n), np.zeros(n)
            for pose, ((p, q), (po, qo), qb) in enumerate(zip(it.under, it.over, it.bare)):
                weight = 1 if pose else REST
                c = clash[p]
                np.add.at(gain, q[c], colour(it, p[c], q[c]) * weight)
                np.add.at(loss, qo, colour(it, po, qo) * weight)
                np.add.at(loss, qb, 200 * weight)
            cut = ((gain > 0) & (loss < gain)).reshape(still.level.shape)
            if cut.any():
                it.kept = [k & ~cut for k in it.kept]
                it.settle(still)
    # as far forward as costs nothing
    return (count - 1 - wrong[::-1].argmin(0)).reshape(still.level.shape)


def error(items, still, at, level_of):
    """Wrong pixels of the worst pose of every item, in patches at least 3 px wide."""
    worst = 0
    fixed, picture = still.rgba.reshape(-1, 4), level_of.ravel()
    level = still.level.ravel()
    for it, a in zip(items, at):
        if it.rough:
            continue
        for p, q in it.views:
            was, now = fixed[p].copy(), fixed[p].copy()
            for i, d in enumerate(it.members):
                c = it.rgba[i].reshape(-1, 4)[q]
                on = (c[:, 3] > 127) & (d["layer"] > level[p])
                was[on] = c[on]
            c = it.flat.reshape(-1, 4)[q]
            on = (c[:, 3] > 127) & ((level[p] == -9) | (a > picture[p]))
            now[on] = c[on]
            bad = np.zeros(level.size, bool)
            bad[p[(off(was, now) > 0) | (np.abs(was[:, 3].astype(int) - now[:, 3]) > 127)]] = True
            worst = max(worst, int(thick(bad.reshape(still.level.shape)).sum()))
    return worst


def solve(gun):
    away = gun.magazine_moves()
    fixed = [d for d in gun.layers if not (d["motion"] or d["lifted"] or (d["slot"] == "magazine" and away))]
    still = Still(gun, fixed)
    groups = {}
    for d in gun.layers:
        if d not in fixed:
            key = (d["motion"], d["pivot"], d["swing"], d["lifted"], d["slot"], d["name"] if d["slot"] == "magazine" else "")
            groups.setdefault(key, []).append(d)
    gun.layers = fixed + [d for g in groups.values() for d in g]
    rough = [Rough(m, still) for m in mf.moving_parts(GunView(gun)) if m["name"][0] == "~"]
    ways = []       # every way to join the parts that move together, fewest pictures first
    for g in groups.values():
        ways.append([w for w in splits(g)])
    best = None
    tries = [(n, c) for n in range(2, min(3, max(2, len(fixed))) + 1) for c in itertools.product(*ways)]
    for pictures, choice in sorted(tries, key=lambda t: (t[0] + sum(len(w) for w in t[1]), t[0])):
        items = [Item(gun, m, still) for w in choice for m in w] + rough
        items = sorted([i for i in items if i.rough or any(s.any() for s in i.seen)], key=lambda i: i.layer)
        at = places(items, still, pictures)
        back = assign(items, still, at, pictures)
        e = error(items, still, at, back)
        count = sum(not i.rough for i in items)
        print("  %d fixed and %d moving pictures (%s): error %d" % (pictures, count, ", ".join("+".join(d["name"] for d in i.members) for i in items if len(i.members) > 1) or "none joined", e))
        if best is None or (e <= LIMIT < best[0]) or (best[0] > LIMIT and e < best[0]):
            best = (e, items, at, back, pictures)
        if e <= LIMIT:
            break
    return (still, fixed) + best


def splits(group):
    """All ways to split a group in runs of the draw order."""
    n = len(group)
    for cuts in itertools.product((0, 1), repeat=n - 1):
        out = [[group[0]]]
        for d, c in zip(group[1:], cuts):
            if c:
                out.append([d])
            else:
                out[-1].append(d)
        yield out


class GunView:
    """The gun as merge_fixed.moving_parts reads it, for the case and the rounds only."""

    def __init__(self, gun):
        self.__dict__.update(gun.__dict__)
        self.layers = []
        self.tracks, self.way, self.magazine_moves = gun.tracks, gun.way, gun.magazine_moves


def numbers(items, at, pictures):
    """[(item or picture name, draw order)] from the bottom up; the case and the rounds keep theirs, the others where they can."""
    row = []
    for place in range(len(pictures) + 1):
        row += [(i, i.layer) for i, a in zip(items, at) if a == place]
        if place < len(pictures):
            row.append(pictures[place])
    out, last = [], 0.0
    for k, (who, value) in enumerate(row):
        rest = row[k + 1:]
        stop = min([v for w, v in rest if getattr(w, "rough", False)] or [1e9])
        if getattr(who, "rough", False):
            assert value >= last, "the draw order of %s does not fit" % who.name
        elif not last <= value < stop or (value == last and out and isinstance(who, str)):
            later = min([v for w, v in rest if v > last] or [last + 2])
            value = (last + min(later, stop)) / 2
        last = value = round(value, 3)
        out.append((who, value))
    return out


def same_loop(loop, im, arm):
    """Whether two sling loops are one shape and colour, give or take a pixel at the edge."""
    _, other, other_arm = loop
    if abs(other.width - im.width) > 1 or abs(other.height - im.height) > 1 or max(abs(other_arm[k] - arm[k]) for k in (0, 1)) > 1:
        return False
    w, h = min(other.width, im.width), min(other.height, im.height)
    a, b = (np.array(i.crop((0, 0, w, h))) for i in (other, im))
    return thick(((a[..., 3] > 127) & (b[..., 3] > 127)) & (off(a, b) > 0)).sum() == 0


def crop(im):
    box = im.getchannel("A").getbbox()
    return im.crop(box), box[:2]


def number(v):
    return "%g" % round(v, 2)


def cut(family):
    gun = Gun(family)
    gun.load()
    before = sum(d["size"][0] * d["size"][1] for d in gun.layers)
    print("%s: %d pictures" % (family, len({d["stem"] for d in gun.layers})))
    still, fixed, err, items, at, level_of, count = solve(gun)
    # the farthest picture is the built-in magazine's where there is one; the last is the body
    named = lambda name: next((d for d in fixed if d["name"] == name), None)
    body = named("body") or dict(fixed[-1], name="body", stem="HDG_%s_Body" % family)
    far = next((d for d in fixed if d["slot"] == "magazine"), None) or named("receiver_inner") or next(d for d in fixed if d is not body)
    far = dict(far, stem="HDG_%s_%s" % (family, far["stem"].split("_")[-1]), layer=fixed[0]["layer"] if count == 2 else far["layer"])
    base = [far] + [d for d in fixed if d["name"] not in (far["name"], "body")][:count - 2] + [body]
    solid = still.level > -9
    edge = (still.rgba[..., 3] > 0) & ~solid
    made = {}
    taken = np.zeros(solid.shape, bool)
    for k in reversed(range(count)):
        own = solid & (level_of == k)
        use = own | (edge & grow(own, 2) & ~taken)
        if k < count - 1:       # under what covers it, so that no seam opens
            use |= grow(own, MARGIN) & solid & (level_of > k)
        if k == 0:
            use |= edge & ~taken
        taken |= use & edge
        a = still.rgba.copy()
        a[~use] = 0
        made[base[k]["name"]] = (base[k], crop(Image.fromarray(a)))
    rows = []       # (slot, lifted, xml)
    keys = {}
    pictures = {}
    order = numbers(items, at, [(d["name"], d["layer"]) for d in base])
    loops = []
    for who, value in order:
        if getattr(who, "rough", False):
            continue
        if isinstance(who, str):
            d, (im, place) = made[who]
            pivot = None
        else:
            d = min(who.members, key=lambda m: len(m["name"]))
            pivot = d["pivot"]
            if who.whole:
                im, place = d["im"], d["offset"]
            else:
                im, place = crop(who.picture())
        stem = d["stem"]
        if d["motion"] == "SlingSwivel":    # the same loop again: the first one's picture, hung from this one's hinge
            arm = (pivot[0] - place[0], pivot[1] - place[1])
            twin = next((t for t in loops if same_loop(t, im, arm)), None)
            if twin:
                stem, im = twin[0], twin[1]
                pivot = tuple(p + q for p, q in zip(place, twin[2]))
            else:
                loops.append((stem, im, arm))
        pictures[stem] = im
        own = stem.startswith("HDG_%s_" % family)
        if own:
            keys["g_%s_%s" % (family.lower(), d["name"])] = {"file": stem + ".png", "x": int(place[0]), "y": int(place[1]), "w": im.width, "h": im.height,
                                                              "method": "W", "notes": "cut_parts.py"}
        lines = ["<texPath>Weapons/ModularGraph/%s/%s</texPath>" % (stem.split("_")[1], stem), "<offset>%s,%s</offset>" % tuple(number(v) for v in place),
                 "<size>%d,%d</size>" % im.size, "<layer>%g</layer>" % value]
        if d["motion"]:
            lines.append("<motion>%s</motion>" % d["motion"])
            if pivot:
                lines.append("<pivot>%s,%s</pivot>" % tuple(number(v) for v in pivot))
            if d["swing"]:
                lines.append("<swing>%g</swing>" % d["swing"])
        rows.append((d["slot"], d["lifted"], "      <li>\n" + "".join("        %s\n" % s for s in lines) + "      </li>\n", d))
    write(gun, rows, pictures, keys)
    for stem, im in pictures.items():
        print("    %-34s %5d x %-4d" % (stem, *im.size))
    after = sum(im.width * im.height for im in pictures.values())
    print("%s: %d -> %d pictures, %.2f -> %.2f Mpx, error %d; %s" % (
        family, len({d["stem"] for d in gun.layers}), len(pictures), before / 1e6, after / 1e6, err,
        ", ".join("%s %g" % (w if isinstance(w, str) else w.name, v) for w, v in order)))


def write(gun, rows, pictures, keys):
    family = gun.family
    own = {s for s in pictures if s.startswith("HDG_%s_" % family)}
    with open(os.path.join(gun.parts_dir, "layers.json"), encoding="utf-8") as f:
        source = {os.path.basename(r["file"])[:-4] for r in json.load(f)}
    for stem in {s for s in source if s.startswith("HDG_%s_" % family)} - own:
        path = os.path.join(gun.tex_dir, stem + ".png")
        if os.path.exists(path):
            os.remove(path)
    for stem in own:
        pictures[stem].save(os.path.join(gun.tex_dir, stem + ".png"), optimize=True)
    for stem in set(pictures) - own:    # another gun's picture (the M1D's from the M1): the same cut there
        path = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", stem.split("_")[1], stem + ".png")
        assert np.array_equal(np.array(Image.open(path).convert("RGBA")), np.array(pictures[stem])), "%s is cut otherwise in its own gun" % stem
    path = os.path.join(gun.tex_dir, "manifest.json")
    with open(os.path.join(gun.parts_dir, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    manifest["parts"] = keys
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")
    with open(gun.parts_path, encoding="utf-8", newline="") as f:
        text = f.read()
    end = "\r\n" if "\r\n" in text else "\n"
    text = text.replace("\r\n", "\n")

    def block(part):
        slot = re.search(r"<slot>(\w+)</slot>", part)
        for tag in ("layers", "liftedLayers"):
            m = slot and re.search(r"    <%s>\n(.*?)    </%s>" % (tag, tag), part, re.S)
            if m:
                mine = [(r, d) for s, lifted, r, d in rows if s == slot.group(1) and lifted == (tag == "liftedLayers")]
                if slot.group(1) == "magazine" and gun.magazine_moves():    # stays whole: only its draw order
                    new = m.group(1)
                    for r, d in mine:
                        layer = re.search(r"<layer>[^<]*", r).group(0)
                        new = re.sub(r"(%s</texPath>.*?)<layer>[^<]*" % d["stem"], lambda k: k.group(1) + layer, new, count=1, flags=re.S)
                else:
                    new = "".join(r for r, _ in mine)
                part = part[:m.start(1)] + new + part[m.end(1):]
        return part

    text = "".join(block(p) for p in re.split(r"(?=  <%sGraphWeaponPartDef>)" % re.escape(NAMESPACE), text))
    ET.fromstring(text.encode("utf-8"))
    with open(gun.parts_path, "w", encoding="utf-8", newline="") as f:
        f.write(text.replace("\n", end))


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("family")
    ap.add_argument("--take", action="store_true", help="keep the present pictures as the uncut source first")
    args = ap.parse_args()
    if args.take:
        Gun(args.family).take()
    cut(args.family)
