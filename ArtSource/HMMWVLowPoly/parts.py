"""HMMWV M998A1 and its upgrade kits (soft top, four-door hard cab, Avenger, LOSAT), authored by hand from dimensions read off the reference renders and sections. No reference vertex is copied.
Metres, +X starboard, +Y nose, +Z up, origin on the ground under the middle of the reference. add(name, mesh, node, tone, kit): node = moving group, kit = can be taken off."""
import numpy as np
from geom import M, Soup, loft, prism, box, tube, rod, ring, recess, facing, inset, clip

PARTS = []
AXLE = {'front': 1.807, 'back': -1.495}; HUB = .452
PIVOT = {'hull': (0, 0, 0), 'hood': (0, 2.27, .88), 'tailgate': (0, -2.29, .855), 'steering_wheel': (-.78, .69, 1.29)}
PIVOT['turret'] = (0, -1.0, 1.31); PIVOT['launcher'] = (0, -1.31, 2.20)
PIVOT['flap'] = (0, .985, 1.907); PIVOT['sight'] = (0, -.05, 2.36)
PARENT = {'launcher': 'turret'}                                           # every other node hangs from the root
for k, s in (('l', -1), ('r', 1)):
    PIVOT[f'door_front_{k}'] = (s * 1.105, .915, 1.0); PIVOT[f'door_back_{k}'] = (s * 1.105, -.005, 1.0)
    PIVOT[f'steer_{k}'] = PIVOT[f'wheel_front_{k}'] = (s * .95, AXLE['front'], HUB); PIVOT[f'wheel_back_{k}'] = (s * .95, AXLE['back'], HUB); PARENT[f'wheel_front_{k}'] = f'steer_{k}'


def add(name, m, tone, node='hull', kit=None):
    if m.closed: m.outward()
    PARTS.append(dict(name=name, mesh=m, tone=tone, node=node, kit=kit))


def pair(name, m, tone, node='hull', kit=None):
    """m is the starboard (+X) part."""
    one = node in ('hull', 'hood', 'tailgate')
    add(name + '_r', m, tone, node if one else node + '_r', kit); add(name + '_l', m.mirror(), tone, node if one else node + '_l', kit)


def tagged(m, tags):
    """tags: {edge of the extruded outline: tag}"""
    m.F = [(f, tags.get(m.S[i][0], t) if i in m.S else t) for i, (f, t) in enumerate(m.F)]; return m


def slope(m, f):
    """Slide a mesh along y by f(z)."""
    for v in m.V: v[1] += f(v[2])
    return m


def many(*ms):
    out = M()
    for m in ms: out.add(m.outward())
    return out


both = lambda P: P + [(-x, *q) for x, *q in P[::-1]]                       # half outline, bottom to top or outside in -> whole outline
W, F = 1.105, 1.285                                                       # half width; above F the sides lean in
def X(z): return W - .09 * max(0, z - F)
def side(y, z, d=0): return (X(z) - d, y, z)

# ---------------------------------------------------------------- tub: side walls with wheel arches and door openings, floor, wheel boxes, back wall
ARCH = [(-2.08, .80), (-2.0, .86), (-1.88, 1.0), (-1.70, 1.03), (-1.30, 1.03), (-1.17, .99), (-1.08, .89), (-.97, .70), (-.90, .56), (-.84, .52)]
WALL = [(-2.27, .80), *ARCH, (-.58, .467), (1.20, .475), (1.46, .97), (1.30, .97), (1.005, 1.145), (1.005, F), (.915, F), (.915, .72), (.865, .67), (.035, .67), (.035, F),
        (-.02, F), (-.02, .67), (-.60, .67), (-.69, .705), (-.835, .90), (-.945, F), (-2.27, F)]
pair('side_wall', prism(WALL, 'x', 1.055, W), 'paint:2')
WELL = [(-2.27, F), (-.945, F), (-.86, .92), (-.90, .90), (-1.0, 1.25), (-2.2, 1.25), (-2.2, .80), (-2.27, .80)]
pair('wheel_box', tagged(prism(WELL, 'x', .70, 1.056), {2: 'under', 3: 'under', 4: 'under', 5: 'under', 6: 'under'}), 'paint:2')
pair('bed_wall', tagged(prism([(-2.27, .80), (-2.27, F), (-.945, F), (-.86, .92), (-.90, .80)], 'x', .685, .701), {}), 'paint:2')
add('bed_floor', box(-.69, .69, -2.284, -.86, .89, .92).add(box(-.482, .482, -.87, .89, .89, .92)), 'paint:0')
FOOT = [(-.86, .92), (-.80, .67), (-.58, .607), (1.08, .607), (1.20, .67), (1.26, .80), (1.26, .955), (.985, 1.135), (.985, 1.29), (1.004, 1.29), (1.004, 1.15), (1.295, .975), (1.295, .78), (1.22, .60), (1.08, .49), (-.58, .49), (-.84, .56), (-.90, .90)]
pair('footwell', prism(FOOT, 'x', .48, 1.056, 'cabin'), 'dark:3'); pair('tunnel', box(.44, .482, -.87, 1.25, .49, .915), 'paint:0')
pair('seat_beam', box(.48, 1.056, -.035, .05, .85, .918), 'paint:1')
add('bulkhead', box(-.482, .482, .885, .905, .89, 1.29), 'dark:2')
add('back_wall', tagged(prism(both([(1.10, .80), (1.10, F), (.80, F), (.80, 1.17), (.72, .94), (.69, .90)]), 'y', -2.31, -2.265), {j: 'wall' for j in range(2, 9)}), 'paint:2')
add('cowl', loft([[(x, y, z) for x, y in ((-w, .87), (w, .87), (w, 1.006), (-w, 1.006))] for w, z in ((W, F - .002), (X(1.378), 1.378))]), 'paint:1')
pair('front_well', box(.43, .66, 1.32, 2.24, .84, 1.12), 'dark:0')

