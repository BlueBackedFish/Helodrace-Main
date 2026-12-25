"""Draw the 6.8x51mm rounds, their five-round bundles, the fired case and the loading editor's copies.

Shapes and flat shading come from the 7.62x51mm generator (ArtSource/Ammo762/make_ammo762.py) and the fired-case
generator (ArtSource/FiredCases/make_fired_cases.py), given this cartridge's real dimensions, at the same pixel scale.
The hybrid case has a stainless steel head under a brass body; the reduced-range load is drawn with the same case.

    python -P ArtSource/Ammo68/make_ammo68.py        # needs Inkscape
"""
import importlib.util
import math
import os
import re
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

# Published dimensions (mm): rim 11.99 and 1.37 thick, base 11.95, shoulder 11.71, neck 7.87, bullet 7.06, case 51.2,
# overall 71.8 (en.wikipedia.org/wiki/.277_Fury). The groove is that of the 7.62x51mm case it derives from; the neck length (7.4)
# and the shoulder angle (35 degrees a side) are estimated.
m.R1, m.P1, m.P2, m.H1, m.G1 = 11.99, 11.95, 11.71, 7.87, 7.06
m.L3, m.L6 = 51.2, 71.8
m.L2 = m.L3 - 7.4
m.L1 = m.L2 - (m.P2 - m.H1) / 2 / math.tan(math.radians(35))
m.CASE = [(0, m.R1 / 2 - m.chamf), (m.f, m.R1 / 2), (m.Rr, m.R1 / 2), (m.Rr, m.E1 / 2), (m.Rr + m.e, m.E1 / 2),
          (m.E, m.P1 / 2), (m.L1, m.P2 / 2), (m.L2, m.H1 / 2), (m.L3, m.H1 / 2)]
STEEL, HEAD_LENGTH = "9a9ea3", 9.0     # the steel head's color, and how far it reaches up the case (from photographs)

draw_region = m.region


def region(rid, pts, base, defs, body, bands=None):
    """The generator's regions, with those of the case head in steel and no crimp groove."""
    if rid.endswith("_can"):
        return
    if rid.rsplit("_", 1)[1] in ("rim", "grv", "gs"):
        base = STEEL
    draw_region(rid, pts, base, defs, body, bands)
    if rid.endswith("_body"):
        a, r = m.E, m.P1 / 2
        top = r + (m.P2 / 2 - r) * (HEAD_LENGTH - a) / (m.L1 - a)
        draw_region(rid + "_head", [(a, r), (HEAD_LENGTH, top)], STEEL, defs, body, bands)


m.region = region

# The general-purpose bullet carries a bare steel penetrator in a copper base; the special-purpose one has a black tip; the
# reduced-range bullet is short and light with a blue tip. Tip colors of the two rarer loads are assumed.
TYPES = {
    "GP": dict(cyl=2.4, rt=0.40, cap=0.25, jacket="bb6b30", tip=("6a6d70", 8.5), hole=False),
    "SP": dict(cyl=2.4, rt=0.40, cap=0.25, jacket="bb6b30", tip=("1c1c1c", 8.5), hole=False),
    "RR": dict(cyl=4.0, rt=0.60, cap=0.40, jacket="bb6b30", tip=("2f5d8c", 4.5), hole=False),
}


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
    m.S, m.BASE = 2.0, 189.0
    under = f'<polygon points="{m.poly(m.CASE)}" fill="{m.tone(m.BRASS, 0.8)}"/>'
    low = [p for p in m.CASE if p[0] <= m.E] + [(HEAD_LENGTH, m.P1 / 2)]

    def steel_edge(text):
        """The generator lays plain brass under the whole case; its head end is steel."""
        fill = f'<polygon points="{m.poly(low)}" fill="{m.tone(STEEL, 0.8)}"/>'
        return re.sub(r'(<polygon points="[^"]*" fill="%s"/>)' % m.tone(m.BRASS, 0.8), lambda g: g.group(1) + fill, text, count=1)

    assert under in cases.fired_case_svg(m, "x_x")
    jobs = [("HD_Shell_6851", steel_edge(cases.fired_case_svg(m, "HD_Shell_6851")))]
    for key, shape in TYPES.items():
        m.S, m.BASE = 2.0, 189.0
        jobs.append(("HD_Bullet_6851" + key, steel_edge(m.svg_single("A68" + key, shape))))
        m.S, m.BASE = 2.12, 193.0
        jobs.append(("HD_Ammunition_6851" + key, steel_edge(m.svg_group("A68" + key, shape))))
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
