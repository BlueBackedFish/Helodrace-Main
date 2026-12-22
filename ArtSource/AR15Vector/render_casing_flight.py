"""Renders fired-case paths of the AR-15 graph rifles over the assembled rifle, for review.

Input is the CSV written by the CasingFlight test (Source/Tests/CasingFlight), which runs the game's
GraphCasingFlight on the part defs; the rifle is composed from manifest.json and the part layers in
GraphParts_AR15.xml. Cases inside the receiver are drawn under the receiver (layer 10.5), cases out of
the port above the whole rifle, as in the game.

    dotnet run --project Source/Tests/CasingFlight -- flight.csv
    python -I render_casing_flight.py flight.csv out.png
"""
import csv
import json
import os
import re
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
TEX = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15")
CPP = 0.4 / 1024.0
GUN_HEIGHT = 0.35
DEFAULTS = {"HDG_AR15_Upper_M4A1": ["Lower_M4A1", "Upper_M4A1", "Carrier_M4A1", "Bolt_Standard", "ChargingHandle_M4A1",
                                    "Barrel_145", "Handguard_M4", "HandguardLower_M4", "Magazine_30", "Grip_A2", "Buffer_Carbine",
                                    "Stock_M4", "Trigger_Auto"],
            "HDG_AR15_Upper_M16A1": ["Lower_M16A1", "Upper_M16A1", "Carrier_M16A1", "Bolt_M16A1", "ChargingHandle_M16A1",
                                     "Barrel_20Pencil", "Handguard_A1", "Magazine_30", "Grip_A1", "Buffer_Rifle", "Stock_A1",
                                     "Trigger_AutoA1"]}


def part_layers():
    text = open(os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_AR15.xml"), encoding="utf-8").read()
    out = {}
    for m in re.finditer(r"<defName>HDG_AR15_(.*?)</defName>(.*?)</Helodrace", text, re.S):
        out[m.group(1)] = [(t, tuple(map(int, o.split(","))), float(l)) for t, o, l in
                           re.findall(r"<texPath>.*?/([^/<]*)</texPath>\s*<offset>(.*?)</offset>\s*<size>.*?</size>\s*<layer>(.*?)</layer>", m.group(2))]
    return out


def rifle_layers(upper):
    layers = part_layers()
    return sorted((l for p in DEFAULTS[upper] for l in layers.get(p, [])), key=lambda l: l[2])


def paste(canvas, image, center, yaw, scale):
    if scale != 1.0:
        image = image.resize((max(1, round(image.width * scale)), max(1, round(image.height * scale))), Image.LANCZOS)
    image = image.rotate(-yaw, resample=Image.BICUBIC, expand=True)
    canvas.alpha_composite(image, (round(center[0] - image.width / 2), round(center[1] - image.height / 2)))


def draw_rifle(canvas, layers, origin, scale, pick):
    for tex, (x, y), layer in layers:
        if not pick(layer):
            continue
        image = Image.open(os.path.join(TEX, tex + ".png")).convert("RGBA")
        paste(canvas, image, (origin[0] + (x + image.width / 2) * scale, origin[1] + (y + image.height / 2) * scale), 0, scale)


def main():
    rows = list(csv.DictReader(open(sys.argv[1], encoding="utf-8")))
    case = Image.open(os.path.join(TEX, "HDG_AR15_Case_556.png")).convert("RGBA")
    panels = []
    for upper in DEFAULTS:
        runs = {}
        for r in rows:
            if r["upper"] == upper:
                runs.setdefault(int(r["seed"]), []).append({k: float(v) for k, v in r.items() if k != "upper"})
        layers = rifle_layers(upper)
        # Close-up at canvas scale x2: chamber, extraction, ejector swing, deflector.
        z = 2.0
        box = (820, 100, 1320, 330)
        close = Image.new("RGBA", (round((box[2] - box[0]) * z), round((box[3] - box[1]) * z)), (186, 190, 184, 255))
        origin = (-box[0] * z, -box[1] * z)
        run = runs[0]
        early = [s for s in run if s["t"] <= 0.075]
        draw_rifle(close, layers, origin, z, lambda l: l < 10.5)
        for s in early[::3]:
            if s["inReceiver"]:
                paste(close, case, (origin[0] + s["x"] / CPP * z, origin[1] - s["y"] / CPP * z), s["yaw"], z)
        draw_rifle(close, layers, origin, z, lambda l: l >= 10.5)
        for s in early[::3]:
            if not s["inReceiver"]:
                paste(close, case, (origin[0] + s["x"] / CPP * z, origin[1] - s["y"] / CPP * z), s["yaw"], z)
        d = ImageDraw.Draw(close)
        d.text((8, 6), "%s: first 75 ms, every 3 ms (deflected: %s)" % (upper[10:], "yes" if run[0]["deflected"] else "no"), fill=(0, 0, 0, 255))
        # Whole flight at a smaller scale, six throws, case drawn every 40 ms.
        k = 0.12
        wide = Image.new("RGBA", (1000, 760), (186, 190, 184, 255))
        o = (520 - 1141 * k, 220 - 200 * k)
        draw_rifle(wide, layers, o, k, lambda l: True)
        d = ImageDraw.Draw(wide)
        ground_y = o[1] + GUN_HEIGHT / CPP * k + 200 * k
        d.text((8, 6), "%s: six throws to rest (rifle aimed east; height drawn as screen up)" % upper[10:], fill=(0, 0, 0, 255))
        for seed, run in runs.items():
            pts = [(o[0] + s["x"] / CPP * k, o[1] - s["y"] / CPP * k) for s in run]
            d.line(pts, fill=(60, 60, 160, 255) if run[0]["deflected"] else (170, 60, 40, 255), width=1)
            last = -1.0
            for s in run:
                if s["t"] - last >= 0.04:
                    last = s["t"]
                    paste(wide, case, (o[0] + s["x"] / CPP * k, o[1] - s["y"] / CPP * k), s["yaw"], k * 3)
        panels.append((close, wide))
    width = max(c.width for c, _ in panels) + max(w.width for _, w in panels)
    height = sum(max(c.height, w.height) for c, w in panels)
    sheet = Image.new("RGBA", (width, height), (255, 255, 255, 255))
    y = 0
    for close, wide in panels:
        sheet.alpha_composite(close, (0, y))
        sheet.alpha_composite(wide, (close.width, y))
        y += max(close.height, wide.height)
    sheet.save(sys.argv[2])


if __name__ == "__main__":
    main()
