"""Lenco BearCat G3, authored by hand from dimensions read off the reference renders and sections. No reference vertex is copied.
Metres, +X starboard, +Y nose, +Z up, origin on the ground under the middle of the reference. add(name, mesh, node, tone): node = moving group."""
import math
import numpy as np
from geom import M, Soup, loft, prism, box, tube, rod, ring, recess, facing, inset, clip

PARTS = []
AXLE = {'front': 1.655, 'back': -1.615}; HUB = .505
PIVOT = {'hull': (0, 0, 0), 'turret': (0, -.85, 2.38), 'hatch': (0, -.33, 2.60)}
PARENT = {'hatch': 'turret'}                                              # every other node hangs from the root
for k, s in (('l', -1), ('r', 1)):
    PIVOT[f'door_front_{k}'] = (s * 1.20, .84, 1.44); PIVOT[f'door_side_{k}'] = (s * 1.20, -.22, 1.44); PIVOT[f'door_back_{k}'] = (s * .65, -3.17, 1.58)
    for a, y in AXLE.items(): PIVOT[f'wheel_{a}_{k}'] = (s * 1.229, y, HUB)
    PIVOT[f'spot_front_{k}'] = (s * .925, .15, 2.45); PIVOT[f'spot_back_{k}'] = (s * .925, -2.95, 2.45)


def add(name, m, tone, node='hull', kit=None):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node, kit=kit))


def pair(name, m, tone, node='hull', kit=None):
    """m is the starboard (+X) part."""
    add(name + '_r', m, tone, node if node == 'hull' else node + '_r', kit)
    add(name + '_l', m.mirror(), tone, node if node == 'hull' else node + '_l', kit)


# ---------------------------------------------------------------- armoured cab: one shell with real door openings and a cabin inside
F, K = 1.55, .76                                     # the side walls fold at F (widest) and K (tuck-under)
def X(z): return 1.06 + .12 * (z - .55) / .21 if z < K else 1.18 + .03 * (z - K) / (F - K) if z < F else 1.21 - .05 * (z - F) / .73
def zr(x): return 2.38 if abs(x) < .70 else 2.38 - (abs(x) - .70) * .10 / .46          # roof
def side(y, z, d=0): return (X(z) - d, y, z)
def eave(y): return 2.28 if y < -.22 else 2.28 - .10 * (y + .22) / .76
def ws(x, z): return (x, 2.99 - .235 * x - z, z)                                      # V-shaped windscreen plane, 45 degrees

SIDE_DOOR = [(-1.10, 1.28), (-1.10, F), (-1.10, 2.13), (-.22, 2.13), (-.22, F), (-.22, K), (-.86, K)]
FRONT_DOOR = [(.03, K), (.03, F), (.03, 2.12), (.50, 2.12), (.84, 1.77), (.84, F), (.84, K)]
WELL = [(-2.38, .55), (-2.31, K), (-2.22, 1.03), (-1.08, 1.03), (-.934, K), (-.82, .55)]
BACK = [(.65, .90), (.65, 2.26)]


