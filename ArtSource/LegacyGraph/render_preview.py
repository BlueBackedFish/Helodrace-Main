"""Render a graph weapon assembled from its full-size part pictures, with the outline the game draws around it.

The parts are placed as GraphWeaponAssembly.Solve places freshly installed ones and stacked by <layer>; the outline is grown
like GraphWeaponImage.Paint does (16 px on a 1024 px map cell, so 40 px on the source canvas). One picture px is one canvas px,
2.5 times the game's resolution, with the outline as thick against the weapon as in game. Part shifts are rounded to whole px.
Covers what the previews needed: no turned sockets, no layers turned at rest, no pictures used in pieces; it stops on those.

Usage:
    python ArtSource/LegacyGraph/render_preview.py OUT.png FRAME [+PART ...] [-SLOT ...] [--background RRGGBB]
+PART puts a part in its slot (replacing the one there), -SLOT empties a slot. Example, the M8 with a holographic sight:
    ... m8.png HDG_Frame_M7 +HDG_M7_Barrel_M8 +HDG_M7_Handguard_M8 -optic_mount +HDG_AR15_Optic_EXPS3 +HDG_AR15_Magnifier_G33
"""
import glob
import math
import os
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image

from publish_textures import REPO, SCALE, full_path

OUTLINE = 16 / SCALE
MARGIN = 24


def pair(text, sep=","):
    return tuple(float(v) for v in text.split(sep))


def number(node, tag, default=0.0):
    text = node.findtext(tag)
    return default if text is None else float(text)


def load_defs():
    parts, frames = {}, {}
    for path in glob.glob(os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "*.xml")):
        for d in ET.parse(path).getroot():
            kind = d.tag.rsplit(".", 1)[-1]
            if kind == "GraphWeaponPartDef":
                parts[d.findtext("defName")] = d
            elif kind == "GraphWeaponFrameDef":
                frames[d.findtext("defName")] = d
    return parts, frames


class Link:
    def __init__(self, node):
        self.types = [node.findtext("type")] + [li.text for li in node.findall("otherRails/li")]
        self.loose = [li.text for li in node.findall("looseTypes/li")]
        self.positions = node.findtext("positions") == "true"
        self.anchor = pair(node.findtext("anchor")) if node.find("anchor") is not None else (0.0, 0.0)
        self.screws = [pair(li.text)[0] for li in node.findall("screws/li")]
        self.clamp = pair(node.findtext("clamp"), "~") if node.find("clamp") is not None else None
        self.body = pair(node.findtext("body"), "~") if node.find("body") is not None else None
        self.step = int(number(node, "defaultStep"))
        self.fixed = node.findtext("fixedStep") == "true"

    def footprint(self, pitch):
        if not self.screws or pitch <= 0:
            return 0, 0
        lo, hi = self.clamp or (min(self.screws) - pitch / 2, max(self.screws) + pitch / 2)
        rear = lambda x: math.ceil((x - self.anchor[0]) / pitch - 0.01)
        a, b = rear(lo), math.floor((hi - self.anchor[0]) / pitch + 0.01)
        return (a, b) if b >= a else (rear((lo + hi) / 2),) * 2


class Socket:
    def __init__(self, node):
        if number(node, "turn"):
            raise SystemExit("turned sockets are not supported: " + node.findtext("type"))
        self.type = node.findtext("type")
        self.point = pair(node.findtext("point"))
        self.pitch = number(node, "stepPixels")
        self.min, self.max = int(number(node, "minStep")), int(number(node, "maxStep"))
        self.angle = math.radians(number(node, "stepAngle"))
        self.track = node.findtext("railTrack")
        self.origin = int(number(node, "trackOriginStep"))
        self.capacity = int(number(node, "capacity", 1))
        self.adjustable = self.pitch > 0 and self.max > self.min
        self.rail = bool(self.track) and self.pitch > 0
        self.used = 0


class Part:
    def __init__(self, node):
        self.name, self.slot, self.node = node.findtext("defName"), node.findtext("slot"), node
        self.links = [Link(li) for li in node.findall("parents/li")]
        self.sockets = [Socket(li) for li in node.findall("sockets/li")]
        self.magnifier = node.findtext("sight/kind") == "Magnifier"
        self.shift, self.step, self.placed, self.range, self.span = (0.0, 0.0), 0, False, None, None


def carried_body(part, parts):
    spans = [(l.body[0] + s.point[0] - l.anchor[0], l.body[1] + s.point[0] - l.anchor[0])
             for p in parts for l in p.links if l.positions and l.body and not l.screws
             for s in part.sockets if s.type in l.types + l.loose]
    return (min(a for a, _ in spans), max(b for _, b in spans)) if spans else None


def try_place(part, parts, relaxed):
    """Finds the part's sockets among the placed parts and settles its shift; False while a parent is missing."""
    claims, position, position_link = [], None, None
    for link in part.links:
        on_rail = link.positions and link.screws
        found = []
        for types in (link.types, link.loose):
            for provider in parts:
                for s in provider.sockets if provider.placed else ():
                    if s.type in types and (s.rail and link.screws or s.used + claims.count(s) < s.capacity):
                        found.append((types.index(s.type), provider, s))
        if on_rail:
            found = sorted((f for f in found if relaxed or f[0] == 0), key=lambda f: f[0])
        if not found:
            return False
        if not link.positions:
            claims.append(found[0][2])
            continue
        body = [b for b in (link.body, carried_body(part, parts)) if b] if link.screws else []
        for _, provider, s in found if on_rail else found[:1]:
            step = choose_step(part, parts, link, provider, s, body)
            if step is not None:
                position, position_link = (provider, s, step), link
                if not on_rail:
                    claims.append(s)
                break
        else:
            return False
    if position:
        provider, s, part.step = position
        part.shift = tuple(provider.shift[i] + s.point[i] - position_link.anchor[i]
                           + part.step * s.pitch * (math.cos(s.angle), math.sin(s.angle))[i] for i in (0, 1))
    for s in claims:
        s.used += 1
    part.placed = True
    return True


