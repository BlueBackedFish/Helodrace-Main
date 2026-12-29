"""M163 VADS on the M113A3 hull of ../M113A3LowPoly. Dimensions were read off renders of the reference; no reference vertex is copied. Metres, +X right, +Y nose, +Z up.
A part belongs to the node it moves with and, if the game can shoot it up on its own, to a unit (see damage.py)."""
import math
import numpy as np
from shapes import A3, M, box, circle, curve, join, loft, pipe, plate, prism, rod, stack, sweep, tube, turned

PARTS = []
AXIS = (0, -.26)                                                                   # turret axis
BORE, BZ = .066, 2.314                                                             # the gun lies a little right of the axis
NODE = {k: v for k, v in A3.NODE.items() if not k.startswith(('cupola', 'm2_', 'cargo'))} | {
    'rear_hatch': ('hull', (-.035, -1.50, 1.925), None, 'y'),
    'turret': ('hull', (*AXIS, 1.89), None, 'z'), 'gun': ('turret', (BORE, .11, 2.27), None, 'x'), 'barrels': ('gun', (BORE, .52, BZ), None, 'y'), 'radar': ('turret', (1.085, -.45, 2.565), None, 'x'), 'drum': ('turret', (0, -.42, 1.22), None, 'x'),
}
WIRES = ('aerial_left', 'aerial_right')                                            # thinner than a pixel: in the model, not in the pictures


def add(name, m, tone, node='hull', unit=None):
    PARTS.append(dict(name=name, mesh=m.outward(), tone=tone, node=node, unit=unit, kit=None))


# ---------------------------------------------------------------- what stays of the A3
GONE = ('roof', 'hatch_prop', 'cargo_', 'cupola', 'm2_', 'aerial', 'bench', 'track_l', 'track_r', 'track_guides', 'vane_plate', 'vane_step', 'vane_strut')
UNIT = {
    'driver_hatch': ('driver_lid', 'driver_sight', 'driver_hinge', 'driver_hinge_arms'), 'engine': ('grille_radiator', 'grille_exhaust', 'grille_side', 'filler_cap', 'filler_handle', 'exhaust_plate', 'exhaust'),
    'ramp': ('ramp_plate', 'ramp_hinges', 'ramp_strap_r', 'ramp_strap_l', 'door_plate', 'door_box', 'door_latch', 'door_handle', 'door_hinges', 'tow_cable', 'tow_cable_eyes'),
    **{f'headlight_{s}': (f'lights_{k}', f'light_guard_{k}', f'light_foot_{k}') for s, k in (('left', 'l'), ('right', 'r'))},
    **{f'fuel_{s}': tuple(f'{n}_{k}' for n in ('fuel_tank', 'tank_seam', 'tank_panel', 'fuel_cap', 'tail_light', 'tail_guard', 'light_cable')) for s, k in (('left', 'l'), ('right', 'r'))},
    **{f'gear_{s}_{e}': tuple(f'{n}_{k}' for n in ns) for s, k in (('left', 'l'), ('right', 'r')) for e, ns in (('front', ('sprocket_gear', *(f'{q}_{i}' for i in (1, 2) for q in ('road_wheel', 'swing_arm')))), ('rear', ('idler_wheel', *(f'{q}_{i}' for i in (3, 4, 5) for q in ('road_wheel', 'swing_arm')))))},
}
OF = {n: u for u, l in UNIT.items() for n in l}
KEEP = ('roof_lip', 'roof_cap', 'roof_boss')
def tools(m): return m.rot('z', -90, (.06, -1.75, 0)).move((-.48, .18, 0))         # the A3 carries them across, but there the M163 has its round hatch: lengthwise to its left, as on the reference
MOVED = {**dict.fromkeys(('tool_bar', 'tool_mattock', 'tool_sledge', 'tool_axe', 'tool_straps'), tools), 'tool_wrench': lambda m: m.move((.30, 0, 0))}
for p in A3.PARTS:
    n = p['name']
    if n.startswith(GONE) and n not in KEEP and not n.startswith('track_tools'): continue
    add(n, MOVED.get(n, lambda m: m)(p['mesh'].copy()), p['tone'], p['node'], OF.get(n))


