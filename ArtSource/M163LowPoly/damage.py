"""What takes the place of an intact part once the game has shot it up. Same axes and nodes as parts.py. The shapes are made up; no photographs of wrecks were used."""
import math
import numpy as np
from shapes import A3, M, box, burst, circle, curve, join, loft, pipe, plate, prism, rod, sheet, stack, sweep, tube
import parts as P
from parts import AXIS, BORE, BY, BZ, PARTS, RH, ROOF, RX, RY, RZ, TOP, X0, X1

BROKEN = []
SIDES = (('right', 'r', lambda m: m), ('left', 'l', M.mirror))
DAMAGE = {                                                                         # broken part: the intact parts it stands in for
    **{f'track_{s}_{e}_broken': (f'track_{e}_{k}', f'track_guide_{e}_{k}') for s, k, _ in SIDES for e in ('front', 'rear')},
    **{f'{n}_{i}_{k}_broken': (f'{n}_{i}_{k}',) for _, k, _ in SIDES for i in (2, 4, 5) for n in ('road_wheel', 'swing_arm')},
    **{u + '_broken': P.UNIT[u] for u in ('engine', 'driver_hatch', 'headlight_left', 'headlight_right', 'fuel_left', 'fuel_right')}, 'rear_hatch_broken': ('rear_hatch_lid', 'rear_hatch_hinge', 'rear_hatch_arms'), 'ramp_broken': ('ramp_plate', 'door_plate', 'door_box', 'door_latch', 'door_handle', 'door_hinges', 'tow_cable', 'tow_cable_eyes'),
    'float_left_broken': ('float_left', 'float_seams_left'), 'float_right_broken': ('float_right', 'float_seams_right'), 'float_front_broken': ('float_front', 'float_front_step'),
    'gun_broken': ('gun_cover', 'gun_cover_handles', 'gun_rotor', 'gun_equilibrators', 'sight_arms', 'sight_arm_joints'), 'barrels_broken': ('gun_barrels', 'gun_barrel_clamps'), 'sight_broken': ('sight_plate', 'sight_night', 'sight_lead', 'sight_day'),
    'radar_broken': ('radar_arm', 'radar_drive', 'radar_yoke', 'radar_dish', 'radar_feed'), 'feed_broken': ('feed_chute',),
}
COMPONENT = {                                                                      # unit: key of the component in the game; the tracks and suspensions, the engine, fuel, ramp, hatch and lamp keys are those of Defs/Vehicles/M113A3.xml in Helodrace-LobosArsenal, the others are proposals
    **{f'gear_{s}_{e}': (f'{s}Track{e.title()}', f'{s}Suspension') for s in ('left', 'right') for e in ('front', 'rear')}, 'engine': 'engine+transmission', 'driver_hatch': 'driverHatch', 'rear_hatch': 'cargoHatch', 'ramp': 'ramp', 'headlight_left': 'leftHeadlight', 'headlight_right': 'rightHeadlight', 'fuel_left': 'fuelLeft', 'fuel_right': 'fuelRight',
    'float_left': 'leftFloat', 'float_right': 'rightFloat', 'float_front': 'frontFloat', 'gun': 'm168', 'barrels': 'm168', 'sight': 'gunnerSight', 'radar': 'rangeRadar', 'feed': 'ammoFeed',
}


def add(name, mesh, tone='paint:0', node='hull', unit=None):
    """Bigger than 400 triangles: cut between its shells into name, name_2 ..."""
    assert name in DAMAGE, name
    for k, m in enumerate(pieces(mesh.outward())):
        n = f'{name}_{k + 1}' if k else name; DAMAGE.setdefault(n, ()); BROKEN.append(dict(name=n, mesh=m, tone=tone, node=node, unit=unit or name.removesuffix('_broken'), kit='damage'))


