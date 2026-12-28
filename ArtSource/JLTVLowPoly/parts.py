"""Oshkosh JLTV, M1278 Heavy Guns Carrier family in US fit, authored by hand from dimensions read off sections of a reference model and from
photographs of US vehicles (README). No reference vertex is copied. Metres, +X starboard, +Y nose, +Z up, origin on the ground.
add(name, mesh, tone, node, kit): node = moving group, kit = what can be taken off."""
import math
import numpy as np
from geom import M, Soup, loft, prism, box, tube, rod, ring, recess, facing, inset, clip, newell

PARTS = []
AXLE = {'front': 1.989, 'back': -1.803}; HUB, RT = .637, .637                # wheel centre height and tyre radius
RING = (0, -.55, 2.62)                                                    # turret ring on the roof
PIVOT = {'hull': (0, 0, 0), 'hood': (0, 2.72, 1.27), 'turret': RING, 'hatch': (0, -.98, 2.67)}
PARENT = {}
for k, s in (('l', -1), ('r', 1)):
    PIVOT[f'door_front_{k}'] = (s * 1.03, .90, 1.5); PIVOT[f'door_back_{k}'] = (s * 1.03, -1.20, 1.5)          # front doors hinge at the front, rear doors at the back
    PIVOT[f'steer_{k}'] = (s * 1.079, AXLE['front'], HUB)
    for a, y in AXLE.items(): PIVOT[f'wheel_{a}_{k}'] = (s * 1.079, y, HUB)
    PARENT[f'wheel_front_{k}'] = f'steer_{k}'
MOUNT = {'gun_mount': ((0, .06, 3.02), 'turret', 'gpk'), 'crows_mount': ((0, -.55, 2.67), 'hull', 'plate')}      # empty nodes: gun cradle in the turret, foot of the existing CROWS art


def add(name, m, tone, node='hull', kit=None):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node, kit=kit))


def pair(name, m, tone, node='hull', kit=None):
    """m is the starboard (+X) part."""
    for k, q in (('r', m), ('l', m.mirror())): add(f'{name}_{k}', q, tone, node if node in ('hull', 'hood', 'turret', 'hatch') else f'{node}_{k}', kit)


def down(m, tag='under'):
    """Dark undersides."""
    m.outward(); m.F = [(f, tag if newell([m.V[i] for i in f])[2] < -.2 else t) for f, t in m.F]; return m


# ---------------------------------------------------------------- armoured cab: one shell with real door openings and a cabin inside
F, SL = 1.83, (.48, 2.55, .893)                                           # fold of the side walls; windscreen plane: y and z of its top, slope
def X(z): return 1.02 if z <= F else 1.02 - (z - F) * .15 / .72
def side(y, z, d=0): return (X(z) - d, y, z)
def I(y, z): return side(y, z, .07)
def wy(z): return SL[0] + (SL[1] - z) / SL[2]
def ws(x, z, d=0): return (x, wy(z) - .666 * d, z - .746 * d)               # d = depth below the windscreen plane
FR = wy(F)
BACK_DOOR = [(-1.20, F), (-1.20, 2.46), (-.36, 2.46), (-.195, 2.28), (-.195, F), (-.075, 1.05), (-.72, 1.05), (-1.11, 1.42)]
FRONT_DOOR = [(-.145, F), (-.145, 2.46), (.475, 2.46), (.88, 2.03), (.90, F), (.90, 1.05), (-.025, 1.05)]


