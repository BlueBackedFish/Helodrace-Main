"""Oshkosh M1240A1 M-ATV in US fit, authored by hand. Proportions were read off sections of the reference model after bringing it to the published wheelbase
and width; the US fittings (OGPK, jammer aerials, spare wheel, front mirrors) come from the photographs listed in README.md. No reference vertex is copied.
Metres, +X starboard, +Y nose, +Z up, origin on the ground midway between the axles. add(name, mesh, node, tone): node = moving group."""
import math
import numpy as np
from geom import M, Soup, loft, prism, box, tube, rod, ring, recess, facing, inset, clip

PARTS = []
AXLE = {'front': 1.965, 'back': -1.965}; HUB = .585; RING = -.38            # wheelbase 3.93 m; RING = y of the turret axis
PIVOT = {'hull': (0, 0, 0), 'turret': (0, RING, 2.60), 'gun': (0, RING + .56, 2.98), 'crows_mount': (0, .10, 2.70), 'hood': (0, 2.93, 1.17)}
PARENT = {'gun': 'turret'}                                                # every other node hangs from the root; gun = pintle, crows_mount = foot of the CROWS; both empty on purpose
for k, s in (('l', -1), ('r', 1)):
    PIVOT[f'door_front_{k}'] = (s * .88, .66, 1.8); PIVOT[f'door_back_{k}'] = (s * .88, -1.0, 1.8)
    PIVOT[f'steer_{k}'] = (s * .84, AXLE['front'], HUB)
    for a, y in AXLE.items(): PIVOT[f'wheel_{a}_{k}'] = (s * 1.04, y, HUB)
    PARENT[f'wheel_front_{k}'] = f'steer_{k}'


def add(name, m, tone, node='hull', kit=None):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node, kit=kit))


def pair(name, m, tone, node='hull', kit=None):
    """m is the starboard (+X) part."""
    one = node in PIVOT
    add(name + '_r', m, tone, node if one else node + '_r', kit)
    add(name + '_l', m.mirror(), tone, node if one else node + '_l', kit)


def both(m): return m.copy().outward().add(m.mirror().outward())
def join(*ms):
    o = M()
    for m in ms: o.add(m.outward())
    return o


# ---------------------------------------------------------------- cab: one armoured shell with real door openings and an inside
F = 1.95                                                                  # the side walls lean in above F
def X(z): return .88 if z <= F else .88 - .09 * (z - F) / .47
def side(y, z, d=0): return (X(z) - d, y, z)
def eave(y): return 2.42 if y < -.05 else 2.42 - .08 * (y + .05) / .70
def ws(x, z): return (x, 2.99 - z, z)                                     # windscreen plane, 45 degrees

FRONT = [(-.10, 1.30), (-.19, F), (-.14, 2.32), (.34, 2.32), (.66, 2.04), (.66, F), (.66, 1.30)]
REAR = [(-.90, 1.36), (-1.0, 1.50), (-1.0, F), (-1.0, 2.26), (-.93, 2.33), (-.46, 2.33), (-.339, F), (-.25, 1.67), (-.355, 1.32)]


