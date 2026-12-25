"""Turn the traced ArtSource/MP5Vector/mp5.svg into flat areas and add the parts the model lacks; run once after each trace.

A traced object starts with its whole outline. ``flat`` keeps only that outline in one colour and lays hand-drawn areas
over it, clipped to it, so no contour-like depth bands remain on the furniture, sights, scope and suppressor. Points are
gun centimetres (forward, up) read off the model.

The integral suppressor set (barrel, handguard, suppressor) is not in the model. Its lengths and heights come from the
old game art (Textures/Weapons/Modular, HD_Barrel_MP5SD, HD_HandGuard_MP5SD, HD_Supp_MP5SD at 10.4 px/cm) and the
published 146 mm barrel with 30 ports. The claw mount's rail is drawn to MIL-STD-1913 pitch on the receiver's own lugs.

    python -I ArtSource/MP5Vector/finish_art.py
"""
import json
import math
import os
import re
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
SVG = os.path.join(HERE, "mp5.svg")
NS = "http://www.w3.org/2000/svg"
INK = "{http://www.inkscape.org/namespaces/inkscape}label"
K = 24.04592
M = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]     # parkerized metal, dark to light
P = ["#19191a", "#202022", "#28282a", "#313133", "#3a3a3c", "#444447"]     # black plastic
S = ["#66686b", "#717377", "#7e8083"]                                     # bare steel: bolt, muzzle lugs
GLASS = "#8b959b"
RED, WHITE = "#b23a2e", "#c8c8c3"                                        # paint in the engraved selector marks


def q(tag):
    return "{%s}%s" % (NS, tag)


def X(f):
    return 100 + (f + 31.58) * K


def Y(u):
    return 400 - (u - 18.95) * K


def poly(*pts):
    return "M" + " L".join("%.2f,%.2f" % (X(f), Y(u)) for f, u in pts) + " Z"


def rect(f0, f1, u0, u1, r=0.0):
    """A box, its corners rounded by r cm."""
    x0, x1, y0, y1, r = X(f0), X(f1), Y(u1), Y(u0), r * K
    if not r:
        return "M%.2f,%.2f H%.2f V%.2f H%.2f Z" % (x0, y0, x1, y1, x0)
    a = "A%.2f,%.2f 0 0 1 " % (r, r)
    return "M%.2f,%.2f H%.2f %s%.2f,%.2f V%.2f %s%.2f,%.2f H%.2f %s%.2f,%.2f V%.2f %s%.2f,%.2f Z" % (
        x0 + r, y0, x1 - r, a, x1, y0 + r, y1 - r, a, x1 - r, y1, x0 + r, a, x0, y1 - r, y0 + r, a, x0 + r, y0)


def ring(f, u, r):
    x, y, r = X(f), Y(u), r * K
    return "M%.2f,%.2f A%.2f,%.2f 0 1 1 %.2f,%.2f A%.2f,%.2f 0 1 1 %.2f,%.2f Z" % (x - r, y, r, r, x + r, y, r, r, x - r, y)


def tube(f0, f1, r, chamfer=0.0, u=18.95):
    """A turned section about the bore, its front edge chamfered."""
    c = chamfer
    return poly((f0, u + r), (f1 - c, u + r), (f1, u + r - c), (f1, u - r + c), (f1 - c, u - r), (f0, u - r))


# points read off the inspection renders (32 px/cm from forward -16, up 27)
def A(x, y):
    return x / 32 - 16, 27 - y / 32


