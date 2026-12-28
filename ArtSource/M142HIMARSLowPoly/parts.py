"""M142 HIMARS, authored by hand from dimensions read off the reference renders. No reference vertex is copied.
Metres, +X right, +Y front, +Z up, origin on the ground in the middle of the truck. Launcher stowed: level, facing forward.
add(name, mesh, tone, node): node = moving group, tone = 'ramp:index' in style.py."""
import math
import numpy as np
from geom import M, loft, prism, box, tube, rod, recess, facing

PARTS = []
TY = -2.697                                      # turntable axis
def T(y): return y + TY                          # launcher drawings are measured from that axis


HINGE = (0, T(-.805), 1.409)                     # elevation axis
AXLES = {'1': 2.36, '2': -1.50, '3': -2.87}
WHEEL_X, WHEEL_R = 1.005, .595
STRUT_FOOT, STRUT_HEAD = (.54, T(1.56), 1.48), (.54, T(.36), 1.62)      # elevating jack: on the turning base / on the launcher
# node: (pivot in metres, parent)
NODES = {'chassis': ((0, 0, 0), None),
         'launcher_yaw': ((0, TY, 1.33), None), 'launcher_pitch': (HINGE, 'launcher_yaw'),
         'pod': ((0, T(.81), 2.04), 'launcher_pitch'), 'hoist': ((0, T(1.45), 2.33), 'launcher_pitch'),
         'door_l': ((-1.03, 3.50, 1.9), 'chassis'), 'door_r': ((1.03, 3.50, 1.9), 'chassis'), 'hatch': ((0, 2.165, 2.85), 'chassis')}
for s, k in ((1, 'r'), (-1, 'l')):
    for a, y in AXLES.items(): NODES[f'wheel_{a}_{k}'] = ((s * WHEEL_X, y, WHEEL_R), 'chassis')
    NODES[f'jack_{k}'] = ((s * STRUT_FOOT[0], *STRUT_FOOT[1:]), 'launcher_yaw')
    NODES[f'jack_rod_{k}'] = ((s * STRUT_FOOT[0], *STRUT_FOOT[1:]), f'jack_{k}')
SIDED = {n[:-2] for n in NODES if n[-2:] in ('_l', '_r')}


def add(name, m, tone, node='chassis'):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node))


def pair(name, m, tone, node='chassis'):
    """m is the right-hand (+X) part."""
    add(name + '_r', m, tone, node + '_r' if node in SIDED else node)
    add(name + '_l', m.mirror(), tone, node + '_l' if node in SIDED else node)


def join(*ms):
    o = M()
    for m in ms: o.add(m)
    return o


# ---------------------------------------------------------------- cab
# z, rear y, front y, half width, door rear edge, door front edge
CAB = [(1.29, 3.00, 3.585, .858, 3.08, 3.50), (1.354, 2.965, 3.65, .872, 3.03, 3.50), (1.47, 2.90, 3.772, .898, 2.94, 3.50), (1.48, 2.41, 3.771, .90, 2.932, 3.50),
       (1.90, 2.224, 3.727, 1.008, 2.606, 3.50), (1.96, 2.14, 3.72, 1.025, 2.56, 3.50), (2.05, 1.90, 3.705, 1.043, 2.56, 3.50),
       (2.13, 1.90, 3.675, 1.043, 2.56, 3.50), (2.31, 1.90, 3.565, .984, 2.56, 3.50), (2.67, 1.90, 3.344, .866, 2.57, 3.19), (2.80, 1.90, 3.264, .824, 2.60, 3.12)]
D0, D1, WAIST, SILL = 1, 9, 7, 3                # rings of the door opening, start of the upper half, top of the chin


