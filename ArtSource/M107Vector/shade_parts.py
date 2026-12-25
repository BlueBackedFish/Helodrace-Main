"""Hand shading and the parts that are drawn, not traced, in ArtSource/M107Vector/m107.svg. Safe to run again.

Run after finish_art.py. All measures are canvas px (24.04592 px/cm) read off the WOG model's vertices.
* springs: near half of every coil light, far half dark, the buffer between the two tones;
* magazine: flat walls, the pressed groove and the floor plate one tone each; the 5-round body is the same
  drawing with the wall shortened by five rounds of a staggered column;
* barrel: one tone per section, thicker is lighter (Docs/ModularWeapon_LegacyConversion_Rules.md section 4);
* muzzle brake: the side plate light, the port baffles, the nose taper and the clamp dark;
* rail: teeth and upper slope, undercut slope, web;
* bolt: the guide rib of the carrier light, the round top a middle tone, the flat below it dark, pins and handle tip raised;
* telescope, in the manner of the AR15 Vudu: one tone per turned section, thicker is lighter, tapers and grooves dark,
  the side turret a lighter disc, grip grooves and a light scale on the top turret, both lens covers open;
* its mount as a group of its own (ring, post behind it, clamp, nut), and between the rings the 30 mm tube they are made for;
* the lug of the lower receiver that runs down inside the pistol grip;
* the rear sight as a group of its own.

    python -I ArtSource/M107Vector/shade_parts.py
"""
import math
import os
import re

SVG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "m107.svg")
METAL = ("#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d", "#66686b", "#717377")
# outline of the side turret (everything of the telescope nearer than z 3.9 cm), clockwise from the top
SIDE_TURRET = ("M"
             "1309.4,173.5 1319.9,175.2 1322.6,179.8 1325.6,180.8 1330.1,179.5 1338.1,184.8 1343.8,193.1 "
             "1342.5,198.4 1343.9,201.0 1348.0,203.4 1350.0,212.9 1348.0,222.4 1343.6,225.0 1342.5,227.6 "
             "1343.8,232.9 1338.8,240.4 1330.4,246.2 1325.1,245.0 1322.2,246.6 1319.9,250.5 1311.1,252.2 "
             "1301.1,250.8 1297.9,246.0 1295.4,245.0 1290.4,246.2 1282.9,241.2 1277.0,232.9 1278.2,227.6 "
             "1276.6,224.8 1272.8,222.4 1270.8,213.1 1272.5,203.9 1277.1,200.8 1278.2,198.1 1277.0,192.9 "
             "1282.2,185.1 1290.6,179.5 1295.6,180.8 1298.2,179.6 1300.9,175.2 "
             "Z")
# lens covers as the model has them, closed: hinge pivot, turn that opens them, outline
COVERS = {"scope_cover_1": ((914.5, 150), 210, [(895, 152), (896.5, 148), (901.5, 144.8), (916.2, 144.8), (919.5, 148), (919.5, 152), (916, 155.5),
                                                (906.8, 155.5), (907, 271), (906, 272), (896.2, 272), (895.2, 271)]),
          "scope_cover_2": ((1715.5, 135.5), -210, [(1735.5, 137.5), (1733.5, 132.5), (1728.8, 130), (1714.2, 130), (1710.8, 133.2), (1710.8, 137.5),
                                                    (1714, 140.8), (1723.5, 141), (1723.2, 287), (1724.2, 288), (1734.2, 288), (1735.2, 287)])}
NEAR, FAR, BUFFER = 5, 1, 2
SHORTER = 143  # five rounds: 5 x 11.9 mm (20.4 mm cases, staggered inside a 37 mm wide body)
REAR_SIGHT = ("elevation_screw_ball", "elevation_screw_pin", "elevation_screw_spring", "elevation_screw1", "rear_sight_aperture",
              "rear_sight_base_detent", "rear_sight_scale_screw", "windage_knob_pin", "windage_knob", "rear_sight_scale",
              "rear_sight_body", "windage_screw_spring", "windage_screw")


