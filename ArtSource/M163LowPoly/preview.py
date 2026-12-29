"""python preview.py [sprite_dir]     Puts the finished pictures together from layers.json alone, the way the game would, with the outline it adds, beside the M113A3; and draws the model itself from the corners."""
import json, os, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'sprite')); GROUND = (138, 143, 128, 255); DIRS = ('north', 'east', 'south', 'west'); TURN = dict(north=0, east=-90, south=180, west=90); W = 1400
from shapes import CARRIER, load
grow = load('m113a3_compose', 'sprite_compose.py').grow
L = json.load(open(os.path.join(OUT, 'layers.json'))); C = L['canvas']['hull']; KEYS = sorted({t.lstrip('!') for v in L['views'].values() for q in v['layers'] if 'component' in q for c in q['component'].split(',') for t in c.lstrip('!').split('+')}); _im = {}


def meets(rule, broken): return all(all(k not in broken for k in t.lstrip('!').split('+')) != t.startswith('!') for t in rule.split(','))
def stack(view, broken=(), spin=0):
    o = Image.new('RGBA', (C, C))
    for q in L['views'][view]['layers']:
        s = q.get('state', '')
        if 'component' in q and not meets(q['component'], broken) or q['unit'] == 'barrels' and s != 'broken' and s != (f'spin{spin}' if spin else ''): continue
        if q['file'] not in _im: _im[q['file']] = Image.open(os.path.join(OUT, q['file'])).convert('RGBA')
        o.alpha_composite(_im[q['file']], (q['x'], C - q['y'] - q['height']))
    return o
def outlined(im, r=8):
    o = np.zeros((C, C, 4), np.uint8); o[..., 3] = grow(np.array(im.getchannel('A')) > 127, r) * 255; o = Image.fromarray(o, 'RGBA'); o.alpha_composite(im); return o
def put(base, im, x, y, turn=0):
    if turn: im = im.rotate(turn, Image.BICUBIC)
    t = Image.new('RGBA', base.size); t.paste(im, (round(x - im.width / 2), round(y - im.height / 2))); base.alpha_composite(t)
def vehicle(d, turret=0, broken=(), spin=0):
    """turret: degrees away from straight ahead, clockwise."""
    o = Image.new('RGBA', (W, W)); put(o, outlined(stack(d, broken)), W / 2, W / 2); x, y = L['views'][d]['turret_pivot']; put(o, outlined(stack('turret', broken, spin)), x + (W - C) / 2, y + (W - C) / 2, TURN[d] - turret); return o
def carrier(d):
    o = Image.new('RGBA', (W, W))
    for k in ('Hull', 'Cupola', 'M2'): put(o, Image.open(os.path.join(CARRIER, 'sprite', f'HD_M113A3_{k}_{d}.png')).convert('RGBA'), W / 2, W / 2)
    return o
def sheet(name, rows, size=.45, gap=36):
    B = [[v.getbbox() for v in row] for row in rows]; n = max(map(len, rows)); X = [(min(b[i][0] for b in B if i < len(b)) - gap, max(b[i][2] for b in B if i < len(b)) + gap) for i in range(n)]; Y = [(min(q[1] for q in b) - gap, max(q[3] for q in b) + gap) for b in B]; g = Image.new('RGBA', (sum(b - a for a, b in X), sum(b - a for a, b in Y)), GROUND); y = 0
    for row, (y0, y1) in zip(rows, Y):
        x = 0
        for v, (x0, x1) in zip(row, X): t = Image.new('RGBA', (x1 - x0, y1 - y0)); t.paste(v, (-x0, -y0)); g.alpha_composite(t, (x, y)); x += x1 - x0
        y += y1 - y0
    g.convert('RGB').resize((round(g.width * size), round(g.height * size)), Image.LANCZOS).save(os.path.join(OUT, f'preview_{name}.png'))
small = lambda v, k: v.resize((round(v.width * k), round(v.height * k)), Image.LANCZOS)
def turret_only(broken=(), spin=0): return outlined(stack('turret', broken, spin))


def corner(job):
    import parts as P, damage as D, raster as R
    broken, az, el, move = job; ps = [p for p in (D.shown(['all']) if broken else P.PARTS) if p['name'] not in P.WIRES]; out = []
    for i, p in enumerate(ps):
        m = p['mesh'].copy(); n = p['node']
        while n:
            if n in move: m.rot({'turret': 'z', 'gun': 'x', 'radar': 'x'}[n], move[n], P.NODE[n][1])
            n = P.NODE[n][0]
        out.append(dict(p, mesh=m, id=i))
    r, u, b = v = R.look(az, el); k, w, h, s = 176, 1240, 920, 2; c = np.array((0, 0, 1.35)); z, who, rgb = R.draw(R.bake(out), v, (w * s / 2 - c @ r * k * s, h * s / 2 + c @ u * k * s), k * s, w * s, h * s); on = who >= 0; edge = grow(on, 5) & ~on; im = np.where(on[..., None], rgb, GROUND[:3]).astype(np.uint8); im[edge] = 0; return Image.fromarray(im).resize((w, h), Image.LANCZOS)


SHEETS = {
    'directions': lambda: sheet('directions', [[vehicle(d) for d in DIRS], [vehicle(d, t) for d, t in zip(DIRS, (55, 140, -70, 25))]]),
    'damage': lambda: sheet('damage', [[vehicle(d, 0, KEYS) for d in DIRS], [vehicle(d, t, b) for d, t, b in zip(DIRS, (40, 0, 0, -30), (('leftTrackFront', 'rangeRadar', 'cargoHatch'), ('rightFloat', 'engine', 'rightTrackRear'), ('m168', 'frontFloat', 'leftHeadlight'), ('leftSuspension', 'gunnerSight', 'fuelLeft', 'ammoFeed')))]]),
    'turret': lambda: sheet('turret', [[turret_only(spin=s) for s in range(4)], [turret_only(b) for b in (('m168',), ('rangeRadar',), ('gunnerSight', 'ammoFeed'), KEYS)]], .75, 16),
    'next_to_m113a3': lambda: sheet('next_to_m113a3', [[f(d) for d in ('north', 'east') for f in (carrier, vehicle)]], .5),
    'game_size': lambda: sheet('game_size', [[small(f(d), k) for k in (96 / 201, 48 / 201, 24 / 201) for d in ('north', 'east') for f in (carrier, vehicle)]], 1, 10),
}
JOBS = [(False, 38, 27, {}), (False, -142, 32, {}), (False, -48, 24, {'turret': -40, 'gun': 45, 'radar': 45}), (True, 38, 27, {})]
def run(j): return SHEETS[j]() if isinstance(j, str) else corner(j)
if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(6) as pool: res = list(pool.map(run, [*JOBS, *SHEETS]))
    g = Image.new('RGB', (2480, 1840))
    for i, im in enumerate(res[:4]): g.paste(im, (i % 2 * 1240, i // 2 * 920))
    g.resize((1860, 1380), Image.LANCZOS).save(os.path.join(OUT, 'preview_model.png'))
