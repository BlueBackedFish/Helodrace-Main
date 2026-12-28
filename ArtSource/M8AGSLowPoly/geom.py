"""Small hand-modelling kit, copied from ../M2A4LowPoly/geom.py and extended (pipe, patch, triangles). Metres, +X right, +Y nose, +Z up. A mesh is (verts, [(face indices, tag)])."""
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


def cross(a, b):
    """np.cross of two vectors, without its overhead."""
    ax, ay, az = a; bx, by, bz = b; return np.array((ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx))


def newell(P):
    n = np.zeros(3)
    for a, b in zip(P, P[1:] + P[:1]):
        n += cross(a, b)
    return n / (math.sqrt(n.dot(n)) or 1)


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


def ring(c, R, r, axis='y', n=10, tag=''):
    """Closed ring (shackle, tow eye) around c, square in section."""
    c = np.array(c, float); m = M(); a = {'x': 0, 'y': 1, 'z': 2}[axis]; e1, e2 = np.eye(3)[(a + 1) % 3], np.eye(3)[(a + 2) % 3]; ax = np.eye(3)[a]
    for i in range(n):
        q = 2 * math.pi * (i + .5) / n; d = math.cos(q) * e1 + math.sin(q) * e2
        m.V += [c + d * (R + r) + ax * r, c + d * (R - r) + ax * r, c + d * (R - r) - ax * r, c + d * (R + r) - ax * r]
    for i in range(n):
        for j in range(4):
            k, l = (i + 1) % n, (j + 1) % 4; m.S[len(m.F)] = (j,)
            m.F.append(((i * 4 + j, i * 4 + l, k * 4 + l, k * 4 + j), tag))
    return m.outward()


def pipe(pts, r, n=6, tag=''):
    """Bent tube through pts, mitred at the bends; one tone all along."""
    P = [np.array(p, float) for p in pts]; rings = []; u = None
    for i, p in enumerate(P):
        a = P[i] - P[i - 1] if i else P[1] - P[0]; b = P[i + 1] - P[i] if i + 1 < len(P) else a
        a = a / np.linalg.norm(a); b = b / np.linalg.norm(b); d = a + b; d /= np.linalg.norm(d)
        if u is None: u = np.cross(d, (0, 0, 1.) if abs(d[2]) < .9 else (0, 1., 0))
        u = u - d * u.dot(d); u /= np.linalg.norm(u); w = np.cross(d, u)
        rings.append([p + r * (math.cos(2 * math.pi * (j + .5) / n) * u + math.sin(2 * math.pi * (j + .5) / n) * w) for j in range(n)])
    return plain(loft(rings, tag))


def plain(m):
    """One tone right round a turned part, whatever its facets look at."""
    m.S = {f: (0,) for f in m.S}; return m


def join(*ms):
    o = M()
    for m in ms: o.add(m)
    return o


def patch(plane, poly, t0, t1, tag=''):
    """Plate on a sloping surface. plane: three points of the surface; poly: outline seen from above (x, y); it reaches from t0 to t1 above the surface."""
    a, b, c = (np.array(p, float) for p in plane); n = np.cross(b - a, c - a); z = lambda x, y: a[2] - (n[0] * (x - a[0]) + n[1] * (y - a[1])) / n[2]
    return loft([[(x, y, z(x, y) + t) for x, y in poly] for t in (t0, t1)], tag)


def slab(quad, t, tag=''):
    """Plate of thickness t standing on a flat or nearly flat quad, on the side its points run counter-clockwise on."""
    P = [np.array(q, float) for q in quad]; n = newell(P); return loft([P, [p + n * t for p in P]], tag)


def rounded(x0, x1, y0, y1, r):
    """Rectangle with cut corners."""
    return [(x0 + r, y0), (x1 - r, y0), (x1, y0 + r), (x1, y1 - r), (x1 - r, y1), (x0 + r, y1), (x0, y1 - r), (x0, y0 + r)]


def sheet(P, t=.009, tag='burnt', face=None):
    """Bent or torn piece of plate: flat polygon P with thickness t, centred on it. face: tag of the side the points run counter-clockwise on."""
    P = [np.array(p, float) for p in P]; n = newell(P) * t / 2; m = loft([[p - n for p in P], [p + n for p in P]], tag)
    if face is not None: m.F = [(f, face if newell([m.V[i] for i in f]).dot(n) > .9 * t / 2 else k) for f, k in m.F]
    return m


def burst(p0, p1, r, flare, length, n=6, tag='metal', wall=.007):
    """Tube torn open at p1: black inside, petals of its wall bent outward."""
    p0, p1 = np.array(p0, float), np.array(p1, float); d = (p1 - p0) / np.linalg.norm(p1 - p0); u = np.cross((0, 0, 1.), d); u /= np.linalg.norm(u); w = np.cross(d, u); on = lambda a, q: q * (math.cos(a) * u + math.sin(a) * w)
    m = plain(tube(p0, p1, [(0, r), (1, r), (1, r * .72), (.9, r * .72)], 10, tag)); m.F = [(f, 'black' if q >= 20 and q != len(m.F) - 2 else t) for q, (f, t) in enumerate(m.F)]
    for k in range(n):
        a = 2 * math.pi * (k + .25) / n; h = math.pi / n * .92; out = flare * (.75 + .5 * (k * 7 % 5) / 4); far = length * (.7 + .6 * (k * 3 % 4) / 3)
        m.add(sheet([p1 + on(a - h, r), p1 + on(a + h, r), p1 + on(a + h * .25, r + out) + d * far, p1 + on(a - h * .4, r + out * .8) + d * far * .8], wall, tag))
    return m


def triangles(P):
    """Index triples that fill polygon P (ear clipping, so hollow outlines work; quads are cut along the shorter diagonal)."""
    n = newell(P); L = len(P)
    if L == 3: return [(0, 1, 2)]
    if L == 4 and all(np.dot(cross(P[(i + 1) % 4] - P[i], P[(i + 2) % 4] - P[(i + 1) % 4]), n) > 1e-12 for i in range(4)):
        return [(0, 1, 2), (0, 2, 3)] if np.linalg.norm(P[0] - P[2]) <= np.linalg.norm(P[1] - P[3]) + 1e-9 else [(0, 1, 3), (1, 2, 3)]
    a = np.array((1., 0, 0)) if abs(n[0]) < .8 else np.array((0, 1., 0)); u = np.cross(a, n); u /= np.linalg.norm(u); w = np.cross(n, u); q = [(p.dot(u), p.dot(w)) for p in P]
    area = lambda i, j, k: (q[j][0] - q[i][0]) * (q[k][1] - q[i][1]) - (q[j][1] - q[i][1]) * (q[k][0] - q[i][0]); left = list(range(L)); out = []
    while len(left) > 3:
        best = None
        for c in range(len(left)):
            i, j, k = left[c - 1], left[c], left[(c + 1) % len(left)]; s = area(i, j, k)
            if s <= 1e-12 or any(area(i, j, m) >= -1e-12 and area(j, k, m) >= -1e-12 and area(k, i, m) >= -1e-12 for m in left if m not in (i, j, k)): continue
            fat = s / max((q[i][0] - q[k][0]) ** 2 + (q[i][1] - q[k][1]) ** 2, 1e-12)
            if best is None or fat > best[0]: best = (fat, c, (i, j, k))
        if best is None: c = min(range(len(left)), key=lambda c: abs(area(left[c - 1], left[c], left[(c + 1) % len(left)]))); best = (0, c, (left[c - 1], left[c], left[(c + 1) % len(left)]))
        out.append(best[2]); del left[best[1]]
    return [*out, tuple(left)]
