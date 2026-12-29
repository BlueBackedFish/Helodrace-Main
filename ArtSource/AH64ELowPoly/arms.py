"""Weapons of the AH-64E. The builders are the ones of ../MH60MLowPoly/arms.py, unchanged in shape: M261, M299, DAGR and ATAS.
Each returns [(name, mesh, tone)] around its own rack at RACK (y, z), x = 0 on the station; HANG says where that rack sits on this aircraft.
Left out: M260 and M310 (the Apache uses their larger versions), the fixed M230 (this one has its own gun in the nose turret)."""
import math
import parts as P
from geom import M, box, facing, loft, prism, recess, rod, tube

RACK = (.80, 1.54)                     # y, z of the ejector rack the builders are drawn around: node pivot and pitch centre
HANG = (.28, 1.38)                     # y, z of the ejector racks under the Apache's pylons
MOVE = (HANG[0] - RACK[0], HANG[1] - RACK[1])
TIP = (2.70, .28, 1.925)               # rack of the air-to-air launcher at the wing tip
for s, k in ((1, 'r'), (-1, 'l')):
    for st, x in P.STATION.items(): P.PIVOT[f'hp_{st}_{k}'] = (s * x, *HANG)
    P.PIVOT['hp_tip_' + k] = (s * TIP[0], *TIP[1:])
# 2 degrees nose up, as on the reference
def pitch(items): return [(n, m.rot('x', 2, (0, *RACK)), t) for n, m, t in items]


def lugs(z, ys=(.64, .99)):
    m = M()
    for y in ys: m.add(box(-.022, .022, y - .02, y + .02, z, 1.56))
    return m


def pod(name, r, n, y0, y1, zc, tubes):
    body = tube((0, y0, zc), (0, y1, zc), [(0, r), (1, r)], n)
    for d in (1, -1): recess(body, facing(body, (0, d, 0)), .014, .03, rim='rim', wall='hole', floor='face')
    holes = M()
    for q in range(-tubes, tubes + 1):
        for w in range(-tubes, tubes + 1):
            if abs(q + w) > tubes: continue
            x, z = .074 * (q + w / 2), zc + .074 * w * math.sqrt(3) / 2
            for a, b in ((y1 - .035, y1 - .018), (y0 + .035, y0 + .018)):
                holes.add(rod((x, a, z), (x, b, z), .030, 6, 'hole'))
                holes.F[-1] = (holes.F[-1][0], 'black')
    return pitch([(name, body, 'paint:5'), (name + '_tubes', holes, 'dark:1'), (name + '_lugs', lugs(zc + r - .02), 'dark:6')])


def m261(): return pod('m261', .201, 12, -.02, 1.66, 1.315, 2)

# rail centre lines (x, z of the missile axis) used by the DAGR canisters and as empty Hellfire mounts
RAILS = [(.186, 1.205), (-.186, 1.205), (.156, .850), (-.156, .850)]


def launcher(name, four):
    """M299 with four rails, or the two-rail M310."""
    yoke, web = M(), M(); plate = [(-.05, 1.52), (-.245, 1.395), (-.245, 1.325), (.245, 1.325), (.245, 1.395), (.05, 1.52)]
    for y0, y1 in ((.32, .42), (1.01, 1.11)):
        yoke.add(prism(plate, 'y', y0, y1))
        if four:
            web.add(prism([(-.055, 1.33), (-.04, 1.10), (-.055, 1.02), (.055, 1.02), (.04, 1.10), (.055, 1.33)], 'y', y0, y1))
            web.add(prism([(-.06, 1.035), (-.205, 1.02), (-.205, .965), (.205, .965), (.205, 1.02), (.06, 1.035)], 'y', y0, y1))
    body = loft([[(-.065, y, a), (.065, y, a), (.065, y, b), (-.065, y, b)] for y, a, b in ((.34, 1.385, 1.50), (1.16, 1.385, 1.50))])
    body.add(loft([[(-w, y, a), (w, y, a), (w, y, b), (-w, y, b)] for y, a, b, w in ((1.16, 1.39, 1.495, .06), (1.22, 1.39, 1.495, .06), (1.36, 1.42, 1.465, .035))]))
    rails = M()
    for x, z in RAILS if four else RAILS[:2]:
        z += .113; rails.add(prism([(.07, z - .03), (.07, z + .03), (1.60, z + .03), (1.60, z + .012), (1.55, z - .03)], 'x', x - .045, x + .045)).add(box(x - .055, x + .055, .72, 1.12, z - .01, z + .035))
    wires = M()
    for s in (1, -1):
        wires.add(rod((s * .055, 1.21, 1.445), (s * .165, 1.20, 1.445), .015, 4)).add(rod((s * .165, 1.20, 1.45), (s * .186, 1.15, 1.35), .015, 4))
        if four: wires.add(rod((s * .055, 1.18, 1.40), (s * .056, 1.15, 1.03), .015, 4)).add(rod((s * .056, 1.15, 1.03), (s * .150, 1.15, .99), .015, 4))
    return [(name + '_yoke', yoke, 'paint:4'), (name + '_electronics', body, 'paint:5'), (name + '_rails', rails, 'dark:7'), (name + '_wires', wires, 'dark:3'), (name + '_lugs', lugs(1.49, (.55, .94)), 'dark:6')] + (
        [(name + '_web', web, 'paint:4')] if four else [])


