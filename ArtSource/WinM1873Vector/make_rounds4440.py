"""The .44-40 loose round and its fired case, with the shared drawing code of ArtSource/AmmoLegacy.

Brass bottlenecked case 33.1 mm, rim 13.3 x 1.65, base 12.0, shoulder 11.6 to an 11.3 neck, 200-grain flat-nosed lead
bullet 10.9, overall 40.4 (https://en.wikipedia.org/wiki/.44-40_Winchester). 256 px canvas, 2.15 px/mm, tip up.

    python ArtSource/WinM1873Vector/make_rounds4440.py
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.dont_write_bytecode = True
sys.path.insert(0, os.path.join(REPO, "ArtSource", "AmmoLegacy"))

import make_ammo_legacy as rounds  # noqa: E402
import make_shells_and_clips as shells  # noqa: E402

rounds.OUT = shells.OUT = os.path.join(HERE, "rounds")
os.makedirs(rounds.OUT, exist_ok=True)

r = rounds.Round(40.4)
name = "HD_Bullet_4440"
# each piece runs 0.5 mm under the next, so no hairline shows between them
r.region(name + "_rim", [(0, 6.25), (0.4, 6.65), (1.65, 6.65)], rounds.BRASS)
r.region(name + "_bullet", [(32.6, 5.43), (35.6, 5.43), (37.4, 5.2), (38.8, 4.75), (39.8, 4.1), (40.4, 3.4)], rounds.LEAD)
r.region(name + "_neck", [(26.0, 5.65), (33.1, 5.63)], rounds.BRASS)
r.region(name + "_shoulder", [(23.5, 5.82), (24.0, 5.82), (26.5, 5.65)], rounds.BRASS, rounds.SLOPE)
r.region(name + "_body", [(1.4, 6.0), (24.0, 5.82)], rounds.BRASS)
r.write(name, os.path.join(REPO, "Textures", "Weapons", "WildWest", "Ammo"))
shells.build_fired_shell_from_svg(name + ".svg", "HD_Shell_4440", 33.1, 11.3, soot_band_mm=5.0)
