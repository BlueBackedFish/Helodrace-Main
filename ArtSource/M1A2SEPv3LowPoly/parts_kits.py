"""The detachable kits, on top of parts.py. TUSK I, what TUSK II adds to it, and Trophy; every reactive tile is a node of its own. Dimensions are read off the
reference like those of the vehicle. KIT_LAYERS: picture -> (kit, view, intact parts, broken parts)."""
from parts import *
import parts as _P
_both = _P.both; _broken = _P.broken; KIT_LAYERS = {}
SIDE = ('right', 'left')
def kit(layer, k, view, names, bad=()): KIT_LAYERS[layer] = (k, view, list(names), list(bad))
def flat(m, faces): m.S = {i: ('one',) if i in faces else (i,) for i in range(len(m.F))}; return m

# ---------------------------------------------------------------- TUSK I, hull: 15 flat boxes a side hung in front of the skirts, on two rails, closed by a wedge at either end
ROW, TILES = .3397, 15                                            # pitch along the hull; tile 1 is the foremost
def span(i): b = 3.149 - ROW * (i - 1); return b - .3317, b
def half(i): return 'front' if i <= 8 else 'rear'                 # the same cut as the skirts
for i in range(1, TILES + 1):
    a, b = span(i); m = prism([(1.790, .656), (1.935, .656), (1.988, .72), (1.988, 1.235), (1.935, 1.283), (1.790, 1.283)], 'y', a, b); pair(f'arat1_*_{i:02d}', m, kit='tusk1', step=1)
for h, a, b, wedge in (('front', .604, 3.15, [(1.790, 3.156), (1.988, 3.156), (1.988, 3.19), (1.812, 3.487), (1.790, 3.487)]), ('rear', -1.95, .600, [(1.790, -1.945), (1.988, -1.945), (1.988, -1.98), (1.812, -2.249), (1.790, -2.249)])):
    pair(f'arat_rail_*_{h}', join(*(box(1.777, 1.789, a, b, z, z + .05) for z in (.76, 1.12))), kit='tusk1', step=-2); pair(f'arat1_end_*_{h}', prism(wedge, 'z', .657, 1.25), kit='tusk1', step=0)
add('belly_armour', prism([(-.70, .425), (-.70, .33), (2.15, .33), (3.30, .50), (3.30, .59), (2.17, .425)], 'x', -1.0, 1.0), kit='tusk1')
for s in SIDE:
    for i in range(1, TILES + 1): kit(f'arat1_{s}_{i:02d}', 'tusk1', 'hull', [f'arat1_{s}_{i:02d}'])
    for h in HALVES: kit(f'arat_rail_{s}_{h}', 'tusk1', 'hull', [f'arat_rail_{s}_{h}', f'arat1_end_{s}_{h}'])

# ---------------------------------------------------------------- TUSK II, hull and turret: bowed tiles leaning out at the top, two rows over the boxes, seven on either flank of the turret
def bowed(w, h, bow=.052, t=.024, lean=.082, n=6):
    """Tile in the plane x = 0, centred, bowed towards +x, foot at z = 0."""
    y = [w * (k / n - .5) for k in range(n + 1)]; o = [bow * (1 - (2 * k / n - 1) ** 2) for k in range(n + 1)]; P_ = [(o[k] + t, y[k]) for k in range(n + 1)] + [(o[k], y[k]) for k in range(n, -1, -1)]
    m = loft([[(x, q, 0) for x, q in P_], [(x + lean, q, h) for x, q in P_]]); m.S = {i: ('out',) if i < n else ('in',) if n < i <= 2 * n else (i,) for i in range(len(m.F))}; return m
for i in range(1, TILES + 1):
    a, b = span(i); drop = .052 if i < 3 else 0                   # the two foremost hang lower, clear of the fender
    for r, z in (('upper', .880), ('lower', .611)): pair(f'arat2_*_{r}_{i:02d}', bowed(b - a, .418).move((1.994, (a + b) / 2, z - drop)), kit='tusk2', step=2)
