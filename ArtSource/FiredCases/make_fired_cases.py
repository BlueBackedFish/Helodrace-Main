"""Fired cartridge cases for the ejected-case motes (HD_Shell_*), made from the round generators.

Each round generator (Ammo556, Ammo762, Ammo3006) draws its single round (HD_Bullet_*) from real case
dimensions on a 256 px canvas. This script reuses that generator's case outline, shading bands, pixel
size and base line, leaves out the bullet, and marks the case as fired: carbon on the neck and the top
of the shoulder and a dark ring at the open mouth. The case therefore has the same size and place on
the canvas as the case of the round image. The primer face is on the head and does not show from the
side.

    python ArtSource/FiredCases/make_fired_cases.py

Writes output/HD_Shell_*.svg/png and copies the PNGs to Textures/Weapons/Modular/Ammunition/Shell.
"""
import importlib.util
import os
import shutil
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
OUT = os.path.join(HERE, "output")
TEX = os.path.join(ART, "..", "Textures", "Weapons", "Modular", "Ammunition", "Shell")
SOOT = "3a2e20"
MOUTH = "#2b2116"

# texture name -> (generator script, single-round pixel size and base line)
CASES = {
    "HD_Shell_55645": ("Ammo556/make_ammo556.py", None),
    "HD_Shell_76251": ("Ammo762/make_ammo762.py", (2.0, 189.0)),
    "HD_Shell_3006": ("Ammo3006/make_ammo3006.py", None),
}


def load(script):
    spec = importlib.util.spec_from_file_location(os.path.splitext(os.path.basename(script))[0], os.path.join(ART, script))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def mix(m, hex_colour, k):
    a, b = m.hex2rgb(hex_colour), m.hex2rgb(SOOT)
    return "%02x%02x%02x" % tuple(round(x + (y - x) * k) for x, y in zip(a, b))


def fired_case_svg(m, name):
    """The generator's case regions (rim, groove, groove slope, body, shoulder, neck) without the bullet."""
    c = m.CASE   # (axial mm, radius mm): chamfer, rim, rim, groove, groove, base, shoulder start, neck start, mouth
    defs, body = [], []
    body.append(f'<polygon points="{m.poly(c)}" fill="{m.tone(m.BRASS, 0.8)}"/>')
    shoulder_mid = ((c[6][0] + c[7][0]) / 2, (c[6][1] + c[7][1]) / 2)
    parts = [("rim", c[:4], m.CURVED, m.BRASS), ("grv", c[3:5], m.GROOVE, m.BRASS), ("gs", c[4:6], m.SLOPE, m.BRASS),
             ("body", c[5:7], m.CURVED, m.BRASS), ("sh", [c[6], shoulder_mid], m.SLOPE, m.BRASS),
             ("shc", [shoulder_mid, c[7]], m.SLOPE, mix(m, m.BRASS, 0.25)),     # carbon blown back over the shoulder
             ("neck", c[7:9], m.CURVED, mix(m, m.BRASS, 0.5))]                    # carbon on the neck
    for pid, pts, bands, colour in parts:
        m.region(f"{name}_{pid}", pts, colour, defs, body, bands)
    mouth = [(c[8][0] - 0.3, c[8][1]), (c[8][0], c[8][1])]                       # inner edge of the open mouth
    body.append(f'<polygon points="{m.poly(mouth)}" fill="{MOUTH}"/>')
    return m.HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>"


def main():
    os.makedirs(OUT, exist_ok=True)
    ink = shutil.which("inkscape") or r"C:\Program Files\Inkscape\bin\inkscape.exe"
    for texture, (script, scale) in CASES.items():
        m = load(script)
        if scale:
            m.S, m.BASE = scale
        if not hasattr(m, "HEAD"):
            m.HEAD = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'
        svg = os.path.join(OUT, texture + ".svg")
        with open(svg, "w", encoding="utf-8") as f:
            f.write(fired_case_svg(m, texture))
        png = svg[:-4] + ".png"
        subprocess.run([ink, svg, "-o", png, "-w", "256", "-h", "256"], check=True, capture_output=True)
        shutil.copyfile(png, os.path.join(TEX, texture + ".png"))
        print(texture, "case %.2f mm at %.2f px/mm" % (m.CASE[-1][0], m.S))


if __name__ == "__main__":
    main()
