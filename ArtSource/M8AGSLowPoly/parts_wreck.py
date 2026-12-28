"""The two total losses. burnt: burnt out where it stood, hatches open, the turret sunk on its ring. blown: the ammunition went up, the roof is torn open round the turret ring
and the turret lies askew across the engine deck. Same axes as parts.py. The shapes are made up; no photographs of wrecks were used."""
import math
import numpy as np
from geom import M, box, facing, join, prism, ring, rod, sheet, tube, plain
import parts as P, parts_damage as D, raster as R

STATES = ('burnt', 'blown')
BROKEN = {                                                        # broken parts of parts_damage.py used here
    'burnt': ['driver_hatch_broken', 'engine_broken', 'gunner_sight_broken', 'm2hb_broken', 'm2hb_ammo_broken', 'headlight_left_broken', 'l3_headlight_left_broken'],
    'blown': ['driver_hatch_broken', 'engine_broken', 'gunner_sight_broken', 'gun_broken', 'smoke_left_broken', 'smoke_right_broken', 'l3_smoke_left_broken', 'l3_smoke_right_broken', 'track_left_front_broken', 'suspension_left_front_broken', 'headlight_left_broken', 'l3_headlight_left_broken', 'skirt_left_front_broken'],
}
GONE = {'burnt': [], 'blown': ['m2hb', 'm2hb_ammo', 'loader_hatch', 'commander_hatch', 'mast', 'carrier_left_rear', 'turret_race', 'turret_lift_ring_rear']}      # units or parts that are not there any more
LOST = {                                                          # armour of LEVEL 3 that is gone
    'burnt': ['l3_turret_left_3', 'l3_turret_right_4', 'l3_hull_right_3', 'l3_hull_left_2', 'l3_glacis_left_3', 'l3_glacis_right_1'],
    'blown': ['l3_turret_left_1', 'l3_turret_left_4', 'l3_turret_left_5', 'l3_turret_right_2', 'l3_roof_plate', 'l3_turret_screen', 'l3_hull_left_1', 'l3_hull_left_2', 'l3_hull_left_4', 'l3_hull_right_2', 'l3_glacis_left_1', 'l3_glacis_left_2', 'l3_glacis_left_3', 'l3_glacis_right_4', 'skirt_left_rear'],
}
SINGED = ('fender', 'mudguard', 'glacis_panel', 'tow_', 'tail_light', 'telephone', 'rear_', 'lift_ring_front', 'headlight', 'skirt', 'l3_', 'hull_lower')      # scorched only; everything else is burnt through. Names begin so
LIE = {'burnt': dict(tilt=(-1.5, 2.0), yaw=0, at=(0, 0), gun=-5), 'blown': dict(tilt=(-6.5, 3.5), yaw=137, at=(-.42, -1.34), gun=0)}      # degrees about x and y, then about z; metres. The blown one is lowered until it lies on the hull
PARTS = {'burnt': [], 'blown': []}
ROOF = (-1.11, 1.11, -1.25, 1.0, 1.52)                            # flat roof of the hull: replaced by the torn plate


def add(state, name, mesh, turret=False, step=0, level=None): PARTS[state].append(dict(name=name, mesh=mesh, unit=None, kit='wreck', step=step, tone=None, smooth=0, wire=False, turret=turret, level=level))


# ---------------------------------------------------------------- turret: black openings with soot round them
LOADER_SOOT = [(-.31, .66), (-.33, .30), (-.29, -.10), (-.32, -.44), (-.05, -.47), (.10, -.45), (.29, -.26), (.27, .10), (.30, .40), (.26, .67)]
GUNNER_SOOT = [(.30, .46), (.31, .20), (.29, -.12), (.44, -.17), (.66, -.13), (.88, -.16), (.93, .05), (.90, .24), (.92, .44), (.62, .47)]
C = (P.CX, P.CY); round_ = lambda r, n=14, d=0: [(C[0] + (r + d * (k * 5 % 3 - 1)) * math.cos(2 * math.pi * k / n), C[1] + (r + d * (k * 5 % 3 - 1)) * math.sin(2 * math.pi * k / n)) for k in range(n)]
for s in STATES:
    add(s, f'{s}_gunner_opening', join(prism(GUNNER_SOOT, 'z', 2.33, 2.398, 'soot'), prism(P.shrink(P.GUNNER, .93), 'z', 2.33, 2.403, 'black')), True)
    add(s, f'{s}_commander_opening', join(prism(round_(.30, 14, .025), 'z', 2.52, 2.553, 'soot'), prism(round_(.215), 'z', 2.52, 2.558, 'black')), True)