# the belt in two halves, so that front and rear can be lost apart
def halves(m, mid):
    """m: closed belt of the A3 as four loops of points; cut at y = 0, on top at the point it has there, below at mid (outer, inner height)."""
    n = len(A3.OUT); L = [m.V[k * n:k * n + n] for k in range(4)]; cut = [np.array((l[0][0], 0, z)) for l, z in zip(L, mid)]; k = A3.OUT.index((0, .80)); out = []
    for idx in ([None, *range(k + 1)], [*range(k, n), None]):
        s = loft([[cut[j] if i is None else L[j][i] for j in range(4)] for i in idx]); s.F = [(f, m.F[q % 4][1] if q < 4 * (len(idx) - 1) else 'track_in') for q, (f, _) in enumerate(s.F)]; out.append(s)
    return out
for name, m, mid, tone in (('track', A3.track(), (0, 0, .062, .062), 'dark:2'), ('track_guide', A3.guides(), (.055, .055, .135, .135), 'dark:1')):
    for e, h in zip(('front', 'rear'), halves(m, mid)): add(f'{name}_{e}_r', h, tone, unit=f'gear_right_{e}'); add(f'{name}_{e}_l', h.mirror(), tone, unit=f'gear_left_{e}')

# ---------------------------------------------------------------- roof with the turret opening and the round hatch at the right rear
ROOF, UNDER, rear = A3.ROOF, A3.UNDER, A3.rear
RH = (.395, -1.50)
add('roof', plate([(-1.29, rear(ROOF)), (1.29, rear(ROOF)), (1.29, 1.50), (-1.29, 1.50)], [circle(*AXIS, .58, 20), circle(*RH, .33, 16), circle(-.69, 1.11, .27, 12)], lambda p: (*p, ROOF), lambda p: (*p, UNDER), jamb='jamb', back='cabin'), 'paint:0')
def rounded(x0, x1, y0, y1, r): return [(cx + sx * r * math.cos(a), cy + sy * r * math.sin(a)) for cx, cy, sx, sy, q in ((x1 - r, y1 - r, 1, 1, 0), (x0 + r, y1 - r, -1, 1, 1), (x0 + r, y0 + r, -1, -1, 0), (x1 - r, y0 + r, 1, -1, 1)) for a in ([0, .785, 1.571][::-1] if q else [0, .785, 1.571])]
add('turret_plate', plate(rounded(-.84, .84, -.95, .42, .13), [circle(*AXIS, .58, 20)], lambda p: (*p, ROOF + .010), lambda p: (*p, ROOF - .01), jamb='jamb'), 'paint:-1')
add('rear_hatch_ring', turned(*RH, [(.33, UNDER), (.375, UNDER), (.375, 1.897), (.33, 1.897)], 20), 'paint:-1')
add('rear_hatch_lid', stack(*RH, [(.362, 1.900), (.362, 1.922), (.33, 1.934)], 20), 'paint:1', 'rear_hatch', 'rear_hatch')
add('rear_hatch_hinge', join(tube((-.035, -1.78, 1.925), (-.035, -1.22, 1.925), [(0, .040), (.1, .040), (.11, .028), (.89, .028), (.9, .040), (1, .040)], 8, 'rod')), '=5', unit='rear_hatch')
add('rear_hatch_arms', join(*(prism([(-.05, 1.905), (-.03, 1.965), (.02, 1.965), (.24, 1.945), (.24, 1.930)], 'y', y - .02, y + .02) for y in (-1.62, -1.38))), 'paint:2', 'rear_hatch', 'rear_hatch')

# ---------------------------------------------------------------- floats: blocks of foam on both sides and in front, which let the heavier M163 swim
def side_float():
    p = [(-2.112, 1.045), (2.335, 1.045), (1.62, 1.761), (-2.112, 1.761)]; q = [(-2.112, 1.085), (2.09, 1.085), (1.47, 1.715), (-2.112, 1.715)]; return loft([[(1.285, *a) for a in p], [(1.408, *a) for a in p[:1]] + [(1.408, 2.20, 1.045), (1.408, 1.545, 1.761), (1.408, -2.112, 1.761)], [(1.448, *a) for a in q]])
