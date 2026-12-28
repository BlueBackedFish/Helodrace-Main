"""The M8 AGS, modelled by hand. Metres, +X right, +Y nose, +Z up; origin on the ground under the middle of the hull. Sizes were read off drawings of the
reference model (README.md); none of its vertices are copied. PARTS holds every mesh, NODE every axis; the unit of a part is what the game swaps, fits or loses as one picture."""
import math
import numpy as np
from geom import M, box, facing, join, loft, newell, patch, pipe, plain, prism, recess, ring, rod, rounded, slab, tube

NODE = {                                     # name: (where it turns, what carries it)
    'turret': ((0, .019, 1.54), 'root'), 'gun': ((0, 1.30, 1.96), 'turret'), 'driver_hatch': ((0, 1.385, 1.50), 'root'),
    'loader_hatch': ((0, .66, 2.41), 'turret'), 'gunner_hatch': ((.615, .44, 2.41), 'turret'), 'commander_hatch': ((.436, -.95, 2.55), 'turret'),
    'mg_ring': ((.436, -.635, 2.41), 'turret'), 'm2hb': ((.436, .11, 2.90), 'mg_ring'),
}
LEVELS = {'level1': (), 'level3': ('l3',)}    # the bare vehicle, and the kit with all add-on armour. The user dropped LEVEL 2 (2026-12-29)
PARTS = []


def add(name, mesh, node='root', unit=None, kit=None, step=0, tone=None, smooth=0, wire=False):
    """unit: what it belongs to when the game swaps pictures (None: the bare hull or turret). step: tones lighter or darker than a plain surface facing the same way.
    tone: fixed swatch for faces without a tag. wire: thinner than a pixel, left out of the pictures."""
    assert all(p['name'] != name for p in PARTS), name
    PARTS.append(dict(name=name, mesh=mesh, node=node, unit=unit, kit=kit, step=step, tone=tone, smooth=smooth, wire=wire))


SIDES = (('right', lambda m: m), ('left', lambda m: m.mirror()))
def pair(name, mesh, unit=None, **k):
    for s, f in SIDES: add(name.replace('*', s), f(mesh), unit=unit and unit.replace('*', s), **k)


def flat(m, *tags):
    """Let the faces that look along the given directions have a tone of their own: (direction, tag)."""
    for d, t in tags:
        k = facing(m, d); m.F[k] = (m.F[k][0], t); m.S.pop(k, None)
    return m


# ---------------------------------------------------------------- hull
GLACIS = (0, 1.0, 1.52), (1, 1.0, 1.52), (0, 2.88, 1.05)
glacis = lambda y: 1.52 - .25 * (y - 1.0)
SLOPE = (0, -1.25, 1.52), (1, -1.25, 1.52), (0, -1.97, 1.77)                       # up to the engine deck
DECK, ROOF = 1.77, 1.52


def hull_shell():
    st = [(1.225, -2.80, -2.98, DECK), (1.225, -1.97, -1.97, DECK), (1.15, -1.25, -1.25, ROOF), (1.15, 1.0, 1.0, ROOF), (1.15, 2.55, 2.55, glacis(2.55)), (.84, 2.88, 2.88, 1.05)]
    m = loft([[(w, a, 1.0), (w, b, z - .03), (w - .04, b, z), (.04 - w, b, z), (-w, b, z - .03), (-w, a, 1.0)] for w, a, b, z in st])
    for k in [k for k, g in m.S.items() if g == (2,)]:                               # deck, slope, roof and glacis are four surfaces
        y = sum(m.V[i][1] for i in m.F[k][0]) / 4; m.S[k] = ('top', y > 1 , -1.97 < y < -1.25, y); m.F[k] = (m.F[k][0], '-1' if y > 1 or -1.97 < y < -1.25 else '')
        if y > 1: m.S[k] = ('glacis',)
    return m


add('hull', hull_shell())
LOWER = prism([(-2.80, 1.02), (-2.70, .69), (-2.66, .44), (2.50, .44), (2.63, .54), (2.88, 1.02)], 'x', -.84, .84)
add('hull_lower', flat(LOWER, ((0, 1, -.5), '2')), step=0)
def ledge():
    st = [(-2.78, 1.0, 1.05), (-1.25, 1.01, 1.09), (1.0, 1.03, 1.11), (2.35, 1.06, 1.14), (2.75, 1.01, 1.075)]
    return loft([[(1.13, y, a), (1.29, y, a), (1.29, y, a + .025), (1.225, y, b), (1.13, y, b)] for y, a, b in st])
pair('fender_*', ledge())
pair('mudguard_front_*', prism([(2.55, 1.0), (2.55, 1.06), (2.80, 1.05), (2.90, 1.0), (2.97, .76), (2.94, .76), (2.87, .98), (2.78, 1.0)], 'x', .835, 1.29), step=1)
pair('mudguard_rear_*', prism([(-2.74, 1.0), (-2.74, 1.03), (-2.81, 1.03), (-2.91, .72), (-2.88, .72), (-2.79, 1.0)], 'x', .85, 1.29), step=1)
pair('glacis_panel_*', patch(GLACIS, [(.86, 1.90), (.86, 2.73), (.80, 2.79), (.44, 2.79), (.37, 2.73), (.47, 1.90), (.53, 1.84), (.80, 1.84)], -.02, .012), step=-1)
pair('lift_ring_front_*', pipe([(1.06, 1.46, glacis(1.46) - .02), (1.045, 1.485, 1.53), (.965, 1.595, 1.51), (.95, 1.62, glacis(1.62) - .02)], .02), step=1)
pair('lift_ring_rear_*', pipe([(.98, -1.59, 1.62), (.995, -1.61, 1.745), (1.09, -1.71, 1.765), (1.10, -1.74, 1.67)], .02), step=1)
add('filler_cap', plain(tube((-1.02, .87, 1.51), (-1.02, .87, 1.55), [(0, .10), (.8, .10), (1, .08)], 10)), step=1)
add('roof_fitting', plain(tube((-1.0, -1.13, 1.51), (-1.0, -1.13, 1.60), [(0, .085), (.45, .075), (1, .035)], 8)), step=1)
add('roof_inlet', prism([(.50, -1.21), (1.07, -1.21), (1.07, -1.05), (.59, -1.05), (.50, -1.10)], 'z', 1.50, 1.524), tone='black')
add('turret_race', plain(tube((0, .019, 1.50), (0, .019, 1.53), [(0, 1.10), (1, 1.10)], 24)), step=1)
add('slope_panel', patch(SLOPE, rounded(-.34, .53, -1.88, -1.49, .05), -.02, .014), step=-1)
add('deck_panel', box(.66, 1.16, -2.90, -2.22, 1.75, 1.784), step=1)
pair('tow_bracket_front_*', join(box(.40, .61, 2.80, 2.90, .81, 1.04), box(.475, .535, 2.88, 3.0, .83, .96)), step=1)
pair('tow_shackle_front_*', ring((.505, 3.0, .80), .06, .02, 'x'), tone='metal')
# rear: big stowage box on its frame, tail lights, telephone box, towing gear
add('rear_frame', prism([(-2.85, 1.73), (-3.03, 1.73), (-3.05, 1.0), (-2.86, .69), (-2.70, .69)], 'x', -.74, .74), step=0)
add('rear_stowage', prism([(-2.90, 1.70), (-3.12, 1.70), (-3.14, .98), (-2.94, .72), (-2.80, .72)], 'x', -.58, .66), step=1)
pair('tail_light_*', flat(plain(tube((1.10, -2.90, 1.60), (1.10, -3.10, 1.60), [(0, .085), (1, .085)], 10)), ((0, -1, 0), 'red')), step=1)
add('telephone_box', box(.80, 1.11, -3.06, -2.84, 1.20, 1.45), step=1)
add('rear_plate', box(-1.20, -.98, -2.96, -2.80, 1.03, 1.20), step=1)
pair('tow_eye_rear_*', join(box(.29, .36, -2.86, -2.68, .47, .62)), step=1)
pair('tow_shackle_rear_*', ring((.325, -2.86, .43), .055, .019, 'x'), tone='metal')
add('tow_pintle', join(plain(rod((0, -2.68, .59), (0, -2.90, .59), .07, 8)), ring((0, -2.96, .58), .06, .022, 'x')), tone='metal')

