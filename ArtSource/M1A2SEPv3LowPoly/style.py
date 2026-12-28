"""Flat warm tan on the ramp of ../M2A4LowPoly/style.py: one tone per continuous surface, never facet by facet."""
import numpy as np


def rgb(h): return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


TAN = tones((1, .88, .70), 62, 238)
FIXED = {'glass': '33424a', 'black': '1a1b1b', 'dark': '2b2b2b', 'metal': '4a4a48', 'gun': '383838', 'rubber': '2b2b2b', 'shoe': '3c3c3a', 'soot': '6a6055', 'burnt': '4a443d', 'rust': '6b4e3b', 'red': '8d3a30', 'lamp': 'b9b7ae'}


def swatch(key, level): return rgb(FIXED[key]) if key else TAN[max(0, min(9, level))]


def lit(nz):
    """Tone of a surface from its own mean normal: roof, slope, wall, underside."""
    return 7 if nz > .92 else 6 if nz > .30 else 4 if nz > -.30 else 2


def paint(q):
    """Colour of every face of a part of parts.py: one tone for each strip of faces, from the mean normal of the strip."""
    m = q['mesh']; strip, area, out = {}, {}, []
    for i, (f, _) in enumerate(m.F):
        c = [m.V[j] for j in f]; k = m.S.get(i, i); v = sum(np.cross(c[j] - c[0], c[j + 1] - c[0]) for j in range(1, len(c) - 1)); strip[k] = strip.get(k, 0) + v; area[k] = area.get(k, 0) + np.linalg.norm(v)
    for i, (_, t) in enumerate(m.F):
        t = t or q['tone'] or ''; more = int(t) if t.lstrip('-').isdigit() else 0; t = '' if t.lstrip('-').isdigit() else t; k = m.S.get(i, i); s = strip[k]; n = np.linalg.norm(s)
        out.append(swatch(t, lit(float(s[2] / n) if n > .1 * area[k] else 0) + q['step'] + more))      # a turned part looks every way at once: tone of a wall
    return out


# wrecks, on the tones of ../M2A4LowPoly/style.py: paint burnt through, paint only scorched, and what is not paint
ZONES = {'burnt': tones((1, .93, .85), 40, 122), 'scorched': tones((1, .90, .77), 52, 172)}
WRECK = {'black': '121212', 'soot': '34302c', 'rust': '6b4e3b', 'metal': '514840', 'burnt': '3d3731', 'glass': '1c1e1f'}
def burn(c, zone):
    """A finished colour after the fire."""
    if c in TAN: return ZONES[zone][TAN.index(c)]
    for k in ('glass', 'burnt', 'soot', 'black'):
        if c == rgb(FIXED[k]): return rgb(WRECK[k])
    if max(c) >= 70: return rgb(WRECK['metal'])                    # bare metal, lamps: rusty
    v = max(c); return round(v * .84), round(v * .80), round(v * .76)
