"""Mixed-ammunition editor parts: belt links, cloth belt pockets, ammunition containers and the M167 feed chute.

Same flat cel style as the round generators (ArtSource/Ammo127, Ammo556): every surface in three fixed tones
(edge / base / centre), no gradients, blur or translucency; containers and links have a dark outline like the
outlined .50 and 20 mm rounds. Output: Textures/UI/MixedAmmo/*.png.

Slot pieces (link, cloth, chute) share the round's slot: canvas 128 x 256 maps to one slot, the round standing
from the tip at y=0 to the case head at y=256 (the editor draws rounds to fill the slot height). Case body of
.50, .30-06, 7.62 and 5.56 rounds spans about x 64 +- 20 and y 110-256 in this frame. The chute canvas is
128 x 320 with the round from y=32 to 288, so its rails clear the tip and head.

    python ArtSource/MixedAmmoUI/make_ui.py
"""
import os, shutil, subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
GAME = os.path.normpath(os.path.join(HERE, "..", "..", "Textures", "UI", "MixedAmmo"))
LINE = "#18191a"


def rgb(h): return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def tone(h, f):
    c = rgb(h.lstrip("#"))
    v = [x * f for x in c] if f <= 1 else [x + (255 - x) * (f - 1) * 0.9 for x in c]
    return "#%02x%02x%02x" % tuple(max(0, min(255, round(x))) for x in v)


def rect(x, y, w, h, fill, rx=0, stroke=None, sw=0):
    s = f' stroke="{stroke}" stroke-width="{sw}"' if stroke else ""
    return f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{h:.1f}" rx="{rx}" fill="{fill}"{s}/>'


def poly(pts, fill, stroke=None, sw=0):
    s = f' stroke="{stroke}" stroke-width="{sw}" stroke-linejoin="round"' if stroke else ""
    return f'<polygon points="{" ".join(f"{x:.1f},{y:.1f}" for x, y in pts)}" fill="{fill}"{s}/>'


def cyl_v(x, y, w, h, base, rx=0, outline=True):
    """Vertical-axis curved surface seen side-on: dark edges, base, light centre (three flat tones)."""
    out = [rect(x, y, w, h, tone(base, 0.72), rx)]
    out.append(rect(x + w * 0.14, y, w * 0.72, h, tone(base, 0.95)))
    out.append(rect(x + w * 0.36, y, w * 0.22, h, tone(base, 1.14)))
    if outline: out.append(rect(x, y, w, h, "none", rx, LINE, 2))
    return "".join(out)


def cyl_h(x, y, w, h, base, outline=True, sw=2):
    """Horizontal-axis curved surface (rails, drum): tones run top to bottom."""
    out = [rect(x, y, w, h, tone(base, 0.72))]
    out.append(rect(x, y + h * 0.14, w, h * 0.72, tone(base, 0.95)))
    out.append(rect(x, y + h * 0.26, w, h * 0.2, tone(base, 1.14)))
    if outline: out.append(rect(x, y, w, h, "none", 0, LINE, sw))
    return "".join(out)


def flat(x, y, w, h, base, lit=1.0, rim=0.75, sw=2, rx=0):
    """Flat panel: base face with a darker rim band, outlined."""
    return (rect(x, y, w, h, tone(base, rim), rx) + rect(x + 3, y + 3, w - 6, h - 6, tone(base, lit), max(0, rx - 2))
            + rect(x, y, w, h, "none", rx, LINE, sw))


def svg(w, h, body):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}">{body}</svg>'


STEEL = "#8d9196"
PHOS = "#4a4b45"   # phosphate-finished link steel


# ---------------- M9 / M13 metal link ----------------
# Each round sits in the single loop of one link and the double loop of the next. Side-on, three bands cross the
# case body; the bridge joining neighbouring links lies between the rounds, behind them.