# engine deck: air intake and cooling fan
def grille():
    b = box(-.385, .575, -2.86, -2.08, 1.755, 1.806); recess(b, facing(b, (0, 0, 1)), .035, .03, wall='gap', floor='black')
    return join(b, *(box(-.36, .55, y, y + .06, 1.77, 1.797, '-3') for y in (-2.76, -2.63, -2.50, -2.37, -2.24)))
def fan(x=-.855, y=-2.49, r=.32):
    m = tube((x, y, 1.755), (x, y, 1.806), [(0, .405), (.7, .405), (1, .37), (1, r), (.5, r)], 20); m.F = [(f, 'gap' if 60 <= i < 80 else 'black' if i == len(m.F) - 1 else t) for i, (f, t) in enumerate(m.F)]
    m.F = [(f, 'black' if len(f) == 20 and all(abs(m.V[k][2] - 1.7805) < 1e-4 for k in f) else t) for f, t in m.F]
    for a in range(0, 180, 45): m.add(box(-r - .01, r + .01, -.02, .02, 0, .018, '-3').rot('z', a + 22.5).move((x, y, 1.782)))
    return m.add(plain(tube((x, y, 1.78), (x, y, 1.804), [(0, .075), (1, .075)], 10, '-2')))
add('engine_grille', grille(), unit='engine'); add('engine_fan', fan(), unit='engine')


# driver's hood: sloping fairing, five windows, roof with a hump. The whole hood is the hatch
def hood():
    f = lambda *p: [*p, *((-x, y, z) for x, y, z in p[::-1])]
    m = loft([f((.31, 1.40, 1.36), (.36, 1.68, 1.31), (.28, 2.17, 1.19)), f((.33, 1.40, 1.41), (.39, 1.68, 1.37), (.26, 2.13, 1.27)), f((.33, 1.41, 1.425), (.335, 1.74, 1.425), (.17, 1.95, 1.425)), f((.34, 1.41, 1.53), (.345, 1.745, 1.53), (.18, 1.965, 1.53))])
    m.S = {}
    for d in ((0, 1, .05), (1, .75, .05), (-1, .75, .05), (1, 0, .05), (-1, 0, .05)):
        k = max((k for k, (q, _) in enumerate(m.F) if len(q) == 4 and all(m.V[i][2] > 1.42 for i in q)), key=lambda k: newell([m.V[i] for i in m.F[k][0]]).dot(np.array(d, float) / np.linalg.norm(d))); recess(m, k, .018, .015, wall='gap')
    return m
hood_plan = [(.35, 1.40), (.36, 1.75), (.19, 1.985), (-.19, 1.985), (-.36, 1.75), (-.35, 1.40)]
add('driver_hood', hood(), 'driver_hatch', 'driver_hatch')
add('driver_hood_roof', join(prism(hood_plan, 'z', 1.53, 1.553), loft([[(.20, 1.43, 1.55), (.20, 1.68, 1.55), (.10, 1.80, 1.55), (-.10, 1.80, 1.55), (-.20, 1.68, 1.55), (-.20, 1.43, 1.55)], [(.14, 1.47, 1.59), (.14, 1.65, 1.59), (.07, 1.73, 1.59), (-.07, 1.73, 1.59), (-.14, 1.65, 1.59), (-.14, 1.47, 1.59)]], '1')), 'driver_hatch', 'driver_hatch', step=1)
add('driver_hinge', plain(rod((-.31, 1.375, 1.50), (.31, 1.375, 1.50), .03, 8)), 'driver_hatch', 'driver_hatch', step=1)


def lamp(at=(0, 0, 0)):
    """Main lamp and marker under a hoop guard; right-hand side of the vehicle."""
    hoop = prism([(.865, 1.16), (.89, 1.16), (.89, 1.32), (.925, 1.36), (1.075, 1.36), (1.11, 1.32), (1.11, 1.16), (1.135, 1.16), (1.135, 1.335), (1.09, 1.385), (.91, 1.385), (.865, 1.335)], 'y', 2.45, 2.57)
    a = plain(tube((1.04, 2.34, 1.26), (1.04, 2.53, 1.26), [(0, .045), (.35, .068), (1, .068)], 10)); b = plain(tube((.94, 2.36, 1.25), (.94, 2.50, 1.25), [(0, .03), (.3, .042), (1, .042)], 8))
    for m in (a, b): flat(m, ((0, 1, 0), 'lamp'))
    return join(hoop, box(.88, 1.12, 2.26, 2.48, 1.12, 1.205, '-1'), a, b).move(at)
pair('headlight_*', lamp(), 'headlight_*', step=1)