seams = join(*(box(1.30, 1.4505, y - .010, y + .010, 1.075, 1.7635) for y in (-.392, 1.44)))
for s, f in (('right', lambda m: m), ('left', M.mirror)): add(f'float_{s}', f(side_float()), 'paint:1', unit=f'float_{s}'); add(f'float_seams_{s}', f(seams), 'paint:-2', unit=f'float_{s}')
FRONT = [(1.885, 1.655), (1.86, 1.735), (2.03, 1.705), (2.45, 1.10), (2.405, 1.045)]
add('float_front', prism(FRONT, 'x', -.905, .905), 'paint:1', 'trim_vane', 'float_front')
add('float_front_step', join(box(-.55, -.41, 2.165, 2.29, 1.36, 1.44).rot('x', 0), prism([(2.32, 1.28), (2.335, 1.29), (2.425, 1.16), (2.41, 1.15)], 'x', .55, .69)), 'dark:4', 'trim_vane', 'float_front')

# ---------------------------------------------------------------- turret: open armour shell on a ring
Z0, TOP = 1.90, 2.53
def R(z): return .715 - (z - Z0) * .292
def polar(a, r, z): a = math.radians(a); return (AXIS[0] + r * math.sin(a), AXIS[1] + r * math.cos(a), z)      # a: clockwise from the nose
def shell(tops, t=.030): return loft([[polar(a, R(Z0), Z0), polar(a, R(z), z), polar(a, R(z) - t, z), polar(a, R(Z0) - t, Z0)] for a, z in tops])
arc = lambda a, b, n: [a + (b - a) * k / n for k in range(n + 1)]
add('turret_shell', shell([(53, 2.0), (57, 2.44), (61, TOP), *((a, TOP) for a in arc(70, 284, 18)), (287, 2.50), (290, 2.29), *((a, 2.26) for a in arc(298, 314, 2)), (318, 2.20), (322, 2.0)]), 'paint:1', 'turret')
add('turret_front_lip', shell([(a, 1.975) for a in arc(-39, 54, 8)]), 'paint:1', 'turret')
add('turret_ring', turned(*AXIS, [(.45, Z0), (.69, Z0), (.68, 1.918), (.45, 1.918)], 24, 'cabin'), 'dark:4', 'turret')
add('turret_basket', join(turned(*AXIS, [(.45, 1.62), (.48, 1.62), (.48, Z0), (.45, Z0)], 20, 'jamb'), stack(*AXIS, [(.66, .84), (.66, .87)], 16, 'floor'), *(rod(polar(a, .465, .87), polar(a, .465, 1.63), .022, 6, 'jamb') for a in (45, 135, 225, 315))), 'dark:3', 'turret')
def fan(poly, z0, z1, z2, tag=''):
    """Box hung on the shell; its foot runs back to the cone."""
    foot = [(AXIS[0] + (x - AXIS[0]) * .87, AXIS[1] + (y - AXIS[1]) * .87) for x, y in poly]; return loft([[(*p, z0) for p in foot], [(*p, z1) for p in poly], [(*p, z2) for p in poly]], tag)
