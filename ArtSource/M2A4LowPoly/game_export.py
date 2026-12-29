"""python game_export.py layer_root mod_root     The pictures and numbers of the M2A4 in Helodrace-LobosArsenal, made of the layers of sprite_render.py --game
(layer_root/m2a4_tan and layer_root/m2a4_tan_full) and of the finished wrecks (sprite/tan/wreck). Run it through game.ps1.
Writes Textures/Vehicles/M2A4 (Kits, Wreck, whole vehicle, turret, icons) and Defs/Vehicles/M2A4Art.xml, and sets the drawing sizes, places and muzzle distances
in M2A4.xml and M2A4Weapons.xml, and of the wreck. What the vehicle can do (modules, health, armour, upgrades) is not touched.
The game draws the outline itself, so the layers are fills only; which layer is drawn when is written next to it (requires, component, module)."""
import json, math, os, re, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT, MOD = sys.argv[1:3]; PLAIN, FULL = (os.path.join(ROOT, 'm2a4_tan' + v) for v in ('', '_full'))
ARGS, sys.argv = sys.argv, ['', FULL, os.path.join(HERE, 'sprite', 'tan'), 'm2a4_full']
import sprite_compose as S
sys.argv = ARGS                                  # the worker processes read it again
C = S.C; DIRS = ('north', 'east', 'south', 'west'); K = json.load(open(os.path.join(FULL, 'layers.json'))); N = json.load(open(os.path.join(PLAIN, 'layers.json'))); UNITS = K['units']
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'VehiclePipeline'))
from cell_scale import CELLS, GROWN
SIZE = round(6.5 * GROWN['M2A4'], 4)                # cells across the canvas: see cell_scale.py
WIDTH, LENGTH = CELLS['M2A4']
TEX = os.path.join(MOD, 'Textures', 'Vehicles', 'M2A4'); KITS = os.path.join(TEX, 'Kits'); DEFS = os.path.join(MOD, 'Defs', 'Vehicles')
KEY = {**{f'{a}_{b}': a + b.title() for a in ('left', 'right') for b in ('front', 'rear')}, 'ramp': 'rearRamp', 'roof_hatch': 'cargoHatch', 'driver_hatch': 'driverHatch'}      # names here -> vehicle components of the game
DECK = 'engine+transmission+cooling'              # the deck is whole as long as all that lies under it works
def cut(job): src, name, wanted = job; S.SRC = src; S.SAME = json.load(open(os.path.join(src, 'layers.json')))['same_ids']; return S.cuts(name, wanted)


def hull(R, d):
    """Layers of the hull in one direction: [(name, requires, component, module, state)], farthest first. state: ramp or roof 'open' / 'closed', or None for both."""
    out = [('hull_plain', '!busk', None, None, None), ('hull_busk', 'busk', None, None, None)]; order = list(K['order'][d]); order.insert(order.index('driver_hatch') + 1, 'cooling_unit')
    for n in order:
        if n.startswith('track'):
            t, s = (lambda h: (h.split('_')[0] + 'Track' + h.split('_')[1].title(), h.split('_')[0] + 'Suspension'))(n[6:])
            out += [(f'{n}{"_broken" * a}{"_suspension" * b}', None, f'{"!" * a}{t},{"!" * b}{s}', None, None) for a in (0, 1) for b in (0, 1)]
        elif n.startswith('skirt'):
            q, e = n.split('_')[1:]; c = q + 'Skirt' + e.title(); plates = [f'SKIRT_{q[0].upper()}_{i:02}' for i in (range(1, 5) if e == 'front' else range(5, 8))]
            out += [(n + '_broken', None, '!' + c, None, None), (n, 'busk2', c, None, None)] + [(p, '!busk', c, None, None) for p in plates] + [(p, 'busk1', c, p, None) for p in plates]
        elif n in ('ramp', 'roof_hatch'): out += [(n, None, KEY[n], None, (n, 'closed')), (n + '_open', None, KEY[n], None, (n, 'open')), (n + '_broken', None, '!' + KEY[n], None, None)]
        elif 'headlight' in n: c = n.split('_')[-1] + 'Headlight'; r = 'busk' if n.startswith('brat') else None; out += [(n, r, c, None, None), (n + '_broken', r, '!' + c, None, None)]
        elif n == 'driver_hatch': out += [(n, None, KEY[n], None, None), (n + '_broken', None, '!' + KEY[n], None, None)]
        elif n == 'engine': out += [(n, None, DECK, None, None), (n + '_broken', None, '!' + DECK, None, None)]
        elif n == 'cooling_unit': out.append((n, 'ironfist', None, None, None))
        else: out.append((n, 'busk2' if n[5:7] in ('LL', 'RL') else 'busk', None, n, None))
    return [q for q in out if (q[0], d) in R]                      # what the hull hides altogether has no picture