def pieces(m, most=400):
    up = list(range(len(m.V)))
    def find(i):
        while up[i] != i: i = up[i]
        return i
    for f, _ in m.F:
        for i in f[1:]: up[find(i)] = find(f[0])
    shells = {}
    for f in m.F: shells.setdefault(find(f[0][0]), []).append(f)
    out = [[]]; size = lambda fs: sum(len(f) - 2 for f, _ in fs)
    for fs in shells.values():
        if out[-1] and size(out[-1]) + size(fs) > most: out.append([])
        out[-1] += fs
    if len(out) == 1: return [m]
    res = []
    for fs in out: used = sorted({i for f, _ in fs for i in f}); at = {i: k for k, i in enumerate(used)}; res.append(M([m.V[i] for i in used], [(tuple(at[i] for i in f), t) for f, t in fs]))
    return res


# ---------------------------------------------------------------- running gear
SHOE = ('tread', 'track_side', 'track_in', 'track_in')
def belt(path, side=None):
    m = sweep(path, .40, .062, side); n = 4 * (len(path) - 1); m.F = [(f, SHOE[(q % 4 + 2) % 4] if q < n else 'track_in') for q, (f, _) in enumerate(m.F)]; return m
def thrown(d, straight, bend, deg):
    """Half a belt come apart. d = 1: off the sprocket at the front, -1: off the idler at the rear. The lower run lies flat and wanders outward past the hull, the upper run has dropped onto the road wheels."""
    low = [np.array((1.111, 0, .031))]; n = 22
    for k in range(1, n + 1):
        s = (straight + bend) * k / n; f = max(0, (s - straight) / bend); a = math.radians(deg) * f * f * (3 - 2 * f); h = (straight + bend) / n; low.append(low[-1] + (math.sin(a) * h, d * math.cos(a) * h, 0))
    hang = [(0, .77), (.6, .715), (1.2, .705), (1.75, .69), (2.15, .905), (2.42, .74), (2.47, .42), (2.44, .16)] if d > 0 else [(0, .77), (-.65, .715), (-1.35, .705), (-1.92, .735), (-2.17, .55), (-2.22, .28), (-2.21, .10)]
    return join(belt(low), belt(curve([(1.111, *q) for q in hang], 3), (d, 0, 0)))
for s, e, *how in (('right', 'front', 1, 1.70, 1.22, 36), ('left', 'front', 1, 1.80, 1.0, 26), ('right', 'rear', -1, 1.80, 1.30, 33), ('left', 'rear', -1, 1.95, 1.15, 44)):
    m = thrown(*how); add(f'track_{s}_{e}_broken', m if s == 'right' else m.mirror(), 'dark:2', unit=f'gear_{s}_{e}')


def wheel(at, camber=0, toe=0): return A3.wheel(0, 0, .307, -.12, .121, .205, .085, 14).rot('y', camber).rot('z', toe).move(at)
def stub(y, dy, dz): return join(tube((.87, y + .30, .52), (.99, y + .30, .52), [(0, .07), (1, .07)], 8, 'steel'), rod((.96, y + .30, .52), (.98, y + .30 + dy, .52 + dz), .05, 6, 'steel'))
for (s, k, f), t in zip(SIDES, (1, -1)):
    a, b, c = (A3.WHEEL_Y[i] for i in (1, 3, 4))
    for i, e, w, arm in ((2, 'front', wheel((1.72, a + .05 * t, .135), -86, 10 * t), stub(a, -.14, -.12)), (4, 'rear', wheel((1.16, b - .02, .36), 13, -12 * t), stub(b, -.18, -.10)), (5, 'rear', wheel((1.80, c - .10 * t, .135), -84, 25), stub(c, .13, -.08))):
        add(f'road_wheel_{i}_{k}_broken', f(w), unit=f'gear_{s}_{e}'); add(f'swing_arm_{i}_{k}_broken', f(arm), unit=f'gear_{s}_{e}')

