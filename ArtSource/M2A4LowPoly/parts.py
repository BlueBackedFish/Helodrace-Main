"""Parts that turn the low-poly M3A3 into an M2A4. Units of the base model (about 0.875-0.92 per metre), +X right, +Y nose, +Z up.
Modelled by hand from photographs; see README.md for what each part is based on. x is measured from the hull centre line (CX)."""
import math
import numpy as np
from geom import M, box, facing, loft, newell, prism, recess, ring, rod, tube

CX = -.3125                                  # the base model is not centred on x = 0
TURRET = (-.285 - CX, -.034, 1.522)          # turret pivot of the base model, relative to the centre line
REMOVE = {                                   # base nodes (index in model.gltf) that an M2A4 does not have, or that a new part replaces
    'M3 roof hatch with periscopes in it': [195, 196, 197, 198, 199, 200, 201, 202, 203, 204],
    'single-lens driver camera': [299, 300],
    'light tow eyes, front': [247, 249, 252, 253], 'light tow eyes, rear': [241, 243, 244, 245],
    'box hoods over the tail lights': [178, 182],
    'TOW launcher box with tapered sides, its tubes, cover and mount': [145, 146, 147, 148, 149, 150, 151, 152, 155, 156, 157],
    'missile, launch tube and spent tube lying beside the vehicle': [261, 262, 264, 266, 268, 270, 272, 274, 276, 279, 280, 282, 284, 286, 288, 290, 292, 294, 297],
}
KITS = {'brat': 'root', 'turret_blocks': 'turret', 'iron_fist': 'turret', 'cooling_unit': 'root'}         # detachable: node that carries it
PIVOT = {                                    # new nodes that move on their own: where they turn (x from the centre line), what carries them, kit
    'ifl_launcher_r': ((.70, 1.33, 1.97), 'kit_iron_fist', 'iron_fist'), 'ifl_launcher_l': ((-.42, -1.03, 2.26), 'kit_iron_fist', 'iron_fist'),
    'civ': ((.689 - CX, -.75, 2.26), 'turret', None),                                                     # commander's viewer: takes over base node 109
    'roof_hatch_hinge': ((0, -1.905, 1.655), 'root', None),
}
TURNS = {'turret', 'tow_launcher', 'tow_doors', *(k for k, v in PIVOT.items() if v[1] != 'root')}                                      # nodes that go round with the turret
PARTS = []


def add(name, mesh, node='root', kit=None, step=0, tone=None, smooth=0):
    """step: tones lighter or darker than a plain surface facing the same way. tone: fixed swatch for faces without a tag.
    smooth: edges below this angle are shaded round (degrees)."""
    PARTS.append(dict(name=name, mesh=mesh, node=node, kit=kit, step=step, tone=tone, smooth=smooth))


def pair(name, mesh, **k):
    add(name + '_r', mesh, **k); add(name + '_l', mesh.mirror(), **k)


def join(*ms):
    o = M()
    for m in ms: o.add(m)
    return o


# ---------------------------------------------------------------- TOW launcher: proportions measured on the Broken Arrow M3A3, set on the hinge of the base model
HX, HZ = -1.051 - CX, 2.258                                       # hinge axis (runs fore and aft)
TX0, TX1, TY0, TY1, TZ0, TZ1 = HX - .373, HX - .105, -.286, .733, 1.755, 2.262             # box: straight sides, flat roof over its whole length


def plain(m):
    """One tone right round a turned part, whatever its facets look at."""
    m.S = {f: (0,) for f in m.S}; return m