def cab():
    s = Soup()
    for P in ([(-1.19, F), (-1.0, F), (-1.0, 2.26), (-.93, 2.33), (-.93, 2.42), (-1.19, 2.42)], [(-.93, 2.33), (-.46, 2.33), (-.46, 2.42), (-.93, 2.42)],
              [(-.339, F), (-.19, F), (-.14, 2.32), (-.14, 2.42), (-.46, 2.42), (-.46, 2.33)], [(-.14, 2.32), (.34, 2.32), (.34, eave(.34)), (-.05, 2.42), (-.14, 2.42)],
              [(.34, 2.32), (.66, 2.04), (.66, F), (1.04, F), (.65, 2.34), (.34, eave(.34))]): s.panel(side, P, group='up')
    for P in ([(-1.19, 1.18), (-.90, 1.36), (-1.0, 1.50), (-1.0, F), (-1.19, F)], [(-1.19, 1.18), (1.07, 1.18), (.66, 1.30), (-.10, 1.30), (-.355, 1.32), (-.90, 1.36)],
              [(-.355, 1.32), (-.10, 1.30), (-.25, 1.67)], [(-.25, 1.67), (-.10, 1.30), (-.19, F), (-.339, F)], [(.66, 1.30), (1.07, 1.18), (1.07, 1.92), (1.04, F), (.66, F)]): s.panel(side, P, group='low')
    # roof: flat, falling to the windscreen in front, with a chamfer along each side
    e = side(.65, 2.34)
    s.face([(0, -1.19, 2.58), (.64, -1.19, 2.58), (.64, -.05, 2.58), (0, -.05, 2.58)], group='roof').face([(0, -.05, 2.58), (.64, -.05, 2.58), (.64, .53, 2.46), (0, .53, 2.46)], group='roof')
    s.face([(.64, -1.19, 2.58), side(-1.19, 2.42), side(-.05, 2.42), (.64, -.05, 2.58)], group='eave').face([(.64, -.05, 2.58), side(-.05, 2.42), e, (.64, .53, 2.46)], group='eave')
    g = [(0, 1.92), (.88, 1.92), (.88, F), (X(2.34), 2.34), (.64, 2.46), (0, 2.46)]
    at = lambda x, z, d: tuple(np.array(ws(x, z)) - np.array((0, .707, .707)) * d)
    s.panel(at, g, hole=[(.20, 1.99), (.72, 1.99), (.72, 2.30), (.66, 2.36), (.09, 2.36), (.09, 2.10)], group='screen')
    # back, front and bottom
    s.face([(0, -1.19, 1.18), side(-1.19, 1.18), side(-1.19, F), side(-1.19, 2.42), (.64, -1.19, 2.58), (0, -1.19, 2.58)])
    s.face([(0, 1.07, 1.18), side(1.07, 1.18), side(1.07, 1.92), (0, 1.07, 1.92)], 'well').face([(0, -1.19, 1.18), side(-1.19, 1.18), side(1.07, 1.18), (0, 1.07, 1.18)], 'well')
    # cabin
    i = .74; I = lambda y, z: (i, y, z)
    for P in ([(-1.13, 1.22), (-.90, 1.36), (-1.0, 1.50), (-1.0, 2.26), (-.93, 2.33), (-.93, 2.40), (-1.13, 2.40)], [(-.93, 2.33), (-.46, 2.33), (-.46, 2.40), (-.93, 2.40)], [(-.355, 1.32), (-.10, 1.30), (-.25, 1.67)],
              [(-.25, 1.67), (-.10, 1.30), (-.19, F), (-.339, F)], [(-.339, F), (-.19, F), (-.14, 2.32), (-.14, 2.40), (-.46, 2.40), (-.46, 2.33)], [(-.14, 2.32), (.34, 2.32), (.34, 2.40), (-.14, 2.40)],
              [(.34, 2.32), (.66, 2.04), (.66, 1.30), (1.0, 1.22), (1.0, 1.92), (.52, 2.40), (.34, 2.40)], [(-1.13, 1.22), (1.0, 1.22), (.66, 1.30), (-.10, 1.30), (-.355, 1.32), (-.90, 1.36)]): s.face([I(*p) for p in P], 'cabin')
    C = [(-1.13, 1.22), (1.0, 1.22), (1.0, 1.92), (.52, 2.40), (-1.13, 2.40)]
    for (a, b), t in zip(zip(C, C[1:] + C[:1]), ('floor', *['cabin'] * 4)): s.face([I(*a), I(*b), (0, *b), (0, *a)], t)
    for D in (REAR, FRONT):
        for a, b in zip(D, D[1:] + D[:1]): s.face([side(*a), side(*b), I(*b), I(*a)], 'jamb')
    m = s.mirrored().weld(); assert not s.open, s.open[:6]
    return m


add('cab', cab(), 'paint:2')
pair('screen_frame', join(rod(ws(.0, 1.955), ws(.86, 1.955), .018, 4)), 'paint:1')


def slab(P, at, window, thick=.055, out=.012):
    """Door: a plate a finger proud of the wall, folded at F, with a dark gap all round."""
    P = inset([p for p in P if p[1] != F], .016); s = Soup(); A = lambda u, v, d: at(u, v, d - out)
    for j, q in enumerate((clip(P, F, True), clip(P, F, False))): s.panel(A, q, hole=window if j == 0 else None, group=j).face([at(*p, thick - out) for p in q], 'cabin')
    for a, b in zip(P, P[1:] + P[:1]):
        k = [(a[0] + (b[0] - a[0]) * (F - a[1]) / (b[1] - a[1]), F)] if min(a[1], b[1]) < F < max(a[1], b[1]) else []; Q = [a, *k, b]
        s.face([A(*p, 0) for p in Q] + [at(*p, thick - out) for p in Q[::-1]], 'edge')
    m = s.weld(); assert not s.open, s.open[:4]
    return m


