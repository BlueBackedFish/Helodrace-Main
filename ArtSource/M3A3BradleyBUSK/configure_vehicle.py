"""M3A3 Bradley BUSK III + Iron Fist kit layers on the common pipeline.

Source = merge_kit.py output: the WT M3A3 OBJ verbatim + Broken Arrow lineup kit groups appended,
so the M3A3 configuration (height paint, simplify, detail exceptions, rigs) applies unchanged
through ArtSource/M3A3Bradley/configure_vehicle.configure(root, variant).

One model serves every game variant (2026-11-14 user decisions): the base hull/turret layers leave
out every kit piece, and each piece is a damage overlay the game draws by installed upgrades:
- Standard: base + WT headlights (leftHeadlight / rightHeadlight) + WT skirts (skirts).
- BUSK III setting 1: + upper BRAT rows (bratUpper, reactive) + the WT skirts as 14 non-reactive
  modules (skirts segments) + BUSK hull fittings, raised lamps and turret ring; WT lamps hidden.
- BUSK III setting 2: as setting 1 + the lowest BRAT row (bratLower, reactive).
- Iron Fist (independent upgrade): + ironFist sensors, ironFistFront / ironFistRear launchers (VF parts);
  it replaces the BUSK III turret BRAT tiles (bratTurret, drawn only with BUSK and without Iron Fist).
WT whip antennas restored (dark grey).
"""
from pathlib import Path
import importlib.util
import re
import sys

import numpy as np

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import kit_parts
spec = importlib.util.spec_from_file_location("m3a3_configure", ROOT.parent/"M3A3Bradley"/"configure_vehicle.py")
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)

KIT_TURRET = ("kit_busk_turret", "kit_ironfist", "kit_busk3_box", "kit_turret_era")
# Iron Fist sensors / mounts: a darker tone between Flat Dark Earth and the vehicle TAN (user 2026-11-14).
IRON_FIST_TINT = [176, 160, 128]
BIN_REASON = "BUSK III bustle bin duplicates the WT bustle basket at the same place (user decision 2026-11-14)"
LOWER_ROW_TOP = 1.25  # side BRAT tiles whose top edge is below this form the lowest row (30 tiles)
SKIRT = re.compile(r"ex_armor_[lr]_0\d")
# Kit colours (2026-11-14 user decisions): BRAT tiles one colour a step above the armour, walls darker.
KIT_COLOURS = {
    "brat_tile": dict(role="paint", mode="flat", fixed=236, fixed_wall=160),
    "rail": dict(role="paint", mode="flat", fixed=128),
    "lamp_body": dict(height_steps=-1),          # M3A3 headlamp rule: housing a step brighter
    "lamp_lens": dict(role="optics", mode="flat", top=192),
    "ring_glass": dict(role="optics", mode="flat", top=32),
    # launchers: four grey levels from the height paint (role metal = grey; ladder steps 3-6 + slopes/walls)
    "ironfist_launcher": dict(role="metal", mode="flat", height_paint=True, height_steps=3, slope_steps=1),
    "turret_tile": dict(role="paint", mode="flat", fixed=236, fixed_wall=160),
    "mast": dict(role="metal", mode="flat", top=88),
}
TILES = {"upper": [], "lower": [], "turret": []}
SKIRT_PARTS = {}


def part_hook(name, part):
    if name == "kit_ironfist":
        part.update(role="equipment", mode="two_tone", side=120, tint=IRON_FIST_TINT, height_steps=1)
    elif name in KIT_TURRET:
        part.update(role="equipment", mode="two_tone", side=120)
    elif name == "kit_busk_hull":
        part.update(mode="armor")


