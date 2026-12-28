"""What takes the place of an intact part once the game has shot it up. Same axes and nodes as parts.py. The shapes are made up; no photographs of wrecks were used."""
import math
import numpy as np
from geom import M, box, burst, facing, join, loft, patch, plain, prism, ring, rod, rounded, sheet, tube
import parts as P
from parts import CX, CY, GLACIS, SIDES, SPLIT, TX, WHEELS, curve, glacis, links, road_wheel

BROKEN = []
DAMAGE = {                                                        # broken part: the intact parts it stands in for
    **{f'track_{s}_{e}_broken': (f'track_{s}_{e}',) for s in ('left', 'right') for e in ('front', 'rear')},
    **{f'suspension_{s}_{e}_broken': tuple(f'{k}_{s}_{i}' for i in w for k in ('wheel', 'arm')) for s in ('left', 'right') for e, w in (('front', (2,)), ('rear', (3, 4)))},
    **{f'skirt_{s}_{e}_broken': (f'l3_skirt_{s}_{e}',) for s in ('left', 'right') for e in ('front', 'rear')},
    **{f'{k}headlight_{s}_broken': (f'{k}headlight_{s}',) for k in ('', 'l3_') for s in ('left', 'right')}, **{f'{k}smoke_{s}_broken': (f'{k}smoke_{s}',) for k in ('', 'l3_') for s in ('left', 'right')},
    'engine_broken': ('engine_grille', 'engine_fan'), 'driver_hatch_broken': ('driver_hood', 'driver_hood_roof', 'driver_hinge'), 'loader_hatch_broken': ('loader_hatch', 'loader_hinges'),
    'gunner_sight_broken': ('gunner_sight',), 'gun_broken': ('gun_barrel', 'muzzle_brake'), 'm2hb_broken': ('m2hb', 'mg_arm', 'mg_cradle'), 'm2hb_ammo_broken': ('m2hb_ammo',),
}
COMPONENT = {                                                     # key of the component in the game (Helodrace-LobosArsenal, Defs/Vehicles/M8.xml): what it breaks here
    **{f'{s}Track{e.title()}': (f'track_{s}_{e}_broken',) for s in ('left', 'right') for e in ('front', 'rear')}, **{f'{s}Suspension': (f'suspension_{s}_front_broken', f'suspension_{s}_rear_broken') for s in ('left', 'right')},
    **{f'{s}Headlight': (f'headlight_{s}_broken', f'l3_headlight_{s}_broken') for s in ('left', 'right')}, 'engine': ('engine_broken',), 'transmission': ('engine_broken',), 'cooling': ('engine_broken',), 'driverHatch': ('driver_hatch_broken',), 'cargoHatch': ('loader_hatch_broken',),
    'gunnerSight': ('gunner_sight_broken',), 'm35': ('gun_broken',), 'm2hb': ('m2hb_broken',), 'ammo50': ('m2hb_ammo_broken',),
}


def add(name, mesh, node='root', unit=None, step=0, tone=None):
    assert name in DAMAGE, name; BROKEN.append(dict(name=name, mesh=mesh, node=node, unit=unit, kit='damage', step=step, tone=tone, smooth=0, wire=False))


# ---------------------------------------------------------------- running gear
GROUND = .032
def thrown(d, straight, bend, turn):
    """Half a belt come apart. d = 1: off the idler at the front, -1: off the sprocket at the rear. The lower run lies flat and wanders outward past the hull, the upper run has dropped onto the road wheels."""
    low = [np.array((TX, SPLIT + .012 * d, GROUND))]; n = 60
    for k in range(1, n + 1):
        s = (straight + bend) * k / n; f = max(0, (s - straight) / bend); a = math.radians(turn) * f * f * (3 - 2 * f); h = (straight + bend) / n
        p = low[-1] + (math.sin(a) * h, d * math.cos(a) * h, 0); p[2] = GROUND + .05 * max(0, f - .6) / .4; low.append(p)
    hang = [(.769, .878), (1.10, .83), (1.50, .755), (1.88, .735), (2.18, .64), (2.35, .42), (2.42, .15)] if d > 0 else [(.745, .878), (.0, .835), (-.9, .80), (-1.4, .755), (-1.78, .735), (-2.06, .62), (-2.20, .38), (-2.25, .13)]
    run = lambda L: L[::int(d)]                                     # always toward the nose: links() takes its up side from that
    return join(links(run(low), 1, [(-2.0, 2.15)], 'metal'), links(run(curve([(TX, y, z) for y, z in hang])), -1, [(-2.1, 2.2)]))