# The 30 mm tube: its axis, the half height, and the gaps the rings of the model leave in the telescope's outline.
TUBE_Y, TUBE_HALF, TUBE_GAPS = 214, 36, ((1180, 1261), (1372, 1454))


def scope_mount(s):
    """Move the rings out of the telescope's group and close the tube they covered."""
    rings = [m.group(0) for m in re.finditer(r'\n      <g id="m107_optic__(?!custom_optical_sight|scope_cover)\w+".*?\n      </g>', s, re.S)]
    if not rings:
        return s
    for ring in rings:
        s = s.replace(ring, "")
    s = s.replace("m107_optic__scope_ring", "m107_scope_rings__scope_ring")     # the clip paths
    s = set_group(s, "scope_rings", "".join(rings).replace("m107_optic__", "m107_scope_rings__"), before="carry_handle")
    outline = re.search(r'id="m107_optic__custom_optical_sight_0" d="([^"]*)"', s).group(1)
    top, bottom = "%.2f" % (TUBE_Y - TUBE_HALF), "%.2f" % (TUBE_Y + TUBE_HALF)
    # The tube's ends had rounded corners against the rings; now it runs on.
    new = re.sub(r"L\d+\.\d+,(173\.75|254\.25) ", "", outline)
    new = new.replace(",172.75", "," + top).replace(",255.25", "," + bottom)
    for a, b in (("1179.50,", "1180.00,"), ("1372.25,", "1372.00,"), ("1454.50,", "1454.00,")):
        new = new.replace(a, b)
    new += "".join(" M%d,%s L%d,%s L%d,%s L%d,%s Z" % (x0, top, x1, top, x1, bottom, x0, bottom) for x0, x1 in TUBE_GAPS)
    return s.replace(outline, new)


def style(tone):
    return "fill:%s;fill-rule:evenodd;stroke:none" % METAL[tone]


def wire(tone, width):
    """Round wire: round ends make two half turns meet in one bend."""
    return "fill:none;stroke:%s;stroke-width:%s;stroke-linecap:round;stroke-linejoin:round" % (METAL[tone], width)


def line(points):
    return "M" + " L".join("%.2f,%.2f" % p for p in points)


def poly(points):
    return "M" + " L".join("%.2f,%.2f" % p for p in points) + " Z"


def box(x0, y0, x1, y1):
    return poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)])


def obj(part, name, shapes):
    """shapes: [(path data, tone or a whole style)]"""
    oid = "m107_%s__%s" % (part, name)
    return '\n      <g id="%s" inkscape:label="%s">%s\n      </g>' % (oid, name, "".join(
        '\n        <path id="%s_%d" d="%s" style="%s" />' % (oid, i, d, t if isinstance(t, str) else style(t)) for i, (d, t) in enumerate(shapes)))


def group_re(part):
    return re.compile(r'\n    <g id="g_m107_%s" .*?\n    </g>' % part, re.S)


def set_group(s, part, body, before=None):
    """Replace a part group, or add it ahead of another one."""
    g = '\n    <g id="g_m107_%s" inkscape:label="g_m107_%s">%s\n    </g>' % (part, part, body)
    if group_re(part).search(s):
        return group_re(part).sub(lambda m: g, s)
    at = group_re(before).search(s).start()
    return s[:at] + g + s[at:]


def outline(s, oid):
    return re.search(r'<path id="%s_0" d="([^"]*)"' % oid, s).group(1)


