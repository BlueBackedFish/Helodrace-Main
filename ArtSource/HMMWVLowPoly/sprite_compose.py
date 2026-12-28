"""python sprite_compose.py layer_dir [out_dir]     Adds the black outline and shrinks to the master size in linear light."""
import math, os, sys
from concurrent.futures import ProcessPoolExecutor
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
from sprite_view import CANVAS
HERE = os.path.dirname(os.path.abspath(__file__)); LINE, TURRET_LINE = 10, 6       # outline in master pixels, as on the other vehicles


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, np.minimum(x + k + 1, w)] - c[:, np.maximum(x - k, 0)] > 0
        o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


LIN = np.array([v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in np.arange(256) / 255], np.float32)


def shrink(a, k=2):
    """Area average with premultiplied alpha in linear light."""
    h, w = a.shape[0] // k, a.shape[1] // k; al = a[..., 3:].astype(np.float32) / 255; mean = lambda q: q.reshape(h, k, w, k, -1).mean((1, 3))
    lin = mean(LIN[a[..., :3]] * al); al = mean(al); c = lin / np.maximum(al, 1e-6)
    return (np.concatenate([np.where(c <= .0031308, c * 12.92, 1.055 * np.maximum(c, 1e-9) ** (1 / 2.4) - .055), al], -1).clip(0, 1) * 255 + .5).astype(np.uint8)


def job(args):
    src, dst = args; im = Image.open(src).convert('RGBA'); out = np.zeros((CANVAS, CANVAS, 4), np.uint8); line = TURRET_LINE if any(k in os.path.basename(src) for k in ('_turret_', '_sight_')) else LINE; m = 2 * line + 4; box = im.getchannel('A').getbbox()
    x0, y0 = (max(0, (v - m) // 2 * 2) for v in box[:2]); x1, y1 = (min(2 * CANVAS, (v + m) // 2 * 2) for v in box[2:]); im = im.crop((x0, y0, x1, y1))      # only the part that is drawn, on even pixels
    z = np.zeros((im.height, im.width, 4), np.uint8); z[..., 3] = grow(np.array(im)[..., 3] > 127, 2 * line) * 255; under = Image.fromarray(z, 'RGBA'); under.alpha_composite(im)
    out[y0 // 2:y1 // 2, x0 // 2:x1 // 2] = shrink(np.array(under)); Image.fromarray(out, 'RGBA').save(dst)


def main(src, out):
    os.makedirs(out, exist_ok=True); todo = [(os.path.join(src, f), os.path.join(out, f'HD_HMMWV_{f}')) for f in sorted(os.listdir(src)) if f.endswith('.png')]
    with ProcessPoolExecutor(4) as ex: list(ex.map(job, todo))
    print(len(todo), 'sprites')


if __name__ == '__main__': main(sys.argv[1], *(sys.argv[2:] or [os.path.join(HERE, 'sprite')]))
