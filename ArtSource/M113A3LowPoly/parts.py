"""M113A3, authored by hand from dimensions read off the reference renders. No reference vertex is copied.
add(name, mesh, node, tone): node = moving group; tone = 'paint:step', a fixed '=tone' or 'ramp:index' (see style.py)."""
import math
import numpy as np
from geom import M, loft, prism, box, tube, rod, plate, circle, turned, stack, pipe

PARTS = []
CUP = (0, .11)                                    # cupola axis
SWING = -45.7                                     # the reference parks the gun to the left of the cupola; here it stands in front of the hatch
GUN = (.443, .185)                                # from the reference's gun position to ours
TILT = math.degrees(math.atan(.165))              # the ramp leans back
WHEEL_Y = (1.457, .756, .072, -.622, -1.315)
# node: (parent, pivot, local frame as (axis, degrees), axis it moves about)
NODE = {
    'hull': (None, (0, 0, 0), None, None),
    'ramp': ('hull', (0, -2.10, .45), None, 'x'), 'ramp_door': ('ramp', (.095, -2.25, 1.0), ('x', TILT), 'z'),
    'cargo_hatch': ('hull', (0, -1.475, 1.92), None, 'x'), 'driver_hatch': ('hull', (-.785, .725, 1.97), ('z', -14.5), 'x'),
    'trim_vane': ('hull', (0, 2.40, 1.04), None, 'x'),
    'cupola': ('hull', (*CUP, 1.873), None, 'z'), 'cupola_hatch': ('cupola', (0, -.225, 2.05), None, 'x'),
    'm2_pintle': ('cupola', (0, .725, 2.20), None, 'z'), 'm2_gun': ('m2_pintle', (0, .60, 2.44), None, 'x'),
}
for sd, k in ((1, 'r'), (-1, 'l')):
    for i, y in enumerate(WHEEL_Y, 1): NODE[f'wheel_{k}_{i}'] = ('hull', (sd * 1.12, y, .37), None, 'x')
    NODE[f'sprocket_{k}'] = ('hull', (sd * 1.11, 2.137, .598), None, 'x'); NODE[f'idler_{k}'] = ('hull', (sd * 1.11, -1.93, .48), None, 'x')


def add(name, m, tone, node='hull', kit=None):
    PARTS.append(dict(name=name, mesh=m.outward(), tone=tone, node=node, kit=kit))


def pair(name, m, tone, node='hull'):
    """m is the right-hand (+X) part; a node with {} takes the side letter."""
    add(name + '_r', m, tone, node.format('r')); add(name + '_l', m.mirror(), tone, node.format('l'))


def join(*ms):
    o = M()
    for m in ms: o.add(m.outward())
    return o


# ---------------------------------------------------------------- hull: open trough, plates in front, roof with three openings
ROOF, UNDER = 1.873, 1.833
def rear(z): return -2.25 + (ROOF - z) * .155
def front(z): return 2.19 + (z - .40) * .4717 if z <= .93 else 2.44 - (z - .93)


def trough():
    out = [(0, .40), (.88, .40), (.88, .93), (.88, .975), (1.29, .975), (1.29, UNDER)]; inn = [(0, .55), (.83, .55), (.83, .93), (.83, 1.02), (1.23, 1.02), (1.23, UNDER)]
    full = lambda h: [(-x, z) for x, z in h[:0:-1]] + h
    o, i = full(out), full(inn); n = len(o); m = M()
    for f, d in ((rear, 0), (front, -.055)):
        for s in (o, i): m.V += [np.array((x, f(z) + d, z)) for x, z in s]
    O0, I0, O1, I1 = 0, n, 2 * n, 3 * n
    for j in range(n - 1):
        m.F += [((O0 + j, O0 + j + 1, O1 + j + 1, O1 + j), ''), ((I0 + j, I1 + j, I1 + j + 1, I0 + j + 1), 'floor' if i[j][1] == i[j + 1][1] == .55 else 'cabin'),
                ((O0 + j, I0 + j, I0 + j + 1, O0 + j + 1), 'jamb'), ((O1 + j, O1 + j + 1, I1 + j + 1, I1 + j), 'jamb')]
    for j, s in ((0, 1), (n - 1, -1)):
        f = (O0 + j, O1 + j, I1 + j, I0 + j); m.F.append((f[::s], 'jamb'))
    return m


CARGO = [(-.60, -1.41), (.60, -1.41), (.60, -.63), (-.60, -.63)]
add('hull_trough', trough(), 'paint:0')
add('roof', plate([(-1.29, rear(ROOF)), (1.29, rear(ROOF)), (1.29, 1.50), (-1.29, 1.50)], [CARGO, circle(*CUP, .31, 12), circle(-.69, 1.11, .27, 12)],
                  lambda p: (*p, ROOF), lambda p: (*p, UNDER), jamb='jamb', back='cabin'), 'paint:0')
