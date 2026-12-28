"""python sprite_compose.py layer_dir out_dir prefix     Black outline per layer (2 px at 256), thin lines between parts, 1024 px PNGs
and one composed preview per direction. The turret and each part that moves on it are single images turned about their pivots, never mirrored;
parts/ holds them as fill and outline, all outlines to be drawn under all fills."""
import json, math, os, sys, time
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import style
SRC, OUT, PRE = sys.argv[1:4]; FLOOR = (113, 105, 92) if 'tan' in os.path.basename(os.path.normpath(OUT)) else (49, 55, 51); os.makedirs(OUT, exist_ok=True); L = json.load(open(os.path.join(SRC, 'layers.json'))); C = L['canvas']; SAME = L.pop('same_ids', [])      # the deck is one surface with the hull: no line where they meet
EDGE, LINE, SHADE, RIM = 16, 3, .74, .6       # at 2048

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


def shrink(a, x, y):
    """Half size, on a canvas of its own. Premultiplied, so transparent pixels do not darken the edge."""
    a = a.astype(np.float32); a[..., :3] *= a[..., 3:] / 255; h, w = a.shape[:2]
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((w // 2, h // 2), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al
    o = Image.new('RGBA', (C, C)); o.paste(Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA'), (x // 2, y // 2)); return o


def layer(name, only=None):
    """Fill, and the black outline that belongs under every fill. The rim of the fill is a little darker, so it parts from what it lies on.
    only: numbers of the parts of the picture to keep, where they are visible."""
    p = Image.open(os.path.join(SRC, name + '_paint.png')).convert('RGBA'); i = Image.open(os.path.join(SRC, name + '_id.png')).convert('RGBA')
    q = np.array(i).astype(np.int32); part = LEVEL[q[..., 0]] + 16 * LEVEL[q[..., 1]] + 256 * LEVEL[q[..., 2]]; mine = np.isin(part, only) if only is not None else np.array(p)[..., 3] > 0
    if not mine.any(): return None
    ys, xs = np.nonzero(mine.any(1))[0], np.nonzero(mine.any(0))[0]; m = 2 * EDGE; x0, y0 = max(0, xs[0] - m) // 4 * 4, max(0, ys[0] - m) // 4 * 4; x1, y1 = min(2 * C, (xs[-1] + m) // 4 * 4 + 4), min(2 * C, (ys[-1] + m) // 4 * 4 + 4)
    cut = np.s_[y0:y1, x0:x1]; p = np.array(p)[cut].astype(np.float32); i = q[cut]; mine = mine[cut]; small = lambda a: shrink(a, x0, y0)
    k = i[..., 0] * 65536 + i[..., 1] * 256 + i[..., 2]; k[np.isin(part[cut], SAME)] = 1 << 24; k[i[..., 3] < 128] = -1; b = np.zeros(k.shape, bool); on = k >= 0
    b[:, 1:] |= (k[:, 1:] != k[:, :-1]) & on[:, 1:] & on[:, :-1]; b[1:] |= (k[1:] != k[:-1]) & on[1:] & on[:-1]
    if name == 'tow_deployed' and FLOOR[0] > 100:                      # swung up: old walls are roofs now, the bevels above and below the bulge are alike, old roofs are walls
        T = np.array(style.TAN, np.float32); d = np.abs(p[..., None, :3] - T).max(-1); q = d.argmin(-1); up = np.array([3, 4, 5, 6, 8, 8, 9, 5, 8, 6]); p[..., :3] = np.where((d.min(-1) < 4)[..., None], T[up[q]], p[..., :3])
    p[..., :3][grow(b, LINE / 2)] *= SHADE
    if only is not None: p[~mine] = 0
    solid = p[..., 3] > 127
    if name == 'turret': hole = holes(solid); p[hole] = (*FLOOR, 255); solid |= hole              # the open bustle basket gets a floor, not a black outline
    if not name.startswith(('hull', 'gear', 'skirt', 'engine')): p[..., :3][solid & grow(~solid, LINE)] *= RIM
    o = np.zeros_like(p); o[..., 3] = grow(solid, EDGE) * 255.
    if name.startswith('hull'): a = p[..., 3:] / 255; o[..., :3] = p[..., :3] * a; o[..., 3] = np.maximum(p[..., 3], o[..., 3]); return small(o), None
    return small(p), small(o)


def put(base, img, x, y, turn=0):
    """Paste img, turned counter-clockwise about its middle, with its middle at (x, y)."""
    if turn: img = img.rotate(turn, Image.BICUBIC)
    t = Image.new('RGBA', base.size); t.paste(img, (round(x - img.width / 2), round(y - img.height / 2))); base.alpha_composite(t)


def build(T, tow='tow_stowed', recoil=0, turn={}, broken=()):
    """The turret pointing north: every outline first, then the fills, gun lowest. turn: degrees from north, counter-clockwise. broken: parts to show shot up."""
    out = Image.new('RGBA', (C, C)); names = [n + '_broken' if n in broken else n for n in ('gun', 'turret', 'gunner_sight', 'tow' if 'tow' in broken else tow, 'ifl_launcher_r', 'ifl_launcher_l', 'civ') if n in T or n == 'tow']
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


DIRS = {'north': None, 'east': Image.ROTATE_270, 'south': Image.ROTATE_180, 'west': Image.ROTATE_90}; STATES = '', 'roof_open_', 'ramp_open_', 'roof_open_ramp_open_'
HALVES = [f'{a}_{b}' for a in ('left', 'right') for b in ('front', 'rear')]
def on_hull(state, t, d, broken=()):
    """Outlines of the running gear, the skirts and the engine deck, hull, running gear, skirts, engine deck, turret. broken: names like track_left_front, skirt_right_rear, suspension_left, engine."""
    b = lambda n: int(n in broken); k = [G[h, b('track_' + h), b('suspension_' + h.split('_')[0]), d] for h in HALVES] + [K[h, b('skirt_' + h), d] for h in HALVES] + [E[b('engine'), d]]; f = Image.new('RGBA', (C, C))
    for q in k: f.alpha_composite(q[1]) if q else None
    f.alpha_composite(H[state + d])
    for q in k: f.alpha_composite(q[0]) if q else None
    put(f, t.transpose(DIRS[d]) if DIRS[d] is not None else t, *L['turret_pivot_pixels'][d]); return f


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    names = ['turret', *L['parts']]; hulls = ['hull_' + s + d for s in STATES for d in DIRS]; ids = L.pop('side_ids'); full = PRE.endswith('_full')
    gear = [(h, t, w, d) for h in HALVES for t in (0, 1) for w in (0, 1) for d in DIRS]; skirts = [(h, b, d) for h in HALVES for b in (0, 1) for d in DIRS]; engine = [(b, d) for b in (0, 1) for d in DIRS]
    jobs = [(n, None) for n in names + hulls] + [(f'gear{t}{w}_{d}', ids[f'track_{h}_{t}'] + ids[f'suspension_{h}_{w}']) for h, t, w, d in gear] + [(f'skirt{b}_{d}', ids[f'skirt_{h}_{b}']) for h, b, d in skirts] + [(f'engine{b}_{d}', ids[f'engine_{b}']) for b, d in engine]
    with ProcessPoolExecutor(4) as pool: done = list(pool.map(layer, *zip(*jobs)))
    a, b = len(names) + len(hulls), len(names) + len(hulls) + len(gear); T = dict(zip(names, done)); H = {n[5:]: r[0] for n, r in zip(hulls, done[len(names):])}; G = dict(zip(gear, done[a:b])); K = dict(zip(skirts, done[b:])); E = dict(zip(engine, done[b + len(skirts):]))
    assert all(any(G[h, t, w, d] for d in DIRS) for h, t, w, _ in gear) and all(any(K[h, q, d] for d in DIRS) for h, q, _ in skirts) and all(E.values()), 'a part is in no picture'; PARTS, TRACKS, SKIRTS, ENGINE = [os.path.join(OUT, k) for k in ('parts', 'tracks', 'skirts', 'engine')]
    for d in (PARTS, TRACKS, SKIRTS, ENGINE): os.makedirs(d, exist_ok=True)
    for n, h in H.items(): save(h, os.path.join(OUT, f'{PRE}_{n}.png'))
    files = [(os.path.join(TRACKS, f"{PRE}_track_{h}{'_broken' * t}{'_suspension' * w}_{d}"), r) for (h, t, w, d), r in G.items()] + [(os.path.join(SKIRTS, f"{PRE}_skirt_{h}{'_broken' * q}_{d}"), r) for (h, q, d), r in K.items()] + [(os.path.join(ENGINE, f"{PRE}_engine{'_broken' * q}_{d}"), r) for (q, d), r in E.items()]
    for f, r in files:                                                      # what the hull hides altogether has no picture
        if r: save(r[0], f + '.png'); save(r[1], f + '_outline.png')
    for n, (fill, line) in T.items():
        if n != 'turret' and not full: continue                              # the same parts serve both variants
        x0, y0, x1, y1 = line.getbbox(); half = max(C / 2 - x0, C / 2 - y0, x1 - C / 2, y1 - C / 2); c = next(k for k in (128, 256, 512, 1024) if k / 2 >= half + 2); box = ((C - c) // 2,) * 2 + ((C + c) // 2,) * 2
        if n != 'turret': L['parts'][n]['canvas'] = c
        k = f'{PRE}_turret' if n == 'turret' else n; save(fill.crop(box), os.path.join(PARTS, k + '.png')); save(line.crop(box), os.path.join(PARTS, k + '_outline.png'))
    rest = build(T); moved = build(T, 'tow_deployed', 18, {'ifl_launcher_r': -60, 'ifl_launcher_l': 120, 'civ': 75}); small = lambda i: i.resize((C // 2, C // 2), Image.LANCZOS); blank = lambda h: Image.new('RGBA', (2 * C, h), (138, 143, 128, 255))
    sheet, s2, s3, s4, s5, s6 = blank(C), blank(C // 2), blank(3 * C // 2), blank(C), blank(2 * C), blank(C // 2)
    GEAR = ('gun', 'tow', 'gunner_sight', 'ifl_launcher_r', 'ifl_launcher_l'); wreck = build(T, broken=GEAR)
    for n, k in enumerate(('gun', 'tow', 'gunner_sight', 'ifl_launcher_r')): s4.alpha_composite(small(on_hull('', build(T, broken=(k,) if k in GEAR[:3] else GEAR[3:]), 'north')), (n * C // 2, 0))
    for n, d in enumerate(DIRS):
        save(rest.transpose(DIRS[d]) if DIRS[d] is not None else rest, os.path.join(OUT, f'{PRE}_turret_{d}.png')); f = on_hull('', rest, d); f.save(os.path.join(SRC, f'full_{d}.png'))
        sheet.alpha_composite(small(f), (n * C // 2, 0)); sheet.alpha_composite(f.resize((256, 256), Image.LANCZOS), (n * C // 2 + 128, C // 2 + 128))
        g = on_hull('roof_open_ramp_open_', moved, d); g.save(os.path.join(SRC, f'moved_{d}.png')); s2.alpha_composite(small(g), (n * C // 2, 0))
        g = on_hull('', wreck, d); g.save(os.path.join(SRC, f'wreck_{d}.png')); s4.alpha_composite(small(g), (n * C // 2, C // 2))
        g = on_hull('', rest.rotate(75, Image.BICUBIC), d, ('engine',)); g.save(os.path.join(SRC, f'engine_{d}.png')); s6.alpha_composite(small(g), (n * C // 2, 0))      # turret turned aside, it covers half the deck
        tr, sk, su = ['track_' + h for h in HALVES], ['skirt_' + h for h in HALVES], ['suspension_left', 'suspension_right']
        for r, b in enumerate((sk, su, sk + su, tr + sk + su)): g = on_hull('', rest, d, b); g.save(os.path.join(SRC, f'side{r}_{d}.png')); s5.alpha_composite(small(g), (n * C // 2, r * C // 2))
        for r, b in enumerate((tr[:1], tr[3:], tr)): g = on_hull('', rest, d, b); g.save(os.path.join(SRC, f'broken{r}_{d}.png')); s3.alpha_composite(small(g), (n * C // 2, r * C // 2))
    save(sheet.convert('RGB'), os.path.join(OUT, f'preview_{PRE}.png')); save(s2.convert('RGB'), os.path.join(OUT, f'preview_{PRE}_moved.png')); save(s3.convert('RGB'), os.path.join(OUT, f'preview_{PRE}_tracks.png')); save(s5.convert('RGB'), os.path.join(OUT, f'preview_{PRE}_skirts.png')); save(s6.convert('RGB'), os.path.join(OUT, f'preview_{PRE}_engine.png')); save(s4.convert('RGB'), os.path.join(OUT, f'preview_{PRE}_turret_damage.png'))
    if full: json.dump(L, open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