def cab():
    m = M(closed=False)
    for z, r, f, w, a, b in CAB: m.V += [np.array(p, float) for p in ((w, r, z), (w, a, z), (w, b, z), (w, f, z), (-w, f, z), (-w, b, z), (-w, a, z), (-w, r, z))]
    n = 8; I = lambda i, j: i * n + j % n; side = ('r', 'r', 'r', 'front', 'l', 'l', 'l', 'rear')
    for i in range(len(CAB) - 1):
        for j in range(n):
            if D0 <= i < D1 and j in (1, 5): continue
            m.S[len(m.F)] = (side[j], 'up' if i >= WAIST else 'chin' if i < SILL and side[j] == 'front' else 'low')
            m.F.append(((I(i, j), I(i, j + 1), I(i + 1, j + 1), I(i + 1, j)), 'cab'))
    m.F.append((tuple(range(n))[::-1], 'cab')); m.F.append((tuple((len(CAB) - 1) * n + j for j in range(n)), 'cab'))
    # behind each door a dark, closed pocket with the seat in it
    for j, sx in ((1, 1), (5, -1)):
        a, b = (j, j + 1) if sx > 0 else (j + 1, j)                      # rear edge, front edge
        o = [(I(i, a), I(i, b)) for i in range(D0, D1 + 1)]; q = []
        for r, f in o:
            k = len(m.V); m.V += [np.array((sx * .36, m.V[r][1], m.V[r][2])), np.array((sx * .36, m.V[f][1], m.V[f][2]))]; q.append((k, k + 1))
        def face(*v): m.F.append((v if sx > 0 else v[::-1], 'cabin'))
        for u in range(len(o) - 1):
            face(q[u][0], q[u][1], q[u + 1][1], q[u + 1][0])
            face(o[u][0], q[u][0], q[u + 1][0], o[u + 1][0]); face(q[u][1], o[u][1], o[u + 1][1], q[u + 1][1])
        face(o[0][0], o[0][1], q[0][1], q[0][0]); face(q[-1][0], q[-1][1], o[-1][1], o[-1][0])
    return m


add('cab', cab(), 'paint:3')
pair('seat', join(box(.40, .76, 2.95, 3.32, 1.62, 1.74), box(.40, .76, 2.80, 2.93, 1.66, 2.42)), 'dark:5')


def door():
    """Shell 2 cm proud of the cab side, bent at the waist like it."""
    e, t, g = .022, .035, .012; o = []; m = M()
    for i in range(D0, D1 + 1): z, _, _, w, a, b = CAB[i]; o.append((w, a + g, b - g, z + (g if i == D0 else -g if i == D1 else 0)))
    for d in (e, e - t): m.V += [np.array((w + d, y, z), float) for w, a, b, z in o for y in (a, b)]
    n = len(o); k = 2 * n
    for i in range(n - 1):
        a = 2 * i; grp = 'up' if D0 + i >= WAIST else 'low'
        m.S[len(m.F)] = ('out', grp); m.F.append(((a, a + 1, a + 3, a + 2), 'cab')); m.F.append(((k + a, k + a + 2, k + a + 3, k + a + 1), 'cabin'))
        m.F.append(((a, a + 2, k + a + 2, k + a), 'edge')); m.F.append(((a + 1, k + a + 1, k + a + 3, a + 3), 'edge'))
    m.F.append(((0, k, k + 1, 1), 'edge')); a = 2 * n - 2; m.F.append(((a, a + 1, k + a + 1, k + a), 'edge'))
    return m


pair('cab_door', door(), 'paint:2', 'door')


