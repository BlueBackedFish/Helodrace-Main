"""16 px per unit, no filtering. Warm FDE in few, flat tones (../MH60MLowPoly rules): a tone belongs to a whole surface, never to one facet of a curve.
Faces are toned by how they lie - roof, slope, wall, underside - plus the part's own step. Round bars take one tone all round ('rod')."""
import math
SCALE = .875                     # units per metre, same as the Bradley and the MH-60M
PX = 1 / 16 / SCALE              # one texel in metres
def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


# hue, darkest, lightest. 'fde' is the MH-60M DAP's own ramp, 'sand' a paler desert tan, 'coyote' the darker FDE of the ground weapons
SCHEMES = {'fde': ((1, .862, .668), 58, 222), 'sand': ((1, .905, .735), 66, 236), 'coyote': ((1, .86, .643), 58, 186)}
PALETTE = {
    'paint': tones(*SCHEMES['fde']),
    'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '454545', '555555', '636363', '747370'),
    'glass': rgb('33424a'), 'lamp': rgb('7c3a30', 'b9b7ae', '8f9a9c'), 'wood': rgb('6b4f34', '7d5f40'), 'brass': rgb('8a7446'),
}
TAG = {'glass': 'glass:0', 'cabin': 'dark:4', 'floor': 'dark:5', 'jamb': 'dark:3', 'black': 'dark:1', 'hole': 'dark:0', 'tire': 'dark:3', 'hub': 'dark:6', 'sprocket': 'dark:5', 'track_in': 'dark:1',
       'red': 'lamp:0', 'lens': 'lamp:1', 'mirror': 'lamp:2', 'wood': 'wood:1'}
ROOF, SLOPE, WALL, UNDER = 6, 5, 3, 1


def cell(v): return math.floor(v / PX + 1e-4)


def paint(part, tag, p, n):
    """Tone of one texel. p = position in metres, n = face normal."""
    x, y, z = p; tone = part['tone']; P = PALETTE['paint']
    if tag in TAG: ramp, i = TAG[tag].split(':'); return PALETTE[ramp][int(i)]
    if tag == 'tread': return PALETTE['dark'][2 if cell(y if abs(n[2]) > .5 else z) % 2 else 4]
    if tag == 'track_side': return PALETTE['dark'][3]
    if tag == 'rim': return P[3]
    if tag == 'dish': return P[1]
    if tag in ('slats_x', 'slats_y') and n[2] > .9:
        v = y if tag == 'slats_x' else x; return P[5] if cell(v) % 2 else P[1]
    if tone[0] == '=': return P[int(tone[1:])]
    ramp, i = tone.split(':'); i = int(i)
    if ramp != 'paint':
        if ramp == 'dark' and tag != 'rod' and abs(n[2]) < .5: i = max(0, i - 1)                        # sides of dark kit one step down
        return PALETTE[ramp][i]
    lit = ROOF if n[2] > .8 else SLOPE if n[2] > .35 else WALL if n[2] > -.5 else UNDER
    return P[min(9, max(0, lit + i))]
