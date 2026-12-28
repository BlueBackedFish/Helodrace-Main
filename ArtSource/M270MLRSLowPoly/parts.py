"""M270 MLRS: running gear and lower hull of the low-poly Bradley (bradley.py), launcher fittings and pods of the low-poly HIMARS (himars.py), new cab, engine box, deck and
launcher box from dimensions read off the reference renders. No reference vertex is copied.
Metres, +X right, +Y front, +Z up, origin on the ground in the middle of the vehicle. Launcher stowed: level, facing forward.
add(name, mesh, tone, node, src): node = moving group, tone = 'ramp:index' in style.py, src = where the shape comes from."""
import math
import numpy as np
import bradley as B, himars as HM
from geom import M, loft, prism, box, tube, rod, recess, facing

PARTS = []
TY = -2.05                                       # turntable axis
def T(y): return y + TY
HINGE = (0, T(-1.19), 1.28)                      # elevation axis
STRUT_FOOT, STRUT_HEAD = (1.275, T(.99), 1.42), (1.275, T(-.72), 1.61)      # elevating jack: on the turning base / on the launcher
POD_X = .69                                      # pod centre from the middle of the launcher
POD_D = (0, .342, -.10)                          # HIMARS pod -> here, before the shift sideways
# running gear: road wheels in three pairs over the published 4.33 m ground contact length
IN = -.157                                       # the Bradley's tracks move inwards to the M270's 2.40 m tread
WHEELS = {'1': 2.09, '2': 1.325, '3': .31, '4': -.52, '5': -1.48, '6': -2.24}
ROLLERS = {'1': 2.17, '2': .835, '3': -1.0, '4': -1.85}
WHEEL_Z, SPROCKET, IDLER_Z, ROLLER_Z = .371, (2.92, .65), .65, .755
# node: (pivot in metres, parent)
NODES = {'chassis': ((0, 0, 0), None), 'launcher_yaw': ((0, TY, 1.15), None), 'launcher_pitch': (HINGE, 'launcher_yaw')}
SRC = ('bradley', 'himars', 'new')


def add(name, m, tone, node='chassis', src='new'):
    assert src in SRC
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node, src=src))


def pair(name, m, tone, node='chassis', src='new'):
    """m is the right-hand (+X) part."""
    s = node + '_r' in NODES
    add(name + '_r', m, tone, node + '_r' if s else node, src); add(name + '_l', m.mirror(), tone, node + '_l' if s else node, src)


def join(*ms):
    o = M()
    for m in ms: o.add(m)
    return o


# ---------------------------------------------------------------- lower hull: the Bradley's, cut level under its sponsons
CUT, NARROW, FRONT, REAR = 1.04, -.146, -.58, -1.13
tub = B.tris('hull'); y = tub[:, :, 1]; tub = tub[(abs(tub[:, :, 0]) < 1.06).all(1) & (tub[:, :, 2] < 1.40).all(1) & ~(y > 3.7).all(1) & ~((y < -2.12).all(1) & (y > -2.34).all(1) & (tub[:, :, 2] > 1.0).all(1))]      # without the inner sides of fenders and sponsons
tub = B.weld(B.below(tub, CUT), 'tub'); tub, _ = B.cap(tub, 'tub')
for v in tub.V: v += (NARROW * np.sign(v[0]), FRONT if v[1] > 1 else REAR if v[1] < -1 else 0, 0)      # a strip out of the middle, both ends moved out along the flat sides
add('hull_tub', B.smooth(tub, 14), 'paint:3', src='bradley')
def piece(name, x0=-9, x1=9, d=(0, 0, 0), limit=40, keep=None):
    t = B.tris(name); m = B.weld(t if keep is None else t[keep(t)]); m, _ = B.cap(m); return B.smooth(m, limit).move(d)