add('glacis', prism([(1.50, ROOF), (2.44, .93), (2.375, .90), (1.44, UNDER)], 'x', -1.29, 1.29), 'paint:0')
add('nose', prism([(2.44, .93), (2.19, .40), (2.12, .40), (2.36, .92)], 'x', -.88, .88), 'paint:0')
pair('front_fender', prism([(2.44, .93), (2.44, .80), (2.41, .80), (2.31, .915), (2.20, .975), (2.385, .975)], 'x', .87, 1.29), 'paint:0')
add('engine_bay', prism([(.72, .55), (2.08, .55), (2.25, .92), (1.46, 1.80), (.72, 1.80)], 'x', -.24, 1.23, 'cabin'), 'dark:3')
pair('rear_post', prism([(rear(.98), .98), (rear(UNDER), UNDER), (rear(UNDER) + .06, UNDER), (rear(.98) + .06, .98)], 'x', .80, 1.25, 'jamb'), 'paint:0')
add('roof_lip', prism([(-2.36, 1.855), (-2.36, 1.95), (-2.345, 1.965), (-2.255, 1.965), (-2.225, ROOF - .02)], 'x', -.86, .86), 'paint:1')
pair('lip_stop', stack(.555, -2.255, [(.022, 1.95), (.022, 1.995)], 6), 'dark:5')
pair('bench', join(box(.42, .83, -1.95, .45, .94, 1.0), box(.44, .47, -1.8, -1.75, .55, .94), box(.44, .47, .25, .30, .55, .94)), 'dark:5')
add('driver_seat', join(box(-.88, -.48, .88, 1.28, .80, .90), box(-.88, -.48, .80, .88, .80, 1.45)), 'dark:5')
pair('fuel_tank', prism([(rear(ROOF) - .03, ROOF), (-2.53, ROOF), (-2.785, 1.45), (-2.69, .82), (-2.41, .60), (-2.29, .82), (rear(.98) - .03, .98)], 'x', .86, 1.29), 'paint:0')
pair('tank_seam', prism([(rear(1.855), 1.855), (rear(1.855) - .035, 1.855), (rear(.985) - .035, .985), (rear(.985), .985)], 'x', .90, 1.275), 'paint:-2')
pair('tank_panel', prism([(-2.555, 1.845), (-2.755, 1.515), (-2.767, 1.522), (-2.567, 1.852)], 'x', .90, 1.25), 'paint:1')

# ---------------------------------------------------------------- side skirts
def skirt(prof, inset=()):
    return loft([[(1.285, y, z) for y, z in prof], [(1.325, y, z) for y, z in prof], [(1.35, y - dy, z - dz) for (y, z), (dy, dz) in zip(prof, inset or [(0, 0)] * len(prof))]])


pair('skirt', skirt([(-2.02, .575), (2.09, .575), (2.09, 1.0), (-2.02, 1.0)], [(0, 0), (0, 0), (0, .055), (0, .055)]), 'paint:-1')
pair('skirt_front', skirt([(2.115, .585), (2.44, .69), (2.44, .81), (2.35, .91), (2.24, .975), (2.115, 1.0)], [(0, 0), (.0, 0), (.02, .03), (.03, .04), (.02, .05), (0, .055)]), 'paint:-1')
pair('skirt_rear', skirt([(-2.045, .575), (-2.045, 1.0), (-2.17, .985), (-2.29, .92), (-2.38, .80), (-2.43, .575)], [(0, 0), (0, .055), (-.01, .055), (-.035, .04), (-.05, .02), (-.05, 0)]), 'paint:-1')
pair('skirt_joint', box(1.29, 1.338, -2.05, -2.015, .60, .97).add(box(1.29, 1.338, 2.085, 2.12, .60, .97)), 'paint:-3')

# ---------------------------------------------------------------- ramp with its door
def ramp(p, d): return (p[0], -2.18 - (p[1] - .55) * .165 + d, p[1])


DOOR = [(-.675, .75), (-.615, .69), (-.20, .69), (.08, .96), (.08, 1.775), (.02, 1.835), (-.615, 1.835), (-.675, 1.775)]
def inset(l, d):
    c = (sum(p[0] for p in l) / len(l), sum(p[1] for p in l) / len(l)); return [(x - math.copysign(d, x - c[0]), z - math.copysign(d, z - c[1])) for x, z in l]


