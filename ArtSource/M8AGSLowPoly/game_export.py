"""python game_export.py mod_root [--modules]     The pictures and numbers of the M8 in Helodrace-LobosArsenal, made of the finished pictures in sprite/ (sprite.py, wreck_sprite.py).
Writes Textures/Vehicles/M8 (Layers, Wreck, whole vehicle, icons) and Defs/Vehicles/M8Art.xml, and removes older pictures there. What the vehicle can do is not touched.
The game draws the outline itself, so the layers are fills only. --modules: only prints the kit modules of M8.xml with the armour plate they lie on, for copying."""
import json, os, shutil, sys
sys.dont_write_bytecode = True
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'VehiclePipeline'))
from cell_scale import CELLS, GROWN
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); SPRITE = os.path.join(HERE, 'sprite'); MOD = os.path.abspath(sys.argv[1]); TEX = os.path.join(MOD, 'Textures', 'Vehicles', 'M8'); L = json.load(open(os.path.join(SPRITE, 'layers.json')))
DIRS = ('north', 'east', 'south', 'west'); CELL = round(L['cells_per_pixel'] * GROWN['M8'], 9); C = L['canvas']; KIT = {'l3': 'level3'}
MOVES = 'gun', 'm2hb'                                                 # slides back when it fires
FITTED = {f'{a}Skirt{b}': f'skirt_{a}_{b.lower()}' for a in ('left', 'right') for b in ('Front', 'Rear')}      # skirts come with the kit, so they are its modules and not parts of the vehicle


def modules():
    """Every part of the kit that can be lost: plate of the armour model (Tools/build_armor_models.py m8), place on it in that model's cells, health."""
    import parts as P
    lo, hi = {}, {}
    for p in P.shown('level3'):
        u = p.get('unit') or p['name']; v = np.array(p['mesh'].V); lo[u] = np.minimum(lo.get(u, 9e9), v.min(0)); hi[u] = np.maximum(hi.get(u, -9e9), v.max(0))
    names = sorted({q['module'] for v in L['views'].values() for q in v['layers'] if q.get('module')}); out = []; half = 2.9
    for n in names:
        x, y, _ = (lo[n] + hi[n]) / 2; s = -1 if 'left' in n else 1; ty = y - P.NODE['turret'][0][1]; tz = min(max(ty / 2.0 * 1.2 - .1, -1.2), 1.0)
        if n == 'l3_nose': q = 'lowerFront', (0, .65, 2.35), 240
        elif 'glacis' in n: t = min(max((y - 1.0) / 1.88, 0), 1); q = 'glacis', (x / 1.27 * 1.5, 1.35 - .45 * t, 1.5 + t), 160
        elif n == 'l3_screen_rear': q = 'rear', (0, .9, -2.5), 80
        elif 'hull' in n or 'screen_' in n: q = ('left', 'right')[s > 0], (s * 1.5, .9, max(min(y / half * 2.5, 2.4), -2.4)), 80 if 'screen' in n else 140
        elif 'cheek' in n: q = 'turretFront', (s * .75, .3, .975), 220
        elif 'mantlet' in n: q = 'turretFront', (0, .3, .975), 220
        elif 'roof' in n: q = 'turretRoof', (0, .6, 0), 160
        if n == 'l3_turret_screen': q = 'turretRear', (0, .3, -1.3), 80
        elif 'l3_turret_' in n: q = 'turretLeft' if s < 0 else 'turretRight', (s * 1.1, .3, tz), 140
        out.append((n, *q, L['breaks'].get(n, '')))
    # The places above are on the armour model as first written, for 3 x 5 cells; it grew with the cells the vehicle stands on (Tools/build_armor_models.py).
    wide, long = CELLS['M8'][0] / 3, CELLS['M8'][1] / 5; on = lambda x, y, z: f'({x * wide:.4g},{y * long:.4g},{z * long:.4g})'
    p = ' ' * 14
    for n, plate, at, health, b in out:
        part = {'': '', 'l3_headlight_left': 'leftHeadlight', 'l3_headlight_right': 'rightHeadlight', 'l3_smoke_left': 'leftSmoke', 'l3_smoke_right': 'rightSmoke'}[b]
        print(f'{p}<li><id>{n}</id><health>{health}</health><plate>{plate}</plate><at>{on(*at)}</at>{f"<carries>{part}</carries>" if part else ""}</li>')
    for a, b in (('left', 'front'), ('left', 'rear'), ('right', 'front'), ('right', 'rear')):
        print(f'{p}<li><id>skirt_{a}_{b}</id><health>140</health><at>{on(-1.7 if a == "left" else 1.7, .6, 1.5 if b == "front" else -1)}</at><shields>{a}Track{b.title()}</shields></li>')


