"""python sprite_compose.py render_dir [out_dir]     Game-size sprites from the flat renders: every layer gets its own black outline before it is stacked.
raw/ keeps the same layers without outlines."""
import math, os, sys
from concurrent.futures import ThreadPoolExecutor
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); from sprite_view import CANVAS as C, VIEWS
LINE = {'hull': 8, 'cupola': 5, 'm2': 5}              # px at 1024: the 2 px at 256 of the other hulls; the 0.026 cell of the other guns
FILE = {'hull': 'Hull', 'cupola': 'Cupola', 'm2': 'M2'}


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1, dtype=np.int32), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, np.minimum(x + k + 1, w)] - c[:, np.maximum(x - k, 0)] > 0
        o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


def shrink(im, n):
    """Premultiplied, so transparent pixels do not darken the edge."""
    a = np.array(im, np.float32); a[..., :3] *= a[..., 3:] / 255
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((n, n), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al
    return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')


def outlined(im, width):
    r = 2 * width; x0, y0, x1, y1 = im.getbbox(); box = (max(0, x0 - r - 1), max(0, y0 - r - 1), min(im.width, x1 + r + 1), min(im.height, y1 + r + 1))          # only the drawn part
    part = im.crop(box); m = grow(np.array(part)[..., 3] > 127, r); z = np.zeros(m.shape + (4,), np.uint8); z[..., 3] = m * 255; z = Image.fromarray(z, 'RGBA'); z.alpha_composite(part)
    out = Image.new('RGBA', im.size); out.paste(z, box[:2]); return out


def load(src):
    """{(layer, view): (raw, outlined)} at sprite size."""
    def one(f):
        layer, view = f[:-4].split('_'); im = Image.open(os.path.join(src, f)).convert('RGBA'); return (layer, view), (shrink(im, C), shrink(outlined(im, LINE[layer]), C))
    with ThreadPoolExecutor(4) as pool: return dict(pool.map(one, sorted(f for f in os.listdir(src) if f.endswith('.png'))))


def read(folder):
    """The same table as load, from sprites already written."""
    back = {v: k for k, v in FILE.items()}; out = {}
    for f in os.listdir(folder):
        if f.startswith('HD_M113A3_'): _, _, layer, view = f[:-4].split('_'); out[back[layer], view] = None, Image.open(os.path.join(folder, f)).convert('RGBA')
    return out


def stacked(S, view, m2=True):
    im = S['hull', view][1].copy()
    for k in ('cupola', 'm2')[:2 if m2 else 1]: im.alpha_composite(S[k, view][1])
    return im


if __name__ == '__main__':
    out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, 'sprite'); os.makedirs(os.path.join(out, 'raw'), exist_ok=True); S = load(sys.argv[1])
    for (layer, view), (raw, line) in S.items():
        n = f'HD_M113A3_{FILE[layer]}_{view}.png'; raw.save(os.path.join(out, 'raw', n), optimize=True); line.save(os.path.join(out, n), optimize=True)
        b = line.getbbox(); assert min(b[0], b[1], C - b[2], C - b[3]) > 8, (n, b)
