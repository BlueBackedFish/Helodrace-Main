"""Weapons that have no art in the mod yet, authored like parts.py. Each builder returns [(name, mesh, tone)] for a
right-hand station: x = 0 on the station centre line, y and z in aircraft metres."""
import math
import numpy as np
import parts as P
from geom import M, box, facing, loft, prism, recess, rod, tube

INNER, OUTER = 1.985, 2.652            # station centre lines
RACK = (.80, 1.54)                     # y, z of the ejector rack: node pivot and pitch centre
for s, k in ((1, 'r'), (-1, 'l')):
    P.PIVOT['hp_inner_' + k] = (s * INNER, *RACK); P.PIVOT['hp_outer_' + k] = (s * OUTER, *RACK)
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
def m260(): return pod('m260', .123, 12, -.05, 1.62, 1.41, 1)


def m230():
    frame = box(-.05, .05, .33, 1.14, 1.455, 1.53, ch=.012).add(box(-.045, .045, .36, .45, 1.04, 1.46)).add(box(-.085, .085, .31, 1.14, 1.015, 1.045))
    frame.add(prism([(1.14, 1.04), (1.14, 1.46), (.90, 1.46), (.92, 1.44), (1.06, 1.31), (1.06, 1.04)], 'x', -.045, .045))
    brace = M()
    for y0, y1 in ((.42, .50), (1.06, 1.12)):
        q = [(-.04, 1.485), (-.175, 1.485), (-.295, 1.05), (-.27, 1.02), (-.08, 1.02), (-.08, 1.045), (-.262, 1.045), (-.158, 1.46), (-.04, 1.46)]
        for i in range(3): brace.add(prism([q[i], q[i + 1], q[7 - i], q[8 - i]], 'y', y0, y1))
        brace.add(prism(q[3:6], 'y', y0, y1))
    rec = box(-.10, .10, .44, 1.13, 1.08, 1.30, ch=.02).add(box(-.16, -.06, .68, .90, 1.28, 1.385)).add(box(.08, .165, .86, 1.10, 1.12, 1.26))
    motor = tube((.115, .30, 1.20), (.115, .74, 1.20), [(0, .045), (.12, .062), (.55, .062), (.56, .075), (1, .075)], 8).add(box(-.09, .06, .30, .46, 1.12, 1.27))
    bar = tube((0, 1.10, 1.20), (0, 2.61, 1.20), [(0, .05), (.345, .05), (.35, .033), (.79, .033), (.82, .048), (.985, .048), (1, .036)], 8)
    recess(bar, facing(bar, (0, 1, 0)), .012, .05, wall='hole', floor='black')
    rcl = M()
    for z in (1.287, 1.113): rcl.add(rod((0, 1.12, z), (0, 1.62, z), .027, 6)).add(rod((0, 1.62, z), (0, 1.69, z), .016, 6))
    rcl.add(box(-.055, .055, 1.65, 1.67, 1.085, 1.315)).add(box(-.08, .08, 1.12, 1.17, 1.06, 1.34))
    path = [np.array((x - INNER, y, z)) for x, y, z in [(1.84, .79, 1.335), (1.55, .79, 1.285), (1.42, .85, 1.27), (1.37, 1.05, 1.32), (1.40, 1.28, 1.38), (1.31, 1.42, 1.39), (1.02, 1.44, 1.43), (.80, 1.41, 1.55), (.68, 1.28, 1.46), (.62, 1.16, 1.16)]]
    rings = []
    for i, p in enumerate(path):
        d = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]; d /= np.linalg.norm(d)
        w = np.cross(d, (0, 0, 1.)); w /= np.linalg.norm(w); h = np.cross(w, d)
        rings.append([p + w * a * .047 + h * b * .024 for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
    items = [('m230_frame', frame, 'paint:4'), ('m230_brace', brace, 'paint:5'), ('m230_receiver', rec, 'dark:5'), ('m230_motor', motor, 'dark:7'),
            ('m230_control_box', box(.045, .165, .66, .93, 1.32, 1.45, ch=.015), 'paint:5'), ('m230_barrel', bar, 'dark:4'), ('m230_recoil', rcl, 'dark:7'),
            ('m230_chute', loft(rings), 'dark:6'), ('m230_magazine', box(.25 - INNER, .95 - INNER, 1.0, 1.29, .70, 1.17), 'paint:3')]
    return [(n, m.move((-.015, 0, 0)), t) for n, m, t in items]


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
def m310(): return pitch(launcher('m310', False))
def dagr_inner(): return pitch(sum((dagr(x, z, i + 1) for i, (x, z) in enumerate(RAILS)), []))
def dagr_outer(): return pitch(sum((dagr(x, z, i + 5) for i, (x, z) in enumerate(RAILS[:2])), []))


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


WEAPONS = {'m230': (m230, 'inner'), 'm261': (m261, 'inner'), 'm260': (m260, 'outer'), 'm299': (m299, 'inner'), 'm310': (m310, 'outer'), 'dagr_inner': (dagr_inner, 'inner'), 'dagr_outer': (dagr_outer, 'outer'), 'atas': (atas, 'outer')}
LOADOUTS = {'clean': (), 'hellfire': ('m299', 'm310'), 'cannon': ('m230', 'm260'), 'rockets': ('m261', 'm260'), 'dagr': ('m299', 'dagr_inner', 'm310', 'dagr_outer'), 'atas': ('m299', 'atas')}
# empty rails: (name, station, x and z of the missile axis on that station, missile centre in metres). Nose +Y, 2 degrees up.
MOUNTS = [(f'hellfire_mount_{i + 1}', st, (x, z), M([(x, .755, z)]).rot('x', 2, (0, *RACK)).V[0])
          for i, (st, (x, z)) in enumerate([('inner', q) for q in RAILS] + [('outer', q) for q in RAILS[:2]])]
for w, (fn, st) in WEAPONS.items():
    for n, m, t in fn():
        a = len(P.PARTS); P.pair(n, m.move((INNER if st == 'inner' else OUTER, 0, 0)), t, 'hp_' + st)
        for p in P.PARTS[a:]: p['weapon'] = w
