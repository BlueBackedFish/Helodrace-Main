"""python compare_reference.py ref.npz [out.png [variant]]     Outline overlap (IoU) with the reference, 5 mm per pixel. ref.npz: T = its triangles (n, 3, 3) in
metres, nose +Y, dumped from the FBX with Blender; the reference itself is not kept in the repository.
variant (default soft): soft, crew, avenger or m1151 (the hull without any weapon station); avenger also compares the turret alone, lowered to this vehicle's deck height.
The LOSAT has no entry: the only model at hand is the tracked version, so it was built from photographs."""
import sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw
import parts as P
VARIANT = sys.argv[3] if len(sys.argv) > 3 else 'soft'; KITS = {'soft': ('top', 'doors', 'guard', 'rear_seats'), 'crew': ('guard', 'rear_seats', 'rigid_doors', 'rear_doors', 'crew'), 'avenger': ('guard', 'rigid_doors', 'short_cab', 'avenger'), 'm1151': ('rear_seats', 'm1151')}[VARIANT]
Z = np.load(sys.argv[1]); R = Z['T']
mine = [(p, np.array([[p['mesh'].V[i] for i in (f[0], f[k], f[k + 1])] for f, _ in p['mesh'].F for k in range(1, len(f) - 1)])) for p in P.PARTS if p['kit'] in (None, *KITS)]
VIEWS = {'side': (1, 2), 'front': (0, 2), 'top': (0, 1)}; LO, HI, K = np.array((-1.5, -3.1, -.1)), np.array((1.5, 2.6, 2.9)), 200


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
box = lambda T: T[(T[:, :, 2].min(1) > .46) & (np.abs(T[:, :, 0]).max(1) < 1.125) & (np.abs(T[:, :, 1]).max(1) < 2.34)]
if VARIANT == 'avenger': report('turret', R[(R[:, :, 2].min(1) > 1.37) & (R[:, :, 1].max(1) < -.1)] - (0, 0, .065), solid(lambda p: p['node'] in ('turret', 'launcher')))
report('body without mirrors, brush guard and running gear', box(R), box(solid(lambda p: True)))
if len(sys.argv) > 2:                                                  # red = only the reference, blue = only the model
    g = Image.new('RGB', (S[0].shape[1] + S[1].shape[1], S[2].shape[1] + S[0].shape[0]), 'white'); g.paste(Image.fromarray(S[0]), (0, 0)); g.paste(Image.fromarray(S[1]), (S[0].shape[1], 0)); g.paste(Image.fromarray(np.rot90(S[2], -1).copy()), (0, S[0].shape[0])); g.save(sys.argv[2])
