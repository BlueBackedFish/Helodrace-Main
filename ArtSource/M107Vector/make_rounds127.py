"""12.7x99mm hand-held round pictures (HD_Bullet_12799*) and the fired case (HD_Shell_12799).

ArtSource/Ammo127/make_ammo127.py draws the rounds from real dimensions; its pictures in
Weapons/GreatWar/Ammo carry a black item outline, so the graph rifles need a set without one, drawn like
HD_Bullet_76251*. The case comes from fired_case_svg of ArtSource/FiredCases/make_fired_cases.py with the
same outline. Both sit on a 512 px canvas at 2.22 px/mm with the same base line, so case and round match.

    python ArtSource/M107Vector/make_rounds127.py
"""
import os
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
sys.path.insert(0, os.path.join(ART, "FiredCases"))
from make_fired_cases import fired_case_svg, load  # noqa: E402

# The loads the M107 manual (TM 9-1005-239-10) allows that have a projectile in the mod, and M1/M17.
ROUNDS = ("MK211", "M8", "M20", "M2", "M1", "M17")
TEX = os.path.join(ART, "..", "Textures", "Weapons", "Modular", "Ammunition")


def main():
    m = load("Ammo127/make_ammo127.py")
    ink = shutil.which("inkscape") or r"C:\Program Files\Inkscape\bin\inkscape.exe"
    pictures = {"HD_Bullet_12799" + n: ("", m.svg_single("HD_Bullet_12799" + n, m.TYPES[n])) for n in ROUNDS}
    pictures["HD_Shell_12799"] = ("Shell", fired_case_svg(m, "HD_Shell_12799"))
    for name, (folder, text) in pictures.items():
        svg = os.path.join(HERE, "rounds", name + ".svg")
        with open(svg, "w", encoding="utf-8") as f:
            f.write(text)
        out = os.path.join(TEX, folder, name + ".png")
        subprocess.run([ink, svg, "-o", out, "-w", "512", "-h", "512"], check=True, capture_output=True)
        print(name)


if __name__ == "__main__":
    main()
