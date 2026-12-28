"""python verify_layers.py layer_dir     Lays the part numbers of the layers over each other in the order of layers_<view>.json and compares them with the vehicle taken in one piece."""
import json, os, sys
sys.dont_write_bytecode = True
import numpy as np
from concurrent.futures import ThreadPoolExecutor
from sprite_compose import numbers
D = sys.argv[1]
def one(v):
    L = json.load(open(os.path.join(D, f'layers_{v}.json'))); pic = {}; get = lambda n: pic[n] if n in pic else pic.setdefault(n, numbers(os.path.join(D, f'{n}_{v}_id.png'))); out = []; C = 2 * L['canvas']; name = lambda i: L['names'].get(str(i), '-')
    for c, state in L['check'].items():
        a = get('hull').copy() if v != 'top' else np.full((C, C), -1)
        for k in L['order']:
            if k not in state: continue
            p, ids = L['pictures'][k][state[k]]; p = get(p); m = np.isin(p, ids); x, y = (round(2 * t) for t in L['parts'][k]['offset_pixels']) if v == 'top' and k != 'turret' else (0, 0)
            if x or y: m, p = (np.roll(q, (y, x), (0, 1)) for q in (m, p))
            a[m] = p[m]
        b = get('check_' + c); n = a != b; pairs = {}
        for q in zip(a[n], b[n]): pairs[q] = pairs.get(q, 0) + 1
        out.append((c, v, int(n.sum()), int((b >= 0).sum()), [(name(x), name(y), t) for (x, y), t in sorted(pairs.items(), key=lambda t: -t[1])[:6]]))
    return out
bad = 0
with ThreadPoolExecutor(5) as pool:
    for r in pool.map(one, ('north', 'east', 'south', 'west', 'top')):
        for c, v, n, of, pairs in r: bad += n > of * .002; print('BAD' if n > of * .002 else 'OK', c, v, n, 'of', of, 'pixels differ (put together, in one piece):', pairs)
sys.exit(bool(bad))
