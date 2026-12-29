"""16 px per unit, no filtering. Same paint as ../MH60MLowPoly/style.py: warm FDE in few, flat tones. A curved surface is never toned facet
by facet: all faces of one strip (geom.M.S, running along the part) share the tone picked from the strip's own normal; parts are a step apart by role."""
import math
SCALE = .875                     # units per metre, same as the Bradley work flow
PX = 1 / 16 / SCALE              # one texel in metres
def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


PALETTE = {
    'paint': tones((1, .862, .668), 58, 222),
    'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '454545', '555555', '636363', '4a4a4a', '7e7e7e'),
    'glass': rgb('33424a'), 'lamp': rgb('8d3a30', 'a88a50', 'b9b7ae'),
}
ROLE = (-2, -1, 0, 0, 1, 1, 1, 2)                                          # paint:N -> steps off the strip's tone
RAISED = ('spine', 'pylon_fairing', 'suppressor', 'fin', 'gearbox_tail')
LOW = ('bay', 'step', 'engine_scoop', 'belly_pod', 'stabilator')            # what lies lower than its neighbour seen from above
# The wing is lighter than the fuselage; what hangs under it is dark, so that only the missiles are tan behind the wing. Tones of upward faces, others are one step darker.
WING = ('wing', 'wing_tip')
PYLON = 'paint:1'
LAUNCHER = {'yoke': 'paint:1', 'web': 'paint:0', 'electronics': 'paint:2', 'rails': 'dark:2', 'lugs': 'dark:2', 'wires': 'dark:3'}
TAG = {'glass': 'glass:0', 'wall': 'dark:1', 'hole': 'dark:2', 'black': 'dark:0', 'vane': 'dark:6', 'eye': 'dark:2',
       'tire': 'dark:3', 'rim': 'paint:4', 'bevel': 'paint:1', 'hubcap': 'dark:6', 'face': 'dark:4', 'seal': 'dark:3'}


def cell(v): return math.floor(v / PX + 1e-4)
def on(v, c): return cell(v) == cell(c)


def paint(part, tag, p, n, s):
    """Tone of one texel. p = position in metres, n = face normal, s = normal of the strip the face belongs to."""
    name = part['name']; base = name[:-2] if name[-2:] in ('_l', '_r') else name
    ramp, i = (TAG.get(tag) or part['tone']).split(':'); i = int(i)
    x, y, z = p
    if tag == 'rim' and base in ('nacelle', 'engine_cowl', 'suppressor'): i = 5
    if tag in TAG and ramp != 'paint': return PALETTE[ramp][i]
    if base.startswith('blade_') and base[-1].isdigit():
        c = {'1': x, '2': -y, '3': -x, '4': y}[base[-1]]; r = max(abs(x), abs(y))
        if n[2] > -.9 and c < -.16 and 2.2 < r < 6.8: i = 8                # erosion strip on the leading edge
    elif base.startswith('m261') and tag == '':
        if on(y, -.06) or on(y, .66): i = 3
    elif '_canister' in base and tag == '':
        if on(y, -.22) or on(y, .22): i = 2
    elif '_rockets' in base:
        if y > 1.34: return PALETTE['dark'][3]
    hung = PYLON if base.startswith('pylon_') and base != 'pylon_fairing' else LAUNCHER[base.split('_')[1]] if base.startswith('m299') else None
    if hung: ramp, i = hung.split(':'); return PALETTE[ramp][max(0, int(i) - (n[2] < .3))]
    if ramp == 'paint':
        if base in WING and n[2] > .3: lit = 8
        elif tag == 'hull': lit = 6 if s[2] > .74 else 4 if s[2] > .05 else 3 if s[2] > -.5 else 1
        elif base in ('pylon_fairing', 'nacelle'): lit = 6 if s[2] > .6 else 3 if s[2] > -.25 else 1
        else: lit = 6 if s[2] > .25 else 3 if s[2] > -.25 else 1
        return PALETTE['paint'][min(9, max(0, lit + ROLE[i] + (1 if base.startswith(RAISED) else -1 if base.startswith(LOW) else 0)))]
    return PALETTE[ramp][i]
