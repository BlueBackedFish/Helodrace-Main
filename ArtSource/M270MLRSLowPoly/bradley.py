"""Pieces of the low-poly Bradley (../M2A4LowPoly/model/m2a4_tan.glb, only read) as geom.M meshes in metres: x from its centre line, y forward, z from the ground.
Nothing is scaled: 0.875 units are one metre, as in every low-poly vehicle here. Pieces are cut, moved, copied and capped, never stretched, except for the flat
prism of the lower hull, whose ends are moved apart."""
import hashlib, json, os, struct
import numpy as np
from geom import M, box, newell
GLB = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'M2A4LowPoly', 'model', 'm2a4_tan.glb')
UNIT, CX, GROUND = .875, -.3125, -.063
raw = open(GLB, 'rb').read(); SHA = hashlib.sha256(raw).hexdigest(); n = struct.unpack('<I', raw[12:16])[0]
J = json.loads(raw[20:20 + n]); BIN = raw[28 + n:]; NODES = J['nodes']; UP = {c: i for i, q in enumerate(NODES) for c in q.get('children', [])}; USED = []


def acc(i):
    a = J['accessors'][i]; v = J['bufferViews'][a['bufferView']]; t = {5126: '<f4', 5125: '<u4', 5123: '<u2', 5121: 'u1'}[a['componentType']]; k = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3}[a['type']]
    return np.frombuffer(BIN, t, a['count'] * k, v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(-1, k)
def matrix(i):
    q = NODES[i]; m = np.eye(4)
    if 'matrix' in q: m = np.array(q['matrix'], float).reshape(4, 4).T
    else:
        x, y, z, w = q.get('rotation', (0, 0, 0, 1)); m[:3, 3] = q.get('translation', (0, 0, 0))
        m[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]) * np.array(q.get('scale', (1, 1, 1)))
    return matrix(UP[i]) @ m if i in UP else m


def tris(name):
    """Triangles of one node, n x 3 x 3."""
    i = next(i for i, q in enumerate(NODES) if q.get('name') == name); USED.append(name) if name not in USED else None; out = []
    for p in J['meshes'][NODES[i]['mesh']]['primitives']:
        v = acc(p['attributes']['POSITION']); v = np.c_[v, np.ones(len(v))] @ matrix(i).T
        out.append(np.c_[(v[:, 0] - CX) / UNIT, -v[:, 2] / UNIT, (v[:, 1] - GROUND) / UNIT][acc(p['indices']).reshape(-1, 3)])
    return np.concatenate(out)


def weld(t, tag='', dist=.0015):
    """Triangle soup -> mesh with shared corners; doubled and empty triangles go."""
    V, F, seen = [], [], set()
    for q in t:
        f = []
        for p in q:
            k = next((i for i, v in enumerate(V) if abs(v - p).max() < dist), None)
            if k is None: k = len(V); V.append(p)
            f.append(k)
        if len(set(f)) == 3 and np.linalg.norm(np.cross(V[f[1]] - V[f[0]], V[f[2]] - V[f[0]])) > 1e-6 and frozenset(f) not in seen: seen.add(frozenset(f)); F.append((tuple(f), tag))
    return M(V, F, closed=False)


def opened(m):
    """Directed edges without a partner."""
    e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    return [k for k, c in e.items() for _ in range(c - e.get((k[1], k[0]), 0))]


def cap(m, tag=''):
    """Close every hole with one flat face."""
    left = opened(m); k = len(m.F)
    while left:
        a, b = left.pop(); loop = [a, b]
        while loop[-1] != loop[0]:
            went = m.V[loop[-1]] - m.V[loop[-2]]; go = [e for e in left if e[0] == loop[-1]]; assert go, 'hole does not close'
            e = min(go, key=lambda e: np.dot(went, m.V[e[1]] - m.V[e[0]]) / np.linalg.norm(m.V[e[1]] - m.V[e[0]])) if len(go) > 1 else go[0]; left.remove(e)
            if e[1] in loop[1:]:                             # a smaller loop inside this one is a hole of its own
                i = loop.index(e[1]); m.F.append((tuple(loop[i:][::-1]), tag)); loop = loop[:i + 1]
            else: loop.append(e[1])
        if len(loop) > 3: m.F.append((tuple(loop[:-1][::-1]), tag))
    m.closed = True; return m, len(m.F) - k


def below(t, z):
    """The part of a triangle soup under height z."""
    out = []
    for q in t:
        p = []
        for a, b in zip(q, np.roll(q, -1, 0)):
            if a[2] <= z: p.append(a)
            if (a[2] - z) * (b[2] - z) < 0: p.append(a + (b - a) * (z - a[2]) / (b[2] - a[2]))
        out += [(p[0], p[i], p[i + 1]) for i in range(1, len(p) - 1)]
    return np.array(out)


def smooth(m, limit):
    """Faces that run on into each other within limit degrees share one tone (M.S)."""
    N = [newell([m.V[i] for i in f]) for f, _ in m.F]; root = list(range(len(N))); c = np.cos(np.radians(limit)); e = {}
    def find(a):
        while root[a] != a: a = root[a]
        return a
    for k, (f, t) in enumerate(m.F):
        for a, b in zip(f, f[1:] + f[:1]): e.setdefault(frozenset((a, b)), []).append(k)
    for l in e.values():
        for a in l[1:]:
            if N[a].dot(N[l[0]]) > c and m.F[a][1] == m.F[l[0]][1]: root[find(a)] = find(l[0])
    m.S = {k: ('s', find(k)) for k in range(len(N))}; return m


def disc(name, hub=0, rubber=9, tag='rim'):
    """A wheel of the Bradley about its own axle: tagged by distance from the axle in metres. Returns the mesh around (x, 0, 0) and its axle."""
    m = weld(tris(name)); v = np.array(m.V); c = (v.min(0) + v.max(0)) / 2; m.move((0, -c[1], -c[2])); F = []
    for f, _ in m.F:
        r = [float(np.hypot(m.V[i][1], m.V[i][2])) for i in f]; F.append((f, 'hub' if max(r) < hub else 'tire' if max(r) > rubber and np.mean(r) > rubber - .03 else tag))
    m.F = F; m.closed = not opened(m); return smooth(m, 40), c


def link(y0, y1):
    """One half-link of the upper, level run of the right-hand track, around its own hinge line at y = 0. In the base model these are blocks without undersides that
    share inner walls, so the outline is read off its faces (full plate, or two bars over a sunken floor) and closed again at the same size. Returns mesh, length."""
    t = np.concatenate([tris('track_right_front'), tris('track_right_rear')]); y = t[:, :, 1]; t = t[(y.min(1) > y0 - .004) & (y.max(1) < y1 + .004) & (t[:, :, 2].min(1) > 1.1)]
    top, low, (x0, x1) = t[:, :, 2].max(), t[:, :, 2].min(), (t[:, :, 0].min(), t[:, :, 0].max()); up = t[(t[:, :, 2] > top - .002).all(1)]; runs = []
    for a, b in sorted({(round(float(q[:, 0].min()), 3), round(float(q[:, 0].max()), 3)) for q in up}):                    # stretches of the top that touch are one
        if runs and a - runs[-1][1] < .002: runs[-1][1] = b
        else: runs.append([a, b])
    mid = (top + low) / 2; full = len(runs) == 1; m = M()
    if not full: m.add(box(x0, x1, 0, y1 - y0, low - mid, low - mid + .02, 'pad'))
    for a, b in runs: m.add(box(a, b, 0, y1 - y0, low - mid, top - mid, 'link'))
    return m, y1 - y0