def on_side(y0, y1, z0, z1, h, off=0, tag=''):
    """Low plate lying on the starboard wall."""
    P = [(y0, z0), (y1, z0), (y1, z1), (y0, z1)]; Q = inset(P, .012)
    return loft([[side(*p, .01 - off) for p in P], [side(*p, -off - h * .4) for p in P], [side(*p, -off - h) for p in Q]], tag)


pair('door_front_slab', slab(FRONT, side, [(-.06, 2.09), (.56, 1.985), (.56, 2.06), (.31, 2.28), (-.06, 2.28)]), 'paint:2', 'door_front')
pair('door_back_slab', slab(REAR, side, [(-.90, 2.12), (-.52, 2.05), (-.52, 2.27), (-.90, 2.27)]), 'paint:2', 'door_back')
pair('door_front_handle', on_side(-.05, .17, 1.62, 1.66, .045, .012), 'dark:1', 'door_front'); pair('door_back_handle', on_side(-.55, -.33, 1.61, 1.65, .045, .012), 'dark:1', 'door_back')
pair('hinge_front', join(on_side(.62, .74, 1.38, 1.49, .035), on_side(.62, .74, 1.85, 1.94, .035)), 'paint:1'); pair('hinge_back', join(on_side(-1.09, -.96, 1.60, 1.71, .035), on_side(-1.09, -.96, 2.02, 2.12, .035)), 'paint:1')
pair('seat', join(box(.20, .70, -.12, .42, 1.23, 1.55), box(.20, .70, -.26, -.12, 1.35, 2.08), box(.20, .70, -.96, -.44, 1.23, 1.55), box(.20, .70, -1.10, -.96, 1.35, 2.08)), 'dark:3')
add('dash', box(-.72, .72, .74, .98, 1.45, 1.90), 'dark:2'); add('gunner_stand', box(-.16, .16, -.56, -.18, 1.23, 1.40), 'dark:2')

# ---------------------------------------------------------------- lower hull, side steps, exhaust
V = [(.80, 1.19), (.78, 1.03), (.58, .89), (.48, .68), (.28, .55)]; V += [(-x, z) for x, z in V[::-1]]
at = lambda y, k: [(x, y + k * (1.19 - z), z) for x, z in V]
belly = loft([at(-1.13, .25), at(1.20, -.10)]); belly.S = {}
add('belly', belly, 'paint:0')
pair('sill', prism([(.78, 1.16), (.88, 1.18), (.86, 1.08), (.79, 1.03)], 'y', -1.12, 1.02), 'paint:1')
pair('step_upper', box(.80, .97, -.78, .74, .93, .97), 'paint:2'); pair('step_lower', box(.93, 1.08, -.64, .60, .56, .60), 'paint:2')
r = .017; q = M()
for y, y2 in ((-.76, -.60), (-.24, -.24), (.22, .22), (.72, .56)): q.add(rod((.95, y, .94), (1.04, y2, .59), r, 4).outward())
pair('step_struts', q, 'paint:1')
add('exhaust', join(tube((.69, .92, .67), (.69, -.86, .67), [(0, .05), (1, .05)], 8), tube((.69, -.84, .68), (.84, -1.08, .60), [(0, .05), (1, .055)], 8)), 'dark:2')

# ---------------------------------------------------------------- hood and front wings: one piece, latched at its back edge
CREASE = lambda y: .80 - .10 * (y - 1.30) / 1.73
TOP = [(1.30, 1.905), (1.65, 1.905), (2.00, 1.86), (2.40, 1.765), (2.80, 1.645), (3.03, 1.555)]
FIN = [(1.30, 1.17), (1.53, 1.50), (1.77, 1.70), (2.02, 1.765), (2.40, 1.715), (2.80, 1.60), (2.94, 1.555)]          # wing seen from the side