def launcher_box():
    """Box and bulge as one skin: the outer wall swells out and back in an S-curve, and the bevels above and below it run out to nothing."""
    ease = lambda t: (1 - math.cos(math.pi * t)) / 2; n, D = 8, .089; m = M(); at = {}
    st = [(TY1, 0), *[(.40 - .22 * i / n, D * ease(i / n)) for i in range(n + 1)], *[(-.01 - .17 * i / n, D * ease(1 - i / n)) for i in range(n + 1)], (TY0, 0)]
    def v(p):
        k = tuple(round(c, 6) for c in p)
        if k not in at: at[k] = len(m.V); m.V.append(np.array(p, float))
        return at[k]
    R = [[v(p) for p in ((TX1, y, TZ0), (TX1, y, TZ1), (TX0, y, TZ1), (TX0 - d, y, TZ1 - .8 * d), (TX0 - d, y, TZ0 + .8 * d), (TX0, y, TZ0))] for y, d in st]
    def face(ids, strip=None):
        f = tuple(a for k, a in enumerate(ids) if a != ids[k - 1])
        if len(set(f)) > 2: m.S.update({len(m.F): strip} if strip else {}); m.F.append((f, ''))
    for a, b in zip(R, R[1:]):
        for k in range(6): l = (k + 1) % 6; face((a[k], a[l], b[l], b[k]), (k,))
    face(R[0][::-1]); face(R[-1]); return m.outward()


add('tow_box', launcher_box(), 'tow_launcher', step=1, smooth=25)
add('tow_box_fittings', join(*[box(TX0 - .034, TX0 + .01, .42, .455, z, z + .066) for z in (1.839, 2.142)],                      # door hinges
                             box(TX0 - .069, TX0 + .01, -.175, -.06, 1.99, 2.066),                                              # latch housing
                             box(TX0 - .05, TX0 - .038, -.247, -.233, 1.851, 1.985), *[box(TX0 - .045, TX0 + .01, -.247, -.233, z, z + .012) for z in (1.851, 1.973)]), 'tow_launcher', step=2)
for n, z in (('upper', 2.127), ('lower', 1.891)):
    m = tube((TX0 + .13, TY0 + .02, z), (TX0 + .13, TY0 - .045, z), [(0, .088), (.62, .088), (.62, .08), (1, .08), (1, .066), (.4, .062)], 12); k = len(m.F)
    m.F = [(f, '' if q < 48 or q == k - 2 else 'black') for q, (f, _) in enumerate(m.F)]; add(f'tow_tube_{n}', plain(m), 'tow_launcher', step=2)
add('tow_bracket', prism([(TX1 - .01, HZ - .03), (HX + .02, HZ - .03), (HX + .02, HZ + .012), (HX - .02, HZ + .012), (TX1 - .01, HZ - .02)], 'y', .318, .66), 'tow_launcher', step=1)
# front cover with its raised panel, and the link that works it
door = [(TX0 + .03, 1.83), (TX0 + .065, 1.775), (TX0 + .15, 1.775), (TX1 - .045, 1.85), (TX1 - .045, 2.06), (TX1 - .012, 2.20), (TX1 - .012, 2.235), (TX1 - .045, 2.241), (TX0 + .10, 2.225), (TX0 + .045, 2.18), (TX0 + .03, 2.13)]
add('tow_door', prism(door, 'y', TY1 - .004, TY1 + .014), 'tow_doors', step=2)
add('tow_door_link', rod((HX - .055, TY1 + .022, 1.985), (TX1 - .062, TY1 + .022, 1.932), .009, 6), 'tow_doors', step=2)
# fixed to the turret: saddle, and an arm at either end that carries the hinge
add('tow_saddle', box(TX1 + .012, HX + .05, .33, .648, 1.80, 2.20), 'turret')
arm = [(HX + .034, 1.813), (HX - .026, 1.813), (HX - .026, 1.906), (HX - .092, 1.996), *[(HX + .044 * math.cos(math.radians(t)), HZ + .044 * math.sin(math.radians(t))) for t in (165, 130, 90, 50, 15)]][::-1]
for n, y in (('front', .664), ('rear', .27)):
    add(f'tow_arm_{n}', join(prism(arm, 'y', y + .012, y + .032), plain(rod((HX, y, HZ), (HX, y + .044, HZ), .042, 12)), *([box(HX - .07, HX - .022, .69, TY1 + .018, 1.96, 2.008)] if n == 'front' else [])), 'turret', step=1)

