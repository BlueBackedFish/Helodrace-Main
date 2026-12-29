"""One flat tone per bend of the airframe, no panel lines. Tones are the MH-60M's (../MH60MLowPoly/style.py): warm FDE that greys as it darkens."""
SCALE = .875                     # units per metre, same as the other low-poly models


def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


def tones(hue, lo, hi, n=10):
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1); out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


PALETTE = {'paint': tones((1, .862, .668), 58, 222), 'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '454545', '555555', '636363', '4a4a4a', '7e7e7e'), 'glass': rgb('33424a')}
TAG = {'glass': 'glass:0', 'wall': 'dark:2', 'hole': 'dark:1', 'exhaust': 'dark:2', 'intake': 'paint:0', 'bay': 'dark:3', 'bay_end': 'dark:2', 'inside': 'paint:2'}


def paint(part, tag):
    ramp, i = (TAG.get(tag) or tag or part['tone']).split(':'); return PALETTE[ramp][int(i)]
