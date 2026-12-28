"""python sprite_compose.py layer_dir out_dir prefix     Black outline per layer (2 px at 256), thin lines between parts, 1024 px PNGs
and one composed preview per direction. The turret and each part that moves on it are single images turned about their pivots, never mirrored;
parts/ holds them as fill and outline, all outlines to be drawn under all fills."""
import json, math, os, sys, time
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import style
SRC, OUT, PRE = sys.argv[1:4]; FLOOR = (113, 105, 92) if 'tan' in os.path.basename(os.path.normpath(OUT)) else (49, 55, 51); os.makedirs(OUT, exist_ok=True); L = json.load(open(os.path.join(SRC, 'layers.json'))); C = L['canvas']; EDGE, LINE, SHADE, RIM = 16, 3, .74, .6       # at 2048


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


def shrink(a, n):
    """Premultiplied, so transparent pixels do not darken the edge."""
    a = a.astype(np.float32); a[..., :3] *= a[..., 3:] / 255
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((n, n), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al
    return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')


def layer(name):
    """Fill, and the black outline that belongs under every fill. The rim of the fill is a little darker, so it parts from what it lies on."""
    p = np.array(Image.open(os.path.join(SRC, name + '_paint.png')).convert('RGBA')).astype(np.float32); i = np.array(Image.open(os.path.join(SRC, name + '_id.png')).convert('RGBA')).astype(np.int32)
    k = i[..., 0] * 65536 + i[..., 1] * 256 + i[..., 2]; k[i[..., 3] < 128] = -1; b = np.zeros(k.shape, bool); on = k >= 0
    b[:, 1:] |= (k[:, 1:] != k[:, :-1]) & on[:, 1:] & on[:, :-1]; b[1:] |= (k[1:] != k[:-1]) & on[1:] & on[:-1]
    if name == 'tow_deployed' and FLOOR[0] > 100:                      # swung up: old walls are roofs now, the bevels above and below the bulge are alike, old roofs are walls
        T = np.array(style.TAN, np.float32); d = np.abs(p[..., None, :3] - T).max(-1); q = d.argmin(-1); up = np.array([3, 4, 5, 6, 8, 8, 9, 5, 8, 6]); p[..., :3] = np.where((d.min(-1) < 4)[..., None], T[up[q]], p[..., :3])
    p[..., :3][grow(b, LINE / 2)] *= SHADE
    solid = p[..., 3] > 127
    if name == 'turret': hole = holes(solid); p[hole] = (*FLOOR, 255); solid |= hole              # the open bustle basket gets a floor, not a black outline
    if not name.startswith('hull'): p[..., :3][solid & grow(~solid, LINE)] *= RIM
    o = np.zeros_like(p); o[..., 3] = grow(solid, EDGE) * 255.
    if name.startswith('hull'): a = p[..., 3:] / 255; o[..., :3] = p[..., :3] * a; o[..., 3] = np.maximum(p[..., 3], o[..., 3]); return shrink(o, C), None
    return shrink(p, C), shrink(o, C)


def put(base, img, x, y, turn=0):
    """Paste img, turned counter-clockwise about its middle, with its middle at (x, y)."""
    if turn: img = img.rotate(turn, Image.BICUBIC)
    t = Image.new('RGBA', base.size); t.paste(img, (round(x - img.width / 2), round(y - img.height / 2))); base.alpha_composite(t)


def build(T, tow='tow_stowed', recoil=0, turn={}):
    """The turret pointing north: every outline first, then the fills, gun lowest. turn: degrees from north, counter-clockwise."""
    out = Image.new('RGBA', (C, C)); names = [n for n in ('gun', 'turret', tow, 'ifl_launcher_r', 'ifl_launcher_l', 'civ') if n in T]
    for kind in (1, 0):
        for n in names:
            q = L['parts'].get(n, dict(offset_pixels=(0, 0), rest_degrees=0)); put(out, T[n][kind], C / 2 + q['offset_pixels'][0], C / 2 + q['offset_pixels'][1] + (recoil if n == 'gun' else 0), turn.get(n, q['rest_degrees']))
    return out


def save(img, path):
    """Windows sometimes holds a fresh PNG for a moment (preview, virus scan): try again."""
    for i in range(6):
        try: return img.save(path)
        except OSError:
            if i == 5: raise
            time.sleep(2)


DIRS = {'north': None, 'east': Image.ROTATE_270, 'south': Image.ROTATE_180, 'west': Image.ROTATE_90}; STATES = '', 'roof_open_', 'ramp_open_', 'roof_open_ramp_open_'
def on_hull(hull, t, d):
    f = hull.copy(); put(f, t.transpose(DIRS[d]) if DIRS[d] is not None else t, *L['turret_pivot_pixels'][d]); return f


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    names = ['turret', *L['parts']]; hulls = ['hull_' + s + d for s in STATES for d in DIRS]
    with ProcessPoolExecutor(4) as pool: done = dict(zip(names + hulls, pool.map(layer, names + hulls)))
    T = {n: done[n] for n in names}; H = {n[5:]: done[n][0] for n in hulls}; full = PRE.endswith('_full'); PARTS = os.path.join(OUT, 'parts'); os.makedirs(PARTS, exist_ok=True)
    for n, h in H.items(): save(h, os.path.join(OUT, f'{PRE}_{n}.png'))
    for n, (fill, line) in T.items():
        if n != 'turret' and not full: continue                              # the same parts serve both variants
        x0, y0, x1, y1 = line.getbbox(); half = max(C / 2 - x0, C / 2 - y0, x1 - C / 2, y1 - C / 2); c = next(k for k in (128, 256, 512, 1024) if k / 2 >= half + 2); box = ((C - c) // 2,) * 2 + ((C + c) // 2,) * 2
        if n != 'turret': L['parts'][n]['canvas'] = c
        k = f'{PRE}_turret' if n == 'turret' else n; save(fill.crop(box), os.path.join(PARTS, k + '.png')); save(line.crop(box), os.path.join(PARTS, k + '_outline.png'))
    rest = build(T); moved = build(T, 'tow_deployed', 18, {'ifl_launcher_r': -60, 'ifl_launcher_l': 120, 'civ': 75})
    sheet = Image.new('RGBA', (2 * C, C), (138, 143, 128, 255)); s2 = Image.new('RGBA', (2 * C, C // 2), (138, 143, 128, 255))
    for n, d in enumerate(DIRS):
        save(rest.transpose(DIRS[d]) if DIRS[d] is not None else rest, os.path.join(OUT, f'{PRE}_turret_{d}.png')); f = on_hull(H[d], rest, d); f.save(os.path.join(SRC, f'full_{d}.png'))
        sheet.alpha_composite(f.resize((C // 2, C // 2), Image.LANCZOS), (n * C // 2, 0)); sheet.alpha_composite(f.resize((256, 256), Image.LANCZOS), (n * C // 2 + 128, C // 2 + 128))
        g = on_hull(H['roof_open_ramp_open_' + d], moved, d); g.save(os.path.join(SRC, f'moved_{d}.png')); s2.alpha_composite(g.resize((C // 2, C // 2), Image.LANCZOS), (n * C // 2, 0))
    save(sheet.convert('RGB'), os.path.join(OUT, f'preview_{PRE}.png')); save(s2.convert('RGB'), os.path.join(OUT, f'preview_{PRE}_moved.png'))
    if full: json.dump(L, open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
