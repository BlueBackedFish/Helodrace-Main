"""16 px per unit, no filtering. Warm FDE paint in few, flat tones: a curved surface is never toned facet by facet. All faces of
one strip (geom.M.S, running along the part) share the tone picked from the strip's own normal; parts are a step apart by role."""
import math, os
import numpy as np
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
    'glass': rgb('33424a'), 'lamp': rgb('8d3a30', 'a88a50', 'b9b7ae'), 'yellow': rgb('8f7a3c'),
}
BLACK = os.environ.get('MH60M_PAINT') == 'black'                           # the second paint scheme: same steps, near black
if BLACK:                                                                  # the glass is lighter and small fittings are darker than on the FDE aircraft
    PALETTE.update(paint=tones((.985, 1, .985), 22, 92), glass=rgb('3f535e'), yellow=rgb('6b6248'), lamp=rgb('8d3a30', '8f7a50', '8a8983')); PALETTE['dark'][8] = rgb('666666')[0]
ROLE = (-2, -1, 0, 0, 1, 1, 1, 2)                                          # paint:N -> steps off the strip's tone
RAISED = ('gearbox_fairing', 'engine_deck', 'engine_intake', 'exhaust', 'jammer_base', 'fin', 'gearbox_tail', 'tail_rotor_mount')
LOW = ('step_fairing', 'flir', 'strut_fairing', 'wing_strut')
# The wing is lighter than the fuselage; what hangs under it is dark, so that only the missiles are tan behind the wing. Tones of upward faces, others are one step darker.
WING = ('wing_root', 'wing_arm', 'wing_spar', 'wing_tip')
PYLON = 'paint:1'
LAUNCHER = {'yoke': 'paint:1', 'web': 'paint:0', 'electronics': 'paint:2', 'rails': 'dark:2', 'lugs': 'dark:2', 'wires': 'dark:3'}


TAG = {'glass': 'glass:0', 'wall': 'dark:1', 'hole': 'dark:2', 'black': 'dark:0', 'cabin': 'dark:3', 'floor': 'dark:4', 'jamb': 'paint:0', 'vane': 'dark:4',
       'tire': 'dark:3', 'rim': 'paint:4', 'hubcap': 'dark:6', 'body': 'dark:5', 'barrel': 'dark:3', 'neck': 'dark:5', 'face': 'dark:4', 'seal': 'dark:3'}

if BLACK: TAG.update(cabin='dark:0', floor='dark:1')                       # an open door has to read as a hole


def cell(v): return math.floor(v / PX + 1e-4)
def on(v, c): return cell(v) == cell(c)
def inside(v, a, b): return cell(a) <= cell(v) < cell(b)
def frame(y, z, y0, y1, z0, z1):
    """2 on the outline, 1 inside, 0 outside."""
    if not (inside(y, y0, y1) and inside(z, z0, z1)): return 0
    return 2 if cell(y) in (cell(y0), cell(y1) - 1) or cell(z) in (cell(z0), cell(z1) - 1) else 1