add('ramp_plate', plate([(-.835, .56), (-.80, .53), (.80, .53), (.835, .56), (.835, 1.88), (.80, 1.915), (-.80, 1.915), (-.835, 1.88)], [DOOR], lambda p: ramp(p, 0), lambda p: ramp(p, .09), jamb='jamb', back='cabin'), 'paint:0', 'ramp')
add('ramp_hinges', join(*(tube((x - .065, -2.10, .45), (x + .065, -2.10, .45), [(0, .045), (1, .045)], 8, 'rod').add(box(x - .025, x + .025, -2.21, -2.13, .45, .60)) for x in (-.65, 0, .61))), '=2', 'ramp')
pair('ramp_strap', prism([(-2.405, 1.92), (-2.425, 1.905), (-2.40, 1.655), (-2.37, 1.655), (-2.385, 1.92)], 'x', .68, .78), 'paint:1', 'ramp')
add('door_plate', plate(inset(DOOR, .014), [], lambda p: ramp(p, -.012), lambda p: ramp(p, .07), back='cabin'), 'paint:1', 'ramp_door')
def on_ramp(m): return m.rot('x', TILT, (0, -2.18, .55))                                                                       # built upright against y = -2.18
add('door_box', on_ramp(box(-.625, -.43, -2.235, -2.18, 1.54, 1.80)), 'paint:0', 'ramp_door')
add('door_latch', on_ramp(box(-.63, -.53, -2.225, -2.18, 1.24, 1.40)), 'paint:0', 'ramp_door')
add('door_handle', on_ramp(join(box(-.655, -.63, -2.25, -2.18, 1.24, 1.52), box(-.72, -.64, -2.24, -2.18, 1.22, 1.30))), 'dark:6', 'ramp_door')
add('door_hinges', on_ramp(join(*(box(-.05, .10, -2.24, -2.18, z - .025, z + .025).add(tube((.11, -2.225, z - .055), (.11, -2.225, z + .055), [(0, .025), (1, .025)], 6)) for z in (1.02, 1.57)))), 'dark:6', 'ramp_door')
cable = [(.46, 1.38), (.36, 1.12), (.32, .92), (.38, .77), (.53, .71), (.68, .77), (.74, .92), (.70, 1.12), (.60, 1.38)]
add('tow_cable', on_ramp(pipe([(x, -2.215, z) for x, z in cable], .021, 6, 'rod')), 'dark:7', 'ramp')
add('tow_cable_eyes', on_ramp(join(box(.42, .50, -2.24, -2.185, 1.36, 1.46), box(.56, .64, -2.24, -2.185, 1.36, 1.46))), 'dark:6', 'ramp')
add('tow_pintle', join(box(-.035, .035, -2.26, -2.17, .60, .73), prism([(-2.24, .66), (-2.33, .64), (-2.33, .56), (-2.26, .55), (-2.22, .59)], 'x', -.025, .025)), 'dark:6', 'ramp')
pair('rear_tow_hook', join(box(.645, .785, -2.215, -2.17, .54, .70), prism([(-2.21, .68), (-2.29, .63), (-2.29, .57), (-2.21, .57)], 'x', .695, .735)), 'dark:6', 'ramp')

# ---------------------------------------------------------------- rear corners: lights, guards, fillers, lifting eyes
pair('tail_light', join(box(1.115, 1.24, -2.85, -2.60, 1.63, 1.80), box(1.13, 1.225, -2.862, -2.85, 1.66, 1.77, 'red')), 'paint:-1')
pair('tail_guard', pipe([(.885, -2.52, 1.85), (.885, -2.81, 1.86), (.95, -2.88, 1.86), (1.21, -2.88, 1.86), (1.275, -2.81, 1.86), (1.275, -2.52, 1.85)], .017, 6, 'rod').add(rod((1.075, -2.88, 1.85), (1.075, -2.77, 1.55), .014, 6, 'rod')), '=5')
pair('fuel_cap', stack(1.08, -2.385, [(.092, ROOF - .01), (.085, 1.90), (.055, 1.935)], 10), 'paint:1')
add('roof_cap', stack(-1.025, -1.99, [(.082, ROOF - .01), (.075, 1.90), (.045, 1.93)], 10), 'paint:1')
pair('lifting_eye_rear', pipe([(1.12, -2.04, ROOF), (1.135, -2.07, 1.98), (1.18, -2.14, 2.02), (1.225, -2.20, 1.98), (1.24, -2.23, ROOF)], .026, 6, 'rod'), '=8')
pair('light_cable', pipe([(1.04, -2.07, 1.885), (1.10, -2.20, 1.895), (1.235, -2.36, 1.895), (1.22, -2.52, 1.90), (1.18, -2.64, 1.82)], .017, 5, 'rod'), 'dark:6')

