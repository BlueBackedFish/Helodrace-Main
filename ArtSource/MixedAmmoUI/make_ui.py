"""Mixed-ammunition editor parts: belt links, cloth belt pockets and top-down ammunition cans.

Same flat cel style as the round generators (ArtSource/Ammo127, Ammo556): every surface in three fixed tones
(edge / base / centre), no gradients, blur or translucency; containers and links have a dark outline like the
outlined .50 and 20 mm rounds. Output: Textures/UI/MixedAmmo/*.png.

The editor looks down on the belt lying flat: rounds side by side, tips up the screen, the belt running right into
an open can. Slot pieces (links, cloth) share the round's slot: canvas 128 x 256 maps to one slot, the round from
the tip at y=0 to the case head at y=256 (the editor draws rounds to fill the slot height). Case body of .50,
.30-06, 7.62 and 5.56 rounds spans about x 64 +- 20 and y 110-256; the 20 mm case runs from y=100.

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


# ---------------- Woven belt (M1917) ----------------
# One flat web colour; the pocket wrapped round each case is one step lighter.
WEB = "#8b7b52"
BRASS = "#c9a227"


def cloth_strip():
    """The belt itself, stretched along the whole row: one flat colour, outlined top and bottom."""
    b = [rect(0, 142, 128, 84, tone(WEB, 0.9)), rect(0, 142, 128, 2, LINE), rect(0, 224, 128, 2, LINE)]
    return svg(128, 256, "".join(b))


def cloth_pocket():
    """The pocket round one case, one step lighter; drawn at natural width over each round."""
    return svg(128, 256, rect(38, 144, 52, 80, tone(WEB, 1.1)))


def cloth_tab():
    b = [rect(0, 160, 52, 48, tone(BRASS, 0.75), 10), rect(4, 166, 44, 36, tone(BRASS, 1.0), 8),
         rect(10, 176, 30, 10, tone(BRASS, 1.2), 4), rect(0, 160, 52, 48, "none", 10, LINE, 2),
         rect(44, 142, 20, 84, tone(WEB, 0.9)), rect(44, 142, 20, 84, "none", 0, LINE, 2)]
    return svg(64, 256, "".join(b))


# ---------------- Rigid feed strip (11 mm Hotchkiss) ----------------
# A flat metal strip under the rounds with a lightening slot between them; spring claws bent up from the strip hold
# each case body at two places. The back is stretched to the round spacing, the claws keep their natural width.

def strip_back():
    b = [rect(0, 62, 128, 188, tone(STEEL, 0.72)), rect(0, 70, 128, 172, tone(STEEL, 0.9)),
         rect(0, 62, 128, 2, LINE), rect(0, 248, 128, 2, LINE)]
    for x in (-16, 112):
        b.append(rect(x, 156, 32, 40, tone(STEEL, 0.45), 8))
    return svg(128, 256, "".join(b))


def strip_claws():
    b = []
    for y in (128, 206):
        for x in (36, 78):
            b.append(rect(x, y, 14, 22, tone(STEEL, 1.12), 3, LINE, 2))
    return svg(128, 256, "".join(b))


# ---------------- M14A2 link (20 mm) ----------------
# A neck ring round the case mouth, a sleeve round the case body with a long window, and a flat spring clip with
# an H-shaped cut-out joining each link to the next between the rounds.
LINK20 = "#34363a"


def m14a2_back():
    b = []
    for x0, x1 in ((86, 128), (0, 42)):
        b.append(rect(x0, 118, x1 - x0, 44, tone(LINK20, 0.85)))
        b.append(rect(x0, 118, x1 - x0, 44, "none", 0, LINE, 2))
    # H cut-out centred on the slot edge (drawn in both halves)
    for x0 in (104, -24):
        b.append(rect(x0, 128, 9, 24, tone(LINK20, 0.4)))
        b.append(rect(x0 + 39, 128, 9, 24, tone(LINK20, 0.4)))
        b.append(rect(x0 + 9, 136, 30, 8, tone(LINK20, 0.4)))
    return svg(128, 256, "".join(b))


def m14a2_front():
    b = [cyl_v(40, 100, 48, 22, LINK20, 4)]                          # neck ring
    b.append(cyl_v(34, 154, 60, 94, LINK20, 6))                      # body sleeve
    b.append(rect(58, 176, 12, 56, tone(LINK20, 0.4), 3))            # sleeve window
    b.append(rect(34, 154, 60, 10, tone(LINK20, 0.62)))              # sleeve lip
    b.append(rect(34, 154, 60, 94, "none", 6, LINE, 2))
    return svg(128, 256, "".join(b))


# ---------------- Ammunition cans, top-down ----------------
# All Flat Dark Earth. Open can on the left (rim, dark interior with the folded belt's top layer) and its lid
# lying open beyond the hinge on the right. Proportions follow each can; the editor sets the overall size.
FDE = "#9a8662"
CAVITY = "#2a2620"


def can_top(w, lid, h=280):
    """Open can from above, interior left empty: the editor runs the belt's next rounds into it in one row."""
    W = w + lid + 8
    b = []
    lx = w + 6
    b.append(flat(lx, 4, lid, h - 8, FDE, 0.92))
    b.append(rect(lx + 10, 14, lid - 20, h - 28, tone(FDE, 0.7), 4))
    b.append(rect(lx + 14, 18, lid - 28, h - 36, tone(FDE, 0.95), 3))
    b.append(rect(lx + lid - 6, h * 0.42, 10, h * 0.16, tone(FDE, 0.6), 2, LINE, 1.5))
    for y in (h * 0.2, h * 0.5, h * 0.8):
        b.append(rect(w - 2, y - 8, 12, 16, tone(STEEL, 0.7), 2, LINE, 1.5))
    b.append(rect(0, 0, w, h, tone(FDE, 0.72), 8))
    b.append(rect(5, 5, w - 10, h - 10, tone(FDE, 1.08), 6))
    b.append(rect(14, 14, w - 28, h - 28, CAVITY, 3))
    b.append(rect(14, 14, w - 28, 8, tone(CAVITY, 0.6)))             # shadow under the far wall
    b.append(rect(14, 14, w - 28, h - 28, "none", 3, LINE, 2))
    b.append(rect(w * 0.35, -2, w * 0.3, 8, tone(STEEL, 0.6), 3, LINE, 1.5))
    b.append(rect(0, 0, w, h, "none", 8, LINE, 3))
    return svg(int(W) + 2, int(h) + 2, f'<g transform="translate(1,1)">{"".join(b)}</g>')


