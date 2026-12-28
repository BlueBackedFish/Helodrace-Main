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
KITS = {'brat': 'root', 'turret_blocks': 'turret', 'iron_fist': 'turret', 'cooling_unit': 'root', 'brat_turret': 'turret'}         # detachable: node that carries it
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
h = box(-.60, .60, -1.83, -1.26, 1.60, 1.665); recess(h, facing(h, (0, 0, 1)), .075, .027, wall='black', floor='black'); add('roof_hatch_frame', h)      # dark opening under the lid; its floor stays above the roof plate at 1.631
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


# Every module is a node of its own, under the id the game gives it (Helodrace-LobosArsenal, Defs/Vehicles/M2A4.xml): numbered from the front, the upper row
# before the middle one. The closing pieces at both ends belong to the module next to them, as they do there.
TILES = {}                                                                                  # id: (row, column); neighbours never share a row and a column's parity
def module(name, mesh, row, col, step=1): TILES[name] = (row, col); add(name, mesh, kit='brat', step=step)


for sd, k in ((1, 'r'), (-1, 'l')):
    f = (lambda m: m) if sd > 0 else (lambda m: m.mirror()); first = 0 if sd > 0 else 5       # the upper row starts behind the driver's hatch on the left
    back = Y1 - W * 15; up = Y1 - W * first; K = k.upper(); zt = 1.50 if sd > 0 else 1.205
    add(f'brat_side_rail_{k}', f(join(box(1.465, 1.52, back + .005, Y1 - .005, .885, 1.215), box(1.465, 1.52, back + .005, up - .005, 1.215, 1.50))), kit='brat', tone='gap')
    r = lambda y, x, z0, z1: [(1.465, y, z0), (x, y, z0), (x, y, z1), (1.465, y, z1)]
    ahead = prism([(1.465, Y1), (OUT, Y1), (1.505, Y1 + .26), (1.465, Y1 + .26)], 'z', .895, zt)      # wedge down to the hull in front, a point behind
    behind = loft([r(back, OUT, Z[1], Z[3]), r(back - .24, 1.485, 1.13, 1.25)])
    mid, upper = (lambda c: tile(c, 1, 1.50, c < first - 1)), (lambda c: tile(c, 2, 1.50, True)); row = []
    if sd > 0: row += [(join(ahead, upper(0)), 2, 0), (mid(0), 1, 0)]
    else: row += [(ahead, 1, -1), *((mid(c), 1, c) for c in range(5)), (lit_top(seams(prism([(up + GAP, Z[2] + GAP), (up + W - GAP, Z[2] + GAP), (up + GAP, Z[3])], 'x', 1.50, OUT), (1, 0, 0))), 2, 4)]
    for c in range(max(1, first), 14): row += [(upper(c), 2, c), (mid(c), 1, c)]
    row += [(upper(14), 2, 14), (join(mid(14), behind), 1, 14)]
    for i, (m, a, c) in enumerate(row, 1): module(f'BRAT_{K}_{i:02}', f(m), a, c)
    low = [(slats(Y1 + GAP, Y1 + .25), -1, -2), *((tile(c, 0, 1.54), c, 0) for c in range(13)), (join(tile(13, 0, 1.54), slats(back + GAP, back + W - GAP).tag('-2')), 13, 0)]      # goes with the skirt behind it
    for i, (m, c, q) in enumerate(low, 1): module(f'BRAT_{K}L_{i:02}', f(m), 0, c, q)
    for e, y0, y1 in (('front', Y1 - W * 7, Y1 + .25), ('rear', back + .005, Y1 - W * 7)): add(f'brat_skirt_rail_{k}_{e}', f(box(1.525, 1.55, y0, y1, .475, .885)), kit='brat', tone='gap')
    top = [(3.45, 1.05), (2.93, 1.40), (2.90, 1.40)] if sd > 0 else [(3.45, 1.05), (3.20, 1.205), (2.90, 1.205)]
    add(f'brat_nose_plate_{k}', f(prism([(2.90, .895), (3.45, .895), *top], 'x', 1.465, 1.50)), kit='brat')      # the plate that runs on along the nose

# glacis: three rows over the whole width, the upper one flatter; the outer right column has two. The headlights of the base model end up inside the tiles
hull = lambda y: 1.08 + (3.0 - y) * .6
face = lambda y: hull(y) + .228
def glacis(y0, y1):                                                                         # y0 front, y1 back, on the face
    y0 -= GAP; y1 += GAP; return [(y0, face(y0)), (y1, face(y1)), (y1 - .074, face(y1) - .123), (y0 - .074, face(y0) - .123)]
ROWS = (glacis(3.48, 3.23), (0, .515, .857)), (glacis(3.23, 2.98), (0, .515, .857)), ([(2.98 - GAP, 1.32), (2.57, 1.445), (2.56, 1.395), (2.906, 1.20)], (0, .29, .957))
def bed(x0, x1, n):
    e = [(2.98, face(2.98) - .05), (2.98, hull(2.98) - .02)] if n == 2 else [(2.98, face(2.98) - .05), (2.60, 1.39), (2.60, hull(2.60) - .02)]
    return prism([(3.39, hull(3.39) - .02), (3.44, face(3.44) - .05), *e], 'x', x0 + GAP, x1 - GAP)