def post(ctx):
    model, vertices, groups, parts, extract = ctx["model"], ctx["vertices"], ctx["groups"], ctx["parts"], ctx["extract"]
    cats = kit_parts.classify(model, vertices, groups, base.common.components)
    owner = {f: g["group"] for g in model["groups"] if g["group"].startswith("kit_") for f in g["faces"]}
    taken = {f for p in parts for f in p.get("faces", [])}
    for key, faces in cats.items():
        settings = dict(KIT_COLOURS.get(key, {}))
        if key == "bustle_bin":
            settings = dict(action="omit", reason=BIN_REASON)
        if not settings:
            continue
        faces = [f for f in faces if f not in taken]
        if key == "brat_tile":
            # one part per physical tile (shells interpenetrating > 1 cm form one tile: 96 = BRAT kit)
            for n, tile in enumerate(kit_parts.tiles(model, vertices, faces, base.common.components), start=1):
                co = vertices[[v for f in tile for v in model["faces"][f]["vertices"]]]
                side = abs(co.mean(0)[0]) > 1.4
                row = "lower" if side and co.max(0)[2] < LOWER_ROW_TOP else "upper"
                extract(groups["kit_busk_hull"], f"brat_{n:03d}", tile, **settings)
                TILES[row].append(f"brat_{n:03d}")
            continue
        if key == "turret_tile":
            for n, tile in enumerate(kit_parts.turret_tiles(model, vertices, faces, base.common.components), start=1):
                extract(groups["kit_turret_era"], f"brat_{n:02d}", tile, **settings)
                TILES["turret"].append(f"brat_{n:02d}")
            continue
        if key == "ironfist_launcher":
            # two launcher assemblies (front-right, rear): each its own destructible VF part
            for name, front in (("front", True), ("rear", False)):
                mine = [f for f in faces if (vertices[model["faces"][f]["vertices"]].mean(0)[1] < .3) == front]
                extract(groups["kit_ironfist"], f"launcher_{name}", mine, **settings)
            continue
        if key in ("lamp_body", "lamp_lens"):
            # split per side so each raised headlamp is its own destructible overlay
            for side, sign in (("l", 1), ("r", -1)):
                mine = [f for f in faces if np.sign(vertices[model["faces"][f]["vertices"]].mean(0)[0]) == sign]
                extract(groups["kit_busk_hull"], f"{key}_{side}", mine, **settings)
            continue
        by_group = {}
        for f in faces:
            by_group.setdefault(owner[f], []).append(f)
        for name, mine in by_group.items():
            extract(groups[name], key, mine, **settings)
    # WT skirt panels: each ex_armor_[lr]_0N group (plate + handles) becomes one segment.
    names = {g["id"]: g["group"] for g in model["groups"]}
    for p in parts:
        name = names[p["source_group"]]
        if SKIRT.fullmatch(name) and p.get("action") != "omit":
            SKIRT_PARTS.setdefault(name, []).append(None if p["id"] == p["source_group"] else p["label"])


def late_layers():
    hull = "kit_busk_hull"
    segments = [[(name, label) for label in SKIRT_PARTS[name]] for name in sorted(SKIRT_PARTS)]
    return [
        ("bratUpper", "hull", [(hull, l) for l in TILES["upper"]], "BUSK III BRAT tiles, upper rows (reactive)", {"segments": True}),
        ("bratLower", "hull", [(hull, l) for l in TILES["lower"]], "BUSK III BRAT tiles, lowest row (reactive, setting 2)",
         {"segments": True}),
        ("bratTurret", "turret", [("kit_turret_era", l) for l in TILES["turret"]],
         "BUSK III turret BRAT tiles (reactive, only without Iron Fist)", {"segments": True}),
        ("skirts", "hull", [p for seg in segments for p in seg], "Track skirt panels (non-reactive modules with BUSK setting 1)",
         {"segments": segments}),
        ("buskHullKit", "hull", [(hull, None), (hull, "rail")], "BUSK III hull fittings and tile rails"),
        ("buskLeftHeadlight", "hull", [(hull, "lamp_body_l"), (hull, "lamp_lens_l")], "Left headlight (BUSK raised)"),
        ("buskRightHeadlight", "hull", [(hull, "lamp_body_r"), (hull, "lamp_lens_r")], "Right headlight (BUSK raised)"),
        ("buskTurretKit", "turret", [("kit_busk_turret", None), ("kit_busk_turret", "ring_glass"),
                                     ("kit_busk3_box", None), ("kit_busk3_box", "mast")], "BUSK III commander ring and turret box"),
        ("ironFist", "turret", [("kit_ironfist", None)], "Iron Fist sensors and mounts"),
        ("ironFistFront", "turret", [("kit_ironfist", "launcher_front")], "Iron Fist front launcher (VF part)"),
        ("ironFistRear", "turret", [("kit_ironfist", "launcher_rear")], "Iron Fist rear launcher (VF part)"),
    ]


VARIANT = {
    "turret_groups": KIT_TURRET,
    "keep_antennas": True,
    "part_hook": part_hook,
    "post": post,
    "damage_parts_late": late_layers,
    "notes": ("M3A3 Bradley with BUSK III and Iron Fist kit layers: WT M3A3 OBJ with Broken Arrow lineup kit grafted by "
              "merge_kit.py. Base layers leave the kits out; every kit piece is an overlay chosen by installed upgrades."),
}

if __name__ == "__main__":
    base.configure(ROOT, VARIANT)
