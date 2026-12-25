"""Hand shading and the parts that are drawn, not traced, in ArtSource/MP7Vector/mp7.svg. Safe to run again.

Run after the trace (wog_auto.py dims and derive, wog_trace.py; map in wog_map.json). Every measure is in cm on the
World of Guns model (x toward the butt, y up, bore y 12.68) and goes to canvas px through p().
* receiver: one tone per flat (upper band, port recess, slot of the stock rods, grip), clipped to the traced outline;
* receiver_cover: the rear hood that the stock rods run under, a layer of its own over them;
* rails: Picatinny teeth at the 24 px pitch of the other rails;
* spring with a light near half and a dark far half; magazine walls, grooves and floor plate one tone each;
* the 40-round magazine is the 20-round one with twenty rounds more wall (20 x 4.2 mm, a double column);
* the folded foregrip is the foregrip turned 90 degrees about its axle, the raised sights their leaves about their pins;
* the suppressor is drawn from data sheet measures: 179 mm long, 40 mm across, slipped over the flash hider.

    python -I ArtSource/MP7Vector/shade_parts.py
"""
import math
import os
import re

SVG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "mp7.svg")
METAL = ("#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d", "#66686b", "#717377")
K = 24.04592
STOCK_OUT = 22.3  # cm the stock is drawn out in the picture
PITCH, SLOT = 24.0, 12.6
CANVAS = (2100, 860)  # room for the suppressor and the 40-round magazine; also canvas_px in dimensions.json


def p(x, y):
    return 100 + (41.52 - x) * K, 260 + (12.68 - y) * K


def style(tone):
    return "fill:%s;fill-rule:evenodd;stroke:none" % METAL[tone]


def wire(tone, width):
    return "fill:none;stroke:%s;stroke-width:%s;stroke-linecap:round;stroke-linejoin:round" % (METAL[tone], width)


def line(points):
    return "M" + " L".join("%.2f,%.2f" % q for q in points)


def poly(*points):
    return line([p(*q) for q in points]) + " Z"


def box(x0, y0, x1, y1):
    return poly((x0, y0), (x1, y0), (x1, y1), (x0, y1))


def px(x0, y0, x1, y1):
    """Box in canvas px."""
    return "M%d,%d H%d V%d H%d Z" % (x0, y0, x1, y1, x0)


def rbox(x0, y0, x1, y1, r):
    """Rounded box, corner radius in cm."""
    (a, b), (c, d) = p(max(x0, x1), max(y0, y1)), p(min(x0, x1), min(y0, y1))
    r *= K
    return ("M%.2f,%.2f H%.2f A%.2f,%.2f 0 0 1 %.2f,%.2f V%.2f A%.2f,%.2f 0 0 1 %.2f,%.2f H%.2f A%.2f,%.2f 0 0 1 %.2f,%.2f "
            "V%.2f A%.2f,%.2f 0 0 1 %.2f,%.2f Z") % (a + r, b, c - r, r, r, c, b + r, d - r, r, r, c - r, d, a + r, r, r, a, d - r,
                                                     b + r, r, r, a + r, b)


def lens(x0, x1, y, half):
    """Slot with pointed ends between x0 and x1."""
    (a, m), (b, _) = p(max(x0, x1), y), p(min(x0, x1), y)
    h = half * K
    r = ((b - a) ** 2 / 4 + h * h) / (2 * h)
    return "M%.2f,%.2f A%.2f,%.2f 0 0 1 %.2f,%.2f A%.2f,%.2f 0 0 1 %.2f,%.2f Z" % (a, m, r, r, b, m, r, r, a, m)


def obj(part, name, shapes):
    """shapes: [(path data, tone or a whole style)]"""
    oid = "mp7_%s__%s" % (part, name)
    return '\n      <g id="%s" inkscape:label="%s">%s\n      </g>' % (oid, name, "".join(
        '\n        <path id="%s_%d" d="%s" style="%s" />' % (oid, i, d, t if isinstance(t, str) else style(t)) for i, (d, t) in enumerate(shapes)))