PL, PR, PX = [-1.29 + .29 * i for i in range(4)], [-.40 + .29 * i for i in range(6)], [1.05, 1.34]
add('brat_glacis_rail_l', bed(PL[0], PL[-1], 3), kit='brat', tone='gap'); add('brat_glacis_rail_r', bed(PR[0], PR[-1], 3), kit='brat', tone='gap'); add('brat_glacis_rail_x', bed(*PX, 2), kit='brat', tone='gap')
cells = [*zip(PL, PL[1:]), *zip(PR, PR[1:]), tuple(PX)]                                     # columns from the left
for (p, d), row, ids in zip(ROWS, range(3), ((2, 9, 8, 7, 6, 5, 4, 3, 1), (18, 17, 16, 14, 13, 12, 11, 10, 15), (26, 25, 24, 23, 22, 21, 20, 19))):
    for c, i in enumerate(ids): module(f'BRAT_F_{i:02}', seams(prism(p, 'x', cells[c][0] + GAP, cells[c][1] - GAP), d), row, c)
# headlights moved up onto the tiles
h = box(1.03, 1.33, 3.08, 3.24, 1.16, 1.50, ch=.03); recess(h, facing(h, (0, 1, 0)), .03, .06, wall='dark', floor='dark')
pair('brat_headlight', h, kit='brat', step=1)
pair('brat_headlight_lamp', join(tube((1.13, 3.16, 1.375), (1.13, 3.225, 1.375), [(0, .055), (1, .055)], 8, 'lamp'), tube((1.245, 3.16, 1.40), (1.245, 3.225, 1.40), [(0, .04), (1, .04)], 8, 'amber')), kit='brat')

# ---------------------------------------------------------------- turret: blocks beside the gun
def block(x0, x1): return box(x0, x1, -.02, .15, -.14, .14, ch=0).rot('x', 45).move((0, 1.15, 2.07))
add('turret_block_r', block(.42, .58), 'turret', 'turret_blocks', step=1)
add('turret_block_l', block(-.40, -.20), 'turret', 'turret_blocks', step=1)

# ---------------------------------------------------------------- turret: BRAT modules worn when Iron Fist is not fitted (own GLB: the two do not go together)
def on_face(quad, u0, u1, v0, v1, t=.07):
    """Tile on a flat face. quad: the face's corners (two low ones, the two high ones above them in reverse); it looks up; u, v: the part of it that the tile covers."""
    a, b, c, d = (np.array(q, float) for q in quad); at = lambda u, v: (a * (1 - u) + b * u) * (1 - v) + (d * (1 - u) + c * u) * v
    P = [at(u0, v0), at(u1, v0), at(u1, v1), at(u0, v1)]; P = P if newell(P)[2] > 0 else P[::-1]; n = newell(P); return seams(loft([[q - n * .01 for q in P], [q + n * t for q in P]]), n)
CHEEK_L, CHEEK_R = [(-.78, 1.05, 1.91), (-.40, 1.32, 1.91), (-.40, 1.0, 2.24), (-.74, .73, 2.24)], [(.39, 1.33, 1.91), (1.14, 1.05, 1.84), (.83, .75, 2.24), (.40, 1.02, 2.24)]
FLANK = [(1.14, 0, 1.84), (1.14, 1, 1.84), (.84, 1, 2.25), (.84, 0, 2.25)]                  # right side of the turret; u is y
FACES = {2: (CHEEK_L, .52, .97, .08, .92), 4: (CHEEK_L, .03, .48, .08, .92), 5: (CHEEK_R, .31, .62, .10, .49), 6: (CHEEK_R, .65, .96, .10, .49), 7: (CHEEK_R, .31, .62, .53, .92), 8: (CHEEK_R, .65, .96, .53, .92),
         9: (FLANK, .47, .69, .54, .95), 10: (FLANK, .47, .69, .07, .50), 11: (FLANK, .23, .45, .54, .95), 12: (FLANK, .23, .45, .07, .50), 13: (FLANK, -.21, .01, .07, .50), 14: (FLANK, -.45, -.23, .54, .95), 15: (FLANK, -.45, -.23, .07, .50)}
for i in range(1, 16):                                                                      # 1 and 3 are the blocks beside the gun
    add(f'BRAT_T_{i:02}', block(-.40, -.20) if i == 1 else block(.42, .58) if i == 3 else on_face(*FACES[i]), 'turret', 'brat_turret', step=1)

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
DAMAGE = {                                                        # broken part: the intact nodes it stands in for (with all that hangs on them)
    **{f'track_{s}_{e}_broken': (f'track_{s}_{e}',) for s in ('left', 'right') for e in ('front', 'rear')},
    'gun_broken': ('gun_barrel',), 'tow_broken': ('tow_launcher',), 'gunner_sight_broken': ('gunner_sight', 'base_130', 'base_135'),
    **{f'ifl_launcher_{s}_broken': (f'ifl_launcher_{s}_yoke', f'ifl_launcher_{s}_tubes') for s in 'rl'},
    **{f'skirt_{s}_{e}_broken': (*(f'skirt_{s}_{e}_{i}' for i in (1, 2, 3)), f'brat_skirt_rail_{s[0]}_{e}', *(f'BRAT_{s[0].upper()}L_{i:02}' for i in (range(1, 9) if e == 'front' else range(9, 16)))) for s in ('left', 'right') for e in ('front', 'rear')},
    **{f'suspension_{s}_{e}_broken': tuple(f'{k}_{s}_{i}' for i in w for k in ('wheel', 'wheel_inner', 'arm')) for s in ('left', 'right') for e, w in (('front', (3,)), ('rear', (4, 5)))},
    'engine_deck_broken': ('engine_deck', 'exhaust_cover'),
    'ramp_broken': ('ramp',), 'roof_hatch_broken': ('roof_hatch',), 'driver_hatch_broken': ('driver_hatch', 'base_68', 'base_69', 'base_72', 'base_73'),
    'headlight_left_broken': ('base_209', 'base_211', 'base_212', 'base_213', 'base_214'), 'headlight_right_broken': ('base_210', 'base_215', 'base_216', 'base_217', 'base_218'),
    'brat_headlight_left_broken': ('brat_headlight_l', 'brat_headlight_lamp_l'), 'brat_headlight_right_broken': ('brat_headlight_r', 'brat_headlight_lamp_r'),      # the raised ones of the reactive armour
    'smoke_launchers_broken': tuple(f'base_{i}' for i in (78, 79, 80, 81, 82, 83, 84, 85, 86, 87)),
}
BREAKS = {'brat_headlight_left': ('BRAT_F_02', 'BRAT_F_09', 'BRAT_F_17', 'BRAT_F_18'), 'brat_headlight_right': ('BRAT_F_01', 'BRAT_F_03', 'BRAT_F_10', 'BRAT_F_15')}      # what goes with a module that blows up: the four each headlight stands on
ONE = (('hull', 'engine_deck', 'engine_deck_broken'), *((p,) for p in ('BRAT_L_', 'BRAT_R_', 'BRAT_LL_', 'BRAT_RL_', 'BRAT_F_', 'BRAT_T_')))      # names (beginnings, for the tiles) that count as one part when lines are drawn between parts
def same(names): return [[n for n in names if n in g or len(g) == 1 and n.startswith(g[0])] for g in ONE]
TRACK_SPLIT, GROUND = .83, -.063                                  # where the front half of a belt meets the rear half; underside of the belt