for h, y, d in (('front', 3.156, 1), ('rear', -1.945, -1)): pair(f'arat2_end_*_{h}', prism([(1.989, y), (2.13, y), (2.13, y + .03 * d), (1.989, y + .20 * d)], 'z', .657, 1.23), kit='tusk2', step=0)
FLANK = [(1.349, 1.603, 1.590, 5), (1.009, 1.639, 1.580, 3), (.677, 1.665, 1.580, 0), (.341, 1.638, 1.580, -3), (.006, 1.615, 1.600, -4), (-.329, 1.592, 1.616, -4), (-.663, 1.570, 1.667, -4)]      # centre y, inner x, foot z, turn
for i, (y, x, z, a) in enumerate(FLANK, 1): pair(f'arat_t_*_{i}', bowed(.330, .415).rot('z', a).move((x + .004, y, z)), kit='tusk2', node='turret', step=2)
pair('arat_t_frame_*', join(*(box(1.565, 1.590, -.81, .47, z, z + .04) for z in (1.72, 1.86)), *(box(1.545, 1.590, y, y + .04, 1.70, 2.00) for y in (-.80, -.35, .12)), *(box(1.52, 1.62, y, y + .035, 1.72, 1.80) for y in (.60, .98, 1.40)), box(1.60, 1.62, .55, 1.48, 1.73, 1.79), prism([(1.50, -.81), (1.58, -.81), (1.635, .17), (1.67, .52), (1.67, .84), (1.60, 1.50), (1.50, 1.50)], 'z', 1.695, 1.715)), kit='tusk2', node='turret', step=-1)
add('jammer', join(cyl((.55, -2.40, 2.732), (.55, -2.40, 2.85), .045, 8), cyl((.55, -2.40, 2.85), (.55, -2.40, 3.84), .059, 12)), 'turret', 'tusk2', step=2)
for s in SIDE:
    for i in range(1, TILES + 1):
        for r in ('upper', 'lower'): kit(f'arat2_{s}_{r}_{i:02d}', 'tusk2', 'hull', [f'arat2_{s}_{r}_{i:02d}'])
    for h in HALVES: kit(f'arat2_end_{s}_{h}', 'tusk2', 'hull', [f'arat2_end_{s}_{h}'])
    kit(f'arat_t_frame_{s}', 'tusk2', 'top', [f'arat_t_frame_{s}'])
    for i in range(1, 8): kit(f'arat_t_{s}_{i}', 'tusk2', 'top', [f'arat_t_{s}_{i}'])
kit('jammer', 'tusk2', 'top', ['jammer'])

# ---------------------------------------------------------------- TUSK I, turret: shields round the two hatches, second machine gun over the main gun
def fence(P_, z0, z1, t=.05, glass=None):
    """Upright plates along a line; glass: (z0, z1, margin) of a window in each."""
    m = M()
    for a, b in zip(P_, P_[1:]):
        a, b = np.array(a, float), np.array(b, float); d = (b - a) / np.linalg.norm(b - a); q = np.array((-d[1], d[0])) * t / 2; e = d * .003; m.add(prism([tuple(a + e - q), tuple(b - e - q), tuple(b - e + q), tuple(a + e + q)], 'z', z0, z1))
        if glass: g0, g1, k = glass; q *= 1.12; m.add(prism([tuple(a + d * k - q), tuple(b - d * k - q), tuple(b - d * k + q), tuple(a + d * k + q)], 'z', g0, g1, 'glass'))
    return m
legs = lambda P_, z0, z1: [box(x - .02, x + .02, y - .02, y + .02, z0, z1) for x, y in P_]
add('commander_shield', join(fence([(.775, -.585), (.935, -.33), (.935, -.03), (.775, .225)], 2.50, 2.985, glass=(2.69, 2.945, .05)), fence([(.075, -.35), (.075, -.01)], 2.52, 3.02, glass=(2.69, 2.98, .05)), fence([(.095, .04), (.27, .19)], 2.52, 3.02, glass=(2.70, 2.97, .04)), fence([(.115, -.40), (.28, -.55)], 2.52, 3.02),
    *legs([(.785, -.565), (.915, -.32), (.915, -.04), (.785, .205)], 2.39, 2.52), *legs([(.075, -.30), (.075, -.06), (.12, .06), (.25, .165), (.135, -.42), (.265, -.53)], 2.39, 2.53)), 'turret', 'tusk1', step=2)
