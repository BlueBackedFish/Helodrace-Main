"""AH-64E, authored by hand from dimensions read off sections of the reference model. No reference vertex is copied.
add(name, mesh, node, tone): node = moving group, tone = 'ramp:index' in style.PALETTE. Metres, origin on the ground under the rotor axis."""
import math
import numpy as np
from geom import M, loft, prism, box, tube, rod, recess, facing

PARTS = []
PIVOT = {'fuselage': (0, 0, 0), 'main_rotor': (0, 0, 3.80), 'radar': (0, 0, 4.18), 'tail_rotor': (-.74, -8.77, 3.60), 'stabilator': (0, -8.55, 1.85),
         'tads': (0, 4.53, 1.50), 'pnvs': (0, 4.36, 1.90), 'gun': (0, 2.45, 1.08), 'gun_pitch': (0, 2.45, .64),
         'wheel_l': (-1.0, 1.15, .31), 'wheel_r': (1.0, 1.15, .31), 'wheel_tail': (0, -9.06, .72)}
PARENT = {'gun_pitch': 'gun'}                      # everything else hangs on the root
TILT = {}                                          # node -> rotation about its own Y in degrees


def add(name, m, tone, node='fuselage'):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node))


def pair(name, m, tone, node='fuselage'):
    """m is the right-hand (+X) part."""
    add(name + '_r', m, tone, node if node == 'fuselage' else node + '_r')
    add(name + '_l', m.mirror(), tone, node if node == 'fuselage' else node + '_l')


def both(y, *half): return [(x, y, z) for x, z in half] + [(-x, y, z) for x, z in half[::-1]]


# ---------------------------------------------------------------- hull: nose, canopy, cabin and tail boom in one cage
# half ring: 0 belly edge, 1 chine, 2 side, 3 window sill, 4 window top, 5 roof edge
RINGS = [
    both(4.06, (.16, 1.20), (.28, 1.25), (.46, 1.62), (.47, 1.77), (.37, 1.93), (.18, 1.985)),    # 0
    both(3.88, (.28, 1.16), (.48, 1.20), (.53, 1.62), (.535, 1.80), (.47, 1.96), (.27, 2.035)),   # 1
    both(3.54, (.32, 1.13), (.55, 1.17), (.575, 1.55), (.575, 1.75), (.50, 2.06), (.42, 2.105)),  # 2 screen base
    both(3.23, (.32, 1.12), (.57, 1.16), (.59, 1.55), (.588, 1.838), (.45, 2.385), (.375, 2.435)),  # 3 screen top
    both(2.23, (.32, 1.09), (.58, 1.14), (.605, 1.60), (.575, 2.14), (.37, 2.82), (.305, 2.865)),  # 4 frame between the seats
    both(2.09, (.32, 1.085), (.58, 1.14), (.605, 1.60), (.575, 2.11), (.355, 2.86), (.29, 2.91)),  # 5
    both(1.46, (.32, 1.07), (.58, 1.12), (.605, 1.60), (.575, 2.21), (.345, 2.965), (.285, 3.02)),  # 6
    both(1.02, (.32, 1.06), (.58, 1.11), (.605, 1.60), (.48, 2.76), (.41, 2.93), (.33, 3.00)),    # 7
    both(.70, (.32, 1.05), (.585, 1.15), (.60, 1.70), (.59, 2.45), (.54, 2.84), (.43, 2.96)),     # 8
    both(-.20, (.32, 1.03), (.585, 1.15), (.60, 1.70), (.595, 2.35), (.56, 2.80), (.47, 2.93)),   # 9
    both(-1.85, (.30, .995), (.53, 1.13), (.59, 1.50), (.59, 2.20), (.58, 2.70), (.46, 2.86)),    # 10
    both(-2.25, (.28, 1.00), (.47, 1.13), (.57, 1.45), (.57, 2.15), (.55, 2.61), (.39, 2.72)),    # 11
    both(-3.00, (.25, 1.03), (.42, 1.16), (.525, 1.50), (.52, 2.05), (.46, 2.31), (.30, 2.41)),   # 12
    both(-3.55, (.22, 1.06), (.38, 1.18), (.49, 1.50), (.485, 1.93), (.41, 2.14), (.24, 2.215)),  # 13
    both(-5.00, (.18, 1.13), (.30, 1.23), (.395, 1.48), (.385, 1.68), (.30, 1.86), (.16, 1.93)),  # 14
    both(-6.30, (.14, 1.18), (.25, 1.26), (.32, 1.45), (.31, 1.60), (.23, 1.74), (.12, 1.79)),    # 15
    both(-8.52, (.11, 1.18), (.20, 1.26), (.27, 1.42), (.26, 1.55), (.18, 1.67), (.10, 1.70)),    # 16
]


