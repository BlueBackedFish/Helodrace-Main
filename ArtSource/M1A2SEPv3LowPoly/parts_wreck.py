"""The two wrecks. burnt: burnt out where it stood, hatches open, ammunition vented through the panels. blown: what was stowed in the hull went up, the roof is torn open
round the ring and the turret lies across the rear deck. Shapes are invented like the broken parts. Kits go the same way as what they hang on."""
from parts_kits import *
from parts_kits import _P
STATES = ('burnt', 'blown'); THROWN = _P.broken
HULLS = {'none': (), 'tusk1': ('tusk1',), 'tusk2': ('tusk1', 'tusk2')}; TURRETS = {'none': (), 'tusk1': ('tusk1',), 'tusk2': ('tusk1', 'tusk2'), 'trophy': ('trophy',), 'tusk1_trophy': ('tusk1', 'trophy')}
USE = {                                                           # layers that are taken in their broken state
    'burnt': ['engine_deck', 'headlight_left', 'headlight_right', 'gunner_sight', 'citv', 'loader_mg', 'crows', 'blowout_panels', 'gun_m2', 'trophy_left', 'trophy_right'],
    'blown': ['engine_deck', 'driver_hatch', 'headlight_right', 'track_left_front', 'suspension_right_rear', 'skirt_left_front', 'skirt_right_rear', 'gun', 'gunner_sight', 'citv', 'loader_mg', 'crows', 'smoke_launchers', 'blowout_panels', 'gun_m2', 'trophy_left', 'trophy_right'],
}
GONE = {'burnt': ['antenna_whip_left', 'antenna_whip_right', 'jammer'], 'blown': ['antenna_whip_left', 'antenna_whip_right', 'jammer', 'turret_ring', 'hull', 'commander_hatch_lid', 'commander_hatch_grip', 'mast_middle', 'loader_mg_shield', 'sponson_lid_right']}
OPEN = {'burnt': ('commander_hatch', 'loader_hatch'), 'blown': ('loader_hatch',)}
BLANK = {'burnt': ['driver_hatch_lid', 'driver_scopes'], 'blown': []}      # lid gone, the opening shows
def lost(state, layer):
    """Reactive tiles that went off."""
    if not layer.startswith('arat') or not layer[-1].isdigit(): return False
    i = int(layer.split('_')[-1]); k = {'arat1': 3, 'arat2': 0, 'arat': 5}[layer.split('_')[0]] + 4 * ('left' in layer) + ('lower' in layer); r = (i * 7 + k) % 11
    return r < (2 if state == 'burnt' else 4) and not (layer.startswith('arat1') and r > 1)
SCORCHED = ('fender_', 'tow_eye', 'splash_guard', 'glacis_', 'skirt_', 'arat', 'headlight', 'rear_', 'tail_')      # the rest is burnt through; so is the hull but for its nose
NOSE = 2.0
TURRET = {'burnt': dict(tilt=(0, 0), yaw=0, at=(0, .5), gun=-4), 'blown': dict(tilt=(5, 4), yaw=-108, at=(.30, -2.10), gun=0)}      # degrees about x and y, then about z; the blown one is lowered until it lies on the hull
EXTRA = {s: [] for s in STATES}
def put(state, name, mesh, node='root', step=0, tone=None, kit=None): EXTRA[state].append(dict(name=f'{state}_{name}', mesh=mesh, node=node, kit=kit, step=step, tone=tone))
def stain(c, R, z, seed, squash=1, n=14, t=.006):
    r = [R * (.78 + .38 * ((k * 5 + seed) % 7) / 6) for k in range(n)]; return prism([(c[0] + r[k] * squash * math.cos(2 * math.pi * k / n), c[1] + r[k] * math.sin(2 * math.pi * k / n)) for k in range(n)], 'z', z - .02, z + t, 'soot')

# ---- burnt out
put('burnt', 'roof_stain', stain((-.10, .62), .42, 2.225, 2, 1.5), 'turret'); put('burnt', 'deck_stain', join(stain((-1.36, -2.55), .30, 1.665, 1), stain((1.36, -2.35), .26, 1.665, 4, 1.05)))