# ---------------------------------------------------------------- roof: cargo hatch, tools, vent, aerials
add('cargo_lid', plate([(-.63, -1.435), (.62, -1.435), (.62, -.60), (-.63, -.60)], [], lambda p: (*p, 1.912), lambda p: (*p, 1.873), back='cabin'), 'paint:1', 'cargo_hatch')
add('cargo_hinge', tube((-.32, -1.475, 1.925), (.38, -1.475, 1.925), [(0, .036), (1, .036)], 8, 'rod'), '=5')
add('cargo_hinge_arms', join(*(prism([(-1.52, 1.90), (-1.49, 1.965), (-1.45, 1.965), (-1.30, 1.92), (-1.30, 1.905)], 'x', a, b) for a, b in ((-.33, -.275), (-.235, -.215), (.345, .365)))), 'paint:2', 'cargo_hatch')
add('vent', stack(0, -2.07, [(.158, ROOF - .01), (.158, 1.915), (.115, 1.953)], 16), 'paint:1')
Z = ROOF + .006
add('tool_bar', prism([(-.53, -1.60), (.58, -1.60), (.64, -1.585), (.60, -1.565), (-.53, -1.565)], 'z', Z, Z + .032), 'dark:7')
add('tool_mattock', box(-.395, .41, -1.695, -1.655, Z, Z + .036), 'wood:1')
add('tool_sledge', join(box(-.37, .45, -1.80, -1.755, Z, Z + .04, 'wood'), box(.45, .53, -1.86, -1.70, Z, Z + .075)), 'dark:6')
add('tool_axe', join(box(-.36, .41, -1.90, -1.865, Z, Z + .034, 'wood'), prism([(-.46, -1.85), (-.36, -1.85), (-.36, -1.94), (-.35, -2.03), (-.475, -2.03)], 'z', Z, Z + .03)), 'dark:7')
add('tool_straps', join(box(-.195, -.155, -1.92, -1.545, Z + .02, Z + .052), box(.23, .27, -1.92, -1.545, Z + .02, Z + .052)), 'dark:3')
add('tool_wrench', join(prism([(.575, -2.19), (.655, -2.19), (.635, -2.02), (.59, -2.02)], 'z', Z, Z + .03), box(.597, .63, -2.03, -1.72, Z, Z + .026)), 'dark:7')
add('track_tools', join(*(prism([(-.69, y - .04), (-.66, y - .01), (-.36, y - .01), (-.33, y - .04), (-.34, y + .035), (-.36, y + .02), (-.66, y + .02), (-.68, y + .035)], 'z', Z, Z + .036) for y in (-2.17, -2.09))), 'dark:6')
add('hatch_prop', join(box(.472, .50, -.44, .14, ROOF, 1.925), box(.45, .525, .10, .185, ROOF, 1.945)), 'paint:1')
add('roof_boss', stack(-.955, .25, [(.026, ROOF - .01), (.020, 1.925)], 6), 'dark:6')
AERIAL = ((-1.01, -.757, -1), (1.115, -1.16, 1))
for (x, y, s), k in zip(AERIAL, 'lr'):
    add(f'aerial_base_{k}', stack(x, y, [(.068, ROOF - .01), (.068, 1.90), (.030, 1.905), (.030, 2.0), (.034, 2.03), (.010, 2.15)], 8), 'dark:5')
    add(f'aerial_{k}', rod((x, y, 2.14), (x, y, 4.16), .007, 4), 'dark:3')
    b = x + s * .072; add(f'aerial_guard_{k}', pipe([(b - s * .05, y - .30, ROOF + .005), (b, y - .08, 2.04), (b, y + .08, 2.04), (b - s * .05, y + .30, ROOF + .005)], .013, 4, 'rod'), '=5')

# ---------------------------------------------------------------- roof front: grilles, exhaust, access caps
add('grille_radiator', box(-.305, .405, .765, 1.485, ROOF - .01, 1.893, 'slats_x'), 'paint:1')
add('grille_exhaust', box(.62, .945, .775, 1.485, ROOF - .01, 1.893, 'slats_y'), 'paint:1')
add('grille_side', box(.962, 1.235, .81, 1.485, ROOF - .01, 1.893, 'slats_y'), 'paint:1')
add('filler_cap', stack(.51, 1.105, [(.095, ROOF - .01), (.095, 1.885)], 12), 'paint:1')
add('filler_handle', box(-.012, .012, -.115, .115, 1.88, 1.912).rot('z', -27).move((.51, 1.105, 0)), 'dark:6')
add('exhaust_plate', box(1.105, 1.23, 1.285, 1.41, 1.885, 1.905), 'paint:0')
ex = pipe([(1.165, 1.35, 1.89), (1.165, 1.35, 1.955), (1.18, 1.335, 1.995), (1.225, 1.29, 2.005)], .05, 8, 'rod')
ex.F[-1] = (ex.F[-1][0], 'hole'); add('exhaust', ex, 'dark:5')

# ---------------------------------------------------------------- driver's hatch
DH = (-.69, 1.11)
add('driver_ring', turned(*DH, [(.27, UNDER), (.352, UNDER), (.352, 1.965), (.27, 1.965)], 20), 'paint:0')
add('driver_lid', stack(*DH, [(.345, 1.966), (.345, 1.99), (.325, 2.0)], 20), 'paint:1', 'driver_hatch')
arch = plate([(-.12, 1.995), (.12, 1.995), (.12, 2.085), (.085, 2.115), (-.085, 2.115), (-.12, 2.085)], [[(-.085, 2.01), (.085, 2.01), (.085, 2.07), (.065, 2.085), (-.065, 2.085), (-.085, 2.07)]], lambda p: (p[0], -.06, p[1]), lambda p: (p[0], .06, p[1]), jamb='glass')
add('driver_sight', arch.rot('z', -45).move((-.69, 1.235, 0)), 'paint:2', 'driver_hatch')
add('driver_hinge', tube((-.925, .765, 1.985), (-.64, .69, 1.985), [(0, .045), (.12, .045), (.13, .032), (.87, .032), (.88, .045), (1, .045)], 8, 'rod'), '=5')
add('driver_hinge_arms', join(box(-.105, -.07, 0, .20, 1.985, 2.012), box(.085, .12, 0, .20, 1.985, 2.012)).rot('z', -14.5).move((-.785, .725, 0)), 'paint:2', 'driver_hatch')
def periscope(x, y, a, z0, z1, w=.235, d=.058):
    """Prism block; a = heading it looks at, degrees from the nose to the left."""
    b = box(-w / 2, w / 2, -d / 2, d / 2, z0, z1); g = box(-w / 2 + .022, w / 2 - .022, d / 2 - .004, d / 2 + .004, z0 + .028, z1 - .016, 'glass'); return b.add(g).rot('z', a).move((x, y, 0))


