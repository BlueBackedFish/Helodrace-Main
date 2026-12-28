"""python sprite_sheet.py sprite_dir     Puts the sprites together the way a game would, from the files and layers.json alone, and writes the preview_*.png sheets."""
import json, os, sys
sys.dont_write_bytecode = True
from concurrent.futures import ProcessPoolExecutor
from PIL import Image
from sprite_compose import FLIP, VIEWS, save, tail
D = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else ''; GROUND = (138, 143, 128, 255)


def place(L, view, k, tag, e, size, off=(0, 0)):
    """One picture of a layer on an empty canvas, or None if it does not show in this view."""
    kit = k + tag in L['kit_places'][view]; f = os.path.join(D, *(('kits', view) if kit else ('turret',) if view == 'top' else ('hull', view)), f'{k}{tag}{e}.png')
    if not os.path.exists(f): return None
    im = Image.open(f)
    if kit: q = Image.new('RGBA', (L['turret_canvas' if view == 'top' else 'hull_canvas'],) * 2); q.paste(im, tuple(L['kit_places'][view][k + tag])); im = q
    if off == (0, 0) and im.size == size: return im
    t = Image.new('RGBA', size); t.paste(im, off); return t


KIT = lambda k: k.startswith(('arat', 'trophy', 'jammer', 'gun_m2', 'commander_shield', 'loader_shield', 'loader_mg_shield'))
def turret(L, state={}, turn={}, recoil=0, worn=()):
    """Pointing north. state: part -> '1' broken, 'open'; turn: degrees counter-clockwise for what turns by itself; worn: layers of kits."""
    C = L['turret_canvas']; out = Image.new('RGBA', (C, C))
    for e in ('_outline', ''):
        for k in L['turret_order']:
            if KIT(k) and k not in worn: continue
            im = place(L, 'top', k, tail(k, state.get(k, '0')), e, out.size); q = L['parts'].get(k, dict(offset_pixels=(0, 0))); a = turn.get('loader_mg' if k == 'loader_mg_shield' else k)
            if im is None: continue
            if a: im = im.rotate(a, Image.BICUBIC)
            t = Image.new('RGBA', out.size); t.paste(im, (round(q['offset_pixels'][0]), round(q['offset_pixels'][1]) + (recoil if k == 'gun' else 0))); out.alpha_composite(t)
    return out


def vehicle(L, d, T=None, state={}, angle=0, canvas=1536, worn=()):
    """Hull with what is on it, then the turret, on a larger canvas so that the gun fits."""
    out = Image.new('RGBA', (canvas, canvas)); m = (canvas - 1024) // 2; lost = {n for k, b in state.items() if b == '1' for n in L['removes'].get(k, ())}
    for e in ('_outline', ''):
        for k in ['hull', *L['hull_order'][d]]:
            if KIT(k) and (k not in worn or k in lost): continue
            im = place(L, d, k, tail(k, state.get(k, '00' if k.startswith('track') else '0')), e, out.size, (m, m))
            if im is not None: out.alpha_composite(im)
    if T:
        t = T.rotate(angle, Image.BICUBIC) if angle else T; t = t.transpose(FLIP[d]) if FLIP[d] is not None else t; x, y = L['turret_pivot_pixels'][d]; q = Image.new('RGBA', out.size); q.paste(t, (round(m + x - t.width / 2), round(m + y - t.height / 2))); out.alpha_composite(q)
    return out


def cell(job):
    d, st, ts, turn, angle, bare, *kit, size = job; L = json.load(open(os.path.join(D, 'layers.json'))); w = [k for k in (L['kits'][kit[0]] if kit else ()) if len(kit) < 2 or k not in kit[1]]; return vehicle(L, d, None if bare else turret(L, ts, turn, worn=w), st, angle, worn=w).resize((size, size), Image.LANCZOS)


def sheet(pool, name, rows, size=640, crop=0):
    jobs = [(d, *r, size) for r in rows for d in VIEWS]; g = Image.new('RGBA', (4 * size, len(rows) * size), GROUND)
    for i, im in enumerate(pool.map(cell, jobs)): g.alpha_composite(im, (i % 4 * size, i // 4 * size))
    save(g.convert('RGB'), os.path.join(D, name))


if __name__ == '__main__':
    tr = {f'track_{a}_{b}': '10' for a in ('left', 'right') for b in ('front', 'rear')}; both = {k: '11' for k in tr}; sk = {k.replace('track', 'skirt'): '1' for k in tr}; fit = {'engine_deck': '1', 'driver_hatch': '1', 'headlight_left': '1', 'headlight_right': '1'}
    hit = {k: '1' for k in ('gun', 'smoke_launchers', 'blowout_panels', 'gunner_sight', 'citv', 'loader_mg', 'crows')}; off = [f'arat{a}_{s}_{i:02d}' for s in ('left', 'right') for a, i in ((1, 4), (1, 5), (1, 11))] + [f'arat2_{s}_{r}_{i:02d}' for s in ('left', 'right') for r, i in (('upper', 4), ('lower', 4), ('upper', 5), ('lower', 5), ('lower', 6), ('upper', 11), ('lower', 11), ('upper', 13))] + ['arat_t_left_2', 'arat_t_right_4', 'arat_t_right_5']; up = {'commander_hatch': 'open', 'loader_hatch': 'open'}
    with ProcessPoolExecutor(8) as pool:
        for n, rows in {'preview.png': [({}, {}, {}, 0, False)], 'preview_moved.png': [({'driver_hatch': 'open'}, up, {'crows': 50, 'loader_mg': 70, 'citv': -80}, 70, False)], 'preview_hull.png': [({}, {}, {}, 0, True), ({**tr, **sk}, {}, {}, 0, True), ({**both, **sk, **fit}, {}, {}, 0, True)], 'preview_turret_damage.png': [({}, hit, {}, 0, False)],
                        'preview_kits.png': [({}, {}, {}, 0, False, n) for n in ('tusk1', 'tusk2', 'trophy', 'tusk2_trophy')], 'preview_kits_damage.png': [({'skirt_right_rear': '1', 'skirt_left_front': '1'}, {}, {}, 0, False, 'tusk2', off), ({}, {'trophy_left': '1', 'trophy_right': '1', 'gun_m2': '1'}, {}, 60, False, 'tusk1_trophy')]}.items(): sheet(pool, n, rows)