add('burnt', 'burnt_loader_opening', join(prism(LOADER_SOOT, 'z', 2.33, 2.398, 'soot'), prism(P.shrink(P.LOADER, .93), 'z', 2.33, 2.403, 'black')), True)
# blown: the cover over the autoloader is gone and the roof round it is bent up
hole = [(-.24, .66), (-.30, .44), (-.22, .28), (-.31, .08), (-.24, -.12), (-.32, -.30), (-.18, -.50), (.02, -.44), (.08, -.54), (.12, -.30), (.27, -.22), (.21, .02), (.30, .22), (.24, .42), (.29, .62), (.06, .74)]
petal = lambda a, b, dx, dy, z, up: sheet([(*a, z), (*b, z), (b[0] * .75 + a[0] * .25 + dx, b[1] * .75 + a[1] * .25 + dy, z + up), (a[0] * .65 + b[0] * .35 + dx * 1.3, a[1] * .65 + b[1] * .35 + dy * 1.3, z + up * 1.2)], .014)
add('blown', 'blown_loader_opening', join(prism([(x * 1.18 if x > 0 else x * 1.08, .08 + (y - .08) * 1.12) for x, y in hole], 'z', 2.33, 2.398, 'soot'), prism(hole, 'z', 2.33, 2.404, 'black'),
    *(petal(hole[i], hole[j], dx, dy, 2.40, up) for i, j, dx, dy, up in ((1, 3, -.13, .02, .13), (4, 5, -.16, -.02, .08), (6, 8, .01, -.13, .10), (10, 11, .10, -.03, .14), (12, 14, .09, .03, .10), (15, 0, -.02, .12, .12)))), True)

# ---------------------------------------------------------------- hull: roof plate with a hole torn round the turret ring, and what is left under it
x0, x1, y0, y1, Z = ROOF
RIM = [(.02, .90), (-.22, .80), (-.38, .89), (-.55, .70), (-.76, .66), (-.72, .42), (-.90, .22), (-.80, 0), (-.93, -.24), (-.74, -.40), (-.78, -.64), (-.52, -.72), (-.44, -.92), (-.26, -.86), (-.20, -1.06),
       (-.02, -1.10), (.06, -.94), (.24, -.90), (.36, -1.0), (.50, -.76), (.72, -.72), (.74, -.46), (.95, -.28), (.84, -.02), (.97, .20), (.80, .42), (.84, .64), (.58, .72), (.46, .90), (.24, .82)]