def is_deck(V, n):
    """Does this face of the base hull (world corners, normal) belong to the raised deck over the engine? Not the roof edge behind it nor the hull top below it."""
    return all(-.24 < v[0] - CX < 1.27 and 1.46 < v[1] < 2.39 and 1.44 < v[2] < 1.64 for v in V) and not (max(v[1] for v in V) < 1.475 and n[1] > .5) and not (n[2] > .9 and max(v[2] for v in V) < 1.52)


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


def sheet(P, t=.008, tag='burnt', face=None):
    """Bent or torn piece of plate: flat polygon P with thickness t, centred on it. face: tag of the side the points run counter-clockwise on."""
    P = [np.array(p, float) for p in P]; n = newell(P) * t / 2; m = loft([[p - n for p in P], [p + n for p in P]], tag)
    if face is not None: m.F = [(f, face if newell([m.V[i] for i in f]).dot(n) > .9 * t / 2 else k) for f, k in m.F]
    return m


def burst(p0, p1, r, flare, length, n=6, tag='metal', wall=.006):
    """Tube torn open at p1: black inside, petals of its wall bent outward."""
    p0, p1 = np.array(p0, float), np.array(p1, float); d = (p1 - p0) / np.linalg.norm(p1 - p0); u = np.cross((0, 0, 1.), d); u /= np.linalg.norm(u); w = np.cross(d, u); on = lambda a, q: q * (math.cos(a) * u + math.sin(a) * w)
    m = plain(tube(p0, p1, [(0, r), (1, r), (1, r * .72), (.9, r * .72)], 10, tag)); m.F = [(f, 'black' if q >= 20 and q != len(m.F) - 2 else t) for q, (f, t) in enumerate(m.F)]
    for k in range(n):
        a = 2 * math.pi * (k + .25) / n; h = math.pi / n * .92; out = flare * (.75 + .5 * (k * 7 % 5) / 4); far = length * (.7 + .6 * (k * 3 % 4) / 3)
        m.add(sheet([p1 + on(a - h, r), p1 + on(a + h, r), p1 + on(a + h * .25, r + out) + d * far, p1 + on(a - h * .4, r + out * .8) + d * far * .8], wall, tag))
    return m


# 25 mm gun: barrel knocked aside and burst, half its length gone
gx, gz = .094, 1.994; bend = np.array((gx, 1.78, gz)); g = np.array((math.sin(math.radians(15)), math.cos(math.radians(15)), -.10)); end = bend + g * .44
add('gun_broken', join(plain(tube((gx, 1.36, gz), (gx, 1.80, gz), [(0, .033), (.9, .031), (1, .033)], 10, 'barrel')), burst(bend - g * .015, end, .033, .035, .10, tag='barrel')), 'gun', 'damage')

