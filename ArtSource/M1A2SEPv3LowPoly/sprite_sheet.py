"""python sprite_sheet.py sprite_dir     Puts the sprites together the way a game would, from the files and layers.json alone, and writes the preview_*.png sheets."""
import json, os, sys
sys.dont_write_bytecode = True
from concurrent.futures import ProcessPoolExecutor
from PIL import Image
from sprite_compose import FLIP, VIEWS, save, tail
D = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else ''; GROUND = (138, 143, 128, 255)


def turret(L, state={}, turn={}, recoil=0):
    """Pointing north. state: part -> '1' broken, 'open'; turn: degrees counter-clockwise for what turns by itself."""
    C = L['turret_canvas']; out = Image.new('RGBA', (C, C))
    for e in ('_outline', ''):
        for k in L['turret_order']:
            f = os.path.join(D, 'turret', f'{k}{tail(k, state.get(k, "0"))}{e}.png'); q = L['parts'].get(k, dict(offset_pixels=(0, 0))); im = Image.open(f)
            if turn.get(k): im = im.rotate(turn[k], Image.BICUBIC)
            t = Image.new('RGBA', out.size); t.paste(im, (round(q['offset_pixels'][0]), round(q['offset_pixels'][1]) + (recoil if k == 'gun' else 0))); out.alpha_composite(t)
    return out


def vehicle(L, d, T=None, state={}, angle=0, canvas=1536):
    """Hull with what is on it, then the turret, on a larger canvas so that the gun fits."""
    out = Image.new('RGBA', (canvas, canvas)); m = (canvas - 1024) // 2; F = os.path.join(D, 'hull', d)
    for e in ('_outline', ''):
        for k in ['hull', *L['hull_order'][d]]:
            f = os.path.join(F, f'{k}{tail(k, state.get(k, "00" if k.startswith("track") else "0"))}{e}.png')
            if os.path.exists(f): out.alpha_composite(Image.open(f), (m, m))
    if T:
        t = T.rotate(angle, Image.BICUBIC) if angle else T; t = t.transpose(FLIP[d]) if FLIP[d] is not None else t; x, y = L['turret_pivot_pixels'][d]; q = Image.new('RGBA', out.size); q.paste(t, (round(m + x - t.width / 2), round(m + y - t.height / 2))); out.alpha_composite(q)
    return out


def cell(job):
    d, st, ts, turn, angle, bare, size = job; L = json.load(open(os.path.join(D, 'layers.json'))); return vehicle(L, d, None if bare else turret(L, ts, turn), st, angle).resize((size, size), Image.LANCZOS)


def sheet(pool, name, rows, size=640, crop=0):
    jobs = [(d, *r, size) for r in rows for d in VIEWS]; g = Image.new('RGBA', (4 * size, len(rows) * size), GROUND)
    for i, im in enumerate(pool.map(cell, jobs)): g.alpha_composite(im, (i % 4 * size, i // 4 * size))
    save(g.convert('RGB'), os.path.join(D, name))


if __name__ == '__main__':
    tr = {f'track_{a}_{b}': '10' for a in ('left', 'right') for b in ('front', 'rear')}; both = {k: '11' for k in tr}; sk = {k.replace('track', 'skirt'): '1' for k in tr}; fit = {'engine_deck': '1', 'driver_hatch': '1', 'headlight_left': '1', 'headlight_right': '1'}
    hit = {k: '1' for k in ('gun', 'smoke_launchers', 'blowout_panels', 'gunner_sight', 'citv', 'loader_mg', 'crows')}; up = {'commander_hatch': 'open', 'loader_hatch': 'open'}
    with ProcessPoolExecutor(8) as pool:
        for n, rows in {'preview.png': [({}, {}, {}, 0, False)], 'preview_moved.png': [({'driver_hatch': 'open'}, up, {'crows': 50, 'loader_mg': 70, 'citv': -80}, 70, False)], 'preview_hull.png': [({}, {}, {}, 0, True), ({**tr, **sk}, {}, {}, 0, True), ({**both, **sk, **fit}, {}, {}, 0, True)], 'preview_turret_damage.png': [({}, hit, {}, 0, False)]}.items(): sheet(pool, n, rows)
