"""python wreck_compose.py layer_root out_dir     Outlines and lines of sprite_compose.py on the wrecks of both variants (layer_root/<prefix>_<state>), and previews.
Per wreck: the hull in four directions, the turret as fill and outline to be turned about the middle of its picture, and wrecks.json."""
import json, os, sys
sys.dont_write_bytecode = True
ROOT, OUT = sys.argv[1:3]; WRECKS = [f'{p}_{s}' for p in ('m2a4', 'm2a4_full') for s in ('burnt', 'blown')]
from PIL import Image


def work(job):
    w, name = job; sys.argv = ['', os.path.join(ROOT, w), OUT, w]
    import sprite_compose as S
    S.SRC = os.path.join(ROOT, w); S.IN_PIECES = False; S.FLOOR = (46, 43, 39); S.SAME = json.load(open(os.path.join(S.SRC, 'layers.json')))['same_ids']; return S.layer(name)


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    D = ('north', 'east', 'south', 'west'); jobs = [(w, n) for w in WRECKS for n in ('turret', *('hull_' + d for d in D))]; os.makedirs(OUT, exist_ok=True)
    with ProcessPoolExecutor(4) as pool: R = dict(zip(jobs, pool.map(work, jobs)))
    sys.argv = ['', os.path.join(ROOT, WRECKS[0]), OUT, 'm2a4']; import sprite_compose as S
    C = S.C; info = {}; HEAD = {'north': 0, 'east': -90, 'south': 180, 'west': 90}
    for p in ('m2a4', 'm2a4_full'):
        sheet = Image.new('RGBA', (2 * C, C), (138, 143, 128, 255))
        for r, s in enumerate(('burnt', 'blown')):
            w = f'{p}_{s}'; L = json.load(open(os.path.join(ROOT, w, 'layers.json'))); fill, line = R[w, 'turret']; x0, y0, x1, y1 = line.getbbox(); half = max(C / 2 - x0, C / 2 - y0, x1 - C / 2, y1 - C / 2); c = next(k for k in (256, 512, 1024) if k / 2 >= half + 2); box = ((C - c) // 2,) * 2 + ((C + c) // 2,) * 2
            S.save(fill.crop(box), os.path.join(OUT, w + '_turret.png')); S.save(line.crop(box), os.path.join(OUT, w + '_turret_outline.png')); info[w] = dict(turret_pivot_pixels=L['turret_pivot_pixels'], turret_rest_degrees=L['rest_degrees'], turret_canvas=c)
            for n, d in enumerate(D):
                h = R[w, 'hull_' + d][0]; b = h.getbbox(); assert min(b[0], b[1], C - b[2], C - b[3]) > 1, ('cut off', w, d, b); S.save(h, os.path.join(OUT, f'{w}_{d}.png')); f = h.copy()
                for q in (line, fill): S.put(f, q, *L['turret_pivot_pixels'][d], HEAD[d] + L['rest_degrees'])
                f.save(os.path.join(ROOT, f'{w}_{d}.png')); sheet.alpha_composite(f.resize((C // 2, C // 2), Image.LANCZOS), (n * C // 2, r * C // 2))
        S.save(sheet.convert('RGB'), os.path.join(OUT, f'preview_{p}_wreck.png'))
    json.dump(dict(canvas=C, units=L['units'], elevation=L['elevation'], wrecks=info), open(os.path.join(OUT, 'wrecks.json'), 'w'), indent=1)