def merge(m, f, g):
    """Two faces that share one edge become one."""
    A, B = list(m.F[f][0]), list(m.F[g][0])
    a, b = next((a, b) for a, b in zip(A, A[1:] + A[:1]) if (b, a) in list(zip(B, B[1:] + B[:1])))
    i, j = A.index(b), B.index(a)
    return tuple((A[i:] + A[:i]) + (B[j:] + B[:j])[1:-1])


def hull():
    n = 12; m = loft(RINGS, 'hull'); at = lambda ring, j: ring * n + j
    glass, gone = [], set()
    for a, b in (((2, 3), (3, 3)), ((5, 3), (6, 3)), ((2, 7), (3, 7)), ((5, 7), (6, 7))):      # side panes run past a ring: one face each
        f, g = at(*a), at(*b); m.F[f] = (merge(m, f, g), 'hull'); gone.add(g); glass.append((f, .045))
    glass += [(at(2, 5), .04), (at(3, 5), .035), (at(5, 5), .035)]                             # windscreen and roof panes
    for f, mg in glass: recess(m, f, mg, .03)
    keep = [i for i in range(len(m.F)) if i not in gone]
    m.S = {k: m.S[i] for k, i in enumerate(keep) if i in m.S}; m.F = [m.F[i] for i in keep]
    return m


add('hull', hull(), 'paint:2')
add('spine', loft([both(y, (w, b), (t + .05, h - .07), (t, h)) for y, w, b, t, h in (
    (-3.42, .20, 2.10, .10, 2.235), (-4.00, .21, 2.00, .07, 2.165), (-5.00, .20, 1.86, .06, 2.065), (-6.30, .17, 1.72, .055, 2.00), (-7.80, .15, 1.62, .05, 1.955))]), 'paint:3')

# ---------------------------------------------------------------- equipment bays along the lower fuselage; the left one is taller
def bay(rows): return loft([[(.45, y, b), (x - .05, y, b), (x, y, b + .06), (x, y, t - c), (x - c, y, t), (.45, y, t)] for y, x, b, t, c in rows])


add('bay_r', bay([(4.03, .50, 1.22, 1.54, .04), (3.92, .68, 1.18, 1.59, .05), (3.70, .82, 1.15, 1.63, .05), (3.45, .895, 1.125, 1.665, .05), (2.95, .96, 1.11, 1.70, .05), (2.45, 1.01, 1.095, 1.695, .05),
                  (.95, 1.015, 1.055, 1.655, .05), (.25, .93, 1.035, 1.645, .05), (-.55, .93, 1.01, 1.80, .06), (-1.15, .94, 1.00, 1.82, .06), (-1.45, .99, 1.00, 1.77, .06), (-1.62, .91, 1.00, 1.71, .06), (-1.84, .66, 1.01, 1.63, .06)]), 'paint:2')
add('bay_l', bay([(4.03, .50, 1.22, 1.54, .04), (3.92, .68, 1.18, 1.59, .05), (3.70, .82, 1.15, 1.63, .05), (3.45, .895, 1.125, 1.67, .06), (2.95, .96, 1.11, 1.71, .07), (2.45, 1.01, 1.095, 1.79, .09),
                  (1.20, 1.02, 1.06, 1.99, .12), (.25, .94, 1.035, 1.99, .12), (-.55, .93, 1.01, 1.82, .07), (-1.15, .94, 1.00, 1.82, .06), (-1.45, .99, 1.00, 1.77, .06), (-1.62, .91, 1.00, 1.71, .06), (-1.84, .66, 1.01, 1.63, .06)]).mirror(), 'paint:2')
