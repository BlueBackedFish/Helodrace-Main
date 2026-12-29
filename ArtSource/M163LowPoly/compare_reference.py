"""python -I compare_reference.py reference.obj     How well the outline of our turret covers that of the reference (intersection over union), which is only measured here, never copied. Our own meshes are read from model/m163.obj, so nothing is imported."""
import os, sys
import numpy as np
from concurrent.futures import ProcessPoolExecutor
HERE = os.path.dirname(os.path.abspath(__file__)); STEP = .005; TURRET = ('bone_turret', 'bone_gun', 'gun_', 'antenna_target', 'bone_roll', 'ex_decor_turret')
OURS = ('turret_shell', 'turret_front_lip', 'turret_ring', 'seat', 'feed', 'radar', 'bin', 'aerial_base', 'gun_', 'sight')


def triangles(file, want):
    V, T, on = [], [], False
    for l in open(file):
        w = l.split()
        if not w: continue
        if w[0] == 'v': V.append([float(x) for x in w[1:4]])
        elif w[0] in 'og': on = w[1].startswith(want)
        elif w[0] == 'f' and on: i = [int(q.split('/')[0]) - 1 for q in w[1:]]; T += [(i[0], a, b) for a, b in zip(i[1:], i[2:])]
    return np.array(V), np.array(T)


def mask(T, a, b):
    """Filled outline of triangles T seen along the third axis, above the roof only."""
    lo = {0: -1.5, 1: -2.0, 2: 1.9}; hi = {0: 1.5, 1: 2.1, 2: 3.0}; w, h = round((hi[a] - lo[a]) / STEP), round((hi[b] - lo[b]) / STEP); m = np.zeros((h, w), bool); X, Y = (T[..., a] - lo[a]) / STEP, (T[..., b] - lo[b]) / STEP
    for x, y in zip(X, Y):
        x0, x1, y0, y1 = max(0, int(x.min())), min(w - 1, int(x.max()) + 1), max(0, int(y.min())), min(h - 1, int(y.max()) + 1); d = (x[1] - x[0]) * (y[2] - y[0]) - (y[1] - y[0]) * (x[2] - x[0])
        if x1 < x0 or y1 < y0 or abs(d) < 1e-9: continue
        p, q = np.arange(x0, x1 + 1) + .5, (np.arange(y0, y1 + 1) + .5)[:, None]; e = ((x[2] - x[1]) * (q - y[1]) - (y[2] - y[1]) * (p - x[1])) / d; g = ((x[0] - x[2]) * (q - y[2]) - (y[0] - y[2]) * (p - x[2])) / d; m[y0:y1 + 1, x0:x1 + 1] |= (e >= 0) & (g >= 0) & (e + g <= 1)
    return m


def job(j): name, T, a, b = j; return name, mask(T, a, b)
if __name__ == '__main__':
    V, T = triangles(sys.argv[1], TURRET); ref = V[:, [2, 0, 1]][T]; V, T = triangles(os.path.join(HERE, 'model', 'm163.obj'), OURS); ours = (np.c_[V[:, 0], -V[:, 2], V[:, 1]] / .875)[T]; ref = ref[ref[..., 2].max(1) > 1.9]
    views = {'top': (0, 1), 'side': (1, 2), 'front': (0, 2)}
    with ProcessPoolExecutor(6) as pool: M = dict(pool.map(job, [((k, v), t, *ab) for k, t in (('ref', ref), ('ours', ours)) for v, ab in views.items()]))
    for v in views: a, b = M['ref', v], M['ours', v]; print(v, 'IoU', round((a & b).sum() / (a | b).sum(), 3))