class Drawing:
    def __init__(self):
        self.tree = ET.parse(SVG)
        self.root = self.tree.getroot()
        self.layer = next(g for g in self.root.findall(q("g")) if g.get(INK) == "parts")
        self.defs = self.root.find(q("defs"))
        if self.defs is None:
            self.defs = ET.Element(q("defs"), {"id": "defs"})
            self.root.insert(0, self.defs)
        self.n = 0

    def group(self, part, after=None):
        name = "g_mp5_" + part
        for g in self.layer.findall(q("g")):
            if g.get(INK) == name:
                return g
        g = ET.Element(q("g"), {"id": name, INK: name})
        kids = [c.get(INK) for c in self.layer]
        self.layer.insert(kids.index("g_mp5_" + after) + 1, g)
        return g

    def path(self, parent, d, colour, line=0.0):
        self.n += 1
        style = "fill:%s;fill-rule:evenodd;stroke:none" % colour
        if line:
            style = "fill:none;stroke:%s;stroke-width:%.2f;stroke-linecap:round;stroke-linejoin:round" % (colour, line * K)
        return ET.SubElement(parent, q("path"), {"id": "mp5_hand_%d" % self.n, "d": d, "style": style})

    def object(self, part, name):
        return next(g for g in self.group(part) if g.get(INK) == name)

    def flat(self, part, name, colour, areas=()):
        """areas: (path, colour) or (path, colour, line width in cm), laid over the outline and clipped to it."""
        g = self.object(part, name)
        base = list(g)[0]
        for c in list(g)[1:]:
            g.remove(c)
        base.set("style", "fill:%s;fill-rule:evenodd;stroke:none" % colour)
        if areas:
            cid = "clip_" + re.sub(r"\W", "_", g.get("id"))
            clip = ET.SubElement(self.defs, q("clipPath"), {"id": cid, "clipPathUnits": "userSpaceOnUse"})
            ET.SubElement(clip, base.tag, {k: v for k, v in base.attrib.items() if k in ("d", "cx", "cy", "r")}
                          | {"clip-rule": "evenodd"})
            over = ET.SubElement(g, q("g"), {"id": cid + "_areas", "clip-path": "url(#%s)" % cid})
            for a in areas:
                self.path(over, *a)
        return g

    def drop(self, part, *names):
        g = self.group(part)
        for n in names:
            g.remove(self.object(part, n))

    def save(self):
        ET.indent(self.layer, space="  ", level=1)
        self.tree.write(SVG, xml_declaration=True, encoding="utf-8")


def selector(d):
    """The ambidextrous selector with its engraved bullet marks; the model has a lever on the left side only.

    Places and colours follow a photograph of that housing: a long box of seven red bullets above the hub (automatic), one
    red bullet ahead of it (single shots), one white bullet crossed out below it (safe). The red bullets are outlines,
    and inside the boxes is the bare housing. The lever has the outline of the model's own (50 px/cm from forward -4, up 19), raised so that the white line on its hub points at single shots.
    """
    housing, lever = d.group("trigger_group"), d.object("trigger_group", "fire_selector_lever")
    for c in list(lever):
        lever.remove(c)
    housing.remove(lever)
    housing.append(lever)                                # over the housing: the traced axle end showed through a hole in it

    def box(f0, f1, u, count, colour, crossed=False, hollow=False):
        h = 0.36                                         # half height of the box
        d.path(lever, rect(f0, f1, u - h, u + h), colour, 0.09)
        step = (f1 - f0 - 0.2) / count
        for i in range(count):                           # bullets, nose toward the muzzle
            a, r = f0 + 0.1 + step * i + 0.06, 0.17
            b = a + step - 0.12
            d.path(lever, "M%.2f,%.2f H%.2f Q%.2f,%.2f %.2f,%.2f Q%.2f,%.2f %.2f,%.2f H%.2f Z" % (
                X(a), Y(u + r), X(b - 0.3), X(b - 0.08), Y(u + r), X(b), Y(u), X(b - 0.08), Y(u - r), X(b - 0.3), Y(u - r), X(a)), colour, *([0.07] if hollow else []))
        if crossed:
            for tone, width in ((P[3], 0.2), (colour, 0.08)):    # an edge in the housing colour keeps the cross clear of the bullet
                for s in (1, -1):
                    d.path(lever, "M%.2f,%.2f L%.2f,%.2f" % (X(f0 + 0.1), Y(u - s * (h - 0.1)), X(f1 - 0.1), Y(u + s * (h - 0.1))), tone, width)

    box(2.45, 9.05, 16.42, 7, RED, hollow=True)
    box(6.25, 7.45, 14.35, 1, RED, hollow=True)
    box(4.05, 5.25, 13.15, 1, WHITE, crossed=True)

    turn = math.radians(16)

    def F(*pts):
        out = []
        for x, y in pts:                                 # turned about the hub, thumb piece up
            dx, dy = (x - 432) / 50, (207 - y) / 50
            out.append((4.64 + dx * math.cos(turn) + dy * math.sin(turn), 14.86 - dx * math.sin(turn) + dy * math.cos(turn)))
        return out

    thumb = [(313, 230), (290, 234), (275, 232), (268, 220), (272, 200), (293, 183), (320, 177), (363, 169)]
    d.path(lever, poly(*F(*thumb, (435, 161), (467, 177), (477, 210), (463, 240), (430, 251), (386, 243), (350, 237))), M[5])
    d.path(lever, poly(*F(*thumb, (350, 237))), M[4])
    d.path(lever, poly(*F((432, 203), (475, 203), (475, 210), (432, 210))), WHITE)