add('radar_rack', fan([(.50, .04), (.50, -.52), (.67, -.68), (.755, -.57), (.755, .04)], 2.05, 2.14, 2.42), 'paint:-1', 'turret')
BOX = [(.02, -.77), (.18, -1.035), (.24, -1.043), (.61, -.82), (.68, -.68), (.50, -.52), (.36, -.66)]
add('radar_box', fan(BOX, 2.05, 2.14, TOP + .006), 'paint:0', 'turret')
def turned_box(cx, cy, w, l, a, z0, z1, **k): return box(-w / 2, w / 2, -l / 2, l / 2, z0, z1, **k).rot('z', a).move((cx, cy, 0))
add('radar_box_lid', join(turned_box(.345, -.815, .40, .20, 28, TOP - .01, TOP + .035, ch=.012)), 'paint:1', 'turret')
add('radar_box_handle', turned_box(.31, -.765, .13, .022, 28, TOP + .03, TOP + .055), 'dark:6', 'turret')
# stowage bin at the left rear, with a rolled tarpaulin and a can in it
def sector(a, z0, r0, z1, r1, t): return loft([[polar(q, r0 - t, z0), polar(q, r0, z0), polar(q, r1, z1), polar(q, r1 - t, z1)] for q in a])
BIN = arc(181, 276, 9)
add('bin', join(sector(BIN, 2.145, .725, 2.44, .785, .020), sector(BIN, 2.145, .725, 2.160, .728, .115), *(loft([[polar(a, .60, 2.145), polar(a, .725, 2.145), polar(a, .785, 2.44), polar(a, .54, 2.44)] for a in (b, b + 1.6)]) for b in (180.5, 275))), 'paint:0', 'turret')
add('bin_tarp', pipe([polar(a, .655, 2.415) for a in arc(203, 268, 6)], .083, 8, '=2'), '=2', 'turret')
add('bin_straps', join(*(pipe([polar(a - .9, .655, 2.415), polar(a + .9, .655, 2.415)], .088, 8, 'steel') for a in (217, 237, 256))), 'dark:4', 'turret')
add('bin_can', turned_box(*polar(190.5, .655, 0)[:2], .155, .10, -11, 2.16, 2.47), 'paint:2', 'turret')
# aerials stand on the turret: on the hull the radar would sweep them off
add('aerial_base_left', join(box(-.55, -.38, -.375, -.205, 2.515, 2.548), stack(-.465, -.29, [(.045, 2.54), (.036, 2.62), (.032, 2.70), (.018, 2.76), (.014, 2.89)], 8, 'steel')), 'paint:2', 'turret')
add('aerial_base_right', join(turned_box(.36, -.915, .115, .10, 28, 2.56, 2.605), stack(.36, -.915, [(.038, 2.60), (.040, 2.67), (.018, 2.69)], 8, 'steel')), 'paint:2', 'turret')
add('aerial_left', rod((-.465, -.29, 2.88), (-.465, -.29, 4.71), .007, 4), 'dark:3', 'turret'); add('aerial_right', rod((.36, -.915, 2.68), (.36, -.915, 3.87), .007, 4), 'dark:3', 'turret')

# ---------------------------------------------------------------- inside: seat, ammunition drum, feed chute
add('seat', loft([[(.03 + s * x, -.50 + s * y, z) for x, y in ((-.21, .16), (.21, .16), (.25, .04), (.20, -.13), (.09, -.21), (-.09, -.21), (-.20, -.13), (-.25, .04))] for s, z in ((.9, 1.765), (1, 1.79), (1, 1.82), (.86, 1.838))]), 'dark:3', 'turret')
add('seat_post', rod((.03, -.50, 1.50), (.03, -.50, 1.77), .035, 8, 'steel'), 'dark:5', 'turret')
add('ammo_drum', tube((-.40, -.42, 1.22), (.40, -.42, 1.22), [(0, .27), (.03, .285), (.97, .285), (1, .27)], 16, '=3'), '=3', 'drum')
add('ammo_drum_bands', join(*(tube((x, -.42, 1.22), (x + .03, -.42, 1.22), [(0, .292), (1, .292)], 16, 'steel') for x in (-.27, 0, .24))), 'dark:5', 'drum')
FEED = curve([(-.18, .20, 2.40), (-.33, .15, 2.375), (-.445, .02, 2.27), (-.465, -.12, 2.08), (-.40, -.22, 1.84), (-.33, -.26, 1.60), (-.31, -.32, 1.46)], 4)
turn = lambda q: (.55 * q, 1 - .35 * q, 0)                                         # the chute twists a little on its way down
add('feed_chute', sweep(FEED, .185, .062, [turn(k / (len(FEED) - 1)) for k in range(len(FEED))], ('steel', 'tire')), 'dark:4', 'turret', 'feed')