# ---------------------------------------------------------------- hull: what every M2A4 has
# IFV cargo hatch: angular bulged lid without periscopes; the three periscopes sit on the strip behind it
h = box(-.60, .60, -1.83, -1.26, 1.60, 1.665); recess(h, facing(h, (0, 0, 1)), .075, .045, wall='black', floor='black'); add('roof_hatch_frame', h)      # dark opening under the lid
add('roof_hatch', loft([[(-.55, -1.80, 1.66), (.55, -1.80, 1.66), (.47, -1.30, 1.66), (-.47, -1.30, 1.66)],
                        [(-.40, -1.70, 1.728), (.40, -1.70, 1.728), (.34, -1.42, 1.728), (-.34, -1.42, 1.728)]]), 'roof_hatch_hinge', step=1)
rw = lambda z, d: (-1.826 - .302 * (z - .5) + d, z)
add('rear_doorway', prism([rw(.44, 0), rw(1.44, 0), rw(1.44, .04), rw(.44, .04)], 'x', -.70, .70), tone='black')                     # seen when the ramp is down
for i, x in enumerate((-.42, 0, .42)):
    b = box(x - .10, x + .10, -2.125, -2.0, 1.60, 1.725); recess(b, facing(b, (0, -1, 0)), .022, .02, wall='dark')
    add(f'rear_periscope_{i + 1}', b, step=1)

# three-lens panoramic driver camera
c = prism([(-.32, 2.02), (.02, 2.02), (.02, 2.12), (-.055, 2.21), (-.245, 2.21), (-.32, 2.12)], 'z', 1.42, 1.69)
for d in ((0, 1, 0), (1, .8, 0), (-1, .8, 0)):
    recess(c, facing(c, d), (.085, .022, .05, .022), .022, wall='dark')
add('driver_camera_3lens', c, step=1)
add('driver_camera_roof', prism([(-.335, 2.01), (.035, 2.01), (.035, 2.125), (-.05, 2.228), (-.25, 2.228), (-.335, 2.125)], 'z', 1.69, 1.715), step=1)
# wide black sensor box on the right of the deck edge
s = prism([(2.02, 1.55), (2.20, 1.55), (2.20, 1.74), (2.16, 1.79), (2.02, 1.79)], 'x', .24, .88)
recess(s, facing(s, (0, 1, 0)), .025, .03, wall='dark', floor='black')
add('hull_sensor_box', s, step=1)

# reinforced towing points: thick bolted bracket, lug and a large shackle
n = (.65, -.76)
bracket = join(prism([(3.075, .513), (3.36, .757), (3.36 + n[0] * .055, .757 + n[1] * .055), (3.075 + n[0] * .055, .513 + n[1] * .055)], 'x', .37, .61),
          prism([(3.20, .60), (3.33, .70), (3.42, .62), (3.38, .52), (3.28, .52)], 'x', .455, .525))
pair('tow_bracket_front', bracket, step=1)
pair('tow_shackle_front', ring((.49, 3.365, .515), .078, .022, 'x'), tone='metal')
pair('tow_bracket_rear', join(box(.42, .70, -1.94, -1.80, .33, .50), box(.525, .595, -2.03, -1.92, .36, .46)), step=1)
pair('tow_shackle_rear', ring((.56, -2.03, .35), .07, .022, 'x'), tone='metal')

# armour plates on the rear shoulders, next to the tail lights
a = math.degrees(math.atan2(.14, .20))
def shoulder():
    p = [box(-.14, .14, -.20, .20, -.02, .03)] + [box(-.12, .12, y - .025, y + .025, .03, .055) for y in (-.12, 0, .12)]
    return join(*p).rot('y', a).move((1.20, -1.86, 1.50))
pair('rear_shoulder_plate', shoulder(), step=1)

# bent-plate guards over the tail lights and the aerial on the taller left one, laid out as the "A4" parts of the Broken Arrow M3A3
def guard(top, t=.035):
    return prism([(.89, 1.37), (.89 + t, 1.37), (.89 + t, top - t), (1.23 - t, top - t), (1.23 - t, 1.37), (1.23, 1.37), (1.23, top), (.89, top)], 'y', -2.33, -2.10)