def wing(y): return float(np.interp(y, *zip(*FIN)))
def hood():
    s = Soup(); lo = 1.46
    for (a, za), (b, zb) in zip(TOP, TOP[1:]):
        s.face([(0, a, za), (CREASE(a), a, za), (CREASE(b), b, zb), (0, b, zb)], group='top')
        s.face([(CREASE(a), a, za), (CREASE(b), b, zb), (CREASE(b) + .05, b, lo), (CREASE(a) + .05, a, lo)], 'flank', group='flank').face([(CREASE(a) + .05, a, lo), (CREASE(b) + .05, b, lo), (0, b, lo), (0, a, lo)], 'under')
    for (y, z), t in ((TOP[0], 'under'), (TOP[-1], '')): s.face([(0, y, z), (CREASE(y), y, z), (CREASE(y) + .05, y, lo), (0, y, lo)], t)
    m = s.mirrored().weld(); assert not s.open, s.open[:4]
    return m


add('hood_panel', hood(), 'paint:2', 'hood')


def fender():
    R = []
    for i, (y, z) in enumerate(FIN):
        w = {5: .02, 6: .10}.get(i, 0); a, b = FIN[max(0, i - 1)], FIN[min(len(FIN) - 1, i + 1)]; t = np.array((b[0] - a[0], b[1] - a[1])); t /= np.linalg.norm(t); n = np.array((-t[1], t[0]))        # n points away from the wheel
        P = lambda x, d: (x, y + n[0] * d, z + n[1] * d); R.append([P(.72, 0), P(1.05 - w, -.005), P(1.14 - w, -.09), P(1.12 - w, -.11), P(1.03 - w, -.045), P(.72, -.045)])
    m = loft(R); m.F = [(f, 'under' if m.S.get(i) in ((2,), (3,), (4,), (5,)) else 'lip' if m.S.get(i) == (1,) else t) for i, (f, t) in enumerate(m.F)]; m.S = {i: g for i, g in m.S.items() if g[0] < 2}
    return m


pair('wing', fender(), 'paint:3', 'hood')
half = lambda z, *p: [(x, y, z) for x, y in p] + [(-x, y, z) for x, y in p[::-1]]
add('nose', loft([half(1.15, (1.03, 2.62), (1.03, 2.80), (.88, 2.90), (.66, 2.965)), half(1.47, (1.03, 2.62), (1.03, 2.85), (.88, 2.95), (.66, 3.02)), half(1.56, (1.00, 2.62), (1.00, 2.87), (.86, 2.96), (.66, 3.03))]), 'paint:2', 'hood')
def nose_y(x, z): return float(np.interp(x, (0, .66, .88, 1.03), (2.965, 2.965, 2.90, 2.80))) + .055 * (z - 1.15) / .32
def plate(P, t=.012):
    """Thin plate lying on the nose; P = (x, z)."""
    return loft([[(x, nose_y(x, z) - .02, z) for x, z in P], [(x, nose_y(x, z) + t, z) for x, z in P]])
pair('grille', plate([(.17, 1.20), (.61, 1.20), (.64, 1.44), (.17, 1.44)]), 'dark:1', 'hood'); add('grille_mid', plate([(-.10, 1.20), (.10, 1.20), (.13, 1.44), (-.13, 1.44)]), 'dark:1', 'hood')
d = np.array((.28, .96, 0)); lamp = lambda x, z, R, t: (lambda p: tube(p - d * .03, p + d * t, [(0, R), (1, R)], 10))(np.array((x, nose_y(x, z), z)))
pair('headlight', lamp(.775, 1.30, .082, .03), 'lamp:2', 'hood'); pair('headlight_amber', lamp(.93, 1.42, .05, .03), 'lamp:1', 'hood')
pair('side_marker', box(1.00, 1.045, 2.68, 2.77, 1.28, 1.40), 'lamp:0', 'hood')
pair('hood_latch', prism([(1.30, 1.44), (1.34, 1.44), (1.44, 1.62), (1.40, 1.64)], 'x', .845, .90), 'dark:1')
# convex mirrors on long arms at the front corners
m = join(rod((.97, 2.72, 1.60), (1.16, 2.92, 1.86), .02, 4), rod((1.16, 2.92, 1.86), (1.22, 3.02, 1.86), .02, 4)); pair('front_mirror_arm', m, 'paint:1', 'hood')
q = loft([[(x, 3.00 + o, z) for x, z in P] for o, P in ((0, [(1.09, 1.80), (1.35, 1.80), (1.38, 1.96), (1.06, 1.96)]), (.09, [(1.12, 1.83), (1.32, 1.83), (1.34, 1.93), (1.10, 1.93)]))])
pair('front_mirror', q, 'paint:3', 'hood'); pair('front_mirror_glass', box(1.10, 1.34, 2.985, 3.002, 1.82, 1.94), 'lamp:2', 'hood')

