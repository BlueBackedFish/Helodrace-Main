"""Flat-colour z-buffer renderer in numpy, after ../M8AGSLowPoly/raster.py: colour, part number and depth of every sample. The pictures are made from its depths, so what lies in front of what is known, not guessed.
Grilles and track pads take their tone sample by sample from the same 16-px-per-unit grid as the texture of the model."""
import math
import numpy as np
import shapes, style
from sprite_view import PPM


def bake(parts):
    """Triangles, colour, part number and pattern (part, tag, normal; or None) of a list of parts."""
    T, C, I, S = [], [], [], []
    for p in parts:
        V = p['mesh'].V
        for f, tag in p['mesh'].F:
            P = [V[i] for i in f]; n = shapes.newell(P); c = shapes.paint(p, tag, sum(P) / len(P), n); how = (p, tag, n) if tag in shapes.PATTERN else None
            for t in triangles(P, n): T.append([P[i] for i in t]); C.append(c); I.append(p['id']); S.append(how)
    return np.array(T, float).reshape(-1, 3, 3), np.array(C, np.uint8).reshape(-1, 3), np.array(I, int), S


def triangles(P, n):
    L = len(P)
    if L == 3: return [(0, 1, 2)]
    if all(np.dot(np.cross(P[(i + 1) % L] - P[i], P[(i + 2) % L] - P[(i + 1) % L]), n) > -1e-12 for i in range(L)): return [(0, i, i + 1) for i in range(1, L - 1)]
    a = np.array((1., 0, 0)) if abs(n[0]) < .8 else np.array((0, 1., 0)); u = np.cross(a, n); u /= np.linalg.norm(u); w = np.cross(n, u); return shapes.geom.triangulate([(p.dot(u), p.dot(w)) for p in P], [list(range(L))])


def draw(baked, view, middle, scale, w, h):
    """view: right, up, back (toward the camera); middle: where the origin of the model goes, in samples; scale: samples per metre."""
    T, C, I, S = baked; z, ident, rgb = np.full((h, w), -1e9), np.full((h, w), -1, np.int32), np.zeros((h, w, 3), np.uint8); r, u, b = (np.array(v, float) for v in view); X, Y, Z = middle[0] + T @ r * scale, middle[1] - T @ u * scale, T @ b
    area = (X[:, 1] - X[:, 0]) * (Y[:, 2] - Y[:, 0]) - (Y[:, 1] - Y[:, 0]) * (X[:, 2] - X[:, 0])
    x0, x1 = np.maximum(np.ceil(X.min(1) - .5), 0).astype(int), np.minimum(np.floor(X.max(1) - .5), w - 1).astype(int); y0, y1 = np.maximum(np.ceil(Y.min(1) - .5), 0).astype(int), np.minimum(np.floor(Y.max(1) - .5), h - 1).astype(int)
    for k in np.nonzero((area < -1e-9) & (x1 >= x0) & (y1 >= y0))[0]:
        a, X3, Y3, Z3 = area[k], X[k], Y[k], Z[k]; xs = np.arange(x0[k], x1[k] + 1) + .5; ys = (np.arange(y0[k], y1[k] + 1) + .5)[:, None]
        e0 = ((X3[2] - X3[1]) * (ys - Y3[1]) - (Y3[2] - Y3[1]) * (xs - X3[1])) / a; e1 = ((X3[0] - X3[2]) * (ys - Y3[2]) - (Y3[0] - Y3[2]) * (xs - X3[2])) / a; e2 = 1 - e0 - e1
        q = e0 * Z3[0] + e1 * Z3[1] + e2 * Z3[2]; s = np.s_[y0[k]:y1[k] + 1, x0[k]:x1[k] + 1]; m = (e0 >= -1e-9) & (e1 >= -1e-9) & (e2 >= -1e-9) & (q > z[s])
        if not m.any(): continue
        z[s][m] = q[m]; ident[s][m] = I[k]
        if S[k] is None: rgb[s][m] = C[k]
        else:
            p, tag, n = S[k]; e = np.stack([e0[m], e1[m], e2[m]], 1) @ T[k]; axis = 0 if tag == 'slats_y' else 1 if tag == 'slats_x' or abs(n[2]) > .5 else 2; v = np.floor(e[:, axis] / style.PX + 1e-4).astype(int) % 2
            two = [shapes.paint(p, tag, [(j + .5) * style.PX] * 3, n) for j in (0, 1)]; rgb[s][m] = np.array(two, np.uint8)[v]
    return z, ident, rgb


def axes(view): r, u = (np.array(v, float) for v in view); return r, u, np.cross(r, u)


def look(azimuth, elevation):
    """Right, up and toward-the-camera vectors; azimuth: where the camera stands, clockwise from the nose."""
    a, e = math.radians(azimuth), math.radians(elevation); b = np.array((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))); r = np.array((-math.cos(a), math.sin(a), 0)); return r, np.cross(b, r), b