# ---------------------------------------------------------------- engine: blown out from below through its grilles
G = ROOF + .004
hole = [(-.26, .86), (-.06, .80), (.14, .87), (.30, .79), (.52, .85), (.78, .80), (1.00, .88), (1.12, .84), (1.17, 1.04), (1.08, 1.20), (1.15, 1.38), (.95, 1.44), (.74, 1.37), (.55, 1.45), (.36, 1.36), (.14, 1.45), (-.05, 1.38), (-.24, 1.43), (-.21, 1.20), (-.28, 1.04)]
mid = np.array((.45, 1.12)); wide = [tuple(np.clip(mid + (np.array(q) - mid) * (1.13 + .07 * (i % 3 == 0) - .05 * (i % 2)), (-.40, .70), (1.27, 1.492))) for i, q in enumerate(hole)]
def bars(n, l, w, sag): return join(*(box(-l / 2, l / 2, i * .072 - w / 2, i * .072 - w / 2 + .034, -.008, .008, '=5') for i in range(n)), *(box(x, x + .04, -w / 2 - .02, (n - 1) * .072 - w / 2 + .05, -.012, .012, '=3') for x in (-l / 2, l / 2 - .04))).rot('y', sag)
add('engine_broken', join(prism(wide, 'z', ROOF - .02, G, 'soot'), prism(hole, 'z', ROOF - .02, G + .005, 'black'), box(.30, .72, .92, 1.30, ROOF, G + .03, 'steel'), *(tube((x, 1.0 + .2 * (i % 2), G + .02), (x, 1.0 + .2 * (i % 2), G + .05), [(0, .055), (1, .05)], 8, 'metal') for i, x in enumerate((.37, .47, .57, .67))), box(.82, .92, .95, 1.22, ROOF, G + .035, 'burnt'),
    bars(7, .56, .44, 1).rot('z', 19).move((.02, 1.10, G + .035)), bars(4, .40, .22, -2).rot('z', 71).move((1.03, 1.12, G + .045)), sheet([(.52, 1.45, G), (.76, 1.38, G), (.72, 1.47, G + .09), (.58, 1.49, G + .11)], face='=6'), sheet([(-.24, 1.43, G), (-.21, 1.20, G), (-.34, 1.24, G + .09), (-.36, 1.38, G + .10)], face='=6'), sheet([(.30, .79, G), (.52, .85, G), (.50, .74, G + .08), (.36, .70, G + .09)], face='=6'),
    burst((1.165, 1.35, 1.88), (1.18, 1.34, 1.95), .05, .03, .05, tag='steel')))

# ---------------------------------------------------------------- hatches
def bitten(cx, cy, r, z0, z1, a0, a1, dents, tag=''):
    """Round lid with a piece torn out between two angles."""
    ring = [(cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a))) for a in np.linspace(a1, a0 + 360, 15)]; m = math.radians((a0 + a1) / 2); h = math.radians((a1 - a0) / 2)
    return prism(ring + [(cx + r * d * math.cos(m - h * (1 - 2 * t)), cy + r * d * math.sin(m - h * (1 - 2 * t))) for t, d in dents], 'z', z0, z1, tag)
D = A3.DH
add('driver_hatch_broken', join(stack(*D, [(.272, ROOF), (.272, 1.962)], 16, 'black'), bitten(*D, .335, 1.966, 1.992, 40, 165, [(.12, .75), (.3, .45), (.5, .62), (.72, .30), (.9, .70)], '=7').rot('x', 4, (0, .75, 1.97)).rot('z', 8, (*D, 0)), prism([(-.86, 1.33), (-.72, 1.42), (-.55, 1.38), (-.58, 1.28), (-.72, 1.33), (-.80, 1.25)], 'z', 1.962, 1.968, 'soot'),
    sheet([(-.44, 1.22, 1.97), (-.36, 1.05, 1.97), (-.28, 1.16, 2.04), (-.34, 1.29, 2.06)], face='=7'), box(-.80, -.62, 1.10, 1.17, 1.985, 2.025, 'soot').rot('z', -45, (-.71, 1.13, 0)), box(-.74, -.66, 1.11, 1.16, 1.99, 2.05, 'glass').rot('z', -45, (-.71, 1.13, 0)), tube((-.925, .765, 1.985), (-.73, .71, 1.985), [(0, .045), (1, .038)], 8, '=5')))
