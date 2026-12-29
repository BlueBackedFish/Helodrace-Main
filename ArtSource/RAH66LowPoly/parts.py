"""RAH-66, authored by hand from dimensions read off sections of the reference. No reference vertex is copied.
Metres, x starboard, y nose, z up; the rotor axis is x = y = 0, z = 0 is the height of the nose's side edge.
add(name, mesh, node, tone): node = moving group. tone and face tags: 'paint:N' / 'dark:N' / 'glass:0' in style.PALETTE."""
import math
import numpy as np
from geom import M, loft, prism, box, tube, rod, recess, facing, newell

PARTS = []
DOOR_PITCH = 3.76                       # the weapon bay runs nose up
CANT = 11                               # the fan leans to port
PIVOT = {'fuselage': (0, 0, 0), 'main_rotor': (0, 0, 2.1), 'fan': (.16, -6.61, .04), 'sensor': (0, 4.48, .10), 'sight': (0, 4.46, .36),
         'gun_turret': (0, 3.864, -.44), 'gun': (0, 3.93, -.44), 'door_r': (.975, -.035, .17), 'door_l': (-.975, -.035, .17),
         'efams_r': (.95, .09, .44), 'efams_l': (-.95, .09, .44)}
PARENT = {'gun': 'gun_turret'}
# rest attitude of a node's own axes: (axis, degrees)
BASE = {'fan': ('y', -CANT), 'door_r': ('x', DOOR_PITCH), 'door_l': ('x', DOOR_PITCH)}
OPEN = 90                               # degrees a bay door swings outwards


def add(name, m, tone, node='fuselage', kit=None):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node, kit=kit))


def pair(name, m, tone, node='fuselage', kit=None):
    """m is the right-hand (+x) part."""
    for k, q in (('_r', m), ('_l', m.mirror())): add(name + k, q, tone, node if node == 'fuselage' else node + k, kit)


def lerp(a, b, t): return a + (b - a) * t


# ---------------------------------------------------------------- hull
# half ring: 0 keel, 1 inner edge of the bay door, 2 belly edge, 3 top of the bay door, 4 side edge, 5 sill, 6 roof edge, 7 centre
def ring(y, keel, belly, side, sill, roof, top, y3=None, y4=None, f=.15):
    """belly and side: (x, z); sill and roof: (x, z) or (x, y, z); top: z or (y, z)."""
    p3 = lambda q: (q[0], y, q[1]) if len(q) == 2 else q
    b, s = p3(belly), p3(side); s = (s[0], y if y4 is None else y4, s[2]); t = top if isinstance(top, tuple) else (y, top)
    a = min(.35, .6 * b[0]); d = [lerp(s[i], b[i], f) for i in range(3)]
    if y3 is not None: d[1] = y3
    return [(0, y, keel), (a, y, lerp(keel, b[2], a / b[0])), b, tuple(d), s, p3(sill), p3(roof), (0, *t)]


HULL = [
    ring(-5.80, -.66, (.16, -.65), (.21, -.62), (.19, -.10), (.10, .12), .13),                                                          # 0 inside the fan housing
    ring(-5.20, -.70, (.29, -.69), (.45, -.38), (.36, .02), (.21, .29), .33),                                                        # 1
    ring(-4.40, -.595, (.22, -.59), (.62, -.055), (.485, .19), (.345, .42), .43),                                                    # 2
    ring(-2.80, -.57, (.41, -.565), (.94, .055), (.77, .35), (.59, .64), .65),                                                       # 3
    ring(-2.30, -.57, (.50, -.56), (1.01, .095), (.81, .50), (.60, .895), .895),                                                     # 4
    ring(-1.21, -.56, (.565, -.55), (1.01, .165), (.84, .53), (.60, .98), .98, y3=-1.10, y4=-1.15),                                  # 5 aft edge of the bay
    ring(.95, -.465, (.58, -.46), (1.00, .315), (.616, .80, .745), (.304, .78, 1.46), (.80, 1.48), y3=1.03, y4=1.0),                 # 6 front edge of the bay
    ring(2.00, -.41, (.545, -.40), (.86, .265), (.699, 2.05, .555), (.304, 1.954, 1.46), (1.95, 1.48)),                              # 7
    ring(2.72, -.365, (.475, -.355), (.73, .21), (.657, 2.72, .44), (.218, 2.68, 1.42), (2.68, 1.42)),                               # 8
    ring(3.55, -.31, (.355, -.295), (.585, .14), (.567, .31), (.36, .765), .775),                                                    # 9
    ring(4.22, -.25, (.27, -.235), (.47, .10), (.43, .21), (.33, .40), .42),                                                         # 10
]
STRIP = ('paint:1', 'paint:1', 'paint:3', 'paint:3', 'paint:5', 'paint:5', 'paint:7')
BAY = (5, (1, 2))                       # between rings 5 and 6: the door openings
GROOVE = [(.34, -2.87), (.45, -2.87), (.27, -4.32), (.17, -4.32)]          # exhaust slot in the tail boom deck


