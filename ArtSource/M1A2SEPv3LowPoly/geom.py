"""Small hand-modelling kit, from ../BearCatG3LowPoly/geom.py, with the torn plates and track links of ../M2A4LowPoly/parts.py. Metres, +X right, +Y nose, +Z up. A mesh is (verts, [(face indices, tag)])."""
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


def recess(m, k, margin, depth, rim=None, wall='wall', floor='glass'):
    """Replace face k with a frame, four walls and a sunken floor (window, intake, lens...)."""
    f, t = m.F[k]; P = [m.V[i] for i in f]; n = newell(P); L = len(f); c = sum(P) / L
    mg = margin if hasattr(margin, '__len__') else [margin] * L
    e1 = P[1] - P[0]; e1 -= n * e1.dot(n); e1 /= np.linalg.norm(e1); e2 = np.cross(n, e1)
    q = [np.array([(p - c).dot(e1), (p - c).dot(e2)]) for p in P]; h = [(p - c).dot(n) for p in P]
    ln = []
    for i in range(L):
        d = q[(i + 1) % L] - q[i]; d /= np.linalg.norm(d); nn = np.array([-d[1], d[0]])
        ln.append((q[i] + nn * mg[i], d))
    inn = []
    for i in range(L):
        (a, d), (b, e) = ln[i - 1], ln[i]
        s = np.linalg.solve(np.array([d, -e]).T, b - a)[0]; r = a + d * s
        inn.append(c + e1 * r[0] + e2 * r[1] + n * h[i])
    a = len(m.V); m.V += inn; b = len(m.V); m.V += [p - n * depth for p in inn]
    m.F[k] = (tuple(range(b, b + L)), floor)
    for i in range(L):
        j = (i + 1) % L
        if k in m.S and not rim: m.S[len(m.F)] = m.S[k]
        m.F.append(((f[i], f[j], a + j, a + i), rim or t))
        m.F.append(((a + i, a + j, b + j, b + i), wall))
    if k in m.S: del m.S[k]
    return m


def facing(m, d):
    """Index of the face whose normal points most along d."""
    d = np.array(d, float)
    return max(range(len(m.F)), key=lambda k: newell([m.V[i] for i in m.F[k][0]]).dot(d))


def ring(c, axis, R, r, h, n, tag='', phase=.5):
    """Flat washer: outer radius R, inner r, thickness h along axis, centred on c."""
    a = 'xyz'.index(axis); u, w = [(1, 2), (2, 0), (0, 1)][a]; V, F = [], []
    for rad, t in ((R, -h / 2), (R, h / 2), (r, h / 2), (r, -h / 2)):
        for j in range(n):
            p = np.array(c, float); q = 2 * math.pi * (j + phase) / n; p[u] += rad * math.cos(q); p[w] += rad * math.sin(q); p[a] += t; V.append(p)
    for k in range(4):
        for j in range(n): F.append(((k * n + j, k * n + (j + 1) % n, (k + 1) % 4 * n + (j + 1) % n, (k + 1) % 4 * n + j), tag))
    return M(V, F).outward()


def area2(P): return sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(P, P[1:] + P[:1])) / 2


def inset(P, d):
    """Closed 2D polygon moved inwards by d."""
    P = [np.array(p, float) for p in P]; s = 1 if area2(P) > 0 else -1; L = []
    for a, b in zip(P, P[1:] + P[:1]):
        t = (b - a) / np.linalg.norm(b - a); L.append((a + np.array((-t[1], t[0])) * s * d, t))
    out = []
    for (a, t), (b, e) in zip(L[-1:] + L[:-1], L): out.append(tuple(a + t * np.linalg.solve(np.array([t, -e]).T, b - a)[0]))
    return out


def clip(P, v, above):
    """Part of a 2D polygon on one side of the line second coordinate = v."""
    out = []; s = 1 if above else -1
    for a, b in zip(P, P[1:] + P[:1]):
        da, db = (a[1] - v) * s, (b[1] - v) * s
        if da >= 0: out.append(tuple(a))
        if da * db < 0: k = da / (da - db); out.append((a[0] + (b[0] - a[0]) * k, v))
    return out


