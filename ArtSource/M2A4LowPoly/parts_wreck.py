"""What the two wrecks add to the vehicle. burnt: burnt out where it stood, hatches and ramp open. blown: the ammunition went up, the roof is torn
open round the turret ring and the turret lies across the rear deck. Units and axes as in parts.py (x from the hull centre line)."""
import math
from geom import M, box, loft, prism, ring, rod, tube
from parts import GROUND, burst, join, plain, sheet

STATES = ('burnt', 'blown')
GONE = {                                                          # nodes (with all that hangs on them) that are not there any more
    'burnt': ['antenna_left', 'antenna_right', 'rear_antenna_whip'],
    'blown': ['antenna_left', 'antenna_right', 'rear_antenna_whip', 'base_71', 'roof_hatch_hinge', 'skirt_left_front_3', 'skirt_left_rear_1', 'base_236', 'gunner_hatch', 'base_126', 'rear_periscope_1', 'driver_hatch', 'base_69', 'civ'],
}
BROKEN = {                                                        # broken parts of the damage model used here
    'burnt': ['tow_broken', 'gunner_sight_broken'],
    'blown': ['gun_broken', 'tow_broken', 'gunner_sight_broken', 'ifl_launcher_r_broken', 'ifl_launcher_l_broken', 'track_left_front_broken'],
}
LOST = {                                                          # reactive cases gone: every so many-th, counted along the row; on the left side of the blown one a whole stretch
    'burnt': lambda row, i, c: (i * 7 + CASES[row]) % 11 < 2,
    'blown': lambda row, i, c: (i * 7 + CASES[row]) % 11 < 4 or (row in ('BRAT_L_', 'BRAT_LL_') and -.6 < c[1] < 1.7),
}
CASES = {'BRAT_L_': 0, 'BRAT_R_': 0, 'BRAT_LL_': 7, 'BRAT_RL_': 6, 'BRAT_F_': 2}      # rows of modules, and where the count starts in each
SINGED = ('base_2', 'skirt_', 'side_plate', 'brat_', 'BRAT_', 'tail_light', 'tow_shackle', 'tow_bracket_', 'base_18', 'cooling_unit')      # scorched only; everything else is burnt through. Names begin so.
NOSE = 2.37                                                       # the glacis in front of this fold of the hull is only scorched
TURRET = {'burnt': dict(tilt=(-2.0, -2.5), yaw=0, move=(0, 0, -.05)), 'blown': dict(tilt=(5, 9), yaw=-128, move=(.62, -1.30, 0))}      # degrees about x and y, then about z; the blown one is lowered until it lies on the hull
GUN_DROP = {'burnt': -5, 'blown': 0}
ROOF = (-.9, 1.02, -2.17, 1.47, 1.63)                             # flat roof of the hull: replaced by the torn plate
PARTS = {'burnt': [], 'blown': []}


def add(state, name, mesh, turret=False, step=0): PARTS[state].append(dict(name=name, mesh=mesh, turret=turret, step=step))
def oval(c, a, b, z0, z1, tag, n=10): return tube((*c, z0), (*c, z1), [(0, 1), (1, 1)], n, tag, squash=(b, a))
def splash(c, R, z, tag, seed, squash=1, n=14):
    """Stain with a ragged edge."""
    r = [R * (.78 + .38 * ((k * 5 + seed) % 7) / 6) for k in range(n)]
    return prism([(c[0] + r[k] * squash * math.cos(2 * math.pi * k / n), c[1] + r[k] * math.sin(2 * math.pi * k / n)) for k in range(n)], 'z', z - .012, z, tag)


def lid(c, r, tilt, hinge, tag='', t=.03):
    """Hatch lid thrown open about a hinge that runs across the vehicle."""
    return oval(c, r, r, hinge[1] - t / 2, hinge[1] + t / 2, tag).rot('x', tilt, (0, *hinge))


# ---- burnt out: open hatches over black holes
add('burnt', 'burnt_gunner_opening', join(oval((-.30, 0), .27, .19, 2.23, 2.276, 'black'), splash((-.30, .02), .42, 2.2535, 'soot', 2, 1.15)), True)
add('burnt', 'burnt_commander_opening', oval((.375, -.06), .20, .20, 2.25, 2.345, 'black'), True)
add('burnt', 'burnt_commander_lid', lid((.375, -.08), .215, 118, (-.31, 2.36)), True, 1)
add('burnt', 'burnt_driver_opening', oval((-.69, 1.76), .185, .185, 1.50, 1.585, 'black'))
add('burnt', 'burnt_driver_lid', lid((-.69, 1.76), .20, 112, (1.545, 1.62)), step=1)
add('burnt', 'burnt_roof_stain', splash((0, -1.48), .52, 1.634, 'soot', 3, 1.45))

# ---- blown open: roof plate with a hole torn round the turret ring and a rip that runs back to the troop hatch
x0, x1, y0, y1, Z = ROOF
RIM = [(.02, 1.02), (-.20, .90), (-.36, .98), (-.55, .74), (-.74, .72), (-.70, .45), (-.84, .22), (-.74, .02), (-.82, -.25), (-.66, -.42), (-.70, -.66), (-.46, -.72), (-.38, -.95), (-.24, -.84), (-.20, -1.10), (-.30, -1.24), (-.06, -1.22),
       (-.02, -.98), (.16, -.86), (.30, -.98), (.46, -.72), (.66, -.70), (.70, -.44), (.88, -.28), (.80, -.02), (.92, .20), (.76, .42), (.78, .66), (.54, .74), (.44, .94), (.22, .88)]