# ---------------------------------------------------------------- running gear
SPLIT = .757                                                                       # where the front half of a belt meets the rear half
TX, IDLER, SPROCKET, WHEEL = 1.08, (2.633, .698), (-2.50, .643), (.305, .3685)
WHEELS = {'right': [1.879, 1.157, .435, -.287, -1.009, -1.731], 'left': [1.802, 1.080, .358, -.364, -1.086, -1.808]}      # torsion bars side by side, so the two sides do not match


def curve(P, step=.03):
    """Smooth line through P, as closely spaced points."""
    P = [np.array(p, float) for p in P]; P = [2 * P[0] - P[1], *P, 2 * P[-1] - P[-2]]; o = []
    for a, b, c, d in zip(P, P[1:], P[2:], P[3:]):
        n = max(2, int(np.linalg.norm(c - b) / step))
        o += [.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3) for t in (k / n for k in range(n))]
    return o + [P[-2]]


def belt_line(side):
    """Closed line of the belt (y, z), seen from the right: along the ground to the front, round the idler, back over the top, round the sprocket."""
    w = WHEELS[side]; C = [(w[0], WHEEL[1], .335), (*IDLER, .243), (*SPROCKET, .262), (w[-1], WHEEL[1], .335)]; P = sorted({(round(y + r * math.cos(a), 5), round(z + r * math.sin(a), 5)) for y, z, r in C for a in (2 * math.pi * k / 48 for k in range(48))})
    cross = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    def half(Q):
        h = []
        for p in Q:
            while len(h) > 1 and cross(h[-2], h[-1], p) <= 1e-9: h.pop()
            h.append(p)
        return h
    low, up = half(P), half(P[::-1]); H = low[:-1] + up[:-1]; k = max(range(len(H)), key=lambda i: math.dist(H[i], H[(i + 1) % len(H)]) * (H[i][1] > .8)); H = H[k + 1:] + H[:k + 1]      # starts at the top of the sprocket, ends at the top of the idler
    a, b = H[-1], H[0]; sag = curve([a, (1.7, .925), (.9, .885), (0, .855), (-.9, .855), (-1.7, .875), b], .08); return H + [tuple(p) for p in sag[1:-1]]


def cut_belt(side, front):
    L = belt_line(side); L = L + L[:1]; runs, run = [], []
    for p, q in zip(L, L[1:]):
        if (p[0] > SPLIT) == front: run.append(p)
        if (p[0] > SPLIT) != (q[0] > SPLIT):
            t = (SPLIT - p[0]) / (q[0] - p[0]); c = (SPLIT, p[1] + (q[1] - p[1]) * t)
            if (p[0] > SPLIT) == front: runs.append(run + [c]); run = []
            else: run = [c]
    if run: runs[0] = run + runs[0] if runs else run
    assert len(runs) == 1; return [np.array((TX, y, z)) for y, z in runs[0]]


def links(line, horn=1, bare=(), top='tread', half=.185):
    """Track links along a line of points: shoes on a dark core. horn: side the guide horns stand on; bare: stretches of y without horns (road wheels)."""
    L = [0]
    for a, b in zip(line, line[1:]): L.append(L[-1] + np.linalg.norm(b - a))
    at = lambda s: np.array([np.interp(s, L, [p[i] for p in line]) for i in range(3)]); n = round(L[-1] / .155); pitch = L[-1] / n; m, core = M(), []; prev = np.array((1., 0, 0))
    def frame(s):
        t = at(min(s + .03, L[-1])) - at(max(s - .03, 0)); t /= np.linalg.norm(t); side = np.cross(t, (0, 0, 1.)) if horn == 0 else np.cross((0, 1., 0), (0, 0, 1.)) if abs(t[0]) < 1e-6 else np.cross(t, (0, 0, 1.)); side /= np.linalg.norm(side); return t, side, np.cross(side, t)
    for k in range(n + 1):
        t, side, up = frame(k * pitch); c = at(k * pitch); q = half - .05 if 0 < k < n else half - .09
        core.append([c + side * a + up * b for a, b in ((q, -.012), (q, .012), (-q, .012), (-q, -.012))])
    m.add(loft(core, 'black'))
    for k in range(n):
        s = (k + .5) * pitch; t, side, up = frame(s); c = at(s)
        def block(w0, w1, l, z0, z1, face, rest):
            b = box(w0, w1, -l, l, z0, z1); b.V = [c + side * v[0] + t * v[1] + up * v[2] for v in b.V]; b.outward()
            b.F = [(f, face if abs(newell([b.V[i] for i in f]).dot(up)) > .9 else rest) for f, _ in b.F]; m.add(b)
        block(-half, half, .057, -.026, .026, top, 'dark')
        if horn and not any(a < c[1] < b for a, b in bare): block(-.03, .03, .035, *((.022, .085) if horn > 0 else (-.085, -.022)), 'shoe' if top == 'metal' else 'dark', 'dark')
    return m


def road_wheel(w=.10, r=WHEEL[0], at=(0, 0, 0), camber=0, toe=0):
    """Rubber round a dished disc; outer face toward +x. camber: top leans inward; toe: turned about the upright."""
    m = plain(tube((-w / 2, 0, 0), (w / 2, 0, 0), [(.28, r * .74), (0, r * .82), (0, r), (1, r), (1, r * .82), (.72, r * .74)], 14)); m.F = [(f, 'dark' if 14 <= i < 56 else '') for i, (f, _) in enumerate(m.F)]
    m.add(plain(tube((-w * .5, 0, 0), (w * .66, 0, 0), [(0, .06), (.1, .075), (.9, .075), (1, .055)], 8, 'plate')))
    return m.rot('y', camber).rot('z', toe).move(at)


def toothed(r, n, x0, x1):
    p = [(math.cos(a) * q, math.sin(a) * q) for k in range(n) for a, q in ((2 * math.pi * (k + d) / n, q) for d, q in ((0, r), (.25, r), (.5, r * .88), (.75, r * .88)))]; return prism(p, 'x', x0, x1)