class Soup:
    """A shell authored face by face: weld() joins corners, puts missing corners on neighbouring edges and turns all faces outwards."""
    def __init__(s): s.f = []

    def face(s, pts, tag='', group=None): s.f.append(([np.array(p, float) for p in pts], tag, group)); return s

    def panel(s, at, P, tag='', hole=None, depth=.03, group=None, floor='glass'):
        """P on the surface at(u, v, depth); hole = a sunken window inside it."""
        if not hole: return s.face([at(*p, 0) for p in P], tag, group)
        P = list(P)[::1 if area2(list(P)) > 0 else -1]; H = list(hole)[::1 if area2(list(hole)) > 0 else -1]; key = lambda p: p[0] + p[1]
        a, b = (P.index(f(P, key=key)) for f in (min, max)); c, d = (H.index(f(H, key=key)) for f in (min, max))
        run = lambda Q, i, j: [Q[(i + k) % len(Q)] for k in range((j - i) % len(Q) + 1)]
        for q in (run(P, a, b) + run(H, c, d)[::-1], run(P, b, a) + run(H, d, c)[::-1]): s.face([at(*p, 0) for p in q], tag, group)
        for p, q in zip(H, H[1:] + H[:1]): s.face([at(*p, 0), at(*q, 0), at(*q, depth), at(*p, depth)], 'wall')
        return s.face([at(*p, depth) for p in H], floor)

    def mirrored(s):
        s.f += [([p * (-1, 1, 1) for p in P[::-1]], t, None if g is None else (g, 'mirror')) for P, t, g in s.f]; return s

    def weld(s):
        V = []; key = {}
        def vid(p):
            k = tuple(np.round(p, 4) + 0.); key.setdefault(k, len(V))
            if key[k] == len(V): V.append(np.array(k))
            return key[k]
        F = [[vid(p) for p in P] for P, _, _ in s.f]; A = np.array(V)
        for i, f in enumerate(F):
            out = []
            for a, b in zip(f, f[1:] + f[:1]):
                if a == b: continue
                d = A[b] - A[a]; L = np.linalg.norm(d); t = (A - A[a]) @ d / L; off = np.linalg.norm(A - A[a] - np.outer(t / L, d), axis=1)
                on = [k for k in np.where((off < 4e-4) & (t > 1e-3) & (t < L - 1e-3))[0]]; out += [a, *sorted(on, key=lambda k: t[k])]
            F[i] = out
        E = {}
        for i, f in enumerate(F):
            for a, b in zip(f, f[1:] + f[:1]): E.setdefault(frozenset((a, b)), []).append((i, a, b))
        s.open = [tuple(A[k] for k in e) for e, u in E.items() if len(u) != 2]; seen = {}
        for r in range(len(F)):
            if r in seen: continue
            seen[r] = False; todo = [r]
            while todo:
                i = todo.pop(); f = F[i]
                for a, b in zip(f, f[1:] + f[:1]):
                    for j, c, d in E[frozenset((a, b))]:
                        if j not in seen: seen[j] = seen[i] ^ (c == a); todo.append(j)
        m = M(V, [(f[::-1] if seen[i] else f, s.f[i][1]) for i, f in enumerate(F)], not s.open)
        m.S = {i: (g,) for i, (_, _, g) in enumerate(s.f) if g is not None}
        return m.outward()


def join(*ms):
    o = M()
    for m in ms: o.add(m)
    return o


def plain(m):
    """One tone right round a turned part, whatever its facets look at."""
    m.S = {f: (0,) for f in m.S}; return m


def cyl(p0, p1, r, n=12, tag='', r1=None):
    """Straight turned part in one tone, ends apart."""
    return plain(tube(p0, p1, [(0, r), (1, r if r1 is None else r1)], n, tag))


def sheet(P, t=.012, tag='burnt'):
    """Bent or torn piece of plate: flat polygon P with thickness t, centred on it."""
    P = [np.array(p, float) for p in P]; n = newell(P) * t / 2; return loft([[p - n for p in P], [p + n for p in P]], tag)


def burst(p0, p1, r, flare, length, n=6, tag='metal', wall=.008):
    """Tube torn open at p1: black inside, petals of its wall bent outward."""
    p0, p1 = np.array(p0, float), np.array(p1, float); d = (p1 - p0) / np.linalg.norm(p1 - p0); u = np.cross((0, 0, 1.), d); u /= np.linalg.norm(u); w = np.cross(d, u); on = lambda a, q: q * (math.cos(a) * u + math.sin(a) * w)
    m = plain(tube(p0, p1, [(0, r), (1, r), (1, r * .72), (.9, r * .72)], 10, tag)); m.F = [(f, 'black' if q >= 20 and q != len(m.F) - 2 else t) for q, (f, t) in enumerate(m.F)]
    for k in range(n):
        a = 2 * math.pi * (k + .25) / n; h = math.pi / n * .92; out = flare * (.75 + .5 * (k * 7 % 5) / 4); far = length * (.7 + .6 * (k * 3 % 4) / 3)
        m.add(sheet([p1 + on(a - h, r), p1 + on(a + h, r), p1 + on(a + h * .25, r + out) + d * far, p1 + on(a - h * .4, r + out * .8) + d * far * .8], wall, tag))
    return m


def curve(P, step=.02):
    """Smooth line through P, as closely spaced points."""
    P = [np.array(p, float) for p in P]; P = [2 * P[0] - P[1], *P, 2 * P[-1] - P[-2]]; o = []
    for a, b, c, d in zip(P, P[1:], P[2:], P[3:]):
        n = max(2, int(np.linalg.norm(c - b) / step))
        o += [.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3) for t in (k / n for k in range(n))]
    return o + [P[-2]]


def links(line, width, pitch=.19, thick=.05):
    """Track links along a line of points: shoes with a grouser on a dark core."""
    L = [0]
    for a, b in zip(line, line[1:]): L.append(L[-1] + np.linalg.norm(np.array(b, float) - a))
    at = lambda s: np.array([np.interp(s, L, [p[i] for p in line]) for i in range(3)]); n = max(1, round(L[-1] / pitch)); pitch = L[-1] / n; m, core = M(), []
    def frame(s, e):
        t = at(min(s + e, L[-1])) - at(max(s - e, 0)); t /= np.linalg.norm(t); side = np.cross(t, (0, 0, 1.)); side = side / np.linalg.norm(side) if np.linalg.norm(side) > .05 else np.array((1., 0, 0)); return at(s), t, side, np.cross(side, t)
    for k in range(n + 1):
        c, _, side, up = frame(k * pitch, .02); core.append([c + side * a + up * b for a, b in ((width * .40, -thick * .28), (width * .40, thick * .28), (-width * .40, thick * .28), (-width * .40, -thick * .28))])
    m.add(loft(core, 'black'))
    for k in range(n):
        c, t, side, up = frame((k + .5) * pitch, .04); b = box(-width / 2, width / 2, -pitch * .40, pitch * .40, -thick / 2, thick / 2); b.V = [c + side * v[0] + t * v[1] + up * v[2] for v in b.V]; b.outward()
        b.F = [(f, 'shoe' if abs(newell([b.V[i] for i in f]).dot(up)) > .9 else 'black') for f, _ in b.F]; m.add(b)
    return m
