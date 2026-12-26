"""Parts of the M7 that no model shows, made from the traced ones: the short M8 barrel and handguard and the 16-inch barrel."""
import re

SCALE = 24.0459                         # px per cm
PITCH = 24.05
SHORT = 2.6 * 2.54 * SCALE              # the M8's barrel is 10.4 inches long, the M7's 13
LONG = 3 * 2.54 * SCALE                 # the longest barrel is 16
HANDGUARD_SHORT = 6 * PITCH             # whole rail slots, the nearest to the 2.2 inches seen in side views
TAPER = (1600, 1915)                    # the barrel between its shoulder and the seat of the gas block
FRONT = (2025, 2104)                    # and ahead of the gas block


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


def shorten_handguard(ring):
    """Takes six rail slots out of the handguard, and with them one column of its windows; the next column becomes a short slot."""
    xs, ys = zip(*(p for _, points in ring for p in points))
    left, right, top, bottom = min(xs), max(xs), min(ys), max(ys)
    cut, end = 1757.0, 1757.0 + HANDGUARD_SHORT
    move = lambda by: along(lambda x: x - by)(ring)
    if left <= cut and right >= end:                    # runs the whole length
        out = []
        for cmd, points in ring:
            x = points[-1][0] if points else None
            if x is None or not cut < x < end:
                out.append((cmd, [(px if px <= cut else px - HANDGUARD_SHORT, y) for px, y in points]))
        return out
    if right < 1765 or left < cut:
        return ring
    if left >= 1960 and not bottom < 230:
        return move(HANDGUARD_SHORT)
    if bottom < 230:                                    # small windows under the rail
        return ring if right < 1895 else None         # their pitch is not that of the columns
    if top > 320 and left < 1865:                       # slanted windows along the bottom
        return move(52) if left > 1810 else None
    if left < 1865:                                     # second column from the front, cut short
        return along(lambda x: x - 47 if x > 1810 else x)(ring)
    return None


def variants(parts):
    return {
        "barrel_short": remap(parts["barrel"], stretch(TAPER, -SHORT)),
        "gas_block_short": remap(parts["gas_block"], along(lambda x: x - SHORT)),
        "handguard_short": remap(parts["handguard"], shorten_handguard),
        "barrel_16": remap(parts["barrel"], stretch(FRONT, LONG)),
    }