x, y = RH
add('rear_hatch_broken', join(stack(x, y, [(.335, ROOF - .01), (.335, 1.893)], 18, 'black'), bitten(x, y, .355, 1.900, 1.926, -70, 60, [(.1, .8), (.28, .35), (.45, .55), (.63, .22), (.82, .60), (.92, .85)], '=7').rot('y', -7, (0, 0, 1.90)).rot('z', -11, (x, y, 0)), prism([(x + .20, y - .33), (x + .39, y - .20), (x + .47, y + .06), (x + .34, y + .27), (x + .28, y + .20), (x + .345, y + .02), (x + .29, y - .16), (x + .16, y - .26)], 'z', 1.88, 1.900, 'soot'),
    sheet([(x + .42, y + .05, 1.885), (x + .33, y + .26, 1.885), (x + .47, y + .31, 1.95), (x + .54, y + .15, 1.96)], face='=7'), tube((-.035, -1.78, 1.925), (-.035, -1.47, 1.925), [(0, .040), (.2, .040), (.21, .028), (1, .028)], 8, '=5'), tube((-.06, -1.36, 1.915), (-.03, -1.22, 1.925), [(0, .028), (.6, .040), (1, .040)], 8, '=5')))

# ---------------------------------------------------------------- ramp: the door is blown in and hangs from one hinge
def on_ramp(x, z, d=0): return A3.ramp((x, z), d)
frame = plate([(-.835, .56), (-.80, .53), (.80, .53), (.835, .56), (.835, 1.88), (.80, 1.915), (.40, 1.915), (.31, 1.80), (.20, 1.86), (.14, 1.915), (-.80, 1.915), (-.835, 1.88)], [[(-.70, .78), (-.60, .66), (-.38, .70), (-.18, .65), (.12, .94), (.06, 1.18), (.15, 1.42), (.07, 1.62), (.10, 1.80), (-.20, 1.85), (-.42, 1.80), (-.64, 1.85), (-.70, 1.62), (-.64, 1.30), (-.71, 1.04)]], lambda p: on_ramp(*p, 0), lambda p: on_ramp(*p, .09), jamb='jamb', back='cabin')
add('ramp_broken', join(frame, plate([(-.71, .64), (.16, .64), (.16, 1.87), (-.71, 1.87)], [], lambda p: on_ramp(*p, .05), lambda p: on_ramp(*p, .085), 'black'), *(sheet([on_ramp(*q, -.004) for q in l], .006, 'soot') for l in ([(.13, .98), (.27, 1.06), (.22, 1.22), (.33, 1.38), (.18, 1.47), (.075, 1.20)], [(-.70, 1.66), (-.80, 1.55), (-.77, 1.30), (-.655, 1.30)])),
    sheet([on_ramp(.02, 1.66, -.02), on_ramp(.02, .92, -.05), on_ramp(-.28, .70, -.30), on_ramp(-.46, .78, -.42), on_ramp(-.50, 1.44, -.34), on_ramp(-.30, 1.62, -.18)], .028, '=3', '=6'), box(-.05, .10, -2.45, -2.37, 1.55, 1.61, 'metal'), pipe([on_ramp(.46, 1.30, -.03), on_ramp(.40, .95, -.04), on_ramp(.55, .74, -.04), on_ramp(.70, .70, -.10), on_ramp(.84, .58, -.18)], .021, 6, 'metal')), node='ramp')