# ---------------------------------------------------------------- tailgate, back lights
g = prism(both([(.70, .875), (.70, 1.17), (.62, 1.235)]), 'y', -2.318, -2.285)
add('tailgate_slab', g, 'paint:2', 'tailgate')
add('tailgate_panel', prism(both([(.50, .955), (.50, 1.19)]), 'y', -2.3225, -2.30), 'paint:1', 'tailgate')
add('tailgate_rail', box(-.79, .79, -2.335, -2.255, 1.18, 1.288), 'paint:3', 'tailgate')
pair('tailgate_hinge', box(.42, .55, -2.335, -2.30, .81, .925), 'paint:1')
pair('tail_lamp', tube((.895, -2.30, 1.055), (.895, -2.33, 1.055), [(0, .072), (1, .066)], 8), 'lamp:0')
pair('tail_marker', tube((1.045, -2.30, .965), (1.045, -2.325, .965), [(0, .045), (1, .04)], 8), 'lamp:0')
pair('side_marker_back', tube((1.10, -2.225, .98), (1.122, -2.225, .98), [(0, .05), (1, .045)], 8), 'lamp:0')
add('fuel_cap', prism([(-1.13, 1.06), (-1.09, 1.03), (-1.05, 1.03), (-1.01, 1.07), (-1.01, 1.17), (-1.05, 1.215), (-1.09, 1.215), (-1.13, 1.17)], 'x', 1.10, 1.11), 'dark:2')

# ---------------------------------------------------------------- windscreen
WS = lambda z: .955 - (z - 1.375) * .14
FRAME = [(0, 1.375), (1.095, 1.375), (1.056, 1.80), (1.036, 1.85), (.99, 1.885), (.92, 1.905), (0, 1.905)]; PANE = [(.045, 1.43), (1.01, 1.43), (.975, 1.78), (.92, 1.835), (.045, 1.835)]
s = Soup(); front = lambda x, z, d: (x, WS(z) - d, z); rear = lambda x, z, d: (x, WS(z) - .05 + d, z)
s.panel(front, FRAME, hole=PANE, depth=.015).panel(rear, FRAME, hole=PANE, depth=.015)
for a, b in zip(FRAME, FRAME[1:]): s.face([front(*a, 0), front(*b, 0), rear(*b, 0), rear(*a, 0)])
s = s.mirrored().weld(); assert s.closed
add('windscreen', s, 'paint:1')
pair('mirror_arm', box(1.05, 1.31, .925, .945, 1.775, 1.80).add(box(1.08, 1.31, .925, .945, 1.42, 1.445)).add(box(1.29, 1.31, .925, .945, 1.42, 1.80)), 'dark:2')
pair('mirror_head', box(1.14, 1.28, .875, .925, 1.455, 1.755), 'dark:1'); pair('mirror_glass', box(1.155, 1.265, .8735, .88, 1.475, 1.735), 'lamp:2')

# ---------------------------------------------------------------- hood: tilts forward with grille and lights. y, middle z, crease x z, fender behind the crease, fender edge z, lower edge z
HOOD = [(1.012, 1.335, 1.050, 1.315, 1.062, 1.300, 1.250, 1.200, 1.140), (1.225, 1.333, 1.050, 1.315, 1.062, 1.300, 1.250, 1.200, 1.010), (1.31, 1.328, 1.050, 1.312, 1.062, 1.295, 1.250, 1.205, .965),
        (1.46, 1.317, 1.020, 1.302, 1.045, 1.268, 1.245, 1.210, .965), (1.55, 1.310, .990, 1.297, 1.018, 1.253, 1.235, 1.205, 1.03), (1.68, 1.299, .945, 1.286, .975, 1.240, 1.225, 1.195, 1.07),
        (1.85, 1.275, .875, 1.262, .905, 1.222, 1.210, 1.180, 1.075), (2.00, 1.247, .815, 1.235, .845, 1.203, 1.190, 1.165, 1.06), (2.10, 1.222, .775, 1.210, .805, 1.184, 1.172, 1.150, 1.02),
        (2.20, 1.190, .735, 1.180, .765, 1.163, 1.155, 1.130, .90), (2.31, 1.145, .690, 1.138, .718, 1.130, 1.126, 1.105, .87)]
def zh(y): return float(np.interp(y, [h[0] for h in HOOD] + [2.335], [h[1] for h in HOOD] + [1.13]))
def flank(h):
    y, zc, xa, za, xb, zb, z4, z5, z6 = h; t = .028
    return [(x, y, z) for x, z in ((.67, zc), (xa, za), (xb, zb), (1.078, z4), (W, z5), (W, z6), (W - t, z6), (W - t, z5 - .012), (1.06, z4 - t), (xb - .02, zb - t), (xa - .02, za - t), (.67, zc - t))]