def cab():
    s = Soup(); b, d = BACK_DOOR, FRONT_DOOR; r = [(-1.39, F), (-1.28, 1.43), (-1.15, 1.39), (-.97, 1.02)]; q = [(FR, F), (1.27, 1.27), (1.18, 1.02)]
    pillar = [([b[2], b[3], b[4], d[0], d[1]], 'up'), ([b[4], b[5], d[6], d[0]], 'low')]
    for P, g in [([(-1.39, F), b[0], b[1], (-1.39, 2.46)], 'up'), ([(-1.39, 2.46), b[1], b[2], d[1], d[2], (wy(2.46), 2.46), (.48, 2.55), (-1.39, 2.55)], 'up'), ([d[2], d[3], d[4], q[0], (wy(2.46), 2.46)], 'up'),
                 ([*r, b[6], b[7], b[0]], 'low'), ([r[3], q[2], d[5], d[6], b[5], b[6]], 'low'), ([d[4], d[5], q[2], q[1], q[0]], 'low'), *pillar]: s.panel(side, P, group=g)
    for a, c in list(zip(r, r[1:])) + [(r[3], q[2])] + list(zip(q, q[1:])): s.face([side(*a), side(*c), (0, *c), (0, *a)], 'under' if a[1] < 1.5 else '', 'back' if a in r else 'bulkhead')
    s.face([side(*r[0]), side(-1.39, 2.55), (.70, -1.39, 2.62), (0, -1.39, 2.62), (0, -1.39, F)], group='back')
    s.face([(0, -1.39, 2.62), (.70, -1.39, 2.62), (.70, .21, 2.62), (0, .21, 2.62)], group='roof')
    s.face([(.70, -1.39, 2.62), side(-1.39, 2.55), side(.48, 2.55), (.70, .21, 2.62)], group='roof').face([(0, .21, 2.62), (.70, .21, 2.62), side(.48, 2.55), (0, .48, 2.55)], group='brow')
    s.face([(0, .48, 2.55), side(.48, 2.55), side(FR, F), (0, FR, F)], group='screen')
    # cabin
    ri = [(-1.32, F), (-1.22, 1.45), (-1.13, 1.42), (-.90, 1.05)]; qi = [(1.18, F), (1.18, 1.27), (1.10, 1.05)]
    for P in ([ri[0], b[0], b[1], (-1.32, 2.46)], [(-1.32, 2.46), b[1], b[2], d[1], d[2], (.50, 2.46), (.46, 2.49), (-1.32, 2.49)], [d[2], d[3], d[4], qi[0], (.50, 2.46)], [*ri, b[6], b[7], b[0]], [d[4], d[5], qi[2], qi[1], qi[0]], *(p for p, _ in pillar)):
        s.face([I(*p) for p in P], 'cabin')
    for a, c in list(zip(ri, ri[1:])) + list(zip(qi, qi[1:])) + [((-1.32, 2.49), ri[0]), (qi[0], (.50, 2.46)), ((.50, 2.46), (.46, 2.49)), ((.46, 2.49), (-1.32, 2.49))]: s.face([I(*a), I(*c), (0, *c), (0, *a)], 'cabin')
    s.face([I(*ri[3]), I(*qi[2]), (0, *qi[2]), (0, *ri[3])], 'floor')
    for D in (b, d):
        for a, c in zip(D, D[1:] + D[:1]): s.face([side(*a), side(*c), I(*c), I(*a)], 'jamb')
    m = s.mirrored().weld(); assert not s.open, s.open[:6]
    return m


add('cab', cab(), 'paint:2')
pair('sill', down(box(.55, 1.045, -.93, 1.10, .855, 1.03)), 'paint:1')
def pane(P, at, out, back, edge=.045):
    """Armoured window in its own raised frame, glass on both sides."""
    m = loft([[at(*p, back) for p in inset(P, -edge)], [at(*p, -out) for p in inset(P, -edge)]]).outward(); n = np.cross(np.array(at(1, 2.1, 0)) - at(.5, 2.1, 0), np.array(at(1, 2.2, 0)) - at(1, 2.1, 0)); n *= np.sign(n.sum())
    recess(m, facing(m, n), edge, .03); k = facing(m, -n); m.F[k] = (m.F[k][0], 'glass'); m.S = {}; return m
pair('windscreen', pane([(.10, 2.46), (.785, 2.46), (.825, 2.095), (.29, 2.095), (.09, 2.23)], ws, .07, .03), 'paint:3')


# ---------------------------------------------------------------- doors: slabs a finger proud of the wall, dark gap all round
def slab(P, thick=.06, out=.022):
    P = inset(P, .014); s = Soup(); A = lambda p: side(*p, -out); B = lambda p: side(*p, thick - out)
    for j, up in enumerate((True, False)): q = clip(P, F, up); s.face([A(p) for p in q], '', j).face([B(p) for p in q], 'cabin')
    for a, b in zip(P, P[1:] + P[:1]):
        t = [a, b] if not min(a[1], b[1]) < F - 1e-6 < F + 1e-6 < max(a[1], b[1]) else [a, (a[0] + (b[0] - a[0]) * (F - a[1]) / (b[1] - a[1]), F), b]
        for u, v in zip(t, t[1:]): s.face([A(u), A(v), B(v), B(u)], 'edge')
    m = s.weld(); assert not s.open, s.open[:4]
    return m
drop = lambda P: [p for p in P if p[1] != F]                                # the corners on the fold are put back by clip()
def on_side(y0, y1, z0, z1, h, off=.022):
    P, Q = [(y0, z0), (y1, z0), (y1, z1), (y0, z1)], [(y0 + .01, z0 + .01), (y1 - .01, z0 + .01), (y1 - .01, z1 - .01), (y0 + .01, z1 - .01)]
    return loft([[side(*p, .01 - off) for p in P], [side(*p, -off - h * .5) for p in P], [side(*p, -off - h) for p in Q]])


