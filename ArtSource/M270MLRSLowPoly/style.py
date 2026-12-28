"""Colours of the HIMARS launcher (../M142HIMARSLowPoly/style.py, 'fde'), copied so that hull and launcher are one paint. Few, flat tones: all faces of one strip or
smooth surface (geom.M.S) share the tone picked from the mean normal of that surface; parts are a step apart by role."""
SCALE = .875                     # units per metre
def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


FDE = tones((1, .862, .668), 58, 222)
PALETTE = {'paint': FDE, 'pod': FDE, 'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '454545', '555555', '636363', '4a4a4a', '7e7e7e'),
           'glass': rgb('33424a'), 'lamp': rgb('8d3a30', 'a88a50', 'b9b7ae')}
ROLE = (-2, -1, -1, 0, 0, 1, 1, 2)                                         # paint:N -> steps off the strip's tone
TAG = {'glass': 'glass:0', 'wall': 'dark:1', 'mesh': 'dark:3', 'cabin': 'dark:2', 'tire': 'dark:3', 'well': 'dark:2', 'link': 'dark:3', 'pad': 'dark:2',
       'lens_rim': 'dark:4', 'tube_rim': 'pod:5', 'cover': 'pod:1', 'pan': 'paint:0', 'rim': 'paint:1', 'ring': 'paint:3', 'hub': 'paint:4'}


def lit(z):
    """Step for a surface whose normal has this upward part: top, slope, wall, underside."""
    return 6 if z > .80 else 5 if z > .25 else 3 if z > -.35 else 1


def paint(part, tag, s):
    """Tone of one face. s = normal of the surface it belongs to."""
    if tag in ('plate', 'edge'): s = (0, 0, 0)                             # thin cover: its edges take the tone of its face, or they show as stray dashes
    ramp, i = (TAG.get(tag) or part['tone']).split(':'); i = int(i)
    if ramp in ('paint', 'pod'): return PALETTE[ramp][min(9, max(0, lit(s[2]) + ROLE[i]))]
    return PALETTE[ramp][i]