def under(m, js): return tagged(m, {j: 'bay' for j in js})
add('hood_mid', under(loft([[(-.67, y, z), (.67, y, z), (.67, y, z - .028), (-.67, y, z - .028)] for y, z in [(h[0], h[1]) for h in HOOD] + [(2.335, 1.13)]]), (2,)), 'paint:2', 'hood')
add('hood_side_r', under(loft([flank(h) for h in HOOD[1:]]), range(5, 11)), 'paint:2', 'hood'); add('hood_side_l', under(loft([flank(h) for h in HOOD]).mirror(), range(5, 11)), 'paint:2', 'hood')
add('hood_patch', box(.67, .79, HOOD[0][0], 1.226, 1.27, 1.332), 'paint:2', 'hood')
add('intake_box', box(.77, 1.1055, 1.0, 1.227, 1.0, F), 'paint:1')
add('intake_cap', tube((.915, 1.112, F - .01), (.915, 1.112, 1.36), [(0, .075), (.3, .075), (.31, .10), (.8, .10), (1, .075)], 12), 'paint:3')
LOUVRE = [1.64, 1.75, 1.85, 1.95, 2.05, 2.15, 2.22, 2.31]
add('louvre_frame', loft([[(x, y, zh(y) + d) for x, d in ((-.40, -.01), (-.40, .012), (.40, .012), (.40, -.01))] for y in LOUVRE]), 'paint:3', 'hood')
g = M()
for k in range(6):
    y = 1.715 + k * .097; g.add(loft([[(x, q, zh(q) + d) for x, d in ((-.345, .0), (-.345, .0145), (.345, .0145), (.345, .0))] for q in (y - .024, y + .024)]).outward())
add('louvre_slots', g, 'dark:2', 'hood')
g = M()                                                                   # lifting eyes
P = [(1.69, 1.27), (1.69, 1.33), (1.735, 1.362), (1.815, 1.362), (1.86, 1.32), (1.86, 1.24)]; Q = [(1.835, 1.25), (1.835, 1.31), (1.805, 1.338), (1.745, 1.338), (1.715, 1.32), (1.715, 1.27)]
pair('lift_eye', prism(P + Q, 'x', .468, .496), 'paint:2', 'hood')
add('grille', prism(both([(1.085, .87), (1.085, 1.10), (1.07, 1.122), (.67, 1.128)]), 'y', 2.29, 2.335), 'paint:2', 'hood')
g = M()
for k in range(-3, 4):
    c = k * .105; g.add(prism([(c + x, z) for x, z in ((-.04, .925), (-.018, .888), (.018, .888), (.04, .925), (.04, 1.07), (.018, 1.105), (-.018, 1.105), (-.04, 1.07))], 'y', 2.30, 2.339).outward())
add('grille_slots', g, 'dark:1', 'hood')
def lamp(name, x, z, R, r, tone, sides=(1, -1)):
    for sd in sides:
        k = 'r' if sd > 0 else 'l'; add(f'{name}_rim_{k}', tube((sd * x, 2.32, z), (sd * x, 2.36, z), [(0, R), (1, R)], 10), 'paint:3', 'hood'); add(f'{name}_{k}', tube((sd * x, 2.34, z), (sd * x, 2.37, z), [(0, r), (1, r * .85)], 10), tone, 'hood')
lamp('headlight', .525, 1.0, .105, .085, 'lamp:2'); lamp('turn_signal', .95, 1.08, .07, .052, 'lamp:1'); lamp('blackout_lamp', .795, 1.085, .06, .035, 'dark:1', (-1,))
pair('side_marker_front', tube((1.10, 2.235, 1.05), (1.122, 2.235, 1.05), [(0, .048), (1, .043)], 8), 'lamp:1', 'hood')
add('radiator', prism([(1.58, .97), (1.58, 1.24), (1.70, 1.255), (2.25, 1.10), (2.25, .86)], 'x', -.40, .40), 'dark:1'); add('engine', box(-.30, .30, 1.05, 1.52, .62, 1.20), 'dark:2')

# ---------------------------------------------------------------- bumpers, tow points, brush guard
add('bumper', prism([(-.55, .80), (.55, .80), (.42, .615), (-.42, .615)], 'y', 2.27, 2.345), 'paint:1')
def shackle(y, dy): return prism([(.385, .73), (.385, .635), (.42, .592), (.47, .592), (.505, .635), (.505, .73), (.475, .73), (.475, .645), (.46, .625), (.43, .625), (.415, .645), (.415, .73)], 'y', y, y + dy)
pair('shackle_front', shackle(2.345, .03), 'dark:3'); pair('shackle_back', shackle(-2.345, .03), 'dark:3')
add('bumper_back', tube((-.50, -2.255, .705), (.50, -2.255, .705), [(0, .07), (1, .07)], 8), 'dark:2')
add('pintle', prism([(-2.25, .67), (-2.25, .75), (-2.36, .775), (-2.41, .74), (-2.41, .67), (-2.37, .64)], 'x', -.035, .035), 'dark:3')
q = both([(1.0, .845), (1.075, .92), (1.075, 1.19), (1.0, 1.265)]); q = [(x, z) for x, z in q]
def bar(y0, y1, P, t):
    """Closed flat bar bent round a convex outline."""
    I = inset(P, t); n = len(P); V = [(x, y, z) for Q, y in ((P, y0), (P, y1), (I, y1), (I, y0)) for x, z in Q]
    return M(V, [((k * n + j, k * n + (j + 1) % n, (k + 1) % 4 * n + (j + 1) % n, (k + 1) % 4 * n + j), '') for k in range(4) for j in range(n)]).outward()
