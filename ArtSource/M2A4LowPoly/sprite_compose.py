"""python sprite_compose.py layer_dir out_dir prefix     Black outline per layer (2 px at 256), thin lines between parts, 1024 px PNGs
and one composed preview per direction. The turret layer is one image turned about its pivot, never mirrored."""
import json, math, os, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
SRC, OUT, PRE = sys.argv[1:4]; FLOOR = (113, 105, 92) if 'tan' in os.path.basename(os.path.normpath(OUT)) else (49, 55, 51); os.makedirs(OUT, exist_ok=True); L = json.load(open(os.path.join(SRC, 'layers.json'))); C = L['canvas']; EDGE, LINE, SHADE = 16, 3, .74       # at 2048


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, np.minimum(x + k + 1, w)] - c[:, np.maximum(x - k, 0)] > 0
        o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


def holes(solid):
    """Transparent pixels closed in by the layer, gaps up to 12 px wide counted as closed."""
    free = np.pad(~grow(solid, 6)[::4, ::4], 1, constant_values=True); sea = np.zeros_like(free); sea[0] = True; n = 0
    while sea.sum() != n:                                                  # flood in from the border
        n = sea.sum()
        for _ in range(32): s = sea.copy(); s[1:] |= sea[:-1]; s[:-1] |= sea[1:]; s[:, 1:] |= sea[:, :-1]; s[:, :-1] |= sea[:, 1:]; sea = s & free
    out = (free & ~sea)[1:-1, 1:-1]
    if not out.any(): return np.zeros_like(solid)
    return grow(out.repeat(4, 0).repeat(4, 1), 12) & ~solid


def shrink(a, n):
    """Premultiplied, so transparent pixels do not darken the edge."""
    a = a.astype(np.float32); a[..., :3] *= a[..., 3:] / 255
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((n, n), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al
    return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')


def layer(name):
    p = np.array(Image.open(os.path.join(SRC, name + '_paint.png')).convert('RGBA')).astype(np.float32); i = np.array(Image.open(os.path.join(SRC, name + '_id.png')).convert('RGBA')).astype(np.int32)
    k = i[..., 0] * 65536 + i[..., 1] * 256 + i[..., 2]; k[i[..., 3] < 128] = -1; b = np.zeros(k.shape, bool); on = k >= 0
    b[:, 1:] |= (k[:, 1:] != k[:, :-1]) & on[:, 1:] & on[:, :-1]; b[1:] |= (k[1:] != k[:-1]) & on[1:] & on[:-1]
    p[..., :3][grow(b, LINE / 2)] *= SHADE
    solid = p[..., 3] > 127; hole = holes(solid); p[hole] = (*FLOOR, 255); solid |= hole           # the open bustle basket gets a floor, not a black outline
    ring = grow(solid, EDGE); a = p[..., 3:] / 255; out = np.zeros_like(p); out[..., :3] = p[..., :3] * a; out[..., 3] = np.maximum(p[..., 3], ring * 255)
    return shrink(out, C)


hull = {d: layer('hull_' + d) for d in ('north', 'east', 'south', 'west')}; north = layer('turret_north')
turret = {'north': north, 'east': north.transpose(Image.ROTATE_270), 'south': north.transpose(Image.ROTATE_180), 'west': north.transpose(Image.ROTATE_90)}
sheet = Image.new('RGBA', (2 * C, C), (138, 143, 128, 255))
for n, d in enumerate(hull):
    hull[d].save(os.path.join(OUT, f'{PRE}_{d}.png')); turret[d].save(os.path.join(OUT, f'{PRE}_turret_{d}.png'))
    f = hull[d].copy(); x, y = L['turret_pivot_pixels'][d]; t = Image.new('RGBA', f.size); t.paste(turret[d], (round(x) - C // 2, round(y) - C // 2)); f.alpha_composite(t); f.save(os.path.join(SRC, f'full_{d}.png'))
    sheet.alpha_composite(f.resize((C // 2, C // 2), Image.LANCZOS), (n * C // 2, 0)); sheet.alpha_composite(f.resize((256, 256), Image.LANCZOS), (n * C // 2 + 128, C // 2 + 128))
sheet.convert('RGB').save(os.path.join(OUT, f'preview_{PRE}.png')); json.dump(L, open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