def group_re(part):
    return re.compile(r'\n    <g id="g_mp7_%s" .*?\n    </g>' % part, re.S)


def set_group(s, part, body, before=None):
    """Replace a part group, or add it ahead of another one."""
    g = '\n    <g id="g_mp7_%s" inkscape:label="g_mp7_%s">%s\n    </g>' % (part, part, body)
    if group_re(part).search(s):
        return group_re(part).sub(lambda m: g, s)
    at = group_re(before).search(s).start()
    return s[:at] + g + s[at:]


def obj_re(oid):
    return re.compile(r'\n      <g id="%s".*?\n      </g>' % oid, re.S)


def take(s, part, *names):
    """Cut objects out of a part group; returns the drawing and what was cut."""
    got = ""
    for n in names:
        m = obj_re("mp7_%s__%s" % (part, n)).search(s)
        if m:
            got += m.group(0)
            s = s[:m.start()] + s[m.end():]
    return s, got


def outline(s, oid):
    return re.search(r'<path id="%s_0" d="([^"]*)"' % oid, s).group(1)


def shade(s, oid, base, regions=()):
    """Repaint an object's outline in the base tone and lay flat regions over it, clipped to the outline."""
    d = outline(s, oid)
    body = '<path id="%s_0" d="%s" style="%s" />' % (oid, d, style(base))
    for i, (r, tone) in enumerate(regions, 1):
        body += '\n        <path id="%s_%d" d="%s" clip-path="url(#clip_%s)" style="%s" />' % (oid, i, r, oid, style(tone))
    s = re.sub(r'(<g id="%s"[^>]*>).*?(\n      </g>)' % oid, lambda m: m.group(1) + "\n        " + body + m.group(2), s, flags=re.S)
    clip = '<clipPath id="clip_%s" clipPathUnits="userSpaceOnUse"><path d="%s" clip-rule="evenodd" /></clipPath>' % (oid, d)
    s = re.sub(r'<clipPath id="clip_%s".*?</clipPath>' % oid, "", s, flags=re.S)
    return s.replace('<defs id="mp7_clips">', '<defs id="mp7_clips">' + clip, 1)


def tone(s, oid, t):
    return re.sub(r'(<(?:path|circle|ellipse) id="%s_0"[^>]*style=")[^"]*' % oid, lambda m: m.group(1) + style(t), s)


def turned(body, src, dst, pivot):
    """A copy of objects turned a quarter clockwise on screen about a pivot (cm), renamed from one part to another."""
    x, y = p(*pivot)
    copy = re.sub(r'id="mp7_%s__' % src, 'id="mp7_%s__' % dst, body)
    return re.sub(r'(<g id="mp7_%s__[^"]*")( transform="[^"]*")?' % dst, r'\1 transform="rotate(90 %.2f %.2f)"' % (x, y), copy)


