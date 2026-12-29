"""python game_export.py mod_root [--tiles]     The pictures and numbers of the M1A2 in Helodrace-LobosArsenal, made of the finished pictures in sprite/ (sprite_compose.py, wreck_compose.py).
Writes Textures/Vehicles/M1A2SEPv3 (Layers, Wreck, whole vehicle, icons) and Defs/Vehicles/M1A2SEPv3Art.xml, and removes older pictures there. What the vehicle can do is not touched.
The game draws the outline itself, so the layers are fills only. --tiles: only prints the reactive tiles and kit modules of M1A2SEPv3.xml with their places, for copying."""
import json, os, sys
sys.dont_write_bytecode = True; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'VehiclePipeline'))
from cell_scale import GROWN
from PIL import Image
import sprite_sheet as S
HERE = os.path.dirname(os.path.abspath(__file__)); SPRITE = S.D = os.path.join(HERE, 'sprite'); MOD = os.path.abspath(sys.argv[1]); TEX = os.path.join(MOD, 'Textures', 'Vehicles', 'M1A2SEPv3'); L = json.load(open(os.path.join(SPRITE, 'layers.json')))
DIRS = ('north', 'east', 'south', 'west'); H, T = L['hull_canvas'], L['turret_canvas']; CELL = round(L['cells_per_1024_pixels'] / 1024 * GROWN['M1A2SEPv3'], 9); PER_METRE = L['pixels_per_metre'] * CELL
OWN = {'loader_mg': 'loaderMg', 'crows': 'crows'}                    # layers that turn by themselves: turret key in M1A2SEPv3.xml
PARTS = {'engine_deck': 'engineDeck', 'driver_hatch': 'driverHatch', 'headlight_left': 'leftHeadlight', 'headlight_right': 'rightHeadlight', 'gunner_sight': 'gunnerSight', 'citv': 'commanderSight', 'smoke_launchers': 'smokeLaunchers', 'blowout_panels': 'ammo120', 'gun': 'm256', 'loader_mg': 'loaderM240', 'crows': 'crows'}
MODULES = {'gun_m2': 'gunM2', 'trophy_left': 'trophy_left', 'trophy_right': 'trophy_right'}      # come with a kit and can be shot away: modules of CompVehicleKits
HATCH = {'driver_hatch': 'driverHatchOpen', 'loader_hatch': 'loaderHatchOpen', 'commander_hatch': 'commanderHatchOpen'}      # flags of CompM1A2
SKIRT_OF = {n: k for k, v in L['removes'].items() for n in v}
used = set()
camel = lambda k: (lambda _, s, h: f'{s}Skirt{h.title()}')(*k.split('_'))
def save(im, name): f = os.path.join(TEX, *name.split('/')); os.makedirs(os.path.dirname(f), exist_ok=True); a = np.array(im); a[a[..., 3] == 0] = 0; Image.fromarray(a, 'RGBA').save(f, optimize=True); used.add(f)


def conditions(k):
    """[(picture tail, when, component, module)] of a layer: what the game asks before it draws it (VehicleLayerArt.cs)."""
    if k == 'hull' or k == 'turret': return [('', None, None, None)]
    if k.startswith('track_'):
        _, s, h = k.split('_'); t, u = f'{s}Track{h.title()}', f'{s}Suspension'
        return [('', None, f'{t},{u}', None), ('_broken', None, f'!{t},{u}', None), ('_suspension', None, f'{t},!{u}', None), ('_broken_suspension', None, f'!{t},!{u}', None)]
    if k.startswith('skirt_'): return [('', None, camel(k), None), ('_broken', None, '!' + camel(k), None)]
    if k in MODULES: w = 'tusk1' if k == 'gun_m2' else 'trophy'; return [('', None, None, MODULES[k]), ('_broken', w, None, '!' + MODULES[k])]
    if S.KIT(k):
        tile = k[-1].isdigit()                                      # a tile that stands is a fitted one; rails and frames follow the kit
        when = None if tile else 'tusk2,!trophy' if k.startswith('arat_t') else 'tusk2' if k.startswith(('arat2', 'jammer')) else 'tusk1'
        return [('', when, camel(SKIRT_OF[k]) if k in SKIRT_OF else None, k if tile else None)]
    if k == 'driver_hatch': return [('', '!' + HATCH[k], PARTS[k], None), ('_open', HATCH[k], PARTS[k], None), ('_broken', None, '!' + PARTS[k], None)]
    if k in HATCH: return [('', '!' + HATCH[k], None, None), ('_open', HATCH[k], None, None)]
    return [('', None, PARTS[k], None), ('_broken', None, '!' + PARTS[k], None)]


