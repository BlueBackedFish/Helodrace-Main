"""The two total losses, as on the M8. burnt: burnt out where it stood, the turret sunk on its ring. blown: the 20 mm rounds in the drum went up, the roof is torn open round the ring and the turret lies askew on the rear of the hull.
Same axes as parts.py. The shapes are made up; no photographs of wrecks were used."""
import math
import numpy as np
from shapes import A3, box, burst, circle, join, plate, prism, rod, sheet, tube, turned
import parts as P, damage as D, raster as R

STATES = ('burnt', 'blown')
BROKEN = {                                                                         # units shown the way damage.py breaks them
    'burnt': ('engine', 'driver_hatch', 'rear_hatch', 'sight', 'feed', 'headlight_left', 'fuel_left', 'float_right'),
    'blown': ('engine', 'driver_hatch', 'sight', 'feed', 'radar', 'gun', 'barrels', 'ramp', 'headlight_right', 'fuel_right', 'float_left', 'float_right', 'gear_left_front', 'gear_right_rear'),
}
GONE = {'burnt': ('shovel', 'tool_mattock'), 'blown': ('shovel', 'tool_', 'track_tools', 'rear_hatch_lid', 'rear_hatch_hinge', 'rear_hatch_arms', 'turret_plate', 'turret_basket', 'ammo_drum', 'seat', 'roof_boss', 'bin_can', 'driver_seat') }      # not there any more; names begin so
SINGED = ('front_fender', 'nose', 'glacis', 'vane', 'access_plate', 'torsion', 'mirror', 'spare', 'light', 'headlight', 'lifting_eye', 'float', 'skirt', 'fuel', 'tank', 'tail', 'front_tow', 'final_drive')      # scorched only; everything else is burnt through
LIE = {'burnt': dict(tilt=(-1.5, 2.0), yaw=0, at=(0, 0), gun=-4), 'blown': dict(tilt=(7.0, 5.0), yaw=146, at=(-.16, -.92), gun=0)}      # degrees about x and y, then about z; metres. The blown one is lowered until it lies on the hull
PARTS = {'burnt': [], 'blown': []}
ROOF, UNDER, AX, AY = P.ROOF, P.UNDER, *P.AXIS


def add(state, name, mesh, tone='paint:0', turret=False, zone='burnt'): PARTS[state].append(dict(name=name, mesh=mesh.outward(), tone=tone, node='turret' if turret else 'hull', unit=None, kit='wreck', turret=turret, zone=zone))


# ---------------------------------------------------------------- roof with a hole torn round the turret ring
N = 26
RIM = [(AX + r * math.sin(a), AY + r * math.cos(a)) for k in range(N) for a in (2 * math.pi * k / N,) for r in ((.80 if k % 2 else .68) + .05 * ((k * 7) % 5 - 2) / 2,)]
WIDE = [(AX + (x - AX) * 1.13, AY + (y - AY) * 1.13) if y > -.9 else (AX + (x - AX) * 1.05, AY + (y - AY) * 1.03) for x, y in RIM]
back = P.rear(ROOF)
add('blown', 'blown_roof', plate([(-1.29, back), (1.29, back), (1.29, 1.50), (-1.29, 1.50)], [RIM, circle(*P.RH, .33, 16), circle(-.69, 1.11, .27, 12)], lambda p: (*p, ROOF), lambda p: (*p, UNDER), jamb='soot', back='soot'))
add('blown', 'blown_roof_stain', plate(WIDE, [RIM], lambda p: (*p, ROOF + .005), lambda p: (*p, ROOF - .01), jamb='soot', back='soot')); PARTS['blown'][-1]['mesh'].F = [(f, 'soot') for f, _ in PARTS['blown'][-1]['mesh'].F]
petals = []
for k, (out, up) in {22: (.10, .16), 24: (.14, .20), 0: (.10, .14), 2: (.15, .22), 4: (.11, .15), 6: (.12, .10)}.items():
    a, b = np.array(RIM[k]), np.array(RIM[(k + 2) % N]); m = (a + b) / 2; d = (m - P.AXIS) / np.linalg.norm(m - P.AXIS) * out
    petals.append(sheet([(*a, ROOF), (*b, ROOF), (*(b * .8 + m * .2 + d), ROOF + up), (*(a * .35 + m * .65 + d * 1.4), ROOF + up * 1.25)], .016))