def sink(m, k, pts, depth, wall, floor):
    """Like geom.recess, with the opening given as (x, y) points on face k."""
    f, t = m.F[k]; P = [m.V[i] for i in f]; n = newell(P); inn = [np.array((x, y, P[0][2] - ((x - P[0][0]) * n[0] + (y - P[0][1]) * n[1]) / n[2])) for x, y in pts]
    c = sum(inn) / 4; o = min(([inn[(i * s + r) % 4] for i in range(4)] for s in (1, -1) for r in range(4)), key=lambda q: sum(np.linalg.norm(a - b) for a, b in zip(P, q)))
    a = len(m.V); m.V += o + [p - n * depth for p in o]; b = a + 4; m.F[k] = (tuple(range(b, b + 4)), floor); m.S.pop(k, None)
    for i in range(4):
        j = (i + 1) % 4; m.F.append(((f[i], f[j], a + j, a + i), t)); m.F.append(((a + i, a + j, b + j, b + i), wall))


def hull():
    m = M(closed=False); n = 14; J = 8
    for r in HULL: m.V += [np.array(p, float) for p in r] + [np.array((-x, y, z), float) for x, y, z in r[-2:0:-1]]
    R = lambda i, j: i * n + j
    L = lambda i, j: i * n + (n - j) % n
    grooves = []
    for i in range(len(HULL) - 1):
        for j in range(J - 1):
            if i == BAY[0] and j in BAY[1]: continue
            for s, q in ((1, R), (-1, L)):
                f = (q(i, j), q(i, j + 1), q(i + 1, j + 1), q(i + 1, j)); f = f[::-1] if s > 0 else f
                if (i, j) == (2, 6): grooves.append((len(m.F), s))
                m.F.append((f, STRIP[j]))
    k = len(HULL) - 1
    m.F.append((tuple(range(n)), 'paint:1')); m.F.append((tuple(k * n + j for j in range(n))[::-1], 'paint:4'))
    # the two weapon bays: pockets behind the door openings
    for s, q in ((1, R), (-1, L)):
        rim = {}
        for i, rows in ((5, ((.18, -.46), (.18, .29), (.80, .29))), (6, ((.18, -.38), (.18, .40), (.80, .40)))):
            a = len(m.V); y = (lambda z: -1.21 + .18 * (z + .55)) if i == 5 else (lambda z: .95 + .121 * (z + .46))       # in the plane of the opening's edge
            m.V += [np.array((s * x, y(z), z)) for x, z in rows]; rim[i] = [q(i, 1), q(i, 2), q(i, 3), a + 2, a + 1, a]
        F = [((rim[5][c], rim[5][c + 1], rim[6][c + 1], rim[6][c]), 'bay') for c in (2, 3, 4)] + [((rim[5][5], rim[5][0], rim[6][0], rim[6][5]), 'bay'), (tuple(rim[5][::-1]), 'bay_end'), (tuple(rim[6]), 'bay_end')]
        m.F += [(f if s > 0 else f[::-1], t) for f, t in F]
    for f, s in grooves: sink(m, f, [(s * x, y) for x, y in GROOVE], .09, 'hole', 'exhaust')
    return m


add('hull', hull(), 'paint:5')
add('chin', loft([[(-w, y, a), (w, y, a), (w * .9, y, b), (-w * .9, y, b)] for y, w, a, b in ((4.0, .28, -.255, -.225), (4.50, .24, -.25, -.215), (4.72, .12, -.235, -.215))]), 'paint:1')