fender = piece('hull', d=(-.158, -.62, 0), limit=70, keep=lambda t: (t[:, :, 0] > 1.05).all(1) & (t[:, :, 1] > 3.78).all(1) & (t[:, :, 2] < 1.09).all(1))
pair('front_fender', fender, 'paint:4', src='bradley')
for e, d in (('front', (0, FRONT, 0)), ('rear', (0, REAR, 0))):
    pair(f'tow_bracket_{e}', piece(f'tow_bracket_{e}_r', d=d, limit=14), 'paint:4', src='bradley'); pair(f'tow_shackle_{e}', piece(f'tow_shackle_{e}_r', d=d), 'dark:6', src='bradley')
pair('final_drive', piece('base_63', d=(IN, SPROCKET[0] - 3.643, SPROCKET[1] - .672)), 'paint:1', src='bradley')

# ---------------------------------------------------------------- running gear: copies of the Bradley's wheels, none of them scaled
(wo, c), (wi, _) = B.disc('wheel_right_2', .08, .24), B.disc('wheel_inner_right_2', 0, .24)
(so, _), (si, _) = B.disc('base_8', .07, tag='tooth'), B.disc('base_19', tag='tooth')
(ro, _), (ri, _) = B.disc('base_9', .05, .16), B.disc('base_20', 0, .16)
def axle(node, y, z, tone, **ms):
    x = float(np.mean([v[0] for m in ms.values() for v in m.V])) + IN
    for s, k in ((1, 'r'), (-1, 'l')): NODES[f'{node}_{k}'] = ((s * x, y, z), 'chassis')
    for n, m in ms.items(): pair(f'{node}_{n}', m.copy().move((IN, y, z)), tone, node, 'bradley')


for k, y in WHEELS.items():
    axle(f'wheel_{k}', y, WHEEL_Z, 'paint:1', outer=wo, inner=wi)
    pair(f'arm_{k}', join(prism([(y - .06, WHEEL_Z - .05), (y + .06, WHEEL_Z - .05), (y + .38, .49), (y + .34, .62), (y + .26, .62), (y - .06, WHEEL_Z + .06)], 'x', .955, 1.04), rod((.89, y + .31, .555), (1.0, y + .31, .555), .10, 8)), 'paint:1')      # the Bradley's own drums would hang under the hull
axle('sprocket', *SPROCKET, 'paint:2', outer=so, inner=si)
for k, y in ROLLERS.items(): axle(f'roller_{k}', y, ROLLER_Z, 'paint:1', outer=ro, inner=ri)
for k in ('1', '2', '6'):                        # shock absorbers on the first two and the last wheel
    y = WHEELS[k]; pair(f'shock_{k}', join(rod((1.0, y - .10, .54), (1.0, y - .23, .755), .055, 8), rod((1.0, y - .22, .74), (1.0, y - .32, .90), .034, 8)), 'dark:5')


def belt(idler):
    """Middle line of the track: the tight loop around the end wheels, as points (y, z) from the idler forward over the top."""
    p = [(y + r * math.cos(a), z + r * math.sin(a)) for y, z, r in ((WHEELS['1'], WHEEL_Z, .335), (WHEELS['6'], WHEEL_Z, .335), (*SPROCKET, .33), (idler, IDLER_Z, .33)) for a in np.linspace(0, 2 * math.pi, 240, endpoint=False)]
    p = sorted(set(p)); h = []
    for q in (p, p[::-1]):                                                  # convex hull
        s = []
        for a in q:
            while len(s) > 1 and (s[-1][0] - s[-2][0]) * (a[1] - s[-2][1]) - (s[-1][1] - s[-2][1]) * (a[0] - s[-2][0]) <= 0: s.pop()
            s.append(a)
        h += s[:-1]
    h = h[::-1]; k = max(range(len(h)), key=lambda i: (round(h[i][1], 6), -h[i][0])); return np.array(h[k:] + h[:k])