def cab():
    s = Soup(); fr = ws(1.21, F)[1]
    # sides above the fold
    s.panel(side, [(-3.16, F), (-1.10, F), (-1.10, 2.28), (-3.16, 2.28)], group='up')
    s.panel(side, [(-1.10, 2.13), (-.22, 2.13), (-.22, 2.28), (-1.10, 2.28)], group='up')
    s.panel(side, [(-.22, F), (.03, F), (.03, eave(.03)), (-.22, 2.28)], group='up')
    s.panel(side, [(.03, 2.12), (.50, 2.12), (.84, 1.77), (.84, F), (fr, F), (.54, 2.18), (.36, eave(.36)), (.03, eave(.03))], group='up')
    # below the fold, and the tuck
    s.panel(side, [(-3.16, K), *WELL[1:5], (-.86, K), (-1.10, 1.28), (-1.10, F), (-3.16, F)], group='low')
    s.panel(side, [(-.22, K), (.03, K), (.03, F), (-.22, F)], group='low')
    s.panel(side, [(.84, K), (.961, K), (1.22, 1.30), (fr, F), (.84, F)], group='low')
    s.panel(side, [(-3.11, .55), WELL[0], WELL[1], (-3.16, K)], 'tuck', group='tuck')
    s.panel(side, [WELL[5], (.86, .55), (.961, K), (.84, K), (.03, K), (-.22, K), (-.86, K), WELL[4]], 'tuck', group='tuck')
    for a, b in zip(WELL, WELL[1:]): s.face([side(*a), side(*b), (.92, *b), (.92, *a)], 'well')
    s.face([(.92, *p) for p in WELL], 'well')
    s.face([(1.06, -3.11, .55), (1.06, -2.38, .55), (.92, -2.38, .55), (.92, -.82, .55), (1.06, -.82, .55), (1.06, .86, .55), (0, .86, .55), (0, -3.11, .55)], 'well')
    s.face([side(.86, .55), side(.961, K), (0, .961, K), (0, .86, .55)], 'well').face([side(.961, K), side(1.22, 1.30), (0, 1.22, 1.30), (0, .961, K)], 'well')
    s.face([side(1.22, 1.30), side(fr, F), (0, 1.22, 1.30)], 'well').face([side(fr, F), ws(0, F), (0, 1.22, 1.30)], 'well')
    # back wall round the double door
    s.face([(0, -3.16, K), side(-3.16, K), side(-3.16, F), side(-3.16, 2.28), (.70, -3.16, 2.38), (0, -3.16, 2.38), (0, -3.16, 2.26), (.65, -3.16, 2.26), (.65, -3.16, .90), (0, -3.16, .90)])
    s.face([(0, -3.11, .55), side(-3.11, .55), side(-3.16, K), (0, -3.16, K)], 'tuck')
    # roof, its front chamfer and the windscreen
    e = side(.36, eave(.36))
    s.face([(0, -3.16, 2.38), (.70, -3.16, 2.38), (.70, -.22, 2.38), (.70, .46, 2.38), (0, .62, 2.38)], group='roof')
    s.face([(.70, -3.16, 2.38), side(-3.16, 2.28), side(-.22, 2.28), (.70, -.22, 2.38)], group='roof').face([(.70, -.22, 2.38), side(-.22, 2.28), e, (.70, .46, 2.38)], group='roof')
    s.face([(0, .62, 2.38), (.70, .46, 2.38), ws(.70, 2.25), ws(0, 2.25)], group='brow').face([(.70, .46, 2.38), e, side(.54, 2.18), ws(.70, 2.25)], group='brow')
    g = [(0, F), (1.21, F), (X(2.18), 2.18), (.70, 2.25), (0, 2.25)]
    at = lambda x, z, d: tuple(np.array(side(.54, 2.18) if (x, z) == g[2] else ws(x, z)) - np.array((0, .707, .707)) * d)
    s.panel(at, g, hole=[(.055, 1.68), (1.07, 1.68), (1.03, 2.06), (.055, 2.06)], group='screen')
    # cabin
    i = 1.10; I = lambda y, z: (i, y, z)
    for P in ([(-3.11, 1.22), (-1.10, 1.22), (-1.10, 2.19), (-3.11, 2.19)], [(-1.10, 1.22), (-.80, .73), (-.22, .73), (-.22, K), (-.86, K), (-1.10, 1.28)], [(-1.10, 2.13), (-.22, 2.13), (-.22, 2.19), (-1.10, 2.19)],
              [(-.22, .73), (.03, .73), (.03, 2.19), (-.22, 2.19)], [(.03, .73), (.92, .73), (.92, 1.72), (.45, 2.19), (.03, 2.19), (.03, 2.12), (.50, 2.12), (.84, 1.77), (.84, K), (.03, K)]):
        s.face([I(*p) for p in P], 'cabin')
    s.face([I(-3.11, 2.19), I(.45, 2.19), (.70, .32, 2.32), (.70, -3.11, 2.32)], 'cabin').face([(.70, -3.11, 2.32), (.70, .32, 2.32), (0, .32, 2.32), (0, -3.11, 2.32)], 'cabin')
    s.face([I(.45, 2.19), (0, .45, 2.19), (0, .32, 2.32), (.70, .32, 2.32)], 'cabin').face([I(.45, 2.19), I(.92, 1.72), (0, .92, 1.72), (0, .45, 2.19)], 'cabin')
    s.face([I(.92, 1.72), I(.92, .73), (0, .92, .73), (0, .92, 1.72)], 'cabin')
    s.face([(0, -3.11, .73), (.85, -3.11, .73), (.85, -.80, .73), I(-.80, .73), I(.92, .73), (0, .92, .73)], 'floor')
    s.face([(.85, -3.11, .73), (.85, -.80, .73), (.85, -1.10, 1.22), (.85, -3.11, 1.22)], 'bench').face([(.85, -3.11, 1.22), (.85, -1.10, 1.22), I(-1.10, 1.22), I(-3.11, 1.22)], 'bench')
    s.face([(.85, -1.10, 1.22), (.85, -.80, .73), I(-.80, .73), I(-1.10, 1.22)], 'bench')
    s.face([(x, -3.11, z) for x, z in ((0, .73), (.85, .73), (.85, 1.22), (i, 1.22), (i, 2.19), (.70, 2.32), (0, 2.32), (0, 2.26), (.65, 2.26), (.65, .90), (0, .90))], 'cabin')
    for D in (SIDE_DOOR, FRONT_DOOR):
        for a, b in zip(D, D[1:] + D[:1]): s.face([side(*a), side(*b), I(*b), I(*a)], 'jamb')
    B = [(0, .90), *BACK, (0, 2.26)]
    for a, b in zip(B, B[1:]): s.face([(a[0], -3.16, a[1]), (b[0], -3.16, b[1]), (b[0], -3.11, b[1]), (a[0], -3.11, a[1])], 'jamb')
    m = s.mirrored().weld(); assert not s.open, s.open[:6]
    return m