# ---------------------------------------------------------------- cowl between hood and cab, driver's camera
add('cowl', loft([[(x, y, z) for x, z in ((.88, 1.18), (.88, 1.62), (.80, 1.90), (-.80, 1.90), (-.88, 1.62), (-.88, 1.18))] for y in (1.05, 1.29)]), 'paint:1')
pair('cowl_grille', box(.18, .74, 1.12, 1.26, 1.89, 1.912), 'mesh:0')
add('camera_mount', box(-.17, .17, 1.08, 1.27, 1.90, 1.965), 'paint:2'); add('camera', join(box(-.05, .05, 1.10, 1.20, 1.96, 2.06), box(-.075, .075, 1.06, 1.25, 2.06, 2.20)), 'dark:1')
add('engine_floor', box(-.76, .76, 1.28, 2.62, 1.05, 1.20), 'dark:0')
pair('engine_wall', box(.70, .74, 1.29, 2.61, 1.20, 1.45), 'dark:1'); add('engine', join(box(-.34, .34, 1.50, 2.44, 1.20, 1.44, ch=.05), box(-.62, -.42, 1.62, 2.02, 1.20, 1.40, ch=.03), box(-.60, .60, 2.50, 2.58, 1.20, 1.44)), 'dark:3')      # under the hood: inner walls, block, battery box, radiator

# ---------------------------------------------------------------- bumper
P = [(-1.05, 2.79), (-1.05, 2.92), (-.45, 3.04), (.45, 3.04), (1.05, 2.92), (1.05, 2.79)]
add('bumper', prism(P, 'z', .88, 1.07), 'paint:1')
add('bumper_plate', box(-.40, .40, 3.03, 3.075, .90, 1.05), 'dark:2'); add('towbar_eye', ring((0, 3.10, .97), 'z', .075, .035, .05, 8), 'dark:4')
pair('shackle', ring((.36, 3.12, .92), 'x', .085, .042, .045, 8), 'dark:4')
add('skid_front', prism([(1.15, .52), (2.30, .43), (2.46, .56), (2.40, .92), (1.15, .92)], 'x', -.25, .25), 'dark:1')
pair('frame_rail', box(.32, .44, -2.60, 2.82, .92, 1.17), 'dark:1')

# ---------------------------------------------------------------- cargo deck: floor, low walls, open frame above them
add('deck', box(-.78, .78, -2.56, -1.20, 1.18, 1.36), 'paint:0')
W = [(.78, 1.18), (.80, 1.20), (.88, 1.37), (.88, 1.83), (.76, 1.83), (.76, 1.35)]
pair('deck_wall', prism(W, 'y', -2.56, -1.20), 'paint:1'); add('deck_tail', box(-.78, .78, -2.58, -2.53, 1.18, 1.62), 'paint:1')
pair('deck_post_front', box(.86, 1.02, -1.33, -1.205, 1.40, 2.40), 'paint:1')
pair('deck_post_back', prism([(-2.58, 1.33), (-2.52, 1.33), (-2.40, 1.52), (-2.40, 2.40), (-2.58, 2.40)], 'x', .86, 1.03), 'paint:1')
pair('deck_rail', box(.84, 1.03, -2.58, -1.205, 2.38, 2.52), 'paint:2')
add('deck_beam', box(-.86, .86, -2.58, -2.48, 2.42, 2.52), 'paint:2')
add('stowage_box', prism([(-2.57, 1.96), (-2.68, 1.90), (-2.84, 2.08), (-2.84, 2.52), (-2.57, 2.52)], 'x', -1.02, -.58), 'paint:3')
pair('tail_lamp', tube((.95, -2.57, 1.46), (.95, -2.605, 1.46), [(0, .062), (1, .055)], 8), 'lamp:0'); pair('tail_lamp_small', box(.62, .74, -2.605, -2.57, 1.24, 1.30), 'lamp:0')
ARC = [(-2.52, 1.17), (-2.36, 1.42), (-2.14, 1.56), (-1.89, 1.60), (-1.64, 1.55), (-1.42, 1.43), (-1.25, 1.28)]