add('tail_light_guard_r', guard(1.66), step=1)
add('tail_light_guard_r_wing', prism([(1.21, 1.40), (1.38, 1.26), (1.42, 1.26), (1.42, 1.55), (1.385, 1.55), (1.385, 1.31), (1.21, 1.45)], 'y', -2.26, -2.10), step=1)
add('tail_light_guard_l', guard(1.77).mirror(), step=1)
add('rear_antenna_base', tube((-1.15, -2.2, 1.765), (-1.15, -2.2, 1.95), [(0, .06), (.12, .06), (.121, .04), (.5, .034), (1, .016)], 8), tone='metal')
add('rear_antenna_whip', rod((-1.15, -2.2, 1.94), (-1.15, -2.2, 3.66), .012, 4), tone='dark')

# ---------------------------------------------------------------- BRAT reactive armour
# Layout measured on the Broken Arrow M3A3 (version 8 of the line-up, the one with the "A4" parts), which lies on this model at .8757 unit/m:
# fifteen columns and three flush rows a side, down to the edge of the skirt; the glacis covered over its whole width, headlights on top.
def seams(m, d):
    """Only the outer face of a tile is painted; its edges are dark, so that the joints read from every side."""
    k = facing(m, d); m.F = [(f, t if i == k else 'gap') for i, (f, t) in enumerate(m.F)]; return m
def lit_top(m):
    k = facing(m, (0, 0, 1)); m.F[k] = (m.F[k][0], ''); return m                             # the top edge of the wall catches the light


GAP = .0125
Y1, W, OUT = 2.67, .288, 1.61                                                               # front edge of the wall, column width, outer face
Z = .47, .895, 1.215, 1.53                                                                  # rows: skirt, middle, upper
def tile(c, r, x0, top=False):
    m = seams(box(x0, OUT, Y1 - W * (c + 1) + GAP, Y1 - W * c - GAP, Z[r] + GAP, Z[r + 1] - (0 if top else GAP)), (1, 0, 0)); return lit_top(m) if top else m
def slats(y0, y1):
    return join(*(box(1.54, OUT, y0, y1, z, z + .035) for z in (.48, .585, .69, .795)))


for sd, k in ((1, 'r'), (-1, 'l')):
    f = (lambda m: m) if sd > 0 else (lambda m: m.mirror()); first = 0 if sd > 0 else 5       # the upper row starts behind the driver's hatch on the left
    back = Y1 - W * 15; up = Y1 - W * first
    add(f'brat_side_rail_{k}', f(join(box(1.465, 1.52, back + .005, Y1 - .005, .885, 1.215), box(1.465, 1.52, back + .005, up - .005, 1.215, 1.50))), kit='brat', tone='gap')
    side = [tile(c, 1, 1.50, c < first - 1) for c in range(15)] + [tile(c, 2, 1.50, True) for c in range(first, 15)]
    if first: side.append(lit_top(seams(prism([(up + GAP, Z[2] + GAP), (up + W - GAP, Z[2] + GAP), (up + GAP, Z[3])], 'x', 1.50, OUT), (1, 0, 0))))
    add(f'brat_side_{k}', f(join(*side)), kit='brat', step=1)
    add(f'brat_skirt_rail_{k}', f(box(1.525, 1.55, back + .005, Y1 + .25, .475, .885)), kit='brat', tone='gap')
    add(f'brat_skirt_{k}', f(join(*(tile(c, 0, 1.54) for c in range(14)))), kit='brat')
    add(f'brat_slats_{k}', f(join(slats(Y1 + GAP, Y1 + .25), slats(back + GAP, back + W - GAP))), kit='brat', step=-2)
    # closing pieces: a wedge down to the hull in front, a point behind, and the plate that runs on along the nose
    zt = 1.50 if sd > 0 else 1.205
    add(f'brat_front_wedge_{k}', f(prism([(1.465, Y1), (OUT, Y1), (1.505, Y1 + .26), (1.465, Y1 + .26)], 'z', .895, zt)), kit='brat', step=1)
    r = lambda y, x, z0, z1: [(1.465, y, z0), (x, y, z0), (x, y, z1), (1.465, y, z1)]
    add(f'brat_rear_wedge_{k}', f(loft([r(back, OUT, Z[1], Z[3]), r(back - .24, 1.485, 1.13, 1.25)])), kit='brat', step=1)
    top = [(3.45, 1.05), (2.93, 1.40), (2.90, 1.40)] if sd > 0 else [(3.45, 1.05), (3.20, 1.205), (2.90, 1.205)]
    add(f'brat_nose_plate_{k}', f(prism([(2.90, .895), (3.45, .895), *top], 'x', 1.465, 1.50)), kit='brat')