for s, e, *how in (('right', 'front', 1, 2.05, 1.25, 34), ('left', 'front', 1, 2.20, .95, 24), ('right', 'rear', -1, 2.55, 1.40, 31), ('left', 'rear', -1, 2.70, 1.10, 42)):
    m = thrown(*how); add(f'track_{s}_{e}_broken', m if s == 'right' else m.mirror(), unit=f'gear_{s}_{e}')


def stub(y, dy, dz):
    """End of the torsion bar and what is left of its arm."""
    return join(plain(rod((.82, y, .53), (.97, y, .53), .065, 8, 'metal')), rod((.94, y, .53), (.96, y + dy, .53 + dz), .045, 6, 'metal'), sheet([(.90, y + dy, .49 + dz), (1.01, y + dy, .49 + dz), (.99, y + dy * 1.4, .56 + dz * 1.2)], .02, 'burnt'))
for (s, f), t in zip(SIDES, (1, -1)):
    a, b, c = WHEELS[s][1:4]
    add(f'suspension_{s}_front_broken', f(join(road_wheel(at=(1.60, a + .04 * t, .23), camber=-50, toe=10 * t), stub(a + .33, -.12, -.11), road_wheel(at=(1.03, a - .03, .36), camber=13, toe=-9 * t))), unit=f'gear_{s}_front')
    add(f'suspension_{s}_rear_broken', f(join(road_wheel(at=(1.22, b + .02, .36), camber=-14, toe=15 * t), road_wheel(at=(1.02, b, .365), camber=-6), road_wheel(at=(1.80, c - .08 * t, .085), camber=-90 + (0 if t > 0 else 180)), stub(c + .33, .14, -.06), road_wheel(at=(1.03, c + .05, .36), camber=16, toe=8 * t))), unit=f'gear_{s}_rear')


# skirts: blown off, a ragged strip left under the ledge and one plate hanging from its last bolt
def torn(edge):
    """edge: (y, z) from the front end to the rear end."""
    top = [(edge[-1][0], 1.03), (edge[0][0], 1.03)]
    return join(prism([*top, *edge], 'x', 1.285, 1.33), prism([(y, 1.02) for y, _ in top] + [(y, z - .03 - .02 * (k % 2)) for k, (y, z) in enumerate(edge)], 'x', 1.297, 1.318, 'burnt'))
def hanging(poly, bolt, drop, swing): return prism(poly, 'x', 1.31, 1.345).rot('x', drop, (0, *bolt)).rot('y', -swing, (1.33, 0, bolt[1]))
SKIRTS = {                                                        # modelled on the right; the left ones are different plates, only turned over
    ('right', 'front'): ([(2.85, .98), (2.70, .80), (2.52, .88), (2.36, .74), (2.20, .90), (1.95, .97), (1.60, .97), (1.40, .90), (1.24, .78), (1.08, .90), (.921, .76)], [([(1.82, 1.02), (1.02, 1.02), (1.02, .69), (1.22, .73), (1.36, .67), (1.82, .67)], (1.76, .99), 22, 22)]),
    ('right', 'rear'): ([(.909, .97), (.45, .975), (.30, .86), (.10, .93), (-.12, .77), (-.34, .84), (-.52, .70), (-.85, .67), (-1.40, .67), (-1.60, .80), (-1.80, .74), (-2.02, .90), (-2.28, 1.0)], [([(.90, 1.02), (.15, 1.02), (.15, .72), (.32, .67), (.90, .67)], (.52, .99), 0, 40)]),
    ('left', 'front'): ([(2.85, .97), (1.98, .975), (1.90, .80), (1.72, .72), (1.55, .86), (1.32, .78), (1.16, .92), (.921, .97)], [([(2.80, 1.02), (1.95, 1.02), (1.95, .67), (2.68, .67)], (2.03, .99), -17, 27)]),
    ('left', 'rear'): ([(.909, .80), (.72, .70), (.52, .85), (.28, .92), (.02, .975), (-.98, .975), (-1.10, .86), (-1.32, .76), (-1.55, .88), (-1.78, .74), (-1.98, .84), (-2.28, 1.0)], [([(-.05, 1.02), (-1.0, 1.02), (-1.0, .67), (-.74, .71), (-.50, .66), (-.05, .67)], (-.94, .99), -24, 18)]),
}
for (s, e), (edge, plates) in SKIRTS.items():
    m = join(torn(edge), *(hanging(*q) for q in plates)); add(f'skirt_{s}_{e}_broken', m if s == 'right' else m.mirror(), unit=f'skirt_{s}_{e}')