def walk(path, steps):
    """Lay rigid links along the loop: every joint lies on it, one link length from the last."""
    q = np.vstack([path, path[:1]]); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]; at = lambda s: np.array([np.interp(s % L[-1], L, q[:, 0]), np.interp(s % L[-1], L, q[:, 1])])
    s = 0; out = [at(0)]
    for d in steps:
        lo, hi = s, s + 1.2 * d
        for _ in range(50):
            m = (lo + hi) / 2; lo, hi = (m, hi) if np.linalg.norm(at(m) - out[-1]) < d else (lo, m)
        s = lo; out.append(at(s))
    return out, s - L[-1]


(plate, a), (bars, b) = B.link(.403, .625), B.link(.18, .403); LINKS = 31
lo, hi = -3.3, -2.5                               # the idler tightens the track, as on the vehicle, until a whole number of links closes the loop
for _ in range(50):
    IDLER = (lo + hi) / 2; joints, over = walk(belt(IDLER), [a, b] * LINKS); lo, hi = (IDLER, hi) if over < 0 else (lo, IDLER)
assert np.linalg.norm(joints[0] - joints[-1]) < 1e-3 and -2.95 < IDLER < -2.85, (IDLER, over)
tr = {'front': M(), 'rear': M()}
for i, (p, q) in enumerate(zip(joints, joints[1:])):
    m = (bars if i % 2 else plate).copy(); m.rot('x', math.degrees(math.atan2(q[1] - p[1], q[0] - p[0]))).move((IN, *p)); tr['front' if p[0] + q[0] > 0 else 'rear'].add(m)
for k, m in tr.items(): m.closed = True; pair('track_' + k, m, 'dark:3', src='bradley')
axle('idler', IDLER, IDLER_Z, 'paint:1', outer=wo, inner=wi)

# ---------------------------------------------------------------- deck
add('deck', prism([(-3.40, 1.15), (-3.40, .92), (-3.30, .92), (-3.18, 1.035), (2.25, 1.035), (2.45, 1.055), (3.12, 1.045), (3.20, 1.02), (3.40, 1.02), (3.40, 1.15)], 'x', -1.485, 1.485), 'paint:3')
add('rear_beam', box(-1.485, 1.485, -3.50, -3.38, .83, 1.10), 'paint:4')
pair('tail_light', HM.get('tail_light_r', (.44, .16, -.10))[0], 'lamp:0', src='himars')
pair('rear_flap', prism([(-3.36, .93), (-3.33, .93), (-3.38, .52), (-3.41, .52)], 'x', .93, 1.47), 'dark:2')
add('pintle', HM.get('pintle', (0, .21, -.10))[0], 'dark:5', src='himars')
add('front_beam', box(-1.30, 1.30, 3.34, 3.44, 1.10, 1.21), 'paint:4')

# ---------------------------------------------------------------- cab: built like the HIMARS cab, with the M270's outline
# z, rear y, front y, half width, door rear edge, door front edge
CAB = [(1.14, 1.56, 3.33, 1.288, 2.14, 3.03), (1.27, 1.56, 3.36, 1.2775, 2.14, 3.03), (1.73, 1.56, 3.262, 1.2411, 2.14, 3.03), (1.96, 1.56, 3.141, 1.223, 2.14, 3.03), (2.42, 1.56, 2.899, 1.1866, 2.14, 2.76), (2.555, 1.56, 2.828, 1.176, 2.14, 2.70)]
D0, D1 = 1, 4                                    # rings of the door opening