add('bay_bulge', loft([[(.98, y, 1.42 - .13 * k), (.98 + .10 * k, y, 1.42), (.98 + .10 * k, y, 1.62), (.98, y, 1.66)] for y, k in ((2.22, .35), (2.34, 1), (2.60, 1), (2.76, .35))]), 'paint:4')
pair('step', box(.58, .80, 1.80, 2.18, 1.62, 1.86), 'paint:4')

# ---------------------------------------------------------------- rotor pylon fairing, engines, exhaust suppressors
add('pylon_fairing', loft([
    both(1.30, (.10, 2.94), (.10, 3.02), (.08, 3.05), (.04, 3.07)), both(1.05, (.23, 2.92), (.22, 3.08), (.18, 3.14), (.10, 3.175)),
    both(.72, (.47, 2.85), (.47, 3.06), (.44, 3.14), (.34, 3.18)), both(-.55, (.52, 2.80), (.50, 3.00), (.475, 3.12), (.38, 3.17)),
    both(-1.00, (.52, 2.75), (.46, 2.95), (.42, 3.02), (.33, 3.06)), both(-1.90, (.50, 2.68), (.40, 2.79), (.36, 2.845), (.27, 2.885)),
    both(-2.35, (.42, 2.55), (.37, 2.60), (.33, 2.64), (.24, 2.69))]), 'paint:2')
SEC = [(.55, 2.86), (1.15, 2.865), (1.30, 2.76), (1.34, 2.52), (1.29, 2.28), (1.13, 2.14), (.55, 2.13)]
def nac(y, k=1.0, c=(.93, 2.50)): return [(c[0] + (x - c[0]) * k, y, c[1] + (z - c[1]) * k) for x, z in SEC]


n = loft([nac(-.31, .80), nac(-.46), nac(-1.90)]); recess(n, facing(n, (0, 1, 0)), .05, .05, rim='rim', wall='hole', floor='hole')
pair('nacelle', n, 'paint:3')
cowl = tube((.935, -.52, 2.50), (.935, .05, 2.50), [(0, .15), (.35, .20), (.55, .265), (.86, .26), (1, .19)], 12)
recess(cowl, facing(cowl, (0, 1, 0)), .045, .14, rim='rim', wall='hole', floor='black')
pair('engine_cowl', cowl, 'paint:4')
pair('engine_strut', loft([[(.55, y, 2.28), (.80, y, 2.38), (.80, y, 2.52), (.55, y, 2.48)] for y in (-.42, -.10)]), 'paint:2')


def suppressor():
    """Upturned exhaust: a box that leans back, open at the top between louvres."""
    q = [(.58, 2.845), (1.27, 2.845), (1.33, 2.74), (1.33, 2.42), (1.27, 2.22), (1.12, 2.11), (.70, 2.11), (.58, 2.30)]
    back = lambda x, z: -2.50 - (z - 2.11) * .59 - (.12 if x < 1 else 0) * (z - 2.11)
    m = loft([[(x, -1.86, z) for x, z in q], [(x, back(x, z), z) for x, z in q]])
    recess(m, facing(m, (0, 0, 1)), (.045, .045, .06, .05), .06, rim='rim', wall='hole', floor='black')
    for i in range(3):
        x = .755 + .165 * i; m.add(box(x - .022, x + .022, -2.84, -1.93, 2.77, 2.83, 'vane'))
    return m


pair('suppressor', suppressor(), 'paint:3')
pair('engine_scoop', loft([[(.72, y, z), (1.18, y, z), (1.18, y, 2.18), (.72, y, 2.18)] for y, z in ((-1.42, 1.98), (-1.95, 1.975), (-2.16, 2.09))]), 'paint:2')
pair('air_data_probe', rod((1.24, -1.80, 2.80), (1.24, -1.80, 2.98), .022, 6).add(rod((1.23, -1.80, 2.97), (1.74, -1.80, 2.97), .022, 6)).add(rod((1.70, -1.90, 2.97), (1.70, -1.68, 2.97), .018, 6)), 'dark:7')
pair('missile_sensor', box(.49, .60, -.42, -.18, 2.96, 3.26), 'paint:4')
add('wire_cutter', prism([(1.32, 3.00), (1.50, 3.00), (1.62, 3.13), (1.55, 3.14), (1.36, 3.04)], 'x', -.015, .015), 'paint:4')
add('roof_antenna', box(.17, .31, .62, .84, 3.16, 3.22).add(rod((-.14, .62, 3.16), (-.14, .62, 3.40), .02, 6)), 'paint:4')