def flap():
    R = []
    for i, (y, z) in enumerate(ARC):
        a, b = ARC[max(0, i - 1)], ARC[min(len(ARC) - 1, i + 1)]; t = np.array((b[0] - a[0], b[1] - a[1])); t /= np.linalg.norm(t); n = np.array((-t[1], t[0]))
        P = lambda x, d: (x, y + n[0] * d, z + n[1] * d); R.append([P(.84, 0), P(1.22, 0), P(1.26, -.04), P(1.24, -.05), P(1.20, -.03), P(.84, -.03)])
    m = loft(R, 'rubber'); m.S = {}; return m
pair('back_wing', flap(), 'dark:2')
pair('mudflap', box(.70, 1.14, -2.72, -2.69, .44, 1.08), 'paint:0'); pair('mudflap_bracket', box(.68, 1.10, -2.72, -2.54, 1.08, 1.17), 'paint:1')
add('tail_beam', box(-.66, .66, -2.66, -2.55, .92, 1.17), 'dark:2'); add('pintle', join(box(-.10, .10, -2.80, -2.65, .98, 1.12)), 'dark:3'); pair('tail_shackle', ring((.40, -2.72, .97), 'x', .08, .04, .045, 8), 'dark:4')

# ---------------------------------------------------------------- lamps on the roof corners, side mirrors
for end, x, y, z in (('front', .70, .44, 2.44), ('back', .76, -1.10, 2.52)):
    k = 1 if end == 'front' else -1
    pair(f'work_light_{end}', join(box(x - .05, x + .05, y - .05, y + .05, z - .06, z + .06), box(x - .09, x + .09, y - .07, y + .07, z + .06, z + .19)), 'dark:1')
    pair(f'work_light_lens_{end}', box(x - .07, x + .07, y + .07 * k - .008, y + .07 * k + .008, z + .08, z + .17), 'lamp:2')
pair('mirror_mount', on_side(.80, .92, 1.72, 1.98, .05), 'paint:1')
pair('mirror_arm', join(rod((.90, .86, 1.93), (1.17, .80, 1.96), .016, 4), rod((.90, .86, 1.76), (1.17, .80, 1.79), .016, 4)), 'paint:1')
pair('mirror_head', box(1.05, 1.27, .74, .82, 1.80, 2.22, ch=.02).rot('z', -10, (1.16, .78, 0)), 'dark:2'); pair('mirror_glass', box(1.07, 1.25, .728, .742, 1.83, 2.18).rot('z', -10, (1.16, .78, 0)), 'lamp:2')

# ---------------------------------------------------------------- spare wheel, jammer aerials, radio whips (kits)
def tyre(c, axis, w, seg=16):
    """Tyre with a sunken disc on its outer (+axis) side."""
    a = np.array(c, float); u = np.array({'x': (1, 0, 0), 'y': (0, 1, 0)}[axis], float) * (1 if w > 0 else -1); w = abs(w)
    m = tube(a - u * w / 2, a + u * w / 2, [(0, .44), (.10, .555), (.25, HUB), (.75, HUB), (.90, .555), (1, .44)], seg, 'tire')
    recess(m, facing(m, u), .10, .06, wall='rim', floor='disc'); m.S = {}; return m