# ---- blown open: the tub again, hollow, with a hole torn round the turret ring
g0, Z0, YB, YF = glacis(4.03), 1.45, -.62, 1.35
rear = prism([(-3.33, .80), (-3.07, .59), (-2.59, .43), (YB, .43), (YB, Z0), (DECK[1], Z0), (DECK[1], 1.34), (-3.33, 1.34)], 'x', -W, W); front = prism([(YF, .43), (2.17, .43), (3.66, .65), (4.03, g0), (YF, Z0)], 'x', -W, W)
RIM = [(W * .0 + .02, 1.27), (-.24, 1.16), (-.42, 1.22), (-.62, .98), (-.86, .94), (-.84, .66), (-.96, .40), (-.84, .18), (-.88, -.08), (-.64, -.20), (-.56, -.44), (-.30, -.40), (-.04, -.54), (.22, -.42), (.46, -.46), (.62, -.24), (.88, -.12), (.84, .16), (.96, .42), (.86, .66), (.80, .92), (.56, .98), (.40, 1.20), (.20, 1.14)]
cut = RIM.index((-.04, -.54)); leftside, rightside = RIM[:cut + 1], RIM[cut:] + [RIM[0]]
plate_ = join(prism([(.02, YF), (-W, YF), (-W, YB), (-.04, YB), *leftside[::-1]], 'z', Z0 - .03, Z0), prism([(-.04, YB), (W, YB), (W, YF), (.02, YF), *rightside[::-1]], 'z', Z0 - .03, Z0))
walls = join(*(box(a, b, YB, YF, .43, Z0 - .03) for a, b in ((-W, -W + .04), (W - .04, W))), box(-W + .04, W - .04, YB, YF, .43, .47, 'black'), *(box(a, b, YB, YF, .47, Z0 - .03, 'soot') for a, b in ((-W + .04, -W + .06), (W - .06, W - .04))))
put('blown', 'hull', join(rear, front, plate_, walls, sponson(), sponson().mirror()))
mid = np.mean(RIM, 0); wide = [tuple(np.clip(mid + (np.array(p) - mid) * (1.10 + .05 * (i % 2)), (-W + .01, YB + .01), (W - .01, YF - .01))) for i, p in enumerate(RIM)]
put('blown', 'ring_stain', collar(RIM[::-1], wide[::-1], Z0 - .02, Z0 + .005, 'soot'))
petals = M()
for k, (o, up) in {1: (.14, .18), 3: (.20, .14), 5: (.10, .26), 7: (.12, .20), 9: (.18, .12), 11: (.10, .10), 13: (.10, .10), 15: (.16, .14), 17: (.12, .24), 19: (.18, .16), 21: (.12, .26), 22: (.10, .14)}.items():
    a, b = np.array(RIM[k]), np.array(RIM[(k + 1) % len(RIM)]); m_ = (a + b) / 2; d = (m_ - mid) / np.linalg.norm(m_ - mid) * o; petals.add(sheet([(*a, Z0), (*b, Z0), (*(b * .8 + m_ * .2 + d), Z0 + up), (*(a * .4 + m_ * .6 + d * 1.35), Z0 + up * 1.2)], .016))
put('blown', 'petals', petals)
put('blown', 'inside', join(ring((.03, .42, .98), 'z', .70, .655, .05, 18, 'rust').rot('x', 9, (0, .42, .98)).rot('y', -7, (0, .42, .98)), *(rod((.03 + .67 * math.cos(a), .42 + .67 * math.sin(a), .97), (.03 + .5 * math.cos(a + .25), .42 + .5 * math.sin(a + .25), .50), .03, 5, 'rust') for a in (.5, 1.8, 3.0, 4.3, 5.4)),
    box(-.15, .15, -.14, .14, 0, .12, 'metal').rot('y', 22).rot('z', 30).move((-.32, .55, .62)), box(-.14, .14, -.04, .04, 0, .34, 'metal').rot('x', -26).rot('z', 30).move((-.42, .40, .68)), *(plain(rod((x, y, .54), (x + .42 * math.cos(q), y + .42 * math.sin(q), .58), .055, 8, 'metal')) for x, y, q in ((.12, .72, .5), (.10, .20, 1.0), (.30, .08, .15))), sheet([(.30, -.12, .60), (.72, .04, .80), (.62, .42, .95), (.28, .24, .68)], .02, 'rust')))
ground = lambda m, at, turn, z=.004: m.rot('z', turn).move((*at, z))
bent = lambda w, l, t=.04, b=.06: loft([[(-w, y, z), (w, y, z + c), (w, y, z + c + t), (-w, y, z + t)] for y, z, c in ((-l, 0, .01), (0, b, 0), (l, .01, .03))])
put('blown', 'plates', join(ground(bent(.24, .42), (-2.55, 1.30), 22), ground(bent(.24, .38), (2.60, 1.75), -31), ground(bent(.36, .50, .03, .05), (-2.45, -1.15), -16)), step=1)      # two skirt plates and a blow-out panel
lid_ = tube((0, 0, 0), (0, 0, .045), [(0, .325), (.6, .325), (1, .28)], 8); lid_.S = {}; put('blown', 'lid', lid_.rot('y', 7).move((2.45, .15, .045)), step=1)
put('blown', 'scrap', join(*(sheet([(x + r * math.cos(a), y + r * math.sin(a), .055 + .25 * r * math.cos(a)) for a, r in ((q, .17), (q + 1.7, .13), (q + 3.0, .19), (q + 4.6, .11))], .016) for x, y, q in ((-2.40, .25, .4), (2.35, 2.95, 1.3), (-2.30, 2.75, 2.2), (.90, 4.25, 3.0), (-2.65, -2.35, 1.0)))))
for k, (x, y, a) in enumerate(((-3.0, .72, 40), (3.05, .95, -20), (3.0, -.85, 65))): put('blown', f'tile_{k + 1}', ground(box(-.165, .165, -.30, .30, 0, .13, ch=.03), (x, y), a), step=1, kit='tusk1')
def rows(state):
    """(part, group) of the wreck: hull or turret, none or the kit it belongs to."""
    away = set(GONE[state]) | set(BLANK[state]); byname = {q['name']: q for q in PARTS}; take = {}
    for k in USE[state]:
        a, b = (KIT_LAYERS[k][2], KIT_LAYERS[k][3]) if k in KIT_LAYERS else (COMPONENT_NODES[k], _P.BROKEN[k]); away |= set(a); kit_ = KIT_LAYERS[k][0] if k in KIT_LAYERS else None; take.update({n: kit_ for n in b})
        for r in REMOVES.get(k, ()): away |= set(KIT_LAYERS[r][2])
    for k, v in KIT_LAYERS.items():
        if lost(state, k): away |= set(v[2])
    turns = {k for k, (_, by) in PIVOT.items() if by == 'turret'} | {'turret'}; out = []
    for q in [*(q for q in PARTS if q['kit'] != 'damage' and q['name'] not in away), *({**byname[n], 'kit': k} for n, k in take.items()), *EXTRA[state]]: out.append((q, 'turret' if q['node'] in turns else 'hull', q['kit'] or 'none'))
    return out