# ---------------------------------------------------------------- main rotor. Turns counter-clockwise seen from above.
add('rotor_well', tube((0, .06, 3.10), (0, .06, 3.19), [(0, .37), (1, .36)], 16), 'dark:2')
add('mast', tube((0, 0, 3.10), (0, 0, 4.02), [(0, .11), (1, .10)], 12), 'dark:5')                  # the static mast carries the radar through the hub
sw = tube((0, 0, 3.36), (0, 0, 3.47), [(0, .20), (.5, .27), (1, .20)], 12)
for i in range(4): sw.add(box(-.05, .05, .20, .34, 3.39, 3.45).rot('z', 45 + 90 * i)).add(rod((.215, .215, 3.42), (.235, .235, 3.76), .018, 6).rot('z', 90 * i))
add('swashplate', sw, 'dark:7', 'main_rotor')
hub = tube((0, 0, 3.70), (0, 0, 3.90), [(0, .20), (.3, .25), (.7, .25), (1, .19)], 8)
grips, dampers, irons = M(), M(), M()
for i in range(4):
    a = 90 * i
    grips.add(loft([[(-w, r, 3.80 - h), (w, r, 3.80 - h), (w, r, 3.80 + h), (-w, r, 3.80 + h)] for r, w, h in ((.20, .11, .07), (.42, .13, .08), (.80, .10, .075), (.90, .11, .06))]).rot('z', a))
    for s in (1, -1): dampers.add(box(s * .165 - .022, s * .165 + .022, .34, .80, 3.74, 3.84).rot('z', a))
    irons.add(loft([[(-w, r, 3.775), (w, r, 3.775), (w, r, 3.825), (-w, r, 3.825)] for r, w in ((.86, .075), (.96, .10), (1.14, .16))]).rot('z', a))
add('hub', hub, 'dark:7', 'main_rotor'); add('blade_grips', grips, 'dark:6', 'main_rotor'); add('dampers', dampers, 'dark:4', 'main_rotor'); add('blade_irons', irons, 'dark:8', 'main_rotor')


def blade_ring(r, le, te, t, z=3.80):
    return [(le, r, z), (le + .07, r, z - t / 2), (te, r, z - .008), (te, r, z + .008), (le + .07, r, z + t / 2)]


