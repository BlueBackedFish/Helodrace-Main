"""Small hand-modelling kit, started from ../MH60MLowPoly/geom.py. Metres, +X right, +Y nose, +Z up. A mesh is (verts, [(face indices, tag)])."""
import math
import numpy as np


class M:
    def __init__(s, V=(), F=(), closed=True):
        s.V = [np.array(v, float) for v in V]
        s.F = [(tuple(f), t) for f, t in F]
        s.closed = closed
        s.S = {}                                  # face -> strip: the faces that run on along one side of a loft

    def add(s, o):
        k = len(s.V); q = len(s.F); s.S.update({f + q: (q, *g) for f, g in o.S.items()})
        s.V += [v.copy() for v in o.V]
        s.F += [(tuple(i + k for i in f), t) for f, t in o.F]
        return s

    def tag(s, t):
        s.F = [(f, t) for f, _ in s.F]
        return s

    def move(s, d):
        s.V = [v + np.array(d, float) for v in s.V]
        return s

    def rot(s, axis, deg, about=(0, 0, 0)):
        a = math.radians(deg); c, n = math.cos(a), math.sin(a)
        R = {'x': [[1, 0, 0], [0, c, -n], [0, n, c]], 'y': [[c, 0, n], [0, 1, 0], [-n, 0, c]], 'z': [[c, -n, 0], [n, c, 0], [0, 0, 1]]}[axis]
        p = np.array(about, float)
        s.V = [np.array(R) @ (v - p) + p for v in s.V]
        return s

    def mirror(s):
        o = M(s.V, [(f[::-1], t) for f, t in s.F], s.closed); o.S = dict(s.S)
        for v in o.V: v[0] *= -1
        return o

    def copy(s):
        o = M(s.V, s.F, s.closed); o.S = dict(s.S); return o

    def volume(s):
        t = 0
        for f, _ in s.F:
            for i in range(1, len(f) - 1):
                t += np.dot(s.V[f[0]], np.cross(s.V[f[i]], s.V[f[i + 1]]))
        return t / 6

    def outward(s):
        if s.volume() < 0:
            s.F = [(f[::-1], t) for f, t in s.F]
        return s


def loft(rings, tag='', caps=(True, True)):
    n = len(rings[0]); m = M()
    for r in rings:
        assert len(r) == n
        m.V += [np.array(p, float) for p in r]
    for i in range(len(rings) - 1):
        for j in range(n):
            k = (j + 1) % n; m.S[len(m.F)] = (j,)
            m.F.append(((i * n + j, i * n + k, (i + 1) * n + k, (i + 1) * n + j), tag))
    if caps[0]: m.F.append((tuple(range(n))[::-1], tag))
    if caps[1]: m.F.append((tuple((len(rings) - 1) * n + j for j in range(n)), tag))
    m.closed = all(caps)
    return m.outward() if m.closed else m


def prism(poly, axis, a, b, tag=''):
    """Extrude a 2D polygon. axis x: poly=(y,z); y: (x,z); z: (x,y)."""
    f = {'x': lambda p, t: (t, p[0], p[1]), 'y': lambda p, t: (p[0], t, p[1]), 'z': lambda p, t: (p[0], p[1], t)}[axis]
    return loft([[f(p, a) for p in poly], [f(p, b) for p in poly]], tag)


def box(x0, x1, y0, y1, z0, z1, tag='', ch=0.0):
    """Box, optionally with its four top edges chamfered by ch."""
    if not ch:
        return prism([(y0, z0), (y1, z0), (y1, z1), (y0, z1)], 'x', x0, x1, tag)
    lo = [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    hi = [(x0 + ch, y0 + ch), (x1 - ch, y0 + ch), (x1 - ch, y1 - ch), (x0 + ch, y1 - ch)]
    return loft([[(x, y, z0) for x, y in lo], [(x, y, z1 - ch) for x, y in lo], [(x, y, z1) for x, y in hi]], tag)


def tube(p0, p1, prof, n, tag='', phase=.5, squash=(1, 1)):
    """Turned solid along p0->p1. prof = [(t 0..1, radius)]; first and last ring are capped."""
    p0, p1 = np.array(p0, float), np.array(p1, float)
    d = p1 - p0; L = np.linalg.norm(d); d /= L
    up = np.array((0, 0, 1.)) if abs(d[2]) < .9 else np.array((0, 1., 0))
    u = np.cross(up, d); u /= np.linalg.norm(u); w = np.cross(d, u)
    rings = [[p0 + d * L * t + r * (squash[0] * math.cos(2 * math.pi * (j + phase) / n) * u + squash[1] * math.sin(2 * math.pi * (j + phase) / n) * w) for j in range(n)] for t, r in prof]
    return loft(rings, tag)


def rod(p0, p1, r, n=6, tag=''):
    return tube(p0, p1, [(0, r), (1, r)], n, tag)


def newell(P):
    n = np.zeros(3)
    for a, b in zip(P, P[1:] + P[:1]):
        n += np.cross(a, b)
    return n / (np.linalg.norm(n) or 1)


def cross2(o, a, b): return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])