def link_back():
    b = []
    for x0, x1 in ((84, 128), (0, 44)):
        b.append(rect(x0, 136, x1 - x0, 78, tone(PHOS, 0.62)))
        b.append(rect(x0, 146, x1 - x0, 58, tone(PHOS, 0.8)))
        # punched relief in the bridge
        b.append(rect(x0 + 8 if x0 else x0, 162, (x1 - x0) - 8, 26, tone(PHOS, 0.45)))
        b.append(rect(x0, 136, x1 - x0, 78, "none", 0, LINE, 2))
    return svg(128, 256, "".join(b))


def link_front():
    b = []
    for y, h in ((134, 16), (160, 30), (200, 16)):
        b.append(cyl_v(38, y, 52, h, PHOS, 3))
    # loop lips (spring edge) on the single loop
    b.append(rect(38, 160, 52, 3, tone(PHOS, 1.3)))
    return svg(128, 256, "".join(b))


# ---------------- M1917 woven belt ----------------
WEB = "#8b7b52"
BRASS = "#c9a227"


def cloth_front():
    b = [rect(0, 142, 128, 84, tone(WEB, 0.82))]
    for y in range(150, 220, 5):     # weave
        b.append(rect(0, y, 128, 1.5, tone(WEB, 0.74)))
    b.append(cyl_v(36, 142, 56, 84, WEB, 0, False))   # pocket over the case
    for y in range(150, 220, 5):
        b.append(rect(36, y, 56, 1.2, tone(WEB, 0.86)))
    b.append(rect(0, 142, 128, 9, tone(WEB, 0.62)))   # hems
    b.append(rect(0, 217, 128, 9, tone(WEB, 0.62)))
    for x in (2, 125):                                  # pocket seams
        for y in range(152, 216, 8):
            b.append(rect(x - 1, y, 2, 5, tone(WEB, 1.35)))
    for y in (146, 221):                                # hem stitching
        for x in range(2, 128, 9):
            b.append(rect(x, y, 5, 1.6, tone(WEB, 1.35)))
    # brass spacer between pockets, showing at the hems
    for x0, w in ((0, 3), (125, 3)):
        b.append(rect(x0, 136, w, 8, BRASS))
        b.append(rect(x0, 224, w, 8, BRASS))
    b.append(rect(0, 142, 128, 84, "none", 0, LINE, 2))
    return svg(128, 256, "".join(b))


def cloth_tab():
    b = [rect(0, 160, 52, 48, tone(BRASS, 0.75), 10), rect(4, 166, 44, 36, tone(BRASS, 1.0), 8),
         rect(10, 176, 30, 10, tone(BRASS, 1.2), 4), rect(0, 160, 52, 48, "none", 10, LINE, 2),
         rect(44, 150, 20, 68, tone(WEB, 0.62)), rect(44, 150, 20, 68, "none", 0, LINE, 2)]
    return svg(64, 256, "".join(b))


# ---------------- M167 linkless feed chute ----------------
CHUTE = "#4d5537"


def chute_back():
    b = [rect(0, 22, 128, 276, tone(CHUTE, 0.38))]
    for x in (20, 108):                                  # carrier guides
        b.append(rect(x - 3, 22, 6, 276, tone(CHUTE, 0.5)))
    return svg(128, 320, "".join(b))


def chute_front():
    b = [cyl_h(0, 0, 128, 26, CHUTE), cyl_h(0, 294, 128, 26, CHUTE)]
    # articulated joint at each segment end with rivets
    for x0 in (0, 116):
        for y0 in (0, 294):
            b.append(rect(x0, y0 - 3, 12, 32, tone(CHUTE, 0.6)))
            b.append(rect(x0 + 3, y0 + 4, 6, 6, tone(STEEL, 1.1)))
            b.append(rect(x0 + 3, y0 + 18, 6, 6, tone(STEEL, 1.1)))
            b.append(rect(x0, y0 - 3, 12, 32, "none", 0, LINE, 2))
    return svg(128, 320, "".join(b))


