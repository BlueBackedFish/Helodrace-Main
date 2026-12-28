"""python wreck_compose.py layer_dir out_dir     Fills and outlines of the wrecks by the rules of sprite_compose.py, sprite/wreck/wrecks.json and the preview, which is put together from those files alone.
Hull: outline and fill in one picture. Turret: outline and fill apart, to be turned about the middle of the picture."""
import json, os, sys
sys.dont_write_bytecode = True
from concurrent.futures import ProcessPoolExecutor
from PIL import Image
from sprite_compose import FLIP, VIEWS, cuts, save
HULLS, TURRETS, STATES = ('none', 'tusk1', 'tusk2'), ('none', 'tusk1', 'tusk2', 'trophy', 'tusk1_trophy'), ('burnt', 'blown')
WORN = {'none': ('none', 'none'), 'tusk1': ('tusk1', 'tusk1'), 'tusk2': ('tusk2', 'tusk2'), 'trophy': ('none', 'trophy'), 'tusk1_trophy': ('tusk1', 'tusk1_trophy'), 'tusk2_trophy': ('tusk2', 'tusk1_trophy')}


def layer(job):
    src, out, st, name, view = job; C = 1536 if view == 'top' else 1024; n = json.load(open(os.path.join(src, st, 'wreck.json')))['numbers']; fill, line = cuts(os.path.join(src, st), view, name, {('all', '0'): list(range(n))}, C, (), (46, 43, 39))['all', '0']
    x0, y0, x1, y1 = line.getbbox(); assert min(x0, y0, C - x1, C - y1) > 1, ('cut off', job, line.getbbox()); f = os.path.join(out, f'{st}_{name}' + '_' * (view != 'top') + view * (view != 'top'))
    if view == 'top': save(fill, f + '.png'); save(line, f + '_outline.png'); return [f + '.png', f + '_outline.png']
    line.alpha_composite(fill); save(line, f + '.png'); return [f + '.png']


def together(job):
    out, st, kit, d = job; L = json.load(open(os.path.join(out, 'wrecks.json')))['wrecks'][st]; h, t = WORN[kit]; g = Image.new('RGBA', (1536, 1536)); g.paste(Image.open(os.path.join(out, f'{st}_hull_{h}_{d}.png')), (256, 256)); x, y = L['turret_pivot_pixels'][d]
    for e in ('_outline', ''):
        im = Image.open(os.path.join(out, f'{st}_turret_{t}{e}.png')).rotate(L['turret_degrees'], Image.BICUBIC); im = im.transpose(FLIP[d]) if FLIP[d] is not None else im; q = Image.new('RGBA', g.size); q.paste(im, (round(256 + x - 768), round(256 + y - 768))); g.alpha_composite(q)
    return g.resize((640, 640), Image.LANCZOS)


if __name__ == '__main__':
    src, out = sys.argv[1:3]; os.makedirs(out, exist_ok=True); jobs = [(src, out, st, *r) for st in STATES for r in [('hull_' + n, v) for n in HULLS for v in VIEWS] + [('turret_' + n, 'top') for n in TURRETS]]
    with ProcessPoolExecutor(8) as pool:
        made = {os.path.basename(f) for r in pool.map(layer, jobs) for f in r}; info = {st: json.load(open(os.path.join(src, st, 'wreck.json'))) for st in STATES}
        for n in os.listdir(out):
            if n.endswith('.png') and n not in made: os.remove(os.path.join(out, n))
        json.dump(dict(pixels_per_metre=round(1024 / 8.71, 4), hull_canvas=1024, turret_canvas=1536, worn={k: dict(hull=a, turret=b) for k, (a, b) in WORN.items()}, wrecks={st: dict(turret_pivot_pixels=i['turret_pivot_pixels'], turret_degrees=i['turret_degrees']) for st, i in info.items()}), open(os.path.join(out, 'wrecks.json'), 'w'), indent=1)
        for name, rows in {'preview_wreck.png': [(s, 'none') for s in STATES], 'preview_wreck_kits.png': [(s, k) for s in STATES for k in ('tusk2', 'tusk1_trophy')]}.items():
            g = Image.new('RGBA', (2560, 640 * len(rows)), (138, 143, 128, 255))
            for i, im in enumerate(pool.map(together, [(out, *r, d) for r in rows for d in VIEWS])): g.alpha_composite(im, (i % 4 * 640, i // 4 * 640))
            save(g.convert('RGB'), os.path.join(os.path.dirname(os.path.abspath(out)), name))
    print(len(made), 'sprites')
