"""16 px per unit, no filtering. FDE paint in the colours of the Black Hawk sprites already in the mod (HD_MH60M_*):
upward faces are the lightest, walls darker, undersides darkest; each part is a step or two off that by its role."""
import math
import numpy as np
SCALE = .875                     # units per metre, same as the Bradley work flow
PX = 1 / 16 / SCALE              # one texel in metres
def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


PALETTE = {
    'paint': rgb('4f463d', '5b5147', '685c50', '716356', '796a5c', '7f6f60', '877665', '8e7c6a', '998774'),
    'dark': rgb('101010', '1c1c1c', '2b2b2b', '3b3b3b', '4a4a4a', '5e5e5e', '6d6d6d', '7e7e7e', '969696'),
    'glass': rgb('1c1c1c'), 'lamp': rgb('b8322a', 'c79a3a', 'd2d4d0'), 'yellow': rgb('a98718'),
}
FACING = ((.80, 6), (.45, 5), (.12, 4), (-.25, 3), (-.75, 2), (-9, 1))     # normal z -> paint step
ROLE = (-2, -1, 0, 1, 1, 2, 2, 3)                                          # paint:N -> steps off the facing step


TAG = {'glass': 'glass:0', 'wall': 'dark:1', 'hole': 'dark:2', 'black': 'dark:0', 'cabin': 'dark:3', 'floor': 'dark:4', 'jamb': 'paint:0', 'vane': 'dark:4',
       'tire': 'dark:3', 'rim': 'paint:4', 'hubcap': 'dark:6', 'body': 'dark:5', 'barrel': 'dark:3', 'neck': 'dark:5', 'face': 'dark:4', 'seal': 'dark:3'}


def cell(v): return math.floor(v / PX + 1e-4)
def on(v, c): return cell(v) == cell(c)
def inside(v, a, b): return cell(a) <= cell(v) < cell(b)
def frame(y, z, y0, y1, z0, z1):
    """2 on the outline, 1 inside, 0 outside."""
    if not (inside(y, y0, y1) and inside(z, z0, z1)): return 0
    return 2 if cell(y) in (cell(y0), cell(y1) - 1) or cell(z) in (cell(z0), cell(z1) - 1) else 1


def paint(part, tag, p, n):
    """Tone of one texel. p = position in metres, n = face normal."""
    name = part['name']; base = name[:-2] if name[-2:] in ('_l', '_r') else name
    ramp, i = (TAG.get(tag) or part['tone']).split(':'); i = int(i)
    if tag == 'rim' and base in ('engine_intake', 'exhaust'): i = 5
    x, y, z = p; side = abs(n[0]) > .55; top = n[2] > .55; under = n[2] < -.55
    if tag == 'glass': pass
    elif tag == 'hull':
        if z < .80 and not under: i = 1
        if side:
            for c in (-1.45, -3.42, -5.40, -7.0, 2.30):
                if on(y, c): i = 0
            if y < -3.42 and y > -8.0 and on(z, 1.0): i = 0
            if -3.4 < y < -1.45 and on(z, 1.10): i = 0
            for q in ((-2.02, -1.60, 1.74, 1.99), (-1.90, -1.60, 1.28, 1.52), (-2.14, -1.90, .80, 1.05), (-3.10, -2.80, 1.18, 1.46), (-3.95, -3.55, 1.30, 1.52)):
                k = frame(y, z, *q)
                if k: i = 0 if k == 2 else 2
            if 2.60 < y < 3.45 and .98 < z < 1.40 and (on(y, 2.66) or on(z, 1.02) or on(y, 3.40)): i = 0
            if frame(y, z, 2.70, 2.86, 1.24, 1.32): i = 6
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
        if top and (4.95 < r < 5.70 and (on(c, .02) or on(c, .19)) or c > -.10 and (on(r, 4.35) or on(r, 4.60)) or 1.75 < r < 2.55 and on(c, .10) or 7.55 < r < 7.80 and on(c, .30)): return PALETTE['yellow'][0]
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
    if ramp == 'paint':
        lit = next(k for lo, k in FACING if n[2] > lo)
        return PALETTE['paint'][min(8, max(0, lit + ROLE[i]))]
    return PALETTE[ramp][i]