SPARE = (.15, -2.83, 1.92)
add('spare_tyre', tyre(SPARE, 'y', -.37), 'dark:2', kit='spare'); add('spare_hub', tube((.15, -2.94, 1.92), (.15, -3.005, 1.92), [(0, .17), (1, .13)], 8), 'dark:4', kit='spare')
add('spare_carrier', join(box(.05, .25, -2.66, -2.56, 1.16, 1.98), box(-.30, .60, -2.66, -2.58, 1.50, 1.60)), 'paint:1', kit='spare')
add('jammer_mast', tube((.93, -2.32, 2.70), (.93, -2.32, 3.74), [(0, .055), (1, .055)], 8, 'inside'), 'paint:4', kit='radios'); add('jammer_spring', tube((.93, -2.32, 2.51), (.93, -2.32, 2.71), [(0, .09), (.25, .09), (.3, .05), (1, .05)], 8), 'dark:2', kit='radios')
add('jammer_panel', box(.92, 1.22, 1.10, 1.22, 1.98, 2.58, ch=.012), 'paint:4', kit='radios'); add('jammer_bracket', join(box(.86, 1.10, 1.12, 1.20, 1.74, 1.80), box(1.02, 1.12, 1.12, 1.20, 1.78, 1.99)), 'dark:2', kit='radios')
WHIPS = ((-1.00, 1.16, 1.78, 2.6), (-.94, -2.32, 2.51, 2.3), (.93, -1.62, 2.51, 2.3))
q = join(*(tube((x, y, z), (x, y, z + .22), [(0, .055), (.35, .055), (.45, .03), (1, .03)], 6) for x, y, z, _ in WHIPS)); q.add(box(-1.06, -.86, 1.10, 1.22, 1.73, 1.785).outward())
add('whip_base', q, 'dark:2', kit='radios'); add('whips', join(*(rod((x, y, z + .2), (x, y, z + h), .011, 4) for x, y, z, h in WHIPS)), 'dark:2', kit='whips')

# ---------------------------------------------------------------- Objective Gunner Protection Kit: ring, flared wall open to the front, split gun shield
add('roof_ring', ring((0, RING, 2.565), 'z', .56, .47, .11, 16), 'paint:0'); add('roof_hatch', tube((0, RING, 2.55), (0, RING, 2.592), [(0, .475), (1, .475)], 16, 'black'), 'dark:0')
Z0, Z1 = 2.625, 3.14
WALL = [(.22, .50), (.50, .22), (.50, -.24), (.40, -.52), (-.40, -.52), (-.50, -.24), (-.50, .22), (-.22, .50)]                       # plan at the ring, from the front edge round the back
def shift(P, ds):
    """Open polyline (front edges kept on their y) with every segment moved outwards by ds."""
    L = []
    for (a, b), d in zip(zip(P, P[1:]), ds): a, b = np.array(a), np.array(b); t = (b - a) / np.linalg.norm(b - a); L.append((a + np.array((-t[1], t[0])) * d, t))
    hit = lambda a, t, b, e: a + t * np.linalg.solve(np.array([t, -e]).T, b - a)[0]; H = np.array((1., 0)); f = np.array((0, P[0][1]))
    return [hit(*L[0], f, H), *(hit(*p, *q) for p, q in zip(L, L[1:])), hit(*L[-1], f, H)]


def gpk():
    out = (.05, .07, .10, .17, .10, .07, .05); T = .045; n = len(WALL)
    R = [[(x, y + RING, z) for x, y in Q] for Q, z in ((shift(WALL, (0,) * 7), Z0), (shift(WALL, out), Z1), (shift(WALL, [d - T for d in out]), Z1), (shift(WALL, (-T,) * 7), Z0))]
    m = M([p for r in R for p in r])
    for i in range(n - 1):
        for k, t in enumerate(('', 'rim_top', 'inside', 'under')): m.F.append(((k * n + i, k * n + i + 1, (k + 1) % 4 * n + i + 1, (k + 1) % 4 * n + i), t))
    m.F += [((0, n, 2 * n, 3 * n), 'end'), ((n - 1, 4 * n - 1, 3 * n - 1, 2 * n - 1), 'end')]; m.outward()
    for i in (0, 1, 5, 6):                                               # a window in each front corner and each side, seen from both sides
        for k in (0, 2): recess(m, 4 * i + k, [.10, .10, .12, .10], .008, wall='wall')
    return m


def outward_check(m):
    e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    assert all(k == 1 and (b, a) in e for (a, b), k in e.items()); return m
add('gpk_wall', outward_check(gpk()), 'paint:3', 'turret', 'gpk')
add('gpk_floor', ring((0, RING, 2.63), 'z', .52, .40, .03, 16), 'paint:0', 'turret', 'gpk')