# ---------------------------------------------------------------- engine deck: blown out from below; nothing may stand higher than the gun passes (1.83)
D = P.DECK
hole = [(-.33, -2.80), (.02, -2.84), (.16, -2.77), (.34, -2.83), (.52, -2.74), (.47, -2.55), (.56, -2.40), (.44, -2.27), (.49, -2.12), (.22, -2.15), (.08, -2.07), (-.12, -2.14), (-.30, -2.10), (-.26, -2.28), (-.44, -2.38), (-.56, -2.30), (-.72, -2.20), (-.92, -2.18), (-1.05, -2.28), (-1.12, -2.45), (-1.08, -2.62), (-.98, -2.74), (-.80, -2.80), (-.62, -2.74), (-.52, -2.62)]
mid = np.array((-.28, -2.47)); wide = [tuple(np.clip(mid + (np.array(q) - mid) * (1.16 + .10 * (i % 3 == 0) - .05 * (i % 2)), (-1.19, -2.95), (.80, -2.0))) for i, q in enumerate(hole)]
flap = lambda a, b, dx, dy, dz: sheet([(*a, D + .012), (*b, D + .012), (b[0] * .8 + a[0] * .2 + dx, b[1] * .8 + a[1] * .2 + dy, D + dz * .8), (a[0] * .7 + b[0] * .3 + dx, a[1] * .7 + b[1] * .3 + dy, D + dz)], .012)
bars = join(*(box(-.40, .40, y, y + .05, -.007, .007, 'plate') for y in (-.21, -.10, .01, .12)), *(box(x, x + .05, -.26, .22, -.010, .010, '-2') for x in (-.44, .40)))
add('engine_broken', join(prism(wide, 'z', D - .02, D + .007, 'soot'), prism(hole, 'z', D - .02, D + .013, 'black'),
    box(-.18, .26, -2.70, -2.30, D, D + .022, 'metal'), *(plain(tube((x, y, D), (x, y, D + .034), [(0, .045), (1, .045)], 8, 'soot')) for x in (-.09, .04, .17) for y in (-2.62, -2.40)), box(-.40, -.30, -2.66, -2.42, D, D + .024, 'metal'),
    plain(tube((-.84, -2.50, D), (-.84, -2.50, D + .03), [(0, .09), (1, .08)], 10, 'metal')), *(box(.06, .24, -.03, .03, 0, .010, 'metal').rot('z', a).rot('y', -4).move((-.84, -2.50, D + .012)) for a in (20, 95, 150, 260)),
    bars.rot('x', .8).rot('y', -.8).rot('z', -23).move((.25, -2.47, D + .027)),
    flap(hole[4], hole[6], .10, .02, .05), flap(hole[9], hole[11], .02, .09, .03), flap(hole[17], hole[18], -.05, .10, .05), flap(hole[21], hole[22], -.03, -.10, .05), flap(hole[1], hole[2], .03, -.09, .045)), unit='engine')

