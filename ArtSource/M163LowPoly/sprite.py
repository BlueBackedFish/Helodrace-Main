"""python sprite.py [out_dir]     The pictures for the game: hull from four sides, turret from above, one fill per thing that can be shot up, cut to what the bare hull or turret leaves visible, plus layers.json with their order
(the format of ../M8AGSLowPoly). Cameras and scale are those of ../M113A3LowPoly. The outline is the game's job; only the previews have one.
Checks on the way that the layers, laid over each other in that order, are the vehicle drawn in one piece."""
import json, os, sys, time
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
import parts as P, damage as D, raster as R
from sprite_view import CANVAS as C, CENTRE, ELEVATION, PPM, TOP, VIEWS

HERE = os.path.dirname(os.path.abspath(__file__)); TILE = 1.34; SS = 3             # metres per cell; samples per pixel
SPIN = {'': 0, '_spin1': 15, '_spin2': 30, '_spin3': 45}                           # six barrels look the same again after 60 degrees
ALL = P.PARTS + D.BROKEN
for i, p in enumerate(ALL): p['id'] = i
BY = {p['name']: p for p in ALL}
def group(p):
    n = p['node']
    while n not in ('hull', 'turret'): n = P.NODE[n][0]
    return n
UNIT = {}                                                                          # unit: group and states {suffix: part numbers}
for p in P.PARTS:
    if p['unit']: UNIT.setdefault(p['unit'], dict(group=group(p), states={'': []}))['states'][''].append(p['id'])
for u, q in UNIT.items():
    b = sorted((x for x in D.BROKEN if x['unit'] == u), key=lambda x: not x['name'].startswith('track')); names = [ALL[i]['name'] for i in q['states']['']]
    swap = lambda bs: [BY[n]['id'] for n in names if not any(n in D.DAMAGE[x['name']] for x in bs)] + [x['id'] for x in bs]
    if u.startswith('gear'): q['states'] |= {'_broken': swap(b[:1]), '_suspension': swap(b[1:]), '_broken_suspension': swap(b)}
    else: q['states']['_broken'] = swap(b)
    if u == 'barrels': q['states'] |= {s: q['states'][''] for s in SPIN if s}
BASE = {g: [p['id'] for p in P.PARTS if not p['unit'] and p['name'] not in P.WIRES and group(p) == g] for g in ('hull', 'turret')}
_baked = {}
def baked(i, spin=0):
    if (i, spin) not in _baked: p = ALL[i]; _baked[i, spin] = R.bake([dict(p, mesh=p['mesh'].copy().rot('y', spin, P.NODE['barrels'][1])) if spin else p])
    return _baked[i, spin]