def pane(c, e1, e2, w, h, t, margin, depth=.02, floor='glass'):
    """Framed window: a slab w x h on the plane through c spanned by e1, e2, standing t proud, glass sunk into it."""
    c, e1, e2 = (np.array(v, float) for v in (c, e1, e2)); e1 /= np.linalg.norm(e1); e2 /= np.linalg.norm(e2); n = np.cross(e1, e2)
    q = [c + e1 * w / 2 * a + e2 * h / 2 * b for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    m = loft([[p - n * .02 for p in q], [p + n * t for p in q]], 'frame')
    return recess(m, facing(m, n), margin, depth, rim='frame', wall='wall', floor=floor)


SL = (3.264 - 3.675) / (2.80 - 2.13); SW = (.824 - 1.043) / (2.80 - 2.13)        # lean of the windscreen and of the upper side
for k, x in (('r', .41), ('l', -.41)): add('windscreen_' + k, pane((x, 3.675 + SL * .33, 2.46), (-1, 0, 0), (0, SL, 1), .70, .46, .03, .085), 'paint:4')
pair('side_window', pane((1.043 + SW * .38 + .02, 2.995, 2.51), (0, 1, 0), (SW, 0, 1), .41, .275, .02, .06), 'paint:4', 'door')
pair('door_handle', box(1.0, 1.045, 2.88, 2.95, 1.66, 1.86), 'dark:5', 'door')
pair('grab_rail', join(rod((1.055, 2.45, 2.32), (1.10, 2.45, 2.0), .014, 4), rod((1.10, 2.45, 2.0), (.97, 2.58, 1.62), .014, 4)), 'dark:7')
oc = [(-.56, 2.29), (-.49, 2.22), (.49, 2.22), (.56, 2.29), (.56, 3.0), (.49, 3.07), (-.49, 3.07), (-.56, 3.0)]
add('roof_hatch', prism(oc, 'z', 2.79, 2.835), 'paint:5', 'hatch')
arm = prism([(2.10, 2.835), (2.44, 2.835), (2.44, 2.85), (2.22, 2.91), (2.12, 2.91), (2.08, 2.87)], 'x', .19, .27)
add('hatch_arms', join(arm, arm.mirror().outward()), 'paint:2', 'hatch')
add('hatch_hinge', rod((-.31, 2.165, 2.85), (.31, 2.165, 2.85), .045, 8), 'dark:6')
add('hatch_knob', tube((.0, 2.95, 2.83), (.0, 2.95, 2.86), [(0, .03), (1, .03)], 6), 'dark:5', 'hatch')
add('marker_bar', box(-.72, .72, 3.27, 3.335, 2.72, 2.815), 'paint:2')
mk = M()
for x in (-.60, -.23, 0, .23, .60): mk.add(box(x - .05, x + .05, 3.33, 3.343, 2.755, 2.79))
add('marker_lights', mk, 'lamp:1')
gr = loft([[(-.36, 3.762, 1.475), (.36, 3.762, 1.475), (.36, 3.73, 1.745), (-.36, 3.73, 1.745)], [(-.36, 3.792, 1.475), (.36, 3.792, 1.475), (.36, 3.762, 1.745), (-.36, 3.762, 1.745)]])
recess(gr, facing(gr, (0, 1, 0)), .035, .015, wall='wall', floor='mesh'); add('grille', gr, 'paint:4')
gr = loft([[(-.36, 3.585, 1.30), (.36, 3.585, 1.30), (.36, 3.765, 1.472), (-.36, 3.765, 1.472)], [(-.36, 3.613, 1.28), (.36, 3.613, 1.28), (.36, 3.792, 1.455), (-.36, 3.792, 1.455)]])
recess(gr, facing(gr, (0, 1, -1)), .035, .015, wall='wall', floor='mesh'); add('grille_low', gr, 'paint:2')
add('filter_port', tube((-.555, 3.74, 1.62), (-.555, 3.785, 1.625), [(0, .108), (.7, .108), (1, .085)], 10), 'paint:4')
pair('wiper', join(rod((.42, 3.33, 2.76), (.56, 3.435, 2.585), .010, 4)), 'dark:3')
pair('antenna_base', box(.80, 1.0, 1.915, 2.02, 2.52, 2.60), 'paint:4')
pair('antenna', join(tube((.945, 1.97, 2.60), (.945, 1.97, 2.82), [(0, .035), (.5, .03), (1, .012)], 6), rod((.945, 1.97, 2.82), (.945, 1.97, 4.62), .009, 4)), 'dark:3')
pair('mirror_arm', join(rod((.90, 3.17, 2.66), (1.08, 3.17, 2.67), .013, 4), rod((1.08, 3.17, 2.67), (1.21, 3.17, 2.58), .013, 4), rod((1.21, 3.17, 2.58), (1.21, 3.17, 2.18), .013, 4),
                        rod((1.21, 3.17, 2.18), (1.10, 3.19, 1.98), .013, 4), rod((1.10, 3.19, 1.98), (1.02, 3.21, 1.98), .013, 4)), 'paint:2')
pair('mirror', loft([[(x, y, z) for x, y in ((1.155, 3.12), (1.28, 3.10), (1.275, 3.15), (1.16, 3.16))] for z in (2.20, 2.54)]), 'dark:4')
pair('cab_jack', rod((.60, 2.02, 1.50), (.66, 2.33, 1.80), .035, 6), 'dark:6')

# ---------------------------------------------------------------- fenders, steps, bumper
pair('fender', prism([(1.91, 1.45), (2.88, 1.45), (3.21, .87), (3.25, .87), (2.905, 1.485), (1.91, 1.485)], 'x', .78, 1.15), 'paint:3')
pair('step_upper', box(.80, 1.15, 3.03, 3.58, 1.15, 1.19), 'paint:4')
pair('step_lower', box(.80, 1.15, 3.20, 3.58, .86, .90), 'paint:4')
pair('step_panel', box(.78, .81, 3.03, 3.57, .88, 1.31), 'paint:1')
pair('step_foot', join(box(1.06, 1.14, 3.24, 3.58, .56, .62), rod((1.12, 3.28, .60), (1.12, 3.26, .87), .022, 4), rod((1.12, 3.54, .60), (1.12, 3.55, .87), .022, 4)), 'dark:6')


def bumper():
    up = [(.14, 1.03), (.24, 1.188), (.95, 1.188), (1.06, 1.148)]; lo = [(1.10, .95), (1.06, .85), (.52, .84), (.14, .89)]; hi = [(1.03, 1.05), (.98, .99), (.52, .985), (.14, .985)]
    r = lambda y, low, u: [(x, y, z) for x, z in u + low] + [(-x, y, z) for x, z in (low[::-1] + u[::-1])]
    return loft([r(3.67, lo, up), r(3.80, lo[:1] + [(1.05, .87), (.52, .87), (.14, .91)], up), r(3.91, hi, [(.14, 1.03), (.24, 1.188), (.95, 1.188), (1.02, 1.148)])], 'bumper')


add('bumper', bumper(), 'paint:4')
pair('headlight', tube((.715, 3.80, 1.075), (.715, 3.925, 1.075), [(0, .085), (1, .085)], 10, 'lens_rim'), 'dark:4')
pair('headlight_lens', tube((.715, 3.92, 1.075), (.715, 3.935, 1.075), [(0, .066), (1, .06)], 10), 'lamp:2')
pair('turn_light', tube((.90, 3.80, 1.075), (.90, 3.922, 1.075), [(0, .06), (1, .06)], 8), 'lamp:1')
def shackle(x, y, s): return join(box(x - .035, x + .035, *sorted((y - s * .06, y + s * .035)), 1.05, 1.13), box(x - .075, x - .045, *sorted((y, y + s * .035)), .90, 1.10), box(x + .045, x + .075, *sorted((y, y + s * .035)), .90, 1.10), box(x - .075, x + .075, *sorted((y, y + s * .035)), .86, .90))


pair('front_shackle', shackle(.36, 3.895, 1), 'dark:6')
sk = loft([[(-.62, 3.10, .53), (.62, 3.10, .53), (.62, 3.10, .56), (-.62, 3.10, .56)], [(-.72, 3.70, .78), (.72, 3.70, .78), (.72, 3.70, .81), (-.72, 3.70, .81)], [(-.55, 3.80, .85), (.55, 3.80, .85), (.55, 3.80, .88), (-.55, 3.80, .88)]])
add('skid_plate', sk, 'paint:2')

# ---------------------------------------------------------------- frame and running gear
pair('frame_rail', prism([(-3.86, 1.09), (-3.55, .95), (3.66, .95), (3.66, 1.21), (2.30, 1.21), (2.12, 1.31), (-3.46, 1.31), (-3.60, 1.20), (-3.86, 1.20)], 'x', .405, .515), 'paint:2')
cm = M()
for y in (3.10, 2.0, .56, -1.88, -3.30): cm.add(box(-.42, .42, y - .05, y + .05, .98, 1.20 if y > 2.1 else 1.295))
add('cross_members', cm, 'paint:0')
add('turntable_deck', box(-.42, .42, -3.45, -1.74, 1.24, 1.30), 'paint:3')
add('rear_deck', prism([(-3.84, 1.13), (-3.60, 1.13), (-3.45, 1.24), (-3.45, 1.30), (-3.60, 1.19), (-3.84, 1.19)], 'x', -.42, .42), 'paint:4')
add('rear_plate', prism([(-.55, 1.12), (-.16, .70), (-.66, .70), (-.66, .62), (.66, .62), (.66, .70), (.16, .70), (.55, 1.12)], 'y', -3.60, -3.52), 'paint:2')
pair('tail_panel', prism([(.515, .95), (1.03, .95), (1.03, 1.20), (.515, 1.20)], 'y', -3.67, -3.55), 'paint:4')
pair('tail_light', join(tube((.96, -3.66, 1.03), (.96, -3.682, 1.03), [(0, .045), (1, .045)], 8), tube((.80, -3.66, 1.11), (.80, -3.682, 1.11), [(0, .05), (1, .05)], 8)), 'lamp:0')
pair('rear_shackle', shackle(.47, -3.845, -1), 'dark:6')
add('pintle', join(box(-.05, .05, -3.72, -3.58, .82, .96), tube((-.03, -3.78, .87), (.03, -3.78, .87), [(0, .075), (1, .075)], 8)), 'dark:5')


def wheel(c):
    x, y, z = c; w = .40; m = tube((x - w / 2, y, z), (x + w / 2, y, z), [(0, WHEEL_R * .80), (.06, WHEEL_R * .90), (.17, WHEEL_R), (.83, WHEEL_R), (.94, WHEEL_R * .90), (1, WHEEL_R * .80)], 16, 'tire')
    k = facing(m, (1, 0, 0)); recess(m, k, .155, .05, rim='tire', wall='wall', floor='rim'); recess(m, facing(m, (-1, 0, 0)), .155, .05, rim='tire', wall='wall', floor='well')
    m.add(tube((x + w / 2 - .06, y, z), (x + w / 2 - .02, y, z), [(0, .215), (1, .205)], 10, 'ring')); return m.add(tube((x + w / 2 - .03, y, z), (x + w / 2 + .03, y, z), [(0, .10), (.6, .10), (1, .06)], 8, 'hub'))


for a, y in AXLES.items():
    pair('tyre_' + a, wheel((WHEEL_X, y, WHEEL_R)), 'dark:3', 'wheel_' + a)
    add('axle_' + a, join(rod((-.86, y, WHEEL_R), (.86, y, WHEEL_R), .085, 8), tube((.12 - .24, y, WHEEL_R), (.12 + .24, y, WHEEL_R), [(0, .10), (.3, .21), (.7, .21), (1, .10)], 8)), 'dark:4')
def leaf(pts, t, x0, x1): return prism([(y, z) for y, z in pts] + [(y, z - t) for y, z in pts[::-1]], 'x', x0, x1)


pair('front_spring', leaf([(1.45, .82), (1.90, .66), (2.36, .60), (2.82, .66), (3.27, .82)], .09, .39, .49), 'dark:4')
pair('rear_spring', leaf([(-2.90, .80), (-2.55, .99), (-2.19, 1.08), (-1.83, .99), (-1.48, .80)], .12, .52, .62), 'dark:4')
pair('trunnion', tube((.515, -2.19, 1.17), (.69, -2.19, 1.17), [(0, .10), (.8, .10), (1, .07)], 8), 'dark:6')
pair('spring_seat', box(.515, .64, -2.33, -2.05, .62, .98), 'dark:4')
pair('spring_hanger', join(box(.515, .56, 1.62, 1.84, .76, 1.08), box(.515, .56, 2.93, 3.15, .76, 1.08)), 'paint:1')
add('drive_shaft', join(rod((.17, -1.50, .72), (.17, 1.55, .76), .05, 6), tube((.17, .52, .73), (.17, .95, .74), [(0, .10), (1, .10)], 8)), 'dark:4')
add('engine', join(box(-.38, .39, 1.55, 3.02, .72, 1.44), box(-.30, .30, .66, 1.55, .80, 1.12)), 'dark:3')
add('radiator', box(-.35, .38, 3.03, 3.40, .72, 1.27), 'dark:2')
add('muffler', join(tube((-.22, -.22, 1.07), (-.22, .42, 1.07), [(0, .10), (.08, .16), (.92, .16), (1, .10)], 10), rod((-.22, -.20, 1.07), (-.22, -.42, 1.02), .05, 6), rod((-.22, -.42, 1.02), (.30, -.42, .90), .05, 6)), 'dark:5')

# ---------------------------------------------------------------- lockers, tanks, power pack
add('locker_r', prism([(.515, .71), (1.25, .71), (1.25, .975), (.84, 1.0), (.66, 1.17), (.515, 1.17)], 'y', -.73, .36), 'paint:4')
add('locker_r_lip', box(.86, 1.262, -.74, .37, .955, .985), 'paint:2')
add('locker_l', box(-.99, -.515, -.67, .37, .71, 1.145), 'paint:3')
add('locker_l_lid', box(-1.0, -.515, -.68, .38, 1.145, 1.19), 'paint:5')
fc = lambda y, k: [(.825 + (x - .825) * k, y, 1.075 + (z - 1.075) * k) for x, z in ((.52, .92), (.58, .86), (1.07, .86), (1.13, .92), (1.13, 1.23), (1.07, 1.29), (.58, 1.29), (.52, 1.23))]
add('fuel_tank', loft([fc(.42, .90), fc(.45, 1), fc(1.47, 1), fc(1.50, .90)]), 'paint:4')
st = M()
for y in (.66, 1.25): st.add(prism([(.515, .845), (1.085, .845), (1.145, .91), (1.145, 1.24), (1.085, 1.305), (.515, 1.305)], 'y', y - .03, y + .03))
add('tank_straps', st, 'paint:1')
add('fuel_cap', tube((.98, .53, 1.28), (.98, .53, 1.33), [(0, .05), (1, .05)], 8), 'dark:5')
add('battery_box', box(-1.11, -.515, .50, 1.26, .90, 1.21), 'dark:7')
add('battery_lid', join(*(box(-1.12, -.515, y, y + .22, 1.21, 1.235) for y in (.51, .77, 1.03))), 'dark:8')
add('air_tank_rack', join(box(-1.13, -.515, .47, .50, .55, 1.12), box(-1.13, -.515, 1.27, 1.30, .55, 1.12), box(-1.13, -.515, .50, 1.27, .55, .60), box(-1.13, -.515, .50, 1.27, .87, .90), box(-1.13, -1.10, .50, 1.27, .60, .66)), 'paint:3')
add('air_tanks', join(*(tube((-1.12, y, .755), (-.53, y, .755), [(0, .07), (.08, .112), (1, .112)], 8) for y in (.63, .885, 1.14))), 'paint:4')
add('power_legs', join(*(box(s * .56 - .05, s * .56 + .05, y - .07, y + .07, 1.20, 1.46) for s in (1, -1) for y in (.66, 1.18))), 'paint:1')
add('power_box', box(-.94, 1.0, .55, 1.27, 1.44, 2.09), 'paint:3')
tp = box(-.38, .44, .57, 1.25, 2.08, 2.125); recess(tp, facing(tp, (0, 0, 1)), .07, .025, wall='wall', floor='mesh'); add('power_vent', tp, 'paint:5')
bk = box(-.38, .44, .515, .56, 1.46, 2.075); recess(bk, facing(bk, (0, -1, 0)), .07, .02, wall='wall', floor='mesh'); add('power_vent_rear', bk, 'paint:4')
add('power_door_r', box(.99, 1.018, .60, 1.23, 1.49, 2.05, 'plate'), 'paint:5'); add('power_door_l', box(-.958, -.93, .60, 1.23, 1.49, 2.05, 'plate'), 'paint:5')
add('filter_beams', join(*(box(-.92, .98, y - .045, y + .045, 1.42, 1.51) for y in (1.335, 1.765))), 'paint:1')
add('filter_legs', join(*(box(s * .56 - .05, s * .56 + .05, 1.48, 1.62, 1.20, 1.51) for s in (1, -1))), 'paint:1')
add('filter_box', box(-.18, 1.02, 1.32, 1.81, 1.51, 2.35), 'paint:3')
add('filter_cap', box(-.09, .87, 1.38, 1.76, 2.35, 2.46, ch=.03), 'paint:4')
add('filter_door', box(1.01, 1.036, 1.36, 1.77, 1.56, 2.31, 'plate'), 'paint:5')
add('air_cleaner', tube((-.95, 1.525, 1.74), (-.18, 1.525, 1.74), [(0, .15), (.05, .195), (.80, .195), (.82, .10), (1, .10)], 12), 'paint:4')
sx = -.72
add('intake_stack', join(tube((sx, 1.525, 1.86), (sx, 1.525, 2.58), [(0, .14), (.30, .14), (.34, .112), (1, .112)], 10), loft([[(sx + .112, y, z) for y, z in ((1.42, 2.56), (1.63, 2.56), (1.62, 2.76), (1.57, 2.82), (1.48, 2.82), (1.43, 2.76))],
    [(sx - .10, y, z) for y, z in ((1.42, 2.56), (1.63, 2.56), (1.64, 2.78), (1.59, 2.835), (1.46, 2.835), (1.41, 2.78))], [(sx - .23, y, z) for y, z in ((1.39, 2.63), (1.66, 2.63), (1.66, 2.79), (1.62, 2.835), (1.43, 2.835), (1.39, 2.79))]])), 'dark:6')
add('reservoir', tube((-.84, 1.835, 1.675), (-.32, 1.835, 1.675), [(0, .06), (.06, .085), (.94, .085), (1, .06)], 8), 'paint:4')
cl = box(-.62, .51, 1.96, 2.40, 1.48, 1.81); recess(cl, facing(cl, (0, -1, 0)), .05, .02, wall='wall', floor='mesh'); add('cooler', cl, 'dark:4')

# ---------------------------------------------------------------- turning base
YAW, PITCH, POD, HOIST = 'launcher_yaw', 'launcher_pitch', 'pod', 'hoist'
add('turntable', tube((0, TY, 1.30), (0, TY, 1.36), [(0, .48), (1, .48)], 16), 'dark:4', YAW)
def base():
    m = loft([[(x, T(y), z) for x, y in ((-.44, -.74), (.44, -.74), (.592, -.50), (.592, 1.45), (-.592, 1.45), (-.592, -.50))] for z in (1.355, 1.49)])
    recess(m, facing(m, (0, 0, 1)), [.10, .10, .22, .10, .22, .10], .07, wall='pan', floor='pan'); return m


add('launcher_base', base(), 'paint:2', YAW)
pair('base_block', box(.46, .60, T(1.42), T(1.70), 1.36, 1.605), 'paint:3', YAW)
add('base_tube', rod((-.635, T(1.56), 1.48), (.635, T(1.56), 1.48), .078, 8), 'dark:6', YAW)
pair('base_lug', prism([(T(-.97), 1.40), (T(-.90), 1.33), (T(-.70), 1.36), (T(-.70), 1.49), (T(-.90), 1.515), (T(-.97), 1.46)], 'x', .515, .592), 'paint:3', YAW)
add('hinge_pin', rod((-.615, *HINGE[1:]), (.615, *HINGE[1:]), .04, 8), 'dark:7', YAW)
f, h = np.array(STRUT_FOOT), np.array(STRUT_HEAD); u = (h - f) / np.linalg.norm(h - f)
pair('jack_barrel', tube(f + u * .02, f + u * 1.02, [(0, .055), (.14, .055), (.15, .046), (1, .046)], 8), 'paint:3', 'jack')
pair('jack_shaft', rod(f + u * .14, h, .03, 8), 'dark:8', 'jack_rod')

# ---------------------------------------------------------------- launcher cage
def sect(y, xo, low=False):
    p = [(xo, 1.54)] + ([(xo, 2.21)] if low else [(xo, 2.44), (.86, 2.44), (.86, 2.21)]) + [(.715, 2.21), (.715, 2.12), (.60, 1.75), (.60, 1.54)]
    return [(x, T(y), z) for x, z in p]


pair('side_box', loft([sect(-1.05, 1.178), sect(2.043, 1.178), sect(2.58, .935)]), 'paint:5', PITCH)
pair('side_box_nose', loft([sect(2.58, .935, True), sect(2.835, .822, True)]), 'paint:5', PITCH)
pair('side_doors', join(*(box(1.17, 1.194, T(a), T(b), 1.735, 2.245, 'plate') for a, b in ((.09, .72), (.845, 1.47), (1.59, 1.95)))), 'paint:7', PITCH)
pair('rear_door', join(box(.75, 1.14, T(-1.072), T(-1.045), 1.80, 2.39, 'plate'), box(.64, 1.14, T(-1.072), T(-1.045), 1.575, 1.73, 'plate')), 'paint:7', PITCH)
add('gps_dome', tube((1.02, T(.09), 2.43), (1.02, T(.09), 2.495), [(0, .135), (.35, .125), (1, .11)], 12), 'paint:3', PITCH)
add('cradle', join(box(-.64, .64, T(-.955), T(-.283), 1.495, 1.565), box(-.48, .48, T(-.80), T(-.43), 1.565, 1.675)), 'paint:2', PITCH)
add('cradle_ears', join(*(prism([(T(-.90), 1.35), (T(-.72), 1.35), (T(-.68), 1.50), (T(-.93), 1.50)], 'x', x, x + .06) for x in (-.49, .43))), 'paint:2', PITCH)
pair('jack_head', box(.50, .598, T(.29), T(.43), 1.56, 1.68), 'dark:6', PITCH)
pair('hoist_housing', box(.703, .83, T(-1.04), T(1.455), 2.215, 2.40), 'paint:2', PITCH)
add('hoist_cross', box(-.68, .68, T(.07), T(.18), 2.40, 2.575), 'paint:5', PITCH)
pair('hoist_side', box(.55, .648, T(.32), T(1.46), 2.40, 2.525), 'paint:3', PITCH)
def yoke(y0, y1): return prism([(-.64, 2.40), (.64, 2.40), (.64, 2.545), (.27, 2.70), (-.27, 2.70), (-.64, 2.545)], 'y', T(y0), T(y1))


add('hoist_yokes', join(yoke(.315, .40), yoke(1.365, 1.45)), 'paint:5', PITCH)
add('winch', loft([[(x, T(y), z) for x, z in ((-w, 2.405), (w, 2.405), (w, t), (-w, t))] for y, w, t in ((.40, .15, 2.68), (.55, .21, 2.64), (1.10, .21, 2.64), (1.28, .15, 2.69), (1.365, .15, 2.69))]), 'paint:3', PITCH)
add('winch_hood', loft([[(x, T(y), z) for x, y in ((-.50 * k, 1.43), (.50 * k, 1.43), (.50 * k, 1.52 if z < 2.6 else 1.50), (.245 * k, 1.795 if z < 2.6 else 1.74), (-.245 * k, 1.795 if z < 2.6 else 1.74), (-.50 * k, 1.52 if z < 2.6 else 1.50))] for z, k in ((2.565, 1), (2.61, 1), (2.70, .55))]), 'paint:5', PITCH)

# ---------------------------------------------------------------- reloading boom: slides forward along +Y
pair('boom_beam', box(.565, .70, T(-1.08), T(3.51), 2.255, 2.40), 'paint:4', HOIST)
add('boom_arch', prism([(.763, 2.255), (.763, 2.53), (.69, 2.715), (-.69, 2.715), (-.763, 2.53), (-.763, 2.255), (-.575, 2.255), (-.575, 2.60), (.575, 2.60), (.575, 2.255)], 'y', T(3.50), T(3.662)), 'paint:5', HOIST)
pair('boom_rod', join(rod((.785, T(1.30), 2.32), (.785, T(3.54), 2.32), .042, 8), rod((.785, T(3.53), 2.32), (.785, T(3.585), 2.32), .068, 8)), 'dark:7', HOIST)

# ---------------------------------------------------------------- launch pod: six tubes in an open frame, lifts out as one piece
TUBES = [(x, z) for z in (1.873, 2.204) for x in (-.317, 0, .317)]
pf = M()
for s in (1, -1):
    for z0, z1 in ((1.69, 1.795), (2.28, 2.385)): pf.add(box(*sorted((s * .383, s * .495)), T(-1.175), T(2.795), z0, z1))
add('pod_rails', pf, 'pod:3', POD)
pc = M()
for a, b in ((-1.17, -1.01), (-.03, .135), (1.645, 1.80), (2.63, 2.79)):
    pc.add(box(-.383, .383, T(a), T(b), 2.352, 2.378)); pc.add(box(-.383, .383, T(a), T(b), 1.697, 1.722))
    for s in (1, -1): pc.add(box(*sorted((s * .474, s * .492)), T(a), T(b), 1.795, 2.28))
add('pod_straps', pc, 'pod:3', POD)
for i, (x, z) in enumerate(TUBES, 1):
    t = tube((x, T(-1.14), z), (x, T(2.765), z), [(0, .158), (1, .158)], 12, 'tube')
    for d in (1, -1): recess(t, facing(t, (0, d, 0)), .018, .02, rim='tube_rim', wall='wall', floor='cover')
    add(f'pod_tube_{i}', t, 'pod:1', POD)