pair('door_back_slab', slab([(-1.20, 2.46), (-.36, 2.46), (-.195, 2.28), (-.195, 1.80), (-.075, 1.05), (-.72, 1.05), (-1.11, 1.42), (-1.20, 1.80)]), 'paint:2', 'door_back')
pair('door_front_slab', slab([(-.145, 2.46), (.475, 2.46), (.88, 2.03), (.90, 1.80), (.90, 1.05), (-.025, 1.05), (-.145, 1.80)]), 'paint:2', 'door_front')
pair('window_back', pane([(-1.03, 2.32), (-.50, 2.32), (-.50, 2.06), (-1.03, 2.16)], side, .065, .06), 'paint:3', 'door_back')
pair('window_front', pane([(-.04, 2.32), (.42, 2.32), (.72, 2.09), (.72, 1.90), (-.04, 2.11)], side, .065, .06), 'paint:3', 'door_front')
pair('handle_back', on_side(-.52, -.23, 1.58, 1.64, .03), 'dark:2', 'door_back'); pair('handle_front', on_side(-.08, .21, 1.56, 1.62, .03), 'dark:2', 'door_front')
pair('hinge_back', on_side(-1.27, -1.13, 2.27, 2.39, .04, 0).add(on_side(-1.20, -1.07, 1.45, 1.57, .04, 0)), 'paint:1'); pair('hinge_front', on_side(.85, .97, 1.86, 1.97, .04, 0).add(on_side(.82, .98, 1.06, 1.18, .04, 0)), 'paint:1')
pair('seat_front', box(.30, .82, -.02, .48, 1.05, 1.42).add(box(.30, .82, -.16, -.02, 1.30, 2.18)), 'dark:3'); pair('seat_back', box(.32, .82, -.90, -.42, 1.06, 1.42).add(box(.32, .82, -1.06, -.90, 1.42, 2.18)), 'dark:3')
add('console', box(-.20, .20, -.30, .90, 1.05, 1.46), 'dark:2'); add('dash', box(-.93, .93, .80, 1.16, 1.40, 1.80), 'dark:2')

# ---------------------------------------------------------------- roof
pair('lift_ring', ring((.865, -1.52, 2.52), 'x', .10, .062, .045, 8), 'paint:4')
pair('brow_lamp', M().add(box(.05, .11, .45, .52, 2.56, 2.60).outward()).add(box(.76, .82, .45, .52, 2.545, 2.585).outward()), 'lamp:1')

# ---------------------------------------------------------------- hood with fenders in one piece, latched at its rear lower corners
def hood():
    s = Soup(); z = lambda y: 2.035 - .0424 * (y - 1.05) if y < 1.64 else 2.01 - .181 * (y - 1.64); T = lambda x, y: (x, y, z(y))
    C = lambda *p: [(-x, *q) for x, *q in p]
    Tb, Tc, P2, P3, P4, Q1, Q2, Q3 = T(1.215, 1.64), T(1.215, 2.02), T(.84, 2.30), T(.72, 2.64), T(.58, 2.80), (1.20, 2.10, 1.86), (.95, 2.32, 1.815), (.80, 2.66, 1.75)
    N, Qd, Qe, Vd, Ve, Vn, Wa, Wb = (.62, 2.88, 1.70), (1.175, 2.42, 1.795), (1.02, 2.72, 1.735), (1.20, 2.46, 1.25), (1.04, 2.74, 1.25), (.62, 2.88, 1.25), (1.08, 1.30, 1.50), (1.225, 1.64, 1.50)
    Ta, Mm, c0, c1, c2 = T(.90, 1.09), (1.05, 1.30, 1.83), (0, 1.05, z(1.05)), (0, 1.64, z(1.64)), T(0, 2.80)
    front = [((c1, Tb, Tc, P2, P3, P4, c2), 'top'), ((c2, P4, N, (0, 2.89, 1.70)), 'nose'), ((Tc, P2, Q2, Q1), 'step'), ((P2, P3, Q3, Q2), 'step'), ((P3, P4, N, Q3), 'step'), ((Q1, Q2, Q3, N, Qe, Qd), 'shoulder'),
             ((Tb, Tc, Q1, Qd, Vd, (1.225, 2.42, 1.50), Wb), 'wall'), ((Qd, Qe, Ve, Vd), 'cheek'), ((Qe, N, Vn, Ve), 'face')]
    star = front + [((c0, Ta, Tb, c1), 'top'), ((Ta, Mm, Tb), 'wall'), ((Mm, Wa, Wb, Tb), 'wall')]
    for P, g in star: s.face(P, '', g)
    k0, k1, d0, d1, tb, e = T(.66, 1.07), T(.66, 1.64), (.66, 1.30, 1.69), (.66, 1.64, 1.69), (1.2213, 1.64, 1.69), (1.0627, 1.30, 1.69)      # bay of the air cleaner on the port side
    for P, g in front + [((c0, k0, k1, c1), 'top'), ((k1, Tb, tb, d1), 'cut'), ((k0, k1, d1, d0), 'cut'), ((d0, d1, tb, e), 'shelf'), ((e, tb, Wb, Wa), 'wall')]: s.face(C(*P)[::-1], 'shelf' if g == 'shelf' else 'wall' if g == 'cut' else '', (g, 'port') if g != 'top' else 'top')
    s.weld(); outer = list(s.f); g = lambda p: np.round(np.array(p), 4) * (.965, 1, 1) - (0, .035, .045)                                # the inside is the outside moved in, open edges stitched
    s.f += [([g(p) for p in P], 'bay', None) for P, _, _ in outer] + [([a, b, g(b), g(a)], 'edge', None) for a, b in s.open]
    m = s.weld(); assert not s.open, s.open[:6]
    return m