def furniture(d):
    # slim handguard: two collars and three flutes narrowing toward the muzzle
    flute = lambda r, f, h: poly((20.45, A(0, r)[1]), (31.95, A(0, f)[1]), (31.95, A(0, f + h * 0.7)[1]), (20.45, A(0, r + h)[1]))
    d.flat("handguard_slim", "forearm", P[3], [
        (rect(19.0, 20.3, 16, 22), P[4]), (flute(212, 206, 14), P[1]), (flute(248, 233, 14), P[1]), (flute(284, 261, 14), P[1]),
        (rect(32.1, 34.2, 16, 22), P[4])])
    # wide handguard with the lamp under its nose (37.5 px/cm from forward 19, up 22.03)
    B = lambda x, y: (x / 37.5 + 19, 22.03 - (y - 1200) / 37.5)
    d.flat("handguard_light", "custom_forearm", P[3], [
        (poly(B(0, 1225), B(48, 1225), B(48, 1420), B(0, 1420)), P[4]),
        (poly(B(300, 1360), B(394, 1410), B(565, 1410), B(565, 1480), B(380, 1480), B(290, 1420)), P[2]),
        (poly(B(394, 1290), B(520, 1290), B(546, 1385), B(394, 1385)), P[1]),
        (poly(B(560, 1350), B(592, 1350), B(592, 1480), B(560, 1480)), P[1]),
        (poly(B(592, 1350), B(743, 1350), B(743, 1490), B(592, 1490)), P[3]),
        (poly(B(628, 1350), B(638, 1350), B(638, 1490), B(628, 1490)), P[1]),
        (poly(B(690, 1350), B(700, 1350), B(700, 1490), B(690, 1490)), P[1]),
        (poly(B(743, 1350), B(842, 1350), B(842, 1490), B(743, 1490)), P[1]),
        (poly(B(842, 1350), B(860, 1350), B(860, 1490), B(842, 1490)), GLASS)])
    d.path(d.object("handguard_light", "custom_forearm"), ring(33.4, 20.21, 0.33), M[5])

    # trigger housing: grip and guard a step darker; the side is flat, as on the housing with bullet marks
    grip = poly(A(330, 700), A(430, 380), A(470, 425), A(520, 455), A(642, 466), A(632, 520), A(640, 545), A(560, 800), A(300, 800))
    guard = poly(A(628, 500), A(642, 466), A(690, 459), A(832, 459), A(842, 466), A(870, 466), A(880, 459), A(870, 640), A(640, 640), A(605, 552))
    d.flat("trigger_group", "grip_housing", P[3], [(grip, P[2]), (guard, P[1]), (poly(A(400, 316), A(548, 316), A(548, 387), A(400, 387)), P[4])])
    selector(d)

    # fixed stock (40 px/cm from forward -32.37, up 24)
    C = lambda x, y: (x / 40 - 32.37, 24 - y / 40)
    d.flat("stock_a2", "custom_stock", P[3], [
        (poly(C(0, 150), C(68, 150), C(96, 700), C(0, 700)), P[1]),
        (poly(C(973, 250), C(976, 205), C(1000, 163), C(1060, 127), C(1205, 127), C(1290, 178), C(1290, 266), C(1200, 293), C(1020, 293), C(993, 284)), P[5])])
    g = d.object("stock_a2", "custom_stock")
    for f in (-17.0, -13.3):      # the bushings that keep the take-down pins, from the old art
        d.path(g, ring(f, 15.3, 0.55), M[1])
        d.path(g, ring(f, 15.3, 0.4), M[5])
    d.path(g, ring(-3.87, 15.95, 0.68), M[1])
    d.path(g, ring(-3.87, 15.95, 0.5), M[5])

    # retractable stock: shoulder piece with its rubber edge, bare arms, the receiver cap
    D = lambda x, y: (x / 32 - 31, 27 - y / 32)
    d.flat("stock_a3", "retractable_buttstock", P[3], [
        (poly(D(60, 150), D(96, 150), D(94, 330), D(84, 480), D(76, 660), D(40, 660)), P[1]),
        (rect(-24.78, 0, 17.5, 19.65), M[5])])
    d.flat("stock_a3", "back_plate_assembly", M[3], [
        (poly(A(200, 100), A(268, 100), A(268, 235), A(200, 235)), M[2]),
        (poly(A(180, 303), A(262, 303), A(300, 385), A(300, 400), A(180, 400)), M[1]),
        (poly(A(314, 100), A(345, 100), A(345, 240), A(314, 240)), M[4])])