add('guard_frame', bar(2.378, 2.41, q, .034), 'paint:3', kit='guard')
pair('guard_post', box(.593, .627, 2.372, 2.404, .62, 1.25).add(box(.56, .60, 2.27, 2.39, .62, .79)).add(box(.60, .62, 2.32, 2.38, 1.10, 1.13)), 'paint:2', kit='guard')

# ---------------------------------------------------------------- soft top: canvas over the cab, canvas over the bed, back curtain with a window
ARC, IN = [(1.058, 1.80), (1.046, 1.855), (1.0, 1.897), (.92, 1.92)], [(1.043, 1.80), (1.031, 1.845), (.99, 1.88), (.915, 1.902)]
def hide(P, I, at): return [at(x, z) for x, z in both(P)] + [at(x, z) for x, z in both(I)[::-1]]        # outside, then back along the inside
add('top_cab', loft([hide(ARC, IN, lambda x, z: (x, y, z + d)) for y, d in ((.908, 0), (.68, -.017), (.45, 0), (.22, -.017), (0, 0), (-.2, -.017), (-.41, 0), (-.6, -.017), (-.83, 0))]), 'canvas:2', kit='top')
LOW, LIN = [(1.115, 1.238), *ARC], [(1.10, 1.238), *IN]; back = lambda z: -2.25 - (1.92 - z) * .096
R = [hide(LOW, LIN, lambda x, z: (x, -.955 if z < 1.3 else -.955 + (z - 1.238) * .235 if z < 1.81 else -.815, z))]
R += [hide(LOW, LIN, lambda x, z: (x, y, z + d * (z > 1.3))) for y, d in ((-1.05, 0), (-1.38, -.013), (-1.72, 0), (-2.0, -.013))] + [hide(LOW, LIN, lambda x, z: (x, back(z), z))]
add('top_bed', loft(R), 'canvas:2', kit='top')
add('top_curtain', slope(prism(both(LOW), 'y', -.014, 0), back), 'canvas:2', kit='top')
g = slope(prism([(-.45, 1.44), (.45, 1.44), (.45, 1.77), (-.45, 1.77)], 'y', -.036, 0), back); recess(g, facing(g, (0, -1, 0)), .03, .01)
add('curtain_window', g, 'canvas:1', kit='top')
def band(y, w): return loft([hide([(x + .006, z) if z < 1.81 else (x + .005, z + .005) for x, z in ARC[:2]] + [(x + .003, z + .007) for x, z in ARC[2:]], IN, lambda x, z: (x, q, z)) for q in (y - w, y + w)])
for i, y in enumerate((.45, 0, -.41)): add(f'top_bow_{i + 1}', band(y, .035), 'canvas:3', kit='top')
add('top_seam', band(-.83, .05), 'canvas:3', kit='top')
for i, y in enumerate((-.90, -2.20)): add(f'hoop_{i + 1}', many(*(rod(a, b, .02, 6) for a, b in (((1.075, y, 1.28), (1.02, y, 1.82)), ((1.02, y, 1.82), (.90, y, 1.885)), ((.90, y, 1.885), (-.90, y, 1.885)), ((-.90, y, 1.885), (-1.02, y, 1.82)), ((-1.02, y, 1.82), (-1.075, y, 1.28))))), 'dark:3', kit='top')
pair('post', box(.99, 1.04, -.015, .03, 1.28, 1.86), 'dark:3', kit='top')


# ---------------------------------------------------------------- canvas doors: slabs a finger proud of the wall, dark gap all round
def slab(P, window, thick=.05, out=.012):
    P = inset(P, .012); s = Soup(); A = lambda u, v, d: side(u, v, d - out)
    n = {}
    for a, b in zip(P, P[1:] + P[:1]):
        if min(a[1], b[1]) < F < max(a[1], b[1]): n[a] = (a[0] + (b[0] - a[0]) * (F - a[1]) / (b[1] - a[1]), F)
    for j, q in enumerate((clip(P, F, True), clip(P, F, False))): s.panel(A, q, hole=None if j else window, group=j).face([side(*p, thick - out) for p in q], 'cabin')
    for a, b in zip(P, P[1:] + P[:1]):
        m = [n[a]] if a in n else []; s.face([A(*p, 0) for p in (a, *m, b)] + [side(*p, thick - out) for p in (b, *m, a)], 'edge')
    m = s.weld(); assert not s.open, s.open[:4]
    return m
def on_side(y0, y1, z0, z1, h, off=0):
    P = [(y0, z0), (y1, z0), (y1, z1), (y0, z1)]; return loft([[side(*p, .01 - off) for p in P], [side(*p, -off - h) for p in P]])