# Cans share one height (a round length and a little more inside, see the editor); they differ in width.
PARTS = {
    "HD_MixedAmmo_LinkBack": link_back, "HD_MixedAmmo_LinkFront": link_front,
    "HD_MixedAmmo_ClothStrip": cloth_strip, "HD_MixedAmmo_ClothPocket": cloth_pocket, "HD_MixedAmmo_ClothTab": cloth_tab,
    "HD_MixedAmmo_StripBack": strip_back, "HD_MixedAmmo_StripClaws": strip_claws,
    "HD_MixedAmmo_M14A2Back": m14a2_back, "HD_MixedAmmo_M14A2Front": m14a2_front,
    "HD_MixedAmmo_CanLmg": lambda: can_top(190, 95),
    "HD_MixedAmmo_Can30": lambda: can_top(230, 115),
    "HD_MixedAmmo_Can50": lambda: can_top(290, 145),
    "HD_MixedAmmo_CanCrows": lambda: can_top(330, 165),
    "HD_MixedAmmo_Can20": lambda: can_top(370, 185),
}


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(GAME, exist_ok=True)
    for f in os.listdir(GAME):
        if f.endswith(".png"): os.remove(os.path.join(GAME, f))  # Rounds/ is make_rounds.py's
    for f in os.listdir(OUT): os.remove(os.path.join(OUT, f))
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