def cab():
    m = M(closed=False)
    for z, r, f, w, a, b in CAB: m.V += [np.array(p, float) for p in ((w, r, z), (w, a, z), (w, b, z), (w, f, z), (-w, f, z), (-w, b, z), (-w, a, z), (-w, r, z))]
    n = 8; I = lambda i, j: i * n + j % n; side = ('r', 'r', 'r', 'front', 'l', 'l', 'l', 'rear')
    for i in range(len(CAB) - 1):
        for j in range(n):
            if D0 <= i < D1 and j in (1, 5): continue
            m.S[len(m.F)] = (side[j], (0, 1, 2, 2, 2)[i] if side[j] == 'front' else 0)
            m.F.append(((I(i, j), I(i, j + 1), I(i + 1, j + 1), I(i + 1, j)), 'cab'))
    m.F.append((tuple(range(n))[::-1], 'cab')); m.F.append((tuple((len(CAB) - 1) * n + j for j in range(n)), 'cab'))
    for j, sx in ((1, 1), (5, -1)):                                      # behind each door a dark, closed pocket with the seat in it
        a, b = (j, j + 1) if sx > 0 else (j + 1, j)
        o = [(I(i, a), I(i, b)) for i in range(D0, D1 + 1)]; q = []
        for r, f in o:
            k = len(m.V); m.V += [np.array((sx * .50, m.V[r][1], m.V[r][2])), np.array((sx * .50, m.V[f][1], m.V[f][2]))]; q.append((k, k + 1))
        def face(*v): m.F.append((v if sx > 0 else v[::-1], 'cabin'))
        for u in range(len(o) - 1):
            face(q[u][0], q[u][1], q[u + 1][1], q[u + 1][0]); face(o[u][0], q[u][0], q[u + 1][0], o[u + 1][0]); face(q[u][1], o[u][1], o[u + 1][1], q[u + 1][1])
        face(o[0][0], o[0][1], q[0][1], q[0][0]); face(q[-1][0], q[-1][1], o[-1][1], o[-1][0])
    return m


def door():
    """Shell 2 cm proud of the cab side."""
    e, t, g = .022, .035, .012; o = []; m = M()
    for i in range(D0, D1 + 1): z, _, _, w, a, b = CAB[i]; o.append((w, a + g, b - g, z + (g if i == D0 else -g if i == D1 else 0)))
    for d in (e, e - t): m.V += [np.array((w + d, y, z), float) for w, a, b, z in o for y in (a, b)]
    n = len(o); k = 2 * n
    for i in range(n - 1):
        a = 2 * i; m.S[len(m.F)] = ('out',); m.F.append(((a, a + 1, a + 3, a + 2), 'cab')); m.F.append(((k + a, k + a + 2, k + a + 3, k + a + 1), 'cabin'))
        m.F.append(((a, a + 2, k + a + 2, k + a), 'edge')); m.F.append(((a + 1, k + a + 1, k + a + 3, a + 3), 'edge'))
    m.F.append(((0, k, k + 1, 1), 'edge')); a = 2 * n - 2; m.F.append(((a, a + 1, k + a + 1, k + a), 'edge')); return m


for s, k in ((1, 'r'), (-1, 'l')): NODES['door_' + k] = ((s * 1.262, 3.03, 1.8), 'chassis')
add('cab', cab(), 'paint:3')
pair('seat', join(box(.60, .98, 2.42, 2.84, 1.45, 1.58), box(.60, .98, 2.26, 2.40, 1.50, 2.20)), 'dark:5')
pair('cab_door', door(), 'paint:2', 'door')
LEAN = (CAB[4][3] - CAB[1][3]) / (CAB[4][0] - CAB[1][0]); SL = (CAB[4][2] - CAB[2][2]) / (CAB[4][0] - CAB[2][0])      # lean of the side, of the windscreen
pair('side_window', HM.H.pane((1.2775 + LEAN * .90 + .04, 2.50, 2.17), (0, 1, 0), (LEAN, 0, 1), .50, .30, .02, .06), 'paint:4', 'door', 'himars')
pair('door_handle', HM.get('door_handle_r', (.255, -.62, -.04))[0], 'dark:5', 'door', 'himars')
def ws(z, out=0): n = np.array((0, 1, -SL)) / math.hypot(1, SL); return np.array((0, 3.262 + SL * (z - 1.73), z)) + n * out


