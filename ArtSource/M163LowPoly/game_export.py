"""python game_export.py mod_root     The pictures and numbers of the M163 in Helodrace-LobosArsenal, made of the finished pictures in sprite/ (sprite.py, wreck_sprite.py).
Writes Textures/Vehicles/M163 (Layers, Wreck, whole vehicle, turret, icons) and Defs/Vehicles/M163Art.xml, removes older pictures there, and prints the numbers that M163.xml and M163Weapons.xml repeat.
The game draws the outline itself, so the layers are fills only."""
import json, os, shutil, sys
sys.dont_write_bytecode = True
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'VehiclePipeline'))
from cell_scale import GROWN
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); SPRITE = os.path.join(HERE, 'sprite'); MOD = os.path.abspath(sys.argv[1]); TEX = os.path.join(MOD, 'Textures', 'Vehicles', 'M163'); L = json.load(open(os.path.join(SPRITE, 'layers.json')))
DIRS = ('north', 'east', 'south', 'west'); CELL = round(L['cells_per_pixel'] * GROWN['M163'], 7); C = L['canvas']; used = set()
middle = lambda q: ((q[0] - 512) * CELL, (512 - q[1]) * CELL)
place = lambda p, at, d=None: f'{p}<li>{f"<direction>{d}</direction>" if d else ""}<at>({at[0]:.5f},{at[1]:.5f})</at></li>\n'


def target(name): f = os.path.join(TEX, *name.split('/')); os.makedirs(os.path.dirname(f), exist_ok=True); used.add(f); return f
def save(im, name): a = np.array(im); a[a[..., 3] == 0] = 0; Image.fromarray(a, 'RGBA').save(target(name), optimize=True)
def spins(q): return q['unit'] == 'barrels' and q.get('state') != 'broken'


def barrels(q):
    """The barrels turn while firing, so they are a body of their own: only their small picture is made again. That body lies on the turret, and what the turret has in front of the barrels is cut out of them here."""
    cover = np.zeros((C['turret'], C['turret']))
    layers = L['views']['turret']['layers']
    for o in layers[layers.index(q) + 1:]:
        if spins(o) or o.get('state') == 'broken' or o['unit'] not in ('gun',): continue
        a = np.array(Image.open(os.path.join(SPRITE, o['file'])).convert('RGBA'))[..., 3] / 255; y = C['turret'] - o['y'] - o['height']; s = cover[y:y + o['height'], o['x']:o['x'] + o['width']]; s[:] = np.maximum(s, a)
    im = np.array(Image.open(os.path.join(SPRITE, q['file'])).convert('RGBA')); y = C['turret'] - q['y'] - q['height']; im[..., 3] = np.round(im[..., 3] * (1 - cover[y:y + q['height'], q['x']:q['x'] + q['width']])); return Image.fromarray(im, 'RGBA')