TURRET = [('turret', None, None, None, None), ('smoke_launchers', None, 'smokeLaunchers', None, None), ('smoke_launchers_broken', None, '!smokeLaunchers', None, None), ('turret_blocks', 'busk,ironfist', None, None, None),
          *((f'BRAT_T_{i:02}', 'busk,!ironfist', None, f'BRAT_T_{i:02}', None) for i in range(1, 16)), ('iron_fist', 'ironfist', None, None, None), ('gunner_sight', None, 'gunnerSight', None, None), ('gunner_sight_broken', None, '!gunnerSight', None, None),
          ('tow_stowed', None, 'towLauncher', None, ('tow', 'stowed')), ('tow_deployed', None, 'towLauncher', None, ('tow', 'deployed')), ('tow_broken', None, '!towLauncher', None, None),
          *((f'ifl_launcher_{k}{b}', 'ironfist', ('!' if b else '') + c, None, None) for k, c in (('r', 'ironFistFront'), ('l', 'ironFistRear')) for b in ('', '_broken')), ('civ', None, None, None, None),
          ('gun', None, 'm242', None, None), ('gun_broken', None, '!m242', None, None)]
barrel = lambda n: n in ('gun', 'gun_broken')
TURN = {'north': 0, 'east': 3, 'south': 2, 'west': 1}                    # quarter turns counter-clockwise from north
def quarter(im, d): return Image.fromarray(np.rot90(np.array(im), TURN[d]).copy(), 'RGBA')
def turn(x, y, d):
    for _ in range(TURN[d]): x, y = -y, x
    return x, y


def meets(cond, on):
    """comma: all; !: not; +: together one thing that is there only if every one of them is."""
    return all(all(on(k) for k in t.lstrip('!').split('+')) != t.startswith('!') for t in cond.split(',')) if cond else True


def draw(P, layers, state={}, busk=0, iron=False, broken=(), lost=(), only=None):
    """What the game makes of the layers (BradleyRenderer.Composite), without the outline."""
    o = Image.new('RGBA', (C, C)); fit = {'busk': busk > 0, 'busk1': busk == 1, 'busk2': busk == 2, 'ironfist': iron}
    for n, req, comp, module, st in layers:
        if only is not None and only != barrel(n) or st and state.get(st[0], {'tow': 'stowed'}.get(st[0], 'closed')) != st[1] or not meets(req, fit.get) or not meets(comp, lambda k: k not in broken) or module in lost: continue
        im, x, y = P[n]; o.alpha_composite(im, (x, y))
    return o
def outlined(im, r=8):
    b = im.getbbox(); m = r + 2; b = (max(0, b[0] - m), max(0, b[1] - m), min(C, b[2] + m), min(C, b[3] + m)); q = im.crop(b); a = np.array(q.getchannel('A').resize((2 * q.width, 2 * q.height), Image.LANCZOS)) > 127
    k = Image.new('RGBA', q.size); k.putalpha(Image.fromarray(S.grow(a, 2 * r).astype(np.uint8) * 255).resize(q.size, Image.LANCZOS)); k.alpha_composite(q); o = Image.new('RGBA', (C, C)); o.paste(k, b[:2]); return o