def shade(s, oid, base, regions):
    """Repaint an object's outline in the base tone and lay flat regions over it, clipped to the outline."""
    d = outline(s, oid)
    body = '<path id="%s_0" d="%s" style="%s" />' % (oid, d, style(base))
    for i, (r, tone) in enumerate(regions, 1):
        body += '\n        <path id="%s_%d" d="%s" clip-path="url(#clip_%s)" style="%s" />' % (oid, i, r, oid, style(tone))
    s = re.sub(r'(<g id="%s"[^>]*>).*?(\n      </g>)' % oid, lambda m: m.group(1) + "\n        " + body + m.group(2), s, flags=re.S)
    clip = '<clipPath id="clip_%s" clipPathUnits="userSpaceOnUse"><path d="%s" clip-rule="evenodd" /></clipPath>' % (oid, d)
    s = re.sub(r'<clipPath id="clip_%s".*?</clipPath>' % oid, "", s, flags=re.S)
    return s.replace('<defs id="m107_clips">', '<defs id="m107_clips">' + clip, 1)


def main_spring():
    """63 half turns between the rear seat and the head of the buffer, y 359-461; the near ones run from top to bottom.
    The first and last two lie close together, so that the ends are closed coils standing flat on what they push.
    The two round holes of the buffer are left out: one shows as a ball in the rear of the ejection port."""
    start, end, r, cy, w, closed = 221.5, 972.0, 48.0, 410.2, 6.4, 3.0
    active = (end - start - 4 * closed) / 59
    near, far, x = [], [], start
    for k in range(63):
        step = closed if k < 2 or k > 60 else active
        side = -1 if k % 2 == 0 else 1
        (near if side < 0 else far).append(line([(x + step * t / 24, cy + side * r * math.cos(math.pi * t / 24)) for t in range(25)]))
        x += step
    tube = ("M743,378 L748,375 L798,368 L805,368 L824,372 L843,368 L889,368 L908,372 L927,368 L975,368 L975,357 L996,357 "
            "L996,464 L975,464 L975,453 L927,453 L908,448 L889,453 L843,453 L824,448 L805,453 L798,453 L748,445 L743,442 Z")
    return (obj("recoil_spring", "main_spring_far", [(" ".join(far), wire(FAR, w))]) + obj("recoil_spring", "main_spring_buffer", [(tube, BUFFER)])
            + obj("recoil_spring", "main_spring_near", [(" ".join(near), wire(NEAR, w))]))


def follower(part, turns):
    """Zigzag magazine spring, 52 px a turn, under the follower plate."""
    near, far, w = [], [], 8
    for k in range(turns):
        y = 499 + 51.8 * k
        far.append(line([(1140, y), (1348, y + 26)]))
        near.append(line([(1348, y + 26), (1140, y + 51.8)]))
    plate = "M1128,484 L1156,457 L1278,457 L1306,484 L1458,484 L1458,494 L1206,494 L1206,532 L1145,532 L1145,494 L1128,494 Z"
    return (obj(part, "magazine_spring_far", [(" ".join(far), wire(FAR, w))]) + obj(part, "magazine_fallower", [(plate, BUFFER)])
            + obj(part, "magazine_spring_near", [(" ".join(near), wire(NEAR, w))]))


def shorten(d, by):
    """Move the floor of the magazine (everything under y 700) up."""
    return re.sub(r"(-?[\d.]+),(-?[\d.]+)", lambda m: "%s,%.2f" % (m.group(1), float(m.group(2)) - by) if float(m.group(2)) > 700 else m.group(0), d)


def turned(points, pivot, degrees):
    """Points turned clockwise on screen about a pivot."""
    c, n = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
    return [(pivot[0] + (x - pivot[0]) * c - (y - pivot[1]) * n, pivot[1] + (x - pivot[0]) * n + (y - pivot[1]) * c) for x, y in points]


def top_turret():
    """Cap with wedge grooves, light scale with dark marks under it, dark neck: spaced as on a cylinder seen from the side."""
    def at(radius, a):
        return 1310.4 + radius * math.sin(math.radians(a))
    wedges = [poly([(at(40.6, a), 116.5), (at(40.6, a + 6), 109), (at(40.6, a + 11), 100.5), (at(40.6, a + 11), 116.5)])
              for a in range(-85, 80, 20)]
    marks = [box(at(33.4, a) - 0.9, 118.5, at(33.4, a) + 0.9, 127 if i % 2 else 124) for i, a in enumerate(range(-72, 73, 12))]
    return [(box(1260, 90, 1360, 118.5), 2), (" ".join(wedges), 0), (box(1260, 118.5, 1360, 130), 5), (" ".join(marks), 0),
            (box(1260, 130, 1360, 139.5), 0)]