def layers(view, order, size, shift=lambda k: (0, 0)):
    """XML of one view, back to front. Pictures are cropped; x and y are the lower left corner counted from the lower left."""
    x = []
    for k in order:
        for tail, when, part, module in conditions(k):
            im = S.place(L, 'top' if view == 'top' else view, k, tail, '', (size, size), tuple(round(v) for v in shift(k)))
            if im is None or not (b := im.getbbox()): continue          # hidden in this view
            f = ('turret' if view == 'top' else f'hull/{view}') + f'/{k}{tail}.png'; save(im.crop(b), 'Layers/' + f)
            x.append('              <li>' + ''.join(f'<{n}>{v}</{n}>' for n, v in (('file', f), ('x', b[0]), ('y', size - b[3]), ('width', b[2] - b[0]), ('height', b[3] - b[1]), ('when', when), ('component', part), ('module', module), ('recoils', 'true' if k == 'gun' else None)) if v is not None) + '</li>\n')
    return ''.join(x)


def art():
    place = lambda p, at, d=None: f'{p}<li>{f"<direction>{d}</direction>" if d else ""}<at>({at[0]:.5f},{at[1]:.5f})</at></li>\n'
    middle = lambda q: ((q[0] - H / 2) * CELL, (H / 2 - q[1]) * CELL); on = lambda k: (L['parts'][k]['offset_pixels'][0] * CELL, -L['parts'][k]['offset_pixels'][1] * CELL)
    x = ["<?xml version='1.0' encoding='utf-8'?>\n<!-- Written by Helodrace-Main/ArtSource/M1A2SEPv3LowPoly/game_export.py. Do not edit by hand. -->\n<Defs>\n  <Helodrace.LobosArsenal.Vehicles.VehicleLayerArtDef>\n    <defName>HDA_M1A2SEPv3Art</defName>\n    <root>Vehicles/M1A2SEPv3/Layers</root>\n"
         f"    <cellsPerPixel>{CELL}</cellsPerPixel>\n    <outlineWidth>8</outlineWidth>\n    <outlinesFirst>true</outlinesFirst>\n    <wreckThing>HDA_M1A2SEPv3Wreck</wreckThing>\n    <bodies>\n"]
    def body(key, canvas, views, parent=None, turret=None, axis=()):
        x.append(f'      <li>\n        <key>{key}</key>\n' + (f'        <parent>{parent}</parent>\n' if parent else '') + (f'        <turret>{turret}</turret>\n' if turret else '') + f'        <canvas>{canvas}</canvas>\n' + ('        <axis>\n' + ''.join(axis) + '        </axis>\n' if axis else '') + '        <views>\n')
        for d, text in views: x.append('          <li>\n' + (f'            <direction>{d}</direction>\n' if d else '') + '            <layers>\n' + text + '            </layers>\n          </li>\n')
        x.append('        </views>\n      </li>\n')
    body('hull', H, [(d, layers(d, ['hull', *L['hull_order'][d]], H)) for d in DIRS])
    own = [k for k in L['turret_order'] if k.startswith('loader_mg') or k == 'crows']
    body('turret', T, [(None, layers('top', [k for k in L['turret_order'] if k not in own], T, lambda k: L['parts'].get(k, {}).get('offset_pixels', (0, 0))))], 'hull', 'main', [place(' ' * 10, middle(L['turret_pivot_pixels'][d]), d) for d in DIRS])
    for k, key in OWN.items(): body(k, T, [(None, layers('top', [q for q in own if q.startswith(k)], T))], 'turret', key, [place(' ' * 10, on(k))])
    x.append('    </bodies>\n    <points>\n')                         # launchers of the active protection; the guns fire from projectileOffset of their turret defs
    for s, q in centres(('trophy_left', 'trophy_right')).items(): x.append(f'      <li><key>{s}</key><body>turret</body><places><li><at>({q[0]:.5f},{q[2]:.5f})</at></li></places></li>\n')
    x.append('    </points>\n    <wrecks>\n'); W = os.path.join(SPRITE, 'wreck'); J = json.load(open(os.path.join(W, 'wrecks.json')))
    for s in ('burnt', 'blown'):
        h = J['wrecks'][s]; axis = ''.join(place(' ' * 10, middle(h['turret_pivot_pixels'][d]), d) for d in DIRS)
        for n in {v['hull'] for v in J['worn'].values()}:
            for d in DIRS: save(Image.open(os.path.join(W, f'{s}_hull_{n}_{d}.png')).convert('RGBA'), f'Wreck/{s}_hull_{n}_{d}.png')
        for n in {v['turret'] for v in J['worn'].values()}: o = Image.open(os.path.join(W, f'{s}_turret_{n}_outline.png')).convert('RGBA'); o.alpha_composite(Image.open(os.path.join(W, f'{s}_turret_{n}.png')).convert('RGBA')); save(o, f'Wreck/{s}_turret_{n}.png')
        for worn, when in (('tusk2_trophy', 'tusk2,trophy'), ('tusk1_trophy', 'tusk1,trophy'), ('trophy', 'trophy'), ('tusk2', 'tusk2'), ('tusk1', 'tusk1'), ('none', None)):      # the first one that fits is taken
            v = J['worn'][worn]; x.append(f'      <li>\n        <state>{s}</state>\n' + (f'        <when>{when}</when>\n' if when else '') + f'        <hull>Vehicles/M1A2SEPv3/Wreck/{s}_hull_{v["hull"]}</hull>\n        <turret>Vehicles/M1A2SEPv3/Wreck/{s}_turret_{v["turret"]}</turret>\n' + (f'        <yaw>{-h["turret_degrees"]}</yaw>\n' if s == 'blown' else '') + f'        <axis>\n{axis}        </axis>\n      </li>\n')
    x.append('    </wrecks>\n  </Helodrace.LobosArsenal.Vehicles.VehicleLayerArtDef>\n</Defs>\n'); open(os.path.join(MOD, 'Defs', 'Vehicles', 'M1A2SEPv3Art.xml'), 'w', encoding='utf8', newline='\n').write(''.join(x))