add('cab', cab(), 'paint:2')
pair('drip_rail', loft([[(x, y, z) for x, z in ((X(e) - .01, e - .025), (X(e) + .03, e - .025), (X(e) + .03, e + .003), (X(e) - .01, e + .003))] for y in (-3.18, -.22, .52) for e in [eave(y)]]), 'paint:1')


# ---------------------------------------------------------------- doors: slabs a finger proud of the wall, dark gap all round
def slab(P, at, window=None, thick=.055, out=.012, fold=True):
    P = inset(P, .016); s = Soup(); A = lambda u, v, d: at(u, v, d - out)
    Q = [q for q in ((clip(P, F, True), clip(P, F, False)) if fold else (P,)) if len(q) > 2]
    for j, q in enumerate(Q):
        s.panel(A, q, hole=window if j == 0 else None, group=j).face([at(*p, thick - out) for p in q], 'cabin')
    n = sorted({(round(p[0], 6), round(p[1], 6)) for q in Q for p in q if abs(p[1] - F) < 1e-6}) if fold else []
    for a, b in zip(P, P[1:] + P[:1]): s.face([A(*a, 0), A(*b, 0), at(*b, thick - out), at(*a, thick - out)] if not any(min(a[1], b[1]) < F < max(a[1], b[1]) for _ in n) else
                                             [A(*a, 0), A(a[0] + (b[0] - a[0]) * (F - a[1]) / (b[1] - a[1]), F, 0), A(*b, 0), at(*b, thick - out), at(a[0] + (b[0] - a[0]) * (F - a[1]) / (b[1] - a[1]), F, thick - out), at(*a, thick - out)], 'edge')
    m = s.weld(); assert not s.open, s.open[:4]
    return m


def drop(P): return [p for p in P if p[1] != F]                            # the corner on the fold is put back by clip()
def on_side(y0, y1, z0, z1, h, off=0, tag=''):
    """Low plate lying on the starboard wall."""
    P = [(y0, z0), (y1, z0), (y1, z1), (y0, z1)]; Q = [(y0 + .012, z0 + .012), (y1 - .012, z0 + .012), (y1 - .012, z1 - .012), (y0 + .012, z1 - .012)]
    return loft([[side(*p, .01 - off) for p in P], [side(*p, -off - h * .4) for p in P], [side(*p, -off - h) for p in Q]], tag)
def port(y, z, off=0): return on_side(y - .085, y + .085, z - .135, z + .135, .022, off)      # gun port cover
def handle(y, z): return on_side(y - .02, y + .02, z - .10, z + .10, .05, .012)