def li(pad, tag, v): return '' if v is None else f'{pad}<{tag}>{v}</{tag}>\n'
def write_art(H, T, anchors, tow, launchers, places, wrecks):
    x = ["<?xml version='1.0' encoding='utf-8'?>\n<!-- Written by Helodrace-Main/ArtSource/M2A4LowPoly/game_export.py. Do not edit by hand. -->\n<Defs>\n  <Helodrace.LobosArsenal.Vehicles.BradleyArtDef>\n    <defName>HDA_M2A4Art</defName>\n    <states>\n"]
    def state(key, folder, P, layers, want):
        x.append(f'      <li>\n        <key>{key}</key>\n        <layers>\n')
        for n, req, comp, module, st in layers:
            if st and want[st[0]] != st[1]: continue
            im, px, py = P[n]; p = ' ' * 12
            x.append('          <li>\n' + li(p, 'file', f'{folder}/{n}.png') + li(p, 'x', px) + li(p, 'y', C - py - im.height) + li(p, 'width', im.width) + li(p, 'height', im.height) + li(p, 'requires', req) + li(p, 'component', comp) + li(p, 'module', module) + li(p, 'recoiling', 'true' if barrel(n) else None) + '          </li>\n')
        x.append('        </layers>\n      </li>\n')
    for d in DIRS:
        for roof in ('closed', 'open'):
            for ramp in ('closed', 'open'): state(f'{d}:hull:roof_{roof}_ramp_{ramp}', f'Hull/{d}', H[d], HL[d], dict(roof_hatch=roof, ramp=ramp))
        for t in ('stowed', 'deployed'): state(f'{d}:turret:{t}', f'Turret/{d}', T[d], TURRET, dict(tow=t))
    x.append('    </states>\n    <anchors>\n')
    for d in DIRS: p, o = anchors[d]; x.append(f'      <li>\n        <direction>{d}</direction>\n        <pixel>({p[0]:.4f},{p[1]:.4f})</pixel>\n        <drawOffset>({o[0]:.4f},{o[1]:.4f})</drawOffset>\n        <turretOffset>(0,0)</turretOffset>\n      </li>\n')
    for tag, rows in (('towMuzzles', [(d, None, tow[d]) for d in DIRS]), ('launchers', [(None, k, v) for k, v in launchers.items()]), ('modulePositions', [(d, n, places[n, d]) for d in DIRS for n in sorted({n for n, _ in places})])):
        x.append(f'    </{"anchors" if tag == "towMuzzles" else "towMuzzles" if tag == "launchers" else "launchers"}>\n    <{tag}>\n')
        for d, n, (a, b) in rows: x.append('      <li>\n' + li(' ' * 8, 'direction', d) + li(' ' * 8, 'module' if tag == 'modulePositions' else 'component', n) + f'        <pixel>({a:.4f},{b:.4f})</pixel>\n      </li>\n')
    x.append('    </modulePositions>\n    <wrecks>\n')
    for s, d, (a, b), yaw in wrecks: x.append('      <li>\n' + li(' ' * 8, 'state', s) + li(' ' * 8, 'direction', d) + f'        <pixel>({a:.4f},{b:.4f})</pixel>\n' + li(' ' * 8, 'yaw', yaw) + '      </li>\n')
    x.append('    </wrecks>\n  </Helodrace.LobosArsenal.Vehicles.BradleyArtDef>\n</Defs>\n'); open(os.path.join(DEFS, 'M2A4Art.xml'), 'w', encoding='utf8', newline='\n').write(''.join(x))