for k, x in (('r', .76), ('m', 0), ('l', -.76)):
    c = ws(2.16) + (x, 0, 0); add('windscreen_' + k, HM.H.pane(c, (-1, 0, 0), (0, SL, 1), .70, .46, .06, .06, .04), 'paint:4', src='himars')
    up = np.array((0, SL, 1)) / math.hypot(1, SL); out = np.array((0, 1, -SL)) / math.hypot(1, SL)
    add('louvres_' + k, join(*(loft([[c + np.array((sx * .30, 0, 0)) + up * (h + a) + out * o for a, o in ((-.022, .03), (.022, .03), (.012, .085), (-.032, .085))] for sx in (1, -1)]) for h in (-.085, .0, .085))), 'paint:5')
hood = lambda x0, x1, f: loft([[(x, y, z) for y, z in ((3.20, 1.42), (f - .09, 1.42), (f, 1.50), (f, 1.70), (f - .04, 1.735), (3.20, 1.755))] for x in (x0, x1)])
add('nose', hood(-.77, .77, 3.42), 'paint:4'); pair('lamp_box', hood(.77, 1.235, 3.47), 'paint:5')
for n, x in (('headlight', 1.0), ('headlight_lens', 1.0)): m, t = HM.get(n + '_r', (x - .715, -.435, .53)); pair(n, m, t, src='himars')
m, t = HM.get('turn_light_r', (.255, -.435, .53)); pair('turn_light', m, t, src='himars')
add('nose_latch', box(-.06, .06, 3.40, 3.455, 1.30, 1.56), 'dark:6')
# roof
HX, HY = .665, 2.10                              # commander's hatch: the HIMARS hatch, smaller
NODES['hatch'] = ((HX, HY - .02, 2.57), 'chassis')
oc = [(-.34, .06), (-.28, 0), (.28, 0), (.34, .06), (.34, .44), (.28, .50), (-.28, .50), (-.34, .44)]
add('roof_hatch', prism([(HX + x, HY + y) for x, y in oc], 'z', 2.545, 2.595), 'paint:5', 'hatch')
hinge = prism([(HY - .07, 2.595), (HY + .16, 2.595), (HY + .16, 2.61), (HY + .04, 2.65), (HY - .05, 2.65), (HY - .07, 2.63)], 'x', .10, .17)
add('hatch_arms', join(hinge.copy().move((HX, 0, 0)), hinge.mirror().outward().move((HX, 0, 0))), 'paint:2', 'hatch')
add('hatch_hinge', rod((HX - .22, HY - .04, 2.585), (HX + .22, HY - .04, 2.585), .035, 8), 'dark:6')
r_ = [(2.02, 2.55), (2.12, 2.70), (2.62, 2.70), (2.70, 2.55)]
add('hatch_rail', join(*(rod((x, *p), (x, *q), .016, 4) for x in (.27, 1.06) for p, q in zip(r_, r_[1:])), rod((.27, 2.62, 2.70), (1.06, 2.62, 2.70), .016, 4)), 'dark:5')
# sides of the cab
pair('side_locker', box(1.15, 1.315, 1.82, 2.09, 2.07, 2.42), 'paint:4')
pair('antenna_can', tube((1.235, 1.70, 2.07), (1.235, 1.70, 2.33), [(0, .075), (1, .075)], 8), 'paint:2')
pair('antenna', HM.get('antenna_r', (.29, -.27, -.27))[0], 'dark:3', src='himars')
pair('mirror', HM.get('mirror_r', (.26, -.13, -.13))[0], 'dark:4', src='himars')
pair('mirror_arm', join(rod((1.21, 3.03, 2.02), (1.48, 3.02, 1.99), .013, 4), rod((1.48, 3.02, 1.99), (1.48, 3.02, 2.10), .013, 4)), 'paint:2')