add('driver_periscopes', join(periscope(-1.075, 1.105, 90, ROOF - .01, 1.958), periscope(-.95, 1.365, 45, ROOF - .01, 1.958), periscope(-.69, 1.472, 0, ROOF - .01, 1.958), periscope(-.425, 1.365, -45, ROOF - .01, 1.958)), 'paint:1')

# ---------------------------------------------------------------- commander's cupola; read in the reference's pose, then swung round
def cup(m): return m.rot('z', SWING, (*CUP, 0))


add('cupola_ring', turned(*CUP, [(.31, UNDER), (.425, UNDER), (.425, 1.885), (.44, 1.90), (.44, 1.965), (.405, 2.003), (.292, 2.003)], 24), 'paint:0', 'cupola')
add('cupola_lid', stack(*CUP, [(.302, 2.004), (.302, 2.03), (.255, 2.068), (.15, 2.090)], 20), 'paint:1', 'cupola_hatch')
add('cupola_periscopes', cup(join(*(periscope(CUP[0] + .355 * -math.sin(math.radians(a)), CUP[1] + .355 * math.cos(math.radians(a)), a, 1.995, 2.088, .20, .052) for a in (-17, -74, 107, 162, 45.7)))), 'paint:1', 'cupola')
add('cupola_hinge', tube((-.165, -.235, 2.055), (.165, -.235, 2.055), [(0, .045), (.12, .045), (.13, .03), (.87, .03), (.88, .045), (1, .045)], 8, 'rod').add(join(box(-.15, -.11, -.275, -.20, 1.99, 2.04), box(.11, .15, -.275, -.20, 1.99, 2.04))), '=5', 'cupola')
add('cupola_hinge_arms', join(*(prism([(-.24, 2.04), (-.24, 2.085), (-.06, 2.105), (-.06, 2.075)], 'x', a, a + .03) for a in (-.095, .065))), 'paint:2', 'cupola_hatch')
def beam(p, q, w, h):
    """Upright plate from p to q (top edge), w thick, h deep."""
    p, q = np.array(p, float), np.array(q, float); s = np.cross(q - p, (0, 0, 1.)); s *= w / 2 / np.linalg.norm(s); d = np.array((0, 0, h)); return loft([[a - s, a + s, a + s - d, a - s - d] for a in (p, q)])


PIN = (0, .725)
add('m2_bracket', join(beam((.23, .43, 2.09), (.02, .715, 2.225), .026, .10), beam((-.23, .43, 2.09), (-.02, .715, 2.225), .026, .10), box(.16, .29, .38, .45, 1.985, 2.02), box(-.29, -.16, .38, .45, 1.985, 2.02), stack(*PIN, [(.034, 2.10), (.044, 2.13), (.044, 2.245)], 8)), 'paint:2', 'cupola')

# ---------------------------------------------------------------- M2HB on its cradle: a kit of its own
gx, gy = GUN
def gun(m): return m.move((gx, gy, 0))