# ---------------------------------------------------------------- hatches
# the hood keeps its walls; the roof is torn off it and the windows are out. It stays on its own footprint, so it fits between the glacis tiles of LEVEL 3 as well
hood = P.hood(); n = 0
for i, (f, t) in enumerate(hood.F):
    if t == 'glass': n += 1; hood.F[i] = (f, 'black' if n != 3 else t)
rim = [(.325, 1.43), (.335, 1.60), (.27, 1.66), (.31, 1.75), (.19, 1.93), (.09, 1.88), (.02, 1.95), (-.10, 1.90), (-.18, 1.945), (-.25, 1.80), (-.335, 1.74), (-.30, 1.58), (-.335, 1.43)]
add('driver_hatch_broken', join(hood, prism(rim, 'z', 1.52, 1.536, 'soot'), prism([(x * .84, 1.67 + (y - 1.67) * .84) for x, y in rim], 'z', 1.52, 1.542, 'black'), sheet([(.35, 1.42, 1.55), (.36, 1.62, 1.55), (.12, 1.72, 1.575), (.02, 1.60, 1.59), (.09, 1.43, 1.575)], .022, ''), sheet([(-.35, 1.60, 1.545), (-.36, 1.74, 1.545), (-.25, 1.90, 1.55), (-.19, 1.82, 1.575), (-.23, 1.66, 1.585)], .02, ''),
    sheet([(.16, 1.96, 1.535), (.04, 1.97, 1.535), (.05, 2.05, 1.46), (.13, 2.07, 1.44)], .016), plain(rod((-.31, 1.375, 1.50), (.06, 1.375, 1.50), .03, 8, 'metal'))), 'driver_hatch', 'driver_hatch', step=1)
L = P.LOADER; tear = [(.225, .30), (.10, .22), (.13, .08), (-.02, .02), (-.06, -.12), (-.225, -.06)]; lid = [(-.225, .61), *tear[::-1], (.225, .61)]
add('loader_hatch_broken', join(prism([(-.31, .66), (-.33, .30), (-.29, -.10), (-.32, -.44), (-.05, -.47), (.10, -.45), (.31, -.26), (.29, .10), (.33, .40), (.28, .67)], 'z', 2.36, 2.397, 'soot'), prism(P.shrink(L, .93), 'z', 2.36, 2.402, 'black'),
    prism(lid, 'z', 0, .036).rot('x', -9, (0, .61, 0)).rot('z', 9, (0, .6, 0)).move((-.03, .02, 2.415)), sheet([(.225, -.20, 2.41), (.06, -.38, 2.41), (.13, -.44, 2.50), (.30, -.28, 2.49)], .014), sheet([(-.225, -.30, 2.41), (-.225, -.10, 2.41), (-.32, -.14, 2.47), (-.31, -.27, 2.48)], .014),
    *(box(x - .025, x + .025, .59, .73, 2.40, 2.448) for x in (-.105, .105))), 'loader_hatch', 'loader_hatch', step=2)

# ---------------------------------------------------------------- lamps
glass = lambda x, y, z: [sheet([(x + a, y + b, z + c), (x + a + .04, y + b + .01, z + c), (x + a + .015, y + b + .035, z + c + .02)], .007, 'lamp') for a, b, c in ((0, 0, 0), (.07, .02, 0), (.12, -.015, .008))]
def lamp(t):
    return join(prism([(2.45, 1.13), (2.57, 1.10), (2.57, 1.30), (2.45, 1.335)], 'x', 1.11, 1.135), prism([(2.45, 1.13), (2.57, 1.10), (2.57, 1.16), (2.52, 1.15), (2.49, 1.22), (2.45, 1.24)], 'x', .865, .89, 'burnt'), box(-.26, 0, -.06, .06, -.012, .012).rot('y', -26 - 5 * t).rot('z', 9 * t).move((1.13, 2.51, 1.325)),
                box(.88, 1.12, 2.26, 2.48, 1.12, 1.205, '-1'), burst((1.04, 2.34, 1.255), (1.04, 2.49, 1.24), .066, .025, .035, n=5), plain(tube((.94, 2.36, 1.24), (.93, 2.46, 1.21), [(0, .035), (1, .042)], 8, 'burnt')), *glass(.95, 2.60, glacis(2.60) + .006), patch(GLACIS, [(.88, 2.44), (1.13, 2.44), (1.10, 2.70), (.99, 2.66), (.90, 2.72)], -.02, .006, 'soot'))