# ---------------------------------------------------------------- engine box behind the cab
E0, E1 = .60, 1.57
add('engine_box', box(-1.29, 1.29, E0, E1, 1.14, 2.01), 'paint:3')
rd = box(1.27, 1.41, E0 + .02, 1.46, 1.16, 1.98); recess(rd, facing(rd, (1, 0, 0)), .06, .05, wall='wall', floor='mesh'); add('radiator', rd, 'paint:4')
add('radiator_slats', join(*(box(1.355, 1.40, y - .022, y + .022, 1.21, 1.93) for y in np.linspace(.80, 1.32, 5))), 'paint:2')
add('engine_door', box(-1.312, -1.28, E0 + .06, 1.44, 1.20, 1.95, 'plate'), 'paint:5')
gr = box(-.74, .60, E0 + .07, 1.46, 2.0, 2.055); recess(gr, facing(gr, (0, 0, 1)), [.10] * 4, .03, wall='wall', floor='mesh'); add('engine_grille', gr, 'paint:5')
add('engine_grille_bars', join(*(box(-.65, .51, y - .02, y + .02, 2.02, 2.05) for y in (.94, 1.09, 1.24))), 'paint:3')
pair('filler_cap', tube((1.0, .98, 2.0), (1.0, .98, 2.06), [(0, .13), (1, .13)], 10), 'paint:5')

# ---------------------------------------------------------------- turning base: the HIMARS one, widened for two pods
YAW, PITCH = 'launcher_yaw', 'launcher_pitch'
for s, k in ((1, 'r'), (-1, 'l')):
    NODES['jack_' + k] = ((s * STRUT_FOOT[0], *STRUT_FOOT[1:]), YAW); NODES['jack_rod_' + k] = ((s * STRUT_FOOT[0], *STRUT_FOOT[1:]), 'jack_' + k)
    NODES['pod_' + k] = ((s * POD_X, HM.H.NODES['pod'][0][1] + POD_D[1], HM.H.NODES['pod'][0][2] + POD_D[2]), PITCH); NODES['hoist_' + k] = ((s * POD_X, T(1.0), 2.36), PITCH)
add('turntable', tube((0, TY, 1.145), (0, TY, 1.20), [(0, .655), (1, .655)], 20), 'dark:4', YAW, 'himars')
def base():
    m = loft([[(x, T(y), z) for x, y in ((-1.16, -1.05), (1.16, -1.05), (1.39, -.85), (1.39, 1.30), (-1.39, 1.30), (-1.39, -.85))] for z in (1.195, 1.34)])
    recess(m, facing(m, (0, 0, 1)), [.12, .12, .20, .14, .20, .12], .08, wall='pan', floor='pan'); return m


add('launcher_base', base(), 'paint:2', YAW, 'himars')
pair('base_block', box(1.20, 1.35, T(.86), T(1.12), 1.33, 1.51), 'paint:3', YAW, 'himars')
add('base_tube', rod((-1.21, *STRUT_FOOT[1:]), (1.21, *STRUT_FOOT[1:]), .06, 8), 'dark:6', YAW, 'himars')
pair('base_lug', prism([(T(-1.27), 1.25), (T(-1.22), 1.195), (T(-.84), 1.195), (T(-.84), 1.34), (T(-1.20), 1.35), (T(-1.27), 1.32)], 'x', 1.165, 1.36), 'paint:3', YAW, 'himars')
add('hinge_pin', rod((-1.385, *HINGE[1:]), (1.385, *HINGE[1:]), .04, 8), 'dark:7', YAW, 'himars')
f, h = np.array(STRUT_FOOT), np.array(STRUT_HEAD); u = (h - f) / np.linalg.norm(h - f)
pair('jack_barrel', tube(f + u * .02, f + u * 1.42, [(0, .055), (.10, .055), (.11, .046), (1, .046)], 8), 'paint:3', 'jack', 'himars')
pair('jack_shaft', rod(f + u * .14, h, .03, 8), 'dark:8', 'jack_rod', 'himars')