def paint(part, tag, p, n, s):
    """Tone of one texel. p = position in metres, n = face normal, s = normal of the strip the face belongs to."""
    name = part['name']; base = name[:-2] if name[-2:] in ('_l', '_r') else name
    ramp, i = (TAG.get(tag) or part['tone']).split(':'); i = int(i)
    if tag == 'rim' and base in ('engine_intake', 'exhaust'): i = 5
    x, y, z = p; side = abs(n[0]) > .55; top = n[2] > .55; under = n[2] < -.55
    if tag == 'glass': pass
    elif tag == 'hull':
        if under and frame(x, y, -.30, .30, -.30, .30): i = 1 if frame(x, y, -.30, .30, -.30, .30) == 1 else 0
    elif base == 'cabin_door' and tag == '':
        if z < .86: i = 1
        if side and on(y, -.02): i = 1
    elif base == 'gearbox_fairing':
        if side and (on(y, 1.02) or on(y, 1.98)): i = 1
        if side and (y - 1.49) ** 2 + (z - 2.50) ** 2 < .012: i = 0 if cell(z) % 2 else 1
        if top and frame(x, y, -.21, .21, 2.22, 2.44): i = 0 if frame(x, y, -.21, .21, 2.22, 2.44) == 2 else 1
        if top and y < 2.2 and on(abs(x), .36): i = 3
    elif base == 'engine_deck':
        if on(y, -.95) or on(y, -1.65): i = 0
        if side and on(z, 2.52) and y > -1.65: i = 0
        if n[2] > .3 and -3.30 < y < -1.72 and abs(x) < .44: return PALETTE['dark'][6 if on(x, 0) or on(y, -2.5) else 5]   # grey access panels
        if side and frame(y, z, -.80, -.36, 2.64, 2.80): return PALETTE['dark'][5 if cell(z) % 2 else 3]
    elif base == 'fin':
        if on(z, 1.72) or on(z, 2.62): i = 0
        if y > -8.75 - (z - 2.36) * .92 + .28: return PALETTE['dark'][6]                          # grey leading edge
        if frame(y, z, -9.62, -9.30, 2.86, 3.12) == 1: i = 2
    elif base == 'stabilator_wing':
        if on(abs(x), .60) or on(abs(x), 1.52): i = 2
        if (inside(abs(x), 1.80, 1.99) or inside(abs(x), 1.10, 1.29)) and on(y, -9.90): return PALETTE['dark'][0]
        if y > -9.24: i = 3
        if top and inside(abs(x), 1.45, 1.95) and on(y, -9.16): return PALETTE['yellow'][0]
    elif base.startswith('blade_') and base != 'blade_cuffs':
        r, c = max(abs(x), abs(y)), 0
        c = {'1': x, '2': -y, '3': -x, '4': y}[base[-1]]
        if n[2] > -.9 and c < -.10 and r < 7.4: i = 8
        if r < 1.35: i = 5
    elif base.startswith('tail_blade'):
        q = np.array(p) - np.array((.375, -10.25, 3.79))
        if np.linalg.norm(q) < .62: i = 5
        if np.linalg.norm(q) > 1.50: i = 5
    elif base == 'jammer':
        return PALETTE['dark'][2 if cell(z) % 2 else 5]
    elif base == 'probe':
        if y < 3.42: i = 3
    elif base == 'flare_dispenser' and side and abs(x) > .5:
        if inside(y, -4.80, -4.52) and inside(z, 1.24, 1.46): return PALETTE['dark'][2 if (cell(y) + cell(z)) % 2 else 5]
    elif base in ('m260', 'm261') and tag == '':
        if on(y, .46) or on(y, 1.18): i = 3
        if y > 1.52: i = 3
    elif base == 'm230_chute':
        i = 6 if cell(x + y) % 2 else 4
    elif base.endswith('_canister') and tag == '':
        if on(y, .30) or on(y, .74): i = 2
    elif base.endswith('_head') and side:
        k = frame(y, z, 1.18, 1.50, 1.13, 1.29) or frame(y, z, 1.18, 1.50, .78, .93)
        if k == 2: i = 3
    elif base.endswith('_rockets'):
        if y > 1.86: return PALETTE['dark'][3]
    elif base == 'atas_tubes' and on(y, .56): i = 5
    elif base == 'm230_magazine' and (on(z, .80) or on(z, 1.08)): i = 2
    elif base == 'wing_spar' and top:
        if on(x if x > 0 else -x, 2.34): i = 2
    elif base == 'step_fairing' and top:
        i = 1
    if ramp == 'paint' and n[2] > .05 and base in ('gearbox_fairing', 'engine_deck') and (side or not top): i = 2   # from above, side details would be stubs on the slopes
    hung = PYLON if base.startswith('pylon') else LAUNCHER[base.split('_')[1]] if base.startswith(('m299', 'm310')) else None
    if hung: ramp, i = hung.split(':'); return PALETTE[ramp][max(0, int(i) - (n[2] < .3))]
    if ramp == 'paint':
        if base.startswith(WING) and n[2] > .3: lit = 8
        elif base.startswith('stabilator') and n[2] > .3: lit = 5
        elif base in ('gearbox_fairing', 'engine_deck'): lit = 6 if s[2] > .74 else 3
        elif tag == 'hull': lit = 6 if s[2] > .74 else 4 if s[2] > .05 else 3 if s[2] > -.5 else 1
        else: lit = 6 if s[2] > .25 else 3 if s[2] > -.25 else 1
        return PALETTE['paint'][min(9, max(0, lit + ROLE[i] + (1 if base.startswith(RAISED) else -1 if base.startswith(LOW) else 0)))]
    return PALETTE[ramp][i]