pair('door_side_slab', slab(drop(SIDE_DOOR), side, [(-.98, 1.57), (-.34, 1.57), (-.34, 1.96), (-.98, 1.96)]), 'paint:2', 'door_side')
pair('door_side_port', port(-.66, 1.37, .012), 'paint:1', 'door_side'); pair('door_side_handle', handle(-1.0, 1.33), 'dark:1', 'door_side')
pair('door_front_slab', slab(drop(FRONT_DOOR), side, [(.11, 1.57), (.76, 1.57), (.76, 1.71), (.52, 1.96), (.11, 1.96)]), 'paint:2', 'door_front')
pair('door_front_handle', handle(.14, 1.33), 'dark:1', 'door_front')
hinge = lambda y: M().add(on_side(y - .055, y + .055, .80, .96, .035)).add(on_side(y - .055, y + .055, 1.90, 2.05, .035))
pair('hinge_side', hinge(-.215), 'paint:1'); pair('hinge_front', M().add(on_side(.80, .91, .80, .96, .035)), 'paint:1')
back = lambda x, z, d: (x, -3.175 + d, z)
pair('door_back_slab', slab([(.0, .90), (.65, .90), (.65, 2.26), (.0, 2.26)], back, [(.13, 1.89), (.54, 1.89), (.54, 2.13), (.13, 2.13)], thick=.05, out=0, fold=False), 'paint:2', 'door_back')
pair('door_back_port', box(.24, .41, -3.20, -3.17, 1.56, 1.82), 'paint:1', 'door_back')
add('door_back_handle', box(-.15, -.11, -3.23, -3.17, 1.29, 1.49), 'dark:1', 'door_back_l')
pair('hinge_back', box(.62, .73, -3.205, -3.15, .98, 1.13).add(box(.62, .73, -3.205, -3.15, 2.05, 2.20)), 'paint:1')
def tray(y0, y1, z0, z1):
    """Window of its own: a low frame with sunken glass."""
    m = prism([(y0, z0), (y1, z0), (y1, z1), (y0, z1)], 'x', 0, 1)
    for v in m.V: v[0] = X(v[2]) + (.03 if v[0] > .5 else -.05)
    return recess(m, facing(m, (1, 0, 0)), .025, .024)
pair('window_back', tray(-3.04, -2.39, 1.87, 2.15), 'paint:2'); pair('window_mid', tray(-1.89, -1.26, 1.87, 2.15), 'paint:2')
pair('port_side', port(-2.70, 1.69).add(port(-1.57, 1.69)).add(port(-2.14, 1.98)), 'paint:1')


# ---------------------------------------------------------------- roof
def on_roof(x0, x1, y0, y1, h, tag=''): return prism([(x0, zr(x0) - .01), (x1, zr(x1) - .01), (x1, zr(x1) + h), (x0, zr(x0) + h)], 'y', y0, y1, tag)
g = M()
for q in (on_roof(.88, 1.05, -2.80, -.02, .006), on_roof(-1.05, -.88, -2.80, -.02, .006), on_roof(.26, .61, -3.06, -1.40, .006), on_roof(-.61, -.26, -3.06, -1.40, .006), on_roof(-.70, .70, -.44, -.11, .006), on_roof(.70, .88, -.44, -.11, .006), on_roof(-.88, -.70, -.44, -.11, .006)): g.add(q.outward())
add('roof_grip', g, 'grip:0')
r = .02; rail = M()
for a, b in (((1.145, .16, 2.29), (1.145, .08, 2.375)), ((1.145, .08, 2.375), (1.145, -2.74, 2.375)), ((1.145, -2.74, 2.375), (1.145, -2.82, 2.29)), *(((1.145, y, 2.27), (1.145, y, 2.36)) for y in (-.55, -1.32, -2.09))): rail.add(rod(a, b, r, 4))
pair('roof_rail', rail, 'paint:1')
rail = M()
for a, b in (((-.66, -3.08, 2.37), (-.60, -3.08, 2.47)), ((-.60, -3.08, 2.47), (.60, -3.08, 2.47)), ((.60, -3.08, 2.47), (.66, -3.08, 2.37)), ((-.21, -3.08, 2.37), (-.21, -3.08, 2.46)), ((.21, -3.08, 2.37), (.21, -3.08, 2.46))): rail.add(rod(a, b, r, 4))
add('roof_rail_back', rail, 'paint:1')


def drum(R, k, y1, z0, z1, tag=''):
    """Round at the back, tapering to a flat front: the plan of the hatch ring."""
    c = -.85; P = [(R * math.cos(t), c + R * math.sin(t)) for t in (math.radians(20 - 220 * i / 11) for i in range(12))]
    return prism([(k, y1), *P, (-k, y1)], 'z', z0, z1, tag)