# ---------------------------------------------------------------- canopy: flat panes standing 1.5 cm proud of the hull side
def pane(ring_a, ring_b, pts, out=.015, into=.03):
    """Prism over the hull side between two rings; pts are (y, z)."""
    a, b, c = (np.array(p) for p in (HULL[ring_a][5], HULL[ring_a][6], HULL[ring_b][5])); n = np.cross(b - a, c - a); n /= np.linalg.norm(n) * (1 if n[0] > 0 else -1)
    q = [np.array((a[0] - ((y - a[1]) * n[1] + (z - a[2]) * n[2]) / n[0], y, z)) for y, z in pts]
    return loft([[p - n * into for p in q], [p + n * out for p in q]], 'glass')


pair('window_rear', pane(6, 7, [(.83, 1.42), (1.85, 1.42), (2.205, .84), (2.075, .625), (.965, .80), (.875, 1.08)]), 'glass:0')
pair('window_mid', pane(7, 8, [(2.01, 1.41), (2.585, 1.375), (2.475, .87), (2.33, .885)]), 'glass:0')
pair('window_front', pane(8, 9, [(2.70, 1.345), (3.445, .81), (3.275, .395), (2.475, .54)]), 'glass:0')
add('windscreen', loft([[(-x, y, z - d), (x, y, z - d), (x, y + .5 * e, z + e), (-x, y + .5 * e, z + e)] for x, y, z, d, e in ((.158, 2.735, 1.372, .05, .012), (.30, 3.47, .831, .05, .012))], 'glass'), 'glass:0')
add('roof_window', loft([[(-w, y, 1.38), (w, y, 1.38), (w, y, a), (v, y, b), (-v, y, b), (-w, y, a)] for y, w, v, a, b in (
    (.70, .20, .11, 1.485, 1.52), (1.30, .215, .12, 1.495, 1.55), (1.95, .21, .12, 1.495, 1.555), (2.40, .175, .10, 1.465, 1.505), (2.63, .155, .09, 1.435, 1.452))], 'glass'), 'glass:0')

# ---------------------------------------------------------------- engine deck and rotor fairing
E = [(.80, (.58, 1.00), (.625, 1.07), (.38, 1.37)), (.45, (.64, .88), (.76, 1.005), (.50, 1.42)), (-.10, (.74, .68), (.98, .89), (.61, 1.42)), (-.60, (.78, .60), (.99, .81), (.60, 1.37)),
     (-1.40, (.80, .53), (.96, .69), (.635, 1.17)), (-2.30, (.74, .52), (.785, .562), (.605, .905))]
deck = loft([[(x, y, z) for x, z in (u, e, t)] + [(-x, y, z) for x, z in (t, e, u)] for y, u, e, t in E])
TAG = {0: 'intake', 1: 'paint:5', 2: 'paint:7', 3: 'paint:5', 4: 'intake', 5: 'paint:1'}
deck.F = [(f, TAG[deck.S[k][0]] if k in deck.S else 'paint:5') for k, (f, _) in enumerate(deck.F)]
deck.F = [(f, 'paint:5' if t == 'intake' and min(deck.V[i][1] for i in f) > -.2 else t) for f, t in deck.F]          # the front of the slot is seen edge-on and would show as a stub
add('engine_deck', deck, 'paint:5')


def oval(half): return half + [(-x, y, z) for x, y, z in half[-2:0:-1]]


low = oval([(0, 1.00, 1.34), (.22, .92, 1.34), (.42, .62, 1.34), (.56, .25, 1.33), (.62, -.20, 1.31), (.60, -.65, 1.25), (.50, -1.10, 1.14), (.32, -1.50, 1.03), (0, -1.74, .98)])
high = oval([(0, .66, 1.825), (.17, .60, 1.825), (.33, .40, 1.825), (.44, .10, 1.82), (.50, -.25, 1.815), (.48, -.60, 1.785), (.40, -.92, 1.73), (.23, -1.20, 1.65), (0, -1.32, 1.60)])
dome = loft([low, high]); dome.F = [(f, 'paint:4' if k in dome.S else 'paint:8') for k, (f, _) in enumerate(dome.F)]
add('rotor_fairing', dome, 'paint:4')
add('rotor_collar', tube((0, 0, 1.70), (0, 0, 1.885), [(0, .43), (1, .43)], 16), 'dark:3')

