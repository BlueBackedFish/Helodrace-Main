"""python sprite.py out_dir [preview_dir]     The pictures for the game: hull from four sides, turret and machine gun from above, one flat fill per thing that can be swapped, fitted or lost,
cut to what the bare hull or turret leaves visible, plus layers.json with their order. The outline is the game's job; only the previews have one.
Checks on the way that the layers, laid over each other in that order, are the vehicle drawn in one piece."""
import json, math, os, sys, time
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
import parts as P, parts_damage as D, raster as R

TILE = 1.34; C, TC, MC, SPAN = 1024, 1536, 512, 6.5; PX = C / (SPAN * TILE); SS = 3; ELEVATION = 64      # metres per cell; canvases of hull, turret, machine gun; cells across the hull canvas; pixels per metre; samples per pixel
SHADE, RIM, LINE = .74, .70, 1.5                                                    # line where two parts of a layer meet, and round the layer: tone and width in pixels
AZIMUTH = {'north': 180, 'east': 90, 'south': 0, 'west': 270}                       # the camera stands south of the vehicle
TOP = np.eye(3)
ALL = P.PARTS + D.BROKEN
for i, p in enumerate(ALL): p['id'] = i
BY = {p['name']: p for p in ALL}
OPEN = P.OPEN
OF = {'root': 'hull', 'driver_hatch': 'hull', 'mg_ring': 'mg', 'm2hb': 'mg'}
HELD = 'l3_plates'                                                                 # there as long as the kit is: what else belongs to it is cut to what this leaves visible too
HELD_LAMP = {f'l3_headlight_{s}': (f'l3_glacis_{s}_1', f'l3_glacis_{s}_2') for s in ('left', 'right')}      # these lamps are sunk into the tiles under them
KEYS = {**{f'gear_{s}_{e}': (f'{s}Track{e.title()}', f'{s}Suspension') for s in ('left', 'right') for e in ('front', 'rear')}, **{f'skirt_{s}_{e}': f'{s}Skirt{e.title()}' for s in ('left', 'right') for e in ('front', 'rear')}, 'engine': 'engine+transmission+cooling', 'driver_hatch': 'driverHatch',
        **{f'{k}headlight_{s}': f'{s}Headlight' for k in ('', 'l3_') for s in ('left', 'right')}, **{f'{k}smoke_{s}': f'{s}Smoke' for k in ('', 'l3_') for s in ('left', 'right')}, 'loader_hatch': 'cargoHatch', 'gunner_sight': 'gunnerSight', 'gun': 'm35', 'm2hb': 'm2hb', 'm2hb_ammo': 'ammo50'}      # unit: component of the game


def group(p): return OF.get(p['node'], 'turret')
UNIT = {}                                                                           # unit: group, kit, states {suffix: part numbers}
for p in P.PARTS:
    if p['unit'] and not p['wire']: UNIT.setdefault(p['unit'], dict(group=group(p), kit=p['kit'], states={'': []}))['states'][''].append(p['id'])
for u, q in UNIT.items():
    b = [x for x in D.BROKEN if x['unit'] == u]; names = [ALL[i]['name'] for i in q['states']['']]
    swap = lambda bs: [BY[n]['id'] for n in names if not any(n in D.DAMAGE[x['name']] for x in bs)] + [x['id'] for x in bs]
    if u.startswith('gear'): t, s = sorted(b, key=lambda x: x['name'].startswith('susp')); q['states'] |= {'_broken': swap([t]), '_suspension': swap([s]), '_broken_suspension': swap([t, s])}
    elif b: q['states']['_broken'] = swap(b)
    if u in OPEN: q['states']['_open'] = q['states']['']
BASE = {g: [p['id'] for p in P.PARTS if not p['unit'] and not p['wire'] and group(p) == g] for g in ('hull', 'turret', 'mg')}
GONE = {u: k for k, v in P.INSTEAD.items() for u in v}
_baked = {}
def baked(i, turn=None):
    if (i, turn) not in _baked: p = ALL[i]; _baked[i, turn] = R.bake([dict(p, mesh=p['mesh'].copy().rot('x', turn, P.NODE[p['node']][0])) if turn else p])
    return _baked[i, turn]