add('hood_shell', hood(), 'paint:2', 'hood')
def on_hood(P, h, sink=.012, tag=''):
    zz = lambda y: 2.035 - .0424 * (y - 1.05) if y < 1.64 else 2.01 - .181 * (y - 1.64)
    return loft([[(x, y, zz(y) - sink) for x, y in P], [(x, y, zz(y) + h) for x, y in P]], tag)
pair('hood_plate', on_hood([(.20, 1.76), (.76, 1.76), (.80, 1.82), (.57, 2.60), (.0, 2.60), (.0, 2.18), (.24, 2.18)], .025), 'paint:3', 'hood')
v = M()
for i in range(4): y = 2.23 + .093 * i; w = .60 - .035 * i; v.add(on_hood([(-w, y), (w, y), (w, y + .05), (-w, y + .05)], .030, -.02))
add('hood_louvre', v, 'dark:1', 'hood')
pair('hood_eye', box(.54, .585, 1.88, 2.06, 1.94, 2.075, ch=.02), 'dark:1', 'hood')
add('hood_cowl', loft([[(-.34, 1.12, 2.02), (.34, 1.12, 2.02), (.10, 1.36, 1.99), (-.10, 1.36, 1.99)], [(-.34, 1.11, 2.045), (.34, 1.11, 2.045), (.10, 1.34, 2.105), (-.10, 1.34, 2.105)]]), 'paint:3', 'hood')
def off_path(P, d, z0, z1):
    """Open polyline moved towards the wheel, its ends cut at the heights z0 and z1."""
    P = [np.array(p, float) for p in P]; L = []
    for a, b in zip(P, P[1:]): t = (b - a) / np.linalg.norm(b - a); L.append((a + np.array((t[1], -t[0])) * d, t))
    hit = lambda a, t, b, e: a + t * np.linalg.solve(np.array([t, -e]).T, b - a)[0]; H = np.array((1., 0))
    return [hit(*L[0], np.array((0, z0)), H), *(hit(*p, *q) for p, q in zip(L, L[1:])), hit(*L[-1], np.array((0, z1)), H)]
def arch(P, x0, x1, inner, a, b):
    C, N = off_path(P, a, P[0][1], P[-1][1]), off_path(P, b, P[0][1], P[-1][1])
    hug = lambda y: min(x0, x0 - .01 - (y - 2.42) * .53)                          # the front corner of the hood draws in, the lip stays against it
    m = loft([[(hug(o[0]), *o), (x1, *c), (x1, *n), (inner, *n)] for o, c, n in zip(P, C, N)]).outward(); m.F = [(f, 'under' if m.S.get(i, (0,))[0] in (2, 3) else t) for i, (f, t) in enumerate(m.F)]; return m
pair('arch_front', arch([(1.02, .64), (1.41, 1.42), (1.58, 1.63), (1.80, 1.69), (2.38, 1.60), (2.60, 1.50), (2.72, 1.25)], 1.215, 1.31, .92, .06, .125), 'paint:3', 'hood')
pair('fender_tail', prism([(1.30, 1.55), (1.27, 1.27), (1.06, .80), (1.02, .64), (1.10, .64), (1.45, 1.38), (1.56, 1.55)], 'x', 1.0, 1.222), 'paint:2', 'hood')
pair('hood_latch', prism([(1.40, 1.60), (1.46, 1.58), (1.56, 1.76), (1.50, 1.78)], 'x', 1.17, 1.25), 'dark:1', 'hood')
pair('side_marker', box(1.19, 1.235, 2.10, 2.23, 1.70, 1.76), 'lamp:1', 'hood')
def on_face(x0, x1, z0, z1, h, shape=None):
    """Plate on the slanted face beside the grille."""
    f = lambda x: 2.88 - (x - .62) * .333; P = shape or [(x0, z0), (x1, z0), (x1, z1), (x0, z1)]; return loft([[(x, f(x) + d, z) for x, z in P] for d in (-.03, h)])