def patch(name, rules):
    p = os.path.join(DEFS, name); raw = open(p, encoding='utf8', newline='').read()
    for pat, new, times in rules: raw, k = re.subn(pat, new, raw); assert k == times, (name, pat, k)
    open(p, 'w', encoding='utf8', newline='').write(raw)


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    jobs = {}                                                       # one job per picture: {name here: numbers of the parts to keep}
    for d in DIRS: jobs[PLAIN, f'hull_{d}'] = {'hull_plain': None}; jobs[FULL, f'hull_{d}'] = {'hull_busk': None}
    for src, L, pick in ((PLAIN, N, lambda k: k.startswith('SKIRT_')), (FULL, K, lambda k: True)):
        for k, st in L['pictures'].items():
            if pick(k):
                for b, (pic, ids) in st.items():
                    for d in DIRS: jobs.setdefault((src, f'{pic}_{d}'), {})[k + '_broken' * (b[0] == '1') + '_suspension' * (b[1:] == '1') + '_open' * (b == 'open')] = ids
    I = K['turret_ids']; jobs[FULL, 'turret'] = {'turret': None}; jobs[FULL, 'turret_kits'] = {n: I[n] for n in ('turret_blocks', 'iron_fist')}; jobs[FULL, 'turret_tiles'] = {n: v for n, v in I.items() if n.startswith('BRAT_T_')}
    for n in K['parts']: jobs[FULL, n] = {n: I.get(n)}
    with ProcessPoolExecutor(4) as pool: done = dict(zip(jobs, pool.map(cut, [(*k, v) for k, v in jobs.items()], chunksize=2)))
    R = {}
    for (src, pic), r in done.items():
        d = next((q for q in DIRS if pic.endswith('_' + q)), None)
        for n, v in r.items():
            if v and v[0].getbbox(): q = v[0].getbbox(); R[(n, d) if d else n] = (v[0].crop(q), v[2][0] + q[0], v[2][1] + q[1])
    HL = {d: hull(R, d) for d in DIRS}; H = {d: {n: R[n, d] for n, *_ in HL[d]} for d in DIRS}; T = {d: {} for d in DIRS}
    lone = {n for n, _ in (k for k in R if isinstance(k, tuple))} - {n for d in DIRS for n in H[d]}; assert not lone, lone
    for n, *_ in TURRET:                                             # every part of the turret in its place on one canvas, turned to the four directions
        im, x, y = R[n]; q = K['parts'].get(n, dict(offset_pixels=(0, 0), rest_degrees=0)); whole, base = Image.new('RGBA', (C, C)), Image.new('RGBA', (C, C)); whole.paste(im, (x, y)); S.put(base, whole, C / 2 + q['offset_pixels'][0], C / 2 + q['offset_pixels'][1], q['rest_degrees'])
        for d in DIRS: t = quarter(base, d); b = t.getbbox(); T[d][n] = (t.crop(b), b[0], b[1])
    used = set()
    for sort, P in (('Hull', H), ('Turret', T)):
        for d in DIRS:
            os.makedirs(os.path.join(KITS, sort, d), exist_ok=True)
            for n, (im, _, _) in P[d].items(): f = os.path.join(KITS, sort, d, n + '.png'); S.save(im, f); used.add(os.path.normcase(f))
    old = [f for a, _, b in os.walk(KITS) for f in (os.path.join(a, q) for q in b) if f.endswith('.png') and os.path.normcase(f) not in used]      # layers of an earlier export: only M2A4Art.xml names them, and it is written anew
    for f in old: os.remove(f)
    print(len(used), 'layers written,', len(old), 'old ones removed')
    # --- places. A picture of the hull is centred so that the outlined hull stands in the middle of the vehicle's cells
    pivot = K['turret_pivot_pixels']; anchors = {}; k = C / UNITS; cell = SIZE / C; report = {}
    for d in DIRS:
        b = outlined(draw(H[d], HL[d], busk=2, iron=True)).getbbox(); anchors[d] = (pivot[d], ((C / 2 - (b[0] + b[2]) / 2) * cell, ((b[1] + b[3]) / 2 - C / 2) * cell)); size = ((b[2] - b[0]) * cell, (b[3] - b[1]) * cell); report[d] = dict(cells=size, offset=anchors[d][1])
        assert size[0] <= (WIDTH if d in ('north', 'south') else LENGTH) + .4 and size[1] <= (LENGTH if d in ('north', 'south') else WIDTH) + .4, (d, size)      # the tilted view shows the hull longer from the side, see cell_scale.py
    e = math.radians(K['elevation']); basis = {'north': ((1, 0), (0, 1)), 'south': ((-1, 0), (0, -1)), 'east': ((0, 1), (-1, 0)), 'west': ((0, -1), (1, 0))}; places = {}      # what points right and up in the picture, on the vehicle
    px = lambda x, y, d: (lambda q: (C / 2 + q[0] * k, C / 2 - q[1] * k))(turn(x, y, d))
    for n, m in {**N['modules'], **K['modules']}.items():
        c = m['centre']
        for d in DIRS:
            if n.startswith('BRAT_T_'): places[n, d] = px(c[0] - K['pivot'][0], c[1] - K['pivot'][1], d); continue
            v = [a - b for a, b in zip(c, K['middle'])]; (rx, ry), (ux, uy) = basis[d]; places[n, d] = (C / 2 + (v[0] * rx + v[1] * ry) * k, C / 2 - ((v[0] * ux + v[1] * uy) * math.sin(e) + v[2] * math.cos(e)) * k)
    launchers = {c: tuple(C / 2 + q for q in K['parts'][n]['offset_pixels']) for n, c in (('ifl_launcher_r', 'ironFistFront'), ('ifl_launcher_l', 'ironFistRear'))}
    W = os.path.join(HERE, 'sprite', 'tan', 'wreck'); hulks = json.load(open(os.path.join(W, 'wrecks.json')))['wrecks']; wrecks = []
    for s in ('burnt', 'blown'):                                     # a turret that still sits on its ring keeps the angle it had, a blown off one lies as the hull was torn for it
        a, b = hulks['m2a4_' + s], hulks['m2a4_full_' + s]; assert a['turret_pivot_pixels'] == b['turret_pivot_pixels']; wrecks += [(s, d, a['turret_pivot_pixels'][d], -a['turret_rest_degrees'] if a['turret_rest_degrees'] else None) for d in DIRS]
    write_art(H, T, anchors, {d: px(*K['tow_muzzle'], d) for d in DIRS}, launchers, places, wrecks)
    # --- the numbers next to it: vehicle, building site and turrets
    at = {d: (lambda p, o: (o[0] + (p[0] - C / 2) * cell, o[1] + (C / 2 - p[1]) * cell))(*anchors[d]) for d in DIRS}; muzzle = K['gun_muzzle'][1] / UNITS * SIZE; off = {d: f'({anchors[d][1][0]:.8f},0,{anchors[d][1][1]:.8f})' for d in DIRS}
    patch('M2A4.xml', [(r'<drawSize>\([^)]*\)</drawSize>', f'<drawSize>({SIZE},{SIZE})</drawSize>', 3), (r'<drawSize>[\d.]+</drawSize>', f'<drawSize>{SIZE}</drawSize>', 1), *((rf'(<drawOffset{d.title()}>)[^<]*', r'\g<1>' + off[d], 2) for d in DIRS),
                       *((rf'<{d}>\([^)]*\)</{d}>', f'<{d}>({at[d][0]:.8f},{at[d][1]:.8f})</{d}>', 1) for d in DIRS)])
    coax = (1.45 - K['pivot'][1]) / UNITS * SIZE                       # front end of its barrel (base_167)
    patch('M2A4Weapons.xml', [(r'<drawSize>\([1-9][^)]*\)</drawSize>', f'<drawSize>({SIZE},{SIZE})</drawSize>', 3), (r'(<defName>HDA_M2A4_M242</defName>(?:(?!</Vehicles.VehicleTurretDef>)[\s\S])*?<projectileOffset>)[^<]*', rf'\g<1>{muzzle:.8f}', 1), (r'(<defName>HDA_M2A4_Coax</defName>(?:(?!</Vehicles.VehicleTurretDef>)[\s\S])*?<projectileOffset>)[^<]*', rf'\g<1>{coax:.8f}', 1)])
    report |= dict(turret_places=at, gun_muzzle_cells=muzzle, tow=K['tow_muzzle'], turret_draw_size=SIZE); json.dump(report, open(os.path.join(ROOT, 'export.json'), 'w'), indent=1); print(json.dumps(report))
    # --- pictures of the whole vehicle: menus, building site, icons of the upgrades
    def vehicle(d, turn_=0, **q):
        f = outlined(draw(H[d], HL[d], **q)); t = whole_turret(**q); S.put(f, quarter(t, d), *pivot[d], turn_); return f
    def whole_turret(**q):
        b, t = draw(T['north'], TURRET, only=True, **q), draw(T['north'], TURRET, only=False, **q); o = outlined(b); o.alpha_composite(outlined(t)); o.alpha_composite(b); o.alpha_composite(t); return o
    for d in DIRS: S.save(vehicle(d), os.path.join(TEX, f'vehicle_{d}.png')); S.save(quarter(whole_turret(), d), os.path.join(TEX, f'turret_{d}.png'))
    for n, q in {'UI': {}, 'BUSK1Kit': dict(busk=1), 'BUSKKit': dict(busk=2), 'IronFistKit': dict(iron=True)}.items(): S.save(vehicle('east', **q), os.path.join(TEX, n + '.png'))
    os.makedirs(os.path.join(TEX, 'Wreck'), exist_ok=True)
    for kit, name in (('m2a4', 'Plain'), ('m2a4_full', 'Kit')):
        for s in ('burnt', 'blown'):
            for d in DIRS: S.save(Image.open(os.path.join(W, f'{kit}_{s}_{d}.png')), os.path.join(TEX, 'Wreck', f'Hull{name}_{s}_{d}.png'))
            o = Image.open(os.path.join(W, f'{kit}_{s}_turret_outline.png')).convert('RGBA'); o.alpha_composite(Image.open(os.path.join(W, f'{kit}_{s}_turret.png')).convert('RGBA')); assert o.size == (C, C); S.save(o, os.path.join(TEX, 'Wreck', f'Turret{name}_{s}.png'))
    # --- one picture to look at
    KEYS = sorted({t.lstrip('!') for l in (*HL['north'], *TURRET) if l[2] for q in l[2].split(',') for t in q.lstrip('!').split('+')}); rows = [dict(), dict(busk=1), dict(busk=2), dict(busk=2, iron=True), dict(iron=True), dict(state=dict(ramp='open', roof_hatch='open', tow='deployed')), dict(broken=KEYS), dict(busk=2, broken=KEYS), dict(busk=2, iron=True, broken=KEYS, lost=[n for i, n in enumerate(sorted(K['modules'])) if i % 3])]
    g = Image.new('RGBA', (2 * C, len(rows) * 400), (120, 130, 115, 255))
    for r, q in enumerate(rows):
        for i, d in enumerate(DIRS): g.alpha_composite(vehicle(d, 0, **q).resize((C // 2, C // 2), Image.LANCZOS).crop((0, 56, C // 2, 456)), (i * C // 2, r * 400))
    g.convert('RGB').save(os.path.join(ROOT, 'export.png'))
