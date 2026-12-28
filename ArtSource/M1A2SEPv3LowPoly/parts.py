"""M1A2 SEPv3, authored by hand from dimensions read off the reference (README.md). No reference vertex is copied.
Metres, +X right, +Y nose, +Z up, ground at z = 0, x = 0 the centre line of the hull. add(name, mesh, node): node = what it moves with.
A tag on a face is a fixed swatch of style.py or a number of tones up or down."""
import math
import numpy as np
from geom import M, Soup, box, burst, curve, cyl, facing, join, links, loft, plain, prism, recess, ring, rod, sheet, tube

PIVOT = {                                                         # node: where it turns, what carries it
    'turret': ((0, .5, 1.475), 'root'), 'gun': ((0, 1.76, 1.845), 'turret'),
    'citv': ((-.784, .713, 2.26), 'turret'), 'loader_mg': ((-.484, -.114, 2.29), 'turret'), 'crows': ((.735, .72, 2.455), 'turret'),
    'commander_hatch': ((.452, -.49, 2.50), 'turret'), 'loader_hatch': ((-.484, -.45, 2.275), 'turret'), 'driver_hatch': ((-.36, 2.03, 1.40), 'root'),
}
SWING = {'commander_hatch': ('X', 110), 'loader_hatch': ('X', 110), 'driver_hatch': ('Z', 100, .06)}      # how a hatch opens: axis, degrees, how far it is lifted first
PARTS = []


def add(name, mesh, node='root', kit=None, step=0, tone=None): PARTS.append(dict(name=name, mesh=mesh, node=node, kit=kit, step=step, tone=tone))
def pair(name, mesh, **k): add(name.replace('*', 'right'), mesh, **k); add(name.replace('*', 'left'), mesh.mirror(), **k)      # mesh is the right one


# ---------------------------------------------------------------- hull: tub between the tracks, sponson over either track
W, X = 1.02, 1.72                                                 # half width of the tub, of the hull
def glacis(y): return 1.45 - (y - 1.35) * .32 / 2.68
def deck(y): return 1.665 if y < -1.94 else 1.665 - (y + 1.94) * .215 / 1.04 if y < -.90 else 1.45
DECK = (-3.33, -.95)                                              # the engine deck lifts out of the tub between these
tub = prism([(-3.33, .80), (-3.07, .59), (-2.59, .43), (2.17, .43), (3.66, .65), (4.03, glacis(4.03)), (1.35, 1.45), (DECK[1], 1.45), (DECK[1], 1.34), (-3.33, 1.34)], 'x', -W, W)


def sponson():
    s = Soup(); r = deck(-3.33); g = glacis(2.57); f = s.face
    f([(W, -3.33, r), (X, -3.33, r), (X, -1.94, r), (W, -1.94, r)], group='top').f[-1:]
    f([(W, -1.94, r), (X, -1.94, r), (X, -.90, 1.45), (W, -.90, 1.45)], group='top'); f([(W, -.90, 1.45), (X, -.90, 1.45), (X, .76, 1.45), (W, .76, 1.45)], group='top')
    f([(W, .76, 1.45), (X, .76, 1.45), (X, .88, 1.31)], '-1'); f([(W, .76, 1.45), (X, .88, 1.31), (X, 2.57, g)], '-1')
    f([(W, .76, 1.45), (X, 2.57, g), (W, 1.35, 1.45)], group='top'); f([(W, 1.35, 1.45), (X, 2.57, g), (W, 2.57, g)], group='top')
    f([(W, 2.57, 1.23), (X, 2.57, 1.23), (X, 2.57, g), (W, 2.57, g)])
    f([(X, -3.33, 1.23), (X, 2.57, 1.23), (X, 2.57, g), (X, .88, 1.31), (X, .76, 1.45), (X, -.90, 1.45), (X, -1.94, r), (X, -3.33, r)])
    f([(W, -3.33, 1.23), (W, 2.57, 1.23), (W, 2.57, g), (W, 1.35, 1.45), (W, .76, 1.45), (W, -.90, 1.45), (W, -1.94, r), (W, -3.33, r)])
    f([(W, -3.33, 1.23), (X, -3.33, 1.23), (X, 2.57, 1.23), (W, 2.57, 1.23)]); f([(W, -3.33, 1.23), (X, -3.33, 1.23), (X, -3.33, r), (W, -3.33, r)])
    m = s.weld(); assert not s.open, s.open; return m


s = sponson(); add('hull', join(tub, s, s.mirror()))
add('turret_ring', cyl((0, .5, 1.36), (0, .5, 1.468), 1.08, 32, 'dark'))

# front fenders: thin shell bent down over the idler, with the mud flap hanging off it
def shell(P, t):
    """Open line of (y, z) points thickened inwards (towards its right-hand side when followed)."""
    P = [np.array(p, float) for p in P]; o = []
    for i, p in enumerate(P):
        d = P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]; d /= np.linalg.norm(d); o.append(tuple(p + np.array((d[1], -d[0])) * t))
    return [tuple(p) for p in P] + o[::-1]


FENDER = [(2.57, 1.335), (3.12, 1.335), (3.62, 1.315), (3.74, 1.295), (3.85, 1.25), (3.94, 1.18), (4.0, 1.09)]
f = prism(shell(FENDER, .03), 'x', W + .005, X - .005); f.S = {i: (0,) if i < len(FENDER) - 1 else (i,) for i in range(2 * len(FENDER))}; pair('fender_*', f, step=1)
pair('fender_wall_*', prism([(y, z - .015) for y, z in FENDER[:-1]] + [(3.93, 1.09), (2.57, 1.22)], 'x', W - .03, W + .003))      # closes the wedge between fender and glacis
pair('fender_flap_*', prism([(3.965, 1.11), (4.0, 1.09), (4.02, .87), (3.985, .87)], 'x', W + .01, X - .01), tone='rubber')
pair('fender_rib_*', box(W + .04, X - .05, 3.02, 3.06, 1.33, 1.352), step=0)
# lifting and towing eyes, front corners of the tub
pair('tow_eye_front_*', join(prism([(3.70, .92), (4.0, .88), (4.10, .96), (4.10, 1.12), (3.95, 1.16), (3.70, 1.14)], 'x', .90, .95), ring((.925, 4.09, 1.04), 'x', .10, .052, .05, 10)), step=2)
pair('splash_guard_*', prism([(3.10, glacis(3.10) - .01), (3.84, glacis(3.84) - .01), (3.84, glacis(3.84) + .03), (3.10, glacis(3.10) + .03)], 'x', .68, .71), step=1)
pair('glacis_cap_*', join(cyl((.62, 2.02, 1.35), (.62, 2.02, 1.386), .085, 12), box(.60, .64, 2.10, 2.15, 1.34, 1.38)), step=1)
add('glacis_box', join(box(-.86, -.62, 2.20, 2.40, 1.31, 1.40, ch=.015), box(-.80, -.68, 2.40, 2.45, 1.30, 1.36)), step=1)
# left sponson: covers of the auxiliary power unit and of the stowage bin; right: long stowage lid
def louvres(x0, x1, y0, y1, z, n, along='x', back='dark'):
    """Dark opening with raised slats and a frame. z(y): height of the surface."""
    q = lambda a, b, c, d, lo, hi, t='': loft([[(x, y, z(y) + lo) for x, y in ((a, c), (b, c), (b, d), (a, d))], [(x, y, z(y) + hi) for x, y in ((a, c), (b, c), (b, d), (a, d))]], t); e = .035
    m = [q(x0, x1, y0, y1, -.01, .006, back), *(q(a, b, c, d, -.005, .016) for a, b, c, d in ((x0, x1, y0, y0 + e), (x0, x1, y1 - e, y1), (x0, x0 + e, y0 + e, y1 - e), (x1 - e, x1, y0 + e, y1 - e)))]
    if along == 'x': p = (y1 - y0 - 2 * e) / n; m += [q(x0 + e, x1 - e, y0 + e + p * (k + .42), y0 + e + p * (k + 1), -.005, .012) for k in range(n)]
    else: p = (x1 - x0 - 2 * e) / n; m += [q(x0 + e + p * (k + .42), x0 + e + p * (k + 1), y0 + e, y1 - e, -.005, .012) for k in range(n)]
    return join(*m)


