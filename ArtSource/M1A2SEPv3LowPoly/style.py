"""Flat warm tan on the ramp of ../M2A4LowPoly/style.py: one tone per continuous surface, never facet by facet."""
def rgb(h): return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


TAN = tones((1, .88, .70), 62, 238)
FIXED = {'glass': '33424a', 'black': '1a1b1b', 'dark': '2b2b2b', 'metal': '4a4a48', 'gun': '383838', 'rubber': '2b2b2b', 'shoe': '3c3c3a', 'soot': '6a6055', 'burnt': '4a443d', 'red': '8d3a30', 'lamp': 'b9b7ae'}


def swatch(key, level): return rgb(FIXED[key]) if key else TAN[max(0, min(9, level))]


def lit(nz):
    """Tone of a surface from its own mean normal: roof, slope, wall, underside."""
    return 7 if nz > .92 else 6 if nz > .30 else 4 if nz > -.30 else 2
