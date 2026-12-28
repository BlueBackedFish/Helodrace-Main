"""python verify_layers.py layer_dir     Puts the part numbers of the layers of sprite_render.py together in the order of layers.json and compares them with
the vehicle taken in one piece: whole, struck (deck, hatches, ramp, lights, running gear broken, every third module gone) and with the skirts torn off."""
import json, os, sys
sys.dont_write_bytecode = True
import numpy as np
from concurrent.futures import ThreadPoolExecutor
D = sys.argv[1]; sys.argv = ['', D, os.path.join(D, 'x'), 'x']; import sprite_compose as S
L = json.load(open(os.path.join(D, 'layers.json'))); name = {i: k for k, st in L['pictures'].items() for _, ids in st.values() for i in ids}; bad = 0
def one(d):
    pic = {}; get = lambda n: pic[n] if n in pic else pic.setdefault(n, S.numbers(os.path.join(D, f'{n}_{d}_id.png'))); out = []
    for c, state in L['check'].items():
        a = get('hull').copy()
        for k in L['order'][d]:
            if state[k]: p, ids = L['pictures'][k][state[k]]; p = get(p); m = np.isin(p, ids); a[m] = p[m]
        b = get('check_' + c); n = a != b; pairs = {}
        for x, y in zip(a[n], b[n]): q = (name.get(int(x), 'hull' if x >= 0 else '-'), name.get(int(y), 'hull' if y >= 0 else '-')); pairs[q] = pairs.get(q, 0) + 1
        out.append((c, d, int(n.sum()), int((b >= 0).sum()), sorted(pairs.items(), key=lambda t: -t[1])[:8]))
    return out
with ThreadPoolExecutor(4) as pool:
    for r in pool.map(one, ('north', 'east', 'south', 'west')):
        for c, d, n, of, pairs in r: bad += n > of * .002; print('BAD' if n > of * .002 else 'OK', c, d, n, 'of', of, 'pixels differ (put together, in one piece):', pairs)
assert not bad