def condition(q):
    """What the game asks before it draws a layer: when (flags), component, module (VehicleLayerArt.cs)."""
    when, part, module = KIT.get(q.get('kit')), q.get('component'), q.get('module')
    if q.get('instead_of_kit'): when = '!' + KIT[q['instead_of_kit']]
    if part and part.lstrip('!') in FITTED: module, part = '!' * part.startswith('!') + FITTED[part.lstrip('!')], None
    if module and not module.startswith('!'): when = None            # a module that stands is a fitted one
    return when, part, module


def art():
    x = ["<?xml version='1.0' encoding='utf-8'?>\n<!-- Written by Helodrace-Main/ArtSource/M8AGSLowPoly/game_export.py. Do not edit by hand. -->\n<Defs>\n  <Helodrace.LobosArsenal.Vehicles.VehicleLayerArtDef>\n    <defName>HDA_M8Art</defName>\n    <root>Vehicles/M8/Layers</root>\n"
         f"    <cellsPerPixel>{CELL}</cellsPerPixel>\n    <outlineWidth>8</outlineWidth>\n    <wreckThing>HDA_M8Wreck</wreckThing>\n    <bodies>\n"]
    place = lambda p, at, d=None: f'{p}<li>{f"<direction>{d}</direction>" if d else ""}<at>({at[0]:.5f},{at[1]:.5f})</at></li>\n'
    def body(key, group, views, parent=None, turret=None, axis=()):
        x.append(f'      <li>\n        <key>{key}</key>\n' + (f'        <parent>{parent}</parent>\n' if parent else '') + (f'        <turret>{turret}</turret>\n' if turret else '') + f'        <canvas>{C[group]}</canvas>\n' + ('        <axis>\n' + ''.join(axis) + '        </axis>\n' if axis else '') + '        <views>\n')
        for d in views:
            x.append('          <li>\n' + (f'            <direction>{d}</direction>\n' if d in DIRS else '') + '            <layers>\n')
            for q in L['views'][d]['layers']:
                if q.get('state') == 'open': continue                  # nothing in the game opens them yet
                src = os.path.join(SPRITE, q['file']); dst = os.path.join(TEX, 'Layers', q['file']); os.makedirs(os.path.dirname(dst), exist_ok=True); shutil.copyfile(src, dst); used.add(dst)
                x.append('              <li>' + ''.join(f'<{k}>{v}</{k}>' for k, v in (*((k, q[k]) for k in ('file', 'x', 'y', 'width', 'height')), *zip(('when', 'component', 'module'), condition(q)), ('recoils', 'true' if q['unit'] in MOVES else None)) if v is not None) + '</li>\n')
            x.append('            </layers>\n          </li>\n')
        x.append('        </views>\n      </li>\n')
    middle = lambda q: ((q[0] - C['hull'] / 2) * CELL, (C['hull'] / 2 - q[1]) * CELL); m = L['mg_pivot_from_turret_pivot']; z = {k: [round(c * GROWN['M8'], 5) for c in v] for k, v in L['muzzles_cells'].items() if k != 'note'}
    body('hull', 'hull', DIRS); body('turret', 'turret', ['turret'], 'hull', 'main', [place(' ' * 10, middle(L['views'][d]['turret_pivot']), d) for d in DIRS]); body('mg', 'mg', ['mg'], 'turret', 'roof', [place(' ' * 10, (m[0] * CELL, -m[1] * CELL))])
    x.append('    </bodies>\n    <points>\n')                         # keys: the turrets of M8.xml
    for key, on, at, slides in (('main', 'turret', z['main'], True), ('coax', 'turret', z['coax'], False), ('roof', 'mg', z['m2hb'], True)): x.append(f'      <li><key>{key}</key><body>{on}</body>' + '<recoils>true</recoils>' * slides + f'<places><li><at>({at[0]:.5f},{at[1]:.5f})</at></li></places></li>\n')
    x.append('    </points>\n    <wrecks>\n'); W = os.path.join(SPRITE, 'wreck'); hulks = json.load(open(os.path.join(W, 'wrecks.json')))['wrecks']; os.makedirs(os.path.join(TEX, 'Wreck'), exist_ok=True)
    for s in ('burnt', 'blown'):
        for l in ('level3', 'level1'):                                # the first one that fits is taken
            k = f'm8_{l}_{s}'; h = hulks[k]; assert h['turret_canvas'] == C['turret']
            for d in DIRS: dst = os.path.join(TEX, 'Wreck', f'{l}_{s}_{d}.png'); shutil.copyfile(os.path.join(W, f'{k}_{d}.png'), dst); used.add(dst)
            o = Image.open(os.path.join(W, k + '_turret_outline.png')).convert('RGBA'); o.alpha_composite(Image.open(os.path.join(W, k + '_turret.png')).convert('RGBA')); save(o, f'Wreck/{l}_{s}_turret.png')
            x.append(f'      <li>\n        <state>{s}</state>\n' + '        <when>level3</when>\n' * (l == 'level3') + f'        <hull>Vehicles/M8/Wreck/{l}_{s}</hull>\n        <turret>Vehicles/M8/Wreck/{l}_{s}_turret</turret>\n' + (f'        <yaw>{-h["turret_rest_degrees"]}</yaw>\n' if h['turret_rest_degrees'] else '') + '        <axis>\n' + ''.join(place(' ' * 10, middle(h['turret_pivot_pixels'][d]), d) for d in DIRS) + '        </axis>\n      </li>\n')
    x.append('    </wrecks>\n  </Helodrace.LobosArsenal.Vehicles.VehicleLayerArtDef>\n</Defs>\n'); open(os.path.join(MOD, 'Defs', 'Vehicles', 'M8Art.xml'), 'w', encoding='utf8', newline='\n').write(''.join(x))