pair('headlight_case', on_face(0, 0, 0, 0, .006, [(.68, 1.44), (.74, 1.38), (.98, 1.53), (1.0, 1.655), (.69, 1.665)]), 'dark:0', 'hood')
def lamp(x, z, r, h=.022): y = 2.88 - (x - .62) * .333; n = np.array((.316, .949, 0)); p = np.array((x, y, z)); return tube(p - n * .02, p + n * h, [(0, r), (1, r * .9)], 8)
pair('headlight', lamp(.785, 1.525, .078), 'lamp:2', 'hood'); pair('headlight_amber', lamp(.915, 1.575, .048), 'lamp:1', 'hood'); add('blackout_lamp', lamp(.93, 1.33, .055, .035).mirror(), 'paint:4', 'hood')
add('grille', prism([(-.56, 1.69), (.56, 1.69), (.625, 1.24), (.56, 1.07), (-.56, 1.07), (-.625, 1.24)], 'y', 2.66, 2.838, 'mesh'), 'dark:1', 'hood')
bar = M()
for s in (1, -1): q = prism([(.15, 1.60), (.115, 1.60), (.15, 1.12), (.19, 1.12)], 'y', 2.82, 2.865).outward(); bar.add(q if s > 0 else q.mirror())
bar.add(prism([(-.185, 1.67), (.185, 1.67), (.135, 1.57), (-.135, 1.57)], 'y', 2.82, 2.872).outward()).add(box(-.56, .56, 2.80, 2.87, 1.07, 1.125).outward())
add('grille_bars', bar, 'paint:3', 'hood')

# ---------------------------------------------------------------- under the hood, air cleaner, bumper
add('engine', box(-.36, .36, 1.42, 2.42, 1.10, 1.62, ch=.06), 'dark:3'); add('radiator', box(-.52, .52, 2.46, 2.62, 1.06, 1.60), 'dark:2'); pair('inner_fender', box(.55, .90, 1.32, 2.55, 1.02, 1.36), 'dark:1')
add('air_cleaner', tube((-.68, 1.475, 1.85), (-1.225, 1.475, 1.85), [(0, .165), (.86, .165), (.90, .150), (1, .150)], 12), 'dark:2'); add('air_cap', tube((-1.20, 1.475, 1.85), (-1.245, 1.475, 1.85), [(0, .075), (1, .065)], 8), 'dark:4')
add('intake_stem', tube((-1.06, 1.44, 1.93), (-1.06, 1.44, 2.13), [(0, .08), (1, .08)], 8), 'dark:1'); add('intake_head', tube((-1.06, 1.44, 2.11), (-1.06, 1.44, 2.33), [(0, .155), (.55, .165), (.86, .145), (1, .10)], 12), 'dark:3')
pair('bumper', loft([[(.57, 2.60, z), (1.30, 2.56, z), (x, 2.56, z), (x, 2.70, z), (x - .10, 2.86 - c, z), (.72, 2.93 - c, z), (.57, 2.94 - c, z)] for z, x, c in ((.92, 1.27, .07), (1.04, 1.345, .01), (1.18, 1.345, 0), (1.25, 1.31, .03))]), 'paint:3')
pair('bumper_lamp', box(1.32, 1.358, 2.60, 2.66, 1.05, 1.18), 'lamp:1')
add('winch_bar', rod((-.56, 2.86, .965), (.56, 2.86, .965), .038, 6).outward().add(box(-.52, .52, 2.58, 2.80, .90, 1.05).outward()), 'dark:2'); pair('tow_eye', ring((.42, 2.93, .93), 'x', .075, .038, .045, 8), 'dark:3')