add('blown', 'blown_petals', join(*petals))
# what is left under it: the bent basket, the drum burst along its side, empty cases
def case(x, y, z, a): return tube((x - .10 * math.cos(a), y - .10 * math.sin(a), z), (x + .10 * math.cos(a), y + .10 * math.sin(a), z + .02), [(0, .024), (1, .022)], 6, 'metal')
FLOOR = .66
add('blown', 'blown_floor', prism([(AX + (x - AX) * 1.02, AY + (y - AY) * 1.05) for x, y in RIM], 'z', FLOOR - .02, FLOOR, 'black'))
add('blown', 'blown_basket', join(turned(AX + .05, AY + .08, [(.52, 1.16), (.57, 1.16), (.57, 1.22), (.52, 1.22)], 14, 'rust').rot('x', 12, (0, AY, 1.18)).rot('y', -8, (0, AY, 1.18)), *(rod((.05 + .54 * math.cos(a), AY + .08 + .54 * math.sin(a), 1.18 + .12 * math.sin(a)), (.05 + .44 * math.cos(a + .3), AY + .44 * math.sin(a + .3), FLOOR), .024, 5, 'rust') for a in (.4, 1.6, 2.8, 4.1, 5.3))))
add('blown', 'blown_drum', join(burst((-.30, -.36, .92), (.06, -.18, .96), .25, .10, .13, 7, 'rust', .014), sheet([(.18, -.52, .72), (.50, -.44, .82), (.44, -.12, .96), (.14, -.24, .80)], .018, 'rust'), *(case(*q, FLOOR + .03 + .02 * (i % 2), 1.3 * i) for i, q in enumerate(((.30, .12), (.18, .30), (-.12, .28), (.42, -.02), (-.36, .14), (.05, .10), (.34, .32), (-.25, .02))))))
# loose on the ground
def flat(poly, turn, at, t=.022, bow=.05, tag=''):
    """Plate lying on the ground, one end a little up."""
    m = prism(poly, 'z', 0, t, tag); X = max(abs(p[1]) for p in poly)
    for v in m.V: v[2] += bow * (v[1] / X * .5 + .5)
    return m.rot('z', turn).move((*at, .004))
add('blown', 'blown_lid', flat(circle(0, 0, .355, 18), 25, (2.12, -.28), .034, .10), 'paint:1')
add('blown', 'blown_plate', flat([(-.42, -.30), (.05, -.36), (.40, -.24), (.34, .18), (.08, .30), (-.10, .20), (-.36, .33)], -28, (-2.22, -1.45), .02, .10))
add('blown', 'blown_foam', join(box(-.075, .075, -.42, .42, 0, .34).rot('z', 31).move((-2.22, -.22, 0)), box(-.08, .08, -.24, .24, 0, .30).rot('z', -52).move((2.30, .95, 0))), 'paint:1', zone='scorched')
add('blown', 'blown_scrap', join(*(sheet([(x + r * math.cos(a), y + r * math.sin(a), .055 + .25 * r * math.cos(a)) for a, r in ((q, .17), (q + 1.7, .13), (q + 3.0, .19), (q + 4.6, .11))], .016) for x, y, q in ((-2.55, 1.35, .4), (2.72, -.75, 1.3), (1.95, 2.45, 2.2), (-2.15, 2.45, 3.0), (2.55, -2.1, .9)))))


def turned_over(mesh, state, z):
    """From its place on the vehicle to where the turret has come to lie."""
    q = LIE[state]; p = P.NODE['turret'][1]; return mesh.copy().rot('x', q['tilt'][0], p).rot('y', q['tilt'][1], p).rot('z', q['yaw'], p).move((*q['at'], z))


def height(parts, up):
    """Highest or lowest surface on a grid of 2 cm."""
    e = np.eye(3); view = (e[0], e[1], e[2]) if up else (-e[0], e[1], -e[2]); z, who, _ = R.draw(R.bake([dict(p, id=0) for p in parts]), view, (200, 200), 50, 400, 400); z = np.where(who < 0, -9 if up else 9, z if up else -z); return z if up else z[:, ::-1]


_done = {}
def wreck(state):
    """-> parts where they lie ('turret': True for what lies with the turret), numbers for the pictures"""
    if state in _done: return _done[state]
    hull, turret, q = [], [], LIE[state]
    for p in D.shown(BROKEN[state]):
        n = p['name']; k = p['node']
        if n in P.WIRES or n.startswith(GONE[state]) and not n.endswith('_broken') or state == 'blown' and n == 'roof': continue
        while k not in ('hull', 'turret') and k: k = P.NODE[k][0]
        m = p['mesh']; m = m.copy().rot('x', q['gun'], P.NODE['gun'][1]) if q['gun'] and p['node'] in ('gun', 'barrels') else m
        (turret if k == 'turret' else hull).append(dict(p, mesh=m, turret=k == 'turret', zone='scorched' if n.startswith(SINGED) and k != 'turret' else 'burnt'))
    for p in PARTS[state]: (turret if p['turret'] else hull).append(p)
    z = -.03
    if state == 'blown': gap = height([dict(p, mesh=turned_over(p['mesh'], state, 0)) for p in turret], False) - height([p for p in hull if p['name'] != 'blown_petals'], True); z = -float(gap.min()) - .015
    out = [dict(p, id=i) for i, p in enumerate(hull + [dict(p, mesh=turned_over(p['mesh'], state, z)) for p in turret])]; _done[state] = out, dict(pivot=[round(float(a + b), 4) for a, b in zip(P.NODE['turret'][1], (*q['at'], z))], rest_degrees=q['yaw'], tilt=q['tilt']); return _done[state]