for s, f in SIDES:
    for e in ('front', 'rear'): m = links(cut_belt(s, e == 'front')); add(f'track_{s}_{e}', f(m), unit=f'gear_{s}_{e}')
    for i, y in enumerate(WHEELS[s], 1):
        u = f'gear_{s}_{"front" if i < 3 else "rear"}'
        add(f'wheel_{s}_{i}', f(join(road_wheel(at=(1.14, y, WHEEL[1])), road_wheel(at=(1.02, y, WHEEL[1])))), unit=u); add(f'arm_{s}_{i}', f(join(rod((.82, y + .33, .53), (.95, y + .33, .53), .075, 8), rod((.925, y + .33, .53), (.925, y, .37), .045, 6))), unit=u, tone='plate')
    add(f'idler_{s}', f(join(*(plain(tube((x, *IDLER), (x + .06, *IDLER), [(0, .214), (1, .214)], 14)) for x in (.99, 1.11)), plain(rod((.90, *IDLER), (1.18, *IDLER), .07, 8, 'plate')))), unit=f'gear_{s}_front')
    add(f'sprocket_{s}', f(join(*(toothed(.30, 11, 0, .035).move((x, *SPROCKET)) for x in (.955, 1.17)), plain(tube((.82, *SPROCKET), (1.22, *SPROCKET), [(0, .20), (.9, .20), (1, .13)], 12, 'plate')))), unit=f'gear_{s}_rear')

# ---------------------------------------------------------------- turret
def turret_shell():
    """Low ring, widest line, shoulder, roof. The gunner's side has a channel in front of the sight, sunk into the roof."""
    v = dict(a0=(-.34, 1.28, 1.56), a1=(.50, 1.28, 1.56), a2=(.98, .45, 1.56), a3=(.98, -.42, 1.56), a4=(.55, -1.08, 1.56), a5=(-.45, -1.08, 1.56), a6=(-.98, -.45, 1.56), a7=(-.98, .35, 1.56),
             b0=(-.46, 1.64, 1.75), b1=(.64, 1.64, 1.75), b2=(1.20, .32, 1.62), b3=(1.07, -.42, 1.61), b4=(.80, -1.37, 1.80), b5=(-.66, -1.37, 1.80), b6=(-1.06, -.52, 1.61), b7=(-1.17, .15, 1.60),
             c0=(-.42, 1.62, 2.20), f0=(-.26, 1.62, 2.24), s0=(.29, 1.62, 2.24), s1=(.29, 1.62, 2.10), c1=(.60, 1.62, 2.10), c2=(1.05, .36, 2.27), g1=(.90, .50, 2.24), g=(.90, .50, 2.37), c3=(.95, -.42, 2.37), c4=(.76, -1.22, 2.38),
             d5=(-.36, -1.24, 2.39), c5=(-.52, -1.27, 2.30), c6=(-.84, -.52, 2.21), c7=(-.86, .34, 2.20), d7=(-.26, .62, 2.39), d2=(.29, .62, 2.39), n2=(.29, .62, 2.20))
    k = list(v); F = [tuple(f'a{i}' for i in range(8)), *((f'a{(i + 1) % 8}', f'a{i}', f'b{i}', f'b{(i + 1) % 8}') for i in range(8)), ('b1', 'b0', 'c0', 'f0', 's0', 's1', 'c1'), ('b2', 'b1', 'c1', 'c2'), ('b3', 'b2', 'c2', 'c3'), ('b4', 'b3', 'c3', 'c4'),
         ('b5', 'b4', 'c4', 'd5', 'c5'), ('b6', 'b5', 'c5', 'c6'), ('b7', 'b6', 'c6', 'c7'), ('b0', 'b7', 'c7', 'c0'), ('c0', 'c7', 'd7', 'f0'), ('c7', 'c6', 'c5', 'd5', 'd7'), ('f0', 'd7', 'd2', 's0'), ('s0', 'd2', 'n2', 's1'), ('s1', 'n2', 'g1', 'c2', 'c1'),
         ('n2', 'd2', 'g', 'g1'), ('g1', 'g', 'c3', 'c2'), ('d7', 'd5', 'c4', 'c3', 'g', 'd2')]
    dark = {('c0', 'c7', 'd7', 'f0'): '-1', ('c7', 'c6', 'c5', 'd5', 'd7'): '-1', ('s1', 'n2', 'g1', 'c2', 'c1'): '-2'}      # sloping roof panels a tone below the flat roof, the channel two
    m = M(v.values(), [(tuple(k.index(n) for n in f), dark.get(f, '')) for f in F]); return m, v
SHELL, TV = turret_shell()
add('turret_shell', SHELL, 'turret', step=1)
add('turret_ring', plain(tube((0, .019, 1.54), (0, .019, 1.60), [(0, 1.05), (1, 1.05)], 24)), 'turret', step=-1)
LEFT_FRONT = TV['c0'], TV['c7'], TV['d7']; LEFT_ROOF = TV['c7'], TV['c6'], TV['d5']
# perforated carriers bolted to the sides: stowage on the bare vehicle, footing for the blocks of LEVEL 3
def carrier(bf, br, tr, tf):
    """Corners: bottom front, bottom rear, top rear, top front, seen from outside; reached by two brackets."""
    q = [np.array(p, float) for p in (bf, br, tr, tf)]; q = q if newell(q)[0] * q[0][0] > 0 else q[::-1]; n = newell(q); m = slab(q, .03); c = sum(q) / 4
    for a in (.30, .70):
        p = [(q[0] * (1 - t) + q[1] * t) * .5 + (q[3] * (1 - t) + q[2] * t) * .5 for t in (a - .06, a + .06)]; w = (q[3] - q[0]) * .15; m.add(slab([p[0] - w - n * .12, p[1] - w - n * .12, p[1] + w - n * .12, p[0] + w - n * .12], .125, '-2'))
    lip = lambda a, b: slab([a, b, b + n * .07, a + n * .07] if newell([a, b, b + n * .07])[2] > 0 else [b, a, a + n * .07, b + n * .07], .02, '1')
    return m.add(lip(q[0], q[1]) if q[0][2] < q[2][2] else lip(q[2], q[3]))