# ---------------------------------------------------------------- cargo bed: side lockers over the wheels, floor, and the frame above
pair('locker', down(prism([(-2.765, 1.10), (-2.765, 1.86), (-1.55, 1.86), (-1.55, 1.485), (-2.02, 1.55), (-2.14, 1.515), (-2.24, 1.43), (-2.40, 1.10)], 'x', .69, 1.305)), 'paint:2')
pair('locker_step', down(prism([(-1.56, 1.77), (-1.47, 1.75), (-1.42, 1.67), (-1.21, 1.60), (-1.145, 1.43), (-1.145, 1.12), (-1.20, 1.12), (-1.30, 1.40), (-1.39, 1.465), (-1.56, 1.487)], 'x', .95, 1.305)), 'paint:1')
pair('arch_back', arch([(-2.52, 1.10), (-2.34, 1.50), (-2.17, 1.60), (-2.00, 1.63), (-1.36, 1.55), (-1.22, 1.46), (-1.09, 1.12)], 1.30, 1.35, .92, .055, .11), 'paint:3')
add('bed_floor', down(prism([(-.70, 1.12), (-.37, .95), (.37, .95), (.70, 1.12), (.70, 1.44), (-.70, 1.44)], 'y', -2.765, -1.55)), 'paint:1'); add('bed_front', box(-.70, .70, -1.63, -1.55, 1.42, 1.86), 'paint:2')
v = M()
for i in range(5): x = -.52 + .26 * i; v.add(box(x - .035, x + .035, -2.72, -1.66, 1.43, 1.455).outward())
add('bed_ribs', v, 'paint:2')
rail = lambda x0, x1, y0, y1: box(x0, x1, y0, y1, 2.485, 2.63)
pair('rack_side', rail(1.165, 1.305, -2.625, -1.55), 'paint:3'); add('rack_back', rail(-1.305, 1.305, -2.765, -2.625), 'paint:3')
pair('rack_post_front', loft([[(1.23, -1.65, 1.84), (1.305, -1.65, 1.84), (1.305, -1.55, 1.84), (1.23, -1.55, 1.84)], [(1.17, -1.70, 2.49), (1.305, -1.70, 2.49), (1.305, -1.55, 2.49), (1.17, -1.55, 2.49)]]), 'paint:2')
back = M().add(loft([[(1.24, -2.765, 1.85), (1.305, -2.765, 1.85), (1.305, -2.62, 1.85), (1.24, -2.62, 1.85)], [(1.22, -2.765, 2.49), (1.305, -2.765, 2.49), (1.305, -2.50, 2.49), (1.22, -2.50, 2.49)]]).outward())
for b in ((.69, .76, 1.85, 2.49), (.75, 1.25, 2.26, 2.36), (.75, 1.25, 1.85, 1.94)): back.add(box(b[0], b[1], -2.765, -2.71, b[2], b[3]).outward())
pair('rack_post_back', back, 'paint:2')
add('stowage_box', prism([(-2.76, 2.63), (-3.045, 2.63), (-3.045, 1.96), (-2.94, 1.87), (-2.76, 1.87)], 'x', -1.27, -.75), 'paint:3'); add('stowage_latch', box(-1.13, -1.05, -3.065, -3.04, 2.08, 2.20), 'dark:1')
add('tail_panel', box(-.66, .66, -2.80, -2.76, 1.14, 1.42), 'paint:3')
pair('tail_vent', prism([(.30, 1.36), (.60, 1.36), (.60, 1.20)], 'y', -2.812, -2.79), 'dark:1')
add('tail_beam', box(-.60, .60, -2.80, -2.72, .97, 1.12), 'paint:1'); add('pintle', box(-.24, .24, -2.86, -2.78, .97, 1.12).outward().add(ring((0, -2.92, 1.05), 'x', .075, .035, .05, 8)), 'dark:2'); pair('tail_eye', ring((.26, -2.90, 1.05), 'x', .07, .035, .045, 8), 'dark:3')
pair('tail_case', prism([(-2.76, 1.29), (-2.86, 1.20), (-2.86, 1.00), (-2.76, 1.02)], 'x', .94, 1.31), 'paint:3')
pair('tail_red', box(1.12, 1.27, -2.875, -2.85, 1.05, 1.17), 'lamp:0'); pair('tail_white', box(1.00, 1.08, -2.875, -2.85, 1.05, 1.17), 'lamp:2')

# ---------------------------------------------------------------- spare wheel (kit), antennas (kit)
def wheel(c, d=1, seg=16):
    """Run-flat tyre on a dark bolted rim; c = middle of the tyre, d = direction of the outer face along X."""
    x, y, z = c; m = tube((x - d * .26, y, z), (x + d * .26, y, z), [(0, .50), (.10, .60), (.26, RT), (.74, RT), (.90, .60), (1, .50)], seg, 'tire').outward()
    recess(m, facing(m, (d, 0, 0)), .13, .05, wall='rim', floor='disc'); m.S = {}; return m