# ---------------------------------------------------------------- main rotor: five blades, turning counter-clockwise
Z = 2.10
add('hub', tube((0, 0, 1.90), (0, 0, 2.36), [(0, .60), (.80, .47), (.92, .45), (1, .40)], 15), 'dark:4', 'main_rotor')
add('hub_cap', tube((0, 0, 2.35), (0, 0, 2.41), [(0, .16), (1, .15)], 10), 'dark:6', 'main_rotor')
PLAN = ((1.36, .19, .26), (2.10, .20, .27), (5.45, .16, .24), (6.05, -.06, .235))        # distance from the axis, leading and trailing edge
cuffs = M()
for i in range(5):
    turn = 90 - 72 * i
    cuffs.add(loft([[(-a, r, Z - t), (b, r, Z - t), (b, r, Z + t), (-a, r, Z + t)] for r, a, b, t in ((.42, .16, .16, .09), (.74, .26, .27, .09), (1.10, .22, .30, .085), (1.40, .17, .24, .05))]).rot('z', turn - 90))
    b = loft([[(-a, r, Z), (-a + .06, r, Z - t), (c, r, Z - .006), (c, r, Z + .006), (-a + .06, r, Z + t)] for (r, a, c), t in zip(PLAN, (.045, .04, .03, .015))])
    add(f'blade_{i + 1}', b.rot('z', turn - 90), 'dark:3', 'main_rotor')
add('blade_cuffs', cuffs, 'dark:5', 'main_rotor')
add('radar_neck', tube((0, 0, 2.41), (0, 0, 2.58), [(0, .30), (1, .22)], 12), 'dark:4', kit='radar')
add('radar_dome', tube((0, 0, 2.58), (0, 0, 3.41), [(0, .62), (1, .28)], 16), 'paint:6', kit='radar')

# ---------------------------------------------------------------- fan in the tail: a canted slab with a round duct
FAN_Y, FAN_Z, HOLE, N = -6.61, .04, .72, 16
# outline from the front, anticlockwise seen from starboard with the nose to the right: y, z, share of the full thickness
RIM = [(-5.50, .04, .6), (-5.30, .33, .35), (-5.66, .635, .40), (-6.02, .93, .55), (-6.55, .905, .70), (-7.00, .88, .70), (-7.37, .86, .45), (-7.62, .46, .45),
       (-7.86, .07, .50), (-8.04, -.22, .45), (-8.03, -.345, .45), (-7.50, -.655, .75), (-7.00, -.80, .90), (-6.55, -.86, .95), (-5.96, -.80, .95), (-5.40, -.70, .85)]
def port(z): return -.265 - .175 * z
def starboard(z): return .30 - .235 * z


def housing():
    m = M(); loops = [[], [], [], []]
    for k, (y, z, w) in enumerate(RIM):
        a = 2 * math.pi * k / N; hy, hz = FAN_Y + HOLE * math.cos(a), FAN_Z + HOLE * math.sin(a); mid, half = (starboard(z) + port(z)) / 2, (starboard(z) - port(z)) / 2 * w
        for q, p in zip(loops, ((mid + half, y, z), (starboard(hz), hy, hz), (port(hz), hy, hz), (mid - half, y, z))): q.append(p)
    m.V = [np.array(p, float) for q in loops for p in q]
    for a, tag in ((0, 'paint:5'), (1, 'hole'), (2, 'paint:5'), (3, 'rim')):
        for k in range(N):
            j = (k + 1) % N; b = (a + 1) % 4; m.F.append(((a * N + k, a * N + j, b * N + j, b * N + k), tag))
    m.outward()
    for k, (f, t) in enumerate(m.F):
        if t == 'rim': m.F[k] = (f, 'paint:6' if newell([m.V[i] for i in f])[2] > .3 else 'paint:2')
    return m


def lip(face, out):
    """Flat ring round the duct, standing a little proud."""
    m = M()
    for r, o in ((HOLE + .004, -.02), (HOLE + .004, out), (HOLE + .085, out), (HOLE + .10, -.02)):
        for k in range(N):
            a = 2 * math.pi * k / N; y, z = FAN_Y + r * math.cos(a), FAN_Z + r * math.sin(a); m.V.append(np.array((face(z) + o * (1 if face is starboard else -1), y, z)))
    for a in range(4):
        b = (a + 1) % 4
        for k in range(N): j = (k + 1) % N; m.F.append(((a * N + k, a * N + j, b * N + j, b * N + k), ''))
    return m