add('m2_cradle', join(gun(box(-.485, -.40, .50, .58, 2.255, 2.29)), stack(*PIN, [(.032, 2.246), (.032, 2.27)], 8), gun(prism([(.50, 2.27), (.575, 2.27), (.445, 2.47), (.385, 2.47), (.385, 2.41)], 'x', -.402, -.382)), gun(prism([(.50, 2.27), (.575, 2.27), (.445, 2.47), (.385, 2.47), (.385, 2.41)], 'x', -.504, -.484))), 'paint:1', 'm2_pintle', 'm2')
add('m2_trunnion', gun(tube((-.383, .415, 2.44), (-.335, .415, 2.44), [(0, .05), (1, .05)], 10, 'rod')), 'dark:7', 'm2_gun', 'm2')
add('m2_receiver', gun(join(box(-.476, -.41, .05, .64, 2.362, 2.485), box(-.480, -.406, .30, .635, 2.485, 2.508), box(-.472, -.414, .06, .285, 2.484, 2.50))), 'dark:4', 'm2_gun', 'm2')
add('m2_sights', gun(join(box(-.46, -.426, .11, .175, 2.498, 2.53), box(-.452, -.434, .615, .635, 2.505, 2.54))), 'dark:6', 'm2_gun', 'm2')
add('m2_jacket', gun(tube((-.443, .64, 2.44), (-.443, .89, 2.44), [(0, .046), (.3, .038), (1, .038)], 8, 'rod')), 'dark:6', 'm2_gun', 'm2')
add('m2_barrel', gun(tube((-.443, .89, 2.44), (-.443, 1.555, 2.437), [(0, .029), (.17, .027), (.175, .022), (1, .016)], 8, 'rod')), 'dark:3', 'm2_gun', 'm2')
add('m2_muzzle', gun(tube((-.443, 1.55, 2.437), (-.443, 1.625, 2.437), [(0, .021), (1, .021)], 8, 'rod')), 'dark:5', 'm2_gun', 'm2')
add('m2_grips', gun(join(box(-.50, -.386, .02, .05, 2.47, 2.485), box(-.50, -.386, .02, .05, 2.385, 2.40), rod((-.50, .0, 2.375), (-.50, .0, 2.495), .016, 6), rod((-.386, .0, 2.375), (-.386, .0, 2.495), .016, 6), box(-.51, -.376, -.012, .03, 2.468, 2.486), box(-.51, -.376, -.012, .03, 2.384, 2.402))), 'dark:6', 'm2_gun', 'm2')
add('m2_charger', gun(rod((-.41, .33, 2.47), (-.30, .33, 2.47), .013, 6, 'rod')), 'dark:7', 'm2_gun', 'm2')
add('m2_can', gun(join(box(-.865, -.545, .475, .625, 2.29, 2.48), box(-.88, -.54, .462, .638, 2.28, 2.315))), 'paint:-1', 'm2_gun', 'm2')
add('m2_can_lid', gun(box(-.87, -.60, .468, .632, 2.478, 2.496)), 'paint:1', 'm2_gun', 'm2')
add('m2_belt', gun(loft([[(-.60, y, z) for y, z in ((.49, 2.47), (.61, 2.47), (.61, 2.492), (.49, 2.492))], [(-.53, y, z) for y, z in ((.49, 2.475), (.61, 2.475), (.61, 2.50), (.49, 2.50))], [(-.475, y, z) for y, z in ((.49, 2.45), (.61, 2.45), (.61, 2.48), (.49, 2.48))]])), 'brass:0', 'm2_gun', 'm2')

# ---------------------------------------------------------------- glacis: trim vane, lights, shovel, mirrors, spare shoes
def slope(t, d=0): return (1.50 + t + d * .7071, ROOF - t + d * .7071)             # t = metres down the glacis measured along y, d = height above it
def on_slope(outline, d0, d1, tag=''):
    """Prism lying on the glacis; outline in (x, t)."""
    return plate([(x, -t) for x, t in outline], [], lambda p: (p[0], *slope(-p[1], d1)), lambda p: (p[0], *slope(-p[1], d0)), tag)


def rect(x0, x1, t0, t1): return [(x0, t0), (x1, t0), (x1, t1), (x0, t1)]
VANE = [(1.905, 1.648), (2.405, 1.045)]
vn = np.array((.603, .50)) / math.hypot(.603, .50) * .034
add('vane_plate', prism([VANE[0], VANE[1], tuple(np.array(VANE[1]) + vn), tuple(np.array(VANE[0]) + vn)], 'x', -.878, .892), 'paint:1', 'trim_vane')
def on_vane(x0, x1, a, b, h):
    p = np.array(VANE[0]) + vn; e = np.array(VANE[1]) - np.array(VANE[0]); q = [p + e * a, p + e * b]; k = vn / .034 * h; return prism([tuple(q[0] - k * .1), tuple(q[1] - k * .1), tuple(q[1] + k), tuple(q[0] + k)], 'x', x0, x1)


add('vane_step', on_vane(-.54, -.41, .28, .52, .05), 'paint:2', 'trim_vane'); add('vane_strut', on_vane(.16, .21, .54, .86, .025), 'paint:2', 'trim_vane')
add('vane_hinges', join(*(tube((x - .07, 2.415, 1.04), (x + .07, 2.415, 1.04), [(0, .028), (1, .028)], 6, 'rod') for x in (.69, -.39))), '=3', 'trim_vane')
add('vane_stays', join(*(prism([slope(.34, 0), slope(.42, 0), (1.93, 1.63), (1.90, 1.645)], 'x', x, x + .04) for x in (-.74, .72))), 'paint:-1')
add('access_plate', on_slope(rect(-.33, .92, .30, .88), -.01, .022), 'paint:-1')
add('torsion_bar', tube((-.20, *slope(.262, .05)), (.72, *slope(.262, .05)), [(0, .036), (.05, .036), (.055, .024), (.945, .024), (.95, .036), (1, .036)], 8, 'rod'), '=5')
add('shovel_blade', on_slope([(.47, .06), (.47, .24), (.62, .255), (.73, .20), (.76, .15), (.73, .09), (.62, .045)], .02, .045), 'dark:7')
add('shovel_handle', on_slope([(.47, .125), (.47, .155), (-.03, .205), (-.03, .175)], .025, .055), 'wood:1')
add('shovel_grip', join(on_slope([(-.03, .17), (-.03, .21), (-.17, .25), (-.17, .225)], .025, .05), on_slope([(-.026, .172), (-.026, .208), (-.17, .165), (-.17, .14)], .027, .048), on_slope(rect(-.195, -.165, .135, .255), .025, .055)), 'dark:6')
add('vane_lock', join(on_slope(rect(-.50, -.42, .02, .36), -.01, .03), on_slope(rect(-.475, -.445, .05, .30), .03, .06)), 'paint:2')


