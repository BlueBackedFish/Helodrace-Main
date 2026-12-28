"""python sprite_compose.py layer_dir out_dir [view ...]     Turns the layers of sprite_render.py into sprites. Every part is a fill and a black outline of 8 px at 1024;
all outlines are drawn first, then the hull, then the parts in the order of layers.json, then the turret the same way. Thin darker lines part what lies on each other."""
import json, math, os, sys, time
sys.dont_write_bytecode = True; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image
EDGE, LINE, SHADE, RIM, FLOOR = 16, 3, .74, .6, (113, 105, 92)      # at twice the size
LEVEL = np.full(256, -100, np.int16)
for _k in range(16): _v = round(255 * (1.055 * ((_k + 1) / 17) ** (1 / 2.4) - .055)); LEVEL[_v - 1:_v + 2] = _k
VIEWS = ('north', 'east', 'south', 'west'); FLIP = {'north': None, 'east': Image.ROTATE_270, 'south': Image.ROTATE_180, 'west': Image.ROTATE_90}


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, np.minimum(x + k + 1, w)] - c[:, np.maximum(x - k, 0)] > 0; o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


def holes(solid):
    """Transparent pixels closed in by the layer; gaps up to 12 px wide count as closed."""
    free = np.pad(~grow(solid, 6)[::4, ::4], 1, constant_values=True); sea = np.zeros_like(free); sea[0] = True; n = 0
    while sea.sum() != n:
        n = sea.sum()
        for _ in range(32): s = sea.copy(); s[1:] |= sea[:-1]; s[:-1] |= sea[1:]; s[:, 1:] |= sea[:, :-1]; s[:, :-1] |= sea[:, 1:]; sea = s & free
    return ~solid & ~grow(sea[1:-1, 1:-1].repeat(4, 0).repeat(4, 1)[:solid.shape[0], :solid.shape[1]], 14)


def shrink(a):
    """Half size, premultiplied."""
    a = a.astype(np.float32); a[..., :3] *= a[..., 3:] / 255; h, w = a.shape[:2]; a = np.stack([np.array(Image.fromarray(a[..., i]).resize((w // 2, h // 2), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al; return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')


def numbers(path): q = np.array(Image.open(path).convert('RGBA')); return np.where(q[..., 3] < 128, np.int16(-1), LEVEL[q[..., 0]] + np.int16(16) * LEVEL[q[..., 1]] + np.int16(256) * LEVEL[q[..., 2]])


def cuts(src, view, name, wanted, C, kits=(), floor=FLOOR):
    """Parts of one picture: {key: part numbers to keep, where they show} -> {key: (fill, outline) or None}, each on the whole canvas."""
    P0 = np.array(Image.open(os.path.join(src, f'{name}_{view}_paint.png')).convert('RGBA')); keys = numbers(os.path.join(src, f'{name}_{view}_id.png')); out = {}
    for key, only in wanted.items():
        mine = np.isin(keys, only)
        if mine.sum() < 60: out[key] = None; continue
        ys, xs = np.nonzero(mine.any(1))[0], np.nonzero(mine.any(0))[0]; m = 2 * EDGE; x0, y0 = max(0, xs[0] - m) // 4 * 4, max(0, ys[0] - m) // 4 * 4; x1, y1 = min(2 * C, (xs[-1] + m) // 4 * 4 + 4), min(2 * C, (ys[-1] + m) // 4 * 4 + 4)
        cut = np.s_[y0:y1, x0:x1]; p = P0[cut].astype(np.float32); k = keys[cut]; a = mine[cut]; b = np.zeros(k.shape, bool); on = k >= 0
        b[:, 1:] |= (k[:, 1:] != k[:, :-1]) & on[:, 1:] & on[:, :-1]; b[1:] |= (k[1:] != k[:-1]) & on[1:] & on[:-1]; p[..., :3][grow(b, LINE / 2)] *= SHADE
        whole = name.startswith(('hull', 'turret')); p[~a if not whole else np.zeros_like(a)] = 0; solid = p[..., 3] > 127
        if name.startswith('turret'): h = holes(solid); p[h] = (*floor, 255); solid |= h
        if view == 'top' or key[0] in kits: p[..., :3][solid & grow(~solid, LINE)] *= RIM
        o = np.zeros_like(p); o[..., 3] = grow(solid, EDGE) * 255.; pair = []
        for i in (p, o): c = Image.new('RGBA', (C, C)); c.paste(shrink(i), (int(x0) // 2, int(y0) // 2)); pair.append(c)
        out[key] = tuple(pair)
    return out


def save(img, path):
    """Windows sometimes holds a fresh PNG for a moment: try again."""
    for i in range(6):
        try: return img.save(path)
        except OSError:
            if i == 5: raise
            time.sleep(1)


def tail(k, b): return ('_broken' * (b[0] == '1') + '_suspension' * (b[1] == '1')) if k.startswith('track') else {'0': '', '1': '_broken', 'open': '_open'}[b]


def view_job(job):
    src, out, v = job; L = json.load(open(os.path.join(src, f'layers_{v}.json'))); C = L['canvas']; jobs = {}; done = 0
    for k, st in L['pictures'].items():
        for b, (pic, ids) in st.items(): jobs.setdefault(pic, {})[k, b] = ids
    if v != 'top': jobs['hull'] = {('hull', '0'): L['hull_ids']}
    d = os.path.join(out, 'turret' if v == 'top' else 'hull', '' if v == 'top' else v); os.makedirs(d, exist_ok=True); made = set(); kd = os.path.join(out, 'kits', v); os.makedirs(kd, exist_ok=True); kept = set(); where = {}
    for pic, wanted in jobs.items():
        for (k, b), r in cuts(src, v, pic, wanted, C, L['kits']).items():
            if not r: continue
            done += 1
            if k in L['kits']:                                    # cropped, with its place on the canvas
                q = r[1].getbbox(); where[k + tail(k, b)] = q[:2]
                for i, x in zip(r, ('', '_outline')): n = f'{k}{tail(k, b)}{x}.png'; save(i.crop(q), os.path.join(kd, n)); kept.add(n)
                continue
            for i, e in zip(r, ('', '_outline')): n = f'{k}{tail(k, b)}{e}.png'; save(i, os.path.join(d, n)); made.add(n)
    for f, keep in ((d, made), (kd, kept)):
        for n in os.listdir(f):
            if n.endswith('.png') and n not in keep: os.remove(os.path.join(f, n))      # hidden in this view since the last run
    return v, done, where


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    src, out = sys.argv[1:3]; views = sys.argv[3:] or ['top', *VIEWS]
    with ProcessPoolExecutor(5) as pool:
        at = {}
        for v, n, at[v] in pool.map(view_job, [(src, out, v) for v in views]): print(v, n, 'sprites')
    L = {v: json.load(open(os.path.join(src, f'layers_{v}.json'))) for v in ('top', *VIEWS)}; T = L['top']
    import parts_kits as P
    json.dump(dict(pixels_per_metre=T['pixels_per_metre'], cells_per_1024_pixels=T['cells_per_1024'], hull_canvas=1024, turret_canvas=T['canvas'], elevation=T['elevation'], turret_pivot_pixels={v: L[v]['turret_pivot_pixels'] for v in VIEWS}, hull_order={v: L[v]['order'] for v in VIEWS}, turret_order=T['order'], parts=T['parts'], gun_muzzle_metres=T['gun_muzzle_metres'], kits={n: P.worn(n) for n in P.SETS}, removes=P.REMOVES, kit_places=at), open(os.path.join(out, 'layers.json'), 'w'), indent=1)