def choose_step(part, parts, link, provider, s, body):
    if not s.adjustable:
        return 0
    lo, hi = link.footprint(s.pitch)
    first, last = s.min - lo, s.max - hi
    if link.fixed:
        first, last = max(first, link.step), min(last, link.step)
    if first > last:
        return None
    wanted = min(max(link.step, first), last)
    if not s.rail:
        return wanted
    x = provider.shift[0] + s.point[0] - link.anchor[0]
    order = [wanted]
    for d in range(1, last - first + 1):
        order += [wanted - d, wanted + d] if part.magnifier else [wanted + d, wanted - d]
    for step in order:
        if not first <= step <= last:
            continue
        slots = (s.track, s.origin + step + lo, s.origin + step + hi)
        span = (x + step * s.pitch + min(b[0] for b in body), x + step * s.pitch + max(b[1] for b in body)) if body else None
        if not any(p.range and clash(slots, span, p.range, p.span) for p in parts):
            part.range, part.span = slots, span
            return step
    return None


def clash(a, span_a, b, span_b):
    if a[0] == b[0] and a[1] <= b[2] and b[1] <= a[2]:
        return True
    return bool(span_a and span_b and a[0].rsplit("_", 1)[-1] == b[0].rsplit("_", 1)[-1]
                and span_a[0] < span_b[1] - 0.5 and span_b[0] < span_a[1] - 0.5)


def solve(parts):
    for relaxed in (False, True):
        changed = True
        while changed:
            changed = False
            for part in parts:
                if not part.placed and try_place(part, parts, relaxed):
                    changed = True
    lost = [p.name for p in parts if not p.placed]
    if lost:
        raise SystemExit("no place for: " + ", ".join(lost))


def outline(alpha, radius):
    """Opacity of the black grown around the half-opaque pixels, by the game's chamfer 3-4 distance."""
    h, w = alpha.shape
    solid, columns = alpha >= 128, np.arange(w)
    before = np.maximum.accumulate(np.where(solid, columns, -10 ** 6), axis=1)
    after = np.minimum.accumulate(np.where(solid, columns, 10 ** 6)[:, ::-1], axis=1)[:, ::-1]
    row = np.minimum(columns - before, after - columns).astype(float)
    best = np.full((h, w), 1e6)
    reach = int(radius) + 2
    for dy in range(-reach, reach + 1):
        source = row[max(0, dy):h + min(0, dy)]
        target = best[max(0, -dy):h + min(0, -dy)]
        np.minimum(target, np.maximum(source, abs(dy)) + np.minimum(source, abs(dy)) / 3, out=target)
    return np.clip(radius + 0.5 - best, 0, 1)


def render(parts):
    layers = []
    for part in parts:
        if part.node.findtext("hideOnWeapon") == "true":
            continue
        for li in part.node.findall("layers/li"):
            if number(li, "rotation") or li.find("sourceRect") is not None:
                raise SystemExit("unsupported layer: " + li.findtext("texPath"))
            offset, size = pair(li.findtext("offset")), pair(li.findtext("size"))
            layers.append((number(li, "layer"), li.findtext("texPath"), number(li, "shade", 1.0),
                           round(offset[0] + part.shift[0]), round(offset[1] + part.shift[1]), round(size[0]), round(size[1])))
    layers.sort(key=lambda l: l[0])
    pad = math.ceil(OUTLINE) + MARGIN
    left, top = min(l[3] for l in layers) - pad, min(l[4] for l in layers) - pad
    right, bottom = max(l[3] + l[5] for l in layers) + pad, max(l[4] + l[6] for l in layers) + pad
    canvas = Image.new("RGBA", (right - left, bottom - top), (0, 0, 0, 0))
    for _, tex, shade, x, y, w, h in layers:
        image = Image.open(full_path(tex)).convert("RGBA")
        if image.size != (w, h):
            image = image.resize((w, h), Image.LANCZOS)
        if shade != 1:
            pixels = np.asarray(image).astype(float)
            pixels[..., :3] *= shade
            image = Image.fromarray(np.uint8(np.clip(pixels, 0, 255)))
        canvas.alpha_composite(image, (x - left, y - top))
    grown = outline(np.asarray(canvas)[..., 3], OUTLINE)
    black = np.zeros((*grown.shape, 4), np.uint8)
    black[..., 3] = np.rint(grown * 255)
    result = Image.fromarray(black)
    result.alpha_composite(canvas)
    return result


def main():
    args = sys.argv[1:]
    background = None
    if "--background" in args:
        i = args.index("--background")
        background = "#" + args[i + 1]
        del args[i:i + 2]
    out, frame, changes = args[0], args[1], args[2:]
    defs, frames = load_defs()
    names = [li.text for li in frames[frame].findall("defaultParts/li")]
    for change in changes:
        slot = change[1:] if change[0] == "-" else defs[change[1:]].findtext("slot")
        names = [n for n in names if defs[n].findtext("slot") != slot]
        if change[0] == "+":
            names.append(change[1:])
    # A part whose mount was taken off has nothing left to sit on; solve() names it.
    parts = [Part(defs[n]) for n in names]
    solve(parts)
    image = render(parts)
    if background:
        ground = Image.new("RGBA", image.size, background)
        ground.alpha_composite(image)
        image = ground.convert("RGB")
    os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
    image.save(out, optimize=True)
    print(out, image.size, {p.name: p.step for p in parts if p.step})


if __name__ == "__main__":
    main()