def chute_drum():
    """End of the ammunition drum the chute leaves from (horizontal cylinder side-on, ribbed)."""
    w, h = 256, 320
    b = [cyl_h(10, 30, 236, 260, CHUTE, sw=3)]
    for x in range(34, 236, 34):
        b.append(rect(x, 30, 9, 260, tone(CHUTE, 0.6)))
        b.append(rect(x + 2, 30, 3, 260, tone(CHUTE, 1.05)))
    b.append(flat(0, 18, 22, 284, CHUTE, 0.9))               # end cap
    b.append(flat(220, 100, 36, 120, CHUTE, 0.85))           # exit unit
    b.append(rect(80, 120, 90, 22, "#d8c24a"))                # stencil band
    b.append(rect(86, 150, 60, 10, "#d8c24a"))
    return svg(w, h, "".join(b))


def chute_feeder():
    """Gun feeder at the end of the chute: housing with the feed sprocket."""
    w, h = 192, 320
    b = [flat(40, 10, 140, 300, CHUTE, 0.92, sw=3)]
    b.append(rect(0, 22, 44, 276, tone(CHUTE, 0.38)))
    b.append(cyl_h(0, 0, 44, 26, CHUTE))
    b.append(cyl_h(0, 294, 44, 26, CHUTE))
    b.append(f'<circle cx="110" cy="160" r="54" fill="{tone(STEEL, 0.6)}" stroke="{LINE}" stroke-width="3"/>')
    b.append(f'<circle cx="110" cy="160" r="40" fill="{tone(STEEL, 0.9)}"/>')
    for i in range(8):
        import math
        a = math.radians(i * 45)
        b.append(f'<circle cx="{110 + 47 * math.cos(a):.1f}" cy="{160 + 47 * math.sin(a):.1f}" r="7" fill="{tone(STEEL, 0.45)}"/>')
    b.append(f'<circle cx="110" cy="160" r="14" fill="{tone(STEEL, 1.2)}" stroke="{LINE}" stroke-width="2"/>')
    b.append(rect(60, 26, 100, 18, tone(CHUTE, 0.6)))
    b.append(rect(60, 276, 100, 18, tone(CHUTE, 0.6)))
    return svg(w, h, "".join(b))


# ---------------- Containers ----------------
OD = "#4b5320"
TAN = "#b09a68"
YEL = "#e1c845"


def can(base, w=320, h=256, bracket=False):
    """M2A1-pattern can side-on, lid swung open against its hinge; belt leaves through the open top."""
    top, x0, x1 = 78, 22, 298
    b = []
    # lid standing open at the hinge end (seen edge-on) with its latch lever
    b.append(flat(x0 - 2, top - 66, 16, 70, base, 0.9))
    b.append(rect(x0 + 12, top - 50, 22, 8, tone(base, 0.6), 2, LINE, 1.5))
    # body
    b.append(flat(x0, top, x1 - x0, h - top - 12, base, 1.0, 0.78, 3))
    b.append(rect(x0 + 18, top + 30, x1 - x0 - 36, h - top - 72, tone(base, 0.88), 6))      # stamped panel
    b.append(rect(x0 + 24, top + 36, x1 - x0 - 48, h - top - 84, tone(base, 1.07), 4))
    b.append(cyl_h(x0 - 4, top - 4, x1 - x0 + 8, 16, base, sw=2))                            # rolled lip
    b.append(rect(x0 + 6, h - 24, x1 - x0 - 12, 10, tone(base, 0.6)))                          # skid
    # latch housing at the open end and hinge knuckles
    b.append(flat(x1 - 16, top + 8, 22, 42, base, 0.8))
    for y in (top + 18, top + 34): b.append(rect(x0 - 6, y, 8, 10, tone(STEEL, 0.7), 1, LINE, 1.5))
    # stencilled lot marking
    for i, ww in enumerate((120, 84, 100)):
        b.append(rect(x0 + 44, top + 52 + i * 16, ww, 8, YEL))
    if bracket:
        b.append(flat(x0 - 10, h - 16, x1 - x0 + 20, 16, "#3a3d40", 0.95))
        for x in (x0 + 30, x1 - 50): b.append(flat(x, h - 40, 20, 28, "#3a3d40", 0.9))
    return svg(w, h, "".join(b))