def sights(d):
    d.flat("rear_sight", "rear_sight_assembly", M[2], [(poly(A(524, 58), A(588, 77), A(572, 124), A(512, 106)), M[4])])
    d.drop("rear_sight", "clamping_screw")
    for part, name in (("front_sight", "front_sight_tower"), ("front_sight_sd", "front_sight_tower_sd")):
        d.flat(part, name, M[2], [(poly(A(1600, 40), A(1670, 40), A(1670, 112), A(1600, 112)), M[4])])
    # scope: one flat tone per turned section (40 px/cm from forward -3.4, up 31.8)
    B = lambda x, y: (x / 40 - 3.4, 31.8 - (y - 730) / 40)
    box = lambda x0, x1, y0, y1: poly(B(x0, y0), B(x1, y0), B(x1, y1), B(x0, y1))
    d.flat("scope", "custom_scope", M[3], [
        (box(320, 850, 910, 1200), M[2]),
        (box(20, 82, 780, 935), M[1]), (box(82, 166, 780, 925), M[4]), (box(840, 922, 780, 925), M[4]), (box(922, 990, 780, 935), M[1]),
        (box(323, 330, 780, 912), M[1]),
        (box(545, 645, 760, 797), M[4]), (box(545, 645, 797, 803), M[1]),
        (box(415, 470, 960, 1160), M[4]), (box(716, 770, 960, 1160), M[4])])
    g = d.object("scope", "custom_scope")
    d.path(g, ring(*B(511, 857), 1.0), M[1])
    d.path(g, ring(*B(511, 857), 0.86), M[5])


def metal(d):
    d.flat("suppressor", "custom_suppressor", M[2], [(rect(35, 39.05, 16, 22), M[1]), (rect(62.2, 63, 16, 22), M[1])])
    d.flat("barrel", "barrel", M[4], [(rect(37.55, 39.4, 17, 21), S[0])])
    d.flat("receiver_inner", "receiver_far", M[0])
    d.flat("bolt", "bolt_carrier", S[0])
    d.flat("bolt", "bolt_head", S[2])
    d.flat("bolt", "extractor", M[4])
    d.drop("bolt", "clamping_sleeve 1", "pins", "roller_lockers_holder_plate", "extractor_spring", "firing_pin_spring")
    # tube: thick rear and front ends, the slotted middle, the thin nose under the sight
    for part, name in (("cocking_tube", "cocking_lever_housing"), ("cocking_tube_sd", "cocking_lever_housing_sd")):
        d.flat(part, name, M[3], [(rect(17, 20.25, 19, 23), M[4]), (rect(29.4, 32.5, 20.5, 23), M[4]), (rect(32.5, 37, 20.5, 23), M[2])])
    d.path(d.group("cocking_tube_sd"), rect(34.99, 36.10, 20.66, 22.40, 0.12), M[1])
    # magazines: the pressed groove beside the front edge
    d.flat("magazine_30", "magazine", M[2], [(
        "M" + " L".join("%.2f,%.2f" % (X(f), Y(u)) for f, u in (A(990, 330), A(1012, 430), A(1024, 487), A(1055, 588), A(1100, 692), A(1155, 790), A(1192, 850))), M[0], 0.34)])
    E = lambda x, y: ((x - 1330) / 30 + 11, 19 - y / 30)
    down = lambda n: (12.4 + 0.1895 * n + 0.9819 * 2.45, 17.8 - 0.9819 * n + 0.1895 * 2.45)
    line = lambda a, b: "M%.2f,%.2f L%.2f,%.2f" % (X(down(a)[0]), Y(down(a)[1]), X(down(b)[0]), Y(down(b)[1]))
    d.flat("magazine_15", "magazine_15", M[2], [(line(0.7, 7.6), M[0], 0.34), (line(9.2, 10.6), M[0], 0.34), (line(12.1, 12.9), M[0], 0.34)])
    # magazine well: the pressed panel
    d.path(d.object("receiver", "receiver"), poly(A(936, 352), A(1012, 352), A(1020, 396), A(956, 414)), M[2])