def centres(names):
    """Middle of the meshes of a layer in cells: right, up, forward from the middle of the vehicle, or from the turret's axis (up from the ground)."""
    import parts as P, parts_kits as K
    D = {q['name']: q for q in P.PARTS}; axis = P.PIVOT['turret'][0][1]; mid = axis - (L['turret_pivot_pixels']['east'][0] - H / 2) * CELL / PER_METRE; out = {}
    for n in names:
        _, view, ps, _ = K.KIT_LAYERS[n]; V = np.concatenate([np.array(D[p]['mesh'].V) for p in ps]); c = (V.min(0) + V.max(0)) / 2; out[n] = (c[0] * PER_METRE, c[2] * PER_METRE, (c[1] - (axis if view == 'top' else mid)) * PER_METRE)
    return out


def tiles():
    p = ' ' * 14
    for kit in ('arat1', 'arat2', 'arat_t'):
        names = [k for k in L['kits']['tusk2'] if k.startswith(kit + '_') and k[-1].isdigit()]; at = centres(names); print(f'            <!-- {kit}: {len(names)} -->')
        for n in names:
            q = at[n]; side = 1 if q[0] > 0 else -1; behind = 'arat1_' + n.split('_')[1] + '_' + n[-2:] if kit == 'arat2' else None
            print(f'{p}<li><id>{n}</id><at>({q[0]:.2f},{q[1]:.2f},{q[2]:.2f})</at><normal>({side},0,0)</normal>' + ('<turret>true</turret>' if kit == 'arat_t' else f'<mountedOn>{camel(SKIRT_OF[n])}</mountedOn>') + (f'<behind>{behind}</behind>' if behind else '') + '</li>')
    for n, q in centres(('gun_m2', 'trophy_left', 'trophy_right')).items(): print(f'{p}{n} at {q}')