add('turret_neck', tube((0, -.85, 2.37), (0, -.85, 2.435), [(0, .50), (1, .50)], 16), 'paint:0', 'turret')
c = -.85; P = [(.63 * math.cos(t), c + .63 * math.sin(t)) for t in (math.radians(40 - 20 * i) for i in range(5))]
add('turret_plate', prism([(.38, -.13), *P, (.37, -1.54), (-.37, -1.54), *[(-x, y) for x, y in P[::-1]], (-.38, -.13)], 'z', 2.43, 2.448), 'paint:2', 'turret')
wall = drum(.525, .33, -.27, 2.445, 2.585); recess(wall, facing(wall, (0, 0, 1)), .04, .12, wall='hole', floor='black')
add('turret_wall', wall, 'paint:2', 'turret')
add('turret_lid', drum(.55, .35, -.25, 2.585, 2.605), 'paint:4', 'hatch'); add('turret_lid_pad', box(-.13, .13, -.96, -.60, 2.605, 2.635), 'paint:5', 'hatch')
h = M()
for a, b in (((.20, -1.22, 2.60), (.16, -1.22, 2.68)), ((.16, -1.22, 2.68), (-.16, -1.22, 2.68)), ((-.16, -1.22, 2.68), (-.20, -1.22, 2.60))): h.add(rod(a, b, .016, 4))
add('turret_lid_handle', h, 'paint:1', 'hatch')
add('turret_lid_hinge', box(.19, .33, -.45, -.31, 2.60, 2.625).add(box(-.33, -.19, -.45, -.31, 2.60, 2.625)), 'paint:1', 'hatch')
add('turret_guard', box(-.32, .32, -.19, -.17, 2.44, 2.53).add(box(.25, .31, -.22, -.17, 2.44, 2.65)).add(box(-.31, -.25, -.22, -.17, 2.44, 2.65)), 'paint:1', 'turret')
for end, y in (('front', .135), ('back', -2.965)):
    pair(f'spot_base_{end}', box(.79, 1.05, y - .135, y + .135, 2.30, 2.43, ch=.02), 'paint:3', kit='spots')
    pair(f'spot_foot_{end}', box(.86, .99, y - .07, y + .09, 2.43, 2.47), 'dark:1', f'spot_{end}', 'spots')
    lamp = prism([(y - .06, 2.47), (y + .09, 2.47), (y + .11, 2.50), (y + .11, 2.60), (y + .08, 2.615), (y - .06, 2.55)], 'x', .82, 1.03)
    pair(f'spot_lamp_{end}', lamp, 'dark:2', f'spot_{end}', 'spots'); pair(f'spot_lens_{end}', box(.845, 1.005, y + .10, y + .118, 2.51, 2.59), 'lamp:2', f'spot_{end}', 'spots')


# ---------------------------------------------------------------- engine bay, hood, front
bay = [(1.20, 1.05), (1.20, 2.33), (.62, 2.60)]; top = {1.05: 1.54, 2.33: 1.385, 2.60: 1.345}
P = bay + [(-x, y) for x, y in bay[::-1]]
add('engine_bay', loft([[(x, y, 1.22) for x, y in P], [(x, y, top[y]) for x, y in P]]), 'paint:1')
P = [(1.10, 2.26), (1.10, 2.375), (.62, 2.60)]; P += [(-x, y) for x, y in P[::-1]]
add('grille', prism(P, 'z', .90, 1.36, 'mesh'), 'dark:1')


def hood():
    s = Soup(); a, b, c, d, e = ws(0, 1.53), (1.24, 1.15, 1.55), (1.24, 2.35, 1.395), (.64, 2.66, 1.355), (0, 2.66, 1.355)
    p0, p1, p2, p3, q, f, f0 = (0, 1.55, 1.51), (1.04, 1.55, 1.51), (.80, 2.32, 1.50), (0, 2.32, 1.50), (1.09, 2.34, 1.40), (.66, 2.56, 1.365), (0, 2.56, 1.365)
    for P, t in (((a, b, p1, p0), 'top'), ((p0, p1, p2, p3), 'top'), ((b, c, q, p1), 'top'), ((p1, q, p2), 'top'), ((p2, q, f), 'slope'), ((p3, p2, f, f0), 'slope'), ((q, c, d, f), 'slope'), ((f, d, e, f0), 'slope')): s.face(P, '', t)
    lo = lambda p: (p[0], p[1], p[2] - .035)
    for u, w in ((a, b), (b, c), (c, d), (d, e)): s.face((u, w, lo(w), lo(u)), 'lip')
    s.face((lo(a), lo(b), lo(c)), 'lip').face((lo(a), lo(c), lo(d)), 'lip').face((lo(a), lo(d), lo(e)), 'lip')
    m = s.mirrored().weld(); assert not s.open, s.open[:4]
    return m