# ---------------------------------------------------------------- launcher box: roof and sides in one, open to the front, the rear and below
Y0, Y1, TOP, LOW, WALL = -3.50, .42, 2.585, 1.41, 1.443
def shell(y, low): w, i, r = WALL, WALL - .083, TOP - .085; return [(x, y, z) for x, z in ((-w, low), (-w, TOP), (w, TOP), (w, low), (i, low), (i, r), (-i, r), (-i, low))]


add('box_shell', loft([shell(Y0, 1.62), shell(Y0 + .10, LOW), shell(Y1, LOW)]), 'paint:5', PITCH)
pair('box_roof_plate', box(.56, 1.0, -2.0, -1.60, TOP - .01, TOP + .014, 'plate'), 'paint:7', PITCH)
pair('front_cheek', box(1.205, 1.37, Y1 - .09, Y1 - .025, LOW + .02, 2.22), 'paint:6', PITCH); add('front_column', box(-.175, .175, Y1 - .09, Y1 - .025, LOW + .02, 2.22), 'paint:6', PITCH)
add('front_sill', box(-1.21, 1.21, Y1 - .09, Y1 - .025, LOW + .02, 1.53), 'paint:2', PITCH)
pair('rear_cheek', box(1.205, 1.37, Y0 + .02, Y0 + .085, 1.60, 2.51), 'paint:6', PITCH); add('rear_column', box(-.175, .175, Y0 + .02, Y0 + .085, 1.55, 2.32), 'paint:6', PITCH)
add('rear_header', box(-1.21, 1.21, Y0 + .02, Y0 + .085, 2.315, 2.51), 'paint:6', PITCH)
add('centre_beam', box(-.15, .15, Y0 + .08, Y1 - .085, 1.50, 2.235), 'paint:2', PITCH, 'himars')
add('cradle', join(*(box(-1.17, 1.17, y - .06, y + .06, 1.50, 1.58) for y in (-3.24, -2.35, -1.60, -.55, .15))), 'paint:2', PITCH, 'himars')
add('cradle_ears', join(*(prism([(HINGE[1] - .06, 1.215), (HINGE[1] + .06, 1.215), (HINGE[1] + .13, 1.505), (HINGE[1] - .13, 1.505)], 'x', *sorted((s * x, s * (x + .07)))) for x in (1.06, .30) for s in (1, -1))), 'paint:2', PITCH, 'himars')
pair('jack_head', box(1.225, 1.365, STRUT_HEAD[1] - .07, STRUT_HEAD[1] + .07, 1.55, 1.67), 'dark:6', PITCH, 'himars')

# ---------------------------------------------------------------- reloading booms, one over each pod: slide forward along +Y
for s, k in ((1, 'r'), (-1, 'l')):
    c = s * POD_X; hn = 'hoist_' + k
    add('boom_beams_' + k, join(*(box(c + a, c + b, T(-1.25), T(3.36), 2.26, 2.49) for a, b in ((-.665, -.535), (.535, .665)))), 'paint:4', hn, 'himars')
    add('boom_arch_' + k, prism([(c + x, z) for x, z in ((.68, 2.24), (.68, 2.45), (.61, 2.575), (-.61, 2.575), (-.68, 2.45), (-.68, 2.24), (-.525, 2.24), (-.525, 2.47), (.525, 2.47), (.525, 2.24))], 'y', T(3.35), T(3.45)), 'paint:5', hn, 'himars')
    add('boom_rods_' + k, join(*(rod((c + x, T(-.9), 2.235), (c + x, T(3.32), 2.235), .03, 8) for x in (-.60, .60))), 'dark:7', hn, 'himars')
    for n, m, t in HM.pod((c, *POD_D[1:])): add(f'{n}_{k}', m, t, 'pod_' + k, 'himars')