# glacis: three rows over the whole width, the upper one flatter; the outer right column has two. The headlights of the base model end up inside the tiles
hull = lambda y: 1.08 + (3.0 - y) * .6
face = lambda y: hull(y) + .228
def glacis(y0, y1):                                                                         # y0 front, y1 back, on the face
    y0 -= GAP; y1 += GAP; return [(y0, face(y0)), (y1, face(y1)), (y1 - .074, face(y1) - .123), (y0 - .074, face(y0) - .123)]
ROWS = (glacis(3.48, 3.23), (0, .515, .857)), (glacis(3.23, 2.98), (0, .515, .857)), ([(2.98 - GAP, 1.32), (2.57, 1.445), (2.56, 1.395), (2.906, 1.20)], (0, .29, .957))
def panel(cs, n):
    return join(*(seams(prism(p, 'x', a + GAP, b - GAP), d) for p, d in ROWS[:n] for a, b in zip(cs, cs[1:])))
def bed(x0, x1, n):
    e = [(2.98, face(2.98) - .05), (2.98, hull(2.98) - .02)] if n == 2 else [(2.98, face(2.98) - .05), (2.60, 1.39), (2.60, hull(2.60) - .02)]
    return prism([(3.39, hull(3.39) - .02), (3.44, face(3.44) - .05), *e], 'x', x0 + GAP, x1 - GAP)
PL, PR, PX = [-1.29 + .29 * i for i in range(4)], [-.40 + .29 * i for i in range(6)], [1.05, 1.34]
add('brat_glacis_rail_l', bed(PL[0], PL[-1], 3), kit='brat', tone='gap'); add('brat_glacis_rail_r', bed(PR[0], PR[-1], 3), kit='brat', tone='gap'); add('brat_glacis_rail_x', bed(*PX, 2), kit='brat', tone='gap')
add('brat_glacis_l', panel(PL, 3), kit='brat', step=1); add('brat_glacis_r', join(panel(PR, 3), panel(PX, 2)), kit='brat', step=1)
# headlights moved up onto the tiles
h = box(1.03, 1.33, 3.08, 3.24, 1.16, 1.50, ch=.03); recess(h, facing(h, (0, 1, 0)), .03, .06, wall='dark', floor='dark')
pair('brat_headlight', h, kit='brat', step=1)
pair('brat_headlight_lamp', join(tube((1.13, 3.16, 1.375), (1.13, 3.225, 1.375), [(0, .055), (1, .055)], 8, 'lamp'), tube((1.245, 3.16, 1.40), (1.245, 3.225, 1.40), [(0, .04), (1, .04)], 8, 'amber')), kit='brat')

# ---------------------------------------------------------------- turret: blocks beside the gun
def block(x0, x1): return box(x0, x1, -.02, .15, -.14, .14, ch=0).rot('x', 45).move((0, 1.15, 2.07))
add('turret_block_r', block(.42, .58), 'turret', 'turret_blocks', step=1)
add('turret_block_l', block(-.40, -.20), 'turret', 'turret_blocks', step=1)