add('carrier_right_front', carrier((1.17, .24, 1.62), (1.17, -.45, 1.62), (1.03, -.37, 2.31), (1.03, .24, 2.31)), 'turret', step=1)
add('carrier_right_rear', carrier((1.18, -.53, 1.63), (.99, -1.28, 1.78), (.82, -1.14, 2.36), (1.04, -.46, 2.28)), 'turret', step=1)
add('carrier_left_front', carrier((-1.18, .12, 1.61), (-1.18, -.53, 1.61), (-.91, -.54, 2.22), (-.91, .45, 2.22)), 'turret', step=1)
add('carrier_left_rear', carrier((-1.08, -.77, 1.69), (-.75, -1.43, 1.88), (-.56, -1.22, 2.31), (-.89, -.58, 2.15)), 'turret', step=1)
# roof
for s, x, y in (('left', -.18, 1.41), ('right', .22, 1.41)): add(f'turret_lift_ring_{s}', ring((x, y, 2.30), .055, .015, 'x', 10), 'turret', step=1)
add('turret_lift_ring_rear', ring((-.60, -1.28, 2.27), .05, .016, 'x', 10), 'turret', step=1)
for i, (x, y) in enumerate(((-.36, 1.21), (-.35, .86), (-.60, .77)), 1): add(f'roof_pad_{i}', patch(LEFT_FRONT, [(x - .06, y - .06), (x + .06, y - .06), (x + .06, y + .06), (x - .06, y + .06)], -.01, .02), 'turret', step=1)
for i, y in enumerate((.52, -.575), 1):
    add(f'antenna_base_{i}', join(plain(tube((-.60, y, 2.24), (-.60, y, 2.35), [(0, .09), (.75, .09), (1, .06)], 10)), plain(tube((-.60, y, 2.34), (-.60, y, 2.64), [(0, .034), (.5, .034), (1, .015)], 8, 'metal'))), 'turret', step=1)
    add(f'antenna_whip_{i}', rod((-.60, y, 2.62), (-.60, y, 5.12), .012, 4), 'turret', tone='dark', wire=True)
add('mast', plain(tube((-.385, -1.13, 2.36), (-.385, -1.13, 3.10), [(0, .058), (.34, .058), (.341, .038), (.93, .038), (.931, .055), (1, .055)], 10)), 'turret', step=1)
S5 = lambda x, t, y, k: [(x, y, t), (x, -1.535, t - .02), (x, -1.535, t - .02 - k), (x, -1.42, t - .03 - k), (x, y - .02, t - .06)]
add('turret_stowage', loft([S5(-.465, 2.27, -1.29, .05), S5(-.27, 2.41, -1.22, .17), S5(.885, 2.41, -1.22, .17)]), 'turret', step=1)
add('case_port', plain(rod((0, -1.36, 1.97), (0, -1.43, 1.97), .108, 12)), 'turret', step=1)
# gunner's sight: armoured box behind the channel, two windows, flaps open to either side
def sight():
    b = [box(.33, .82, .51, .90, 2.16, 2.40, ch=.02)]
    for x0, x1 in ((.35, .575), (.585, .80)): w = box(x0, x1, .88, .93, 2.17, 2.385); recess(w, facing(w, (0, 1, 0)), .025, .02, wall='gap'); b.append(w)
    return join(*b, box(.33, .352, .93, 1.13, 2.17, 2.37), box(.80, .822, .93, 1.09, 2.18, 2.37), box(.835, .875, .60, .72, 2.26, 2.34))
add('gunner_sight', sight(), 'turret', 'gunner_sight', step=2)
# hatches: a lid over a black opening
def well(poly, z): return prism(poly, 'z', z - .02, z, 'black')
LOADER = [(-.225, .61), (-.225, -.38), (.06, -.38), (.225, -.21), (.225, .61)]
shrink = lambda P, k: [((x - sum(p[0] for p in P) / len(P)) * k + sum(p[0] for p in P) / len(P), (y - sum(p[1] for p in P) / len(P)) * k + sum(p[1] for p in P) / len(P)) for x, y in P]
add('loader_well', well(shrink(LOADER, .9), 2.394), 'turret'); add('loader_hatch', prism(LOADER, 'z', 2.395, 2.432), 'loader_hatch', 'loader_hatch', step=2)
add('loader_hinges', join(*(box(x - .025, x + .025, .56, .73, 2.40, 2.448) for x in (-.105, .105))), 'loader_hatch', 'loader_hatch')
GUNNER = rounded(.32, .91, -.10, .40, .07)
add('gunner_well', well(shrink(GUNNER, .9), 2.392), 'turret'); add('gunner_hatch', prism(GUNNER, 'z', 2.394, 2.43), 'gunner_hatch', 'gunner_hatch', step=2)
add('gunner_hatch_fittings', join(plain(rod((.40, .44, 2.41), (.73, .44, 2.41), .02, 8)), box(.44, .47, .36, .45, 2.40, 2.44), box(.66, .69, .36, .45, 2.40, 2.44), box(.80, .84, .20, .30, 2.43, 2.452, 'gap')), 'gunner_hatch', 'gunner_hatch')
CX, CY = NODE['mg_ring'][0][:2]
add('cupola_ring', plain(tube((CX, CY, 2.35), (CX, CY, 2.413), [(0, .47), (1, .47)], 20, '3')), 'turret')
def cupola():
    m = tube((CX, CY, 2.41), (CX, CY, 2.545), [(0, .335), (.25, .335), (.9, .365), (1, .365)], 8); m.S = {}
    for d in range(8):
        a = math.radians(45 * d + 22.5 * 0); n = np.array((math.cos(a), math.sin(a), 0)); k = max((k for k, (q, _) in enumerate(m.F) if len(q) == 4 and max(m.V[i][2] for i in q) - min(m.V[i][2] for i in q) > .06), key=lambda k: newell([m.V[i] for i in m.F[k][0]]).dot(n))
        if n[1] > -.9: recess(m, k, (.012, .03, .012, .03), .015, wall='gap')
    return m
add('cupola', cupola(), 'turret', step=1); add('commander_well', well([(CX + .20 * math.cos(math.radians(a)), CY + .20 * math.sin(math.radians(a))) for a in range(0, 360, 36)], 2.552), 'turret')
add('commander_hatch', plain(tube((CX, CY, 2.548), (CX, CY, 2.615), [(0, .235), (.45, .235), (1, .15)], 12, '5')), 'commander_hatch', 'commander_hatch')
add('commander_hinge', join(box(CX - .045, CX + .045, -.97, -.80, 2.545, 2.585), plain(rod((CX - .15, -.97, 2.53), (CX + .15, -.97, 2.53), .028, 8, '3'))), 'commander_hatch', 'commander_hatch')

# main gun
def mantlet(o=0., x0=-.49, x1=.70):
    """Wedge across the front; lower on the gunner's side. o: grown by so much (the plate of LEVEL 3)."""
    P = lambda x, tip, top, back: [(x, 1.645, 1.745 - o * .2), (x, 1.69, 1.745 - o * .2), (x, tip + o, 1.96), (x, back + .02 + o, top + o), (x, 1.645, top + o)]
    return join(loft([P(x0, 1.74, 2.235, 1.65), P(x0 + .15, 1.895, 2.24, 1.66), P(.29, 1.895, 2.24, 1.66)]), loft([P(.288, 1.895, 2.08, 1.80), P(x1 - .13, 1.895, 2.08, 1.80), P(x1, 1.74, 2.08, 1.69)]))
