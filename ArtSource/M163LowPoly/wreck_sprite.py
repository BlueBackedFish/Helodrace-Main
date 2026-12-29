"""python wreck_sprite.py [out_dir]     The wrecks as pictures, the way the M8 has them: hull from four sides with its outline (track and scattered pieces included), turret from above as fill and outline apart, to be turned about the
middle of its picture, wrecks.json with the places, and a preview. Same canvas and middle as the whole vehicle, so the pictures can be swapped. Outlines are baked in here, unlike in the layers of the living vehicle."""
import json, os, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
import parts as P, parts_wreck as W, raster as R, sprite as S
from preview import TURN, grow, put, sheet
from sprite_view import CANVAS as C, ELEVATION, PPM, TOP, VIEWS


def outline(fill, r=8):
    a = np.array(fill.getchannel('A').resize((2 * C, 2 * C), Image.BILINEAR)) > 127; o = Image.new('RGBA', fill.size); o.putalpha(Image.fromarray(grow(a, 2 * r).astype(np.uint8) * 255).resize(fill.size, Image.BOX)); return o


def one(job):
    state, view = job; parts, info = W.wreck(state); S._baked.clear(); S.ALL[:] = parts
    if view == 'turret': p = info['pivot']; S.ALL[:] = [dict(q, mesh=q['mesh'].copy().rot('z', -info['rest_degrees'], p)) for q in parts]; mid = C / 2 - p[0] * PPM, C / 2 + p[1] * PPM      # tipped as it lies, but turned back to north
    else: mid = S.middle(view)
    f, x, y = S.fill(S.Shot([p['id'] for p in parts if p['turret'] == (view == 'turret')], R.axes(TOP if view == 'turret' else VIEWS[view]), mid)); o = Image.new('RGBA', (C, C)); o.paste(f, (x, y)); return o, outline(o)


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    OUT = os.path.join(os.path.abspath(sys.argv[1] if len(sys.argv) > 1 else os.path.join(S.HERE, 'sprite')), 'wreck'); os.makedirs(OUT, exist_ok=True); jobs = [(s, v) for s in W.STATES for v in (*VIEWS, 'turret')]
    with ProcessPoolExecutor(6) as pool: done = dict(zip(jobs, pool.map(one, jobs)))
    info, rows = {}, []
    for s in W.STATES:
        q = W.wreck(s)[1]; n = f'm163_{s}'; pivot = {}; fill, line = done[s, 'turret']; fill.save(os.path.join(OUT, n + '_turret.png'), optimize=True); line.save(os.path.join(OUT, n + '_turret_outline.png'), optimize=True); row = []
        for d in VIEWS:
            r, u, _ = R.axes(VIEWS[d]); m = S.middle(d); p = np.array(q['pivot']); pivot[d] = [round(float(m[0] + p @ r * PPM), 2), round(float(m[1] - p @ u * PPM), 2)]; f, o = done[s, d]; h = o.copy(); h.alpha_composite(f); b = h.getbbox(); assert min(b[0], b[1], C - b[2], C - b[3]) > 1, ('cut off', n, d, b); h.save(os.path.join(OUT, f'{n}_{d}.png'), optimize=True)
            w = Image.new('RGBA', (1600, 1600)); put(w, h, 800, 800)
            for t in (line, fill): put(w, t, 800 - C / 2 + pivot[d][0], 800 - C / 2 + pivot[d][1], TURN[d] + q['rest_degrees'])
            row.append(w)
        rows.append(row); info[n] = dict(turret_pivot_pixels=pivot, turret_rest_degrees=q['rest_degrees'], turret_canvas=C)
    json.dump(dict(canvas=C, cells_per_pixel=round(1 / PPM / S.TILE, 7), elevation=ELEVATION, note='turret_rest_degrees: counter-clockwise. A burnt turret may keep the angle it had.', wrecks=info), open(os.path.join(OUT, 'wrecks.json'), 'w'), indent=1); sheet('wreck', rows, .6); print(len(jobs) + 2, 'pictures')