for (s, f), t in zip(SIDES, (1, -1)):
    add(f'headlight_{s}_broken', f(lamp(t)), unit=f'headlight_{s}', step=1); add(f'l3_headlight_{s}_broken', f(lamp(t).move((-.09, -.04, .185))), unit=f'l3_headlight_{s}', step=1)

# ---------------------------------------------------------------- turret
x0, x1, y0, y1, z0, z1 = .33, .82, .51, .93, 2.16, 2.40
jag = [(.60, y1), (.57, .87), (.50, .84), (.52, .75), (.42, .71), (.45, .64), (.56, .67), (.64, .62), (.72, .66), (x1, .60)]
add('gunner_sight_broken', join(prism([(x0, y0), (x1, y0), *jag[::-1], (x0, y1)], 'z', z1 - .02, z1), box(x0, x0 + .02, y0, y1, z0, z1 - .003), box(x0, x1, y0, y0 + .02, z0, z1 - .003), prism([(x0, z0), (x1, z0), (x1, 2.22), (.74, 2.25), (.66, 2.20), (.60, 2.31), (.52, z1 - .003), (x0, z1 - .003)], 'y', y1 - .02, y1),
    prism([(y0, z0), (y1, z0), (y1, 2.21), (.84, 2.26), (.76, 2.20), (.68, 2.33), (.60, z1 - .003), (y0, z1 - .003)], 'x', x1 - .02, x1), box(x0 + .02, x1 - .02, y0 + .02, y1 - .02, z0, 2.235, 'black'),
    prism([(.62, y1 - .003), *jag[1:-1], (x1 - .003, .60), (x1 - .003, .575), (.71, .625), (.64, .585), (.55, .63), (.43, .60), (.385, .72), (.48, .77), (.46, .86), (.54, .90), (.56, y1 - .003)], 'z', z1 - .01, z1 + .004, 'soot'),
    plain(tube((.68, .70, 2.27), (.66, .87, 2.265), [(0, .05), (1, .055)], 8, 'metal')), plain(tube((.54, .72, 2.27), (.57, .85, 2.28), [(0, .038), (1, .045)], 8, 'metal')), *(sheet([(x, y, 2.25), (x + .055, y + .01, 2.255), (x + .025, y + .05, 2.27)], .007, 'glass') for x, y in ((.60, .87), (.74, .75), (.60, .68))),
    sheet([(.72, .66, z1), (.64, .62, z1), (.56, .67, z1), (.57, .56, z1 + .10), (.68, .53, z1 + .12), (.76, .57, z1 + .08)], .013, 'burnt'), sheet([(.42, .71, z1), (.52, .75, z1), (.50, .84, z1), (.40, .86, z1 + .06), (.37, .76, z1 + .07)], .013),
    sheet([(.84, .95, 2.17), (.90, 1.08, 2.17), (.93, 1.05, 2.33), (.87, .94, 2.35)], .015, '')), 'turret', 'gunner_sight', step=2)
gz = 1.9585; k0 = np.array((0, 3.25, gz)); d = np.array((math.sin(math.radians(11)), math.cos(math.radians(11)), .11)); k1 = k0 + d * .95
add('gun_broken', join(plain(tube((0, 1.90, gz), (0, 3.27, gz), [(0, .124), (1, .120)], 14)), burst(k0 - d * .03, k1, .118, .08, .26, n=7, tag='', wall=.016), plain(tube(k1 - d * .17, k1 - d * .10, [(0, .121), (1, .121)], 14, 'soot')), sheet([k1 + (.03, .05, .05), k1 + (.10, .12, .06), k1 + (.05, .24, .07)], .014, 'burnt')), 'gun', 'gun', step=1)