def whole():
    """Pictures for menus and the building site: the hull, and each weapon on its own, which the game puts on the hull by renderProperties. Icons show the vehicle from the east."""
    for d in DIRS: save(S.vehicle(L, d, None, canvas=H), f'vehicle_{d}.png')
    def alone(ks):
        out = Image.new('RGBA', (T, T))
        for e in ('_outline', ''):
            for k in ks: out.alpha_composite(S.place(L, 'top', k, '', e, (T, T), tuple(round(v) for v in L['parts'].get(k, {}).get('offset_pixels', (0, 0)))))
        return out
    save(alone([k for k in L['turret_order'] if not S.KIT(k) and k not in OWN]), 'turret_north.png'); m = T // 2 - 256
    # What turns by itself is drawn round its own axis, so its place on the turret is taken out again.
    for k in OWN:
        o = Image.new('RGBA', (T, T)); [o.alpha_composite(S.place(L, 'top', k, '', e, (T, T))) for e in ('_outline', '')]; b = o.getbbox(); assert min(b) >= m and max(b) <= T - m, (k, b); save(o.crop((m, m, T - m, T - m)), f'{k}_north.png')
    for kit, name in ((None, 'UI'), ('tusk1', 'TUSK1Kit'), ('tusk2', 'TUSK2Kit'), ('trophy', 'TrophyKit')):
        w = L['kits'][kit] if kit else (); im = S.vehicle(L, 'east', S.turret(L, worn=w), canvas=1800, worn=w); b = im.getbbox(); assert 0 < min(b) and max(b) < 1800, b
        r = max(b[2] - b[0], b[3] - b[1]) // 2 + 6; m_ = (b[0] + b[2]) // 2, (b[1] + b[3]) // 2; o = Image.new('RGBA', (2 * r, 2 * r)); o.paste(im, (r - m_[0], r - m_[1])); save(o.resize((512, 512), Image.LANCZOS), name + '.png')


def properties():
    """renderProperties and projectileOffset of the turrets, for copying."""
    print('main', [(d, round((L['turret_pivot_pixels'][d][0] - H / 2) * CELL, 4), round((H / 2 - L['turret_pivot_pixels'][d][1]) * CELL, 4)) for d in DIRS])
    for k in OWN: a, b = L['parts'][k]['offset_pixels']; a, b = a * CELL, -b * CELL; print(k, 'north (%.4f,%.4f) east (%.4f,%.4f) south (%.4f,%.4f) west (%.4f,%.4f)' % (a, b, b, -a, -a, -b, -b, a))


if __name__ == '__main__':
    if '--tiles' in sys.argv: tiles(); properties(); sys.exit()
    art(); whole(); have = {os.path.normcase(f) for f in used}; old = [os.path.join(a, q) for a, _, b in os.walk(TEX) for q in b if q.endswith('.png') and os.path.normcase(os.path.join(a, q)) not in have]
    for f in old: os.remove(f)
    print(len(used), 'pictures written,', len(old), 'older ones removed,', round(sum(os.path.getsize(f) for f in used) / 1e6, 1), 'MB')