# ---------------------------------------------------------------- lamps and tanks
for s, k, f in SIDES:
    add(f'headlight_{s}_broken', f(join(box(.93, 1.25, 1.70, 1.80, 1.60, 1.655, '=5'), burst((1.16, 1.70, 1.70), (1.17, 1.81, 1.70), .058, .03, .035, tag='steel'), tube((.99, 1.72, 1.69), (.95, 1.83, 1.655), [(0, .035), (1, .055)], 8, 'burnt'), pipe([(.905, 1.78, 1.66), (.90, 1.80, 1.78), (.96, 1.87, 1.80), (1.05, 1.92, 1.72)], .015, 5, '=6'), sheet([(1.05, 1.92, 1.475), (1.12, 1.90, 1.495), (1.10, 1.96, 1.44)], .01, 'lens'), sheet([(1.20, 1.88, 1.51), (1.25, 1.90, 1.49), (1.20, 1.94, 1.455)], .01, 'lens'),
        prism([A3.slope(.10, .004), A3.slope(.42, .004), A3.slope(.42, -.02), A3.slope(.10, -.02)], 'x', .92, 1.24, 'soot'))), unit=f'headlight_{s}')
    back = lambda z: A3.rear(z) - .032
    add(f'fuel_{s}_broken', f(join(prism([(back(1.42), 1.42), (-2.62, 1.36), (-2.72, 1.16), (-2.69, .82), (-2.41, .60), (-2.29, .82), (back(.98), .98)], 'x', .86, 1.29), prism([(back(1.42) - .02, 1.40), (-2.60, 1.345), (-2.60, 1.352), (back(1.42) - .02, 1.428)], 'x', .885, 1.265, 'black'), prism([(back(1.87), 1.87), (back(1.42), 1.42), (back(1.42) - .012, 1.42), (back(1.87) - .012, 1.87)], 'x', .87, 1.28, 'soot'),
        prism([(back(1.80), 1.80), (-2.38, 1.70), (-2.47, 1.52), (-2.56, 1.56), (-2.64, 1.36), (back(1.4), 1.40)], 'x', .858, .880, '=4'), prism([(back(1.86), 1.86), (-2.44, 1.83), (-2.50, 1.62), (-2.58, 1.48), (-2.60, 1.36), (back(1.4), 1.40)], 'x', 1.270, 1.292, '=4'), sheet([(.90, -2.62, 1.36), (1.22, -2.62, 1.36), (1.26, -2.80, 1.42), (1.12, -2.94, 1.40), (.95, -2.84, 1.44)], .016, '=3', '=6'),
        sheet([(1.28, -2.28, 1.86), (1.28, -2.46, 1.80), (1.40, -2.50, 1.90), (1.42, -2.36, 1.94)], .014, face='=6'), box(1.02, 1.14, -2.50, -2.40, 1.40, 1.44, 'steel'))), unit=f'fuel_{s}')

# ---------------------------------------------------------------- floats: the skin torn, the foam behind it charred, a good part gone
def chunk(prof, x1=1.448): return loft([[(x, *q) for q in prof] for x in (1.285, x1)])
SCAR = {'right': ([(-2.112, 1.045), (-.90, 1.045), (-.98, 1.22), (-1.12, 1.30), (-1.08, 1.50), (-1.30, 1.58), (-1.26, 1.761), (-2.112, 1.761)], [(.30, 1.045), (2.20, 1.045), (1.55, 1.761), (.62, 1.761), (.55, 1.60), (.70, 1.48), (.48, 1.36), (.52, 1.20)]),
        'left': ([(-2.112, 1.045), (.05, 1.045), (-.06, 1.18), (-.22, 1.25), (-.14, 1.44), (-.34, 1.55), (-.30, 1.761), (-2.112, 1.761)], [(1.18, 1.045), (2.20, 1.045), (1.55, 1.761), (1.36, 1.761), (1.42, 1.62), (1.26, 1.50), (1.38, 1.34), (1.24, 1.20)])}