# TOW launcher: roof and outer side blown open, one tube cut through, cover gone; torn off the rear hinge, so the back end has swung outward
X = lambda d: TX0 + d
hole = [(X(0), .56), (X(.07), .50), (X(.05), .43), (X(.17), .40), (X(.205), .30), (X(.13), .24), (X(.19), .15), (X(.08), .12), (X(.10), .03), (X(0), -.02)]
soot = [(X(.002), -.13), (X(.11), -.09), (X(.14), .02), (X(.235), .07), (X(.215), .20), (X(.252), .31), (X(.225), .46), (X(.12), .50), (X(.10), .61), (X(.002), .68)]
tow = join(prism([(TX1, TY0), (TX1, TY1), (TX0, TY1), *hole, (TX0, TY0)], 'z', TZ1 - .02, TZ1),
           prism([(TX0 + .002, .56), *hole[1:-1], (TX0 + .002, -.02), *soot], 'z', TZ1 - .01, TZ1 + .004, 'soot'),
           prism([(TY0, TZ0), (TY1, TZ0), (TY1, TZ1 - .003), (.56, TZ1 - .003), (.50, 2.16), (.44, 2.19), (.36, 2.04), (.27, 2.10), (.18, 1.99), (.10, 2.13), (.04, 2.10), (-.02, TZ1 - .003), (TY0, TZ1 - .003)], 'x', TX0, TX0 + .02),
           box(TX1 - .02, TX1, TY0, TY1, TZ0, TZ1 - .003), box(TX0, TX1, TY0, TY0 + .02, TZ0, TZ1 - .003),
           prism([(TX0, TZ0), (TX1, TZ0), (TX1, TZ1 - .003), (X(.17), TZ1 - .003), (X(.15), 2.12), (X(.10), 2.16), (X(.07), 2.02), (X(0), 2.06)], 'y', TY1 - .02, TY1),
           box(X(.015), TX1 - .015, TY0 + .015, TY1 - .015, TZ0 + .01, 2.02, 'black'),
           burst((X(.13), TY0 + .01, 2.127), (X(.12), .06, 2.135), .075, .03, .07), burst((X(.13), .70, 2.127), (X(.15), .47, 2.10), .075, .02, .06),
           *[box(X(-.034), X(.01), .42, .455, 1.839, 1.905), box(X(-.069), X(.01), -.175, -.06, 1.99, 2.066)],
           prism([(TX1 - .01, .66), (TX1 - .01, .47), (TX1 + .03, .44), (HX - .03, .53), (HX + .02, .50), (HX + .02, .66)], 'z', HZ - .03, HZ + .01),
           sheet([(X(.17), .40, TZ1), (X(.205), .30, TZ1), (X(.27), .31, TZ1 + .09), (X(.25), .40, TZ1 + .06)]), sheet([(X(.19), .15, TZ1), (X(.08), .12, TZ1), (X(.12), .03, TZ1 + .10)]),
           sheet([(X(.0), .56, TZ1), (X(.07), .50, TZ1), (X(.07), .60, TZ1 + .08)]), sheet([(X(0), .36, 2.04), (X(0), .27, 2.10), (X(-.10), .29, 2.07), (X(-.09), .36, 2.03)]), sheet([(X(0), .10, 2.13), (X(0), .18, 1.99), (X(-.08), .13, 2.09)]))
for n in ('upper', 'lower'):
    q = next(p for p in PARTS if p['name'] == f'tow_tube_{n}')['mesh']; tow.add(q.copy())
add('tow_broken', tow.rot('z', -7, (HX, .66, HZ)).rot('x', .8, (HX, .66, HZ)), 'tow_launcher', 'damage', step=1)

# gunner's sight: head smashed from the front left, roof peeled back, optics lying open
x0, x1, y0, y1, z0, z1 = -.688, -.188, .344, .656, 2.278, 2.432
rim = [(-.50, y1), (-.47, .60), (-.40, .575), (-.42, .50), (-.33, .47), (-.36, .41), (-.47, .435), (-.53, .39), (-.60, .42), (x0, .385)]
add('gunner_sight_broken', join(
    prism([(x0, y0), (x1, y0), (x1, y1), *rim], 'z', z1 - .018, z1), prism([(-.50, y1 - .002), *rim[1:-1], (x0 + .002, .385), (x0 + .002, .362), (-.60, .385), (-.53, .358), (-.46, .40), (-.34, .372), (-.285, .47), (-.37, .52), (-.355, .595), (-.42, .63), (-.44, y1 - .002)], 'z', z1 - .01, z1 + .004, 'soot'),
    box(x1 - .02, x1, y0, y1, z0, z1 - .003), box(x0, x1, y0, y0 + .02, z0, z1 - .003),
    prism([(y0, z0), (y1, z0), (y1, 2.315), (.60, 2.33), (.56, 2.30), (.50, 2.36), (.45, 2.345), (.385, z1 - .003), (y0, z1 - .003)], 'x', x0, x0 + .02),
    prism([(x0, z0), (x1, z0), (x1, z1 - .003), (-.50, z1 - .003), (-.51, 2.37), (-.55, 2.385), (-.58, 2.32), (-.64, 2.335), (x0, 2.315)], 'y', y1 - .02, y1),
    box(x0 + .015, x1 - .015, y0 + .015, y1 - .015, z0, 2.30, 'black'),
    plain(tube((-.60, .43, 2.335), (-.575, .58, 2.33), [(0, .045), (1, .05)], 8, 'metal')), plain(tube((-.46, .45, 2.335), (-.50, .57, 2.345), [(0, .035), (1, .04)], 8, 'metal')),
    sheet([(-.655, .60, 2.31), (-.60, .585, 2.345), (-.625, .64, 2.33)], .006, 'glass'), sheet([(-.53, .60, 2.31), (-.46, .61, 2.32), (-.50, .645, 2.36)], .006, 'glass'), sheet([(-.44, .50, 2.31), (-.40, .53, 2.32), (-.45, .55, 2.34)], .006, 'glass'),
    sheet([(-.60, .42, z1), (-.53, .39, z1), (-.47, .435, z1), (-.48, .33, z1 + .10), (-.60, .30, z1 + .12), (-.66, .345, z1 + .08)], .012, 'burnt', 'burnt'),
    sheet([(-.33, .47, z1), (-.42, .50, z1), (-.40, .575, z1), (-.31, .585, z1 + .06), (-.29, .50, z1 + .07)], .012),
    sheet([(-.70, .665, 2.29), (-.62, .74, 2.285), (-.60, .72, 2.40), (-.67, .655, 2.41)], .012, '')), 'turret', 'damage', step=2)