# ---------------------------------------------------------------- Iron Fist Light: two launchers, four sensors
def launcher(name, yaw, rise=0):
    """rise: taller foot, so that the head clears what stands next to it all the way round."""
    at = PIVOT[name][0]; mv = lambda m: m.move((0, 0, rise)).rot('z', yaw).move(at)
    add(f'{name}_turntable', tube((0, 0, 0), (0, 0, .15 + rise), [(0, .135), (.8, .135), (1, .11)], 12).move(at), name, 'iron_fist')
    head = join(box(-.115, -.075, -.10, .09, .15, .47), box(.075, .115, -.10, .09, .15, .47), box(-.075, .075, -.10, -.06, .15, .47))
    add(f'{name}_yoke', mv(head), name, 'iron_fist', step=1)
    e = math.radians(20); d = (0, math.cos(e), math.sin(e)); t = M()
    for h in (.24, .385):
        t.add(tube([-.10 * d[0], -.10 * d[1], h - .10 * d[2]], [0, .23 * d[1], h + .23 * d[2]], [(0, .055), (.80, .055), (.80, .064), (1, .064)], 8))
    for i, (q, _) in enumerate(t.F):
        if len(q) == 8: t.F[i] = (q, 'cap')
    add(f'{name}_tubes', mv(t), name, 'iron_fist', tone='metal')


launcher('ifl_launcher_r', 0, .14)
launcher('ifl_launcher_l', 180)
add('ifl_mount_r', join(box(.60, .80, 1.00, 1.36, 1.92, 1.97)), 'turret', 'iron_fist')
add('ifl_bustle_box', box(-.72, -.18, -1.22, -.86, 1.90, 2.26, ch=.03), 'turret', 'iron_fist')


def sensor(name, at, yaw):
    """Octagonal radar plate facing +y, with an infrared camera box on top."""
    r = tube((0, -.09, 0), (0, .07, 0), [(0, .13), (.35, .175), (1, .175)], 8)
    k = facing(r, (0, 1, 0)); recess(r, k, .03, .012, wall='dark', floor='plate')
    c = box(-.10, .10, -.08, .06, .165, .285); recess(c, facing(c, (0, 1, 0)), .018, .02, wall='dark', floor='black')
    l = join(*(tube((x, .035, .225), (x, .052, .225), [(0, .03), (1, .03)], 8, 'glass') for x in (-.042, .042)))
    a = box(-.05, .05, -.24, -.08, -.06, .06)
    mv = lambda m: m.rot('z', yaw).move(at)
    add(f'ifl_sensor_{name}', mv(join(r, c)), 'turret', 'iron_fist', step=1); add(f'ifl_sensor_{name}_lens', mv(l), 'turret', 'iron_fist')
    add(f'ifl_sensor_{name}_arm', mv(a), 'turret', 'iron_fist')


sensor('fr', (1.06, .98, 2.07), -45)
sensor('fl', (-.74, 1.06, 2.09), 40)
sensor('rr', (.84, -1.20, 2.07), -140)
sensor('rl', (-.80, -1.36, 2.07), 145)

# ---------------------------------------------------------------- crew cooling unit on the right rear shoulder (M2A4E1)
add('cooling_unit_1', box(1.13, 1.43, -1.60, -1.14, 1.36, 1.68, ch=.03), kit='cooling_unit', step=1)
add('cooling_unit_2', box(1.13, 1.43, -1.10, -.72, 1.36, 1.62, ch=.03), kit='cooling_unit', step=1)
g = join(*(box(1.17, 1.39, y, y + .035, 1.675, 1.69) for y in (-1.52, -1.44, -1.36, -1.28)))
add('cooling_unit_vents', g, kit='cooling_unit', tone='dark')


# ---------------------------------------------------------------- damage: parts that take the place of an intact one (own GLB, never in the two variants)
DAMAGE = {f'track_{s}_{e}_broken': f'track_{s}_{e}' for s in ('left', 'right') for e in ('front', 'rear')}
TRACK_SPLIT, GROUND = .83, -.063                                  # where the front half of a belt meets the rear half; underside of the belt