def sd_set(d):
    g = d.group("barrel_sd", "barrel")
    d.path(g, tube(16.52, 19.6, 1.12), M[4])
    d.path(g, tube(19.6, 20.2, 0.95), M[2])
    d.path(g, tube(20.2, 29.9, 0.80), M[4])
    d.path(g, tube(29.9, 31.12, 0.62, 0.1), M[2])
    for row, u in enumerate((19.45, 18.95, 18.45)):      # half of the 30 ports face the viewer
        for i in range(5):
            d.path(g, ring(20.75 + 0.6 * i + (0.3 if row == 1 else 0), u, 0.125), M[0])
    g = d.group("suppressor_sd", "suppressor")
    d.path(g, tube(19.5, 49.2, 1.875, 0.2), M[2])
    d.path(g, poly((48.45, 20.825), (49.0, 20.825), (49.2, 20.625), (49.2, 17.275), (49.0, 17.075), (48.45, 17.075)), M[1])
    g = d.group("handguard_sd", "handguard_slim")
    d.path(g, rect(19.34, 36.6, 15.78, 20.78, 0.25), P[3])
    d.path(g, poly((19.34, 15.98), (19.34, 20.58), (19.54, 20.78), (20.3, 20.78), (20.3, 15.78), (19.54, 15.78)), P[4])
    d.path(g, poly((35.7, 20.78), (36.4, 20.78), (36.6, 20.58), (36.6, 15.98), (36.4, 15.78), (35.7, 15.78)), P[4])
    for u in (19.55, 18.6, 17.65, 16.7):
        d.path(g, rect(21.0, 35.0, u - 0.17, u + 0.17, 0.16), P[1])


def claw_rail(d):
    g = d.group("claw_rail", "rear_sight")
    x0, top, n = 930, 275, 14
    for f in (7.25, 15.35):                              # claws down into the receiver's side notches
        d.path(g, rect(f - 0.75, f + 0.75, 21.45, 23.6), M[4])
        d.path(g, ring(f, 22.45, 0.36), M[1])
    d.path(g, "M%d,%d H%d V%d H%d Z" % (x0, top + 9, x0 + 24 * n, top + 24, x0), M[2])
    teeth = "".join("M%.1f,%d h12.6 v11 h-12.6 Z " % (x0 + 24 * i + 5.7, top) for i in range(n))
    d.path(g, teeth, M[5])


# Whole parts moved a pixel or two (canvas px) so that they lie against their neighbours without a hairline gap.
NUDGE = {"rear_sight": (0, 2), "charging_handle": (0, 2), "suppressor": (-4, 0), "scope": (0, 4), "claw_rail": (0, 2)}


def nudge(d):
    for g in d.layer.findall(q("g")):
        name = (g.get(INK) or "")[6:]
        if name in NUDGE:
            g.set("transform", "translate(%d,%d)" % NUDGE[name])


def main():
    d = Drawing()
    if d.root.get("data-finished"):
        raise SystemExit("already finished: trace again first")
    furniture(d)
    sights(d)
    metal(d)
    sd_set(d)
    claw_rail(d)
    nudge(d)
    d.root.set("data-finished", "1")
    d.save()
    path = os.path.join(HERE, "palette.json")
    with open(path, encoding="utf-8") as f:
        palette = json.load(f)
    known = {c["hex"].lower() for c in palette["colors"]}
    palette["colors"] += [dict(palette["colors"][0], hex=c) for c in S + [GLASS, RED, WHITE] if c not in known]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(palette, f, indent=2)
        f.write("\n")
    path = os.path.join(HERE, "dimensions.json")
    with open(path, encoding="utf-8") as f:
        dims = json.load(f)
    hand = {"barrel_sd": "drawn from the old game art and the published 146 mm barrel with 30 ports", "suppressor_sd": "drawn from the old game art",
            "handguard_sd": "drawn from the old game art", "claw_rail": "drawn to MIL-STD-1913 pitch on the receiver's claw lugs"}
    for part, note in hand.items():
        dims["parts"]["g_mp5_" + part] = {"method": "H", "notes": note}
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(dims, f, indent=2)
        f.write("\n")


if __name__ == "__main__":
    main()
