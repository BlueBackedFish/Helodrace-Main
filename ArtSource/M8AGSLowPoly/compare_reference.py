"""python compare_reference.py ref.npz [out.png]     Outlines laid over the reference, 1 cm per pixel. ref.npz: T = its triangles (n, 3, 3) turned to nose +Y, up +Z, K = group
of each, N = names of the groups 'group|material'. The reference is not kept in the repository. Red: only the reference, blue: only this model."""
import re, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw
import parts as P, raster
Z = np.load(sys.argv[1]); T, K, N = Z['T'], Z['K'], [str(n) for n in Z['N']]; B, LO, HI = 100, np.array((-1.9, -3.5, -.1)), np.array((1.9, 6.4, 3.3)); sheet = []
for i, p in enumerate(P.PARTS): p['id'] = i
def mask(t, a, b):
    im = Image.new('1', tuple(int(round((HI[k] - LO[k]) * B)) for k in (a, b))); d = ImageDraw.Draw(im)
    for q in (t[:, :, (a, b)] - LO[[a, b]]) * B: d.polygon([tuple(c) for c in q], 1)
    return np.array(im)[::-1]
for level, hidden in (('level1', r'mod_2_3|ex_armor_body|ex_lantern_[lr]_01|antenna'), ('level3', r'ex_lantern_[lr]_02|antenna')):
    ref = T[~np.array([bool(re.search(hidden, n)) for n in N])[K]]; mine = raster.bake([p for p in P.shown(level) if not p['wire']])[0]; row = []
    for name, a, b in (('side', 1, 2), ('front', 0, 2), ('top', 0, 1)):
        x, y = mask(ref, a, b), mask(mine, a, b); print(level, name, f'overlap {(x & y).sum() / (x | y).sum():.3f}'); row.append(np.where((x & y)[..., None], 150, np.where(x[..., None], (220, 60, 50), np.where(y[..., None], (50, 90, 220), 255))).astype(np.uint8))
    row[2] = np.rot90(row[2], -1); h = max(r.shape[0] for r in row); sheet.append(np.concatenate([np.pad(r, ((0, h - r.shape[0]), (0, 10), (0, 0)), constant_values=255) for r in row], 1))
if len(sys.argv) > 2: Image.fromarray(np.concatenate(sheet)).save(sys.argv[2])
