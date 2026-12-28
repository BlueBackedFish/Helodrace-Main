"""Flat-colour z-buffer renderer in numpy: colour, part number and depth of every sample. The sprites are made from its depths, so what lies in front of what is known, not guessed."""
import math
import numpy as np
import geom, style


def bake(parts):
    """Triangles, colour and part number of a list of parts."""
    T, C, I = [], [], []
    for p in parts:
        for (f, _), c in zip(p['mesh'].F, style.paint(p)):
            P = [p['mesh'].V[i] for i in f]
            for t in geom.triangles(P): T.append([P[i] for i in t]); C.append(c); I.append(p['id'])
    return np.array(T, float).reshape(-1, 3, 3), np.array(C, np.uint8).reshape(-1, 3), np.array(I, int)


def axes(azimuth, elevation):
    """Right, up and toward-the-camera vectors. azimuth: where the camera stands, degrees clockwise from the nose."""
    a, e = math.radians(azimuth), math.radians(elevation); b = np.array((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))); r = np.array((-math.cos(a), math.sin(a), 0)); return r, np.cross(b, r), b


class Picture:
    def __init__(s, w, h): s.z = np.full((h, w), -1e9, np.float64); s.id = np.full((h, w), -1, np.int32); s.rgb = np.zeros((h, w, 3), np.uint8)


def draw(baked, view, at, scale, w, h, cull=True, middle=None):
    """view: right, up, back; at: point at the pixel "middle" of the picture (its middle, if not given); scale: samples per metre."""
    T, C, I = baked; pic = Picture(w, h)
    if not len(T): return pic
    r, u, b = view; q = T - np.array(at, float); mx, my = middle or (w / 2, h / 2); X = mx + q @ r * scale; Y = my - q @ u * scale; Z = q @ b
    area = (X[:, 1] - X[:, 0]) * (Y[:, 2] - Y[:, 0]) - (Y[:, 1] - Y[:, 0]) * (X[:, 2] - X[:, 0])
    x0, x1 = np.maximum(np.ceil(X.min(1) - .5), 0).astype(int), np.minimum(np.floor(X.max(1) - .5), w - 1).astype(int); y0, y1 = np.maximum(np.ceil(Y.min(1) - .5), 0).astype(int), np.minimum(np.floor(Y.max(1) - .5), h - 1).astype(int)
    for k in np.nonzero((area < -1e-9 if cull else np.abs(area) > 1e-9) & (x1 >= x0) & (y1 >= y0))[0]:
        a, X3, Y3, Z3 = area[k], X[k], Y[k], Z[k]; xs = np.arange(x0[k], x1[k] + 1) + .5; ys = (np.arange(y0[k], y1[k] + 1) + .5)[:, None]
        e0 = ((X3[2] - X3[1]) * (ys - Y3[1]) - (Y3[2] - Y3[1]) * (xs - X3[1])) / a; e1 = ((X3[0] - X3[2]) * (ys - Y3[2]) - (Y3[0] - Y3[2]) * (xs - X3[2])) / a; e2 = 1 - e0 - e1
        z = e0 * Z3[0] + e1 * Z3[1] + e2 * Z3[2]; s = np.s_[y0[k]:y1[k] + 1, x0[k]:x1[k] + 1]; m = (e0 >= -1e-9) & (e1 >= -1e-9) & (e2 >= -1e-9) & (z > pic.z[s])
        pic.z[s][m] = z[m]; pic.id[s][m] = I[k]; pic.rgb[s][m] = C[k]
    return pic