for s, k, f in SIDES:
    a, b = SCAR[s]; y0, y1 = a[1][0], b[0][0]; edge = lambda l, d: join(*(prism([(p[0], p[1]), (q[0], q[1]), (q[0] + d, q[1]), (p[0] + d, p[1])], 'x', 1.287, 1.435, 'soot') for p, q in zip(l, l[1:])))
    low = [(y0 - .02, 1.045), (y1 + .02, 1.045), (y1 + .02, 1.17), (y1 - .16, 1.10), (y1 - .34, 1.19), ((y0 + y1) / 2, 1.09), (y0 + .28, 1.16), (y0 + .10, 1.11), (y0 - .02, 1.21)]; burn = [(y0 - .10, 1.09), (y1 + .10, 1.09), (y1 + .26, 1.40), (y1 + .22, 1.755), (y0 - .32, 1.755), (y0 - .16, 1.40)]
    add(f'float_{s}_broken', f(join(chunk(a), chunk(b), chunk(low, 1.43), prism(burn, 'x', 1.27, 1.296, 'soot'), edge(a[1:-1], .035), edge([*b[3:], b[0]], -.035), sheet([(1.43, y0 - .12, 1.10), (1.43, y0 - .20, 1.44), (1.60, y0 + .14, 1.52), (1.66, y0 + .20, 1.24)], .014, '=2', '=5'), sheet([(1.30, y1 + .30, 1.765), (1.44, y1 + .34, 1.765), (1.46, y1 + .06, 1.87), (1.34, y1 + .02, 1.85)], .014, '=3', '=7'))), 'paint:1', unit=f'float_{s}')
F = P.FRONT; cut = lambda t: tuple(np.array(F[2]) + (np.array(F[3]) - F[2]) * t)     # t: way down the front face
add('float_front_broken', join(prism(F, 'x', -.905, -.30), prism(F, 'x', .42, .905), prism([(2.29, 1.19), cut(.66), F[3], F[4]], 'x', -.31, .43), prism([(1.90, 1.64), (1.905, 1.668), (2.415, 1.055), (2.40, 1.04)], 'x', -.31, .43, 'soot'), *(prism([F[0], F[1], F[2], cut(t), (2.12, 1.40)], 'x', a, b) for a, b, t in ((-.31, -.19, .30), (.27, .43, .22))),
    sheet([(-.30, *cut(.16)), (-.30, *cut(.62)), (-.06, *(np.array(cut(.50)) + (.07, .07))), (-.10, *(np.array(cut(.24)) + (.09, .09)))], .014, '=3', '=6'), sheet([(.42, *cut(.62)), (.42, *cut(.30)), (.20, *(np.array(cut(.40)) + (.10, .08)))], .014, '=3', '=6'), box(.02, .16, 2.10, 2.16, 1.42, 1.47, 'burnt')), 'paint:1', 'trim_vane')