def plate(x0, x1, y0, y1, h=.008, z=deck): return loft([[(x, y, z(y) + a) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))] for a in (-.02, h)])
add('apu_cover', louvres(-1.68, -1.05, -1.90, -.94, deck, 6), step=-1)
add('sponson_lid_left', join(plate(-1.66, -1.10, -.86, -.27), plate(-1.66, -1.10, -.23, .66)), step=1)
add('sponson_lid_right', join(plate(1.33, 1.67, -.76, .64), plate(1.10, 1.67, -1.86, -1.00)), step=1)
add('sponson_vents', join(*(plate(-1.44, -1.28, y, y + .13) for y in (-2.98, -2.76, -2.54, -2.32))), step=1)
add('fuel_caps', join(cyl((1.48, -3.10, 1.64), (1.48, -3.10, 1.70), .12, 12), box(1.45, 1.51, -3.27, -3.21, 1.65, 1.69), box(1.45, 1.51, -2.99, -2.93, 1.65, 1.69)), step=2)
# back of the hull
def grille(x0, x1, z0=.86, z1=1.53):
    b = box(x0, x1, -3.58, -3.32, z0, z1); recess(b, facing(b, (0, -1, 0)), .035, .05, wall='dark', floor='dark'); n = 5; p = (z1 - z0 - .07) / n
    return join(b, *(prism([(-3.575, z0 + .035 + p * (k + .15)), (-3.575, z0 + .035 + p * (k + .55)), (-3.54, z0 + .035 + p * (k + .85)), (-3.54, z0 + .035 + p * (k + .45))], 'x', x0 + .035, x1 - .035) for k in range(n)))
add('rear_grilles', join(grille(-.94, -.24), grille(-.12, .44), grille(.49, .96)), step=0)
add('rear_grille_cover', prism([(-3.32, 1.52), (-3.46, 1.52), (-3.60, 1.50), (-3.60, 1.53), (-3.42, 1.63), (-3.32, 1.63)], 'x', -.97, .97), step=1)
pair('tail_light_*', join(cyl((1.53, -3.32, 1.48), (1.53, -3.50, 1.48), .125, 12)), step=1)
pair('tail_light_lens_*', cyl((1.53, -3.49, 1.48), (1.53, -3.512, 1.48), .075, 10, 'red'))
add('rear_box_left', prism([(-3.32, 1.24), (-3.60, 1.24), (-3.65, 1.30), (-3.60, 1.58), (-3.32, 1.62)], 'x', -1.38, -1.10), step=1)
add('infantry_phone', join(box(1.08, 1.38, -3.50, -3.32, 1.29, 1.48), box(1.19, 1.36, -3.54, -3.32, 1.48, 1.65)), step=1)
pair('rear_flap_*', prism([(-3.32, 1.30), (-3.36, 1.32), (-3.49, 1.10), (-3.49, .86), (-3.46, .86), (-3.46, 1.08)], 'x', 1.09, 1.72), tone='rubber')
pair('tow_eye_rear_*', join(box(.48, .53, -3.45, -3.30, .78, .92), ring((.505, -3.47, .84), 'x', .085, .045, .05, 10)), step=2)
add('pintle', join(box(-.08, .08, -3.38, -3.32, .74, .92), cyl((0, -3.36, .83), (0, -3.52, .83), .05, 8, 'metal')), step=1)

# ---------------------------------------------------------------- engine deck: lifts out whole
body = prism([(DECK[0], 1.34), (DECK[0], deck(DECK[0])), (-1.94, deck(-1.94)), (DECK[1], deck(DECK[1])), (DECK[1], 1.34)], 'x', -W, W); body.S = {i: (0,) if i in (1, 2) else (i,) for i in range(5)}
add('engine_deck', body)
add('engine_deck_grilles', join(louvres(-.98, -.62, -2.52, -1.96, deck, 5), louvres(-.60, -.22, -2.52, -1.96, deck, 5), louvres(.62, .98, -2.52, -1.96, deck, 5)), step=-1)
add('engine_deck_plates', join(plate(-.98, -.22, -1.90, -1.16), plate(.62, .98, -1.90, -1.40), plate(-.86, -.40, -3.12, -2.74), plate(.42, .84, -3.12, -2.74), plate(-.14, .54, -2.52, -1.16, .006)), step=1)

# ---------------------------------------------------------------- driver's hatch, three periscopes; headlights
D0 = lambda y: glacis(y) - .02
DP = [(-.40, 2.02), (-.37, 2.24), (-.20, 2.47), (0, 2.54), (.20, 2.47), (.37, 2.24), (.40, 2.02)]
def driver_seat():
    m = loft([[(x, y, D0(y)) for x, y in DP], [(x, y, 1.385) for x, y in DP]]); return recess(m, facing(m, (0, 0, 1)), .07, .035, wall='black', floor='black')
add('driver_hatch_ring', driver_seat(), step=-1)
h = loft([[(x * .86, 2.05 + (y - 2.02) * .86, 1.36) for x, y in DP], [(x * .86, 2.05 + (y - 2.02) * .86, 1.40) for x, y in DP], [(x * .74, 2.08 + (y - 2.02) * .74, 1.418) for x, y in DP]]); h.S = {}
add('driver_hatch_lid', h, 'driver_hatch', step=1)
def scope(w, l, at, yaw, z0, z1):
    """Periscope: small housing with its window toward +y before turning."""
    b = box(-w / 2, w / 2, -l / 2, l / 2, z0, z1); recess(b, facing(b, (0, 1, 0)), .012, .012, wall='dark', floor='glass'); b.F = [(f, 'glass' if newell_z(b, f) > .9 else t) for f, t in b.F]; return b.rot('z', yaw).move((*at, 0))
def newell_z(m, f): n = sum(np.cross(m.V[f[i]] - m.V[f[0]], m.V[f[i + 1]] - m.V[f[0]]) for i in range(1, len(f) - 1)); return n[2] / (np.linalg.norm(n) or 1)
add('driver_scopes', join(scope(.17, .09, (0, 2.395), 0, 1.39, 1.447), scope(.15, .08, (-.18, 2.33), 32, 1.39, 1.44), scope(.15, .08, (.18, 2.33), -32, 1.39, 1.44)), 'driver_hatch', step=2)
def headlight():
    h = box(.72, .88, 3.66, 3.80, glacis(3.80) - .02, 1.32, ch=.02); recess(h, facing(h, (0, 1, 0)), .022, .03, wall='dark', floor='dark')
    return join(h, box(.64, .72, 3.68, 3.78, glacis(3.78) - .02, 1.24, ch=.01))
pair('headlight_*', headlight(), step=1)
pair('headlight_*_lamp', cyl((.80, 3.76, 1.235), (.80, 3.79, 1.235), .05, 10, 'lamp'))

# ---------------------------------------------------------------- running gear. Seven road wheels a side, idler in front, sprocket at the back
WHEELS = (2.377, 1.547, .781, .097, -.591, -1.298, -2.046); ROAD, IDLER, SPROCKET, SPLIT, GROUND = .322, (3.27, .815), (-2.87, .82), .44, 0.
def wheel(y, z, r=ROAD, x0=1.13, x1=1.625):
    m = plain(tube((x0, y, z), (x1, y, z), [(.1, r * .62), (0, r * .80), (0, r), (1, r), (1, r * .80), (.94, r * .74), (.94, r * .30), (1.04, r * .22)], 14)); m.F = [(f, 'rubber' if 14 <= i < 56 else '') for i, (f, _) in enumerate(m.F)]; return m
