"""Draw the M32A1's reload clip as the game places it: python -P ArtSource/M32Vector/preview.py <out.png> [grenade projectile]

Reads the written Defs (layers, lifted layers, slot visibility, the whole gun's tilt, the loose grenade) and the full-size pictures."""
import math
import os
import sys
import xml.etree.ElementTree as ET

from PIL import Image, ImageDraw

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
D = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")
FULL = os.path.join(REPO, "ArtSource", "FullTextures")
pair = lambda t: tuple(float(v) for v in t.split(","))
parts = ET.parse(os.path.join(D, "GraphParts_M32.xml")).getroot()
frame = [n for n in ET.parse(os.path.join(D, "GraphWeapons_M32.xml")).getroot() if n.tag.endswith("FrameDef")][0]
clip = ET.parse(os.path.join(D, "Animations", "GraphAnims_M32.xml")).getroot()[0]
SHAPES = {"EaseIn": lambda x: x * x, "EaseOut": lambda x: 1 - (1 - x) ** 2, "EaseInOut": lambda x: x * x * (3 - 2 * x)}
tracks = {(t.findtext("target"), t.findtext("channel")): [k.text.split() for k in t.find("keys")] for t in clip.find("tracks")}


def sample(target, channel, time, default=0.0):
    keys = tracks.get((target, channel))
    if not keys:
        return default
    keys = [(float(k[0]), float(k[1]), k[2] if len(k) > 2 else "") for k in keys]
    if time <= keys[0][0]:
        return keys[0][1]
    for (t0, v0, e), (t1, v1, _) in zip(keys, keys[1:]):
        if time < t1:
            return v0 if e == "Step" else v0 + (v1 - v0) * SHAPES.get(e, lambda x: x)((time - t0) / (t1 - t0))
    return keys[-1][1]


def draw(time, projectile="HD_40mmM381HE_Proj", size=(2150, 1000), move=(130, 130)):
    placed = []
    for p in parts:
        if sample("slot:" + p.findtext("slot"), "visible", time, 1.0) < .5:
            continue
        lifted = p.find("liftedLayers") is not None and sample("pose", "lift", time) >= .5
        layers = [n for n in p.find("layers") if not (lifted and n.findtext("motion") == "BoltCarrier")] + (list(p.find("liftedLayers")) if lifted else [])
        for n in layers:
            placed.append((float(n.findtext("layer")), n.findtext("texPath"), pair(n.findtext("offset")), pair(n.findtext("size")), 0))
    if sample("hand:round", "visible", time) >= .5:
        r = next(n for n in frame.find("loadRounds") if n.findtext("projectile") == projectile)
        w, h = pair(r.findtext("size"))
        x, y = sample("hand:round", "x", time), sample("hand:round", "y", time)
        placed.append((float(frame.findtext("loadRoundLayer")), r.findtext("texPath"), (x - w / 2, y - h / 2), (w, h), sample("hand:round", "rot", time)))
    gun = Image.new("RGBA", size, (0, 0, 0, 0))
    for _, tex, off, wh, rot in sorted(placed, key=lambda t: t[0]):
        im = Image.open(os.path.join(FULL, *tex.split("/")) + ".png").convert("RGBA").resize((round(wh[0]), round(wh[1])))
        layer = Image.new("RGBA", size, (0, 0, 0, 0))
        layer.alpha_composite(im, (round(off[0] + move[0]), max(0, round(off[1] + move[1]))))
        if rot:
            layer = layer.rotate(-rot, Image.BICUBIC, center=(off[0] + wh[0] / 2 + move[0], off[1] + wh[1] / 2 + move[1]))
        gun.alpha_composite(layer)
    d = ImageDraw.Draw(gun)
    for hand, colour in (("hand:left", (70, 130, 220, 255)), ("hand:right", (225, 120, 60, 255))):
        x, y = sample(hand, "x", time) + move[0], sample(hand, "y", time) + move[1]
        d.ellipse([x - 34, y - 34, x + 34, y + 34], outline=colour, width=9)
    gun = gun.rotate(-sample("weapon", "rot", time), Image.BICUBIC, center=(952 + move[0], 410 + move[1]),
                     translate=(0, round(sample("weapon", "y", time))))
    out = Image.new("RGBA", size, (158, 163, 153, 255))
    out.alpha_composite(gun)
    return out


if __name__ == "__main__":
    times = [0, .37, .6, .98, 1.3, 1.6, 1.95, 2.1, 2.89, 3.0]
    names = ["closed", "swinging aside", "open, empties drop", "winding the cylinder", "next grenade", "coming up", "going in", "in", "swinging shut", "shut"]
    proj = sys.argv[2] if len(sys.argv) > 2 else "HD_40mmM381HE_Proj"
    w, h = 920, 428
    sheet = Image.new("RGB", (2 * w, h * math.ceil(len(times) / 2)))
    for i, (t, name) in enumerate(zip(times, names)):
        im = draw(t, proj).convert("RGB").resize((w, h), Image.LANCZOS)
        ImageDraw.Draw(im).text((8, 6), "%.2f s  %s" % (t, name), fill=(20, 20, 20))
        sheet.paste(im, (i % 2 * w, i // 2 * h))
    sheet.save(sys.argv[1])