# Iron Fist launchers: head shot away, stump of the yoke, one tube hanging loose. The foot stays, so the stump keeps the direction it had.
for name, yaw, rise in (('ifl_launcher_r', 0, .14), ('ifl_launcher_l', 180, 0)):
    a = math.radians(-58); d = np.array((-math.sin(a) * .97, math.cos(a) * .97, .10)); c = np.array((-.03, -.02, .245))
    m = join(prism([(-.10, .14), (.09, .14), (.09, .21), (.04, .19), (0, .29), (-.05, .25), (-.10, .37)], 'x', -.115, -.075), prism([(-.075, .14), (.115, .14), (.115, .20), (.06, .25), (.02, .21), (-.03, .33), (-.075, .30)], 'y', -.10, -.06),
             prism([(-.10, .14), (.02, .14), (-.02, .19), (-.06, .17), (-.10, .20)], 'x', .075, .115),
             prism([(.105, -.02), (.085, .05), (.03, .06), (.02, .105), (-.05, .08), (-.07, .02), (-.07, -.05), (.03, -.055), (.07, -.055)], 'z', .14, .156, 'soot'),
             burst(c - d * .06, c + d * .165, .055, .03, .055), sheet([(-.115, .04, .19), (-.115, 0, .29), (-.17, .05, .26)]), sheet([(.02, -.10, .21), (-.03, -.10, .33), (0, -.17, .30), (.03, -.15, .24)]),
             sheet([(-.05, .03, .16), (.0, .06, .16), (-.04, .10, .20)]))
    add(f'{name}_broken', m.move((0, 0, rise)).rot('z', yaw).move(PIVOT[name][0]), name, 'damage', step=1)


# Track skirts: blown off their hinges, what is left of the plates hangs. The reactive cases of the lowest row and their rail go with them.
def torn_strip(edge):
    """What still sits on the hinges: ragged below, with a burnt rim. edge: (y, z) from the front end to the rear end."""
    top = [(edge[-1][0], .845), (edge[0][0], .845)]
    return join(prism([*top, *edge], 'x', 1.460, 1.50), prism([(y, .83) for y, _ in top] + [(y, z - .035 - .02 * (k % 2)) for k, (y, z) in enumerate(edge)], 'x', 1.472, 1.492, 'burnt'))


def hanging(poly, hinge, drop, swing):
    """Plate on one hinge (y, z): dropped by so many degrees in its own plane, its lower edge swung outward."""
    m = join(prism(poly, 'x', 1.482, 1.508)); return m.rot('x', drop, (0, *hinge)).rot('y', -swing, (1.495, 0, hinge[1]))


HINGE = .80
SKIRTS = {                                                        # modelled on the right side; the left ones are different plates, only turned over
    ('right', 'front'): ([(3.39, .80), (3.22, .60), (3.04, .66), (2.86, .50), (2.66, .68), (2.44, .73), (2.28, .79), (1.52, .795), (1.44, .70), (1.24, .56), (1.02, .69), (.84, .53), (.68, .60)],
                         [([(2.24, .83), (1.52, .83), (1.52, .44), (1.70, .47), (1.84, .42), (2.24, .44)], (2.18, HINGE), 24, 20)]),
    ('right', 'rear'): ([(.64, .795), (-.12, .79), (-.20, .72), (-.42, .74), (-.60, .58), (-.80, .64), (-.95, .46), (-1.40, .44), (-1.77, .44)],
                        [([(.62, .83), (-.12, .83), (-.12, .52), (.02, .44), (.62, .44)], (.25, HINGE), 0, 42)]),
    ('left', 'front'): ([(3.39, .80), (3.30, .795), (2.34, .79), (2.28, .60), (2.10, .52), (1.92, .64), (1.70, .57), (1.54, .70), (1.30, .74), (1.10, .79), (.68, .795)],
                        [([(3.36, .83), (2.34, .83), (2.34, .44), (3.12, .44)], (2.44, HINGE), -17, 26)]),
    ('left', 'rear'): ([(.64, .60), (.46, .50), (.28, .64), (.06, .72), (-.14, .79), (-.98, .795), (-1.04, .68), (-1.24, .56), (-1.46, .66), (-1.62, .52), (-1.77, .60)],
                       [([(-.20, .83), (-.94, .83), (-.94, .44), (-.72, .48), (-.50, .43), (-.20, .44)], (-.88, HINGE), -28, 18)]),
}
FLAPS = {('right', 'front'): ((2.86, .50), (3.04, .66)), ('right', 'rear'): ((-.80, .64), (-.60, .58)), ('left', 'front'): ((1.92, .64), (2.10, .52)), ('left', 'rear'): ((-1.46, .66), (-1.24, .56))}
for (sd, e), (edge, plates) in SKIRTS.items():
    (ya, za), (yb, zb) = FLAPS[sd, e]
    m = join(torn_strip(edge), *(hanging(*p) for p in plates), sheet([(1.483, ya, za), (1.483, yb, zb), (1.58, yb + .02, zb - .06), (1.62, ya + .05, za - .03)], .014, 'burnt'))
    add(f'skirt_{sd}_{e}_broken', m if sd == 'right' else m.mirror(), kit='damage')


# Suspension: the three wheels in the middle. One splayed outward on its snapped arm, one leaning, one fallen flat beside the track
def road_wheel(w=.18, r=.25, at=(0, 0, 0), camber=0, toe=0):
    """Outer face toward +x. camber: top leans inward; toe: turned about the upright."""
    m = plain(tube((-w / 2, 0, 0), (w / 2, 0, 0), [(.28, r * .70), (0, r * .78), (0, r), (1, r), (1, r * .78), (.72, r * .70)], 12)); m.F = [(f, 'dark' if 12 <= i < 48 else '') for i, (f, _) in enumerate(m.F)]      # rubber round a dished disc
    m.add(tube((-w * .5, 0, 0), (w * .56, 0, 0), [(0, .05), (.1, .06), (.9, .06), (1, .05)], 8, 'plate'))
    return m.rot('y', camber).rot('z', toe).move(at)