for i, y in enumerate(WHEELS, 1): pair(f'wheel_*_{i}', wheel(y, .387), step=1)
for i, y in enumerate(WHEELS, 1): pair(f'arm_*_{i}', join(cyl((.98, y + .42, .52), (1.12, y + .42, .52), .07, 8, 'metal'), rod((1.07, y + .42, .52), (1.07, y, .387), .05, 6, 'metal')))
pair('idler_*', wheel(*IDLER, .30), step=1)
def cog():
    y, z = SPROCKET; P = []
    for k in range(11):
        for a, r in ((-.32, .29), (-.16, .355), (.16, .355), (.32, .29)): q = 2 * math.pi * (k + a) / 11; P.append((y + r * math.cos(q), z + r * math.sin(q)))
    return join(prism(P, 'x', 1.62, 1.66, 'metal'), cyl((1.10, y, z), (1.61, y, z), .24, 12, 'dark'), cyl((1.60, y, z), (1.70, y, z), .13, 10))
pair('sprocket_*', cog(), step=1)
def arc(c, r, a0, a1, n=5): return [(c[0] + r * math.cos(math.radians(a0 + (a1 - a0) * k / n)), c[1] + r * math.sin(math.radians(a0 + (a1 - a0) * k / n))) for k in range(n + 1)]
MID, TOP = .035, 1.135                                            # middle of the lower and of the upper run
BELT = {'front': [(SPLIT, MID), (2.44, MID), (2.62, .10), *arc(IDLER, .325, -38, 90, 6), (2.2, TOP - .02), (SPLIT, TOP - .03)], 'rear': [(SPLIT, TOP - .03), (-1.6, TOP), *arc(SPROCKET, .325, 90, 218, 6), (-2.28, .10), (-2.10, MID), (SPLIT, MID)]}
def belt(P):
    """Half a belt: rubber blocks with steel between them, one loft."""
    P = [np.array(p) for p in P]; L = [0]
    for a, b in zip(P, P[1:]): L.append(L[-1] + np.linalg.norm(b - a))
    n = round(L[-1] / .19); at = lambda s: np.array([np.interp(s, L, [p[i] for p in P]) for i in (0, 1)]); st = sorted({0, L[-1], *(L[-1] * (k + e) / n for k in range(n) for e in (.12, .88))}); R = []
    for s in st:
        t = at(min(s + .05, L[-1])) - at(max(s - .05, 0)); t /= np.linalg.norm(t); u = np.array((t[1], -t[0])) * .035; c = at(s); R.append([(x, *(c + u * e)) for x, e in ((1.085, 1), (1.67, 1), (1.67, -1), (1.085, -1))])
    m = loft(R); m.F = [(f, 'shoe' if i < 4 * (len(R) - 1) and (i // 4) % 2 and i % 4 in (0, 2) else 'rubber') for i, (f, _) in enumerate(m.F)]; return m
for e, P in BELT.items(): pair(f'track_*_{e}', belt(P))

# ---------------------------------------------------------------- side skirts: seven plates a side, three of them make the front half
SK0, SK1, LO, HI = 1.722, 1.775, .68, 1.30
CUTS = [3.90, 1.985, 1.128, .568, -.047, -.825, -2.262, -3.33]; GAP = .006
def skirt(i):
    a, b = CUTS[i] - GAP, CUTS[i + 1] + GAP
    P = [(a, 1.22), (a, 1.275), (3.0, 1.315), (b, 1.315), (b, LO), (3.19, LO)] if i == 0 else [(a, LO), (a, HI), (b, HI), (b, 1.06), (-2.64, 1.06), (-2.50, LO)] if i == 6 else [(a, LO), (a, HI), (b, HI), (b, LO)]
    return join(prism(P, 'x', SK0, SK1), *(box(SK0 - .06, SK1 + .012, y - .05, y + .05, HI - .05, HI + .022, '1') for y in ((a + b) / 2 + .28 * (a - b), (a + b) / 2 - .28 * (a - b)) if i < 6))
for i in range(7): pair(f'skirt_*_{"front" if i < 3 else "rear"}_{i + 1 if i < 3 else i - 2}', skirt(i), step=1)

# ---------------------------------------------------------------- turret shell. Points of the right half
RF, RB = 2.225, 2.24                                              # roof at the kink, roof over the bustle
A, B, B2, C, D = (.32, 2.17, 2.11), (.46, 2.145, 2.11), (1.28, 1.63, 2.11), (1.195, .38, RF), (1.195, -1.79, RB)
E, F, G, H, I, J, K, L = (.32, 2.39, 1.80), (.46, 2.37, 1.79), (.76, 2.29, 1.615), (1.53, 1.82, 1.64), (1.58, 1.36, 1.57), (1.62, .38, 1.53), (1.48, -1.79, 1.74), (1.32, -2.05, 1.98)
RING = [(.32, 1.68, 1.48), (1.0, 1.23, 1.48), (1.30, .39, 1.48), (1.0, -.60, 1.48), (.20, -.92, 1.48)]
BLOW = [(-.74, -1.70), (.74, -1.70), (.74, -.78), (-.74, -.78)]   # opening under the blow-out panels
def turret_shell():
    s = Soup(); f = s.face; m = lambda p: (-p[0], *p[1:]); zr = lambda y: RB + (RF - RB) * (y + 1.79) / 2.17
    f([(.32, 1.62, 2.155), A, B, B2, C, (.32, .38, RF + .025)], group='roof'); f([(0, .38, RF + .025), (.32, .38, RF + .025), C, (0, -.60, RB)], group='roof'); f([(.32, 1.62, 2.155), (.32, .38, RF + .025), (0, .38, RF + .025), (0, 1.62, 2.155)], group='roof')
    f([(0, -.60, RB), C, D, (.74, -1.79, RB), (.74, -1.70, RB), (.74, -.78, RB), (0, -.78, RB)], group='roof'); f([(0, -1.79, RB), (.74, -1.79, RB), (.74, -1.70, RB), (0, -1.70, RB)], group='roof')
    for a, b in (((.74, -1.70), (.74, -.78)), ((.74, -.78), (0, -.78)), ((0, -1.70), (.74, -1.70))): f([(*a, RB), (*b, RB), (*b, RB - .12), (*a, RB - .12)], 'black')
    f([(0, -1.70, RB - .12), (.74, -1.70, RB - .12), (.74, -.78, RB - .12), (0, -.78, RB - .12)], 'black')
    for q in ((A, E, F, B), (B, F, G), (B, G, H), (B, H, B2)): f(q, group='cheek')
    for q in ((C, B2, H), (C, H, I), (C, I, J), (C, J, K), (C, K, D), (D, K, L)): f(q, group='side')
    f([D, L, (0, -2.05, 1.98), (0, -1.79, RB), (.74, -1.79, RB)], group='back'); f([L, K, (0, -1.79, 1.74), (0, -2.05, 1.98)], group='under_back')
    n = (.32, 2.14, 1.54); f([E, n, F]); f([n, G, F]); f([n, RING[0], G]); f([G, RING[0], RING[1]]); f([G, RING[1], H]); f([H, RING[1], I]); f([I, RING[1], RING[2]]); f([I, RING[2], J]); f([J, RING[2], RING[3]]); f([J, RING[3], K]); f([K, RING[3], RING[4]])
    f([K, RING[4], (0, -.92, 1.48), (0, -1.79, 1.74)]); f([*RING, (0, -.92, 1.48), (0, 1.68, 1.48)])
    # slot for the gun mount
    f([A, (.32, 1.62, 2.155), (.32, 1.88, 1.56), (.32, 1.88, 1.50), RING[0], n, E], 'dark'); f([(0, 1.62, 2.155), (.32, 1.62, 2.155), (.32, 1.88, 1.56), (0, 1.88, 1.56)], 'dark'); f([(0, 1.88, 1.56), (.32, 1.88, 1.56), (.32, 1.88, 1.50), (0, 1.88, 1.50)], 'dark'); f([(0, 1.88, 1.50), (.32, 1.88, 1.50), RING[0], (0, 1.68, 1.48)], 'dark')
    q = s.mirrored().weld(); assert not s.open, s.open
    q.S = {k: (g[0][0] if isinstance(g[0], tuple) and g[0][0] == 'roof' else g[0],) for k, g in q.S.items()}; return q
add('turret_shell', turret_shell(), 'turret', step=1)
def roof(y): return RB if y < -.6 else 2.25 if y < .38 else 2.25 - (y - .38) * .095 / 1.24
add('roof_plate', loft([[(x, y, roof(y) + d) for x, y in ((-.31, .42), (.31, .42), (.31, 1.60), (-.31, 1.60))] for d in (-.01, .014)]), 'turret', step=1)
# stowage bins on the flanks, with their lids; rail outside them
pair('turret_bin_*', prism([(1.17, 1.95), (1.46, 1.80), (1.56, 1.83), (1.575, 2.17), (1.17, 2.17)], 'y', -1.53, .38), node='turret')
pair('turret_bin_lid_*', join(box(1.19, 1.585, -1.545, -.60, 2.165, 2.215), box(1.19, 1.585, -.575, .39, 2.165, 2.215)), node='turret', step=1)
pair('side_rail_*', join(box(1.605, 1.64, -1.87, .54, 2.165, 2.20), box(1.605, 1.64, -1.87, .54, 1.90, 1.93), *(box(1.605, 1.635, y, y + .035, 1.90, 2.17) for y in (-1.86, -1.02, -.45, .50)), box(1.30, 1.64, .505, .54, 2.165, 2.20)), node='turret', step=0)
pair('turret_side_box_*', box(-.125, .125, -.235, .235, -.04, .05).rot('y', 62).move((1.50, 1.08, 1.90)), node='turret', step=1)
# bustle rack: floor, rails, the cooling unit on the left, the electronics box on the right, masts and antenna feet
RX, RY0, RY1 = 1.485, -2.60, -1.93
bar = lambda z, t=.035: [box(-RX, RX, RY0, RY0 + t, z, z + t), box(-RX, -RX + t, RY0 + t, RY1, z, z + t), box(RX - t, RX, RY0 + t, RY1, z, z + t)]
add('bustle_floor', join(prism([(-RX, RY0), (RX, RY0), (RX, RY1), (1.36, RY1 + .05), (-1.36, RY1 + .05), (-RX, RY1)], 'z', 1.77, 1.80)), 'turret', tone='soot')
add('bustle_rack', join(*bar(1.80), *bar(1.98), *bar(2.165), *(box(x - .0175, x + .0175, RY0, RY0 + .03, 1.80, 2.17) for x in (-.95, -.48, 0, .48, .95)), *(box(s * RX - .0175 - .0175 * s, s * RX + .0175 - .0175 * s, y, y + .03, 1.80, 2.17) for s in (-1, 1) for y in (-2.59, -2.25, -1.96))), 'turret', step=0)
add('cooling_unit', join(box(-.93, -.54, -2.53, -2.06, 1.80, 2.32), prism([(-.54, 1.80), (-.15, 1.80), (-.15, 2.0), (-.36, 2.28), (-.54, 2.28)], 'y', -2.52, -2.07, '-1')), 'turret', step=1)
add('cooling_unit_vent', join(box(-.89, -.58, -2.49, -2.10, 2.32, 2.345), *(box(-.86, -.61, y, y + .035, 2.34, 2.352, 'dark') for y in (-2.43, -2.35, -2.27, -2.19))), 'turret', step=2)
add('bustle_box', join(box(.40, .94, -2.53, -2.06, 1.80, 2.235, ch=.015)), 'turret', step=1)
add('mast_right', join(cyl((.55, -2.40, 2.22), (.55, -2.40, 2.68), .042, 8), cyl((.55, -2.40, 2.68), (.55, -2.40, 2.73), .07, 10)), 'turret', step=2)
add('mast_middle', join(box(-.11, .13, -2.20, -2.03, 1.98, 2.24), cyl((0, -2.12, 2.24), (0, -2.12, 2.70), .038, 8), box(-.045, .045, -2.17, -2.07, 2.70, 2.77)), 'turret', step=2)
pair('antenna_foot_*', join(cyl((1.10, -1.905, 2.0), (1.10, -1.905, 2.30), .075, 10), cyl((1.10, -1.905, 2.30), (1.10, -1.905, 2.45), .04, 8, 'dark')), node='turret', step=2)
pair('antenna_whip_*', cyl((1.10, -1.905, 2.45), (1.10, -1.905, 3.95), .008, 5, 'dark'), node='turret')
add('receiver_box', loft([[(1.22, -1.88, 2.20), (1.47, -1.88, 2.20), (1.47, -1.57, 2.20), (1.22, -1.57, 2.20)], [(1.22, -1.88, 2.31), (1.47, -1.88, 2.31), (1.47, -1.57, 2.31), (1.22, -1.57, 2.31)], [(1.30, -1.78, 2.35), (1.39, -1.78, 2.35), (1.39, -1.67, 2.35), (1.30, -1.67, 2.35)]]), 'turret', step=2)

# blow-out panels over the ready ammunition: two plates with their round caps
def panel(x0, x1):
    n = 3; return join(box(x0, x1, -1.755, -.725, 2.238, 2.275, ch=.012), *(cyl((x, y, 2.27), (x, y, 2.288), .068, 10, '-1') for x, y in ((x0 + .17, -1.52), (x1 - .17, -1.52), ((x0 + x1) / 2, -.93))))
add('blowout_panel_right', panel(.006, .775), 'turret', step=1); add('blowout_panel_left', panel(-.775, -.006), 'turret', step=1)

# commander's cupola with its ring of vision blocks, loader's hatch in its skate ring
CX, CY = .452, -.1875
cup = cyl((CX, CY, 2.405), (CX, CY, 2.50), .43, 8); recess(cup, facing(cup, (0, 0, 1)), .10, .07, wall='black', floor='black')
add('cupola_base', cyl((CX, CY, 2.22), (CX, CY, 2.295), .565, 20), 'turret', step=-1)
add('cupola_ring', cyl((CX, CY, 2.29), (CX, CY, 2.41), .50, 20), 'turret', step=0)
add('cupola', cup, 'turret', step=1)
a8 = [math.radians(45 * k) for k in range(8)]
add('cupola_blocks', join(*(box(-.095, .095, .395, .425, 2.425, 2.488, 'glass').rot('z', 45 * k).move((CX, CY, 0)) for k in range(8))), 'turret')
lid = tube((CX, CY, 2.495), (CX, CY, 2.535), [(0, .325), (.6, .325), (1, .28)], 8); lid.S = {}
add('commander_hatch_lid', join(lid, box(CX - .16, CX + .16, CY - .345, CY - .275, 2.495, 2.545, '-1')), 'commander_hatch', step=2)
add('commander_hatch_grip', join(box(CX - .10, CX + .10, CY + .06, CY + .10, 2.53, 2.565)), 'commander_hatch', step=0)
LX, LY = -.484, -.114
def skate(a0, a1, r0, r1, z0, z1, n=10, tag=''):
    at = lambda r, a: (LX + r * math.cos(math.radians(a)), LY + r * math.sin(math.radians(a))); A_ = [a0 + (a1 - a0) * k / n for k in range(n + 1)]; return prism([at(r1, a) for a in A_] + [at(r0, a) for a in A_[::-1]], 'z', z0, z1, tag)
seat = cyl((LX, LY, 2.23), (LX, LY, 2.268), .345, 16); recess(seat, facing(seat, (0, 0, 1)), .03, .03, wall='black', floor='black'); add('loader_hatch_seat', seat, 'turret', step=-1)
add('loader_skate', skate(10, 262, .375, .445, 2.24, 2.285, 14), 'turret', step=-1)
lid = tube((LX, LY, 2.262), (LX, LY, 2.31), [(0, .325), (.4, .325), (1, .27)], 14); lid.S = {}
add('loader_hatch_lid', lid, 'loader_hatch', step=1)
add('loader_hatch_fittings', join(box(-.07, .07, -.045, .045, 2.30, 2.345).rot('z', 30).move((LX, LY, 0)), box(LX - .17, LX + .17, -.475, -.425, 2.245, 2.30)), 'loader_hatch', step=2)

# gunner's primary sight: armoured box, doors open in front of its window
SX0, SX1, SY0, SY1, SZ = .385, 1.045, .455, 1.02, 2.455
def sight():
    b = box(SX0, SX1, SY0, SY1, 2.13, SZ, ch=.012); recess(b, facing(b, (0, 1, 0)), (.10, .04, .035, .04), .10, wall='dark', floor='glass'); return b
add('gunner_sight', join(sight(), box(SX0 - .03, SX1 + .03, SY0 - .03, SY1 + .03, 2.13, 2.205, '-1')), 'turret', step=1)
add('gunner_sight_doors', join(box(SX0 + .06, SX0 + .085, SY1 - .01, SY1 + .20, 2.20, 2.43), box(SX1 - .085, SX1 - .06, SY1 - .01, SY1 + .20, 2.20, 2.43)), 'turret', step=1)

# commander's independent thermal viewer: foot on the roof, head turns
VX, VY = PIVOT['citv'][0][:2]
add('citv_foot', plain(tube((VX, VY, 2.14), (VX, VY, 2.29), [(0, .27), (.72, .27), (1, .225)], 16)), 'turret', step=0)
h = tube((VX, VY, 2.28), (VX, VY, 2.555), [(0, .20), (.25, .20), (.32, .165), (.92, .165), (1, .145)], 12); h = plain(h)
add('citv_head', h, 'citv', step=1)
add('citv_window', join(box(VX - .11, VX + .11, VY + .06, VY + .185, 2.37, 2.53), box(VX - .085, VX + .085, VY + .16, VY + .192, 2.39, 2.51, 'glass')), 'citv', step=2)

# smoke grenade launchers: a fan of tubes in two rows on either cheek
def smoke():
    m = join(prism([(1.20, .56), (1.40, .56), (1.62, .60), (1.56, .75), (1.30, .80), (1.20, .74)], 'z', 1.98, 2.15), box(1.18, 1.34, .57, .68, 1.94, 2.06, '-1'))
    for row, (z, n) in enumerate(((2.165, 4), (2.055, 3))):
        for k in range(n):
            a = math.radians(12 + 40 * (k + .5 * row) / 3); d = np.array((math.sin(a), math.cos(a), .32)); d /= np.linalg.norm(d); p = np.array((1.29 + .095 * (k + .5 * row), .74 - .035 * (k + .5 * row), z)); m.add(plain(tube(p - d * .10, p + d * .15, [(0, .044), (1, .044)], 8, ''))); m.add(cyl(p + d * .149, p + d * .154, .031, 8, 'black'))
    return m
pair('smoke_launcher_*', smoke(), node='turret', step=1)

# ---------------------------------------------------------------- main gun: mount block, tube with its bore evacuator, coaxial machine gun
GZ = 1.845
add('gun_mount', prism([(1.63, 2.13), (2.20, 2.115), (2.40, 2.02), (2.42, 1.82), (2.30, 1.67), (1.90, 1.62)], 'x', -.31, .31), 'gun', step=0)
add('gun_mount_fittings', join(box(-.24, -.14, 2.02, 2.12, 2.115, 2.15), box(.14, .24, 2.02, 2.12, 2.115, 2.15)), 'gun', step=2)
BARREL = [(2.25, .160), (2.86, .160), (2.88, .118), (3.20, .118), (3.30, .148), (3.82, .148), (3.92, .104), (5.56, .096), (5.565, .108), (5.88, .108)]
def barrel(P, close=True):
    y0, y1 = P[0][0], P[-1][0]; t = tube((0, y0, GZ), (0, y1, GZ), [((y - y0) / (y1 - y0), r) for y, r in P], 14); n = 14
    step = {0: '', 3: '1', 4: '1', 5: '1', 8: '-1'}; t.S = {i: (i // n if i // n != 4 else 4,) for i in range(n * (len(P) - 1))}; t.F = [(f, step.get(i // n, '') if i < n * (len(P) - 1) else t_) for i, (f, t_) in enumerate(t.F)]
    return t
add('gun_barrel', join(barrel(BARREL), cyl((0, 5.879, GZ), (0, 5.885, GZ), .066, 12, 'black'), box(-.035, .035, 5.60, 5.80, GZ + .10, GZ + .145, '1')), 'gun', step=2)
add('coax', join(cyl((.23, 2.30, 1.92), (.23, 2.86, 1.92), .03, 8, 'gun')), 'gun')

# ---------------------------------------------------------------- loader's M240 on the skate ring, and the CROWS
def m240(x, y, z):
    """Receiver's rear at y, pointing north."""
    return join(box(x - .035, x + .035, y + .20, y + .62, z - .06, z + .045, 'gun'), box(x - .028, x + .028, y, y + .20, z - .075, z + .02, 'dark'), cyl((x, y + .62, z), (x, y + 1.18, z), .019, 8, 'gun'), cyl((x, y + 1.16, z), (x, y + 1.24, z), .028, 8, 'gun'),
                box(x - .018, x + .018, y + .62, y + .86, z - .055, z - .02, 'metal'), box(x - .02, x + .02, y + .27, y + .55, z + .045, z + .06, 'metal'), box(x - .19, x - .05, y + .36, y + .50, z - .13, z + .01, 'burnt'))
GX = -.56; add('loader_mg_gun', m240(GX, -.22, 2.62), 'loader_mg')
add('loader_mg_mount', join(box(GX - .06, GX + .06, .245, .335, 2.285, 2.33), cyl((GX, .29, 2.32), (GX, .29, 2.545), .028, 8, 'metal'), box(GX - .045, GX + .045, .23, .35, 2.53, 2.565, 'metal')), 'loader_mg', step=2)
QX, QY = PIVOT['crows'][0][:2]
def m2(x, y, z):
    """Back plate at y, pointing north."""
    return join(box(x - .055, x + .055, y, y + .66, z - .085, z + .085, 'gun'), box(x - .06, x + .06, y - .02, y + .04, z - .06, z + .05, 'dark'), box(x - .05, x + .05, y + .28, y + .60, z + .085, z + .105, 'metal'), cyl((x, y + .66, z), (x, y + .90, z), .040, 8, 'metal'), cyl((x, y + .90, z), (x, y + 1.62, z), .024, 8, 'gun'), cyl((x, y + 1.60, z), (x, y + 1.70, z), .034, 8, 'gun'))
add('crows_gun', m2(QX + .02, .27, 2.79), 'crows')
add('crows_base', join(cyl((QX, QY, 2.45), (QX, QY, 2.53), .19, 14, '-1'), cyl((QX, QY, 2.52), (QX, QY, 2.63), .12, 10), box(QX - .16, QX + .19, QY - .13, QY + .14, 2.62, 2.70), box(QX - .13, QX - .075, QY - .12, QY + .12, 2.70, 2.83), box(QX + .115, QX + .17, QY - .12, QY + .12, 2.70, 2.83)), 'crows', step=1)
add('crows_ammo', join(box(QX - .37, QX - .14, QY - .17, QY + .11, 2.62, 2.83, ch=.012), box(QX - .30, QX - .20, QY - .12, QY + .06, 2.83, 2.842, '-1')), 'crows', step=2)
s = box(QX + .20, QX + .43, QY - .06, QY + .30, 2.63, 2.87, ch=.015); recess(s, facing(s, (0, 1, 0)), .035, .03, wall='dark', floor='glass')
add('crows_sight', join(s, box(QX + .235, QX + .395, QY + .25, QY + .305, 2.868, 2.89, '-1')), 'crows', step=2)

# ---------------------------------------------------------------- what the game can break: component there -> intact nodes and nodes (hatches with all they carry)
SIDES, HALVES = ('left', 'right'), ('front', 'rear')
COMPONENT = {                                                     # layer: (game component, intact parts)
    **{f'track_{s}_{e}': (f'{s}Track{e.title()}', [f'track_{s}_{e}']) for s in SIDES for e in HALVES},
    **{f'suspension_{s}_{e}': (f'{s}Suspension', [f'{k}_{s}_{i}' for i in w for k in ('wheel', 'arm')]) for s in SIDES for e, w in (('front', (3,)), ('rear', (4, 5)))},
    **{f'skirt_{s}_{e}': (f'{s}Skirt{e.title()}', [f'skirt_{s}_{e}_{i}' for i in range(1, 4 if e == 'front' else 5)]) for s in SIDES for e in HALVES},
    'engine_deck': ('engineDeck', ['engine_deck', 'engine_deck_grilles', 'engine_deck_plates']), 'driver_hatch': ('driverHatch', ['driver_hatch_ring', 'driver_hatch_lid', 'driver_scopes']),
    **{f'headlight_{s}': (f'{s}Headlight', [f'headlight_{s}', f'headlight_{s}_lamp']) for s in SIDES},
    'gunner_sight': ('gunnerSight', ['gunner_sight', 'gunner_sight_doors']), 'citv': ('commanderSight', ['citv_head', 'citv_window']), 'smoke_launchers': ('smokeLaunchers', ['smoke_launcher_left', 'smoke_launcher_right']),
    'gun': ('m256', ['gun_barrel']), 'loader_mg': ('loaderM240', ['loader_mg_gun', 'loader_mg_mount']), 'crows': ('crows', ['crows_gun', 'crows_base', 'crows_ammo', 'crows_sight']),
    'blowout_panels': ('ammo120', ['blowout_panel_left', 'blowout_panel_right']),
}

# ---------------------------------------------------------------- broken parts: each takes the place of the intact ones above. Shapes are invented, not checked against photographs
broken = lambda name, mesh, node='root', **k: add(name + '_broken', mesh, node, 'damage', **k)
def both(name, f, node='root', **k):
    """f(1) for the right side, f(-1) for the left one, both modelled on the right."""
    broken(name.replace('*', 'right'), f(1), node, **k); broken(name.replace('*', 'left'), f(-1).mirror(), node, **k)


def thrown(d, straight, bend, turn):
    """Half a belt come apart: off the idler (d = 1) or off the sprocket (d = -1). The lower run lies on the ground and wanders outward past the skirts, the upper run has dropped onto the road wheels."""
    low = [np.array((1.378, SPLIT + .012 * d, GROUND + .03))]; n = 50; h = (straight + bend) / n
    for k in range(1, n + 1): f = max(0, ((straight + bend) * k / n - straight) / bend); a = math.radians(turn) * f * f * (3 - 2 * f); low.append(low[-1] + (math.sin(a) * h, d * math.cos(a) * h, 0))
    over = .387 + ROAD + .035
    hang = [(SPLIT + .012, 1.09), (.62, 1.0), (.79, over), (1.12, .68), (1.547, over), (1.95, .67), (2.377, over), (2.67, .60), (2.80, .36)] if d > 0 else [(SPLIT - .012, 1.09), (.25, .98), (.097, over), (-.25, .69), (-.591, over), (-.95, .68), (-1.298, over), (-1.67, .67), (-2.046, over), (-2.37, .58), (-2.48, .34)]
    return join(links(low, .585), links(curve([(1.378, y, z) for y, z in hang]), .585))
both('track_*_front', lambda t: thrown(1, *((2.0, 1.9, 34) if t > 0 else (2.3, 1.5, 24)))); both('track_*_rear', lambda t: thrown(-1, *((2.2, 1.8, 27) if t > 0 else (1.9, 2.0, 38))))


def disc(at, camber=0, toe=0, r=ROAD, w=.20):
    """One road wheel of a pair, outer face toward +x. camber: top leans inward; toe: turned about the upright."""
    m = plain(tube((-w / 2, 0, 0), (w / 2, 0, 0), [(.2, r * .62), (0, r * .80), (0, r), (1, r), (1, r * .80), (.8, r * .74), (.8, r * .30), (1.1, r * .22)], 14)); m.F = [(f, 'rubber' if 14 <= i < 56 else '') for i, (f, _) in enumerate(m.F)]; return m.rot('y', camber).rot('z', toe).move(at)
stub = lambda y: join(cyl((.98, y + .42, .52), (1.14, y + .42, .52), .07, 8, 'metal'), rod((1.09, y + .42, .52), (1.12, y + .20, .40), .05, 6, 'metal'), sheet([(1.05, y + .20, .36), (1.17, y + .20, .37), (1.14, y + .12, .43)], .02))
both('suspension_*_front', lambda t: join(stub(WHEELS[2]), disc((1.80, WHEELS[2] + .06 * t, .292), -48, 10 * t), disc((1.24, WHEELS[2], .345), 10, -8 * t)), step=1)
both('suspension_*_rear', lambda t: join(stub(WHEELS[3]), stub(WHEELS[4]), disc((1.53, WHEELS[3], .345), -13, 14 * t), disc((1.22, WHEELS[3], .345), -5), disc((1.24, WHEELS[4], .345), 14, 7 * t), disc((2.16, WHEELS[4] - .12 * t, .118), -90)), step=1)


def torn_skirt(edge, plate_, hinge, drop, swing):
    """What still hangs on the hinges, ragged below with a burnt rim, and one plate on its last hinge. edge: (y, z) from the front to the rear."""
    top = [(edge[-1][0], HI), (edge[0][0], HI)]; m = join(prism([*top, *edge], 'x', SK0, SK1), prism([(y, HI - .01) for y, _ in top] + [(y, z - .05 - .03 * (k % 2)) for k, (y, z) in enumerate(edge)], 'x', SK0 + .012, SK1 - .012, 'burnt'))
    m.add(prism(plate_, 'x', SK0 + .06, SK0 + .105).rot('x', drop, (0, *hinge)).rot('y', -swing, (SK0 + .08, 0, hinge[1]))); return m
EDGES = {
    ('front', 1): ([(3.89, 1.26), (3.55, 1.10), (3.30, 1.18), (3.02, .92), (2.76, 1.12), (2.40, 1.22), (1.40, 1.24), (1.25, 1.04), (1.02, 1.15), (.86, .96), (.574, 1.12)], [(2.30, HI), (1.45, HI), (1.45, .70), (1.62, .74), (1.80, .68), (2.30, .70)], (2.22, 1.27), 20, 24),
    ('front', -1): ([(3.89, 1.24), (3.40, 1.22), (2.20, 1.24), (2.05, 1.02), (1.80, .90), (1.62, 1.10), (1.36, 1.0), (1.20, 1.18), (.574, 1.24)], [(3.40, HI), (2.25, HI), (2.25, .70), (3.05, .70), (3.40, .86)], (2.35, 1.27), -14, 28),
    ('rear', 1): ([(.554, 1.24), (-.90, 1.23), (-1.02, 1.06), (-1.30, 1.14), (-1.55, .90), (-1.84, 1.05), (-2.05, .84), (-2.30, 1.12), (-3.32, 1.14)], [(-.05, HI), (-.82, HI), (-.82, .74), (-.60, .68), (-.05, .70)], (-.44, 1.27), 0, 38),
    ('rear', -1): ([(.554, 1.02), (.30, .90), (.05, 1.12), (-.25, 1.20), (-.80, 1.23), (-2.10, 1.24), (-2.30, 1.06), (-2.70, 1.16), (-3.32, 1.10)], [(-.90, HI), (-2.05, HI), (-2.05, .70), (-1.70, .76), (-1.35, .68), (-.90, .72)], (-1.96, 1.27), -22, 22)}
for e in HALVES: both(f'skirt_*_{e}', lambda t: torn_skirt(*EDGES[e, t]), step=1)

# engine deck: both grilles blown out from below, a torn panel lying in the hole. The gun passes 2 cm above the deck, so nothing sticks up
Z = deck(-3)
body = prism([(DECK[0], 1.34), (DECK[0], Z - .012), (-1.94, Z - .012), (DECK[1], deck(DECK[1]) - .012), (DECK[1], 1.34)], 'x', -W, W); recess(body, facing(body, (0, 0, 1)), .10, .24, rim='soot', wall='soot', floor='black')
hole = [(-.93, -2.10), (-.70, -2.02), (-.52, -2.12), (-.28, -2.03), (-.12, -2.18), (.10, -2.10), (.30, -2.22), (.52, -2.08), (.80, -2.14), (.90, -2.34), (.72, -2.50), (.60, -2.72), (.36, -2.62), (.14, -2.84), (-.14, -2.70), (-.36, -2.90), (-.58, -2.72), (-.84, -2.78), (-.94, -2.52), (-.86, -2.30)]
def rimmed(P, k, c=None):
    c = np.mean(P, 0) if c is None else np.array(c); return [tuple(c + (np.array(p) - c) * (k + .05 * (i % 2))) for i, p in enumerate(P)]
def collar(P, Q, z0, z1, tag):
    """Flat ring between the closed lines P (inside) and Q (outside), point for point."""
    n = len(P); m = M([(*p, z) for L in (P, Q) for z in (z0, z1) for p in L]); at = lambda l, z, i: (2 * l + z) * n + i % n
    for i in range(n): m.F += [((at(0, 1, i), at(0, 1, i + 1), at(1, 1, i + 1), at(1, 1, i)), tag), ((at(1, 0, i), at(1, 0, i + 1), at(0, 0, i + 1), at(0, 0, i)), tag), ((at(1, 1, i), at(1, 1, i + 1), at(1, 0, i + 1), at(1, 0, i)), tag), ((at(0, 0, i), at(0, 0, i + 1), at(0, 1, i + 1), at(0, 1, i)), tag)]
    m.S = {i: (i % 4,) for i in range(4 * n)}; return m.outward()
frame = [(-W, -1.94), (-.70, -1.94), (-.52, -1.94), (-.28, -1.94), (-.12, -1.94), (.10, -1.94), (.30, -1.94), (.52, -1.94), (W, -1.94), (W, -2.34), (W, -2.60), (W, DECK[0]), (.36, DECK[0]), (.14, DECK[0]), (-.14, DECK[0]), (-.36, DECK[0]), (-.58, DECK[0]), (-W, DECK[0]), (-W, -2.52), (-W, -2.30)]
slats = join(*(box(-.26, .26, y, y + .045, -.012, .012, 'metal') for y in (-.20, -.11, -.02, .07, .16)), *(box(x, x + .05, -.25, .25, -.016, .016, 'burnt') for x in (-.29, .25)))
broken('engine_deck', join(body, collar(hole, frame, Z - .014, Z, ''), collar(hole, rimmed(hole, 1.22), Z - .002, Z + .005, 'soot'), slats.copy().rot('x', 9).rot('z', 24).move((-.42, -2.44, 1.60)), slats.rot('y', 8).rot('z', -31).move((.44, -2.38, 1.60)),
    cyl((0, -2.46, 1.42), (0, -2.46, 1.56), .19, 14, 'metal'), cyl((0, -2.46, 1.55), (0, -2.46, 1.575), .10, 12, 'burnt'), box(-.12, .54, -1.90, -1.70, 1.59, 1.625, 'soot').rot('x', -11.7, (0, -1.80, 1.62)).move((0, 0, .008)), sheet([(-.86, -1.98, Z + .008), (-.62, -1.95, Z + .008), (-.70, -2.10, Z - .03)]), sheet([(.56, -2.68, Z + .008), (.78, -2.60, Z + .008), (.82, -2.84, Z + .014), (.62, -2.90, Z + .014)], .012, '-1')))

# driver's hatch: lid slid off to the left, opening black, two periscopes smashed
lid = loft([[(x * .86, (y - 2.25) * .86, 0) for x, y in DP], [(x * .74, (y - 2.25) * .74, .025) for x, y in DP]]); lid.S = {}
broken('driver_hatch', join(driver_seat(), lid.rot('z', 33).rot('x', -6).move((-.34, 2.20, 1.405)), scope(.15, .08, (.20, 2.32), -40, 1.36, 1.42), sheet([(-.02, 2.42, 1.40), (.10, 2.44, 1.40), (.06, 2.52, 1.425)], .012, 'glass'), sheet([(.26, 2.10, 1.40), (.36, 2.08, 1.40), (.34, 2.20, 1.41)])), step=0)
# headlights: box crushed, lamp shot out
both('headlight_*', lambda t: join(box(.70, .90, 3.64, 3.82, glacis(3.82) - .02, 1.185), box(.72, .88, 3.66, 3.80, 1.18, 1.195, 'black'), box(-.09, .09, -.07, .07, -.01, .01).rot('y', 22 + 6 * t).rot('z', 14 * t).move((.76, 3.72, 1.235)), burst((.84, 3.72, 1.20), (.85, 3.80, 1.21), .045, .02, .03, 5), sheet([(.78, 3.86, 1.17), (.84, 3.88, 1.165), (.80, 3.92, 1.18)], .008, 'lamp'), sheet([(.64, 3.76, 1.18), (.70, 3.80, 1.18), (.66, 3.85, 1.20)])), step=1)

# main gun: tube split behind the evacuator and knocked aside, the front half gone
q = math.radians(9); d = np.array((math.sin(q), math.cos(q), .08)); c = np.array((0, 3.22, GZ))
broken('gun', join(barrel(BARREL[:4]), burst(c - d * .06, c + d * .72, .135, .10, .19, 7, '1'), cyl(c + d * .56, c + d * .60, .143, 14, 'soot')), 'gun', step=2)
# loader's machine gun: barrel shot off, the rest hanging over the ring
broken('loader_mg', join(box(GX - .06, GX + .06, .245, .335, 2.285, 2.33, 'metal'), rod((GX, .29, 2.32), (GX + .05, .27, 2.46), .028, 8, 'metal'), join(box(-.035, .035, -.21, .21, -.05, .05, 'gun'), box(-.028, .028, -.36, -.21, -.06, .02, 'dark'), burst((0, .20, 0), (.02, .42, .01), .020, .02, .04, 5, 'gun'), box(-.17, -.05, -.02, .10, -.09, .02, 'burnt')).rot('z', -58).rot('y', 14).move((GX + .08, .22, 2.45))), 'loader_mg')
# remote weapon station: gun and sight gone, cradle torn open
broken('crows', join(cyl((QX, QY, 2.45), (QX, QY, 2.53), .19, 14, '-1'), cyl((QX, QY, 2.52), (QX, QY, 2.60), .12, 10, 'burnt'), prism([(-.16, -.13), (.19, -.13), (.16, -.02), (.19, .05), (.08, .14), (.02, .08), (-.08, .13), (-.16, .06)], 'z', -.03, .03).rot('x', 7).move((QX, QY, 2.63)), prism([(-.10, -.08), (.12, -.09), (.09, .04), (0, .03), (-.07, .07)], 'z', .03, .036, 'soot').rot('x', 7).move((QX, QY, 2.63)),
    join(box(-.055, .055, -.30, .22, -.08, .08, 'gun'), burst((0, .20, 0), (.01, .46, 0), .036, .03, .06, 5, 'gun')).rot('z', 47).rot('x', -6).move((QX - .06, QY - .06, 2.75)), box(-.10, .10, -.12, .12, -.08, .08).rot('z', 25).rot('y', 18).move((QX + .32, QY + .02, 2.62)), sheet([(QX + .30, QY + .16, 2.66), (QX + .42, QY + .14, 2.66), (QX + .40, QY + .26, 2.70)], .01, 'glass'), sheet([(QX - .20, QY - .10, 2.60), (QX - .34, QY - .02, 2.58), (QX - .28, QY + .10, 2.64), (QX - .18, QY + .06, 2.64)])), 'crows', step=1)
# gunner's sight: roof burst round the window, glass out. The rear half still carries the weapon station
rim = [(SX1, .72), (.98, .80), (.90, .70), (.80, .82), (.70, .76), (.60, .88), (.50, .80), (SX0, .90)]
broken('gunner_sight', join(box(SX0 - .03, SX1 + .03, SY0 - .03, SY1 + .03, 2.13, 2.205, '-1'), prism([(SX0, SY0), (SX1, SY0), *rim], 'z', 2.20, SZ), box(SX0 + .02, SX1 - .02, .70, SY1 - .02, 2.20, 2.215, 'black'),
    prism([*rim, *[(x, y - .07 - .03 * (i % 2)) for i, (x, y) in enumerate(rim)][::-1]], 'z', SZ - .002, SZ + .004, 'soot'), prism([(.70, 2.20), (SY1, 2.20), (SY1, 2.30), (.95, 2.26), (.86, 2.36), (.70, SZ - .01)], 'x', SX0, SX0 + .03), prism([(.68, 2.20), (SY1, 2.20), (SY1, 2.26), (.90, 2.32), (.80, 2.28), (.68, SZ - .01)], 'x', SX1 - .03, SX1),
    sheet([(.48, 1.05, 2.22), (.62, 1.08, 2.22), (.56, 1.20, 2.25), (.44, 1.16, 2.24)]), sheet([(.74, .92, 2.23), (.86, .90, 2.23), (.82, 1.0, 2.26)], .01, 'glass'), sheet([(.56, .94, 2.23), (.66, .97, 2.23), (.60, 1.02, 2.25)], .01, 'glass'), box(-.012, .012, -.10, .10, -.09, .09).rot('z', 38).move((1.02, 1.10, 2.30))), 'turret', step=1)
# commander's viewer: head cracked open, window gone
broken('citv', join(cyl((VX, VY, 2.28), (VX, VY, 2.36), .20, 12), prism([(VX + r * math.cos(math.radians(a)), VY + r * math.sin(math.radians(a))) for a, r in ((150, .16), (185, .165), (215, .165), (250, .165), (285, .165), (320, .165), (350, .15), (330, .07), (270, .05), (210, .08))], 'z', 2.35, 2.52), prism([(VX + r * math.cos(math.radians(a)), VY + r * math.sin(math.radians(a))) for a, r in ((20, .15), (60, .165), (100, .14), (140, .16), (170, .09), (260, .03))], 'z', 2.352, 2.366, 'black'),
    prism([(VX + r * math.cos(math.radians(a)), VY + r * math.sin(math.radians(a))) for a, r in ((160, .15), (185, .16), (215, .16), (240, .12), (210, .09))], 'z', 2.52, 2.526, 'soot'), sheet([(VX - .06, VY + .06, 2.38), (VX + .05, VY + .05, 2.38), (VX + .02, VY + .15, 2.42)], .01, 'glass'), box(-.10, .10, -.06, .06, -.04, .04).rot('z', 40).rot('y', 20).move((VX + .13, VY + .20, 2.31))), 'citv', step=1)
# smoke launchers: racks twisted, two tubes burst, the rest gone
def wrecked(t):
    a = math.radians(24 + 10 * t); d = np.array((math.sin(a), math.cos(a), .22)); p = np.array((1.36, .72, 2.10)); e = np.array((math.sin(a + .7), math.cos(a + .7), .05))
    return join(prism([(1.20, .56), (1.40, .56), (1.56, .62), (1.50, .68), (1.52, .76), (1.42, .72), (1.36, .80), (1.28, .74), (1.20, .76)], 'z', 1.98, 2.08), box(1.18, 1.34, .57, .68, 1.94, 2.02, '-1'), prism([(1.26, .60), (1.40, .59), (1.48, .66), (1.38, .69), (1.30, .72)], 'z', 2.08, 2.086, 'soot'), burst(p - d * .06, p + d * .12, .044, .025, .05, 5, 'burnt'), burst(p + (.12, -.04, -.01) - e * .06, p + (.12, -.04, -.01) + e * .10, .044, .03, .05, 5, 'metal'))
both('smoke_launcher_*', wrecked, 'turret', step=1)
# blow-out panels: vented as they should, one gone, the other bent back over the rack; roof scorched round the opening
O4 = [(-.74, -1.70), (.74, -1.70), (.74, -.78), (-.74, -.78)]
jag = [(-.72, -1.68), (-.30, -1.71), (.10, -1.67), (.40, -1.72), (.72, -1.68), (.70, -1.40), (.73, -1.10), (.71, -.80), (.30, -.77), (-.05, -.81), (-.40, -.77), (-.71, -.80), (-.73, -1.12), (-.70, -1.42)]
out = lambda k: [(x * (1.15 + k * (i % 2)), -1.24 + (y + 1.24) * (1.16 + k * (i % 2))) for i, (x, y) in enumerate(jag)]
broken('blowout_panels', join(collar(jag, [(x, max(y, -1.785)) for x, y in out(.05)], RB - .02, RB + .006, 'soot'), box(-.70, .70, -1.66, -.82, 2.125, 2.135, 'burnt'), *(cyl((x, -1.24 + .20 * (i % 2), 2.13), (x, -1.24 + .20 * (i % 2), 2.165), .075, 10, 'soot') for i, x in enumerate((-.52, -.30, -.08, .14, .36, .56))),
    join(box(-.36, .36, -.30, .22, -.016, .016), prism([(-.36, .22), (.36, .22), (.30, .34), (.12, .27), (-.02, .37), (-.20, .28)], 'z', -.012, .012, 'burnt')).rot('x', -20).rot('z', 13).move((-.52, -1.80, 2.41))), 'turret', step=2)
COMPONENT_NODES = {k: v[1] for k, v in COMPONENT.items()}
BROKEN = {**{k: [k + '_broken'] for k in COMPONENT if k != 'smoke_launchers'}, 'smoke_launchers': ['smoke_launcher_left_broken', 'smoke_launcher_right_broken']}
assert {n for v in BROKEN.values() for n in v} == {q['name'] for q in PARTS if q['kit'] == 'damage'} and {n for v in COMPONENT_NODES.values() for n in v} <= {q['name'] for q in PARTS if q['kit'] is None}

# ---------------------------------------------------------------- pictures: what is drawn apart from the hull and from the turret
GEAR = {f'{s}_{e}': [f'{k}_{s}_{i}' for i in w for k in ('wheel', 'arm')] + [f'{end}_{s}'] for s in SIDES for e, w, end in (('front', (1, 2), 'idler'), ('rear', (6, 7), 'sprocket'))}      # what no damage takes off belongs to the picture of the track
HULL_FIT = ['engine_deck', 'driver_hatch', 'headlight_left', 'headlight_right']
HATCHES = {'commander_hatch': ['commander_hatch_lid', 'commander_hatch_grip'], 'loader_hatch': ['loader_hatch_lid', 'loader_hatch_fittings']}
TURRET_ORDER = ['gun', 'turret', 'smoke_launchers', 'blowout_panels', 'loader_hatch', 'commander_hatch', 'gunner_sight', 'citv', 'loader_mg', 'crows']      # fills, lowest first
NO_PICTURE = ('antenna_whip_left', 'antenna_whip_right')          # thinner than a pixel, they would only swell the outline
