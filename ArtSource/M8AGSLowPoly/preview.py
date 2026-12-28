"""python preview.py sprite_dir [m2a4_dir]     Puts the finished pictures together from layers.json alone, the way the game would, with the outline it adds.
m2a4_dir: Textures/Vehicles/M2A4 of Helodrace-LobosArsenal, for the size comparison."""
import json, math, os, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
from sprite import grow
OUT = os.path.abspath(sys.argv[1]); L = json.load(open(os.path.join(OUT, 'layers.json'))); C, TC, MC = (L['canvas'][k] for k in ('hull', 'turret', 'mg')); DIRS = ('north', 'east', 'south', 'west'); TURN = dict(north=0, east=-90, south=180, west=90); GROUND = (138, 143, 128, 255); _im = {}
KIT = {'level1': (), 'level2': ('l2',), 'level3': ('l2', 'l3')}


def meets(rule, broken): return all(all(k not in broken for k in t.lstrip('!').split('+')) != t.startswith('!') for t in rule.split(',')) if rule else True
def stack(view, level, broken=(), lost=(), opened=(), only=lambda u: True):
    """The layers of a view that this vehicle shows, laid over each other."""
    n = {'turret': TC, 'mg': MC}.get(view, C); o = Image.new('RGBA', (n, n)); kits = KIT[level]
    for q in L['views'][view]['layers']:
        u, s = q['unit'], q.get('state')
        if not only(u) or q.get('kit') and q['kit'] not in kits or q.get('instead_of_kit') in kits or u in lost: continue
        if (s == 'open') != (u in opened) and u in ('loader_hatch', 'gunner_hatch', 'commander_hatch') and s != 'broken' or not meets(q.get('component'), broken) or s == 'broken' and 'component' not in q: continue
        if q['file'] not in _im: _im[q['file']] = Image.open(os.path.join(OUT, q['file'])).convert('RGBA')
        o.alpha_composite(_im[q['file']], (q['x'], n - q['y'] - q['height']))
    return o
def outline(im, r=8):
    a = np.array(im.getchannel('A')) > 127; q = grow(a, r) | grow(a, r - .5); o = np.zeros((*a.shape, 4), np.uint8); o[..., 3] = q * 255; return Image.fromarray(o, 'RGBA')
def put(base, im, x, y, turn=0):
    if turn: im = im.rotate(turn, Image.BICUBIC)
    t = Image.new('RGBA', base.size); t.paste(im, (round(x - im.width / 2), round(y - im.height / 2))); base.alpha_composite(t)
def vehicle(d, level, turret=0, mg=0, recoil=0, broken=(), lost=(), opened=()):
    """turret, mg: degrees away from straight ahead, clockwise."""
    k = dict(broken=set(broken), lost=lost, opened=opened); t = Image.new('RGBA', (TC, TC)); gun = stack('turret', level, only=lambda u: u == 'gun', **k); body = stack('turret', level, only=lambda u: u != 'gun', **k); roof = stack('mg', level, **k); ox, oy = L['mg_pivot_from_turret_pivot']
    put(t, outline(gun), TC / 2, TC / 2 + recoil); put(t, outline(body), TC / 2, TC / 2); put(t, outline(roof), TC / 2 + ox, TC / 2 + oy, -mg); put(t, gun, TC / 2, TC / 2 + recoil); put(t, body, TC / 2, TC / 2); put(t, roof, TC / 2 + ox, TC / 2 + oy, -mg)
    W = 1800; hull = stack(d, level, **k); o = Image.new('RGBA', (W, W)); put(o, outline(hull), W / 2, W / 2); put(o, hull, W / 2, W / 2); x, y = L['views'][d]['turret_pivot']; put(o, t, x + (W - C) / 2, y + (W - C) / 2, TURN[d] - turret); return o
def sheet(name, rows, size=.42, gap=60):
    """rows: lists of finished vehicles; every column and row as wide as what stands in it, all to one scale."""
    B = [[v.getbbox() for v in row] for row in rows]; n = max(map(len, rows)); X = [(min(b[i][0] for b in B if i < len(b)) - gap, max(b[i][2] for b in B if i < len(b)) + gap) for i in range(n)]; Y = [(min(q[1] for q in b) - gap, max(q[3] for q in b) + gap) for b in B]
    g = Image.new('RGBA', (sum(b - a for a, b in X), sum(b - a for a, b in Y)), GROUND); y = 0
    for row, (y0, y1) in zip(rows, Y):
        x = 0
        for v, (x0, x1) in zip(row, X): t = Image.new('RGBA', (x1 - x0, y1 - y0)); t.paste(v, (-x0, -y0)); g.alpha_composite(t, (x, y)); x += x1 - x0
        y += y1 - y0
    g = g.convert('RGB').resize((round(g.width * size), round(g.height * size)), Image.LANCZOS); g.save(os.path.join(OUT, f'preview_{name}.png')); return g
KEYS = sorted({t.lstrip('!') for v in L['views'].values() for q in v['layers'] if 'component' in q for c in q['component'].split(',') for t in c.lstrip('!').split('+')}); MODULES = sorted({q['module'] for v in L['views'].values() for q in v['layers'] if 'module' in q})


def main(m2a4=None):
    sheet('levels', [[vehicle(d, l) for d in DIRS] for l in KIT])
    sheet('damage', [[vehicle(d, 'level1', turret=70, broken=KEYS) for d in DIRS], [vehicle(d, 'level3', broken=[k for k in KEYS if 'Track' in k or 'Skirt' in k or 'Headlight' in k]) for d in DIRS], [vehicle(d, 'level3', turret=-50, broken=[*KEYS[::2]], lost=MODULES[::3]) for d in DIRS]])
    sheet('moved', [[vehicle(d, 'level1', turret=t, mg=m, recoil=c, opened=('loader_hatch', 'gunner_hatch', 'commander_hatch')) for d, t, m, c in (('north', 35, -80, 40), ('east', 180, 60, 0), ('south', -60, 150, 0), ('west', 90, 0, 40))]])
    small = lambda v, k: v.resize((round(v.width * k), round(v.height * k)), Image.LANCZOS)
    sheet('game_size', [[small(vehicle(d, l), k) for k in (.25, .125, .0625) for d in ('north', 'east')] for l in KIT], 1, 12)      # 256, 128 and 64 pixels to 6.5 cells
    if m2a4:
        def other(d): b = Image.open(os.path.join(m2a4, f'vehicle_{d}.png')).convert('RGBA'); assert b.size == (C, C); o = Image.new('RGBA', (1800, 1800)); put(o, b, 900, 900); return o
        sheet('next_to_m2a4', [[f(d) for f in (other, lambda d: vehicle(d, 'level1'), lambda d: vehicle(d, 'level3'))] for d in ('north', 'east')], .5)
if __name__ == '__main__': main(*sys.argv[2:3])