def save(im, name): f = os.path.join(TEX, *name.split('/')); a = np.array(im); a[a[..., 3] == 0] = 0; Image.fromarray(a, 'RGBA').save(f, optimize=True); used.add(f)
def whole():
    """Pictures of the whole vehicle for menus and the building site. The gun reaches past the canvas of the hull, so they are 1600 px = 10.16 cells wide, saved at 1024."""
    sys.argv = ['', SPRITE]; import preview as V
    big = {(d, l): V.vehicle(d, l).crop((100, 100, 1700, 1700)) for d in DIRS for l in V.KIT}
    for (d, l), im in big.items(): b = im.getbbox(); assert 0 < b[0] and 0 < b[1] and b[2] < 1600 and b[3] < 1600, (d, l, b)
    for d in DIRS: save(big[d, 'level1'].resize((1024, 1024), Image.LANCZOS), f'vehicle_{d}.png')
    for l, n in (('level1', 'UI'), ('level3', 'Level3Kit')): im = big['east', l]; x0, y0, x1, y1 = im.getbbox(); r = (x1 - x0) // 2 + 6; m = ((x0 + x1) // 2, (y0 + y1) // 2); o = Image.new('RGBA', (2 * r, 2 * r)); o.paste(im, (r - m[0], r - m[1])); save(o.resize((512, 512), Image.LANCZOS), n + '.png')
    gun, body = (V.stack('turret', 'level1', only=f) for f in (lambda u: u == 'gun', lambda u: u != 'gun')); t = V.outline(gun); [t.alpha_composite(q) for q in (V.outline(body), gun, body)]; save(t.resize((1024, 1024), Image.LANCZOS), 'turret_north.png')
    g = V.stack('mg', 'level1'); t = V.outline(g); t.alpha_composite(g); save(t, 'm2hb_north.png')


if __name__ == '__main__':
    if '--modules' in sys.argv: modules(); sys.exit()
    used = set(); art(); whole(); have = {os.path.normcase(f) for f in used}; old = [os.path.join(a, q) for a, _, b in os.walk(TEX) for q in b if q.endswith('.png') and os.path.normcase(os.path.join(a, q)) not in have]
    for f in old: os.remove(f)
    print(len(used), 'pictures written,', len(old), 'older ones removed,', round(sum(os.path.getsize(f) for f in used) / 1e6, 1), 'MB')