def shield():
    """Starboard half of the gun shield: a plate that leans back a little, swept back at its outer edge, with a low window."""
    a, b = np.array((.06, .76 + RING, 0)), np.array((.43, .60 + RING, 0)); u = b - a; n = np.array((-u[1], u[0], 0)); n /= np.linalg.norm(n); n *= np.sign(n[1])
    P = [(0, 2.66), (1, 2.66), (1, 3.12), (.80, 3.22), (.28, 3.22), (.28, 3.02), (0, 2.96)]
    at = lambda s, z, d: a + u * s + n * (d - .10 * (z - 2.66)) + np.array((0, 0, z)); m = loft([[at(*p, 0) for p in P], [at(*p, .04) for p in P]]); m.S = {}
    return m, join(loft([[at(*p, d) for p in [(.34, 2.76), (.88, 2.76), (.88, 2.98), (.34, 2.98)]] for d in (-.006, .046)]))
sh, gl = shield(); pair('gpk_shield', sh, 'paint:4', 'turret', 'gpk'); pair('gpk_shield_glass', gl, 'glass:0', 'turret', 'gpk')
pair('gpk_arm', box(.20, .26, RING + .44, RING + .68, 2.66, 2.74), 'dark:2', 'turret', 'gpk'); add('gpk_pintle', join(box(-.05, .05, RING + .44, RING + .58, 2.62, 2.92), box(-.09, .09, RING + .40, RING + .62, 2.62, 2.68)), 'dark:2', 'turret', 'gpk')


def cover():
    """Overhead cover over the back half: upright lower edge, sloped shoulders with a window each, flat top, back edge drawn up."""
    sec = lambda y, w, z, k: [(-w, y + RING, z), (w, y + RING, z), (w, y + RING, k), (.36, y + RING, 3.54), (-.36, y + RING, 3.54), (-w, y + RING, k)]
    m = loft([sec(.10, .575, 3.13, 3.27), sec(-.50, .575, 3.13, 3.27), sec(-.98, .50, 3.36, 3.38)])
    m.F = [(f, 'black' if i == len(m.F) - 2 else t) for i, (f, t) in enumerate(m.F)]; front = m.F[-2][0]; assert all(abs(m.V[i][1] - .10 - RING) < 1e-6 for i in front)
    for i in (2, 4): recess(m, i, .07, .02)
    return m
add('gpk_cover', cover(), 'paint:3', 'turret', 'cover')

# ---------------------------------------------------------------- roof of the M1277: the ring is plated over, with a low hatch, and the CROWS stands on a wedge ahead of it (README.md: measured on two side views)
add('crows_ring_cover', tube((0, RING, 2.50), (0, RING, 2.65), [(0, .58), (.85, .58), (1, .555)], 16), 'paint:0', kit='crows')
add('crows_hatch', box(-.24, .24, -.85, -.43, 2.64, 2.73, ch=.03), 'paint:2', kit='crows')
add('crows_plinth', prism([(-.27, 2.56), (.34, 2.48), (.31, 2.58), (.21, 2.70), (-.15, 2.70), (-.27, 2.64)], 'x', -.23, .23), 'paint:3', kit='crows')

# ---------------------------------------------------------------- running gear
for a, y in AXLE.items():
    st = 'steer' if a == 'front' else 'hull'
    pair(f'tyre_{a}', tyre((1.0425, y, HUB), 'x', .395), 'dark:2', f'wheel_{a}'); pair(f'hub_{a}', tube((1.17, y, HUB), (1.275, y, HUB), [(0, .19), (.55, .17), (1, .11)], 8, 'hub'), 'dark:4', f'wheel_{a}')
    pair(f'knuckle_{a}', tube((.72, y, HUB), (.86, y, HUB), [(0, .13), (1, .16)], 8), 'dark:1', st)
    pair(f'arm_{a}', prism([(.26, .60), (.74, .50), (.74, .58), (.26, .72)], 'y', y - .16, y + .16), 'dark:1'); pair(f'coil_{a}', tube((.55, y, .58), (.52, y, 1.12), [(0, .09), (1, .09)], 8), 'dark:2')
    add(f'diff_{a}', box(-.26, .26, y - .24, y + .24, .50, .92), 'dark:1')
add('skid_back', prism([(-2.42, .56), (-2.36, .48), (-1.55, .48), (-1.08, .56), (-1.08, .92), (-2.36, .92)], 'x', -.25, .25), 'dark:1')
