"""Draw the .300 Norma Magnum round, the five-round bundle, the fired case and the loading editor's copy.

Shapes and flat shading come from the 7.62x51mm generator (ArtSource/Ammo762/make_ammo762.py) and the fired-case
generator (ArtSource/FiredCases/make_fired_cases.py), given this cartridge's real dimensions. The pixel scale is the
7.62 round's (2.0 px/mm single, 2.12 px/mm bundle), so the longer round needs a lower base line on the canvas.

    python -P ArtSource/MK22Vector/make_ammo300nm.py
"""
import importlib.util
import math
import os
import shutil
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
OUT = os.path.join(HERE, "ammo")
TEX = os.path.join(ART, "..", "Textures")
AMMO = os.path.join(TEX, "Weapons", "Modular", "Ammunition")


def load(path):
    spec = importlib.util.spec_from_file_location(os.path.splitext(os.path.basename(path))[0], os.path.join(ART, path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


m = load("Ammo762/make_ammo762.py")
cases = load("FiredCases/make_fired_cases.py")

# C.I.P. dimensions (mm): rim 14.93, shoulder 14.29, case length 63.30, overall 93.50, shoulder 20.5 degrees a side.
# The neck diameter (8.61) is standard for a .308 bullet; the neck length (7.9) and the groove (13.6) are estimated.
m.R1, m.E1, m.P1, m.P2, m.H1, m.G1 = 14.93, 13.6, 14.86, 14.29, 8.61, 7.85
m.Rr, m.e, m.E = 1.5, 1.2, 3.9
m.L3, m.L6 = 63.30, 93.50
m.L2 = m.L3 - 7.9
m.L1 = m.L2 - (m.P2 - m.H1) / 2 / math.tan(math.radians(20.5))
m.CASE = [(0, m.R1 / 2 - m.chamf), (m.f, m.R1 / 2), (m.Rr, m.R1 / 2), (m.Rr, m.E1 / 2), (m.Rr + m.e, m.E1 / 2),
          (m.E, m.P1 / 2), (m.L1, m.P2 / 2), (m.L2, m.H1 / 2), (m.L3, m.H1 / 2)]
m.PITCH = 33.0

# 230-grain open-tip match bullet: long hybrid ogive, no crimp groove.
MATCH = dict(cyl=3.0, rt=0.75, cap=0.0, jacket="bb6b30", tip=None, hole=True)
draw_region = m.region
m.region = lambda rid, *a, **k: None if rid.endswith("_can") else draw_region(rid, *a, **k)

SINGLE = (2.0, 221.0)
BUNDLE = (2.12, 227.0)


def png(svg_text, name):
    svg = os.path.join(OUT, name + ".svg")
    with open(svg, "w", encoding="utf-8", newline="\n") as f:
        f.write(svg_text)
    out = svg[:-4] + ".png"
    ink = shutil.which("inkscape") or r"C:\Program Files\Inkscape\bin\inkscape.exe"
    subprocess.run([ink, svg, "-o", out, "-w", "256", "-h", "256"], check=True, capture_output=True)
    return out


def main(code="300NM", key="NM300"):
    os.makedirs(OUT, exist_ok=True)
    m.S, m.BASE = SINGLE
    bullet = png(m.svg_single(key, MATCH), "HD_Bullet_" + code)
    shell = png(cases.fired_case_svg(m, "HD_Shell_" + code), "HD_Shell_" + code)
    m.S, m.BASE = BUNDLE
    bundle = png(m.svg_group(key, MATCH), "HD_Ammunition_" + code)
    shutil.copyfile(bullet, os.path.join(AMMO, "HD_Bullet_" + code + ".png"))
    shutil.copyfile(bundle, os.path.join(AMMO, "HD_Ammunition_" + code + ".png"))
    shutil.copyfile(shell, os.path.join(AMMO, "Shell", "HD_Shell_" + code + ".png"))
    rounds = load("MixedAmmoUI/make_rounds.py")
    rounds.normalise(bullet).save(os.path.join(TEX, "UI", "MixedAmmo", "Rounds", "HD_Bullet_" + code + ".png"))
    from PIL import Image
    for path in (bullet, bundle, shell):
        print(os.path.basename(path), Image.open(path).getbbox())


if __name__ == "__main__":
    main()