def curve(P, step=.02):
    """Smooth line through P, as closely spaced points."""
    P = [np.array(p, float) for p in P]; P = [2 * P[0] - P[1], *P, 2 * P[-1] - P[-2]]; o = []
    for a, b, c, d in zip(P, P[1:], P[2:], P[3:]):
        n = max(2, int(np.linalg.norm(c - b) / step))
        o += [.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3) for t in (k / n for k in range(n))]
    return o + [P[-2]]


def links(line, horn, bare=()):
    """Track links along a line of points: shoes on a dark core. horn: +1 guide horns on the upper face, -1 on the lower one. bare: stretches of y without horns (road wheels)."""
    L = [0]
    for a, b in zip(line, line[1:]): L.append(L[-1] + np.linalg.norm(b - a))
    at = lambda s: np.array([np.interp(s, L, [p[i] for p in line]) for i in range(3)]); n = round(L[-1] / .125); pitch = L[-1] / n; m, core = M(), []
    for k in range(n + 1):
        s = k * pitch; t = at(min(s + .02, L[-1])) - at(max(s - .02, 0)); t /= np.linalg.norm(t); side = np.cross(t, (0, 0, 1.)); side /= np.linalg.norm(side); up = np.cross(side, t); c = at(s)
        q = .10 if 0 < k < n else .06; core.append([c + side * a + up * b for a, b in ((.19, -.012), (.19, .012), (-.19, .012), (-.19, -.012))])
    m.add(loft(core, 'black'))
    for k in range(n):
        s = (k + .5) * pitch; t = at(s + .03) - at(s - .03); t /= np.linalg.norm(t); side = np.cross(t, (0, 0, 1.)); side /= np.linalg.norm(side); up = np.cross(side, t); c = at(s)
        def block(w0, w1, l, z0, z1, top, rest):
            b = box(w0, w1, -l, l, z0, z1); b.V = [c + side * v[0] + t * v[1] + up * v[2] for v in b.V]; b.outward()
            b.F = [(f, top if abs(newell([b.V[i] for i in f]).dot(up)) > .9 else rest) for f, _ in b.F]; m.add(b)
        block(-.25, .25, .046, -.022, .022, 'metal', 'dark')
        if not any(a < c[1] < b for a, b in bare): block(-.035, .035, .03, *((.02, .085) if horn > 0 else (-.085, -.02)), 'shoe', 'dark')
    return m


def thrown(d, straight, bend, turn):
    """Half a belt come apart. d = 1: off the sprocket at the front, d = -1: off the idler at the rear. The lower run lies flat and wanders outward past the hull,
    the upper run has dropped onto the road wheels."""
    y0 = TRACK_SPLIT + .012 * d; low = [np.array((1.19, y0, GROUND + .022))]; n = 60
    for k in range(1, n + 1):
        s = (straight + bend) * k / n; f = max(0, (s - straight) / bend); a = math.radians(turn) * f * f * (3 - 2 * f); h = (straight + bend) / n
        p = low[-1] + (math.sin(a) * h, d * math.cos(a) * h, 0); p[2] = GROUND + .022 + .05 * max(0, f - .6) / .4; low.append(p)
    hang = [(.842, .97), (1.25, .985), (1.575, 1.01), (1.72, .945), (1.80, .77), (1.93, .56), (2.20, .50), (2.51, .55), (2.71, .465), (2.79, .30)] if d > 0 else \
           [(.818, .97), (.45, .985), (.08, 1.01), (-.065, .945), (-.14, .77), (-.27, .56), (-.55, .50), (-.86, .55), (-1.06, .465), (-1.14, .30)]
    return join(links(low, 1, [(-1.15, .68), (.98, 2.80)]), links(curve([(1.19, y, z) for y, z in hang]), -1, [(-1.3, .68), (.98, 2.95)]))


for s, e, *how in (('right', 'front', 1, 2.30, 1.10, 32), ('left', 'front', 1, 2.42, .85, 21), ('right', 'rear', -1, 2.15, 1.55, 30), ('left', 'rear', -1, 2.30, 1.22, 40)):
    m = thrown(*how); add(f'track_{s}_{e}_broken', m if s == 'right' else m.mirror(), kit='damage')