def stub(y, dy, dz):
    """Torsion bar end and what is left of its swing arm."""
    return join(plain(rod((.90, y, .375), (1.10, y, .375), .055, 8, 'metal')), rod((1.07, y, .375), (1.09, y + dy, .375 + dz), .04, 6, 'metal'), sheet([(1.04, y + dy, .34 + dz), (1.13, y + dy, .34 + dz), (1.11, y + dy * 1.4, .40 + dz * 1.2)], .02, 'burnt'))


FLAT = GROUND + .102                                              # middle of a wheel that lies on its side, on its hub
for sd, t in (('right', 1), ('left', -1)):
    f = (lambda m: m) if t > 0 else (lambda m: m.mirror())
    add(f'suspension_{sd}_front_broken', f(join(road_wheel(at=(1.56, 1.24 + .05 * t, .16), camber=-52, toe=10 * t), stub(1.26, -.10, -.09), road_wheel(.12, at=(1.10, 1.20, .27), camber=14, toe=-12 * t))), kit='damage')
    add(f'suspension_{sd}_rear_broken', f(join(road_wheel(at=(1.24, .37, .275), camber=-15, toe=17 * t), road_wheel(.12, at=(1.07, .40, .275), camber=-6),
                                               road_wheel(at=(1.84, -.30 - .10 * t, FLAT), camber=-90 + (0 if t > 0 else 180)), stub(-.24, .13, -.05), road_wheel(.12, at=(1.10, -.22, .27), camber=20, toe=8 * t))), kit='damage')


# Engine deck: grille blown out from below, its panel lying across the hole, exhaust cover sprung open. The outer shape is that of the intact deck.
Z = 1.633                                                         # top of the deck; the turret and the gun pass over it, so nothing may rise above 1.77 near the ring, 1.95 further out (verify.py turns them)
low = [(-.224, 1.469, 1.444), (1.255, 1.469, 1.506), (1.2605, 1.97, 1.472), (1.265, 2.381, 1.444), (.236, 2.381, 1.446), (-.224, 2.131, 1.444)]
top = [(-.231, 1.469), (1.025, 1.469), (1.0275, 1.97), (1.025, 2.131), (.229, 2.131), (-.231, 1.694)]
body = loft([low, [(*p, Z - .011) for p in top]]); body.F = [(f, 'black' if all(abs(body.V[i][1] - 1.7195) < .26 and body.V[i][0] > 1 for i in f) else t) for f, t in body.F]
k = facing(body, (0, 0, 1)); f = body.F[k][0]
recess(body, k, [.015 if body.V[a][1] + body.V[b][1] < 2.95 else .06 for a, b in zip(f, f[1:] + f[:1])], .155, rim='soot', wall='soot', floor='black')
jag = [(-.10, 1.469), (-.04, 1.56), (-.12, 1.66), (-.02, 1.74), (.02, 1.86), (.14, 1.84), (.20, 1.97), (.36, 1.92), (.46, 1.985), (.58, 1.90), (.70, 1.93), (.66, 1.80), (.76, 1.70), (.67, 1.60), (.73, 1.469)]
sooty = [(-.20, 1.469), (-.15, 1.57), (-.215, 1.67), (-.12, 1.77), (-.04, 1.85), (.10, 1.93), (.17, 2.04), (.35, 2.0), (.47, 2.07), (.60, 1.99), (.80, 2.02), (.77, 1.83), (.87, 1.71), (.76, 1.60), (.84, 1.469)]
def slope(u, y, h=0):
    """Point on the right-hand slope of the deck: u 0 at its upper edge, 1 at its lower edge, h above it."""
    t = (y - 1.469) / .912; a, b = np.array((1.025, y, Z - .011)), np.array((1.255 + .01 * t, y, 1.506 - .062 * t)); d = b - a; n = np.array((-d[2], 0, d[0])) / np.linalg.norm(d); return a + d * u + n * h
flap = lambda a, b, dx, dy, dz: sheet([(*a, Z), (*b, Z), (b[0] * .8 + a[0] * .2 + dx, b[1] * .8 + a[1] * .2 + dy, Z + dz * .8), (a[0] * .7 + b[0] * .3 + dx, a[1] * .7 + b[1] * .3 + dy, Z + dz)], .014)
bars = join(*(box(-.25, .25, y, y + .028, -.012, .012, 'metal') for y in (-.115, -.055, .005, .065)), *(box(x, x + .035, -.18, .18, -.016, .016, 'plate') for x in (-.255, .22)), *(box(-.22, .22, y, y + .035, -.016, .016, 'plate') for y in (-.18, .145)))
lid = join(box(-.206, .206, 0, .40, 0, .016), box(-.206, -.19, .01, .39, -.075, .001), box(.19, .206, .01, .39, -.075, .001), box(-.19, .19, .384, .40, -.075, .001))
add('engine_deck_broken', join(
    body, prism([top[0], *jag, top[1], top[3], top[4], top[5]], 'z', Z - .023, Z), prism([*jag, *sooty[::-1]], 'z', Z - .01, Z + .004, 'soot'),
    prism([(.68, 1.469), (.68, 1.25), (.73, 1.29), (.80, 1.37), (.84, 1.469)], 'z', Z - .01, Z + .004, 'soot'),
    flap(jag[6], jag[7], .02, .05, .09), flap(jag[2], jag[3], -.07, .04, .10), flap(jag[12], jag[11], .06, .01, .08),
    box(.02, .22, 1.52, 1.80, 1.46, 1.54, 'metal'), *(plain(rod((.12, y, 1.53), (.12, y, 1.562), .035, 8, 'soot')) for y in (1.58, 1.66, 1.74)), ring((.52, 1.62, 1.50), .115, .012, 'z', 12, 'metal'), plain(rod((.52, 1.62, 1.47), (.52, 1.62, 1.53), .035, 8, 'metal')),
    bars.rot('x', 17).rot('y', -9).rot('z', -24).move((.36, 1.765, 1.665)),
    lid.rot('x', 24).rot('z', -11).move((1.085, 1.40, 1.655)),
    *(sheet([slope(.05, y, .008), slope(.98, y, .008), slope(.98, y + .03, .03), slope(.05, y + .03, .03)], .008, 'metal') for y in (1.84, 1.90)),
    prism([(1.39, 1.60), (1.39, 1.655), (1.47, 1.652), (1.52, 1.625), (1.58, 1.66), (1.64, 1.61), (1.70, 1.63), (1.74, 1.60), (1.74, 1.56), (1.39, 1.56)], 'x', .905, .925, 'burnt'),
    sheet([slope(.02, 1.966, .004), slope(.99, 1.966, .004), slope(.93, 2.10, .004), slope(.70, 2.05, .004), slope(.52, 2.19, .004), slope(.28, 2.06, .004), slope(.02, 2.11, .004)], .008, 'soot')), kit='damage')