pair('door_front_slab', slab([(.03, .665), (.865, .665), (.915, .715), (.915, 1.79), (.875, 1.832), (.03, 1.832)], [(.14, 1.41), (.75, 1.41), (.73, 1.72), (.68, 1.765), (.14, 1.765)]), 'canvas:2', 'door_front', 'doors')
pair('door_back_slab', slab([(-.61, .665), (-.02, .665), (-.02, 1.832), (-.80, 1.832), (-.945, 1.285 + 1e-3), (-.835, .895), (-.69, .70)], [(-.76, 1.41), (-.13, 1.41), (-.13, 1.765), (-.65, 1.765)]), 'canvas:2', 'door_back', 'doors')
pair('door_front_handle', on_side(.09, .23, 1.20, 1.235, .045, .012), 'dark:1', 'door_front', 'doors'); pair('door_back_handle', on_side(-.87, -.73, 1.20, 1.235, .045, .012), 'dark:1', 'door_back', 'doors')
pair('hinge_front', on_side(.85, .915, .80, .845, .024).add(on_side(.85, .915, 1.155, 1.20, .024)), 'canvas:2', kit='doors'); pair('hinge_back', on_side(-.09, -.032, .80, .845, .024).add(on_side(-.09, -.032, 1.235, 1.28, .024)), 'canvas:2', kit='doors')
pair('door_gap', loft([[side(y, z, d) for y, d in ((-.03, .03), (.045, .03), (.045, -.003), (-.03, -.003))] for z in (.67, F, 1.835)]), 'dark:1', kit='doors')
pair('door_gap_back', loft([[side(y + e, z, d) for e, d in ((-.045, .045), (.045, .045), (.045, .03), (-.045, .03))] for y, z in ((-.945, F - .02), (-.80, 1.83))]), 'dark:1', kit='doors')

# ---------------------------------------------------------------- hard cabs. rigid_doors: front doors of all hard cabs; rear_doors: back doors; crew: roof and back wall, bed left open; short_cab: two doors, back half closed in
def roof(y0, y1): return loft([hide(ARC, IN, lambda x, z: (x, y, z)) for y in (y0, y1)])
def rigid(P, window): return slab(P, window, .06, .02)
pair('rigid_front_slab', rigid([(.03, .665), (.865, .665), (.915, .715), (.915, 1.79), (.875, 1.832), (.03, 1.832)], [(.14, 1.41), (.75, 1.41), (.73, 1.72), (.68, 1.765), (.14, 1.765)]), 'paint:2', 'door_front', 'rigid_doors')
pair('rigid_front_handle', on_side(.09, .23, 1.20, 1.235, .045, .02), 'dark:1', 'door_front', 'rigid_doors')
pair('rigid_front_hinge', on_side(.85, .915, .80, .845, .03).add(on_side(.85, .915, 1.155, 1.20, .03)), 'paint:2', kit='rigid_doors')
pair('rigid_gap', loft([[side(y, z, d) for y, d in ((-.03, .03), (.045, .03), (.045, -.003), (-.03, -.003))] for z in (.67, F, 1.835)]), 'dark:1', kit='rigid_doors')

BACK = lambda z: -.93 - (1.92 - z) * .105                                  # back wall of the four-door cab
pair('crew_back_slab', rigid([(-.61, .665), (-.02, .665), (-.02, 1.832), (-.80, 1.832), (-.945, 1.285 + 1e-3), (-.835, .895), (-.69, .70)], [(-.76, 1.41), (-.13, 1.41), (-.13, 1.765), (-.65, 1.765)]), 'paint:2', 'door_back', 'rear_doors')
pair('crew_back_handle', on_side(-.87, -.73, 1.20, 1.235, .045, .02), 'dark:1', 'door_back', 'rear_doors')
pair('crew_back_hinge', on_side(-.09, -.032, .80, .845, .03).add(on_side(-.09, -.032, 1.235, 1.28, .03)), 'paint:2', kit='rear_doors')
pair('crew_gap_back', loft([[side(y + e, z, d) for e, d in ((-.045, .045), (.045, .045), (.045, .03), (-.045, .03))] for y, z in ((-.945, F - .02), (-.80, 1.83))]), 'dark:1', kit='rear_doors')
pair('crew_pillar', loft([[side(y, z, d) for y, d in ((a, 0), (b, 0), (b, .05), (a, .05))] for a, b, z in ((BACK(F), -.957, F), (BACK(1.835), -.812, 1.835))]), 'paint:2', kit='crew')
add('crew_roof', roof(.908, -.93), 'paint:3', kit='crew')
add('crew_back_wall', slope(prism(both([(.68, .92), (.68, 1.24), (1.10, 1.24), (1.10, F), *ARC]), 'y', 0, .04), BACK), 'paint:2', kit='crew')
g = slope(prism([(-.37, 1.48), (.37, 1.48), (.37, 1.76), (-.37, 1.76)], 'y', -.022, .01), BACK); recess(g, facing(g, (0, -1, 0)), .03, .01)
add('crew_back_window', g, 'paint:1', kit='crew')

