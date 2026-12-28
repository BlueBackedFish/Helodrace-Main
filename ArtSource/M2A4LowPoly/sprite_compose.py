"""python sprite_compose.py layer_dir out_dir prefix     Black outline per layer (2 px at 256), thin lines between parts, 1024 px PNGs
and one composed preview per direction. The turret and each part that moves on it are single images turned about their pivots, never mirrored;
parts/ holds them as fill and outline, all outlines to be drawn under all fills. tracks/, skirts/, engine/ and fittings/ hold what the game can break on the
hull in the same way, brat/ each reactive armour module as a fill cut out of the canvas."""
import json, math, os, sys, time
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import style
SRC, OUT, PRE = sys.argv[1:4]; FLOOR = (113, 105, 92) if 'tan' in os.path.basename(os.path.normpath(OUT)) else (49, 55, 51); os.makedirs(OUT, exist_ok=True); L = json.load(open(os.path.join(SRC, 'layers.json'))); C = L['canvas']; SAME = L.pop('same_ids', [])      # groups of parts that count as one surface: no line where they meet
EDGE, LINE, SHADE, RIM = 16, 3, .74, .6       # at 2048
IN_PIECES = 'pictures' in L                      # a wreck's hull is one picture, outline included

LEVEL = np.full(256, -9999)                     # value of a channel in the id picture (sRGB) -> digit of the part number, base 16
for _k in range(16): _v = round(255 * (1.055 * ((_k + 1) / 17) ** (1 / 2.4) - .055)); LEVEL[_v - 1:_v + 2] = _k


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, np.minimum(x + k + 1, w)] - c[:, np.maximum(x - k, 0)] > 0
        o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


def holes(solid):
    """Transparent pixels closed in by the layer; gaps up to 12 px wide count as closed, so slits inside the layer are holes too."""
    h, w = solid.shape; free = np.pad(~grow(solid, 6)[::4, ::4], 1, constant_values=True); sea = np.zeros_like(free); sea[0] = True; n = 0
    while sea.sum() != n:                                                  # flood in from the border
        n = sea.sum()
        for _ in range(32): s = sea.copy(); s[1:] |= sea[:-1]; s[:-1] |= sea[1:]; s[:, 1:] |= sea[:, :-1]; s[:, :-1] |= sea[:, 1:]; sea = s & free
    return ~solid & ~grow(sea[1:-1, 1:-1].repeat(4, 0).repeat(4, 1), 14)


