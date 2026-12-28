"""python sprite_compose.py layer_dir [out_dir]     Outlines the layers, writes the 1024 px sprites, layers.json and preview_sprites.png."""
import json, math, os, sys
sys.dont_write_bytecode = True
from concurrent.futures import ThreadPoolExecutor
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import parts as P
from sprite_view import CANVAS as C, CENTRE, DRAW_CELLS, ELEVATION, OUTLINE, PPM, RAISED, TOP, VIEWS, project
SRC = sys.argv[1]; OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, 'sprite'); os.makedirs(OUT, exist_ok=True); BG = (138, 143, 128, 255)


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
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


def outlined(im):
    """Each layer carries its own black edge, so the launcher stays readable on top of the truck."""
    a = np.array(im)[..., 3] > 127; r = 2 * OUTLINE; ys, xs = np.where(a.any(1))[0], np.where(a.any(0))[0]
    box = [slice(max(0, q[0] - r - 2), q[-1] + r + 3) for q in (ys, xs)]; z = np.zeros(a.shape + (4,), np.uint8); z[box[0], box[1], 3] = grow(a[box[0], box[1]], r) * 255
    o = Image.fromarray(z, 'RGBA'); o.alpha_composite(im); return shrink(o, C)


def layer(f):
    im = outlined(Image.open(os.path.join(SRC, f)).convert('RGBA')); b = im.getbbox()
    assert min(b[0], b[1], C - b[2], C - b[3]) > 4, (f, 'touches the canvas edge', b); im.save(os.path.join(OUT, f)); return f[:-4], im


with ThreadPoolExecutor(4) as ex: L = dict(ex.map(layer, sorted(f for f in os.listdir(SRC) if f.endswith('.png'))))
json.dump(dict(canvas=C, draw_size_cells=DRAW_CELLS, pixels_per_metre=PPM, outline_px=OUTLINE, elevation_deg=ELEVATION, raised_launcher_deg=RAISED, order=['hull', 'launcher'],
               pivots={v: dict(turntable=project(P.NODES['launcher_yaw'][0], w), elevation_hinge=project(P.HINGE, w), pod=project(P.NODES['pod'][0], w)) for v, w in VIEWS.items()},
               top=dict(launcher='turntable axis in the middle of the canvas, nose up', pod='pod centre in the middle', turntable_on_hull_top=project(P.NODES['launcher_yaw'][0], TOP))), open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)


def stack(*ks):
    o = Image.new('RGBA', (C, C), BG)
    for k in ks: o.alpha_composite(L[k])
    return o


if __name__ == '__main__':
    n = 512; rows = [[(f'hull_{v}', f'launcher{k}_{v}') for v in ('east', 'west', 'north', 'south')] for k in ('', '_empty', '_raised')]
    g = Image.new('RGB', (4 * n, len(rows) * n), BG[:3])
    for j, r in enumerate(rows):
        for i, ks in enumerate(r): g.paste(stack(*ks).resize((n, n), Image.LANCZOS).convert('RGB'), (i * n, j * n))
    g.save(os.path.join(OUT, 'preview_sprites.png'))