add('mantlet', mantlet(), 'gun', step=1)
add('mantlet_sleeve', plain(tube((0, 1.66, 1.9585), (0, 2.06, 1.9585), [(0, .152), (.8, .152), (1, .138)], 14)), 'gun', step=2)
def tube_y(prof, n=14, tag=''): a, b = prof[0][0], prof[-1][0]; return plain(tube((0, a, 1.9585), (0, b, 1.9585), [((y - a) / (b - a), r) for y, r in prof], n, tag))
add('gun_barrel', tube_y([(1.90, .124), (3.85, .118), (3.86, .108), (5.70, .095), (5.76, .072), (5.80, .072)]), 'gun', 'gun', step=1)
def muzzle(): m = plain(tube((0, 5.79, 1.9585), (0, 6.177, 1.9585), [(0, .074), (1, .074), (1, .053), (.93, .053)], 14)); m.F = [(f, 'black' if 28 <= i < 42 or len(f) > 4 and m.V[f[0]][1] > 6 else t) for i, (f, t) in enumerate(m.F)]; return m
add('muzzle_brake', muzzle(), 'gun', 'gun', step=-1)
add('coax_port', plain(rod((.39, 1.70, 1.96), (.39, 1.93, 1.96), .035, 8)), 'gun', tone='barrel')


# smoke dischargers: a bracket and two rows of four tubes that fan outward
def smoke(at, heading, rows=(0, .11)):
    """heading: middle of the fan, degrees from the nose toward the outside of the right-hand side."""
    m = box(-.10, .10, -.09, .05, -.06, rows[-1] + .06, '-1').rot('z', -heading)
    for z in rows:
        for k in range(4):
            a = math.radians(heading + (k - 1.5) * 17); p = np.array((math.sin(math.radians(heading + 90)) * (k - 1.5) * .06, math.cos(math.radians(heading + 90)) * (k - 1.5) * .06, z)); d = np.array((math.sin(a) * .94, math.cos(a) * .94, .34))
            t = plain(tube(p, p + d * .24, [(0, .036), (.9, .036), (1, .04)], 8)); t.F = [(f, 'cap' if len(f) == 8 else q) for f, q in t.F]; m.add(t)
    return m.move(at)
add('smoke_right', smoke((1.07, .96, 1.80), 30), 'turret', 'smoke_right', step=2); add('smoke_left', smoke((.86, .98, 1.98), 30).mirror(), 'turret', 'smoke_left', step=2)

# commander's machine gun: the arm goes round with the cupola race, the gun tips on its pintle
add('mg_arm', join(*(pipe([(CX + s * .175, -.25, 2.40), (CX + s * .175, -.23, 2.59), (CX + s * .10, -.04, 2.655), (CX + s * .02, .08, 2.67)], .032, 6) for s in (1, -1)), plain(tube((CX, .11, 2.62), (CX, .11, 2.79), [(0, .05), (.7, .05), (1, .035)], 8))), 'mg_ring', 'm2hb', step=1)
add('mg_cradle', join(box(CX - .065, CX + .065, .07, .15, 2.78, 2.82), box(CX - .068, CX - .05, .07, .15, 2.80, 2.95), box(CX + .05, CX + .068, .07, .15, 2.80, 2.95)), 'mg_ring', 'm2hb', tone='metal')
def browning():
    b = tube((CX, .14, 2.95), (CX, 1.12, 2.95), [(0, .044), (.27, .044), (.271, .027), (.93, .021), (.931, .027), (1, .027)], 8); m = plain(b); m.F = [(f, 'black' if len(f) == 8 and m.V[f[0]][1] > 1 else t) for f, t in m.F]
    return join(box(CX - .046, CX + .046, -.43, .15, 2.88, 3.01, ch=.008), m, box(CX - .06, CX + .06, -.46, -.43, 2.88, 3.02, 'dark'), *(plain(rod((CX + x, -.50, 2.90), (CX + x, -.50, 3.0), .014, 6, 'dark')) for x in (-.05, .05)), box(CX - .06, CX + .06, -.512, -.45, 2.94, 2.955, 'dark'), box(CX + .046, CX + .15, -.19, -.165, 2.96, 2.985, 'dark'),
                box(CX - .038, CX + .038, -.12, .12, 3.005, 3.035, 'metal'))
add('m2hb', browning(), 'm2hb', 'm2hb', tone='barrel')
add('m2hb_ammo', join(box(-.03, .30, -.05, .12, 2.80, 2.97), box(-.04, .31, -.06, .13, 2.965, 2.99, '1'), box(.30, .364, -.02, .09, 2.90, 2.98, 'metal')), 'm2hb', 'm2hb_ammo', step=0)

# ---------------------------------------------------------------- LEVEL 3: plates, glacis tiles, skirts, screens
def seams(m, d, tag=''):
    """Only the outer face of a tile is painted; its edges are dark, so that the joints read from every side."""
    k = facing(m, d); m.F = [(f, (t or tag) if i == k else 'gap') for i, (f, t) in enumerate(m.F)]; m.S = {}; return m


G = .011
add('l3_nose', prism([(2.86, 1.06), (2.92, 1.06), (2.995, 1.0), (2.73, .535), (2.63, .535)], 'x', -.82, .82), unit='l3_nose', kit='l3', step=1)
for s, f in SIDES:
    add(f'l3_glacis_rail_{s}', f(patch(GLACIS, [(.45, 1.23), (1.09, 1.23), (1.09, 2.90), (.37, 2.90), (.37, 2.18), (.40, 1.80), (.45, 1.78)], -.02, .05)), unit='l3_plates', kit='l3', tone='gap')
    for i, (x0, x1, y0, y1, a, b) in enumerate(((.355, 1.10, 2.555, 2.945, .165, .165), (.355, 1.10, 2.178, 2.555, .165, .165), (.378, 1.13, 1.79, 2.178, .165, .165), (.435, 1.11, 1.20, 1.79, .06, .155)), 1):
        P = [(x0 + G, y0 + G), (x1 - G, y0 + G), (x1 - G, y1 - G), (x0 + G, y1 - G)]; t = patch(GLACIS, P, .05, .165)
        if a != b: t.V[4][2] = t.V[5][2] = glacis(y0) + a; t.V[6][2] = t.V[7][2] = glacis(y1) + b; t = join(loft([[t.V[k] for k in range(4)], [t.V[4], t.V[5], t.V[6], t.V[7]]]))
        add(f'l3_glacis_{s}_{i}', f(seams(t, (0, 0, 1))), unit=f'l3_glacis_{s}_{i}', kit='l3', step=1)
    top = [(-.99, 1.10), (2.48, 1.10), (2.44, 1.15), (1.0, 1.488), (-.99, 1.488)]
    add(f'l3_side_{s}', f(prism(top, 'x', 1.14, 1.195)), unit='l3_plates', kit='l3')
    add(f'l3_deck_{s}', f(patch(SLOPE, [(.57, -1.93), (1.17, -1.93), (1.11, -1.26), (.57, -1.26)], -.01, .028)), unit='l3_plates', kit='l3', step=1)
