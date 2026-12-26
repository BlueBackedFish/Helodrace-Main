"""Parts of the M7 that no model shows: the M8's barrel, gas block and handguard after photographs, and the 16-inch barrel."""
import math
import re

SCALE = 24.0459                         # px per cm
PITCH = 24.05
SHORT = 146.6                           # the M8's muzzle lies this far behind the M7's, measured in a side view (2.4 inches)
GAS_BACK = 62                           # and its gas block
LONG = 3 * 2.54 * SCALE                 # the longest barrel is 16
TAPER = (1600, 1915)                    # the barrel between its shoulder and the seat of the gas block
FRONT = (2025, 2104)                    # and ahead of the gas block
STUB = (2018, 2125)                     # the same on the M8, where little of it is left


def tokens(d):
    """Commands of a path with absolute M, L, C and Z, each with its points."""
    out = []
    for cmd, body in re.findall(r"([MLCZ])([^MLCZ]*)", d):
        n = list(map(float, re.findall(r"-?\d+(?:\.\d+)?", body)))
        out.append((cmd, list(zip(n[::2], n[1::2]))))
    return out


def text(cmds):
    return " ".join(cmd + " ".join("%.2f,%.2f" % p for p in points) for cmd, points in cmds)


def remap(shapes, fn):
    """``fn`` takes the commands of one closed ring and returns the new ones, or None to drop it."""
    out = []
    for shape in shapes:
        head, d, tail = re.match(r'(.* d=")([^"]*)(".*)', shape, re.S).groups()
        rings = []
        for ring in re.findall(r"M[^M]*", d):
            new = None if "A" in ring else fn(tokens(ring))
            rings.append(ring if "A" in ring else new and text(new))      # the round hole lies behind every cut
        if any(rings):
            out.append(head + " ".join(filter(None, rings)) + tail)
    return out


def along(fn):
    return lambda ring: [(cmd, [(fn(x), y) for x, y in points]) for cmd, points in ring]


def stretch(span, by):
    """Makes the stretch ``span`` of the barrel longer by ``by`` px and moves what lies ahead of it."""
    a, b = span
    return along(lambda x: x if x <= a else x + by if x >= b else a + (x - a) * (b - a + by) / (b - a))


def px(x):
    """Photo to canvas: the handguard's rear screw and the pitch of the rail give place and scale."""
    return round(1388.2 + (x - 156) * PITCH / 88.8, 2)


def py(y):
    return round(246.6 + (y - 290) * PITCH / 88.8, 2)


def rounded(points, r=2.6):
    """A closed ring through canvas points with its corners rounded."""
    out = []
    for i, p in enumerate(points):
        ends = []
        for q in (points[i - 1], points[(i + 1) % len(points)]):
            n = math.hypot(q[0] - p[0], q[1] - p[1])
            k = min(r, n / 2) / n
            ends.append((p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k))
        out.append("%s%.2f,%.2f Q%.2f,%.2f %.2f,%.2f" % ("L" if i else "M", *ends[0], *p, *ends[1]))
    return " ".join(out) + " Z"


def window(top, x0, x1, bottom, x2, x3):
    """A window of the photo: its top edge from x0 to x1, its bottom edge from x2 to x3."""
    return rounded([(px(x0), top), (px(x1), top), (px(x3), bottom), (px(x2), bottom)])


def shape(fill, ring, windows=()):
    return '<path fill-rule="evenodd" style="fill:%s" d="%s"/>' % (fill, " ".join([ring, *windows]))