def lamp(x, z, r, ramp, y=1.745, l=.11):
    b = tube((x, y - .04, z), (x, y + l * .5, z), [(0, r * .55), (.45, r), (1, r)], 10, 'rod'); g = tube((x, y + l * .5 - .005, z), (x, y + l * .5 + .012, z), [(0, r * .82), (1, r * .74)], 10, ramp); return b.add(g)


add('lights_r', join(lamp(1.17, 1.763, .064, 'lens'), lamp(1.005, 1.763, .064, 'black'), lamp(.94, 1.865, .052, 'glass', 1.64)), '=4')
add('lights_l', join(lamp(-1.19, 1.763, .064, 'lens'), lamp(-.98, 1.763, .064, 'black'), lamp(-.81, 1.763, .060, 'lens')), '=4')
def guard(x0, x1): return loft([[(x0, 1.76, 1.68), (x0, 1.80, 1.68), (x0 + .018, 1.80, 1.68), (x0 + .018, 1.76, 1.68)], [(x0, 1.76, 1.83), (x0, 1.80, 1.83), (x0 + .018, 1.80, 1.822), (x0 + .018, 1.76, 1.822)], [(x0 + .04, 1.76, 1.866), (x0 + .04, 1.80, 1.866), (x0 + .05, 1.80, 1.85), (x0 + .05, 1.76, 1.85)],
                                [(x1 - .04, 1.76, 1.866), (x1 - .04, 1.80, 1.866), (x1 - .05, 1.80, 1.85), (x1 - .05, 1.76, 1.85)], [(x1, 1.76, 1.83), (x1, 1.80, 1.83), (x1 - .018, 1.80, 1.822), (x1 - .018, 1.76, 1.822)], [(x1, 1.76, 1.68), (x1, 1.80, 1.68), (x1 - .018, 1.80, 1.68), (x1 - .018, 1.76, 1.68)]])


add('light_guard_r', guard(.905, 1.27), '=6'); add('light_guard_l', guard(-1.285, -.715), '=6')
add('light_foot_r', on_slope(rect(.93, 1.25, .20, .29), -.01, .03), 'paint:1'); add('light_foot_l', on_slope(rect(-1.26, -.74, .20, .29), -.01, .03), 'paint:1')
pair('lifting_eye_front', pipe([(1.12, 1.555, 1.80), (1.13, 1.62, 1.885), (1.17, 1.685, 1.895), (1.23, 1.69, 1.79), (1.24, 1.68, 1.68)], .022, 6, 'rod'), '=8')
def mirror(x, y, z, a):
    m = join(box(-.07, .07, -.032, .032, -.145, .145, ch=.018), box(-.055, .055, -.040, -.02, -.12, .12, 'mirror')); return m.rot('x', 38).rot('z', a).move((x, y, z))


add('mirror_r', mirror(1.14, 2.27, 1.275, 14), 'dark:3'); add('mirror_l', mirror(-1.13, 2.29, 1.405, -20), 'dark:3')
add('mirror_arm_r', pipe([(1.20, 1.85, 1.66), (1.30, 1.88, 1.645), (1.20, 2.27, 1.30)], .012, 5, 'rod'), 'dark:5'); add('mirror_arm_l', pipe([(-1.24, 1.84, 1.655), (-1.345, 1.88, 1.645), (-1.20, 2.27, 1.42)], .012, 5, 'rod'), 'dark:5')
add('spare_shoes', join(on_slope(rect(-1.275, -.92, .60, .70), -.005, .055), on_slope(rect(-1.275, -.92, .72, .82), -.005, .055), on_slope(rect(-1.13, -1.06, .59, .85), .02, .085)), 'dark:5')
pair('front_tow_hook', join(prism([(2.335, .64), (2.42, .80), (2.445, .79), (2.36, .63)], 'x', .55, .69), prism([(2.40, .76), (2.475, .70), (2.475, .63), (2.42, .62), (2.38, .68)], 'x', .60, .64)), 'dark:6')
pair('final_drive', tube((.70, 2.137, .57), (.955, 2.137, .57), [(0, .20), (1, .20)], 12, 'rod'), '=2')

# ---------------------------------------------------------------- running gear
OUT = [(1.50, 0), (2.24, .335), (2.365, .43), (2.435, .56), (2.43, .70), (2.36, .82), (2.23, .885), (2.05, .90), (0, .80), (-1.92, .78), (-2.09, .735), (-2.20, .63), (-2.235, .50), (-2.20, .37), (-2.12, .26), (-2.0, .195), (-1.40, 0)]