add('l3_glacis_rail_middle', patch(GLACIS, [(-.31, 2.40), (.31, 2.40), (.31, 2.90), (-.31, 2.90)], -.02, .05), unit='l3_plates', kit='l3', tone='gap')
add('l3_glacis_middle', seams(patch(GLACIS, [(-.335, 2.38), (.335, 2.38), (.335, 2.945), (-.335, 2.945)], .05, .15), (0, 0, 1)), unit='l3_glacis_middle', kit='l3')
pair('l3_headlight_*', lamp((-.09, -.04, .185)), 'l3_headlight_*', kit='l3', step=1)


def screen(poly, axis, a, b, bars, w):
    """Perforated screen: a rim round a dark sheet with bars across it. poly: outline in the plane at right angles to the axis, bars: their heights."""
    c = np.array(poly).mean(0); inner = [tuple(c + (np.array(p) - c) * (1 - np.minimum(.4, .05 / np.maximum(np.abs(np.array(p) - c), .06)))) for p in poly]
    q = prism(poly, axis, a, b); k = facing(q, tuple((b - a) * (np.eye(3)['xyz'.index(axis)]))); f, t = q.F[k]; L = len(poly); s = len(q.V); at = (lambda p, x: (x, *p)) if axis == 'x' else (lambda p, x: (p[0], x, p[1])); order = [min(range(L), key=lambda i: np.linalg.norm(np.array(at(poly[i], b)) - q.V[v])) for v in f]
    q.V += [np.array(at(inner[i], b)) for i in order] + [np.array(at(inner[i], b - (b - a) * .5)) for i in order]; q.F[k] = (tuple(range(s + L, s + 2 * L)), 'black')
    for i in range(L): j = (i + 1) % L; q.F += [((f[i], f[j], s + j, s + i), t), ((s + i, s + j, s + L + j, s + L + i), 'gap')]
    for z in bars:                                                                     # each bar as long as the opening at its height
        X = []
        for (y0, z0), (y1, z1) in zip(inner, inner[1:] + inner[:1]):
            for h in (z, z + w):
                if min(z0, z1) <= h <= max(z0, z1) and z0 != z1: X.append((h, y0 + (y1 - y0) * (h - z0) / (z1 - z0)))
        lo = max(min(x for h, x in X if h == e) for e in (z, z + w)); hi = min(max(x for h, x in X if h == e) for e in (z, z + w)); q.add(prism([(lo, z), (hi, z), (hi, z + w), (lo, z + w)], axis, b - (b - a) * .6, b - (b - a) * .1))
    q.closed = True; return q


side_screen = [(-2.94, 1.04), (-1.02, 1.04), (-1.02, 1.50), (-1.25, 1.50), (-1.95, 1.75), (-2.94, 1.75)]
corner = [(1.28, -2.94), (1.355, -2.94), (1.355, -3.0), (1.27, -3.09), (.83, -3.09), (.83, -3.04), (1.24, -3.04), (1.28, -2.98)]
for s, f in SIDES:
    add(f'l3_screen_{s}', f(join(screen(side_screen, 'x', 1.29, 1.355, (1.145, 1.285, 1.425, 1.565), .075), prism(corner, 'z', 1.03, 1.74), *(box(1.20, 1.30, y, y + .05, z, z + .05, '-1') for y in (-2.70, -1.60) for z in (1.10,)))), unit=f'l3_screen_{s}', kit='l3')
    edge = [(-1.017, .67), (.90, .67), (.90, 1.004), (-1.017, 1.004)]
    add(f'l3_skirt_{s}_front', f(join(prism([(.921, .67), (1.82, .67), (1.82, 1.03), (.921, 1.03)], 'x', 1.285, 1.33), prism([(1.832, .67), (2.68, .67), (2.85, 1.03), (1.832, 1.03)], 'x', 1.285, 1.33))), unit=f'skirt_{s}_front', kit='l3')
    add(f'l3_skirt_{s}_rear', f(join(prism([(.006, .67), (.909, .67), (.909, 1.03), (.006, 1.03)], 'x', 1.285, 1.33), prism([(-1.012, .67), (-.006, .67), (-.006, 1.03), (-1.012, 1.03)], 'x', 1.285, 1.33), screen([(-2.05, .67), (-1.02, .67), (-1.02, 1.035), (-2.30, 1.035)], 'x', 1.285, 1.335, (.745, .875), .07))), unit=f'skirt_{s}_rear', kit='l3')
def rear_screen():
    q = screen([(-.80, .93), (.80, .93), (.80, 1.69), (-.80, 1.69)], 'y', -3.16, -3.20, (1.03, 1.17, 1.31, 1.45, 1.56), .07)
    return join(q, prism([(-3.16, .93), (-3.20, .93), (-3.02, .69), (-2.97, .69)], 'x', -.72, .72), *(box(x, x + .05, -3.17, -2.95, 1.0, 1.66, '-1') for x in (-.80, .75)))
add('l3_screen_rear', rear_screen(), unit='l3_screen_rear', kit='l3')
# turret and gun
add('l3_mantlet', mantlet(.045, -.475, .685), 'gun', 'l3_mantlet', kit='l3', step=2)
def on(quad, u0, u1, v0, v1, t):
    """Plate on a side of the shell: quad low rear, low front, high front, high rear; u along it, v up it."""
    a, b, c, d = (np.array(TV[q], float) for q in quad); at = lambda u, v: (a * (1 - u) + b * u) * (1 - v) + (d * (1 - u) + c * u) * v; q = [at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)]
    q = q if newell(q)[0] * q[0][0] > 0 else q[::-1]; return slab(q, t)