def smoke(at, up=0):
    """The rack bent and turned, one tube burst, one hanging, the others gone."""
    return join(box(-.10, .10, -.09, .05, -.06, .15 + up, '-1').rot('x', 12).rot('z', -44), burst((-.05, .05, .06), (-.03, .22, .12), .037, .022, .035, n=5, tag='dark'), burst((.06, 0, .08), (.13, .13, .13), .037, .025, .03, n=5, tag='dark'), plain(tube((.07, -.02, -.01), (.20, .02, -.05), [(0, .036), (1, .040)], 8, 'burnt')), sheet([(-.02, .06, .16), (.05, .05, .16), (.04, .14, .21), (-.03, .13, .20)], .011)).move(at)
add('smoke_right_broken', smoke((1.07, .96, 1.80)), 'turret', 'smoke_right', step=2); add('smoke_left_broken', smoke((.86, .98, 1.98)).mirror(), 'turret', 'smoke_left', step=2)
add('l3_smoke_right_broken', smoke((1.20, .92, 2.21), -.02), 'turret', 'l3_smoke_right', step=2); add('l3_smoke_left_broken', smoke((1.05, 1.02, 2.31), -.02).mirror(), 'turret', 'l3_smoke_left', step=2)

arm = next(p['mesh'] for p in P.PARTS if p['name'] == 'mg_arm').copy()
b0 = np.array((CX, .42, 2.95)); bd = np.array((math.sin(math.radians(-17)), math.cos(math.radians(17)), -.10))
gun = join(box(CX - .046, CX + .046, -.36, .15, 2.88, 3.01, ch=.008), plain(tube((CX, .14, 2.95), (CX, .43, 2.95), [(0, .044), (1, .044)], 8)), burst(b0 - bd * .02, b0 + bd * .34, .027, .03, .06, n=5, tag='barrel'), sheet([(CX - .046, -.36, 3.01), (CX + .046, -.36, 3.01), (CX + .06, -.47, 3.06), (CX - .02, -.46, 3.08)], .012, 'metal'),
           sheet([(CX - .04, .10, 3.012), (CX - .04, -.12, 3.012), (CX - .13, -.10, 3.06), (CX - .14, .06, 3.07)], .012, 'metal'), box(CX - .06, CX + .06, .07, .15, 2.78, 2.86, 'metal'))
for i, (f, t) in enumerate(gun.F): gun.F[i] = (f, t or 'barrel')
add('m2hb_broken', join(arm, gun.rot('z', 13, (CX, .11, 0)).rot('y', 10, (CX, 0, 2.8))), 'mg_ring', 'm2hb', step=1)
add('m2hb_ammo_broken', join(prism([(-.03, 2.80), (.30, 2.80), (.30, 2.95), (.22, 2.90), (.16, 2.96), (.08, 2.86), (.02, 2.92), (-.03, 2.84)], 'y', -.05, -.03), prism([(-.03, 2.80), (.30, 2.80), (.30, 2.97), (.20, 2.97), (.12, 2.89), (.04, 2.94), (-.03, 2.88)], 'y', .10, .12), box(-.03, .30, -.04, .11, 2.80, 2.82, 'soot'), box(-.01, .28, -.03, .10, 2.81, 2.84, 'black'), box(.28, .30, -.05, .12, 2.80, 2.95),
    *(plain(rod((x, y, 2.85), (x + a, y + .07, 2.855), .012, 6, 'shoe')) for x, y, a in ((.04, 0, .02), (.10, -.02, -.02), (.17, .02, .03), (.22, -.01, 0))), sheet([(-.03, -.03, 2.86), (-.03, .10, 2.87), (-.13, .13, 2.90), (-.12, -.01, 2.93)], .011), sheet([(.08, .12, 2.88), (.22, .12, 2.95), (.20, .22, 2.99), (.06, .20, 2.94)], .011)), 'm2hb', 'm2hb_ammo')
assert {b['name'] for b in BROKEN} == set(DAMAGE), set(DAMAGE) - {b['name'] for b in BROKEN}