add('fan_housing', housing(), 'paint:5')
add('fan_lip_r', lip(starboard, .025), 'paint:2'); add('fan_lip_l', lip(port, .025), 'paint:2')
axis = np.array((math.cos(math.radians(CANT)), 0, math.sin(math.radians(CANT)))); FC = np.array(PIVOT['fan'], float)
def spin(m): return m.rot('y', -CANT).move(FC)
add('fan_hub', spin(tube((-.10, 0, 0), (.17, 0, 0), [(0, .23), (.75, .24), (1, .18)], 12)), 'dark:6', 'fan')
for i in range(8): add(f'fan_blade_{i + 1}', spin(loft([[(-.035, -.08, r), (.0, -.08, r), (.045, .08, r), (.01, .08, r)] for r in (.20, .675)]).rot('x', 45 * i)), 'dark:4', 'fan')
stator = tube((-.40, 0, 0), (-.13, 0, 0), [(0, .18), (.2, .22), (1, .22)], 12)
for i in range(5): stator.add(box(-.36, -.24, -.045, .045, .19, .80).rot('x', 72 * i + 20))
add('fan_mount', spin(stator), 'dark:5')

# ---------------------------------------------------------------- fin and tailplane
def section(z, le, te, x, t, dz=0):
    """dz: how much lower the trailing edge is."""
    c = le - te; w = lambda f: z - dz * f
    return [(x, le, z), (x + t * .8, le - .12 * c, w(.12)), (x + t, le - .4 * c, w(.4)), (x + .012, te, w(1)), (x - .012, te, w(1)), (x - t, le - .4 * c, w(.4)), (x - t * .8, le - .12 * c, w(.12))]


fin = loft([section(.72, -5.84, -7.30, -.235, .11), section(1.90, -7.20, -8.24, .09, .075, .16)])
fin.F = [(f, ('paint:6', 'paint:5', 'paint:5', 'paint:3', 'paint:5', 'paint:5', 'paint:6')[fin.S[k][0]] if k in fin.S else 'paint:8') for k, (f, _) in enumerate(fin.F)]
add('fin', fin, 'paint:5')
plane = loft([[(x, -7.25, z), (x, -7.36, z + .055), (x, -7.60, z + .045), (x, -8.02, z - .15), (x, -8.02, z - .165), (x, -7.60, z - .085), (x, -7.34, z - .05)] for x, z in ((-1.31, 1.765), (1.40, 1.745))])
plane.F = [(f, 'paint:8' if k in plane.S and plane.S[k][0] < 3 else 'paint:2') for k, (f, _) in enumerate(plane.F)]
add('tailplane', plane, 'paint:8')


def endplate(top, bottom):
    q = [(*top, -7.79, -8.42), (*bottom, -6.59, -7.24)]; d = np.array((top[0] - bottom[0], top[1] - bottom[1])); d /= np.linalg.norm(d); nx, nz = d[1], -d[0]; r = []
    for x, z, le, te in q[::-1]:
        c = le - te; r.append([(x + nx * t, le - f * c, z + nz * t) for f, t in ((0, 0), (.15, .028), (.45, .032), (1, .004), (1, -.004), (.45, -.032), (.15, -.028))])
    m = loft(r); m.F = [(f, 'paint:7' if newell([m.V[i] for i in f])[2] > .05 else 'paint:3') for f, _ in m.F]; return m


add('endplate_r', endplate((1.29, 2.07), (1.75, 1.13)), 'paint:7'); add('endplate_l', endplate((-1.20, 2.09), (-1.53, 1.14)), 'paint:7')

# ---------------------------------------------------------------- nose sensors
def stack(cx, cy, prof, n=16, phase=.5):
    """Turned solid on a vertical axis with one flat facing the nose."""
    return loft([[(cx + r * math.cos(2 * math.pi * (k + phase) / n + math.pi / 2), cy + r * math.sin(2 * math.pi * (k + phase) / n + math.pi / 2), z) for k in range(n)] for z, r in prof])