add('l3_cheek_left', on(('b7', 'b0', 'c0', 'c7'), .10, .96, .06, .97, .05), 'turret', 'l3_cheek_left', kit='l3', step=1); add('l3_cheek_right', on(('b2', 'b1', 'c1', 'c2'), .08, .96, .06, .88, .05), 'turret', 'l3_cheek_right', kit='l3', step=1)
add('l3_roof_plate', patch(LEFT_FRONT, [(-.27, .64), (-.27, 1.52), (-.33, 1.52), (-.74, .71), (-.74, .69)][::-1], .0, .045), 'turret', 'l3_roof_plate', kit='l3', step=2)
def turret_screen():
    lean = lambda z: -1.52 if z < 2.12 else -1.52 + (z - 2.12) * .45
    rows = [prism([(lean(z) - .035, z), (lean(z), z), (lean(z + .08), z + .08), (lean(z + .08) - .035, z + .08)], 'x', -.55, .82) for z in (1.80, 1.93, 2.06)]
    return join(prism([(-1.52, 1.79), (-1.50, 1.79), (-1.50, 2.14), (-1.52, 2.14)], 'x', -.56, .83, 'black'), *rows, *(box(x, x + .05, -1.53, -1.35, 1.85, 1.92, '-1') for x in (-.40, .60)))
add('l3_turret_screen', turret_screen(), 'turret', 'l3_turret_screen', kit='l3')

# ---------------------------------------------------------------- LEVEL 3, continued: blocks on the hull sides and round the turret
def tabs(m, *T):
    for x0, x1, y0, y1, z in T: m.add(box(x0, x1, y0, y1, z - .02, z + .014, '1'))
    return m
for s, f in SIDES:
    for i, (y0, y1) in enumerate(((1.40, 2.13), (.806, 1.394), (.208, .80), (-.389, .202)), 1):
        b = box(1.20, 1.565, y0, y1, 1.04, 1.50) if i > 1 else prism([(1.40, 1.04), (2.13, 1.04), (2.13, 1.285), (1.72, 1.285), (1.72, 1.36), (1.40, 1.36)], 'x', 1.20, 1.565)
        z = 1.50 if i > 1 else 1.36; ys = [(y0 + y1) / 2 - .17, (y0 + y1) / 2 + .10] if i > 1 else [1.44, 1.60]
        add(f'l3_hull_{s}_{i}', f(tabs(b, *((1.15, 1.25, y, y + .07, z) for y in ys))), unit=f'l3_hull_{s}_{i}', kit='l3', step=1)
BLOCKS = {                                                                              # plan (counter-clockwise), bottom, top; numbered from the front
    'left_1': ([(-.87, 1.79), (-1.155, 1.245), (-.775, 1.035), (-.49, 1.58)], 1.87, 2.25), 'left_2': ([(-1.165, 1.235), (-1.38, .825), (-1.0, .62), (-.785, 1.025)], 1.75, 2.25), 'left_3': ([(-1.385, .815), (-1.605, .40), (-1.225, .20), (-1.005, .61)], 1.75, 2.25),
    'left_4': ([(-1.05, .19), (-1.395, .19), (-1.395, -.20), (-1.05, -.20)], 1.76, 2.30), 'left_5': ([(-1.05, -.21), (-1.40, -.21), (-1.40, -.605), (-1.05, -.605)], 1.76, 2.30), 'left_6': ([(-1.05, -.617), (-1.35, -.73), (-1.21, -1.11), (-.905, -.995)], 1.76, 2.30),
    'right_1': ([(.96, 1.055), (1.335, 1.23), (1.24, 1.47), (.945, 1.69), (.72, 1.55)], 1.80, 2.13), 'right_2': ([(1.13, .615), (1.51, .785), (1.33, 1.205), (.95, 1.035)], 1.76, 2.15), 'right_3': ([(1.325, .195), (1.70, .36), (1.52, .775), (1.14, .605)], 1.76, 2.15),
    'right_4': ([(1.145, -.43), (1.465, -.43), (1.465, .165), (1.145, .165)], 1.75, 2.31), 'right_5': ([(1.0, -1.035), (1.32, -1.10), (1.455, -.53), (1.145, -.45)], 1.75, 2.31),
}
for n, (p, z0, z1) in BLOCKS.items(): add(f'l3_turret_{n}', prism(p, 'z', z0, z1), 'turret', f'l3_turret_{n}', kit='l3', step=1)
add('l3_bracket_left', join(prism([(-.53, 1.60), (-.80, 1.02), (-1.02, .60), (-1.24, .19), (-1.08, .16), (-.90, .50), (-.565, 1.45)], 'z', 2.17, 2.21), prism([(-1.09, .19), (-1.09, -.60), (-.86, -.60), (-.86, .19)], 'z', 2.23, 2.262)), 'turret', 'l3_brackets', kit='l3', step=-1)
add('l3_bracket_right', prism([(.745, 1.56), (.73, 1.50), (1.095, .55), (1.165, .36), (1.17, .17), (1.35, .19), (1.16, .62), (.98, 1.05)], 'z', 2.07, 2.11), 'turret', 'l3_brackets', kit='l3', step=-1)
add('l3_smoke_right', smoke((1.20, .92, 2.21), 30, (0, .09)), 'turret', 'l3_smoke_right', kit='l3', step=2); add('l3_smoke_left', smoke((1.05, 1.02, 2.31), 30, (0, .09)).mirror(), 'turret', 'l3_smoke_left', kit='l3', step=2)

BREAKS = {'l3_glacis_left_2': 'l3_headlight_left', 'l3_glacis_right_2': 'l3_headlight_right', 'l3_turret_left_2': 'l3_smoke_left', 'l3_turret_right_2': 'l3_smoke_right'}      # a module that goes takes along what is bolted on it
OPEN = {'loader_hatch': -150, 'gunner_hatch': -150, 'commander_hatch': 135}          # degrees about the hinge: folded back far enough to be seen from above
INSTEAD = {'l3': {'headlight_left': 'l3_headlight_left', 'headlight_right': 'l3_headlight_right', 'smoke_left': 'l3_smoke_left', 'smoke_right': 'l3_smoke_right'}}      # what a kit moves somewhere else


def shown(level, broken=()):
    """Parts of a level in one piece. broken: broken parts to put in, each in place of the intact ones it stands in for; those of parts the level does not have are left out."""
    from parts_damage import DAMAGE, BROKEN
    kits = LEVELS[level]; gone = {u for k in kits for u in INSTEAD.get(k, {})}; there = [p for p in PARTS if (p['kit'] is None or p['kit'] in kits) and p['unit'] not in gone]; names = {p['name'] for p in there}; broken = {b for b in broken if names & set(DAMAGE[b])}; out = {n for b in broken for n in DAMAGE[b]}
    return [p for p in there if p['name'] not in out] + [p for p in BROKEN if p['name'] in broken]