# ---------------------------------------------------------------- gun: cover ripped open, barrels bent apart
arm = lambda s, end: [(BORE + s * .314, .565, 2.30), (BORE + s * .314, .415, 2.55), *end]
add('gun_broken', join(box(X0, X1, .055, .435, 2.29, 2.40, '=5'), box(X0 + .03, X1 - .03, .085, .405, 2.30, 2.404, 'black'), prism([(.055, 2.38), (.055, 2.46), (.10, 2.50), (.22, 2.53), (.29, 2.44), (.38, 2.50), (.435, 2.44), (.435, 2.38)], 'x', X0, X0 + .025, '=6'), prism([(.055, 2.38), (.055, 2.45), (.13, 2.41), (.20, 2.49), (.33, 2.42), (.435, 2.47), (.435, 2.38)], 'x', X1 - .025, X1, '=6'),
    tube((BORE, .10, 2.375), (BORE, .40, 2.375), [(0, .07), (.5, .07), (.55, .085), (1, .085)], 10, 'steel'), box(-.12, .0, .13, .30, 2.39, 2.43, 'metal'), sheet([(X0 + .01, .10, 2.47), (X0 + .01, .36, 2.47), (-.06, .30, 2.55), (-.04, .16, 2.575)], .012, 'soot', '=7'), sheet([(X1 - .01, .12, 2.46), (X1 - .01, .40, 2.46), (.44, .43, 2.56), (.46, .20, 2.57)], .012, 'soot', '=7'), tube((BORE, .42, BZ), (BORE, .53, BZ), [(0, .112), (.5, .112), (.55, .09), (1, .085)], 12, 'burnt'),
    pipe(arm(-1, [(BORE - .314, .10, 2.56), (BORE - .33, -.10, 2.53)]), .027, 6, '=6'), pipe(arm(1, [(BORE + .32, .16, 2.545), (BORE + .40, -.08, 2.50), (BORE + .40, -.20, 2.45)]), .027, 6, '=6'), tube((BORE - .364, .27, 2.098), (BORE - .364, .73, 2.198), [(0, .030), (.12, .030), (.13, .038), (.80, .038), (.81, .045), (1, .045)], 8, '=3'), tube((BORE + .364, .27, 2.098), (BORE + .40, .52, 2.12), [(0, .030), (.2, .038), (1, .038)], 8, '=3')), node='gun')
def bent(a, l, sway, drop):
    x, z = math.cos(a), math.sin(a); return pipe([(BORE + .058 * x, .52, BZ + .058 * z), (BORE + .056 * x, .89, BZ + .056 * z), (BORE + .05 * x + sway * .25, .89 + (l - .89) * .45, BZ + .05 * z - drop * .2), (BORE + .05 * x + sway, l, BZ + .05 * z - drop)], .020, 7, 'cabin')
ang = [math.radians(90 + 60 * k) for k in range(6)]
add('barrels_broken', join(rod((BORE, .52, BZ), (BORE, .90, BZ), .030, 6, 'black'), *(bent(a, l, w, d) for a, l, w, d in zip(ang, (1.80, 1.52, 1.86, 1.36, 1.74, 1.60), (.10, .02, -.05, .06, .26, .20), (-.05, .02, .04, .10, .06, .0))), P.clamp(.878, .912, .090), tube((BORE + .045, 1.30, BZ), (BORE + .055, 1.325, BZ), [(0, .085), (1, .085)], 12, 'metal')), 'dark:4', 'barrels')
add('sight_broken', join(box(-.10, .36, -.20, -.05, 2.545, 2.570, '=5'), burst((.255, -.10, 2.66), (.27, .10, 2.67), .080, .04, .08, tag='cabin'), tube((.255, -.26, 2.66), (.255, -.09, 2.66), [(0, .03), (.5, .046), (1, .036)], 8, 'burnt'), burst((BORE, .0, 2.62), (BORE - .02, -.14, 2.615), .068, .03, .05, tag='=6'), tube((BORE, .0, 2.62), (BORE, .006, 2.62), [(0, .05), (1, .05)], 10, 'black'), *(sheet([(x, y, 2.575), (x + .045, y + .01, 2.575), (x + .02, y + .045, 2.585)], .006, 'glass') for x, y in ((-.03, -.12), (.15, -.19), (.17, -.10))), tube((-.14, -.24, 2.585), (-.06, -.05, 2.60), [(0, .024), (1, .022)], 8, 'steel')), node='gun')