BLADE = [(1.05, -.15, .13, .05), (2.10, -.235, .295, .055), (6.86, -.235, .295, .055), (7.315, -.06, .44, .03)]
for i in range(4): add(f'blade_{i + 1}', loft([blade_ring(*q) for q in BLADE]).rot('z', -90 * i), 'dark:3', 'main_rotor')
# mast head: a plain cap, or the fire control radar on top of it (node of its own, does not turn with the blades)
add('mast_head', tube((0, 0, 3.98), (0, 0, 4.22), [(0, .13), (.15, .175), (.8, .175), (.85, .195), (1, .13)], 12), 'dark:6')
RADOME = [(4.23, .34), (4.29, .60), (4.40, .715), (4.60, .72), (4.72, .66), (4.80, .52), (4.84, .30)]
add('radar_neck', tube((0, 0, 4.16), (0, 0, 4.27), [(0, .20), (1, .24)], 12), 'dark:5', 'radar')
dome = loft([[(r * math.cos(2 * math.pi * (j + .5) / 16), r * .90 * math.sin(2 * math.pi * (j + .5) / 16), z) for j in range(16)] for z, r in RADOME])
dome.S = {k: ('top',) if k // 16 > 2 else ('under',) if k // 16 < 2 else g for k, g in dome.S.items()}           # toned as a lid, a wall and a floor
dome.F = [(f, 'bevel' if 48 <= k < 64 else t) for k, (f, t) in enumerate(dome.F)]
add('radar_dome', dome, 'paint:4', 'radar')

# ---------------------------------------------------------------- tail
def fin_ring(z, le, te, t):
    c = le - te
    return [(0, le, z), (t * .75, le - .10 * c, z), (t, le - .35 * c, z), (.02, te, z), (-.02, te, z), (-t, le - .35 * c, z), (-t * .75, le - .10 * c, z)]


add('fin', loft([fin_ring(1.55, -7.55, -8.50, .13), fin_ring(2.00, -7.60, -8.65, .125), fin_ring(3.10, -8.23, -9.28, .115), fin_ring(4.02, -8.79, -9.62, .095), fin_ring(4.19, -8.90, -9.66, .07)]), 'paint:2')
add('tail_light', box(-.045, .045, -9.70, -9.62, 4.09, 4.17), 'lamp:2')
add('gearbox_tail', loft([[(x, y, z) for x, z in p] for y, p in [
    (-8.34, [(.06, 3.50), (.06, 3.76), (-.14, 3.76), (-.18, 3.62), (-.14, 3.50)]), (-8.50, [(.09, 3.42), (.09, 3.88), (-.16, 3.88), (-.24, 3.66), (-.18, 3.42)]),
    (-8.98, [(.09, 3.42), (.08, 3.86), (-.16, 3.88), (-.24, 3.66), (-.18, 3.42)]), (-9.32, [(.02, 3.55), (.02, 3.76), (-.06, 3.76), (-.09, 3.66), (-.06, 3.55)])]]), 'paint:3')
add('tail_rotor_mount', tube((-.20, -8.77, 3.60), (-.44, -8.77, 3.60), [(0, .15), (1, .09)], 8), 'dark:6')
tr = PIVOT['tail_rotor']
add('tail_hub', tube((-.40, *tr[1:]), (-.86, *tr[1:]), [(0, .05), (.35, .05), (.36, .085), (1, .075)], 8), 'dark:7', 'tail_rotor')
arm = M()
for k, (x, a) in enumerate(((-.68, 57.5), (-.80, -57.5))):                                       # two blade pairs crossing at 65 degrees
    arm.add(box(x - .025, x + .025, tr[1] - .045, tr[1] + .045, tr[2] - .42, tr[2] + .42).rot('x', a, (x, *tr[1:])))
    for s in (0, 1):
        b = loft([[(x, tr[1] + p, tr[2] + r), (x + t / 2, tr[1] + p + .06, tr[2] + r), (x + .004, tr[1] + c, tr[2] + r), (x - .004, tr[1] + c, tr[2] + r), (x - t / 2, tr[1] + p + .06, tr[2] + r)]
                  for r, p, c, t in ((.34, -.05, .05, .05), (.56, -.12, .13, .035), (1.40, -.12, .13, .025))])
        add(f'tail_blade_{2 * k + s + 1}', b.rot('x', a + 180 * s, (x, *tr[1:])), 'dark:3', 'tail_rotor')
add('tail_arms', arm, 'dark:8', 'tail_rotor')
sec = lambda x, le, te, t: [(x, le, 1.85), (x, le - .12, 1.85 + t), (x, te, 1.857), (x, te, 1.843), (x, le - .12, 1.85 - t)]
add('stabilator_wing', loft([sec(-1.61, -8.55, -9.12, .025), sec(-1.54, -8.43, -9.19, .045), sec(-.12, -8.36, -9.34, .065), sec(.12, -8.36, -9.34, .065), sec(1.54, -8.43, -9.19, .045), sec(1.61, -8.55, -9.12, .025)]), 'paint:2', 'stabilator')
add('stabilator_hinge', box(-.11, .11, -8.66, -8.44, 1.68, 1.90), 'paint:3')
add('whip_antenna', rod((0, -8.98, 4.18), (0, -9.05, 5.95), .012, 4), 'dark:3')

# ---------------------------------------------------------------- stub wings and pylons
def foil(x, le, te, d=0): return [(x, le, 1.85 + d), (x, le - .13, 1.955 + d), (x, le - .36, 1.93 + d), (x, te, 1.72 + d), (x, te, 1.70 + d), (x, le - .32, 1.71 + d), (x, le - .10, 1.755 + d)]


pair('wing', loft([foil(.50, .30, -.79), foil(2.42, .28, -.62, -.02)]), 'paint:3')
pair('wing_tip', tube((2.41, .02, 1.83), (2.61, .02, 1.83), [(0, .085), (.6, .085), (1, .045)], 8), 'paint:4')
pair('tip_light', box(2.40, 2.44, .15, .22, 1.80, 1.86), 'lamp:0')
STATION = {'inner': 1.55, 'outer': 2.30}
for k, x in STATION.items():
    pair('pylon_' + k, prism([(-.42, 1.72), (.02, 1.49), (.66, 1.44), (.74, 1.50), (.60, 1.78), (.05, 1.82)], 'x', x - .075, x + .075), 'paint:4')
    pair('ejector_' + k, box(x - .04, x + .04, .03, .50, 1.38, 1.48), 'dark:6')

# ---------------------------------------------------------------- nose sensors
add('sensor_shroud', loft([[(-.47, y, z0), (.47, y, z0), (.47, y, z1), (-.47, y, z1)] for y, z0, z1 in ((4.00, 1.68, 1.82), (4.07, 1.68, 1.82))]).add(
    box(.42, .47, 4.05, 4.20, 1.67, 1.83)).add(box(-.47, -.42, 4.05, 4.20, 1.67, 1.83)).add(box(-.27, .27, 4.00, 4.12, 1.22, 1.70)), 'paint:3')
add('sensor_shelf', tube((0, 4.43, 1.755), (0, 4.43, 1.80), [(0, .23), (1, .23)], 12).add(box(-.13, .13, 4.02, 4.28, 1.76, 1.795)), 'dark:6')
tads = box(-.055, .055, 4.36, 4.74, 1.30, 1.75)
for s in (1, -1):
    d = loft([[(s * x, 4.53 + r * math.cos(math.pi * (j + .5) / 6), 1.50 + r * math.sin(math.pi * (j + .5) / 6)) for j in range(12)] for x, r in ((.05, .235), (.09, .255), (.25, .255), (.30, .19))]); tads.add(d.outward())
add('tads_turret', tads, 'paint:4', 'tads')
for nm, x0, x1, z0, z1 in (('tads_window_r', .075, .245, 1.33, 1.66), ('tads_window_l', -.245, -.075, 1.38, 1.62)):
    w = box(x0, x1, 4.70, 4.80, z0, z1); recess(w, facing(w, (0, 1, 0)), .02, .02); add(nm, w, 'paint:5', 'tads')
add('pnvs_base', tube((0, 4.36, 1.80), (0, 4.36, 1.99), [(0, .185), (.85, .185), (1, .15)], 12), 'paint:3', 'pnvs')
add('pnvs_head', box(-.13, .13, 4.33, 4.55, 1.90, 2.07, ch=.03), 'paint:5', 'pnvs')
w = box(.0, .115, 4.54, 4.57, 1.92, 2.04); recess(w, facing(w, (0, 1, 0)), .015, .015); add('pnvs_window', w, 'paint:4', 'pnvs')
pair('laser_sensor', box(.55, .68, 3.62, 3.86, 1.65, 1.82).add(tube((.62, 3.80, 1.735), (.70, 3.88, 1.735), [(0, .055), (1, .055)], 8, 'eye')), 'paint:4')

# ---------------------------------------------------------------- chain gun: yoke turns about Z (node gun), cradle about X (node gun_pitch)
add('gun_ring', tube((0, 2.45, 1.05), (0, 2.45, 1.13), [(0, .24), (1, .27)], 12), 'dark:5')
yoke = tube((0, 2.45, 1.005), (0, 2.45, 1.05), [(0, .20), (1, .22)], 12)
for s in (1, -1): yoke.add(prism([(2.30, 1.02), (2.58, 1.02), (2.50, .60), (2.40, .60)], 'x', *sorted((s * .145, s * .185))))
add('gun_yoke', yoke, 'dark:7', 'gun')
path = [np.array(q) for q in ((-.02, 2.40, 1.02), (-.06, 2.36, .92), (-.05, 2.33, .80))]       # upper half of the feed chute, stays with the yoke
add('gun_chute', loft([[p + np.array(d) for d in ((-.045, -.03, 0), (.045, -.03, 0), (.045, .03, 0), (-.045, .03, 0))] for p in path]), 'dark:3', 'gun')
rec = box(-.105, .105, 2.12, 2.74, .56, .72, ch=.02).add(box(-.13, .13, 2.40, 2.50, .59, .69)).add(tube((.06, 2.14, .53), (.06, 2.62, .53), [(0, .05), (1, .05)], 8)).add(box(-.09, .01, 2.06, 2.30, .53, .66))
add('gun_receiver', rec, 'dark:5', 'gun_pitch')
bar = tube((0, 2.72, .655), (0, 3.76, .655), [(0, .05), (.33, .05), (.34, .032), (.74, .032), (.75, .046), (.985, .046), (1, .036)], 8)
recess(bar, facing(bar, (0, 1, 0)), .012, .05, wall='hole', floor='black'); add('gun_barrel', bar, 'dark:4', 'gun_pitch')
cage = M()
for s in (1, -1):
    q = [(s * .12, 2.00, .60), (s * .10, 2.08, .45), (s * .08, 2.68, .45), (s * .03, 3.08, .635)]
    for a, b in zip(q, q[1:]): cage.add(rod(a, b, .014, 5))
add('gun_cage', cage, 'dark:7', 'gun_pitch')

# ---------------------------------------------------------------- landing gear
def wheel(c, r, w, n):
    x, y, z = c; m = tube((x - w / 2, y, z), (x + w / 2, y, z), [(0, r * .80), (.2, r), (.8, r), (1, r * .80)], n, 'tire')
    for d in (1, -1): recess(m, facing(m, (d, 0, 0)), r * .30, .03, rim='tire', wall='tire', floor='rim')
    return m.add(tube((x - w / 2 - .01, y, z), (x + w / 2 + .01, y, z), [(0, r * .20), (1, r * .20)], 8, 'hubcap'))


pair('main_wheel', wheel(PIVOT['wheel_r'], .31, .18, 16), 'dark:2', 'wheel')
pair('gear_leg', rod((.66, 1.96, 1.12), (.84, 1.18, .33), .055, 8).add(rod((.72, 1.62, 1.10), (.795, 1.42, .57), .042, 8)).add(rod((.80, 1.15, .31), (.96, 1.15, .31), .045, 8)), 'dark:6')
pair('gear_cutter', prism([(1.42, .74), (1.62, .60), (1.44, .56), (1.60, .32), (1.55, .31), (1.36, .52)], 'x', .80, .82), 'dark:7')
add('tail_wheel', wheel(PIVOT['wheel_tail'], .155, .11, 12), 'dark:2', 'wheel_tail')
add('tail_leg', rod((0, -8.44, 1.60), (0, -9.02, 1.06), .035, 6).add(rod((.09, -8.45, 1.27), (.03, -9.00, 1.05), .03, 6)).add(rod((-.09, -8.45, 1.27), (-.03, -9.00, 1.05), .03, 6)).add(
    tube((0, -9.02, .93), (0, -9.02, 1.12), [(0, .055), (1, .065)], 8)).add(box(-.085, .085, -9.06, -8.98, .90, .94)).add(box(.07, .085, -9.09, -9.02, .69, .92)).add(box(-.085, -.07, -9.09, -9.02, .69, .92)), 'dark:7')

# ---------------------------------------------------------------- boom fittings
pair('flare_dispenser', loft([[(.24, y, z0), (x, y, z0 - .02), (x, y, z1), (.24, y, z1 + .02)] for y, x, z0, z1 in ((-6.16, .40, 1.27, 1.48), (-6.00, .55, 1.25, 1.47), (-5.84, .51, 1.26, 1.47), (-5.82, .32, 1.28, 1.46))]), 'paint:4')
add('flare_dispenser_aft', loft([[(-.20, y, 1.20), (x, y, 1.17), (x - .03, y, 1.40), (-.22, y, 1.42)] for y, x in ((-7.42, -.33), (-7.14, -.42))]), 'paint:4')
pair('aft_sensor', box(.37, .53, -4.42, -4.21, 1.45, 1.74), 'paint:4')
add('belly_pod', loft([[(-.04, y, b), (.36, y, b), (.40, y, 1.18), (-.06, y, 1.18)] for y, b in ((-2.45, 1.00), (-2.62, .905), (-3.66, .885), (-4.55, 1.12))]), 'paint:3')
add('belly_blades', prism([(-2.38, 1.02), (-2.14, 1.02), (-2.16, .74), (-2.32, .74)], 'x', -.035, -.01).add(prism([(-4.68, 1.14), (-4.54, 1.14), (-4.56, .94), (-4.66, .94)], 'x', -.10, -.075)), 'dark:6')