pair('side_fill', prism([(-.02, F), (-.02, .67), (-.60, .67), (-.69, .705), (-.835, .90), (-.945, F)], 'x', 1.055, W), 'paint:2', kit='short_cab')
add('fill_floor', box(-1.056, 1.056, -.885, -.05, .885, .93), 'paint:0', kit='short_cab')
add('short_roof', roof(.908, -.09), 'paint:3', kit='short_cab')
add('short_back_wall', prism(both([(1.05, .92), (1.05, F), (1.10, F), *ARC]), 'y', -.09, -.028), 'paint:1', kit='short_cab')

# ---------------------------------------------------------------- Avenger: pedestal and power unit on the vehicle, turret (Z), launcher with pods, gun and infrared sight (X)
def tur(name, m, tone, node='turret'): add(name, m.move((0, 0, -.065)), tone, node, 'avenger')      # reference heights: its cargo deck is 65 mm higher
def tur2(name, m, tone, node='turret'): o = m.mirror(); tur(name + '_r', m, tone, node); tur(name + '_l', o, tone, node)
add('pedestal', box(-.42, .42, -1.30, -.12, .91, 1.235, ch=.03), 'paint:1', kit='avenger')
add('turret_ring', tube((0, -1, 1.22), (0, -1, 1.312), [(0, .40), (1, .40)], 16), 'dark:3', kit='avenger')
g = box(-.65, .65, -2.96, -2.337, .84, 1.29); recess(g, facing(g, (0, 0, 1)), .07, .03, floor='bay')
add('power_unit', g, 'paint:2', kit='avenger')
g = M()
for k in range(5): g.add(box(-.57, .57, -2.865 + k * .108, -2.815 + k * .108, 1.255, 1.282).outward())
add('power_unit_slats', g, 'paint:1', kit='avenger')
def shell(x):
    y = -.27 - .10 * (abs(x) / .65) ** 2
    return [(x, -1.785, 1.375), (x, -1.785, 2.715), (x, -1.03, 2.72), (x, -.495, 2.31), (x, y, 2.31 - .72 * (y + .495)), (x, y, 1.375)]
tur('turret_shell', loft([shell(x) for x in (-.65, -.43, -.2, .2, .43, .65)]), 'paint:2')
A, B = np.array((-1.03, 2.72)), np.array((-.495, 2.31)); N = np.array((.41, .535)) / np.hypot(.41, .535)
def on_slope(t, d): return tuple(A + (B - A) * t + N * d)
tur('canopy_front', prism([on_slope(.07, -.01), on_slope(.93, -.01), on_slope(.93, .012), on_slope(.07, .012)], 'x', -.57, .57), 'glass:0')
tur('canopy_top', box(-.57, .57, -1.36, -1.085, 2.70, 2.732), 'glass:0')
tur('sight_hood', prism([(-.42, 2.20), (-.275, 2.10), (-.275, 2.17), (-.40, 2.335), (-.45, 2.28)], 'x', -.26, .26), 'dark:3')
tur2('launch_arm', box(.64, .675, -1.73, -1.51, 1.95, 2.62), 'dark:3', 'launcher')
tur2('pod', prism([(.71, 2.38), (1.05, 2.38), (1.09, 2.42), (1.09, 2.71), (1.05, 2.75), (.71, 2.75), (.67, 2.71), (.67, 2.42)], 'y', -2.08, -.54), 'paint:3', 'launcher')
tur2('pod_tubes', many(*(tube((x, -2.09, z), (x, -.53, z), [(0, .054), (1, .054)], 8) for x in (.795, .965) for z in (2.475, 2.655))), 'dark:1', 'launcher')
tur('gun_cradle', prism([(.66, 1.95), (.92, 1.95), (.92, 1.85), (.865, 1.75), (.71, 1.75), (.66, 1.90)], 'y', -1.75, -1.15), 'paint:1', 'launcher')
tur('gun_receiver', box(.70, .83, -1.85, -1.19, 1.94, 2.16), 'dark:2', 'launcher'); tur('gun_barrel', tube((.79, -1.20, 2.11), (.79, -.40, 2.11), [(0, .034), (.25, .034), (.26, .022), (.75, .022), (.76, .03), (1, .03)], 8), 'dark:3', 'launcher')
tur('flir_inner', box(-.915, -.66, -1.78, -1.18, 1.87, 2.215), 'paint:1', 'launcher'); tur('flir_outer', box(-1.15, -.91, -1.74, -1.22, 1.87, 2.205), 'paint:2', 'launcher')
tur('flir_lenses', many(tube((-1.0, -1.24, 2.11), (-1.0, -1.14, 2.11), [(0, .06), (1, .06)], 8), tube((-.79, -1.20, 1.98), (-.79, -1.165, 1.98), [(0, .075), (1, .075)], 8)), 'dark:1', 'launcher')
tur('ammo_box', box(.64, .89, -.97, -.42, 1.44, 1.675), 'paint:1')
CHUTE = [(-1.42, 1.76), (-1.42, 1.56), (-1.33, 1.46), (-1.20, 1.46), (-1.08, 1.58), (-.96, 1.64)]
def across(k): a, b = np.array(CHUTE[max(k - 1, 0)]), np.array(CHUTE[min(k + 1, len(CHUTE) - 1)]); d = (b - a) / np.linalg.norm(b - a); return np.array((-d[1], d[0])) * .018
tur('feed_chute', loft([[(x, *(np.array(p) + across(k) * s)) for x, s in ((.71, -1), (.83, -1), (.83, 1), (.71, 1))] for k, p in enumerate(CHUTE)]), 'dark:3')
tur('back_unit', prism([(-1.92, 1.375), (-2.24, 1.375), (-2.24, 1.70), (-2.20, 1.905), (-1.78, 1.905), (-1.78, 1.51), (-1.86, 1.51)], 'x', -.50, .50), 'paint:1')
tur('back_vent', tube((.49, -2.0, 1.63), (.52, -2.0, 1.63), [(0, .13), (1, .12)], 8), 'dark:2')
tur('back_radio', box(-.19, .315, -2.16, -1.78, 1.90, 2.30), 'paint:2')
tur('back_wedge', prism([(-2.10, 1.90), (-2.10, 2.40), (-1.78, 2.50), (-1.78, 1.90)], 'x', .315, .475), 'paint:1')
tur('back_sensor', box(-.305, .09, -2.155, -1.78, 2.31, 2.68), 'paint:3'); tur('back_sensor_lens', tube((-.107, -2.15, 2.505), (-.107, -2.185, 2.505), [(0, .15), (1, .135)], 10), 'dark:1')
tur('back_column', box(-.50, -.31, -1.98, -1.78, 1.90, 2.22), 'paint:1')
tur2('back_brace', rod((.525, -2.19, 1.86), (.525, -1.79, 2.28), .025, 6), 'dark:3')
tur('antenna_mounts', many(tube((.47, -2.145, 2.28), (.47, -2.145, 2.58), [(0, .06), (.35, .06), (.36, .035), (1, .02)], 8), tube((-.44, -1.86, 2.20), (-.44, -1.86, 2.67), [(0, .06), (.35, .06), (.36, .035), (1, .02)], 8)), 'dark:2')
tur('antenna_whips', many(rod((.47, -2.145, 2.57), (.47, -2.145, 4.77), .008, 4), rod((-.44, -1.86, 2.66), (-.44, -1.86, 4.86), .008, 4)), 'dark:2')