def track():
    n = len(OUT); P = [np.array(p) for p in OUT]; I = []
    for i in range(n):
        a = P[i] - P[i - 1]; b = P[(i + 1) % n] - P[i]; a /= np.linalg.norm(a); b /= np.linalg.norm(b); d = np.array((-a[1] - b[1], a[0] + b[0])); d /= np.linalg.norm(d); I.append(P[i] + d * .062 / d.dot((-a[1], a[0])))
    m = M([(x, *p) for x, L in ((.911, P), (1.311, P), (1.311, I), (.911, I)) for p in L])
    for i in range(n):
        j = (i + 1) % n
        for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)): m.F.append(((a * n + i, a * n + j, b * n + j, b * n + i), ('tread', 'track_side', 'track_in', 'track_in')[a]))
    return m


def guides():
    """Centre guide teeth as one ridge that runs between the two discs of every wheel."""
    n = len(OUT); P = [np.array(p) for p in OUT]; L = []
    for d in (.055, .135):
        l = []
        for i in range(n):
            a = P[i] - P[i - 1]; b = P[(i + 1) % n] - P[i]; a /= np.linalg.norm(a); b /= np.linalg.norm(b); k = np.array((-a[1] - b[1], a[0] + b[0])); k /= np.linalg.norm(k); l.append(P[i] + k * d / k.dot((-a[1], a[0])))
        L.append(l)
    m = M([(x, *p) for x, l in ((1.105, L[0]), (1.142, L[0]), (1.142, L[1]), (1.105, L[1])) for p in l])
    for i in range(n):
        j = (i + 1) % n
        for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)): m.F.append(((a * n + i, a * n + j, b * n + j, b * n + i), 'track_in'))
    return m


pair('track', track(), 'dark:2'); pair('track_guides', guides(), 'dark:1')


def wheel(y, z, r, x0, x1, rim, hub, n):
    """Two rubber-tyred discs with a dished face on the outside."""
    x = (x0, x0 + .095, x1 - .095, x1); w = tube((x[0], y, z), (x[1], y, z), [(0, r * .96), (.2, r), (.8, r), (1, r * .96)], n, 'tire')
    c = lambda q, X: [(X, y + q * math.cos(2 * math.pi * (i + .5) / n), z + q * math.sin(2 * math.pi * (i + .5) / n)) for i in range(n)]
    o = loft([c(rim * .9, x[2]), c(r * .96, x[2]), c(r, x[2] + .02), c(r, x[3] - .02), c(r * .96, x[3]), c(rim, x[3]), c(rim * .94, x[3] - .035), c(hub, x[3] - .06)], 'rim', (True, True))
    for f in range(len(o.F)):
        k = f // n
        o.F[f] = (o.F[f][0], 'rim' if f >= 7 * n else ('tire', 'tire', 'tire', 'tire', 'tire', 'dish', 'rim')[k])
    return join(w, o, tube((x[1], y, z), (x[2], y, z), [(0, rim * .8), (1, rim * .8)], 8, 'track_in'), tube((x[3] - .07, y, z), (x[3], y, z), [(0, hub * .95), (.55, hub * .95), (1, hub * .6)], 8, 'hub'))


for i, y in enumerate(WHEEL_Y, 1): pair(f'road_wheel_{i}', wheel(y, .37, .307, 1.003, 1.244, .205, .085, 14), 'paint:0', 'wheel_{}_' + str(i))
def gear(x0, x1, n=10):
    c = []
    for i in range(n):
        a = 2 * math.pi * i / n; c += [(2.137 + r * math.cos(a + d * math.pi / n), .598 + r * math.sin(a + d * math.pi / n)) for d, r in ((-.62, .235), (-.3, .283), (.3, .283), (.62, .235))]
    return prism(c, 'x', x0, x1, 'sprocket')


pair('sprocket_gear', join(gear(.985, 1.02), gear(1.195, 1.23), tube((.97, 2.137, .598), (1.21, 2.137, .598), [(0, .15), (1, .15)], 8, 'track_in'), tube((1.21, 2.137, .598), (1.259, 2.137, .598), [(0, .13), (1, .11)], 10, 'hub')), 'dark:5', 'sprocket_{}')
pair('idler_wheel', wheel(-1.93, .48, .222, 1.0, 1.235, .16, .06, 12), 'paint:0', 'idler_{}')
for i, y in enumerate(WHEEL_Y, 1):
    pair(f'swing_arm_{i}', join(tube((.87, y + .30, .52), (.975, y + .30, .52), [(0, .07), (1, .07)], 8, 'rod'), loft([[(.93, y + .33, .47), (.99, y + .33, .47), (.99, y + .27, .58), (.93, y + .27, .58)], [(.93, y + .02, .33), (.99, y + .02, .33), (.99, y - .02, .41), (.93, y - .02, .41)]]), rod((.95, y, .37), (1.02, y, .37), .04, 6, 'rod')), 'paint:-1')
