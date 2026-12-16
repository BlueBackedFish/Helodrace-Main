"""Loose rounds of the legacy guns, drawn the way Ammo3006 and Ammo12ga draw theirs.

The reload clips of guns loaded a round at a time show the round in the hand (GraphWeaponFrameDef.loadRounds).
.30-06 (Ammo3006) and 12 gauge (Ammo12ga) rounds exist already; these are the others:

- .30 Army (.30-40 rimmed): Graylock M1892, Frontier Arms M1895. Cupronickel round-nose 220 gr bullet.
- .44 Henry rimfire: Henry rifle. Copper case, heeled lead bullet.
- .45-70 Government: Graylock M1873. Lead round-nose 405 gr bullet.
- .30-18 Auto: the Whitmore device of the Graylock M1903. Gilding-metal round-nose bullet.
- .58 Minie paper cartridge: Graylock M1861. A paper tube, the ball's nose showing at the top, the powder end twisted.

Dimensions (mm) are the published case and cartridge drawings; the bullet ogives and the paper cartridge are drawn to
photographs. 256 px canvas, 2.15 px/mm (Ammo556's scale), the round upright and tip up in the middle of the canvas.
Colouring as Ammo556: each part in three cells shrunk toward the axis (curved, sloped and groove tones), no outline,
gradient or transparency.

    python ArtSource/AmmoLegacy/make_ammo_legacy.py
"""
import math
import os
import shutil
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
S = 2.15
CX = 128.0

BRASS = "d5a515"
COPPER_CASE = "c47d45"
CUPRONICKEL = "b9b6ad"
GILDING = "bb6b30"
LEAD = "8c8f94"
PAPER = "d8ccae"
TWIST = "c2b48f"


def hex2rgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def tone(h, fct):
    c = hex2rgb(h)
    v = [x * fct for x in c] if fct <= 1 else [x + (255 - x) * (fct - 1) * 0.9 for x in c]
    return "#%02x%02x%02x" % tuple(max(0, min(255, round(x))) for x in v)


CURVED = [(1.00, 0.80), (0.80, 1.00), (0.40, 1.10)]
SLOPE = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]


def ogive(a0, length, radius, nose, meplat=0.6, steps=10):
    """Bullet outline from its base at a0: straight to the nose, then a tangent arc closing to a small flat tip."""
    pts = [(a0, radius), (a0 + length - nose, radius)]
    for i in range(1, steps + 1):
        t = i / steps
        r = radius * math.cos(t * math.pi / 2)
        pts.append((a0 + length - nose + nose * math.sin(t * math.pi / 2), max(r, meplat if i == steps else r)))
    return pts


class Round:
    def __init__(self, oal):
        self.oal = oal
        self.base = 128.0 + oal * S / 2
        self.defs, self.body = [], []

    def px(self, a, r):
        return (CX + r * S, self.base - a * S)

    def poly(self, pts, k=1.0):
        right = [self.px(a, r * k) for a, r in pts]
        left = [self.px(a, -r * k) for a, r in reversed(pts)]
        return " ".join("%.2f,%.2f" % p for p in right + left)

    def region(self, rid, pts, base, bands=CURVED):
        self.defs.append('<clipPath id="%sc"><polygon points="%s"/></clipPath>' % (rid, self.poly(pts)))
        self.body.append('<g clip-path="url(#%sc)">' % rid)
        self.body.append('<polygon points="%s" fill="%s"/>' % (self.poly(pts), tone(base, bands[0][1])))
        for k, fct in bands[1:]:
            self.body.append('<polygon points="%s" fill="%s"/>' % (self.poly(pts, k), tone(base, fct)))
        self.body.append("</g>")

    def write(self, name, tex_dir):
        os.makedirs(OUT, exist_ok=True)
        svg = os.path.join(OUT, name + ".svg")
        with open(svg, "w", encoding="utf-8") as f:
            f.write('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'
                    + "".join(self.defs) + "</defs>" + "".join(self.body) + "</svg>")
        ink = shutil.which("inkscape")
        if not ink:
            raise SystemExit("inkscape is needed to render " + svg)
        png = svg[:-4] + ".png"
        subprocess.run([ink, svg, "-o", png, "-w", "256", "-h", "256"], check=True, capture_output=True)
        os.makedirs(tex_dir, exist_ok=True)
        shutil.copy(png, os.path.join(tex_dir, name + ".png"))