def hub(c, d=1): x, y, z = c; return tube((x + d * .19, y, z), (x + d * .27, y, z), [(0, .20), (.45, .19), (.55, .11), (1, .10)], 8)
turn = lambda m: m.rot('z', -90, (.33, -3.05, 1.80))
add('spare_tyre', turn(wheel((.33, -3.05, 1.80))), 'dark:2', kit='spare'); add('spare_hub', turn(hub((.33, -3.05, 1.80))), 'dark:4', kit='spare')
add('spare_arm', box(.20, .46, -2.82, -2.74, 1.10, 1.80).outward(), 'dark:2', kit='spare')
for n, (x, y, z), r in (('back_r', (1.235, -2.695, 2.62), .05), ('back_l', (-1.235, -2.695, 2.62), .05), ('front_l', (-1.23, 2.66, 1.24), .045)):
    add(f'antenna_base_{n}', tube((x, y, z), (x, y, z + .17), [(0, r), (.6, r), (1, r * .6)], 8), 'dark:2'); add(f'whip_{n}', rod((x, y, z + .16), (x, y, z + (1.45 if n == 'front_l' else 1.9)), .024 if n == 'front_l' else .011, 4), 'dark:1', kit='whips')

# ---------------------------------------------------------------- mirrors, steps, exhaust
a = M()
for p, q in (((1.0, .93, 1.86), (1.52, .915, 1.86)), ((1.0, .93, 1.94), (1.30, .915, 1.94)), ((1.30, .915, 1.85), (1.30, .915, 2.32)), ((1.29, .915, 2.32), (1.52, .915, 2.32))): a.add(rod(p, q, .016, 4).outward())
pair('mirror_arm', a, 'paint:1'); pair('mirror_head', box(1.41, 1.62, .875, .965, 1.89, 2.29, ch=.03), 'dark:1'); pair('mirror_glass', box(1.435, 1.595, .862, .88, 1.93, 2.25), 'glass:0')
pair('step', box(1.15, 1.28, -.64, .79, .69, .765), 'paint:2')
pair('step_arm', M().add(box(1.03, 1.17, -.66, -.60, .73, .90).outward()).add(box(1.03, 1.17, .74, .80, .73, .90).outward()), 'dark:2')
pair('exhaust', rod((.96, .95, .80), (.96, -.62, .80), .06, 8).outward().add(rod((.96, -.60, .80), (1.10, -.86, .77), .05, 8).outward()), 'dark:1')

# ---------------------------------------------------------------- weapon ring: the three roofs
rx, ry, rz = RING; disc = lambda r, z0, z1, n=20, tag='': tube((rx, ry, z0), (rx, ry, z1), [(0, r), (1, r)], n, tag)
m = disc(.60, rz - .01, rz + .03); recess(m, facing(m, (0, 0, 1)), .10, .05, wall='hole', floor='hole'); m.S = {}; add('ring_open', m, 'paint:1', kit='gpk')
add('ring_plate', disc(.60, rz - .01, rz + .05), 'paint:3', kit='plate'); add('ring_foot', disc(.26, rz + .04, rz + .06, 12), 'paint:0', kit='plate')
add('ring_collar', disc(.60, rz - .01, rz + .04), 'paint:1', kit='hatch'); add('hatch_lid', disc(.47, rz + .03, rz + .075, 16), 'paint:3', 'hatch', 'hatch')
add('hatch_bar', box(-.05, .05, -.80, -.30, rz + .07, rz + .115), 'dark:2', 'hatch', 'hatch')

# ---------------------------------------------------------------- Objective Gunner Protection Kit (turns with the ring); sizes estimated from photographs
Z0, H = rz + .05, .60
base = disc(.565, rz + .02, Z0 + .005); recess(base, facing(base, (0, 0, 1)), .07, .03, wall='hole', floor='hole'); base.S = {}; add('gpk_ring', base, 'dark:2', 'turret', 'gpk')
# the oblique front panels stop short of the ammunition box of the M2HB (0.42 m to port), the shields stand before the opening
LO, HI = [(.44, .417), (.57, .30), (.60, -.38), (.36, -.80)], [(.47, .387), (.60, .27), (.628, -.36), (.48, -.619)]
LO += [(-x, y) for x, y in LO[::-1]]; HI += [(-x, y) for x, y in HI[::-1]]
def thin(P, d):
    """Open path moved inwards (to the left hand of the walk from the starboard front round the back)."""
    P = [np.array(p, float) for p in P]; L = [(a + np.array(((b - a)[1], -(b - a)[0])) / np.linalg.norm(b - a) * d, (b - a) / np.linalg.norm(b - a)) for a, b in zip(P, P[1:])]
    j = [a + t * np.linalg.solve(np.array([t, -e]).T, b - a)[0] for (a, t), (b, e) in zip(L, L[1:])]; return [L[0][0], *j, L[-1][0] + L[-1][1] * np.linalg.norm(P[-1] - P[-2])]