cut = RIM.index((-.06, -1.22)); left, right = RIM[:cut], RIM[cut:]
torn = join(prism([(RIM[0][0], y1), (x0, y1), (x0, y0), (-.06, y0), RIM[cut], *left[::-1]], 'z', Z - .022, Z), prism([(RIM[0][0], y1), RIM[0], *right[::-1], (-.06, y0), (x1, y0), (x1, y1)], 'z', Z - .022, Z))
add('blown', 'blown_roof', torn)
wide = [(p[0] * 1.13 + .02 * (-1) ** k, p[1] * 1.12 + .02 * (-1) ** (k // 2)) for k, p in enumerate(RIM)]; wide = [(max(x0 + .01, min(x1 - .01, x)), y) for x, y in wide]
stain = lambda a, b: prism([*a, *b[::-1]], 'z', Z - .01, Z + .004, 'soot')
add('blown', 'blown_roof_stain', join(stain(RIM[:cut + 1], wide[:cut + 1]), stain([*RIM[cut:], RIM[0]], [*wide[cut:], wide[0]])))
petals = M()
for k, (out, up) in {1: (.16, .20), 3: (.22, .16), 5: (.10, .30), 7: (.14, .26), 9: (.20, .14), 11: (.10, .18), 24: (.10, .30), 26: (.14, .24), 28: (.20, .18), 30: (.12, .22)}.items():
    a, b = RIM[k], RIM[(k + 2) % len(RIM)]; m = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2); L = math.hypot(*m); d = (m[0] / L * out, m[1] / L * out)
    petals.add(sheet([(*a, Z), (*b, Z), (b[0] * .82 + m[0] * .18 + d[0], b[1] * .82 + m[1] * .18 + d[1], Z + up), (a[0] * .35 + m[0] * .65 + d[0] * 1.4, a[1] * .35 + m[1] * .65 + d[1] * 1.4, Z + up * 1.25)], .016))
add('blown', 'blown_petals', petals)
add('blown', 'blown_inside', join(box(x0 + .03, x1 - .03, -1.75, 1.35, .70, .74, 'black'), *[box(a, b, c, d, .74, Z - .023, 'soot') for a, b, c, d in ((x0 + .01, x0 + .03, -1.75, 1.35), (x1 - .03, x1 - .01, -1.75, 1.35), (x0 + .01, x1 - .01, 1.35, 1.37), (x0 + .01, x1 - .01, -1.77, -1.75))]))
add('blown', 'blown_basket', join(ring((.02, .02, 1.18), .58, .035, 'z', 14, 'rust').rot('x', 14, (0, 0, 1.18)).rot('y', -9, (0, 0, 1.18)),
    *[rod((.02 + .56 * math.cos(a), .02 + .56 * math.sin(a), 1.17), (.02 + .45 * math.cos(a + .2), .02 + .45 * math.sin(a + .2), .76), .025, 5, 'rust') for a in (.5, 1.7, 2.9, 4.2, 5.3)],
    box(-.13, .13, -.12, .12, 0, .10, 'metal').rot('y', 24).rot('z', 30).move((-.30, .22, .86)), box(-.12, .12, -.04, .04, 0, .30, 'metal').rot('x', -28).rot('z', 30).move((-.38, .10, .92)),
    *[plain(rod((x, y, .80), (x + .34 * math.cos(q), y + .34 * math.sin(q), .84), .045, 8, 'metal')) for x, y, q in ((.18, .38, .6), (.10, .22, .95), (.28, .10, .2))], sheet([(.35, -.45, .80), (.72, -.30, .95), (.62, .05, 1.10), (.30, -.10, .88)], .02, 'rust')))
add('blown', 'blown_driver_opening', join(oval((-.69, 1.76), .22, .22, 1.46, 1.545, 'burnt'), oval((-.69, 1.76), .185, .185, 1.47, 1.553, 'black')))
add('blown', 'blown_gunner_opening', join(oval((-.30, 0), .27, .19, 2.23, 2.262, 'black'), splash((-.30, .02), .42, 2.2535, 'soot', 2, 1.15)), True)
add('blown', 'blown_side_rib', join(*[box(-1.478, -1.44, y, y + .05, .52, .82, 'burnt') for y in (-.1, .60, 1.40)]))
flat = lambda w, l, a, at, bow=.05, tag='': loft([[(x, -l, z + t) for x, z in ((-w, 0), (w, 0))] + [(x, -l, z + t + .02) for x, z in ((w, 0), (-w, 0))] for t in (0,)] + [[(-w, 0, bow), (w, 0, bow * .5), (w, 0, bow * .5 + .02), (-w, 0, bow + .02)], [(-w, l, .01), (w, l, .03), (w, l, .05), (-w, l, .03)]], tag).rot('z', a).move((*at, GROUND + .002))
add('blown', 'blown_skirt_1', flat(.20, .40, 24, (-2.02, .75)), step=1); add('blown', 'blown_skirt_2', flat(.20, .38, -38, (-2.12, -.55)), step=1)
add('blown', 'blown_hatch', flat(.42, .24, 15, (1.98, 1.72), .07), step=1)
add('blown', 'blown_scrap', join(*[sheet([(x + r * math.cos(a), y + r * math.sin(a), GROUND + .055 + .25 * r * math.cos(a)) for a, r in ((q, .17), (q + 1.7, .13), (q + 3.0, .19), (q + 4.6, .11))], .016) for x, y, q in ((-1.95, 1.75, .4), (1.92, .55, 1.3), (-1.85, -1.55, 2.2), (.75, 3.95, 3.0))]))
RAMP = dict(turn=9, move=(-.16, -.10, 0))                        # blown: the ramp lies loose behind the vehicle