def rimmed(name, tex, rim_d, rim_t, base_d, case_l, mouth_d, bullet_d, oal, bullet, case_col=BRASS,
           shoulder=None, nose=None, heel=False):
    """A rimmed case (straight, or bottlenecked when ``shoulder`` = (body end, neck diameter, neck start)) and its bullet."""
    r = Round(oal)
    f = 0.4
    r.region(name + "_rim", [(0, rim_d / 2 - f), (f, rim_d / 2), (rim_t, rim_d / 2)], case_col)
    if shoulder:
        body_end, neck_d, neck_a = shoulder
        r.region(name + "_body", [(rim_t, base_d / 2), (body_end, mouth_d / 2 if False else base_d / 2 * 0.97)], case_col)
        r.region(name + "_shoulder", [(body_end, base_d / 2 * 0.97), (neck_a, neck_d / 2)], case_col, SLOPE)
        r.region(name + "_neck", [(neck_a, neck_d / 2), (case_l, neck_d / 2)], case_col)
    else:
        r.region(name + "_body", [(rim_t, base_d / 2), (case_l, mouth_d / 2)], case_col)
    shown = oal - case_l
    if heel:
        # A heeled bullet is as wide as the case: it stands on the mouth.
        pts = ogive(case_l, shown, bullet_d / 2, nose or shown * 0.55, meplat=bullet_d * 0.18)
    else:
        pts = ogive(case_l, shown, bullet_d / 2, nose or shown * 0.7)
    r.region(name + "_bullet", pts, bullet)
    r.write(name, tex)


def minie(name, tex):
    """Paper cartridge: a 61 mm tube over the .58 ball and its powder, the powder end folded and twisted."""
    oal = 64.0
    r = Round(oal)
    tube_r = 15.4 / 2
    r.region(name + "_twist", [(0, 2.2), (2.5, 3.2), (5.0, tube_r * 0.82), (6.5, tube_r)], TWIST, SLOPE)
    r.region(name + "_tube", [(6.5, tube_r), (48.0, tube_r)], PAPER)
    # The ball's grooved base and nose push the paper out at the top; the tie sits in the second groove.
    r.region(name + "_tie", [(48.0, tube_r), (50.0, tube_r)], TWIST, GROOVE)
    r.region(name + "_ball", ogive(50.0, oal - 50.0, tube_r * 0.98, (oal - 50.0) * 0.75, meplat=1.4), PAPER)
    r.write(name, tex)


def main():
    ww = os.path.join(REPO, "Textures", "Weapons", "WildWest", "Ammo")
    gw = os.path.join(REPO, "Textures", "Weapons", "GreatWar", "Ammo")
    # .30-40 rimmed: case 58.8, rim 13.94, base 11.68, shoulder at 46.4 to a 8.58 neck at 49.5, OAL 78.2.
    rimmed("HD_Bullet_30Army", ww, 13.94, 1.65, 11.68, 58.8, 8.58, 7.82, 78.2, CUPRONICKEL,
           shoulder=(46.4, 8.58, 49.5), nose=12.0)
    # .44 Henry rimfire: copper case 22.9, rim 13.4, base 11.6, heeled lead bullet 11.3, OAL 34.7.
    rimmed("HD_Bullet_44Rimfire", ww, 13.4, 1.4, 11.6, 22.9, 11.4, 11.3, 34.7, LEAD, case_col=COPPER_CASE, heel=True)
    # .45-70: case 53.5, rim 15.2, base 12.85, mouth 12.17, lead round nose 11.63, OAL 64.8.
    rimmed("HD_Bullet_4570", ww, 15.2, 1.78, 12.85, 53.5, 12.17, 11.63, 64.8, LEAD, nose=8.5)
    # .30-18 Auto: rimless case 19.5, base 8.5, mouth 8.4, gilding round nose 7.85, OAL 29.0 (rim as wide as the base).
    rimmed("HD_Bullet_3018Auto", gw, 8.5, 1.1, 8.5, 19.5, 8.4, 7.85, 29.0, GILDING, nose=6.5)
    minie("HD_Bullet_58Minie", ww)
    # The 12 gauge buckshot shell from Ammo12ga, for the shotguns' loose rounds.
    shutil.copy(os.path.join(REPO, "ArtSource", "Ammo12ga", "output", "HD_Bullet_12Buck.png"), os.path.join(ww, "HD_Bullet_12Buck.png"))
    print("done", OUT)


if __name__ == "__main__":
    main()