# Ramp: one hinge gone, sagging half open; a corner torn away, the door blown out of its frame. Built upright (x, height above the hinge, thickness), then leaned back
edge = [(.815, 1.19), (.16, 1.19), (.05, 1.08), (-.10, 1.12), (-.20, .98), (-.40, 1.03), (-.50, .88), (-.66, .92), (-.815, .74)]
scar = [(.815, 1.12), (.20, 1.10), (.06, .97), (-.08, 1.0), (-.20, .84), (-.38, .90), (-.52, .73), (-.64, .78), (-.815, .58)]
door = [(.17, .15), (.66, .15), (.66, .98), (.56, 1.06), (.22, 1.06), (.14, .97), (.14, .55), (.20, .40)]
both = lambda p, t, tag: [prism(p, 'y', a, b, tag) for a, b in ((-.045 - t, -.04), (.005, .01 + t))]      # on the outer and on the inner face
ramp = join(prism([(-.815, 0), (.815, 0), *edge], 'y', -.045, .01), *both([*edge[1:], *scar[:0:-1]], .004, 'soot'), *both(door, .008, 'black'),
            prism([(-.66, .10), (.02, .10), (.02, .92), (-.07, .95), (-.20, .79), (-.38, .85), (-.53, .68), (-.66, .73)], 'y', -.07, -.045),
            box(.44, .60, -.06, .024, .15, .46, 'plate').rot('y', 24, (.52, 0, .15)),                    # what is left of the door
            sheet([(.05, .01, 1.08), (-.10, .01, 1.12), (-.14, .13, 1.17), (.03, .12, 1.16)], .02), sheet([(-.40, -.04, 1.03), (-.50, -.04, .88), (-.60, -.13, 1.0), (-.46, -.15, 1.08)], .02),
            *(plain(rod((x, 0, .02), (x + .16, 0, .02), .035, 8, 'metal')) for x in (.50, .22)))
add('ramp_broken', ramp.rot('y', 5, (.8, 0, 0)).rot('x', 16.8 + 30).move((0, -1.80, .40)), kit='damage')

# troop hatch: lid torn in two, off its hinges and down in the opening, the rest of it gone
tear = [(.30, -1.80), (.19, -1.69), (.35, -1.60), (.13, -1.51), (.24, -1.41), (.06, -1.31)]
lid = loft([[(-.55, -1.80, 0), *((x, y, 0) for x, y in tear), (-.47, -1.30, 0)], [(-.40, -1.70, .068), *((x - .02, max(-1.70, min(-1.42, y)) + (.004 * i), .068) for i, (x, y) in enumerate(tear)), (-.34, -1.41, .068)]])
add('roof_hatch_broken', join(lid.rot('x', -4, (0, -1.30, 0)).rot('z', 7, (-.4, -1.5, 0)).move((-.02, -.035, 1.632)),
    prism([(x, y) for x, y in tear] + [(x - .09 - .03 * (i % 2), y) for i, (x, y) in reversed(list(enumerate(tear)))], 'z', .066, .074, 'soot').rot('x', -4, (0, -1.30, 0)).rot('z', 7, (-.4, -1.5, 0)).move((-.02, -.035, 1.632)),
    prism([(.525, -1.77), (.60, -1.80), (.60, -1.30), (.56, -1.36), (.585, -1.45), (.55, -1.52), (.59, -1.62), (.545, -1.68)], 'z', 1.655, 1.669, 'soot'),
    sheet([(.36, -1.31, 1.655), (.50, -1.31, 1.655), (.52, -1.40, 1.70), (.40, -1.43, 1.715)], .016), sheet([(.45, -1.76, 1.65), (.34, -1.76, 1.65), (.30, -1.66, 1.63), (.44, -1.62, 1.64)], .02, ''),
    *(plain(rod((x, -1.86, 1.655), (x + .07, -1.86, 1.655), .025, 8, 'metal')) for x in (-.40, .33))), kit='damage', step=1)