add('hood', hood(), 'paint:2')
def sec(yb, xb, zb, yt, xt, zt): return [(-xb, yb, zb), (xb, yb, zb), (xt, yt, zt), (-xt, yt, zt)]
bulge = loft([sec(1.55, .79, 1.48, 1.65, .72, 1.65), sec(2.06, .66, 1.48, 2.06, .585, 1.62), sec(2.43, .55, 1.40, 2.43, .50, 1.535)])
recess(bulge, facing(bulge, (0, 1, 0)), [.02, .02, .02, .02], .08, wall='hole', floor='black')
add('hood_bulge', bulge, 'paint:3')
s = M()
for k in range(4):                                                            # armoured slats over the lamps and radiator
    z = .985 + k * .095
    for sd in (1, -1):
        q = prism([(1.13, 2.355), (1.13, 2.385), (.42, 2.715 - .02), (.42, 2.66)], 'z', z, z + .042); s.add((q if sd > 0 else q.mirror()).outward())
add('grille_slats', s, 'paint:2')
def on_corner(x, z, R, t0, t1, n=8, tag=''):
    d = np.array((.424, .906, 0)); p = np.array((x, 2.60 - (x - .62) * .469, z)); return tube(p + d * t0, p + d * t1, [(0, R), (1, R)], n, tag)
pair('headlight', on_corner(1.00, 1.205, .078, -.02, .062), 'lamp:2'); pair('headlight_amber', on_corner(.88, 1.07, .06, -.02, .058), 'lamp:1')
add('grille_plate', prism([(2.58, .93), (2.86, .93), (2.86, 1.05), (2.76, 1.30), (2.58, 1.30)], 'x', -.17, .17), 'paint:3')
pair('grille_cheek', prism([(2.58, .93), (2.80, .93), (2.80, 1.05), (2.72, 1.20), (2.58, 1.20)], 'x', .17, .43).add(prism([(2.58, 1.28), (2.74, 1.28), (2.73, 1.31), (2.58, 1.31)], 'x', .17, .43)), 'paint:2')
half = lambda z, *p: [(x, y, z) for x, y in p] + [(-x, y, z) for x, y in p[::-1]]
add('bumper', loft([half(.48, (.80, 2.30), (.80, 2.52), (.62, 2.62), (.45, 2.68)), half(.65, (.98, 2.24), (.98, 2.50), (.70, 2.68), (.57, 2.85)), half(.79, (1.14, 2.22), (1.14, 2.45), (.72, 2.70), (.57, 2.87)), half(.95, (1.29, 2.22), (1.30, 2.40), (.72, 2.70), (.57, 2.87))]), 'paint:1')
pair('fender_tip', prism([(1.02, 2.26), (1.36, 2.26), (1.36, 2.36), (1.10, 2.50), (1.02, 2.50)], 'z', .93, 1.02), 'paint:2')
pair('fog_lamp', tube((.915, 2.50, .81), (.955, 2.60, .81), [(0, .075), (1, .075)], 8), 'lamp:2')
pair('bumper_pad', box(.235, .385, 2.84, 2.985, .68, .90), 'dark:1')
pair('bumper_vent', prism([(2.60, .50), (2.73, .50), (2.79, .575), (2.60, .575)], 'x', .10, .52), 'dark:1')
pair('tow_ring', ring((.545, 2.86, 1.05), 'x', .085, .045, .04, 8), 'paint:4')
add('ram_socket', box(-.09, .09, 2.80, 2.94, .55, .74), 'paint:0', kit='ram'); add('ram_plate', prism([(-.09, .45), (.09, .45), (.175, .54), (.175, .70), (.07, .81), (-.07, .81), (-.175, .70), (-.175, .54)], 'y', 2.93, 2.955), 'paint:3', kit='ram')


# ---------------------------------------------------------------- wheel arches
def off_path(P, d, z0, z1):
    """Open polyline moved towards the wheel, its ends cut at the heights z0 and z1."""
    P = [np.array(p, float) for p in P]; L = []
    for a, b in zip(P, P[1:]): t = (b - a) / np.linalg.norm(b - a); L.append((a + np.array((t[1], -t[0])) * d, t))
    hit = lambda a, t, b, e: a + t * np.linalg.solve(np.array([t, -e]).T, b - a)[0]; H = np.array((1., 0))
    return [hit(*L[0], np.array((0, z0)), H), *(hit(*p, *q) for p, q in zip(L, L[1:])), hit(*L[-1], np.array((0, z1)), H)]