ball = stack(0, 4.48, [(-.205, .26), (-.16, .34), (.10, .50), (.375, .31)], 12)
ball.F = [(f, 'paint:2' if ball.S.get(k) and newell([ball.V[i] for i in f])[2] < 0 else 'paint:6') for k, (f, _) in enumerate(ball.F)]
for z in (-.03, .24):
    k = min(range(len(ball.F)), key=lambda q: np.linalg.norm(sum(ball.V[i] for i in ball.F[q][0]) / len(ball.F[q][0]) - np.array((0, 4.93, z)))); recess(ball, k, .022, .012, wall='wall')
add('sensor_ball', ball, 'paint:6', 'sensor')
add('sight_neck', stack(0, 4.46, [(.36, .30), (.50, .225), (.56, .19)], 12), 'dark:3', 'sight')
head = loft([[(-c, y, z0), (c, y, z0), (w, y, zm), (c, y, z1), (-c, y, z1), (-w, y, zm)] for y, c, w, z0, zm, z1 in ((4.20, .10, .13, .47, .50, .53), (4.50, .17, .28, .47, .58, .67), (4.74, .16, .27, .46, .58, .70))])
head.F = [(f, 'dark:5' if newell([head.V[i] for i in f])[2] > .3 else 'dark:4') for f, _ in head.F]
recess(head, facing(head, (0, 1, 0)), .025, .012, wall='wall')
add('sight_head', head, 'dark:5', 'sight')

# ---------------------------------------------------------------- 20 mm gun
add('gun_fairing', loft([[(-a, y, -.27), (a, y, -.27), (b, y, z), (-b, y, z)] for y, a, b, z in ((1.70, .06, .05, -.405), (2.02, .14, .08, -.585), (3.30, .26, .155, -.62), (3.585, .24, .155, -.60))]), 'paint:3')
add('gun_cone', tube((0, 3.864, -.57), (0, 3.864, -.275), [(0, .165), (1, .262)], 14), 'paint:2', 'gun_turret')
barrels = M()
for a in (90, 210, 330):
    dx, dz = .038 * math.cos(math.radians(a)), -.038 * math.sin(math.radians(a)); barrels.add(rod((dx, 3.95, -.44 + dz), (dx, 5.27, -.355 + dz), .020, 6))
add('gun_barrels', barrels, 'dark:4', 'gun')
add('gun_clamps', tube((0, 4.10, -.430), (0, 4.34, -.415), [(0, .080), (.12, .080), (.14, .066), (1, .066)], 8).add(tube((0, 5.10, -.366), (0, 5.23, -.357), [(0, .062), (1, .062)], 8)), 'dark:2', 'gun')

# ---------------------------------------------------------------- weapon bay doors with three launch rails each
def door():
    """Skin of the bay opening, 1 cm smaller all round, 3 cm thick, in the closed position."""
    a5, a6 = HULL[5], HULL[6]; r = []
    for h, d in ((a5, .015), (a6, -.015)):
        A, B, D = (np.array(h[k], float) for k in (1, 2, 3)); up = (D - B) / np.linalg.norm(D - B); out = np.array((up[2], 0, -up[0])); lo = (A - B) / np.linalg.norm(A - B)
        A = A - lo * .012; D = D - up * .016; inb = B - out * .03 + lo * .012; yy = np.array((0, d, 0))
        r.append([p + yy for p in (A, B, D, D - out * .03, inb, A + np.array((0, 0, .03)))])
    m = loft(r); tag = ('paint:2', 'paint:4', 'paint:1', 'inside', 'inside', 'paint:1'); m.F = [(f, tag[m.S[k][0]] if k in m.S else 'paint:1') for k, (f, _) in enumerate(m.F)]; return m


pair('bay_door', door(), 'paint:4', 'door')
BAY_MOUNT = [(.47, .205), (.53, -.025), (.45, -.245)]                     # x, z of the missile axis half way along the bay, door closed
H = np.array(PIVOT['door_r']); frame, rails = M(), M()
for x, z in BAY_MOUNT:
    rails.add(box(x + .095, x + .15, -.665, .60, z - .025, z + .025).add(box(x + .085, x + .10, -.665, .60, z - .025, z - .012)).add(box(x + .085, x + .10, -.665, .60, z + .012, z + .025)))