# driver's hatch: lid off one arm and turned aside over the black opening, two of the periscopes smashed
C0 = (-.69, 1.755); at = lambda r, a: (C0[0] + r * math.cos(math.radians(a)), C0[1] + r * math.sin(math.radians(a)))
arc = lambda a0, a1, r0, r1, z0, z1, tag='', n=5: join(*(prism([at(r0, a), at(r1, a), at(r1, b), at(r0, b)], 'z', z0, z1, tag) for a, b in ((a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n) for i in range(n))))
add('driver_hatch_broken', join(
    plain(tube((*C0, 1.47), (*C0, 1.535), [(0, .245), (1, .245)], 12)), plain(tube((*C0, 1.50), (*C0, 1.541), [(0, .19), (1, .19)], 12, 'black')),
    arc(-20, 62, .175, .265, 1.535, 1.575), arc(118, 150, .175, .265, 1.535, 1.572, n=2), arc(62, 118, .185, .25, 1.532, 1.545, 'burnt', 3),
    sheet([(*at(.20, 70), 1.545), (*at(.25, 76), 1.545), (*at(.25, 92), 1.575), (*at(.20, 88), 1.58)], .01, 'glass'), sheet([(*at(.21, 104), 1.545), (*at(.27, 100), 1.545), (*at(.29, 112), 1.56)], .01, 'glass'),
    plain(tube((0, 0, 0), (0, 0, .035), [(0, .20), (.7, .20), (1, .165)], 12)).rot('y', -15).rot('x', 5).move((-.885, 1.755, 1.592)),
    join(prism([(1.53, 1.565), (1.53, 1.62), (1.665, 1.60), (1.735, 1.555)], 'x', -.587, -.525)), prism([(1.53, 1.565), (1.53, 1.62), (1.585, 1.615), (1.57, 1.59), (1.60, 1.565)], 'x', -.837, -.775, 'burnt'),
    sheet([(-.60, 1.72, 1.545), (-.52, 1.66, 1.545), (-.47, 1.72, 1.60), (-.55, 1.77, 1.60)], .012)), kit='damage', step=1)

# Headlights: guard crushed, lamps shot out. The plain ones stand on the glacis, the raised ones on the reactive armour
glass_bits = lambda x, y, z: [sheet([(x + a, y + b, z + c), (x + a + .035, y + b + .01, z + c), (x + a + .015, y + b + .03, z + c + .02)], .006, 'lamp') for a, b, c in ((0, 0, 0), (.06, .02, 0), (.10, -.015, .01))]
plain_lamp = lambda t: join(prism([(2.95, 1.05), (3.08, .98), (3.08, 1.20), (2.95, 1.235)], 'x', 1.19, 1.215), prism([(2.95, 1.05), (3.08, .98), (3.08, 1.05), (3.04, 1.03), (3.0, 1.10), (2.95, 1.12)], 'x', .935, .96, 'burnt'),
    box(-.27, 0, -.065, .065, -.012, .012).rot('y', -24 - 5 * t).rot('z', 9 * t).move((1.21, 3.01, 1.225)), burst((1.02, 2.95, 1.12), (1.02, 3.03, 1.10), .055, .022, .03, n=5), plain(tube((1.145, 2.95, 1.17), (1.15, 3.02, 1.15), [(0, .035), (1, .04)], 8, 'burnt')),
    *glass_bits(.98, 3.07, 1.055), prism([(2.92, 1.133), (3.16, .989), (3.162, .993), (2.922, 1.137)], 'x', .95, 1.20, 'soot'))
raised = lambda t: join(prism([(1.03, 1.16), (1.33, 1.16), (1.33, 1.47), (1.29, 1.42), (1.25, 1.44), (1.20, 1.33), (1.14, 1.36), (1.10, 1.27), (1.03, 1.31)], 'y', 3.08, 3.105), box(1.03, 1.33, 3.10, 3.24, 1.16, 1.23), box(1.05, 1.31, 3.10, 3.22, 1.20, 1.245, 'black'),
    prism([(3.10, 1.16), (3.24, 1.16), (3.24, 1.36), (3.20, 1.42), (3.10, 1.46)], 'x', 1.305, 1.33), prism([(3.10, 1.16), (3.24, 1.16), (3.24, 1.25), (3.18, 1.24), (3.10, 1.30)], 'x', 1.03, 1.055, 'burnt'),
    box(-.24, 0, -.07, .07, -.012, .012).rot('y', -20 - 6 * t).rot('z', 12 * t).move((1.325, 3.16, 1.445)), burst((1.13, 3.11, 1.29), (1.13, 3.18, 1.28), .05, .02, .03, n=5), *glass_bits(1.08, 3.20, 1.25))
for sd, t in (('right', 1), ('left', -1)):
    f = (lambda m: m) if t > 0 else (lambda m: m.mirror())
    add(f'headlight_{sd}_broken', f(plain_lamp(t)), kit='damage', step=1); add(f'brat_headlight_{sd}_broken', f(raised(t)), kit='damage', step=1)

# Smoke dischargers on both cheeks of the turret: racks bent, one tube burst, one hanging, the others gone
add('smoke_launchers_broken', join(
    box(-.105, .105, -.05, .05, -.06, .055, 'plate').rot('x', 14).rot('z', 34).move((-.59, 1.11, 1.825)), burst((-.66, 1.10, 1.85), (-.715, 1.175, 1.875), .036, .02, .035, n=5, tag='dark'), burst((-.585, 1.15, 1.86), (-.60, 1.215, 1.885), .036, .025, .03, n=5, tag='dark'),
    plain(tube((-.66, 1.11, 1.79), (-.785, 1.145, 1.775), [(0, .034), (1, .038)], 8, 'burnt')),
    box(-.10, .10, -.05, .05, -.07, .055, 'plate').rot('x', 10).rot('z', -28).move((.695, 1.16, 1.815)), burst((.70, 1.19, 1.85), (.715, 1.265, 1.87), .036, .022, .035, n=5, tag='dark'), plain(tube((.76, 1.17, 1.79), (.875, 1.215, 1.775), [(0, .034), (1, .038)], 8, 'burnt')),
    sheet([(.63, 1.20, 1.86), (.68, 1.19, 1.86), (.67, 1.25, 1.91), (.62, 1.25, 1.90)], .01)), 'turret', 'damage')