add('loader_shield', join(fence([(.225, .372), (-.41, .605), (-1.165, .20), (-1.165, -.50), (-.88, -.92)], 2.222, 2.47), fence([(-.31, .325), (-.14, .20)], 2.29, 2.74, glass=(2.49, 2.70, .04)), fence([(-.885, -.36), (-.905, -.16)], 2.27, 2.82)), 'turret', 'tusk1', step=2)
def beside(x): return join(fence([(x - .10, .30), (x + .10, .30)], 2.44, 2.83, glass=(2.60, 2.80, .035)), box(x - .02, x + .02, .275, .325, 2.33, 2.45)).rot('x', 9, (0, .30, 2.44))
add('loader_mg_shield', join(beside(GX - .175), beside(GX + .175), box(GX - .19, GX + .19, .28, .31, 2.34, 2.37, 'metal')), 'loader_mg', 'tusk1', step=2)
add('gun_m2_gun', _P.m2(0, 2.37, 2.30), 'gun', 'tusk1')
add('gun_m2_mount', join(box(-.21, .17, 2.44, 2.86, 2.00, 2.10, ch=.02), box(-.08, .08, 2.50, 2.80, 2.09, 2.222), box(-.40, -.09, 2.55, 2.80, 2.10, 2.30, ch=.012)), 'gun', 'tusk1', step=2)
add('gun_m2_junction', box(.14, .32, .99, 1.28, 2.17, 2.31, ch=.015), 'turret', 'tusk1', step=2)
_broken('gun_m2', join(box(-.21, .17, 2.44, 2.86, 2.00, 2.10, 'burnt', ch=.02), prism([(-.38, 2.56), (-.10, 2.55), (-.12, 2.66), (-.20, 2.70), (-.16, 2.79), (-.30, 2.76), (-.37, 2.80)], 'z', 2.10, 2.20), prism([(-.35, 2.59), (-.14, 2.58), (-.18, 2.68), (-.24, 2.72), (-.34, 2.74)], 'z', 2.20, 2.206, 'soot'),
    join(box(-.055, .055, -.33, .33, -.085, .085, 'gun'), burst((0, .32, 0), (.01, .62, 0), .036, .03, .06, 5, 'gun')).rot('z', -27).rot('y', 12).move((.06, 2.74, 2.235)), box(.14, .32, .99, 1.28, 2.17, 2.31, ch=.015)), 'gun', step=2)
kit('commander_shield', 'tusk1', 'top', ['commander_shield']); kit('loader_shield', 'tusk1', 'top', ['loader_shield']); kit('loader_mg_shield', 'tusk1', 'top', ['loader_mg_shield']); kit('gun_m2', 'tusk1', 'top', ['gun_m2_gun', 'gun_m2_mount', 'gun_m2_junction'], ['gun_m2_broken'])

# ---------------------------------------------------------------- Trophy: pod on either flank with a radar face at both ends, launcher on its deck, blast plate towards the crew
POD = [(.56, 1.516, 1.545, 1.94, 2.15), (.20, 1.516, 1.918, 1.90, 2.225), (-.14, 1.516, 1.918, 1.80, 2.232), (-.90, 1.516, 1.895, 1.90, 2.232), (-1.27, 1.516, 1.82, 1.925, 2.228), (-1.69, 1.516, 1.56, 1.94, 2.215)]      # y, inner and outer x, foot and top z
def pod():
    m = loft([[(a, y, z0), (b, y, z0 + .02), (b, y, z1 - .012), (a, y, z1)] for y, a, b, z0, z1 in POD]); m.S = {i: (i % 4,) if i % 4 != 1 else (i,) for i in range(len(m.F))}; return m
def radar(p, q, z0, z1, tag=''):
    """Eight-cornered plate standing on the slanted face between p and q (x, y)."""
    p, q = np.array(p), np.array(q); d = (q - p) / np.linalg.norm(q - p); n = np.array((d[1], -d[0])); n = n if n[0] > 0 else -n; L = np.linalg.norm(q - p); c = [(.05, 0), (L - .05, 0), (L, .05), (L, 1), (L - .05, 2), (.05, 2), (0, 1), (0, .05)]
    ring_ = lambda o: [(*(p + d * u + n * o), z0 + (.05 if v == .05 else 0 if v == 0 else (z1 - z0 - .05) if v == 1 else z1 - z0)) for u, v in c]; return loft([ring_(-.02), ring_(.022)], tag)
