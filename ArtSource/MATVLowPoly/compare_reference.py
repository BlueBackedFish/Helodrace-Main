"""python compare_reference.py ref.npz [out.png]     Outline overlap (IoU) with the reference, 5 mm per pixel. ref.npz: T = its triangles (n, 3, 3) in
metres, nose +Y, dumped from the archive with Blender and brought to the published size as README.md says; K = its
material names. The reference itself is not kept in the repository."""
import sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw
import parts as P
Z = np.load(sys.argv[1]); R = Z['T']; K0 = Z['K']
mine = [(p, np.array([[p['mesh'].V[i] for i in (f[0], f[k], f[k + 1])] for f, _ in p['mesh'].F for k in range(1, len(f) - 1)])) for p in P.PARTS]
VIEWS = {'side': (1, 2), 'front': (0, 2), 'top': (0, 1)}; LO, HI, K = np.array((-1.9, -3.9, -.1)), np.array((1.9, 4.2, 4.6)), 200


def mask(T, a, b):
    im = Image.new('1', (int((HI[a] - LO[a]) * K), int((HI[b] - LO[b]) * K))); d = ImageDraw.Draw(im); q = (T[:, :, (a, b)] - LO[[a, b]]) * K
    for t in q: d.polygon([tuple(p) for p in t], 1)
    return np.array(im)[::-1]


def solid(q): return np.concatenate([t for p, t in mine if q(p)])
def report(name, A, B, sheet=None):
    out = []
    for v, (a, b) in VIEWS.items():
        x, y = mask(A, a, b), mask(B, a, b); out.append(f'{v} {(x & y).sum() / (x | y).sum():.3f}')
        if sheet is not None: sheet.append(np.where((x & y)[..., None], (150, 150, 150), np.where(x[..., None], (220, 60, 50), np.where(y[..., None], (50, 90, 220), (255, 255, 255)))).astype(np.uint8))
    print(name, ' '.join(out))


S = []; report('whole vehicle', R, solid(lambda p: True), S)
US = ('gpk_', 'roof_', 'jammer_', 'whip', 'spare_', 'front_mirror')               # US fittings that the reference does not have
hull = R[~np.char.startswith(K0.astype(str), 'mtl_iveco_lynx_turret')]
box = lambda T: T[(T[:, :, 1].max(1) < 2.95) & (T[:, :, 1].min(1) > -2.75) & (T[:, :, 2].max(1) < 2.62) & (np.abs(T[:, :, 0]).max(1) < 1.30)]
report('hull without turrets, tow bar, mirrors, rear rack and US fittings', box(hull), box(solid(lambda p: not p['name'].startswith(US))), S)
if len(sys.argv) > 2:                                                  # red = only the reference, blue = only the model
    rows = [np.concatenate([S[k], S[k + 1]], 1) for k in (0, 3)]
    tops = [np.rot90(S[k + 2], -1) for k in (0, 3)]; h = rows[0].shape[0] * 2; w = rows[0].shape[1]
    g = Image.new('RGB', (w + tops[0].shape[1] * 2, max(h, tops[0].shape[0])), 'white')
    for i in (0, 1): g.paste(Image.fromarray(rows[i].copy()), (0, i * rows[0].shape[0])); g.paste(Image.fromarray(tops[i].copy()), (w + i * tops[0].shape[1], 0))
    g.save(sys.argv[2])