# ---------------------------------------------------------------- radar: the arm is bent, half the dish is gone
half = P.dish(n=18)
def torn_dish():
    """The lower half and a ragged bit of the upper one: petals cut from the same bowl."""
    q = [(-.329, .06), (-.300, .19), (-.244, .300)]; o = []
    for j, reach in zip(range(12), (.55, .8, 1, 1, 1, 1, 1, 1, .9, .7, .45, .62)):
        a, b = (math.radians(162 + 24 * (j + d) * .84) for d in (0, 1)); at = lambda t, g: (lambda y, r: np.array((RX + r * math.cos(g), y, RZ + r * math.sin(g))))(*(np.array(q[0]) + (np.array(q[1]) - q[0]) * min(1, 2 * t) + (np.array(q[2]) - q[1]) * max(0, 2 * t - 1)))
        L = [at(0, a), at(.5, a), at(reach, a * .97 + b * .03), at(reach * (.93 if reach < 1 else 1), b), at(.5, b), at(0, b)]
        for u in ((L[0], L[1], L[4], L[5]), (L[1], L[2], L[3], L[4]) if reach > .5 else None):
            if u is not None: m = loft([list(u), [p + (0, .014, 0) for p in u]]); m.F = [(f, '=8' if i == len(m.F) - 1 or i == len(m.F) - 2 and False else '=5') for i, (f, _) in enumerate(m.F)]; o.append(m)
    return join(*o)
tip = lambda m: m.rot('x', -24, (0, RY, RZ)).rot('z', -17, (.95, -.62, 0)).rot('y', 13, (.85, 0, 2.55))
add('radar_broken', join(prism([(.56, -.71), (.56, -.77), (.62, -.80), (.96, -.80), (.92, -.75), (.98, -.71), (.88, -.705), (.72, -.62)], 'z', 2.505, 2.60, '=7'), tube((.69, RY - .01, 2.55), (.90, RY - .01, 2.54), [(0, .054), (.8, .054), (.85, .066), (1, .060)], 10, '=4'), tube((.90, RY - .01, 2.54), (.905, RY - .01, 2.54), [(0, .045), (1, .045)], 10, 'black'),
    tip(join(torn_dish(), prism([(.93, -.80), (1.215, -.80), (1.215, -.42), (1.175, -.42), (1.170, -.73), (.98, -.72)], 'z', 2.515, 2.59, '=6'), box(1.02, 1.15, -.51, -.40, 2.50, 2.67, '=5'), tube((RX, -.41, RZ), (RX, -.32, RZ), [(0, .068), (1, .068)], 8, 'steel'), rod((RX, -.32, RZ), (RX + .02, -.17, RZ - .03), .013, 6, 'steel')))), node='turret')

# ---------------------------------------------------------------- feed chute torn off the gun, a few rounds loose
q = P.FEED[9:]; w = [P.turn((k + 9) / (len(P.FEED) - 1)) for k in range(len(q))]
def round20(x, y, z, a): return tube((0, -.07, 0), (0, .09, 0), [(0, .015), (.6, .015), (.65, .010), (1, .004)], 6, 'brass').rot('z', a).move((x, y, z))
add('feed_broken', join(sweep(q, .185, .062, w, ('steel', 'tire')), sweep(curve([(-.20, .20, 2.40), (-.29, .17, 2.41), (-.36, .13, 2.47)], 3), .185, .05, (0, 1, 0), ('steel', 'burnt')), sheet([(-.46, .06, 2.24), (-.46, -.11, 2.20), (-.55, -.06, 2.33), (-.53, .05, 2.34)], .010, 'burnt'), *(round20(*p) for p in ((-.36, .02, 2.32, 35), (-.40, .06, 2.30, 60), (-.33, -.04, 2.30, 10), (-.42, -.03, 2.28, 100), (-.50, .02, 2.00, 20)))), 'dark:4', 'turret')
assert {b['name'] for b in BROKEN} == set(DAMAGE), set(DAMAGE) ^ {b['name'] for b in BROKEN}
assert not [n for l in DAMAGE.values() for n in l if n not in BY], [n for l in DAMAGE.values() for n in l if n not in BY]


def shown(units):
    """The vehicle with some units broken ('all' for every one)."""
    b = [x for x in BROKEN if 'all' in units or x['unit'] in units]; gone = {n for x in b for n in DAMAGE[x['name']]}; return [p for p in PARTS if p['name'] not in gone] + b