# ---------------------------------------------------------------- gun and cradle
X0, X1 = -.21, .342
both = lambda f: join(f(1), f(-1))                                                 # the cradle is even about the bore
sx = lambda s, d: BORE + s * d
add('gun_mount', both(lambda s: prism([(-.04, 1.91), (.24, 1.91), (.16, 2.31), (.06, 2.31)], 'x', *sorted((sx(s, .335), sx(s, .370))))), 'paint:-1', 'turret')
add('gun_trunnions', tube((sx(-1, .39), .11, 2.27), (sx(1, .39), .11, 2.27), [(0, .045), (1, .045)], 8, 'metal'), 'dark:6', 'gun')
add('gun_cradle', join(box(X0 - .01, X1 + .01, .02, .50, 2.17, 2.31), both(lambda s: prism([(.06, 2.22), (.06, 2.32), (.60, 2.225), (.60, 2.13)], 'x', *sorted((sx(s, .295), sx(s, .330))))), box(sx(-1, .36), sx(1, .36), .565, .635, 2.115, 2.21)), 'paint:-1', 'gun')            # stays when the gun is lost, so it has no unit
add('gun_cover', prism([(.055, 2.30), (.055, 2.46), (.135, 2.53), (.365, 2.53), (.435, 2.47), (.435, 2.30)], 'x', X0, X1), 'paint:1', 'gun', 'gun')
add('gun_cover_handles', join(*(box(x, x + .016, .20, .32, 2.525, 2.555) for x in (X0 + .02, X1 - .036))), 'dark:6', 'gun', 'gun')
add('gun_rotor', tube((BORE, .42, BZ), (BORE, .535, BZ), [(0, .112), (.45, .112), (.5, .098), (1, .098)], 14, 'steel'), 'dark:5', 'gun', 'gun')
add('gun_equilibrators', both(lambda s: tube((sx(s, .364), .27, 2.098), (sx(s, .364), .73, 2.198), [(0, .030), (.12, .030), (.13, .038), (.80, .038), (.81, .045), (1, .045)], 8, 'rod')), '=3', 'gun', 'gun')
add('sight_arms', both(lambda s: pipe([(sx(s, .314), .565, 2.30), (sx(s, .314), .415, 2.55), (sx(s, .314), -.16, 2.565), (sx(s, .366), -.27, 2.555), (sx(s, .366), -.50, 2.535)], .027, 6, 'rod')), '=7', 'gun', 'gun')
add('sight_arm_joints', both(lambda s: join(tube((sx(s, .285), .565, 2.30), (sx(s, .345), .565, 2.30), [(0, .036), (1, .036)], 8), tube((sx(s, .280), -.055, 2.57), (sx(s, .345), -.055, 2.57), [(0, .036), (1, .036)], 8))), '=4', 'gun', 'gun')


def cluster():
    """Six barrels, one of them on top."""
    o = [rod((BORE, .52, BZ), (BORE, 1.90, BZ), .030, 6, 'black')]
    for k in range(6):
        a = math.radians(90 + 60 * k); at = lambda r, y: (BORE + r * math.cos(a), y, BZ + r * math.sin(a))
        o += [tube(at(.060, .52), at(.057, .885), [(0, .0235), (1, .0235)], 8, 'cabin'), tube(at(.052, .885), at(.048, 1.956), [(0, .0195), (1, .0165)], 8, 'cabin')]
    return join(*o)
def clamp(y0, y1, r): return tube((BORE, y0, BZ), (BORE, y1, BZ), [(0, r), (1, r)], 12, 'metal')
add('gun_barrels', cluster(), 'dark:4', 'barrels', 'barrels')
add('gun_barrel_clamps', join(clamp(.878, .912, .090), clamp(1.60, 1.63, .076), clamp(1.69, 1.715, .079), clamp(1.875, 1.905, .086)), 'dark:6', 'barrels', 'barrels')