# ---------------------------------------------------------------- LOSAT: raised roof box the length of the vehicle with four fixed tubes, front flap (X) that folds down over the windscreen, sight (Z)
SHOULDER = [(1.082, 2.15), (1.055, 2.24), (.99, 2.295), (.88, 2.32)]
def raised(y, z0, k=1.0): return [(x, y, 2.10 + (z - 2.10) * k if z > 2.10 else z) for x, z in both([(1.082, z0), *SHOULDER])]
add('box_long', loft([raised(y, 1.834) for y in (-2.28, .85)]), 'paint:2', kit='losat')
add('box_front', loft([raised(y, 1.90, k) for y, k in ((.85, 1), (.93, .93), (.96, .80))]), 'paint:2', kit='losat')
add('box_back', loft([[(s * X(z), -.955 + (z - 1.238) * .235 if f else -2.28, z) for s, z in ((1, F), (1, 1.84), (-1, 1.84), (-1, F))] for f in (0, 1)]), 'paint:2', kit='losat')
def stadium(x0, x1, z, r): return [(x0 - r * np.sin(a), z + r * np.cos(a)) for a in np.radians((0, 45, 90, 135, 180))] + [(x1 + r * np.sin(a), z - r * np.cos(a)) for a in np.radians((0, 45, 90, 135, 180))]
TUBES, TZ, TR = (.565, .80), 2.085, .108
pair('tube_mouth', prism(stadium(*TUBES, TZ, .145), 'y', .95, .962), 'dark:0', kit='losat'); pair('tube_tail', prism(stadium(*TUBES, TZ, .145), 'y', -2.292, -2.27), 'dark:0', kit='losat')
for n, a, b in (('cap', .95, .9645), ('nozzle', -2.302, -2.27)): pair(f'tube_{n}', many(*(tube((x, a, TZ), (x, b, TZ), [(0, TR), (1, TR)], 10) for x in TUBES)), 'paint:2', kit='losat')
pair('bay_door', box(.40, .97, -2.18, .74, 2.29, 2.334), 'paint:3', kit='losat')                  # over each pair of tubes: guessed, for the two-round packs
def flap(x, top):
    z = lambda k, d=0: 2.10 + (top - 2.10) * k + d
    out = [(.991, 1.908), (.991, 2.10), (.985, z(.84, .012)), (.945, z(.97, .02)), (.85, z(1, .026)), (.80, z(1, .026))]; inn = [(.80, z(1, .006)), (.85, z(1, .004)), (.928, z(.93, .004)), (.966, z(.80, .002)), (.966, 2.10), (.966, 1.908)]
    return [(x, *q) for q in out + inn]