def m8_handguard(parts):
    """The M8's own handguard, in the tones of the M7's.

    Measured in a side view (https://commons.wikimedia.org/wiki/File:M8_carbine_with_suppressor.jpg) enlarged to 88.8 px per rail
    slot. Its rear end and rail are the M7's; the windows, the stepped front and the missing sling socket are its own."""
    old = parts["handguard"]
    front, top_front, crease, bevel = px(2245), px(2133), 283.8, py(570)
    side = [window(py(470), 245, 482, py(515), 226, 460)]
    side += [window(py(468), x, x + 281, py(522), x, x + 281) for x in (607, 963, 1321, 1678)] + [window(py(468), 2033, 2143, py(522), 2033, 2143)]
    low = [window(py(560), x, x + 88, py(708), x - 62, x + 32) for x in (258, 392)]
    under = [window(328, a, b, 335.6, a, b) for a, b in ((722, 820), (903, 1175), (1258, 1532), (1615, 1888), (1968, 2070))]
    slanted = [window(py(305), 258 + 136.2 * k, 333 + 136.2 * k, py(405), 214 + 136.2 * k, 291 + 136.2 * k) for k in range(9)]
    hump = [window(py(158), 1548, 1643, py(287), 1488, 1588), window(py(158), 1713, 1798, py(203), 1685, 1765),
            window(py(158), 1868, 1952, py(203), 1840, 1922), window(py(158), 2023, 2103, py(290), 1946, 2033),
            window(py(238), 1663, 1903, py(290), 1636, 1883), window(py(335), 1543, 1653, py(383), 1543, 1653),
            window(py(335), 1726, 2010, py(385), 1726, 2010)]
    teeth = "M1703.75,193 " + " ".join("L%.2f,193 L%.2f,185.75 L%.2f,185.75 L%.2f,193" % (x, x, x + 14, x + 14)
                                       for x in (1716.5 + 24.06 * k for k in range(7))) \
        + " L1884.92,193 L1884.92,185.75 L1904.6,185.75 L1912.8,193 L1914.5,194.5 L1703.75,194.5 Z"
    return [
        # the receiver behind the rearmost windows
        shape("#503e2c", "M1406,294 L1430,294 L1430,309.6 L1406,309.6 Z M1402,249 L1438,249 L1438,278 L1402,278 Z"),
        # the flat side, down to the bevel
        shape("#b59574", "M1375.25,275.6 L%g,275.6 L%g,%g L1499,%g L1474,344 L1456,358.6 L1384,358.6 L1390.6,341 L1390.6,326 L1375.25,303.5 Z" % (front, front, bevel + 1, bevel + 1),
              side + low),
        # the slanted top behind the raised front
        shape("#a28464", "M1375.25,278.2 L1375.25,235 C1375.25,233.4 1376.2,232.5 1378,232.5 L1398.6,232.5 C1400.4,232.5 1400.6,234.1 1403,234.1 "
                         "L1752,234.1 L1735,278.2 Z", slanted),
        shape("#907456", "M1401,234.1 L1748,234.1 L1748,242.9 L1401,242.9 Z"),
        # the raised front, stepped back at the muzzle for the gas valve
        shape("#997d5d", "M1712,234.1 L1716,234.1 C1723,234.1 1727,233.4 1730,230.6 L1735,225.6 C1736.6,224 1737,222.6 1737,220.6 L1737,207 "
                         "L%g,207 L%g,%g Q%g,%g %g,%g L%g,%g L1731,%g L1750.5,234.1 Z"
              % (top_front, top_front, py(325), top_front, py(345), px(2150), py(354), front, crease, crease), hump),
        # the bevel along the bottom
        shape("#80674b", "M1384,357.6 L1456,357.6 C1467,349 1474,322.6 1499,%g L%g,%g L%g,%g L1494,%g C1481,%g 1472,358 1455.6,369.8 L1388.7,369.8 Z"
              % (bevel, front, bevel, px(2230), py(672), py(672), py(672)), under),
        shape("#82684c", "M1703.75,193 L1912.8,193 L%g,203 L%g,207.6 L1745,207.6 C1740,207.6 1737,211 1737,217 C1736.4,216 1735,215.5 1732.6,215.5 "
                         "L1706,215.5 C1704.5,215.5 1703.75,214.7 1703.75,213.2 Z" % (top_front, top_front)),
        shape("#80674b", teeth),
        shape("#53412e", "M1703.75,194.3 L1914.2,194.3 L1921.2,200.8 L1703.75,200.8 Z"),
        *old[-4:-1]]                                # the rear screw and its boss


def m8_gas_block(parts):
    """The M7's block at the very front of the M8's handguard, with a longer valve that ends in a finger ring."""
    face = 2012.0
    body = [s for s in parts["gas_block"] if min(p[0] for _, q in tokens(re.search(r' d="M?([^"]*)"', s)[0]) for p in q) < face - 2]
    body = remap(body, along(lambda x: min(x, face) - GAS_BACK))
    ring = rounded([(1967.5, 213.3), (1993, 213.3), (1993, 238), (1986, 244.6), (1967.5, 244.6)], 5)
    hole = "M1989.7,230.4 A10.2,10.2 0 1 0 1969.3,230.4 A10.2,10.2 0 1 0 1989.7,230.4 Z"
    return [shape("#2c2f33", "M1950,240 L1957.6,240 L1957.6,265.5 L1953.6,265.5 L1950,262 Z"),
            shape("#33363a", "M1936,223.6 L1969.5,223.6 L1969.5,237.2 L1936,237.2 Z"),
            shape("#3e4247", "M1949,221.4 L1957,221.4 L1957,240 L1949,240 Z"),
            *body, shape("#3e4247", ring, [hole])]


def variants(parts):
    return {
        "barrel_short": remap(remap(parts["barrel"], stretch(STUB, GAS_BACK - SHORT)), stretch(TAPER, -GAS_BACK)),
        "gas_block_short": m8_gas_block(parts),
        "handguard_short": m8_handguard(parts),
        "barrel_16": remap(parts["barrel"], stretch(FRONT, LONG)),
    }