def main():
    with open(SVG, encoding="utf-8") as f:
        s = f.read()
    s = set_group(s, "recoil_spring", main_spring())

    # The 5-round magazine is drawn from the untouched outlines of the 10-round one.
    wall, floor = outline(s, "m107_magazine__magazine"), outline(s, "m107_magazine__magazine_floor_plate")
    s = set_group(s, "magazine_5", obj("magazine_5", "magazine_floor_plate", [(shorten(floor, SHORTER), 1)])
                  + obj("magazine_5", "magazine", [(shorten(wall, SHORTER), 4)]), before="magazine")
    s = set_group(s, "follower_5", follower("follower_5", 2), before="magazine_5")
    s = set_group(s, "follower", follower("follower", 5))
    for part, up in (("magazine", 0), ("magazine_5", SHORTER)):
        s = shade(s, "m107_%s__magazine_floor_plate" % part, 1, [])
        s = shade(s, "m107_%s__magazine" % part, 4, [
            (box(1308, 440, 1386, 800), 2),                                    # pressed groove
            (box(1100, 460, 1121.5, 580), 2), (box(1459.5, 460, 1500, 780), 2),  # rear rib, front spine with the hook
            (poly([(1100, 792 - up), (1480, 740 - up), (1480, 810 - up), (1100, 810 - up)]), 1)])  # folded floor edge

    s = shade(s, "m107_barrel__barrel", 3, [
        (box(1470, 330, 1620.5, 480), 7), (box(1620.5, 330, 1939, 480), 5),  # extension (radius 2.44 cm), chamber (2.05)
        (box(1939, 330, 2465, 480), 4), (box(3300, 330, 3340, 480), 4),   # full diameter ahead of and behind the flutes
        (box(3340, 330, 3400, 480), 2)])                                  # thread

    for name, tone in (("barrel_key", 7), ("barrel_bumper_impact", 6), ("battery_bumper", 6)):  # radius 2.44, 2.23, 2.23
        s = shade(s, "m107_barrel__" + name, tone, [])

    ports = [poly([(x0, 377), (x0 + 3, 369), (x0 + 10, 366), (x1 - 10, 366), (x1 - 3, 369), (x1, 377), (x1, 431), (x1 - 3, 439),
                   (x1 - 10, 442), (x0 + 10, 442), (x0 + 3, 439), (x0, 431)]) for x0, x1 in ((3376, 3442), (3454, 3517))]
    s = shade(s, "m107_muzzle__muzzle_brake", 4, [(ports[0], 2), (ports[1], 2), (box(3527, 340, 3580, 470), 2), (box(3330, 340, 3365.5, 470), 2)])
    for n in ("muzzle_brake_washer1", "muzzle_brake_washer2", "screw_15", "screw_16"):
        s = shade(s, "m107_muzzle__" + n, 4, [])

    s = shade(s, "m107_top_rail__picatinny_rail", 2, [(box(900, 300, 2400, 322), 4), (box(900, 322, 2400, 330), 1)])

    s = scope_mount(s)
    s = shade(s, "m107_optic__custom_optical_sight", 1, [
        (box(890, 130, 951, 290), 3), (box(951, 130, 1023.5, 290), 2), (box(1023.5, 130, 1042, 290), 0),       # eyepiece, taper
        (box(1069.5, 130, 1089, 290), 2), (box(1098.5, 130, 1104.2, 290), 0),                                 # power ring, groove
        (box(1468, 130, 1575, 300), 0), (box(1575, 130, 1660.5, 300), 2), (box(1660.5, 120, 1740, 300), 3),    # bell, front rim
        (box(1265.5, 166.5, 1355, 270), 2), (SIDE_TURRET, 4)]  # saddle
              + top_turret())
    for name, (pivot, turn, closed) in COVERS.items():
        s = re.sub(r'\n      <g id="m107_optic__%s".*?\n      </g>' % name, lambda m: obj("optic", name, [(poly(turned(closed, pivot, turn)), 1)]), s, flags=re.S)
    for ring in "12":
        s = shade(s, "m107_scope_rings__scope_ring_" + ring, 3, [(box(1100, 255.2, 1500, 340), 2)])
        s = re.sub(r'(<circle id="m107_scope_rings__screw_%s_0"[^>]*style=")[^"]*' % ring, lambda m: m.group(1) + style(1), s)  # seen through the bore of the nut

    rib = [(990, 371.7), (1005.7, 371.7), (1005.7, 404.7), (1449.3, 404.7), (1458, 402), (1462, 393.3), (1462, 383), (1510, 383),
           (1510, 432.7), (1465.3, 432.7), (1462.3, 427.3), (1456, 423), (990, 423)]
    s = shade(s, "m107_bolt__bolt_carrier", 2, [(box(980, 423, 1510, 470), 1), (poly(rib), 4)])
    for name, tone in (("bolt_carrier_pin2", 3), ("bolt_carrier_pin3", 3), ("bolt_latch_pin", 1), ("ejector_pin", 0)):
        s = re.sub(r'(<(?:path|circle) id="m107_bolt__%s_0"[^>]*style=")[^"]*' % name, lambda m: m.group(1) + style(tone), s)
    s = re.sub(r'\n      <g id="m107_bolt__carrier_bore".*?\n      </g>', "", s, flags=re.S)
    s = s.replace('\n      <g id="m107_bolt__bolt_carrier"', obj("bolt", "carrier_bore", [
        ("M1075,370 A13,13 0 1 0 1101,370 A13,13 0 1 0 1075,370 Z", 1)]) + '\n      <g id="m107_bolt__bolt_carrier"', 1)
    s = shade(s, "m107_bolt__bolt", 4, [(box(1500, 360, 1531.8, 450), 1)])  # neck behind the head; the head must stand out from the receiver when drawn back
    s = shade(s, "m107_charging_handle__charging_handle", 5, [(box(1515, 330, 1540, 370), 6)])

    lug = ("M899,540 L899,560 L903,565 L949.5,594 L960,594 L960,540 Z M911,545 L948,545 L948,579 L911,556.5 Z")
    s = re.sub(r'\n      <g id="m107_receiver__grip_lug".*?\n      </g>', "", s, flags=re.S)
    head = re.search(r'<g id="g_m107_receiver"[^>]*>', s)
    s = s[:head.end()] + obj("receiver", "grip_lug", [(lug, 2)]) + s[head.end():]

    moved = "".join(m.group(0) for m in (re.search(r'\n      <g id="m107_upper_receiver__%s".*?\n      </g>' % n, s, re.S)
                                         for n in REAR_SIGHT) if m)
    if moved:
        for n in REAR_SIGHT:
            s = re.sub(r'\n      <g id="m107_upper_receiver__%s".*?\n      </g>' % n, "", s, flags=re.S)
        s = set_group(s, "rear_sight", moved.replace("m107_upper_receiver__", "m107_rear_sight__"), before="upper_receiver")
    s = re.sub(r'\s*<g id="m107_(rear_sight__)?sight_foot".*?</g>', "", s, flags=re.S)  # stays under the ears without the sight
    head = re.search(r'<g id="g_m107_upper_receiver_inner"[^>]*>', s)
    s = s[:head.end()] + '\n      <g id="m107_sight_foot" inkscape:label="sight_foot"><path d="%s" style="%s" /></g>' % (
        box(897, 326, 935, 340), style(3)) + s[head.end():]
    with open(SVG, "w", encoding="utf-8", newline="\n") as f:
        f.write(s)


if __name__ == "__main__":
    main()