FACE = (((1.63, .515), (1.90, .235)), ((1.835, -1.255), (1.60, -1.62)))
LAUNCH = (1.768, .034)
def deck_box(): return box(1.625, 1.916, -.125, .19, 2.15, 2.25, ch=.012)
pair('trophy_pod_*', pod(), kit='trophy', node='turret', step=1)
pair('trophy_radar_*', join(*(radar(p, q, 1.955, 2.135) for p, q in FACE)), kit='trophy', node='turret', step=-1)
pair('trophy_launcher_*', join(deck_box(), cyl((*LAUNCH, 2.24), (*LAUNCH, 2.258), .088, 14, 'dark'), box(LAUNCH[0] - .03, LAUNCH[0] + .055, LAUNCH[1] - .045, LAUNCH[1] + .045, 2.25, 2.375, 'metal'), box(LAUNCH[0] + .055, LAUNCH[0] + .10, LAUNCH[1] - .03, LAUNCH[1] + .03, 2.29, 2.37, 'black')), kit='trophy', node='turret', step=2)
pair('trophy_plate_*', join(box(1.568, 1.600, -.155, .195, 2.235, 2.545), box(1.555, 1.625, -.09, -.06, 2.205, 2.26), box(1.555, 1.625, .10, .13, 2.205, 2.26)), kit='trophy', node='turret', step=1)
def shot_pod(t):
    hole_ = [(1.63, .12), (1.72, .16), (1.82, .13), (1.88, .05), (1.87, -.12), (1.885, -.27), (1.84, -.41), (1.76, -.47), (1.68, -.43), (1.65, -.30), (1.60, -.18), (1.625, -.02)]; z = 2.232
    P_ = [(x, y * t if t > 0 else y - .03) for x, y in hole_]; c = np.mean(P_, 0); out_ = [tuple(np.clip(c + (np.array(p) - c) * (1.20 + .06 * (i % 2)), (1.52, -9), (1.915, 9))) for i, p in enumerate(P_)]
    return join(pod(), prism(out_, 'z', 2.18, z + .003, 'soot'), prism(P_, 'z', 2.18, z + .007, 'black'), box(-.05, .05, -.07, .07, -.03, .03, 'metal').rot('z', 35 * t).rot('x', 14).move((1.75, -.12, 2.255)), box(-.016, .016, -.17, .17, -.14, .14).rot('y', 62).rot('z', 9 * t).move((1.62, -.02, 2.285)),
                radar(*FACE[1], 1.955, 2.135, '-1'), radar(FACE[0][0], (1.76, .38), 1.955, 2.10, 'burnt'), sheet([(1.80, .30, 2.17), (1.90, .22, 2.17), (1.93, .34, 2.13)], .012, '-1'))
_both('trophy_*', shot_pod, 'turret', step=1)
for s in SIDE: kit(f'trophy_{s}', 'trophy', 'top', [f'trophy_{k}_{s}' for k in ('pod', 'radar', 'launcher', 'plate')], [f'trophy_{s}_broken'])

KITS = ('tusk1', 'tusk2', 'trophy')                               # tusk2 is worn over tusk1; with Trophy the turret tiles and their frames stay off
SETS = {'tusk1': ('tusk1',), 'tusk2': ('tusk1', 'tusk2'), 'trophy': ('trophy',), 'tusk1_trophy': ('tusk1', 'trophy'), 'tusk2_trophy': ('tusk1', 'tusk2', 'trophy')}
def worn(name): return [k for k, v in KIT_LAYERS.items() if v[0] in SETS[name] and not ('trophy' in name and k.startswith('arat_t_'))]
REMOVES = {f'skirt_{s}_{h}': [f'arat_rail_{s}_{h}', f'arat2_end_{s}_{h}'] + [f'{k}_{i:02d}' for i in range(1, TILES + 1) if half(i) == h for k in (f'arat1_{s}', f'arat2_{s}_upper', f'arat2_{s}_lower')] for s in SIDE for h in HALVES}      # a skirt that is shot away takes along what hangs on it
TURRET_ORDER = ['gun', 'turret', *(f'arat_t_frame_{s}' for s in SIDE), *(f'arat_t_{s}_{i}' for i in range(1, 8) for s in SIDE), 'trophy_left', 'trophy_right', *_P.TURRET_ORDER[2:4], 'loader_hatch', 'commander_hatch', 'gunner_sight', 'citv', 'gun_m2', 'loader_shield', 'commander_shield', 'loader_mg', 'loader_mg_shield', 'jammer', 'crows']
_all = [n for v in KIT_LAYERS.values() for n in v[2]]; assert sorted(_all + ['belly_armour']) == sorted(q['name'] for q in PARTS if q['kit'] in KITS), set(_all) ^ {q['name'] for q in PARTS if q['kit'] in KITS}
