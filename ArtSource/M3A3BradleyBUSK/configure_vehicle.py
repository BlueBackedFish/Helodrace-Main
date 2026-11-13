"""M3A3 Bradley BUSK III + Iron Fist on the common pipeline.

Source = merge_kit.py output: the WT M3A3 OBJ verbatim + Broken Arrow lineup kit groups appended,
so the whole M3A3 configuration (height paint, simplify, detail exceptions) applies unchanged
through ArtSource/M3A3Bradley/configure_vehicle.configure(root, variant). This file only adds the
variant differences (2026-11-14 user decisions):

- WT headlights removed: the BUSK kit carries raised headlamps.
- WT skirts and side applique kept under the BUSK side tiles (the lineup BUSK model keeps its skirts too).
- WT whip antennas restored (dark grey); the BUSK III turret box masts are kept.
- Kit groups: hull BRAT tiles on the hull layer; turret BRAT ring, Iron Fist launchers and the
  BUSK III turret box follow the turret.
"""
from pathlib import Path
import importlib.util
import sys

import numpy as np

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
import kit_parts
spec = importlib.util.spec_from_file_location("m3a3_configure", ROOT.parent/"M3A3Bradley"/"configure_vehicle.py")
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)

KIT_TURRET = ("kit_busk_turret", "kit_ironfist", "kit_busk3_box")
BIN_REASON = "BUSK III bustle bin duplicates the WT bustle basket at the same place (user decision 2026-11-14)"
# Kit colours (2026-11-14 user decisions). BRAT tiles: one colour a step above the armour,
# each tile shrunk in its plane so the gaps read (tiles detonate individually in game).
KIT_COLOURS = {
    "brat_tile": dict(role="paint", mode="flat", fixed=236, fixed_wall=160, shell_shrink=.88, shell_shrink_scope="part"),
    "rail": dict(role="paint", mode="flat", fixed=128),
    "lamp_body": dict(height_steps=-1),          # M3A3 headlamp rule: housing a step brighter
    "lamp_lens": dict(role="optics", mode="flat", top=192),
    "ring_glass": dict(role="optics", mode="flat", top=32),
    "ironfist_launcher": dict(role="metal", mode="flat", top=88),
    "mast": dict(role="metal", mode="flat", top=88),
}
LAMP_REASON = "BUSK III raises the headlamps; the kit's own lamps replace the WT ones (user decision 2026-11-14)"


def part_hook(name, part):
    if name in KIT_TURRET:
        part.update(role="equipment", mode="two_tone", side=120)
    elif name == "kit_busk_hull":
        part.update(mode="armor")


TILE_LABELS = []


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
                extract(groups["kit_busk_hull"], f"brat_{n:03d}", tile, **settings)
                TILE_LABELS.append(f"brat_{n:03d}")
            continue
        if key in ("lamp_body", "lamp_lens"):
            # split per side so each headlamp is its own destructible overlay
            for side, sign in (("l", 1), ("r", -1)):
                mine = [f for f in faces if np.sign(vertices[model["faces"][f]["vertices"]].mean(0)[0]) == sign]
                extract(groups["kit_busk_hull"], f"{key}_{side}", mine, **settings)
            continue
        by_group = {}
        for f in faces:
            by_group.setdefault(owner[f], []).append(f)
        for name, mine in by_group.items():
            extract(groups[name], key, mine, **settings)


VARIANT = {
    "turret_groups": KIT_TURRET,
    "keep_antennas": True,
    "omit": {"ex_lantern_l_01": LAMP_REASON, "ex_lantern_r_01": LAMP_REASON},
    "part_hook": part_hook,
    "post": post,
    "damage": [d for d in base.DAMAGE if d[0] in {"commanderViewer", "gunnerSight"}],
    "damage_parts": [("leftHeadlight", "hull", [("kit_busk_hull", "lamp_body_l"), ("kit_busk_hull", "lamp_lens_l")], "Left headlight (BUSK raised)"),
                     ("rightHeadlight", "hull", [("kit_busk_hull", "lamp_body_r"), ("kit_busk_hull", "lamp_lens_r")], "Right headlight (BUSK raised)")],
    "damage_parts_late": lambda: [("bratTiles", "hull", [("kit_busk_hull", l) for l in TILE_LABELS],
                                   "BUSK III BRAT reactive tiles (one segment per tile)", {"segments": True})],
    "notes": ("M3A3 Bradley BUSK III + Iron Fist: WT M3A3 OBJ with Broken Arrow lineup kit grafted by merge_kit.py "
              "(hull BRAT tiles and raised headlamps from #7, turret BRAT ring and Iron Fist launchers from #7, "
              "turret box from #6 BUSK III). Base-vehicle colour rules from ArtSource/M3A3Bradley."),
}

if __name__ == "__main__":
    base.configure(ROOT, VARIANT)