def triangulate(P, loops):
    """Ear clipping of an outer loop (counter-clockwise) with holes (clockwise); loops hold indices into the 2D points P."""
    out = list(loops[0])
    for h in sorted(loops[1:], key=lambda h: -max(P[i][0] for i in h)):          # bridge each hole to the outline, rightmost first
        k = max(range(len(h)), key=lambda i: P[h[i]][0]); a = P[h[k]]
        def clear(i):
            b = P[out[i]]
            for lp in (out, *loops[1:]):
                for c, d in zip(lp, lp[1:] + lp[:1]):
                    if h[k] in (c, d) or out[i] in (c, d): continue
                    if cross2(a, b, P[c]) * cross2(a, b, P[d]) < 1e-12 and cross2(P[c], P[d], a) * cross2(P[c], P[d], b) < 1e-12: return False
            o, q = P[out[i - 1]], P[out[(i + 1) % len(out)]]                       # the bridge must leave into the material
            return (cross2(o, b, a) > 0 and cross2(b, q, a) > 0) if cross2(o, b, q) > 0 else not (cross2(o, b, a) <= 0 and cross2(b, q, a) <= 0)
        i = min((i for i in range(len(out)) if clear(i)), key=lambda i: (P[out[i]][0] - a[0]) ** 2 + (P[out[i]][1] - a[1]) ** 2)
        out = out[:i + 1] + h[k:] + h[:k + 1] + out[i:]
    tri = []
    while len(out) > 3:
        best = None
        for i in range(len(out)):
            a, b, c = out[i - 1], out[i], out[(i + 1) % len(out)]
            if cross2(P[a], P[b], P[c]) <= 1e-10: continue
            if any(j not in (a, b, c) and cross2(P[a], P[b], P[j]) >= -1e-12 and cross2(P[b], P[c], P[j]) >= -1e-12 and cross2(P[c], P[a], P[j]) >= -1e-12 for j in out): continue
            q = max((P[a][0] - P[c][0]) ** 2 + (P[a][1] - P[c][1]) ** 2, 1e-9)
            if best is None or q < best[0]: best = (q, i, (a, b, c))
        tri.append(best[2]); out.pop(best[1])
    return tri + [tuple(out)]


def plate(outline, holes, top, bottom, tag='', edge=None, jamb=None, back=None):
    """Flat plate with openings. outline and holes are 2D loops; top and bottom map a 2D point to the two faces (top is outward)."""
    def turn(l, ccw):
        a = sum(p[0] * q[1] - q[0] * p[1] for p, q in zip(l, l[1:] + l[:1])); return list(l) if (a > 0) == ccw else list(l)[::-1]
    ls = [turn(outline, True)] + [turn(h, False) for h in holes]; P, idx = [], []
    for l in ls: idx.append(list(range(len(P), len(P) + len(l)))); P += l
    n = len(P); m = M([top(p) for p in P] + [bottom(p) for p in P])
    for t in triangulate(P, idx): m.F.append((t, tag)); m.F.append((tuple(i + n for i in t[::-1]), tag if back is None else back))
    for k, l in enumerate(idx):
        for a, b in zip(l, l[1:] + l[:1]): m.F.append(((b, a, a + n, b + n), (edge or tag) if k == 0 else (jamb or tag)))
    return m.outward()


def circle(cx, cy, r, n, phase=.5): return [(cx + r * math.cos(2 * math.pi * (i + phase) / n), cy + r * math.sin(2 * math.pi * (i + phase) / n)) for i in range(n)]


def turned(cx, cy, prof, n, tag='', phase=.5):
    """Ring round a vertical axis: prof is a closed loop of (radius, z)."""
    k = len(prof); m = M([(x, y, z) for r, z in prof for x, y in circle(cx, cy, r, n, phase)])
    for a in range(k):
        for j in range(n):
            q = (j + 1) % n; b = (a + 1) % k; m.F.append(((a * n + j, a * n + q, b * n + q, b * n + j), tag))
    return m.outward()


def stack(cx, cy, prof, n, tag='', phase=.5):
    """Solid of revolution round a vertical axis, bottom to top: prof = [(radius, z)]."""
    return loft([[(x, y, z) for x, y in circle(cx, cy, r, n, phase)] for r, z in prof], tag)


def pipe(pts, r, n=6, tag=''):
    """Bent tube through pts, mitred at the bends."""
    P = [np.array(p, float) for p in pts]; rings = []; u = None
    for i, p in enumerate(P):
        a = P[i] - P[i - 1] if i else P[1] - P[0]; b = P[i + 1] - P[i] if i + 1 < len(P) else a
        a = a / np.linalg.norm(a); b = b / np.linalg.norm(b); d = a + b; d /= np.linalg.norm(d)
        if u is None: u = np.cross(d, (0, 0, 1.) if abs(d[2]) < .9 else (0, 1., 0))
        u = u - d * u.dot(d); u /= np.linalg.norm(u); w = np.cross(d, u); k = 1 / max(.6, a.dot(d)); bend = b - a; bend = bend / (np.linalg.norm(bend) or 1)
        ring = []
        for j in range(n):
            q = r * (math.cos(2 * math.pi * (j + .5) / n) * u + math.sin(2 * math.pi * (j + .5) / n) * w); ring.append(p + q + bend * q.dot(bend) * (k - 1))
        rings.append(ring)
    return loft(rings, tag)