# ---------------------------------------------------------------- sights, carried on the arms above the gun
add('sight_plate', join(box(-.215, .347, -.20, -.05, 2.545, 2.570), box(.02, .11, -.23, .0, 2.565, 2.59), box(.20, .30, -.06, .06, 2.565, 2.61)), 'paint:0', 'gun', 'sight')
add('sight_night', join(tube((.255, -.085, 2.672), (.255, .262, 2.672), [(0, .080), (.93, .080), (.94, .087), (1, .087)], 12, 'cabin'), tube((.255, .262, 2.672), (.255, .268, 2.672), [(0, .070), (1, .070)], 12, 'glass'), tube((.255, -.40, 2.672), (.255, -.08, 2.672), [(0, .044), (.12, .030), (.28, .046), (.45, .046), (.5, .036), (1, .036)], 10, 'burnt')), 'dark:4', 'gun', 'sight')
add('sight_lead', join(tube((BORE, -.25, 2.632), (BORE, .015, 2.632), [(0, .064), (.08, .072), (.92, .072), (1, .064)], 12, '=7'), tube((BORE, -.256, 2.632), (BORE, -.249, 2.632), [(0, .052), (1, .052)], 12, 'glass'), tube((BORE, .014, 2.632), (BORE, .021, 2.632), [(0, .052), (1, .052)], 12, 'glass'), stack(BORE, -.115, [(.058, 2.69), (.058, 2.713)], 10, '=9')), '=7', 'gun', 'sight')
add('sight_day', tube((-.075, -.33, 2.60), (-.075, .065, 2.60), [(0, .030), (.12, .030), (.13, .021), (.6, .021), (.75, .029), (1, .029)], 8, 'steel'), 'dark:5', 'gun', 'sight')

# ---------------------------------------------------------------- ranging radar on its outrigger
RX, RY, RZ = NODE['radar'][1]
add('radar_mount', join(prism([(.52, -.40), (.70, -.40), (.70, -.66), (.52, -.66)], 'z', 2.41, 2.505), prism([(.55, -.44), (.70, -.44), (.70, -.64), (.55, -.64)], 'z', 2.50, 2.612)), 'paint:0', 'turret', 'radar')
add('radar_arm', join(prism([(.56, -.71), (.56, -.77), (.62, -.80), (1.215, -.80), (1.215, -.72), (.88, -.705), (.72, -.62)], 'z', 2.505, 2.60), prism([(1.170, -.76), (1.215, -.76), (1.215, -.40), (1.180, -.40)], 'z', 2.515, 2.60)), 'paint:1', 'turret', 'radar')
add('radar_drive', join(tube((.69, RY - .01, 2.55), (.955, RY - .01, 2.55), [(0, .054), (.62, .054), (.63, .066), (1, .066)], 12, '=4'), box(.85, .94, -.62, -.50, 2.52, 2.585)), 'paint:-1', 'turret', 'radar')
add('radar_yoke', join(rod((.95, RY, RZ), (1.18, RY, RZ), .026, 8, 'metal'), box(1.02, 1.15, -.51, -.40, 2.50, 2.69), box(1.04, 1.13, -.60, -.50, 2.53, 2.64), box(1.05, 1.12, -.49, -.42, 2.69, 2.765), tube((RX, -.41, RZ), (RX, -.31, RZ), [(0, .068), (.5, .068), (.55, .080), (1, .080)], 10, '=4')), 'paint:0', 'radar', 'radar')
def dish(back='=5', face='=8', n=18):
    q = [(-.332, .075), (-.316, .16), (-.283, .245), (-.244, .302), (-.232, .302), (-.262, .240), (-.296, .155), (-.310, .070)]
    m = loft([[(RX + r * math.cos(2 * math.pi * (j + .5) / n), y, RZ + r * math.sin(2 * math.pi * (j + .5) / n)) for j in range(n)] for y, r in q]); m.F = [(f, back if k < 3 * n or k == 7 * n else '=9' if k < 4 * n else face) for k, (f, _) in enumerate(m.F)]; return m
add('radar_dish', dish(), '=5', 'radar', 'radar')
add('radar_feed', join(*(pipe([(RX + .296 * math.cos(a), -.236, RZ + .296 * math.sin(a)), (RX + .20 * math.cos(a), -.125, RZ + .20 * math.sin(a)), (RX, -.058, RZ)], .0105, 5, 'steel') for a in map(math.radians, (90, 210, 330))), rod((RX, -.31, RZ), (RX, -.052, RZ), .013, 6, 'steel')), 'dark:5', 'radar', 'radar')
BY = {p['name']: p for p in PARTS}
assert len(BY) == len(PARTS) and not [n for n in OF if n not in BY], [n for n in OF if n not in BY]
