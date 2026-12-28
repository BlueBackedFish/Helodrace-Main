"""Colours: the warm tan of ../M2A4LowPoly, same ramp and same rule, so that both vehicles stand side by side. One tone per continuous surface, never facet by facet."""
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
FIXED = {'glass': '33424a', 'black': '1a1b1b', 'dark': '2b2b2b', 'tread': '383838', 'metal': '4a4a48', 'shoe': '5c5b57', 'soot': '6a6055', 'burnt': '4a443d', 'barrel': '383838', 'cap': '2b2b2b', 'red': '8d3a30', 'lamp': 'b9b7ae'}


def swatch(key, level):
    if key == '': return TAN[max(0, min(9, level))]
    if key == 'gap': return TAN[1]
    if key == 'plate': return TAN[3]
    return rgb(FIXED[key])


def lit(nz):
    """Tone of a surface from its own mean normal: roof, slope, wall, underside."""
    return 7 if nz > .92 else 6 if nz > .30 else 4 if nz > -.30 else 2


def paint(part):
    """Colour of every face of a part. Faces of one strip (a side of a loft) share the tone of their mean normal."""
    m = part['mesh']; total = {}; out = []
    for i, (f, _) in enumerate(m.F):
        c = [m.V[j] for j in f]; k = m.S.get(i, i); total[k] = total.get(k, 0) + sum(np.cross(c[j] - c[0], c[j + 1] - c[0]) for j in range(1, len(c) - 1))
    for i, (_, t) in enumerate(m.F):
        t = t or part['tone'] or ''; more = int(t) if t.lstrip('-').isdigit() else 0; s = total[m.S.get(i, i)]      # a tag that is a number: tones up or down on top of the part's own step
        out.append(swatch('' if more else t, lit(float(s[2] / (np.linalg.norm(s) or 1))) + part['step'] + more))
    return out