class Shot:
    """Some parts drawn for themselves, cut to their box on the canvas (samples)."""
    def __init__(s, ids, view, middle, n, turn=None):
        q = [baked(i, turn) for i in ids]; T = np.concatenate([a for a, _, _ in q]); r, u, _ = view; k = PX * SS; x, y = middle[0] * SS + T @ r * k, middle[1] * SS - T @ u * k
        s.x, s.y = max(0, int(x.min() // SS - 2) * SS), max(0, int(y.min() // SS - 2) * SS); x1, y1 = min(n * SS, int(x.max() // SS + 3) * SS), min(n * SS, int(y.max() // SS + 3) * SS)
        c = R.draw((T, np.concatenate([a for _, a, _ in q]), np.concatenate([a for _, _, a in q])), view, (0, 0, 0), k, x1 - s.x, y1 - s.y, middle=(middle[0] * SS - s.x, middle[1] * SS - s.y)); s.z, s.id, s.rgb = c.z, c.id, c.rgb
    def at(s): h, w = s.id.shape; return np.s_[s.y:s.y + h, s.x:s.x + w]
    def cut(s, base):
        """Drop what lies behind the bare hull."""
        m = s.z <= base.full('z')[s.at()] + 1e-7; s.id[m] = -1; s.z[m] = -1e9; return s
    def full(s, what):
        if not hasattr(s, '_f'): s._f = {}
        if what not in s._f: a = getattr(s, what); o = np.full((s.n, s.n), -1e9 if what == 'z' else -1, a.dtype); o[s.at()] = a; s._f[what] = o
        return s._f[what]


def grow(a, r):
    """Round dilation of a mask: every row grown sideways by running sums, then shifted up and down."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1, dtype=np.int32), ((0, 0), (1, 0))); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); x = np.arange(w); row = c[:, np.minimum(x + k + 1, w)] > c[:, np.maximum(x - k, 0)]; o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


def fill(s, rim=True):
    """The layer as it is saved: lines between its parts and round it, then SS x SS samples to a pixel. -> picture, corner"""
    on = s.id >= 0; b = np.zeros_like(on); k = s.id; x = (k[:, 1:] != k[:, :-1]) & on[:, 1:] & on[:, :-1]; b[:, 1:] |= x; b[:, :-1] |= x; x = (k[1:] != k[:-1]) & on[1:] & on[:-1]; b[1:] |= x; b[:-1] |= x
    c = s.rgb.astype(np.float32); r = LINE * SS / 2; line = grow(b, r - 1); c[line] *= SHADE
    if rim: c[grow(~on, r) & on & ~line] *= RIM
    h, w = on.shape; a = on.reshape(h // SS, SS, w // SS, SS).mean((1, 3)); c = (c * on[..., None]).reshape(h // SS, SS, w // SS, SS, 3).sum((1, 3)) / np.maximum(a * SS * SS, 1)[..., None]
    return Image.fromarray(np.dstack([c + .5, a * 255 + .5]).astype(np.uint8), 'RGBA'), s.x // SS, s.y // SS


def together(a, b):
    """Can two units be on the vehicle at the same time?"""
    return not (GONE.get(a) and GONE[a] == UNIT[b]['kit'] or GONE.get(b) and GONE[b] == UNIT[a]['kit'])


def sort_units(shots, units):
    """Back to front: always next the one that covers least of those still to come. -> order, samples that no order gets right."""
    front = {}
    for i, a in enumerate(units):
        for b in units[i + 1:]:
            if not together(a, b): continue
            n = [0, 0]
            for p in shots[a].values():
                for q in shots[b].values():
                    x0, y0 = max(p.x, q.x), max(p.y, q.y); x1, y1 = min(p.x + p.id.shape[1], q.x + q.id.shape[1]), min(p.y + p.id.shape[0], q.y + q.id.shape[0])
                    if x1 <= x0 or y1 <= y0: continue
                    u, v = p.z[y0 - p.y:y1 - p.y, x0 - p.x:x1 - p.x], q.z[y0 - q.y:y1 - q.y, x0 - q.x:x1 - q.x]; m = (u > -1e8) & (v > -1e8); n = [max(n[0], int((m & (u > v)).sum())), max(n[1], int((m & (v > u)).sum()))]
            front[a, b], front[b, a] = n
    left, order, lost = list(units), [], {}
    while left:
        k = min(left, key=lambda a: sum(front.get((a, b), 0) for b in left)); left.remove(k); order.append(k); lost |= {(k, b): front[k, b] for b in left if front.get((k, b), 0)}
    return order, lost


def module(u): return UNIT[u]['kit'] is not None and u not in KEYS and not u.endswith(('plates', 'brackets'))      # can be shot away or taken off on its own


def cases():
    """Vehicles to check: level -> (name, state per unit, modules shot away)."""
    out = []; kits = sorted(filter(module, UNIT)); hit = lambda lost: {P.BREAKS[u]: '_broken' for u in lost if u in P.BREAKS}
    for l in P.LEVELS:
        out.append((l, 'whole', {}, ())); out.append((l, 'all broken', {u: '_broken_suspension' if u.startswith('gear') else '_broken' for u, q in UNIT.items() if len(q['states']) > 1 and '_broken' in q['states']}, ())); out.append((l, 'suspension, hatches open', {u: '_suspension' if u.startswith('gear') else '_open' for u, q in UNIT.items() if u.startswith('gear') or u in OPEN}, ()))
        if P.LEVELS[l]: out += [(l, 'every third module gone', {'gear_left_front': '_broken', 'gear_right_rear': '_broken', 'engine': '_broken', **hit(kits[::3])}, kits[::3]), (l, 'the other modules gone', hit(rest := [k for i, k in enumerate(kits) if i % 3]), rest)]
    return out


def present(level, lost=()): kits = P.LEVELS[level]; return [u for u, q in UNIT.items() if (q['kit'] is None or q['kit'] in kits) and GONE.get(u) not in kits and u not in lost]


def one(job):
    """All layers of one view. -> their pictures, order, results of the check"""
    name, middle = job; g = name if name in ('turret', 'mg') else 'hull'; view = R.axes(AZIMUTH[name], ELEVATION) if g == 'hull' else TOP; n = C if g == 'hull' else TC if g == 'turret' else MC; Shot.n = n * SS; units = [u for u, q in UNIT.items() if q['group'] == g]; turn = lambda u, s: OPEN[u] if s == '_open' else None
    if g == 'mg': base = None; ax = P.NODE['mg_ring'][0]; middle = (MC / 2 - ax[0] * PX, MC / 2 + ax[1] * PX)
    if g == 'turret': ax = P.NODE['turret'][0]; middle = (TC / 2 - ax[0] * PX, TC / 2 + ax[1] * PX)
    if g != 'mg': base = Shot(BASE[g], view, middle, n)
    shots = {u: {s: Shot(ids, view, middle, n, turn(u, s)) for s, ids in UNIT[u]['states'].items()} for u in units}
    if base:
        for u in units:
            if u != 'gun': [q.cut(base) for q in shots[u].values()]                  # the barrel slides back under the mantlet, so it stays whole and lies lowest
    for u in units:
        for k in [HELD] * (g == 'hull' and UNIT[u]['kit'] is not None and u != HELD) + list(HELD_LAMP.get(u, ())): [q.cut(shots[k]['']) for q in shots[u].values()]
    order, clash = sort_units(shots, [u for u in units if u != 'gun']); pics = {}
    if base: pics['hull' if g == 'hull' else 'turret'] = fill(base, False)
    for u in units:
        for s, q in shots[u].items():
            f, x, y = fill(q); b = f.getbbox()
            if b: pics[u + s] = f.crop(b), x + b[0], y + b[1]
    res = []
    for l, title, state, lost in cases():
        there = present(l, lost); ids = [u for u in order if u in there]; st = lambda u: state.get(u, '') if state.get(u, '') in UNIT[u]['states'] else ''; a = np.full((n * SS, n * SS), -1, np.int32)
        if 'gun' in units: q = shots['gun'][st('gun')]; a[q.at()] = q.id
        if base: q = base; m = q.id >= 0; a[q.at()][m] = q.id[m]
        for u in ids: q = shots[u][st(u)]; m = q.id >= 0; a[q.at()][m] = q.id[m]
        z, b = np.full(a.shape, -1e9), np.full(a.shape, -1, np.int32); jobs = {}
        if base: jobs[None] = list(BASE[g])
        for u in ids + ['gun'] * ('gun' in units): jobs.setdefault(turn(u, st(u)), []).extend(UNIT[u]['states'][st(u)])
        for t, i in jobs.items():
            q = Shot(i, view, middle, n, t); s = q.at(); m = q.z > z[s]; z[s][m] = q.z[m]; b[s][m] = q.id[m]
        bad = a != b; pairs = {}
        for i, j in zip(a[bad], b[bad]): k = (ALL[i]['name'] if i >= 0 else '-', ALL[j]['name'] if j >= 0 else '-'); pairs[k] = pairs.get(k, 0) + 1
        res.append((name, l, title, int(bad.sum()), int((b >= 0).sum()), sorted(pairs.items(), key=lambda t: -t[1])[:4]))
        if g == 'mg': break
    return name, pics, (['gun'] if 'gun' in units else []) + ([g] if base else []) + order, clash, res


def middles():
    """Where the origin of the model goes, so that the hull with everything on it stands in the middle of the canvas."""
    out = {}; V = np.array([v for p in P.shown('level3') if group(p) == 'hull' for v in p['mesh'].V])
    for d, a in AZIMUTH.items(): r, u, _ = R.axes(a, ELEVATION); x, y = V @ r * PX, V @ u * PX; out[d] = (C / 2 - (x.min() + x.max()) / 2, C / 2 + (y.min() + y.max()) / 2)
    return out


def rule(u, s):
    """When the game shows it, in the words of the M2A4 layers (comma: all, !: not, +: one thing made of several)."""
    k = KEYS.get(u)
    if k is None: return None
    if isinstance(k, tuple): return f'{"!" * s.startswith("_broken")}{k[0]},{"!" * s.endswith("_suspension")}{k[1]}'
    return '!' * (s == '_broken') + k


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    OUT = os.path.abspath(sys.argv[1]); t0 = time.time(); mid = middles(); jobs = [(d, mid[d]) for d in AZIMUTH] + [('turret', None), ('mg', None)]
    with ProcessPoolExecutor(5) as pool: done = {r[0]: r[1:] for r in pool.map(one, jobs)}
    rel = lambda n, a: [round((P.NODE[n][0][i] - P.NODE[a][0][i]) * PX * (1, -1)[i], 3) for i in (0, 1)]; L = dict(note='x, y: lower left corner on the canvas, from the lower left. Layers are listed back to front. kit: only with the armour of LEVEL 3; instead_of_kit: hidden while that kit is fitted; module: can be lost on its own.', pixels_per_metre=round(PX, 4), metres_per_cell=TILE, cells_per_pixel=SPAN / C, elevation=ELEVATION, canvas=dict(hull=C, turret=TC, mg=MC), breaks=P.BREAKS, views={}); bad = 0; files = set()
    for name, (pics, order, clash, res) in done.items():
        g = name if name in ('turret', 'mg') else 'hull'; n = L['canvas'][g]; rows = []
        for u in order:
            for s in UNIT[u]['states'] if u in UNIT else ('',):
                if u + s not in pics: continue                                      # hidden altogether from here
                im, x, y = pics[u + s]; f = f'hull/{name}/{u}{s}.png' if g == 'hull' else f'{g}/{u}{s}.png'; os.makedirs(os.path.dirname(os.path.join(OUT, f)), exist_ok=True); b = im.getbbox(); im = im.crop(b); x += b[0]; y += b[1]; im.save(os.path.join(OUT, f)); files.add(os.path.normcase(os.path.join(OUT, f)))
                q = dict(file=f, x=x, y=n - y - im.height, width=im.width, height=im.height); k = UNIT.get(u, {}).get('kit'); q |= {'unit': u, 'state': s.strip('_') or None, 'kit': k, 'instead_of_kit': GONE.get(u), 'component': rule(u, s) if u in UNIT else None, 'module': u if u in UNIT and module(u) else None}; rows.append({a: v for a, v in q.items() if v is not None})
        L['views'][name] = dict(layers=rows)
        for (a, b), k in clash.items(): print(f'{name}: {a} lies partly in front of {b} but is drawn first, {k} samples')
        for r in res: share = r[3] / r[4]; bad += share > .002; print('BAD' if share > .002 else 'ok ', *r[:3], f'{r[3]} of {r[4]} samples differ ({share:.4%})', r[5] if share > .0005 else '')
    for d, a in AZIMUTH.items(): r, u, _ = R.axes(a, ELEVATION); q = np.array(P.NODE['turret'][0]); L['views'][d]['turret_pivot'] = [round(mid[d][0] + q @ r * PX, 3), round(mid[d][1] - q @ u * PX, 3)]
    L['mg_pivot_from_turret_pivot'] = rel('mg_ring', 'turret'); y = lambda v, a: round((v - P.NODE[a][0][1]) / TILE, 5); L['muzzles_cells'] = dict(main=[0, y(6.177, 'turret')], coax=[round(.39 / TILE, 5), y(1.93, 'turret')], m2hb=[0, y(1.12, 'mg_ring')], note='right and forward of the axis it turns about, turret pointing north')
    json.dump(L, open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
    for a, _, q in os.walk(OUT):
        for f in q:
            if f.endswith('.png') and a not in (OUT, os.path.join(OUT, 'wreck')) and os.path.normcase(os.path.join(a, f)) not in files: print('left over from an earlier run:', os.path.join(a, f))
    print(len(files), 'pictures', f'{time.time() - t0:.0f} s', 'PASS' if not bad else 'FAIL'); sys.exit(bool(bad))