def art():
    x = ["<?xml version='1.0' encoding='utf-8'?>\n<!-- Written by Helodrace-Main/ArtSource/M163LowPoly/game_export.py. Do not edit by hand. -->\n<Defs>\n  <Helodrace.LobosArsenal.Vehicles.VehicleLayerArtDef>\n    <defName>HDA_M163Art</defName>\n    <root>Vehicles/M163/Layers</root>\n"
         f"    <cellsPerPixel>{CELL}</cellsPerPixel>\n    <outlineWidth>{L['outline_pixels']}</outlineWidth>\n    <!-- The barrels are a body of their own on the turret and share its outline. -->\n    <outlinesFirst>true</outlinesFirst>\n    <wreckThing>HDA_M163Wreck</wreckThing>\n    <bodies>\n"]
    def body(key, group, views, take, parent=None, turret=None, axis=()):
        x.append(f'      <li>\n        <key>{key}</key>\n' + (f'        <parent>{parent}</parent>\n' if parent else '') + (f'        <turret>{turret}</turret>\n' if turret else '') + f'        <canvas>{C[group]}</canvas>\n' + ('        <keep>4</keep>\n' if key == 'barrels' else '') + ('        <axis>\n' + ''.join(axis) + '        </axis>\n' if axis else '') + '        <views>\n')
        for d in views:
            x.append('          <li>\n' + (f'            <direction>{d}</direction>\n' if d in DIRS else '') + '            <layers>\n')
            for q in filter(take, L['views'][d]['layers']):
                if spins(q): save(barrels(q), 'Layers/' + q['file'])
                else: shutil.copyfile(os.path.join(SPRITE, q['file']), target('Layers/' + q['file']))
                when = 'spin' + (q.get('state') or 'spin0')[4:] if spins(q) else None
                x.append('              <li>' + ''.join(f'<{k}>{v}</{k}>' for k, v in (*((k, q[k]) for k in ('file', 'x', 'y', 'width', 'height')), ('when', when), ('component', q.get('component'))) if v is not None) + '</li>\n')
            x.append('            </layers>\n          </li>\n')
        x.append('        </views>\n      </li>\n')
    body('hull', 'hull', DIRS, lambda q: True)
    body('turret', 'turret', ['turret'], lambda q: not spins(q), 'hull', 'main', [place(' ' * 10, middle(L['views'][d]['turret_pivot']), d) for d in DIRS])
    body('barrels', 'turret', ['turret'], spins, 'turret', None, [place(' ' * 10, (0, 0))])
    x.append('    </bodies>\n    <wrecks>\n'); W = os.path.join(SPRITE, 'wreck'); hulks = json.load(open(os.path.join(W, 'wrecks.json')))['wrecks']
    for s in ('burnt', 'blown'):
        for d in DIRS: shutil.copyfile(os.path.join(W, f'm163_{s}_{d}.png'), target(f'Wreck/{s}_{d}.png'))
        o = Image.open(os.path.join(W, f'm163_{s}_turret_outline.png')).convert('RGBA'); o.alpha_composite(Image.open(os.path.join(W, f'm163_{s}_turret.png')).convert('RGBA')); save(o, f'Wreck/{s}_turret.png')
    # ammoBlown: CompM163, when the drum went off. The vehicle has no armour model, whose magazines would say "blown".
    for state, when, s in (('burnt', 'ammoBlown', 'blown'), ('burnt', None, 'burnt'), ('blown', None, 'blown')):
        h = hulks['m163_' + s]; assert h['turret_canvas'] == C['turret']
        x.append(f'      <li>\n        <state>{state}</state>\n' + (f'        <when>{when}</when>\n' if when else '') + f'        <hull>Vehicles/M163/Wreck/{s}</hull>\n        <turret>Vehicles/M163/Wreck/{s}_turret</turret>\n' + (f'        <yaw>{-h["turret_rest_degrees"]}</yaw>\n' if h['turret_rest_degrees'] else '') + '        <axis>\n' + ''.join(place(' ' * 10, middle(h['turret_pivot_pixels'][d]), d) for d in DIRS) + '        </axis>\n      </li>\n')
    x.append('    </wrecks>\n  </Helodrace.LobosArsenal.Vehicles.VehicleLayerArtDef>\n</Defs>\n'); open(os.path.join(MOD, 'Defs', 'Vehicles', 'M163Art.xml'), 'w', encoding='utf8', newline='\n').write(''.join(x))


def square(im, size): x0, y0, x1, y1 = im.getbbox(); r = max(x1 - x0, y1 - y0) // 2 + 6; o = Image.new('RGBA', (2 * r, 2 * r)); o.paste(im, (r - (x0 + x1) // 2, r - (y0 + y1) // 2)); return o.resize((size, size), Image.LANCZOS)
def whole():
    """Pictures of the whole vehicle for menus and the building site, on the hull canvas."""
    sys.argv = ['', SPRITE]; import preview as V; k = (V.W - C['hull']) // 2
    for d in DIRS:
        im = V.vehicle(d); b = im.getbbox(); assert k < b[0] and k < b[1] and b[2] < V.W - k and b[3] < V.W - k, (d, b)
        save(im.crop((k, k, V.W - k, V.W - k)), f'vehicle_{d}.png')
        if d == 'east': save(square(im, 512), 'UI.png')
    t = V.turret_only(); save(t, 'turret_north.png'); save(square(t, 256), 'TurretIcon.png')


if __name__ == '__main__':
    art(); whole(); have = {os.path.normcase(f) for f in used}; old = [os.path.join(a, q) for a, _, b in os.walk(TEX) for q in b if q.endswith('.png') and os.path.normcase(os.path.join(a, q)) not in have]
    for f in old: os.remove(f)
    print(len(used), 'pictures written,', len(old), 'older ones removed,', round(sum(os.path.getsize(f) for f in used) / 1e6, 1), 'MB')
    print('drawSize', round(C['hull'] * CELL, 4), 'muzzle right, forward', [round(q * GROWN['M163'], 5) for q in L['muzzle_cells']['m168']])
    for d in DIRS: print('renderProperties', d, '(%.4f,%.4f)' % middle(L['views'][d]['turret_pivot']))
