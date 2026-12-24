"""Draw the 4.6x30mm rounds, their five-round bundles, the fired case and the loading editor's copies.

Shapes and flat shading come from the 7.62x51mm generator (ArtSource/Ammo762/make_ammo762.py) and the fired-case
generator (ArtSource/FiredCases/make_fired_cases.py), given this cartridge's real dimensions. The pixel scale is that of
the 9x19mm and 5.56x45mm rounds (2.2 px/mm).

    python -P ArtSource/Ammo46/make_ammo46.py        # needs Inkscape
"""
import importlib.util
import math
import os
import shutil
import subprocess
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
OUT = os.path.join(HERE, "output")
TEX = os.path.join(ART, "..", "Textures")
AMMO = os.path.join(TEX, "Weapons", "Modular", "Ammunition")


def load(path):
    spec = importlib.util.spec_from_file_location(os.path.splitext(os.path.basename(path))[0], os.path.join(ART, path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


m = load("Ammo762/make_ammo762.py")
cases = load("FiredCases/make_fired_cases.py")

# Published dimensions (mm): rim 8.00 and 1.10 thick, base 8.02, shoulder 7.75, neck 5.31, bullet 4.65, case 30.50,
# overall 38.50 (en.wikipedia.org/wiki/HK_4.6x30mm). The groove (6.9), the neck length (3.9) and the shoulder angle
# (30 degrees a side) are estimated.
m.R1, m.E1, m.P1, m.P2, m.H1, m.G1 = 8.00, 6.9, 8.02, 7.75, 5.31, 4.65
m.Rr, m.e, m.E = 1.10, 0.9, 2.7
m.L3, m.L6 = 30.50, 38.50
m.L2 = m.L3 - 3.9
m.L1 = m.L2 - (m.P2 - m.H1) / 2 / math.tan(math.radians(30))
m.CASE = [(0, m.R1 / 2 - m.chamf), (m.f, m.R1 / 2), (m.Rr, m.R1 / 2), (m.Rr, m.E1 / 2), (m.Rr + m.e, m.E1 / 2),
          (m.E, m.P1 / 2), (m.L1, m.P2 / 2), (m.L2, m.H1 / 2), (m.L3, m.H1 / 2)]
m.PITCH = 21.0
draw_region = m.region
m.region = lambda rid, *a, **k: None if rid.endswith("_can") else draw_region(rid, *a, **k)  # no crimp groove

# The steel bullet of the armour-piercing load is copper plated with a black tip; the ball bullet has a plain copper-alloy
# jacket; the heavy subsonic bullet fills the same overall length with a blunter nose.
TYPES = {
    "AP": dict(cyl=0.6, rt=0.40, cap=0.25, jacket="bb6b30", tip=("1c1c1c", 3.2), hole=False),
    "FMJ": dict(cyl=1.0, rt=0.60, cap=0.40, jacket="bb6b30", tip=None, hole=False),
    "Subsonic": dict(cyl=2.4, rt=0.95, cap=0.60, jacket="8c5a34", tip=None, hole=False),
}
SCALE, BASE = 2.2, 170.0


def png(job):
    name, text = job
    svg = os.path.join(OUT, name + ".svg")
    with open(svg, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    ink = shutil.which("inkscape") or r"C:\Program Files\Inkscape\bin\inkscape.exe"
    subprocess.run([ink, svg, "-o", svg[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
    return svg[:-4] + ".png"


def main():
    from PIL import Image
    os.makedirs(OUT, exist_ok=True)
    m.S, m.BASE = SCALE, BASE
    jobs = [("HD_Shell_4630", cases.fired_case_svg(m, "HD_Shell_4630"))]
    for key, shape in TYPES.items():
        jobs += [("HD_Bullet_4630" + key, m.svg_single("A46" + key, shape)), ("HD_Ammunition_4630" + key, m.svg_group("A46" + key, shape))]
    rounds = load("MixedAmmoUI/make_rounds.py")
    with ThreadPoolExecutor(3) as pool:
        for path in pool.map(png, jobs):
            name = os.path.basename(path)
            shutil.copyfile(path, os.path.join(AMMO, "Shell" if name.startswith("HD_Shell") else "", name))
            if name.startswith("HD_Bullet"):
                rounds.normalise(path).save(os.path.join(TEX, "UI", "MixedAmmo", "Rounds", name))
            print(name, Image.open(path).getbbox())


if __name__ == "__main__":
    main()