cut = RIM.index((-.02, -1.10)); left, right = RIM[:cut], RIM[cut:]
add('blown', 'blown_roof', join(prism([(RIM[0][0], y1), (x0, y1), (x0, y0), (RIM[cut][0], y0), RIM[cut], *left[::-1]], 'z', Z - .022, Z), prism([(RIM[0][0], y1), RIM[0], *right[::-1], (RIM[cut][0], y0), (x1, y0), (x1, y1)], 'z', Z - .022, Z)))
wide = [(min(x1 - .01, max(x0 + .01, x * 1.13 + .02 * (-1) ** k)), min(y1 - .01, max(y0 + .01, y * 1.10 + .02 * (-1) ** (k // 2)))) for k, (x, y) in enumerate(RIM)]; stain = lambda a, b: prism([*a, *b[::-1]], 'z', Z - .01, Z + .005, 'soot')
add('blown', 'blown_roof_stain', join(stain(RIM[:cut + 1], wide[:cut + 1]), stain([*RIM[cut:], RIM[0]], [*wide[cut:], wide[0]])))
petals = M()
for k, (out, up) in {0: (.10, .20), 2: (.14, .16), 4: (.12, .22), 6: (.16, .15), 8: (.12, .07), 21: (.12, .08), 23: (.14, .18), 25: (.10, .22), 27: (.14, .15)}.items():
    a, b = RIM[k], RIM[(k + 2) % len(RIM)]; m = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2); L = math.hypot(*m); d = (m[0] / L * out, m[1] / L * out)
    petals.add(sheet([(*a, Z), (*b, Z), (b[0] * .82 + m[0] * .18 + d[0], b[1] * .82 + m[1] * .18 + d[1], Z + up), (a[0] * .35 + m[0] * .65 + d[0] * 1.4, a[1] * .35 + m[1] * .65 + d[1] * 1.4, Z + up * 1.25)], .016))
add('blown', 'blown_petals', petals)
FLOOR = .62
add('blown', 'blown_inside', join(box(-.83, .83, y0 - .02, y1 + .02, FLOOR - .04, FLOOR, 'black'), *(join(box(*sorted((s * .81, s * .83)), y0, y1, FLOOR, 1.02, 'soot'), box(*sorted((s * .81, s * 1.13)), y0, y1, 1.02, 1.04, 'soot'), box(*sorted((s * 1.11, s * 1.13)), y0, y1, 1.04, Z - .03, 'burnt')) for s in (1, -1)),
    *(box(-1.13, 1.13, *sorted((y, y + t)), 1.02, Z - .023, 'soot') for y, t in ((y0, -.02), (y1, .02))), *(box(-.83, .83, *sorted((y, y + t)), FLOOR, 1.02, 'soot') for y, t in ((y0, -.02), (y1, .02)))))
shell = lambda x, y, a, z: plain(rod((x - .36 * math.cos(a), y - .36 * math.sin(a), z), (x + .36 * math.cos(a), y + .36 * math.sin(a), z + .05), .065, 8, 'metal'))
add('blown', 'blown_basket', join(ring((.02, .06, 1.10), .66, .035, 'z', 14, 'rust').rot('x', 13, (0, 0, 1.10)).rot('y', -9, (0, 0, 1.10)), *(rod((.02 + .64 * math.cos(a), .06 + .64 * math.sin(a), 1.09 + .15 * math.sin(a) * .9), (.02 + .5 * math.cos(a + .2), .06 + .5 * math.sin(a + .2), FLOOR), .026, 5, 'rust') for a in (.5, 1.7, 2.9, 4.2, 5.3)),
    shell(.22, .36, .5, .70), shell(.30, .20, .9, .72), shell(-.05, .52, .15, .71), shell(-.30, .12, 2.1, .70), box(-.15, .15, -.14, .14, 0, .12, 'metal').rot('y', 22).rot('z', 30).move((-.36, .44, .74)), sheet([(.30, -.42, .70), (.66, -.28, .86), (.58, .06, 1.0), (.26, -.10, .80)], .02, 'rust'), sheet([(-.62, -.10, .74), (-.30, -.22, .72), (-.24, .02, .86), (-.52, .10, .95)], .02, 'rust')))

# ---------------------------------------------------------------- on the ground round the blown one
def flat(poly, turn, at, t=.022, bow=.05, tag=''):
    """Plate lying on the ground, one end a little up."""
    m = prism(poly, 'z', 0, t, tag); X = max(abs(p[1]) for p in poly)
    for v in m.V: v[2] += bow * (v[1] / X * .5 + .5)
    return m.rot('z', turn).move((*at, .004))
quad = lambda w, l: [(-w, -l), (w, -l), (w, l), (-w, l)]
add('blown', 'blown_loader_lid', flat([(x, y - .11) for x, y in P.LOADER], 32, (2.05, .95), .037, .10), step=1)
add('blown', 'blown_commander_lid', plain(tube((1.95, -.62, .042), (1.958, -.615, .109), [(0, .235), (.45, .235), (1, .15)], 12)), step=1)
add('blown', 'blown_carrier', flat([(-.36, -.30), (.36, -.34), (.30, .30), (-.28, .34)], -28, (-2.15, -.55), .03, .08), step=1)
add('blown', 'blown_scrap', join(*(sheet([(x + r * math.cos(a), y + r * math.sin(a), .055 + .25 * r * math.cos(a)) for a, r in ((q, .17), (q + 1.7, .13), (q + 3.0, .19), (q + 4.6, .11))], .016) for x, y, q in ((-1.95, 2.45, .4), (2.35, .15, 1.3), (-2.45, .35, 2.2), (.95, 3.75, 3.0), (1.90, 2.05, .9)))))
add('blown', 'blown_skirt', flat(quad(.18, .46), 21, (-2.10, -1.55)), step=1, level='level3')
add('blown', 'blown_blocks', join(box(-.19, .19, -.29, .29, 0, .44).rot('z', 34).move((-2.62, 1.75, 0)), box(-.2, .2, -.19, .19, 0, .36).rot('z', -17).move((2.45, 2.45, 0)), flat(quad(.33, .19), 12, (-.15, 3.85), .11, .04)), step=1, level='level3')


def without(mesh, faces):
    """Copy of a mesh with some faces left out."""
    o = mesh.copy(); o.F = [f for i, f in enumerate(mesh.F) if i not in faces]; new = {i: k for k, i in enumerate(i for i in range(len(mesh.F)) if i not in faces)}; o.S = {new[i]: g for i, g in mesh.S.items() if i in new}; return o


def turned(mesh, state, z):
    """From its place on the vehicle to where the turret has come to lie."""
    q = LIE[state]; p = P.NODE['turret'][0]; return mesh.copy().rot('x', q['tilt'][0], p).rot('y', q['tilt'][1], p).rot('z', q['yaw'], p).move((*q['at'], z))


def height(parts, up):
    """Highest or lowest surface on a grid of 2 cm."""
    b = R.bake([dict(p, id=0) for p in parts]); e = np.eye(3); q = R.draw(b, (e[0], e[1], e[2]) if up else (-e[0], e[1], -e[2]), (0, 0, 0), 50, 480, 480); z = q.z if up else -q.z[:, ::-1]; z = z.copy(); z[(q.id if up else q.id[:, ::-1]) < 0] = -9 if up else 9; return z


_done = {}
def wreck(level, state):
    """-> parts where they lie ('turret': True for what lies with the turret), numbers for the pictures"""
    if (level, state) in _done: return _done[level, state]
    lost = set(LOST[state]) | set(GONE[state]); broken = BROKEN[state] + [P.BREAKS[k] + '_broken' for k in LOST[state] if k in P.BREAKS]; hull, turret = [], []; q = LIE[state]
    for p in P.shown(level, broken):
        if p['unit'] in lost and not p['name'].endswith('_broken') or p['name'] in lost or p['wire']: continue
        m, n = p['mesh'], p['name']; p = dict(p, turret=p['node'] not in ('root', 'driver_hatch'), zone='front' if n == 'hull' else 'scorched' if n.startswith(SINGED) and p['node'] in ('root', 'driver_hatch') or n.startswith('l3_') else 'burnt')
        if n.startswith(('loader_well', 'gunner_well', 'commander_well')): continue
        if p['unit'] in P.OPEN: m = m.copy().rot('x', P.OPEN[p['unit']], P.NODE[p['unit']][0])
        if n == 'l3_mantlet': m = m.copy().move((0, .006, 0))       # its back lies in the plane of the mantlet's own, which shows when the gun hangs down
        if p['node'] == 'gun' and q['gun']: m = m.copy().rot('x', q['gun'], P.NODE['gun'][0])
        if state == 'blown' and n == 'hull': m = without(m, [i for i, g in m.S.items() if g[0] == 'top' and abs(sum(m.V[k][1] for k in m.F[i][0]) / 4 - (y0 + y1) / 2) < .01])
        if state == 'blown' and n == 'hull_lower': m = without(m, [facing(m, (0, 0, 1))])
        (turret if p['turret'] else hull).append(dict(p, mesh=m))
    for p in PARTS[state]:
        if p['level'] in (None, level): (turret if p['turret'] else hull).append(dict(p, zone='scorched' if p['name'] in ('blown_skirt', 'blown_blocks') else 'burnt'))
    z = -.03
    if state == 'blown':
        low = height([dict(p, mesh=turned(p['mesh'], state, 0)) for p in turret], False); top = height([p for p in hull if p['name'] != 'blown_petals'], True); z = -float((low - top).min()) - .015
    out = hull + [dict(p, mesh=turned(p['mesh'], state, z)) for p in turret]; info = dict(pivot=[round(a + b, 4) for a, b in zip(P.NODE['turret'][0], (*q['at'], z))], rest_degrees=q['yaw'], tilt=q['tilt'])
    for i, p in enumerate(out): p['id'] = i
    _done[level, state] = out, info; return out, info