def dagr(x, z, k):
    """Four-round canister on one rail."""
    sq = lambda w, h, c: [(-w + c, -h), (w - c, -h), (w, -h + c), (w, h - c), (w - c, h), (-w + c, h), (-w, h - c), (-w, -h + c)]
    can = box(x - .098, x + .098, -.14, 1.10, z - .098, z + .098)
    recess(can, facing(can, (0, -1, 0)), .016, .02, wall='hole', floor='black')
    head = loft([[(x + a, y, z + b) for a, b in sq(w, h, .03)] for y, w, h in ((1.06, .118, .096), (1.10, .134, .106), (1.58, .134, .106))])
    shoe = box(x - .03, x + .03, .28, .42, z + .09, z + .105).add(box(x - .03, x + .03, 1.0, 1.14, z + .09, z + .105))
    rk = M()
    for a in (-.045, .045):
        for b in (-.045, .045):
            rk.add(tube((x + a, 1.575, z + b), (x + a, 1.94, z + b), [(0, .036), (.88, .036), (.96, .026), (1, .010)], 8))
    return [(f'dagr{k}_canister', can.add(shoe), 'paint:3'), (f'dagr{k}_head', head, 'paint:5'), (f'dagr{k}_rockets', rk, 'paint:4')]


def m299(): return pitch(launcher('m299', True))
def dagr4(): return pitch(sum((dagr(x, z, i + 1) for i, (x, z) in enumerate(RAILS)), []))


def atas():
    fair = loft([[(-w, y, a), (w, y, a), (w + .02, y, b - .02), (w, y, b), (-w, y, b), (-w - .02, y, b - .02)] for y, a, b, w in ((.22, 1.43, 1.525, .05), (.30, 1.41, 1.53, .07), (1.46, 1.41, 1.53, .07), (1.55, 1.47, 1.515, .05))])
    tubes, clamps = M(), M()
    for s in (1, -1):
        x = s * .098; t = tube((x, .01, 1.425), (x, 1.52, 1.425), [(0, .06), (.02, .06), (.03, .047), (.93, .047), (.985, .056), (1, .056)], 8)
        for d in (1, -1): recess(t, facing(t, (0, d, 0)), .010, .02, wall='hole', floor='seal')
        tubes.add(t)
        for y in (.27, .88, 1.27): clamps.add(tube((x, y - .02, 1.425), (x, y + .02, 1.425), [(0, .056), (1, .056)], 8))
    misc = tube((0, .24, 1.47), (0, .06, 1.455), [(0, .038), (.5, .034), (.55, .018), (1, .018)], 6).add(rod((-.03, 1.06, 1.355), (-.03, 1.40, 1.355), .018, 6)).add(box(-.045, -.015, 1.07, 1.10, 1.355, 1.42)).add(box(-.045, -.015, 1.34, 1.37, 1.355, 1.42))
    return pitch([('atas_fairing', fair, 'paint:5'), ('atas_tubes', tubes, 'paint:3'), ('atas_clamps', clamps, 'dark:7'), ('atas_coolant', misc, 'dark:6'), ('atas_lugs', lugs(1.51, (.64, .99)), 'dark:6')])


def tip_atas():
    """The two-round launcher held by an arm from the wing tip instead of its lugs."""
    return [q for q in atas() if q[0] != 'atas_lugs'] + [('atas_arm', loft([[(x, .62, a), (x, 1.02, a), (x, 1.00, b), (x, .64, b)] for x, a, b in ((-.36, 1.36, 1.46), (-.18, 1.40, 1.50), (.03, 1.46, 1.52))]), 'paint:4')]


FIT = {'m299': m299, 'm261': m261, 'dagr': dagr4}
WEAPONS = {f'{w}_{st}': (fn, st) for w, fn in FIT.items() for st in P.STATION}; WEAPONS['atas'] = (tip_atas, 'tip')
LOADOUTS = {'clean': (), 'hellfire': ('m299_inner', 'm299_outer'), 'mixed': ('m299_inner', 'm261_outer'), 'rockets': ('m261_inner', 'm261_outer'),
            'dagr': ('m299_inner', 'dagr_inner', 'm261_outer'), 'escort': ('m299_inner', 'm261_outer', 'atas')}
# empty rails: (name, station, x and z of the missile axis on that station, missile centre in aircraft metres with x from the station). Nose +Y, 2 degrees up.
MOUNTS = [(f'hellfire_mount_{4 * j + i + 1}', st, (x, z), M([(x, .755, z)]).rot('x', 2, (0, *RACK)).move((0, *MOVE)).V[0])
          for j, st in enumerate(P.STATION) for i, (x, z) in enumerate(RAILS)]
for w, (fn, st) in WEAPONS.items():
    d = (TIP[0], TIP[1] - RACK[0], TIP[2] - RACK[1]) if st == 'tip' else (P.STATION[st], *MOVE)
    for n, m, t in fn():
        a = len(P.PARTS); P.pair(f'{n}_{st}', m.move(d), t, 'hp_' + st)
        for p in P.PARTS[a:]: p['weapon'] = w