add('flap_panel', tagged(loft([flap(x, h) for x, h in ((-1.075, 2.17), (-1.05, 2.24), (-.985, 2.295), (-.88, 2.32), (.88, 2.32), (.985, 2.295), (1.05, 2.24), (1.075, 2.17))]), {j: 'inside' for j in range(6, 11)}), 'paint:3', 'flap', 'losat')
c = PIVOT['sight']
add('sight_ring', tube((0, c[1], 2.31), (0, c[1], 2.36), [(0, .38), (1, .36)], 16), 'dark:3', kit='losat')
add('sight_base', tube((0, c[1], 2.35), (0, c[1], 2.395), [(0, .27), (1, .27)], 12), 'paint:1', 'sight', 'losat')
g = box(-.245, .245, c[1] - .20, c[1] + .22, 2.39, 2.70); add('sight_head', g, 'paint:3', 'sight', 'losat')
add('sight_back', prism([(c[1] - .19, 2.42), (c[1] - .36, 2.44), (c[1] - .34, 2.60), (c[1] - .19, 2.66)], 'x', -.17, .17), 'paint:1', 'sight', 'losat')
add('sight_frame', box(-.225, .225, c[1] + .21, c[1] + .228, 2.42, 2.68), 'dark:1', 'sight', 'losat')
pair('sight_window', box(.02, .205, c[1] + .21, c[1] + .236, 2.44, 2.66), 'glass:0', 'hull', 'losat')
for p in PARTS[-2:]: p['node'] = 'sight'                                  # pair() names nodes by side; both windows sit on the one sight

# ---------------------------------------------------------------- cabin
for name, y in (('front', 0), ('back', -.90)):
    kit = 'rear_seats' if y else None
    pair(f'seat_{name}_base', box(.57, .94, .17 + y, .56 + y, .60, .79), 'dark:1', kit=kit)
    pair(f'seat_{name}', prism([(.12 + y, .84), (.15 + y, .775), (.56 + y, .80), (.595 + y, .93), (.40 + y, .93), (.16 + y, .885)], 'x', .52, .99), 'seat:1', kit=kit)
    pair(f'seat_{name}_rest', prism([(.09 + y, .85), (.165 + y, .87), (.045 + y, 1.55), (-.015 + y, 1.545)], 'x', .52, .99), 'seat:0', kit=kit)
add('dash', prism([(.84, 1.30), (.93, 1.30), (.93, 1.40), (.84, 1.40)], 'x', -1.05, 1.05), 'dark:3'); add('dash_panel', box(-1.0, -.52, .80, .95, 1.10, 1.32), 'dark:2')
add('radio', box(-.32, .32, .56, .845, 1.19, 1.362), 'paint:0'); add('radio_rack', box(-.36, .36, .54, .86, 1.15, 1.19).add(box(-.34, .34, .74, .88, .91, 1.16)), 'dark:2')
c = np.array(PIVOT['steering_wheel']); w = ring((0, 0, 0), 'z', .185, .155, .025, 10)
for a in (0, 120, 240): w.add(box(.02, .165, -.012, .012, -.008, .008).rot('z', a + 90))
w.add(tube((0, 0, -.02), (0, 0, .02), [(0, .035), (1, .035)], 8)); add('steering_rim', w.rot('x', 58).move(c), 'dark:0', 'steering_wheel')
add('steering_column', rod(c, c + np.array((0, .30, -.19)), .022, 6), 'dark:1')

# ---------------------------------------------------------------- running gear
def wheel(y, seg=16):
    R = HUB; m = tube((.80, y, HUB), (W, y, HUB), [(0, R - .13), (.05, R - .028), (.12, R), (.88, R), (.96, R - .028), (1, R - .13)], seg, 'tire')
    recess(m, facing(m, (1, 0, 0)), .06, .05, wall='rim', floor='disc'); m.S = {}
    return m
for a, y in AXLE.items():
    pair(f'tyre_{a}', wheel(y), 'dark:2', f'wheel_{a}'); pair(f'hub_{a}', tube((1.0, y, HUB), (1.085, y, HUB), [(0, .13), (.6, .11), (1, .055)], 8, 'hub'), 'paint:3', f'wheel_{a}')
    pair(f'arm_{a}', prism([(.32, .54), (.36, .54), (.72, .39), (.88, .37), (.88, .31), (.70, .31), (.36, .46)], 'y', y - .20, y + .20), 'dark:2'); pair(f'spring_{a}', tube((.62, y + .06, .40), (.52, y + .06, .86), [(0, .075), (1, .075)], 8), 'dark:1')
    add(f'diff_{a}', box(-.20, .20, y - .20, y + .16, .60, .80), 'dark:2'); add(f'cross_{a}', box(-.36, .36, y - .32, y - .24, .50, .60).add(box(-.36, .36, y + .26, y + .34, .50, .60)), 'dark:1'); pair(f'half_shaft_{a}', rod((.18, y, .70), (.84, y, HUB), .03, 6), 'dark:3')
pair('frame_rail', prism([(-2.25, .655), (-1.95, .655), (-1.80, .80), (-1.20, .80), (-1.02, .655), (-.90, .49), (1.25, .49), (1.45, .70), (2.28, .70), (2.28, .82), (1.40, .82), (1.15, .62), (-.85, .62), (-1.0, .80), (-1.15, .89), (-1.85, .89), (-2.0, .77), (-2.25, .77)], 'x', .36, .44), 'dark:1')
add('gearbox', box(-.18, .18, -.40, 1.05, .60, .80), 'dark:1'); add('muffler', tube((.22, -1.02, .62), (.22, -.33, .62), [(0, .09), (1, .09)], 8), 'dark:3'); add('exhaust', rod((.28, -.97, .62), (1.07, -.97, .60), .025, 6), 'dark:3')