def arch(P, w):
    z0, z1 = P[0][1], P[-1][1]; C, N = off_path(P, .075, z0, z1), off_path(P, w, z0, z1)
    m = loft([[(1.16, *o), (1.37, *c), (1.37, *n), (.96, *n)] for o, c, n in zip(P, C, N)])
    m.F = [(f, 'under' if m.S.get(i) in ((2,), (3,)) else t) for i, (f, t) in enumerate(m.F)]
    m.S = {i: ((g[0], i // 4 == 1) if g[0] == 0 else g) for i, g in m.S.items() if g[0] < 2}            # the flat top of the flare is a strip of its own
    return m
pair('arch_back', arch([(-2.38, .55), (-2.00, 1.335), (-1.18, 1.315), (-.80, .55)], .18), 'paint:3')
pair('arch_front', arch([(.88, .55), (1.26, 1.35), (2.13, 1.28), (2.36, .93)], .17), 'paint:3')
pair('turn_signal', tube((1.36, 2.17, 1.10), (1.385, 2.17, 1.10), [(0, .085), (1, .075)], 8, squash=(.5, 1)), 'lamp:1')
pair('mudflap', box(.97, 1.33, -2.44, -2.41, .30, .72), 'dark:1')

# ---------------------------------------------------------------- mirrors
pair('mirror_mount', prism([(.86, 1.42), (1.10, 1.42), (1.05, 1.56), (.94, 1.70), (.90, 1.70)], 'x', 1.18, 1.27), 'dark:1')
pair('mirror_arm', box(1.24, 1.55, .96, 1.00, 1.60, 1.635).add(box(1.24, 1.55, .96, 1.00, 1.47, 1.505)), 'dark:2')
pair('mirror_head', box(1.49, 1.72, .84, .97, 1.46, 1.75, ch=.03).rot('z', -16, (1.6, .91, 0)), 'dark:2')
pair('mirror_glass', box(1.515, 1.695, .83, .85, 1.49, 1.70).rot('z', -16, (1.6, .91, 0)), 'lamp:2')

# ---------------------------------------------------------------- warning lights (kit): bars over the windscreen, pods on the sides, back and grille
def brow(x, off, z): return (x, .72 - .235 * x + off, z)
for sd, tone in ((1, 'blue:0'), (-1, 'lamp:0')):
    q = loft([[brow(x, o, z) for o, z in ((-.13, 2.37), (-.13, 2.395), (-.005, 2.395), (-.005, 2.27), (-.05, 2.27))] for x in (.03, .70)]); k = 'r' if sd > 0 else 'l'
    add(f'lightbar_{k}', q if sd > 0 else q.mirror(), 'paint:3', kit='lights')
    q = M()
    for i in range(4): a = .045 + i * .163; q.add(loft([[brow(x, o, z) for o, z in ((-.01, 2.29), (-.01, 2.365), (.022, 2.355), (.022, 2.30))] for x in (a, a + .145)]).outward())
    add(f'lightbar_lens_{k}', q if sd > 0 else q.mirror(), tone, kit='lights')
    for name, y0, order in (('front', -.565, 1), ('back', -2.31, -1)):
        lens = [on_side(y0 + .012 + i * .165, y0 + .165 + i * .165, 2.155, 2.225, .045) for i in (0, 1)]; colour, white = lens[::-order]
        flip = lambda m: m if sd > 0 else m.mirror()
        add(f'pod_{name}_{k}', flip(on_side(y0, y0 + .342, 2.14, 2.24, .035)), 'dark:1', kit='lights')
        add(f'pod_{name}_lens_{k}', flip(colour), 'blue:0' if name == 'front' else 'lamp:0', kit='lights')
        add(f'pod_{name}_white_{k}', flip(white), 'lamp:2', kit='lights')
    flip = lambda m: m if sd > 0 else m.mirror()
    add(f'back_flash_case_{k}', flip(box(.49, .66, -3.24, -3.15, 2.31, 2.395)), 'dark:1', kit='lights'); add(f'back_flash_{k}', flip(box(.505, .645, -3.255, -3.23, 2.325, 2.38)), 'blue:0' if sd > 0 else 'lamp:0', kit='lights')
    add(f'grille_flash_{k}', flip(box(.22, .39, 2.70, 2.765, 1.205, 1.275)), tone, kit='lights')
add('stop_bar', box(-.22, .22, -3.20, -3.15, 2.305, 2.34), 'lamp:0')
pair('tail_red', tube((1.01, -3.15, 1.18), (1.01, -3.185, 1.18), [(0, .075), (1, .07)], 8), 'lamp:0'); pair('tail_white', tube((.82, -3.15, 1.18), (.82, -3.185, 1.18), [(0, .075), (1, .07)], 8), 'lamp:2')
pair('tow_hook', box(.91, .97, -3.21, -3.11, .62, .80), 'dark:1')

# ---------------------------------------------------------------- running boards (kit), ram extension poles on the port side (kit), handrail
def treads(P, n, axis):
    """Bare aluminium planks over a frame."""
    m = M(); x0, x1, y0, y1 = P; w = (x1 - x0 if axis == 'y' else y1 - y0) / n
    for i in range(n):
        a, b = (x0 if axis == 'y' else y0) + i * w + .01, (x0 if axis == 'y' else y0) + (i + 1) * w - .01
        m.add(box(a, b, y0, y1, .58, .595).outward() if axis == 'y' else box(x0, x1, a, b, .58, .595).outward())
    return m
pair('step_frame', box(1.05, 1.47, -.80, .86, .55, .58), 'paint:0', kit='steps'); pair('step_tread', treads((1.13, 1.465, -.73, .78), 3, 'y'), 'metal:0', kit='steps')
pair('step_corner_frame', prism([(1.05, -2.39), (1.47, -2.39), (1.47, -3.30), (1.31, -3.48), (1.05, -3.48)], 'z', .55, .58), 'paint:0', kit='steps')
pair('step_corner_tread', treads((1.13, 1.465, -3.28, -2.41), 3, 'y'), 'metal:0', kit='steps')
add('step_back_frame', box(-1.05, 1.05, -3.48, -3.10, .55, .58), 'paint:0', kit='steps'); add('step_back_tread', treads((-1.17, 1.17, -3.475, -3.19), 3, 'x'), 'metal:0', kit='steps')
p = M()
for z in (1.41, 1.54): p.add(box(-1.335, -1.245, -3.12, -1.16, z - .04, z + .045).outward())
add('ram_poles', p, 'paint:3', kit='poles')
p = M()
for y in (-1.41, -2.92): p.add(box(-1.36, -1.19, y - .025, y + .025, 1.33, 1.62).outward())
add('ram_pole_clamps', p, 'dark:4', kit='poles')
h = M()
for a, b in (((1.20, -2.33, 1.51), (1.27, -2.29, 1.53)), ((1.27, -2.29, 1.53), (1.27, -1.97, 1.53)), ((1.27, -1.97, 1.53), (1.20, -1.93, 1.51))): h.add(rod(a, b, .015, 4))
add('side_handrail', h, 'paint:1')
add('fuel_door', on_side(-2.88, -2.70, 1.06, 1.20, .012).mirror(), 'paint:1')

# ---------------------------------------------------------------- running gear
def wheel(y, seg=16):
    m = tube((1.051, y, HUB), (1.407, y, HUB), [(0, .40), (.10, .485), (.27, .513), (.73, .513), (.90, .485), (1, .40)], seg, 'tire')
    k = facing(m, (1, 0, 0)); recess(m, k, .07, .045, wall='rim', floor='disc'); m.S = {}
    return m
for a, y in AXLE.items():
    pair(f'tyre_{a}', wheel(y), 'dark:2', f'wheel_{a}')
    pair(f'hub_{a}', tube((1.30, y, HUB), (1.395, y, HUB), [(0, .19), (.55, .17), (1, .10)], 8, 'hub'), 'paint:3', f'wheel_{a}')
    add(f'axle_{a}', tube((-1.06, y, HUB), (1.06, y, HUB), [(0, .08), (1, .08)], 8), 'dark:1'); add(f'diff_{a}', tube((0, y - .20, HUB - .06), (0, y + .20, HUB - .06), [(0, .12), (.25, .19), (.75, .19), (1, .12)], 8), 'dark:2')
    pair(f'spring_{a}', box(.60, .80, y - .10, y + .10, .36, .62), 'dark:1')
add('skid_tray', prism([(-.50, .56), (.50, .56), (.36, .40), (-.36, .40)], 'y', -1.25, 1.10), 'paint:0')
pair('frame_rail', box(.60, .72, -3.00, 2.40, .44, .60), 'dark:1'); add('tank', box(-.55, .55, -2.85, -2.42, .40, .56), 'dark:2'); add('front_floor', box(-.88, .88, 1.10, 2.45, .60, 1.24), 'dark:0')
pair('seat', box(.27, .88, .02, .62, .74, 1.08).add(box(.27, .88, -.14, .02, .86, 1.84)), 'dark:3'); add('console', box(-.18, .18, -.25, .90, .74, 1.09), 'dark:2')
add('dash', box(-1.08, 1.08, .74, .91, 1.10, 1.56), 'dark:2')