class Shot:
    """Some parts drawn for themselves, cut to their box on the canvas (samples)."""
    def __init__(s, ids, view, middle, spin=0):
        q = [baked(i, spin) for i in ids]; T = np.concatenate([a[0] for a in q]); r, u, _ = view; k = PPM * SS; x, y = middle[0] * SS + T @ r * k, middle[1] * SS - T @ u * k; assert min(x.min(), y.min()) > 12 * SS and max(x.max(), y.max()) < (C - 12) * SS, 'no room for the outline'
        s.x, s.y = int(x.min() // SS - 1) * SS, int(y.min() // SS - 1) * SS; w, h = int(x.max() // SS + 2) * SS - s.x, int(y.max() // SS + 2) * SS - s.y
        s.z, s.id, s.rgb = R.draw((T, *(np.concatenate([a[j] for a in q]) for j in (1, 2)), [t for a in q for t in a[3]]), view, (middle[0] * SS - s.x, middle[1] * SS - s.y), k, w, h)
    def at(s): h, w = s.id.shape; return np.s_[s.y:s.y + h, s.x:s.x + w]
    def cut(s, z):
        """Drop what lies behind the bare hull or turret."""
        m = s.z <= z[s.at()] + 1e-7; s.id[m] = -1; s.z[m] = -1e9


def fill(s):
    """SS x SS samples to a pixel. -> picture, corner"""
    on = s.id >= 0; h, w = on.shape; a = on.reshape(h // SS, SS, w // SS, SS).mean((1, 3)); c = (s.rgb * on[..., None].astype(np.float32)).reshape(h // SS, SS, w // SS, SS, 3).sum((1, 3)) / np.maximum(a * SS * SS, 1)[..., None]
    return Image.fromarray(np.dstack([c + .5, a * 255 + .5]).astype(np.uint8), 'RGBA'), s.x // SS, s.y // SS


def sort_units(shots, units):
    """Back to front: always next the one that covers least of those still to come. -> order, samples that no order gets right."""
    front = {}
    for i, a in enumerate(units):
        for b in units[i + 1:]:
            n = [0, 0]
            for p in shots[a].values():
                for q in shots[b].values():
                    x0, y0 = max(p.x, q.x), max(p.y, q.y); x1, y1 = min(p.x + p.id.shape[1], q.x + q.id.shape[1]), min(p.y + p.id.shape[0], q.y + q.id.shape[0])
                    if x1 <= x0 or y1 <= y0: continue
                    u, v = p.z[y0 - p.y:y1 - p.y, x0 - p.x:x1 - p.x], q.z[y0 - q.y:y1 - q.y, x0 - q.x:x1 - q.x]; m = (u > -1e8) & (v > -1e8); n = [max(n[0], int((m & (u > v)).sum())), max(n[1], int((m & (v > u)).sum()))]
            front[a, b], front[b, a] = n
    left, order, lost = list(units), [], {}
    while left: k = min(left, key=lambda a: sum(front.get((a, b), 0) for b in left)); left.remove(k); order.append(k); lost |= {(k, b): front[k, b] for b in left if front.get((k, b), 0)}
    return order, lost


def cases():
    """Vehicles to check: name, state per unit."""
    worst = lambda us: {u: '_broken_suspension' if u.startswith('gear') else '_broken' for u in us}; us = list(UNIT)
    return [('whole', {}), ('all broken', worst(us)), ('suspension, barrels turned', {**{u: '_suspension' for u in us if u.startswith('gear')}, 'barrels': '_spin2'}), ('every other unit broken', worst(us[::2])), ('the rest broken', {**worst(us[1::2]), 'gun': '_broken', 'barrels': '_broken'})]


def middle(name):
    """Pixel the origin of the model falls on. The turret canvas is centred on the turret axis."""
    r, u, _ = R.axes(TOP if name == 'turret' else VIEWS[name]); c = np.array((*P.AXIS, 0) if name == 'turret' else CENTRE); return C / 2 - c @ r * PPM, C / 2 + c @ u * PPM


def one(name):
    """All layers of one view. -> their pictures, order, results of the check"""
    g = 'turret' if name == 'turret' else 'hull'; view = R.axes(TOP if g == 'turret' else VIEWS[name]); mid = middle(name); units = [u for u, q in UNIT.items() if q['group'] == g]; n = C * SS
    base = Shot(BASE[g], view, mid); z = np.full((n, n), -1e9); z[base.at()] = base.z; shots = {u: {s: Shot(ids, view, mid, SPIN.get(s, 0)) for s, ids in UNIT[u]['states'].items()} for u in units}
    for u in units: [q.cut(z) for q in shots[u].values()]
    order, clash = sort_units(shots, units); pics = {g: fill(base)}; res = []
    for u in units:
        for s, q in shots[u].items():
            f, x, y = fill(q); b = f.getbbox()
            if b: pics[u + s] = f.crop(b), x + b[0], y + b[1]
    for title, state in cases():
        st = lambda u: state.get(u, ''); a, b = np.full((n, n), -1, np.int32), np.full((n, n), -1, np.int32); a[base.at()] = base.id
        for u in order: q = shots[u][st(u)]; m = q.id >= 0; a[q.at()][m] = q.id[m]
        z = np.full((n, n), -1e9)
        for spin, ids in ((0, BASE[g] + [i for u in units if not SPIN.get(st(u)) for i in UNIT[u]['states'][st(u)]]), *((SPIN[st(u)], UNIT[u]['states'][st(u)]) for u in units if SPIN.get(st(u)))): q = Shot(ids, view, mid, spin); m = q.z > z[q.at()]; z[q.at()][m] = q.z[m]; b[q.at()][m] = q.id[m]
        bad = a != b; pairs = {}
        for i, j in zip(a[bad], b[bad]): k = (ALL[i]['name'] if i >= 0 else '-', ALL[j]['name'] if j >= 0 else '-'); pairs[k] = pairs.get(k, 0) + 1
        res.append((name, title, int(bad.sum()), int((b >= 0).sum()), sorted(pairs.items(), key=lambda t: -t[1])[:4]))
    return name, pics, [g] + order, clash, res


def rule(u, s):
    """When the game shows it, in the words of the shared layers (comma: all, !: not, +: one thing made of several)."""
    k = D.COMPONENT[u]
    if isinstance(k, tuple): return f'{"!" * s.startswith("_broken")}{k[0]},{"!" * s.endswith("_suspension")}{k[1]}'
    return '!' * (s == '_broken') + k


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    OUT = os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'sprite')); t0 = time.time(); bad = 0; files = set()
    with ProcessPoolExecutor(5) as pool: done = {r[0]: r[1:] for r in pool.map(one, [*VIEWS, 'turret'])}
    L = dict(note='x, y: lower left corner on the canvas, from the lower left. Layers are listed back to front. component: when it is shown. The pictures barrels, barrels_spin1..3 are the gun at rest and its three steps of 15 degrees.', pixels_per_metre=PPM, metres_per_cell=TILE, cells_per_pixel=round(1 / PPM / TILE, 7), elevation=ELEVATION, outline_pixels=8, canvas=dict(hull=C, turret=C), views={})
    for name, (pics, order, clash, res) in done.items():
        rows = []
        for u in order:
            for s in UNIT[u]['states'] if u in UNIT else ('',):
                if u + s not in pics: continue                                     # hidden altogether from here
                im, x, y = pics[u + s]; f = f'turret/{u}{s}.png' if name == 'turret' else f'hull/{name}/{u}{s}.png'; b = im.getbbox(); im = im.crop(b); x += b[0]; y += b[1]; p = os.path.join(OUT, f); os.makedirs(os.path.dirname(p), exist_ok=True); im.save(p, optimize=True); files.add(os.path.normcase(p))
                q = dict(file=f, x=x, y=C - y - im.height, width=im.width, height=im.height, unit=u, state=s.strip('_') or None, component=rule(u, s) if u in UNIT else None); rows.append({a: v for a, v in q.items() if v is not None})
        L['views'][name] = dict(layers=rows)
        for (a, b), k in clash.items(): print(f'{name}: {a} lies partly in front of {b} but is drawn first, {k} samples')
        for v, title, k, total, who in res: bad += k / total > .002; print('BAD' if k / total > .002 else 'ok ', v, title, f'{k} of {total} samples differ ({k / total:.4%})', who if k / total > .0005 else '')
    for d in VIEWS: r, u, _ = R.axes(VIEWS[d]); q = np.array(P.NODE['turret'][1]); m = middle(d); L['views'][d]['turret_pivot'] = [round(m[0] + q @ r * PPM, 3), round(m[1] - q @ u * PPM, 3)]
    L['muzzle_cells'] = dict(m168=[round((P.BORE - P.AXIS[0]) / TILE, 5), round((1.956 - P.AXIS[1]) / TILE, 5)], note='right and forward of the turret axis, turret pointing north')
    json.dump(L, open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
    for a, _, q in os.walk(OUT):
        for f in q:
            if f.endswith('.png') and a != OUT and os.path.normcase(os.path.join(a, f)) not in files: print('left over from an earlier run:', os.path.join(a, f))
    print(len(files), 'pictures', f'{time.time() - t0:.0f} s', 'PASS' if not bad else 'FAIL'); sys.exit(bool(bad))