def shrink(a):
    """Half size. Premultiplied, so transparent pixels do not darken the edge."""
    a = a.astype(np.float32); a[..., :3] *= a[..., 3:] / 255; h, w = a.shape[:2]
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((w // 2, h // 2), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al; return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')


def numbers(path):
    """Number of the part at each pixel of an id picture, -1 where there is none."""
    q = np.array(Image.open(path).convert('RGBA')); return np.where(q[..., 3] < 128, -1, LEVEL[q[..., 0]] + 16 * LEVEL[q[..., 1]] + 256 * LEVEL[q[..., 2]])


def layer(name, only=None):
    """Fill, and the black outline that belongs under every fill, each on the whole canvas. The rim of the fill is a little darker, so it parts from what it lies on."""
    r = cuts(name, {0: only})[0]
    if r is None: return None
    out = []
    for i in r[:2]:
        o = Image.new('RGBA', (C, C)) if i else None
        if i: o.paste(i, r[2])
        out.append(o)
    return tuple(out)


def cuts(name, wanted):
    """The same for several parts of one picture, cut out: {key: numbers of the parts to keep, where they are visible, or None for all} -> {key: (fill, outline, corner) or None}."""
    P0 = np.array(Image.open(os.path.join(SRC, name + '_paint.png')).convert('RGBA')); part = numbers(os.path.join(SRC, name + '_id.png')); out = {}; keys = part.copy()
    for n, g in enumerate(SAME): keys[np.isin(part, g)] = 9000 + n
    for key, only in wanted.items():
        mine = np.isin(part, only) if only is not None else P0[..., 3] > 0
        if not mine.any(): out[key] = None; continue
        ys, xs = np.nonzero(mine.any(1))[0], np.nonzero(mine.any(0))[0]; m = 2 * EDGE; x0, y0 = max(0, xs[0] - m) // 4 * 4, max(0, ys[0] - m) // 4 * 4; x1, y1 = min(2 * C, (xs[-1] + m) // 4 * 4 + 4), min(2 * C, (ys[-1] + m) // 4 * 4 + 4)
        cut = np.s_[y0:y1, x0:x1]; p = P0[cut].astype(np.float32); k = keys[cut]; mine = mine[cut]; b = np.zeros(k.shape, bool); on = k >= 0; at = (int(x0) // 2, int(y0) // 2)
        b[:, 1:] |= (k[:, 1:] != k[:, :-1]) & on[:, 1:] & on[:, :-1]; b[1:] |= (k[1:] != k[:-1]) & on[1:] & on[:-1]
        if name == 'tow_deployed' and FLOOR[0] > 100:                  # swung up: old walls are roofs now, the bevels above and below the bulge are alike, old roofs are walls
            T = np.array(style.TAN, np.float32); d = np.abs(p[..., None, :3] - T).max(-1); q = d.argmin(-1); up = np.array([3, 4, 5, 6, 8, 8, 9, 5, 8, 6]); p[..., :3] = np.where((d.min(-1) < 4)[..., None], T[up[q]], p[..., :3])
        p[..., :3][grow(b, LINE / 2)] *= SHADE
        if only is not None: p[~mine] = 0
        solid = p[..., 3] > 127
        if name == 'turret': hole = holes(solid); p[hole] = (*FLOOR, 255); solid |= hole          # the open bustle basket gets a floor, not a black outline
        if not name.startswith(('hull', 'gear', 'skirt', 'engine', 'fit', 'raised', 'tile')): p[..., :3][solid & grow(~solid, LINE)] *= RIM
        o = np.zeros_like(p); o[..., 3] = grow(solid, EDGE) * 255.
        if name.startswith('hull') and not IN_PIECES: a = p[..., 3:] / 255; o[..., :3] = p[..., :3] * a; o[..., 3] = np.maximum(p[..., 3], o[..., 3]); out[key] = shrink(o), None, at
        else: out[key] = shrink(p), shrink(o), at
    return out


def put(base, img, x, y, turn=0):
    """Paste img, turned counter-clockwise about its middle, with its middle at (x, y)."""
    if turn: img = img.rotate(turn, Image.BICUBIC)
    t = Image.new('RGBA', base.size); t.paste(img, (round(x - img.width / 2), round(y - img.height / 2))); base.alpha_composite(t)


def build(T, tow='tow_stowed', recoil=0, turn={}, broken=()):
    """The turret pointing north: every outline first, then the fills, gun lowest. turn: degrees from north, counter-clockwise. broken: parts to show shot up."""
    out = Image.new('RGBA', (C, C)); names = [n + '_broken' if n in broken else n for n in ('gun', 'turret', 'smoke_launchers', 'gunner_sight', 'tow' if 'tow' in broken else tow, 'ifl_launcher_r', 'ifl_launcher_l', 'civ') if n in T or n == 'tow']
    for kind in (1, 0):
        for n in names:
            q = L['parts'].get(n, dict(offset_pixels=(0, 0), rest_degrees=0)); put(out, T[n][kind], C / 2 + q['offset_pixels'][0], C / 2 + q['offset_pixels'][1] + (recoil if n.startswith('gun') and 'sight' not in n else 0), turn.get(n.replace('_broken', ''), q['rest_degrees']))
    return out


def save(img, path):
    """Windows sometimes holds a fresh PNG for a moment (preview, virus scan): try again."""
    for i in range(6):
        try: return img.save(path)
        except OSError:
            if i == 5: raise
            time.sleep(2)


DIRS = {'north': None, 'east': Image.ROTATE_270, 'south': Image.ROTATE_180, 'west': Image.ROTATE_90}
HALVES = [f'{a}_{b}' for a in ('left', 'right') for b in ('front', 'rear')]; LIGHTS = ['brat_headlight_left', 'brat_headlight_right'] if PRE.endswith('_full') else ['headlight_left', 'headlight_right']
def on_hull(t, d, broken=(), opened=(), lost=()):
    """Every outline, then the hull, what is on it in the order of layers.json, and the turret. broken: names like track_left_front, skirt_right_rear, suspension_left_front,
    engine, ramp; opened: ramp, roof_hatch; lost: reactive armour modules. A broken skirt takes its modules along, a lost module the headlight on it."""
    f = Image.new('RGBA', (C, C)); gone = set(lost) | {n for k in broken for n in L['removes'].get(k, ())}; broken = {*broken, *(L['breaks'][n] for n in gone if n in L['breaks'])}; b = lambda n: str(int(n in broken)); k = [(H[d][0], H[d][1], (0, 0))]
    for n in L['order'][d]:
        if n not in gone: k.append(R[n, 'open' if n in opened else b(n) + b(n.replace('track', 'suspension')) if n.startswith('track') else b(n), d])
    for i in (1, 0):
        for q in k:
            if q: f.alpha_composite(q[i], q[2])
    put(f, t.transpose(DIRS[d]) if DIRS[d] is not None else t, *L['turret_pivot_pixels'][d]); return f


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    full = PRE.endswith('_full'); names = ['turret', *L['parts']]; jobs = {}; TI = L.pop('turret_ids'); MODULES = L.pop('modules')
    for k, st in L.pop('pictures').items():
        for b, (pic, ids) in st.items():
            for d in DIRS: jobs.setdefault(f'{pic}_{d}', {})[k, b, d] = ids
    for k in ('check', 'hull_ids'): L.pop(k)
    with ProcessPoolExecutor(4) as pool:
        big, rest_ = pool.map(layer, names + ['hull_' + d for d in DIRS], [TI.get(n) for n in names] + [None] * 4), pool.map(cuts, jobs, jobs.values(), chunksize=2); big = list(big); R = {k: v for r in rest_ for k, v in r.items()}
    T = dict(zip(names, big)); H = dict(zip(DIRS, big[len(names):])); seen = {(k, b) for (k, b, d), v in R.items() if v}; assert seen == {(k, b) for k, b, _ in R}, 'a part is in no picture'
    DIR = {k: os.path.join(OUT, k) for k in ('parts', 'tracks', 'skirts', 'engine', 'fittings', 'brat')}
    for k, d in DIR.items():
        if k != 'brat' or full: os.makedirs(d, exist_ok=True)
    for d, (fill, line) in H.items(): save(fill, os.path.join(OUT, f'{PRE}_{d}.png')); save(line, os.path.join(OUT, f'{PRE}_{d}_outline.png'))
    index = {k: v | ({'breaks': L['breaks'][k]} if k in L['breaks'] else {}) | dict(pictures={}) for k, v in MODULES.items()}
    for (k, b, d), r in R.items():                                         # what the hull hides altogether has no picture
        if not r: continue
        if k in MODULES:                                                   # cut to what is there; x, y: lower left corner on the canvas, from the lower left, as in the game's list
            q = r[0].getbbox()
            if not q: continue
            i = r[0].crop(q); os.makedirs(os.path.join(DIR['brat'], d), exist_ok=True); save(i, os.path.join(DIR['brat'], d, k + '.png')); index[k]['pictures'][d] = dict(x=r[2][0] + q[0], y=C - r[2][1] - q[3], width=i.width, height=i.height); continue
        sort = 'tracks' if k.startswith('track') else 'skirts' if k.startswith('skirt') else 'engine' if k == 'engine' else 'fittings'
        tail = '_broken' * (b[0] == '1') + '_suspension' * (b[1:] == '1') + '_open' * (b == 'open')
        for i, e in ((0, ''), (1, '_outline')): o = Image.new('RGBA', (C, C)); o.paste(r[i], r[2]); save(o, os.path.join(DIR[sort], f'{PRE}_{k}{tail}_{d}{e}.png'))
    for n, (fill, line) in T.items():
        if n != 'turret' and not full: continue                              # the same parts serve both variants
        x0, y0, x1, y1 = line.getbbox(); half = max(C / 2 - x0, C / 2 - y0, x1 - C / 2, y1 - C / 2); c = next(k for k in (128, 256, 512, 1024) if k / 2 >= half + 2); box = ((C - c) // 2,) * 2 + ((C + c) // 2,) * 2
        if n != 'turret': L['parts'][n]['canvas'] = c
        k = f'{PRE}_turret' if n == 'turret' else n; save(fill.crop(box), os.path.join(DIR['parts'], k + '.png')); save(line.crop(box), os.path.join(DIR['parts'], k + '_outline.png'))
    rest = build(T); moved = build(T, 'tow_deployed', 18, {'ifl_launcher_r': -60, 'ifl_launcher_l': 120, 'civ': 75}); aside = rest.rotate(75, Image.BICUBIC)      # turned aside, it covers half the deck
    FIT = ['ramp', 'roof_hatch', 'driver_hatch', *LIGHTS]; GEAR = ['gun', 'tow', 'gunner_sight', 'smoke_launchers', 'ifl_launcher_r', 'ifl_launcher_l']; wreck = build(T, broken=GEAR)
    tr, sk, su = ['track_' + h for h in HALVES], ['skirt_' + h for h in HALVES], ['suspension_' + h for h in HALVES]; M = sorted(MODULES); some = [n for i, n in enumerate(M) if (i * 7) % 11 < 3]
    for d in DIRS: save(rest.transpose(DIRS[d]) if DIRS[d] is not None else rest, os.path.join(OUT, f'{PRE}_turret_{d}.png'))
    def sheet(name, rows, keep=()):
        """One row per state, four directions each; keep: names to store the first rows under next to the renders."""
        g = Image.new('RGBA', (2 * C, len(rows) * C // 2), (138, 143, 128, 255))
        for r, a in enumerate(rows):
            for n, d in enumerate(DIRS):
                f = on_hull(a[0], d, *a[1:])
                if r < len(keep): f.save(os.path.join(SRC, f'{keep[r]}_{d}.png'))
                g.alpha_composite(f.resize((C // 2, C // 2), Image.LANCZOS), (n * C // 2, r * C // 2))
        save(g.convert('RGB'), os.path.join(OUT, f'preview_{PRE}{name}.png'))
    sheet('', [(rest,)], ['full']); sheet('_moved', [(moved, (), ('ramp', 'roof_hatch'))], ['moved']); sheet('_tracks', [(rest, b) for b in (tr[:1], tr[3:], tr)], ['broken0', 'broken1', 'broken2'])
    sheet('_skirts', [(rest, b) for b in (sk, su, sk + su, tr + sk + su)], ['side0', 'side1', 'side2', 'side3']); sheet('_engine', [(aside, ('engine',))], ['engine']); sheet('_fittings', [(aside, FIT)], ['fittings'])
    sheet('_turret_damage', [(build(T, broken=(k,)),) for k in GEAR[:4]] + [(wreck,)], ['gun', 'tow', 'sight', 'smoke', 'wreck'])
    if full: sheet('_brat', [(rest, (), (), some), (rest, (), (), M)], ['brat', 'bare']); json.dump(L, open(os.path.join(OUT, 'layers.json'), 'w'), indent=1); json.dump(dict(canvas=C, units=L['units'], modules=dict(sorted(index.items()))), open(os.path.join(DIR['brat'], 'modules.json'), 'w'), indent=1)