g3 = lambda p, z: (p[0], p[1] + ry, z); li, hi = thin(LO, .045), thin(HI, .045)
w = loft([[g3(LO[i], Z0), g3(HI[i], Z0 + H), g3(hi[i], Z0 + H), g3(li[i], Z0)] for i in range(8)]).outward()
w.F = [(f, {0: '', 1: 'rim_top', 2: 'inside'}.get(w.S.get(i, (3,))[0], '')) for i, (f, t) in enumerate(w.F)]; add('gpk_wall', w, 'gpk:2', 'turret', 'gpk')
def wall_pane(i, u0, u1, v0, v1):
    """Window on wall panel i, u along it from front to back, v up."""
    a, b, c, d = (np.array(g3(p, z)) for p, z in ((LO[i], Z0), (LO[i + 1], Z0), (HI[i + 1], Z0 + H), (HI[i], Z0 + H))); at = lambda u, v: (a * (1 - u) + b * u) * (1 - v) + (d * (1 - u) + c * u) * v
    n = np.cross(b - a, d - a); n /= np.linalg.norm(n); n *= np.sign(n[:2] @ ((a + b)[:2] - np.array((0, 2 * ry)))); P = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    m = loft([[at(*p) - n * .01 for p in P], [at(*p) + n * .045 for p in P]]).outward(); recess(m, facing(m, n), .035, .02); m.S = {}; return m
pair('gpk_window_side', wall_pane(1, .26, .76, .38, .88), 'gpk:3', 'turret', 'gpk'); pair('gpk_window_back', wall_pane(2, .16, .84, .38, .86), 'gpk:3', 'turret', 'gpk')
def shield():
    """Gun shield half: a tall plate ahead of the wall, slot for the gun at its inner edge."""
    P = [(.05, .02), (.47, .02), (.47, .52), (.40, .76), (.12, .76), (.12, .44), (.05, .36)]; f = lambda x, z, d: (x, ry + .86 - .24 * x - .10 * z + d, Z0 + z)
    m = loft([[f(*p, 0) for p in P], [f(*p, .035) for p in P]]).outward(); q = [(.13, .09), (.42, .09), (.42, .36), (.13, .36)]
    g = loft([[f(*p, .02) for p in q], [f(*p, .075) for p in q]]).outward(); recess(g, facing(g, (.2, 1, 0)), .035, .02); g.S = {}; return m, g
p, g = shield(); pair('gpk_shield', p, 'gpk:3', 'turret', 'gpk'); pair('gpk_shield_window', g, 'gpk:4', 'turret', 'gpk')
pair('gpk_cheek', prism([(ry + .40, Z0), (ry + .745, Z0), (ry + .695, Z0 + .50), (ry + .37, Z0 + .57)], 'x', .435, .468), 'gpk:2', 'turret', 'gpk')          # closes the side between wall and shield, outside the box
pair('gpk_shield_arm', box(.20, .27, ry + .42, ry + .80, Z0, Z0 + .07), 'dark:2', 'turret', 'gpk'); add('gpk_cradle', box(-.06, .06, ry + .50, ry + .68, Z0, Z0 + .355).outward().add(box(-.27, .27, ry + .50, ry + .60, Z0, Z0 + .06).outward()), 'dark:2', 'turret', 'gpk')
add('gpk_ledge', prism([(-.72, Z0 + .02), (-.97, Z0 + .02), (-.97, Z0 + .12), (-.72, Z0 + .20)], 'x', -.36, .36).move((0, ry, 0)), 'gpk:3', 'turret', 'gpk')

# ---------------------------------------------------------------- running gear
for a, y in AXLE.items():
    pair(f'tyre_{a}', wheel((1.079, y, HUB)), 'dark:2', f'wheel_{a}'); pair(f'hub_{a}', hub((1.079, y, HUB)), 'dark:4', f'wheel_{a}')
    pair(f'half_shaft_{a}', rod((.20, y, .66), (.84, y, HUB), .05, 6), 'dark:1'); pair(f'arm_{a}', prism([(.24, .55), (.80, .47), (.80, .55), (.24, .66)], 'y', y - .16, y + .16), 'dark:2'); pair(f'strut_{a}', tube((.56, y, .56), (.50, y, 1.05), [(0, .075), (1, .075)], 8), 'dark:3')
    add(f'diff_{a}', box(-.24, .24, y - .24, y + .24, .56, .92, ch=.05), 'dark:2')
add('hull_tub', down(prism([(-.72, 1.10), (-.37, .95), (.37, .95), (.72, 1.10)], 'y', -1.55, 2.56)), 'dark:1'); add('drive_case', box(-.27, .27, -1.40, 1.55, .76, .97), 'dark:2')
