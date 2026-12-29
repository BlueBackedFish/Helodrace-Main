"""Black outline and clean scaling, shared by the sprite scripts."""
import math
import numpy as np
from PIL import Image


def grow(a, r):
    """Round dilation of a boolean mask, worked out only around what is filled."""
    o = np.zeros_like(a); q = int(r); ys, xs = np.flatnonzero(a.any(1)), np.flatnonzero(a.any(0))
    if not len(ys): return o
    at = slice(max(0, ys[0] - q), ys[-1] + q + 1), slice(max(0, xs[0] - q), xs[-1] + q + 1); a, out = a[at], o[at]
    h, w = a.shape; c = np.pad(np.cumsum(a, 1, dtype=np.int32), ((0, 0), (q + 1, q)), 'edge'); c[:, :q + 1] = 0
    for dy in range(min(q + 1, h)):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, q + 1 + k:q + 1 + k + w] != c[:, q - k:q - k + w]
        out[dy:] |= row[:h - dy]; out[:h - dy] |= row[dy:]
    return o


def black(mask): z = np.zeros(mask.shape + (4,), np.uint8); z[..., 3] = mask * 255; return Image.fromarray(z, 'RGBA')
def alpha(im): return np.array(im)[..., 3] > 127


def shrink(im, n):
    """Premultiplied, so transparent pixels do not darken the edge."""
    a = np.array(im, np.float32); a[..., :3] *= a[..., 3:] / 255
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((n, n), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al
    return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')