for y0, y1 in ((-.29, -.21), (.13, .21)): frame.add(prism([(.61, .235), (.61, .175), (.67, .01), (.67, -.06), (.59, -.21), (.59, -.275), (.655, -.29), (.90, .13), (.86, .235)], 'y', y0, y1))
frame.add(prism([(.70, .19), (.735, -.03), (.765, -.045), (.865, .13), (.85, .19)], 'y', -.22, .14))
pair('door_rails', rails.rot('x', DOOR_PITCH, H), 'dark:2', 'door'); pair('door_frame', frame.rot('x', DOOR_PITCH, H), 'dark:5', 'door')
hinge = M()
for y in (-.88, .80): hinge.add(prism([(.925, .10), (.948, .10), (.978, .158), (.978, .182), (.955, .182), (.955, .165)], 'y', y - .02, y + .02))
pair('door_hinges', hinge.rot('x', DOOR_PITCH, H), 'dark:4', 'door')

# ---------------------------------------------------------------- EFAMS stub wing, with the MH-60M's four-rail launcher under the reference's attachment point
STATION = 2.07; RACK = (.80, 1.54); SHIFT = (STATION, -.75, -1.235)        # the launcher is drawn in the MH-60M's station coordinates
foil = [(.57, .44), (.53, .52), (.40, .54), (-.05, .50), (-.39, .365), (-.39, .345), (-.05, .33), (.45, .36), (.54, .385)]
wing = loft([[(x, y, z) for y, z in foil] for x in (.80, 2.17)]); wing.F = [(f, 'paint:8' if k in wing.S and wing.S[k][0] < 4 else 'paint:4' if k not in wing.S else 'paint:2') for k, (f, _) in enumerate(wing.F)]
pair('wing', wing, 'paint:8', 'efams', 'efams')
RAILS = [(.186, 1.205), (-.186, 1.205), (.156, .850), (-.156, .850)]
def hang(m): return m.rot('x', 2, (0, *RACK)).move(SHIFT)


def launcher():
    yoke, web, rails, lugs = M(), M(), M(), M(); plate = [(-.05, 1.52), (-.245, 1.395), (-.245, 1.325), (.245, 1.325), (.245, 1.395), (.05, 1.52)]
    for y0, y1 in ((.32, .42), (1.01, 1.11)):
        yoke.add(prism(plate, 'y', y0, y1)); web.add(prism([(-.055, 1.33), (-.04, 1.10), (-.055, 1.02), (.055, 1.02), (.04, 1.10), (.055, 1.33)], 'y', y0, y1))
        web.add(prism([(-.06, 1.035), (-.205, 1.02), (-.205, .965), (.205, .965), (.205, 1.02), (.06, 1.035)], 'y', y0, y1))
    body = loft([[(-w, y, a), (w, y, a), (w, y, b), (-w, y, b)] for y, a, b, w in ((.34, 1.385, 1.50, .065), (1.16, 1.385, 1.50, .065), (1.36, 1.42, 1.465, .035))])
    for x, z in RAILS:
        z += .113; rails.add(prism([(.07, z - .03), (.07, z + .03), (1.60, z + .03), (1.60, z + .012), (1.55, z - .03)], 'x', x - .045, x + .045)).add(box(x - .055, x + .055, .72, 1.12, z - .01, z + .035))
    for y in (.55, .94): lugs.add(box(-.022, .022, y - .02, y + .02, 1.49, 1.60))
    return [('yoke', yoke, 'paint:1'), ('web', web, 'paint:0'), ('electronics', body, 'paint:2'), ('rails', rails, 'dark:2'), ('lugs', lugs, 'dark:2')]


for n, m, t in launcher(): pair('launcher_' + n, hang(m), t, 'efams', 'efams')
# where a Hellfire hangs: name, node, middle of the missile in metres, degrees nose up. Starboard; port is mirrored
MOUNTS = [(f'bay_{i + 1}', 'door', M([(x, -.0325, z)]).rot('x', DOOR_PITCH, H).V[0], DOOR_PITCH) for i, (x, z) in enumerate(BAY_MOUNT)] + \
         [(f'wing_{i + 1}', 'efams', hang(M([(x, .755, z)])).V[0], 2) for i, (x, z) in enumerate(RAILS)]
