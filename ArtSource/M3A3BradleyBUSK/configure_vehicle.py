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

ROOT = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("m3a3_configure", ROOT.parent/"M3A3Bradley"/"configure_vehicle.py")
base = importlib.util.module_from_spec(spec)
spec.loader.exec_module(base)

KIT_TURRET = ("kit_busk_turret", "kit_ironfist", "kit_busk3_box")
LAMP_REASON = "BUSK III raises the headlamps; the kit's own lamps replace the WT ones (user decision 2026-11-14)"


def part_hook(name, part):
    if name in KIT_TURRET:
        part.update(role="equipment", mode="two_tone", side=120)
    elif name == "kit_busk_hull":
        part.update(mode="armor")


VARIANT = {
    "turret_groups": KIT_TURRET,
    "keep_antennas": True,
    "omit": {"ex_lantern_l_01": LAMP_REASON, "ex_lantern_r_01": LAMP_REASON},
    "part_hook": part_hook,
    # Headlight overlays move to the kit lamps once they are extracted; optics stay as on the M3A3.
    "damage": [d for d in base.DAMAGE if d[0] in {"commanderViewer", "gunnerSight"}],
    "notes": ("M3A3 Bradley BUSK III + Iron Fist: WT M3A3 OBJ with Broken Arrow lineup kit grafted by merge_kit.py "
              "(hull BRAT tiles and raised headlamps from #7, turret BRAT ring and Iron Fist launchers from #7, "
              "turret box from #6 BUSK III). Base-vehicle colour rules from ArtSource/M3A3Bradley."),
}

if __name__ == "__main__":
    base.configure(ROOT, VARIANT)