WOOD = "#8a5a2f"


def wood_box():
    w, h, top, x0, x1 = 320, 256, 82, 18, 302
    b = [flat(x0 - 2, top - 72, 18, 76, WOOD, 0.9)]                    # lid open on its hinge
    for i in range(3):                                                   # planks
        y = top + i * 54
        b.append(rect(x0, y, x1 - x0, 54, tone(WOOD, 0.95 if i % 2 else 1.05)))
        for gy in (y + 12, y + 27, y + 41):                              # grain
            b.append(rect(x0 + 14 + (i * 23) % 40, gy, x1 - x0 - 60, 2, tone(WOOD, 0.8)))
        b.append(rect(x0, y + 52, x1 - x0, 2, tone(WOOD, 0.55)))
    for x in (x0, x1 - 24):                                              # end cleats
        b.append(flat(x, top, 24, h - top - 12, WOOD, 0.85))
        for y in (top + 14, top + 80, h - 34): b.append(rect(x + 9, y, 6, 6, tone(STEEL, 0.7)))
    b.append(rect(x0, top, x1 - x0, h - top - 12, "none", 0, LINE, 3))
    b.append(rect(x0 + 40, top - 6, x1 - x0 - 80, 8, tone(STEEL, 0.65), 0, LINE, 1.5))   # top strap
    b.append(f'<path d="M{x1 - 70},{top + 70} q24,-26 48,0" fill="none" stroke="{tone("#b49a62", 0.9)}" stroke-width="7"/>')
    for i, ww in enumerate((96, 70)):
        b.append(rect(x0 + 60, top + 96 + i * 16, ww, 8, "#2b2116"))
    return svg(w, h, "".join(b))


def belt_box():
    """Hard 200-round light machine gun box: moulded ribs, feed flap, clip."""
    w, h, top, x0, x1 = 256, 256, 70, 20, 236
    b = [flat(x0, top, x1 - x0, h - top - 14, TAN, 1.0, 0.76, 3, 14)]
    for x in range(x0 + 30, x1 - 20, 34):
        b.append(rect(x, top + 20, 10, h - top - 60, tone(TAN, 0.84), 3))
        b.append(rect(x + 2, top + 20, 3, h - top - 60, tone(TAN, 1.12)))
    b.append(flat(x1 - 70, top - 12, 66, 22, TAN, 0.85, 0.7, 2, 4))      # feed flap
    b.append(flat(x0 + 20, top + 6, 30, 18, "#3b3b38", 0.95, 0.7, 2, 3))  # clip
    return svg(w, h, "".join(b))


PARTS = {
    "HD_MixedAmmo_LinkBack": link_back, "HD_MixedAmmo_LinkFront": link_front,
    "HD_MixedAmmo_ClothFront": cloth_front, "HD_MixedAmmo_ClothTab": cloth_tab,
    "HD_MixedAmmo_ChuteBack": chute_back, "HD_MixedAmmo_ChuteFront": chute_front,
    "HD_MixedAmmo_ChuteDrum": chute_drum, "HD_MixedAmmo_ChuteFeeder": chute_feeder,
    "HD_MixedAmmo_CanM2A1": lambda: can(OD), "HD_MixedAmmo_CanCrows": lambda: can(TAN, bracket=True),
    "HD_MixedAmmo_BoxWood": wood_box, "HD_MixedAmmo_BoxBelt": belt_box,
}


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(GAME, exist_ok=True)
    ink = shutil.which("inkscape")
    if not ink: raise SystemExit("inkscape is required")
    for name, fn in PARTS.items():
        p = os.path.join(OUT, name + ".svg")
        open(p, "w", encoding="utf-8").write(fn())
        png = os.path.join(OUT, name + ".png")
        subprocess.run([ink, p, "-o", png], check=True, capture_output=True)
        shutil.copy(png, os.path.join(GAME, name + ".png"))
    print("done", GAME)


if __name__ == "__main__":
    main()
