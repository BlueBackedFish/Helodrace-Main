"""Parts that turn the low-poly M3A3 into an M2A4. Units of the base model (about 0.875-0.92 per metre), +X right, +Y nose, +Z up.
Modelled by hand from photographs; see README.md for what each part is based on. x is measured from the hull centre line (CX)."""
import math
from geom import M, box, facing, loft, prism, recess, ring, rod, tube

CX = -.3125                                  # the base model is not centred on x = 0
TURRET = (-.285 - CX, -.034, 1.522)          # turret pivot of the base model, relative to the centre line
REMOVE = {                                   # base nodes (index in model.gltf) that an M2A4 does not have, or that a new part replaces
    'M3 roof hatch with periscopes in it': [195, 196, 197, 198, 199, 200, 201, 202, 203, 204],
    'single-lens driver camera': [299, 300],
    'light tow eyes, front': [247, 249, 252, 253], 'light tow eyes, rear': [241, 243, 244, 245],
    'missile, launch tube and spent tube lying beside the vehicle': [261, 262, 264, 266, 268, 270, 272, 274, 276, 279, 280, 282, 284, 286, 288, 290, 292, 294, 297],
}
KITS = {'brat': 'root', 'turret_blocks': 'turret', 'iron_fist': 'turret', 'cooling_unit': 'root'}         # detachable: node that carries it
PIVOT = {'ifl_launcher_r': (.70, 1.33, 1.97), 'ifl_launcher_l': (-.42, -1.03, 2.26)}                      # each launcher trains on its own
PARTS = []


def add(name, mesh, node='root', kit=None, step=0, tone=None):
    """step: tones lighter or darker than a plain surface facing the same way. tone: fixed swatch for faces without a tag."""
    PARTS.append(dict(name=name, mesh=mesh, node=node, kit=kit, step=step, tone=tone))


def pair(name, mesh, **k):
    add(name + '_r', mesh, **k); add(name + '_l', mesh.mirror(), **k)


def join(*ms):
    o = M()
    for m in ms: o.add(m)
    return o


# ---------------------------------------------------------------- hull: what every M2A4 has
# IFV cargo hatch: angular bulged lid without periscopes; the three periscopes sit on the strip behind it
add('roof_hatch_frame', box(-.60, .60, -1.83, -1.20, 1.60, 1.665))
add('roof_hatch', loft([[(-.55, -1.80, 1.66), (.55, -1.80, 1.66), (.47, -1.24, 1.66), (-.47, -1.24, 1.66)],
                        [(-.40, -1.70, 1.728), (.40, -1.70, 1.728), (.34, -1.38, 1.728), (-.34, -1.38, 1.728)]]), step=1)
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

# ---------------------------------------------------------------- BRAT reactive armour
def seams(m, d):
    """Only the outer face of a tile is painted; its edges are dark, so that the joints read from every side."""
    k = facing(m, d); m.F = [(f, t if i == k else 'gap') for i, (f, t) in enumerate(m.F)]; return m
def tile_wall(x, ys, z0, z1, t, slant=0, covered=-99):
    g = .0125
    out = []
    for y0, y1 in zip(ys, ys[1:]):
        m = prism([(x, z0 + g), (x + t - slant, z0 + g), (x + t, z1 - g), (x, z1 - g)], 'y', y0 + g, y1 - g); k = facing(m, (0, 0, 1)); seams(m, (1, 0, 0))
        if y0 > covered - .01: m.F[k] = (m.F[k][0], '')                                  # the top edge of the wall catches the light
        out.append(m)
    return out
def rows(y0, y1, w):
    k = max(1, round((y1 - y0) / w)); return [y0 + (y1 - y0) * i / k for i in range(k + 1)]


W = .32
for sd, k in ((1, 'r'), (-1, 'l')):
    y0 = -2.0; lo = y0 + W * 14; up = y0 + W * (12 if sd > 0 else 9)           # the left side plate is cut away beside the driver
    f = (lambda m: m) if sd > 0 else (lambda m: m.mirror())
    rail = [box(1.465, 1.525, y0 - .01, lo + .01, .885, 1.18), box(1.465, 1.525, y0 - .01, up + .01, 1.18, 1.50)]
    add(f'brat_side_rail_{k}', f(join(*rail)), kit='brat', tone='gap')
    add(f'brat_side_{k}', f(join(*tile_wall(1.525, rows(y0, lo, W), .885, 1.19, .11, covered=up), *tile_wall(1.525, rows(y0, up, W), 1.19, 1.495, .11))), kit='brat', step=1)
    add(f'brat_skirt_rail_{k}', f(box(1.525, 1.555, -1.77, -1.77 + W * 13, .47, .84)), kit='brat', tone='gap')
    add(f'brat_skirt_{k}', f(join(*tile_wall(1.55, rows(-1.77, -1.77 + W * 13, W), .47, .84, .12, .06))), kit='brat')
# glacis: three rows between the headlights, split into two panels as on the vehicle. Local frame: v up the slope, h off the plate
SL = math.degrees(math.atan(.6)); G = (3.13, 1.035)
def slope(x0, x1, v0, v1, h0, h1): return box(x0, x1, -v1, -v0, h0, h1).rot('x', -SL).move((0, *G))
cols = [-.87 + .245 * i for i in range(4)], [-.10 + .245 * i for i in range(5)]
for nm, cs in zip(('l', 'r'), cols):
    add(f'brat_glacis_rail_{nm}', slope(cs[0], cs[-1], 0, .81, .0, .045), kit='brat', tone='gap')
    add(f'brat_glacis_{nm}', join(*(seams(slope(x0 + .0125, x1 - .0125, .27 * j + .0125, .27 * j + .2575, .04, .13), (0, .515, .857)) for j in range(3) for x0, x1 in zip(cs, cs[1:]))), kit='brat', step=1)

# ---------------------------------------------------------------- turret: blocks beside the gun
def block(x0, x1): return box(x0, x1, -.02, .15, -.14, .14, ch=0).rot('x', 45).move((0, 1.15, 2.07))
add('turret_block_r', block(.42, .58), 'turret', 'turret_blocks', step=1)
add('turret_block_l', block(-.40, -.20), 'turret', 'turret_blocks', step=1)

# ---------------------------------------------------------------- Iron Fist Light: two launchers, four sensors
def launcher(name, at, yaw):
    x, y, z = at; mv = lambda m: m.rot('z', yaw).move(at)
    add(f'{name}_turntable', mv(tube((0, 0, 0), (0, 0, .15), [(0, .135), (.8, .135), (1, .11)], 12)), name, 'iron_fist')
    head = join(box(-.115, -.075, -.10, .09, .15, .47), box(.075, .115, -.10, .09, .15, .47), box(-.075, .075, -.10, -.06, .15, .47))
    add(f'{name}_yoke', mv(head), name, 'iron_fist', step=1)
    e = math.radians(20); d = (0, math.cos(e), math.sin(e)); t = M()
    for h in (.24, .385):
        t.add(tube([-.10 * d[0], -.10 * d[1], h - .10 * d[2]], [0, .23 * d[1], h + .23 * d[2]], [(0, .055), (.80, .055), (.80, .064), (1, .064)], 8))
    for i, (q, _) in enumerate(t.F):
        if len(q) == 8: t.F[i] = (q, 'cap')
    add(f'{name}_tubes', mv(t), name, 'iron_fist', tone='metal')


launcher('ifl_launcher_r', PIVOT['ifl_launcher_r'], 0)
launcher('ifl_launcher_l', PIVOT['ifl_launcher_l'], 180)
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