def rail(x0, x1, slots, middle, top, root, foot):
    """(teeth, body) seen from the side: teeth at the canvas pitch, one slot centred on ``middle``."""
    a, b, m = p(x0, 0)[0], p(x1, 0)[0], p(middle, 0)[0]
    yt, yr, yf = p(0, top)[1], p(0, root)[1], p(0, foot)[1]
    cuts = [m + (k - slots // 2) * PITCH for k in range(slots)]
    edges = [a] + [e for c in cuts for e in (c - SLOT / 2, c + SLOT / 2)] + [b]
    teeth = " ".join("M%.2f,%.2f H%.2f V%.2f H%.2f Z" % (edges[i], yt, edges[i + 1], yr + 1, edges[i]) for i in range(0, len(edges), 2))
    return teeth, "M%.2f,%.2f H%.2f V%.2f H%.2f Z" % (a, yr, b, yf, a), cuts


def recoil_spring(s):
    """Coils from the front seat in the carrier (x 1.97) to the rear seat (14.85), about y 14.17."""
    (end, cy), (start, _) = p(1.97, 14.17), p(14.85, 14.17)
    turns, w, r = 56, 4.6, 0.46 * K
    near, far, x, step = [], [], start, (end - start) / turns
    for k in range(turns):
        side = -1 if k % 2 == 0 else 1
        (near if side < 0 else far).append(line([(x + step * t / 12, cy + side * r * math.cos(math.pi * t / 12)) for t in range(13)]))
        x += step
    guide = [(box(1.49, 14.4, 15.42, 13.94), 2), (box(1.66, 14.77, 1.97, 13.56), 4), (box(14.85, 14.77, 15.16, 13.56), 4)]
    return (obj("recoil_spring", "far", [(" ".join(far), wire(1, w))]) + obj("recoil_spring", "guide", guide)
            + obj("recoil_spring", "near", [(" ".join(near), wire(5, w))]))


EXTRA = (-0.62, -8.4)  # cm the floor of the 40-round magazine lies further forward and down


def longer(d, below):
    limit = p(0, below)[1]
    dx, dy = -EXTRA[0] * K, -EXTRA[1] * K
    return re.sub(r"(-?[\d.]+),(-?[\d.]+)", lambda m: "%.2f,%.2f" % (float(m.group(1)) + dx, float(m.group(2)) + dy)
                  if float(m.group(2)) > limit else m.group(0), d)


def band(points, half):
    """Strip of constant width along a line (cm)."""
    return poly(*([(x + half, y) for x, y in points] + [(x - half, y) for x, y in reversed(points)]))


def follower(part, turns, foot):
    """Zigzag spring under the follower plate, down to the floor plate at ``foot`` (x, y)."""
    near, far, w = [], [], 5.0
    top = 10.4
    for k in range(turns):
        a, b, c = [top + (foot[1] - top) * q / turns for q in (k, k + .5, k + 1)]
        m = [3.4 + (foot[0] - 3.4) * max(0, (8.5 - y) / (8.5 - foot[1])) ** 1.5 for y in (a, b, c)]
        far.append(line([p(m[0] + 1.6, a), p(m[1] - 1.6, b)]))
        near.append(line([p(m[1] - 1.6, b), p(m[2] + 1.6, c)]))
    return obj(part, "spring_far", [(" ".join(far), wire(1, w))]) + obj(part, "spring_near", [(" ".join(near), wire(5, w))])


def suppressor():
    y = 12.68

    def tube(x0, x1, r):
        return box(x0, y + r, x1, y - r)
    grip = [(tube(x, x - 0.16, 2.12), 1) for x in (-19.75, -20.15, -20.55, -20.95)]
    return obj("suppressor", "suppressor", [
        (poly((-21.3, y + 2), (-36.75, y + 2), (-37.2, y + 1.6), (-37.2, y - 1.6), (-36.75, y - 2), (-21.3, y - 2)), 3),
        (tube(-19.3, -21.4, 2.12), 4)] + grip + [(tube(-21.4, -21.75, 1.86), 1), (tube(-35.55, -35.8, 2.0), 1)])


def main():
    with open(SVG, encoding="utf-8") as f:
        s = f.read()
    s = re.sub(r'width="\d+px" height="\d+px" viewBox="0 0 \d+ \d+"', 'width="%dpx" height="%dpx" viewBox="0 0 %d %d"' % (CANVAS * 2), s, count=1)
    if 'id="mp7_clips"' not in s:
        s = s.replace('  <g id="parts"', '  <defs id="mp7_clips"></defs>\n  <g id="parts"', 1)

    # --- receiver -----------------------------------------------------------------------------------
    bx, by = p(3.5, 0.45)
    s = shade(s, "mp7_receiver__frame", 3, [
        (poly((15.6, 16.69), (1.92, 16.69), (1.5, 16.0), (-18, 16.0), (-18, 14.72), (15.6, 14.72)), 4),   # upper band
        (poly((2, 14.72), (-18, 14.72), (-18, 13.5), (2, 13.5)), 1),                                      # slot of the stock rods
        (poly((15.6, 13.38), (0.01, 13.38), (-0.14, 13.2), (-0.14, 12.12), (15.6, 12.12)), 2),             # recess of the port
        (rbox(8.28, 13.33, 7.55, 11.97, 0.12), 5),                                                        # case deflector
        (poly((-5.55, 11.45), (-18, 11.45), (-18, 11.0), (-5.0, 11.0)), 2),                               # lower edge ahead of the guard
        (poly((-11.7, 11.0), (-17.5, 11.0), (-17.5, 7.8), (-11.7, 7.8)), 1),                               # mount of the foregrip
        (poly((8, 9.76), (1.17, 9.76), (1.17, 7.66), (0, 7.66), (0, 0), (8, 0)), 2),                      # grip
        ("M%.2f,%.2f a24,24 0 0 1 48,0 Z" % (bx - 24, by), 1),                                            # thumb cut at its foot
        (rbox(13.58, 16.67, 12.92, 15.33, 0.08), 5), (rbox(-14.47, 16.36, -15.28, 14.67, 0.08), 5)])      # sling loops
    s, lever = take(s, "receiver", "buttstock_release_lever")
    if lever:
        lever = lever.replace("mp7_receiver__", "mp7_receiver_cover__")
    else:
        s, lever = take(s, "receiver_cover", "buttstock_release_lever")
    hood = poly((15.42, 14.76), (0.74, 14.76), (0.01, 13.38), (15.42, 13.38))
    s = set_group(s, "receiver_cover", '\n      <g id="mp7_receiver_cover__hood" inkscape:label="hood">\n        <path id="mp7_receiver_cover__hood_0" d="%s" '
                  'clip-path="url(#clip_mp7_receiver__frame)" style="%s" />\n      </g>' % (hood, style(3)) + lever, before="receiver")
    s, _ = take(s, "trigger_group", "magazine_cetch_spring")
    # behind the round holes of the hood and the pivot of the selector there is no daylight
    s, _ = take(s, "receiver_inner", "backing")
    head = re.search(r'<g id="g_mp7_receiver_inner"[^>]*>', s)
    s = s[:head.end()] + obj("receiver_inner", "backing", [(box(15.3, 14.6, -0.2, 13.3), 0), (box(1.5, 11.7, -0.3, 10.7), 0),
        (px(1380, 162, 1432, 181), 0), (px(1306, 166, 1360, 181), 0), (px(1355, 203, 1373, 226), 0), (px(955, 249, 967, 261), 0),   # vents under the rail
        (px(1093, 309, 1105, 320), 0), (px(1080, 377, 1085, 388), 0), (px(744, 303, 749, 311), 0), (px(703, 189, 708, 193), 0)]) + s[head.end():]

    # --- rails --------------------------------------------------------------------------------------
    teeth, body, _ = rail(14.72, -14.5, 28, 0.6, 17.77, 17.45, 16.93)
    s, under = take(s, "top_rail", "mounting_rail", "mounting_nut", "front_cap_1")
    s = set_group(s, "top_rail", under + obj("top_rail", "picatinny_rail", [(body, 2), (teeth, 4)]))
    yt, yb = p(0, 13.58)[1], p(0, 11.41)[1]
    middle = p(-11.51, 0)[0]
    slots = " ".join("M%.2f,%.2f H%.2f V%.2f H%.2f Z" % (c - SLOT / 2, yt, c + SLOT / 2, yb, c - SLOT / 2)
                     for c in (middle + k * PITCH for k in range(-3, 4)))
    s = shade(s, "mp7_side_rail__right_picatinny_rail", 5, [(slots, 3)])

    # --- barrel, muzzle, bolt -----------------------------------------------------------------------
    s = shade(s, "mp7_muzzle__flash_hide", 3, [
        (box(-18.49, 14, -19.45, 11), 2), (box(-19.45, 14, -19.64, 11), 4), (box(-19.64, 14, -19.93, 11), 1),
        (box(-19.93, 14, -20.22, 11), 4), (box(-22.5, 14, -23.4, 11), 4),
        (lens(-20.3, -22.4, 13.17, 0.2), 0), (lens(-20.3, -22.4, 12.42, 0.24), 0)])
    s = set_group(s, "suppressor", suppressor(), before="muzzle")
    s = shade(s, "mp7_bolt__bolt_carrier", 4, [(box(-11.4, 16, 5.0, 15.52), 5), (poly((5.95, 13.7), (7.7, 13.7), (7.7, 11.5), (5.95, 11.5)), 3)])
    s = shade(s, "mp7_charging_handle__charging_handle", 3, [(box(17.4, 17.4, 16.35, 15.2), 5)])
    s = set_group(s, "recoil_spring", recoil_spring(s))

    # --- stock --------------------------------------------------------------------------------------
    front = 15.9 + STOCK_OUT
    s = shade(s, "mp7_stock__buttstock", 3, [(box(front, 14.65, 0, 13.35), 5)])

    # --- magazines ----------------------------------------------------------------------------------
    wall, cap = outline(s, "mp7_magazine__magazine"), outline(s, "mp7_magazine__magazine_cap")
    groove = [(2.53, 11.1), (2.48, 8.33), (2.35, 4.83), (2.23, 1.42)]
    rib = [(4.73, 11.1), (4.67, 8.33), (4.53, 4.83), (4.38, 1.42)]
    s = set_group(s, "magazine_40", obj("magazine_40", "magazine", [(longer(wall, 1.6), 4)])
                  + obj("magazine_40", "magazine_cap", [(longer(cap, 1.6), 1)]), before="magazine")

    def far(q):
        return q[:-1] + [(q[-1][0] + EXTRA[0], q[-1][1] + EXTRA[1])]
    for part, g, r in (("magazine", groove, rib), ("magazine_40", far(groove), far(rib))):
        s = shade(s, "mp7_%s__magazine" % part, 4, [(band(g, 0.19), 2), (band(r, 0.08), 2)])
        s = shade(s, "mp7_%s__magazine_cap" % part, 1)
    for part, turns, foot in (("follower", 7, (3.0, 1.1)), ("follower_40", 12, (2.4, -7.3))):
        if part == "follower_40":
            plate = plate.replace("mp7_follower__", "mp7_follower_40__")
        else:
            plate = obj_re("mp7_follower__follower").search(s).group(0)
        s = set_group(s, part, follower(part, turns, foot) + plate, before="magazine")

    # --- foregrip, sights ---------------------------------------------------------------------------
    for name, t in (("front_grip", 3), ("front_grip_base", 1), ("front_grip_clip", 1), ("front_grip_clip1", 1), ("front_grip_release", 4), ("front_grip_axle", 5), ("front_grip_base_pin", 5)):
        s = tone(s, "mp7_foregrip__" + name, t)
    ribs = " ".join(box(-14.6, y + 0.11, -12.2, y - 0.11) for y in (2.25, 2.67, 3.09, 3.51, 3.92))
    s = shade(s, "mp7_foregrip__front_grip_release", 4, [(ribs, 2)])
    grip = group_re("foregrip").search(s).group(0)
    grip = "".join(m.group(0) for m in re.finditer(r"\n      <g id=.*?\n      </g>", grip, re.S))
    s = set_group(s, "foregrip_folded", turned(grip, "foregrip", "foregrip_folded", (-13.97, 9.43)), before="foregrip")
    for part, leaf, pivot in (("front_sight", ("front_sight", "elevation_adjustment_screw"), (-12.3, 18.39)),
                              ("rear_sight", ("rear_sight",), (11.22, 18.39))):
        whole = "".join(m.group(0) for m in re.finditer(r"\n      <g id=.*?\n      </g>", group_re(part).search(s).group(0), re.S))
        up = ""
        for m in re.finditer(r'\n      <g id="mp7_%s__(\w+)".*?\n      </g>' % part, whole, re.S):
            copy = m.group(0).replace("mp7_%s__" % part, "mp7_%s_up__" % part)
            up += turned(copy, part + "_up", part + "_up", pivot) if m.group(1) in leaf else copy
        s = set_group(s, part + "_up", up, before=part)
    with open(SVG, "w", encoding="utf-8", newline="\n") as f:
        f.write(s)


if __name__ == "__main__":
    main()
