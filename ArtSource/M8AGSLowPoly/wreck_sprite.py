"""python wreck_sprite.py out_dir     The wrecks as pictures, the way the M2A4 has them: hull from four sides with its outline (tracks and scattered pieces included), turret from above as fill
and outline, to be turned about the middle of its picture, wrecks.json with the places, and a preview. Same canvas and middle as the whole vehicle, so the pictures can be swapped."""
import json, os, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
import parts as P, parts_wreck as W, raster as R, sprite as S
TURN = dict(north=0, east=-90, south=180, west=90)


def outline(fill, r=8):
    a = np.array(fill.getchannel('A').resize((2 * fill.width, 2 * fill.height), Image.BILINEAR)) > 127; o = Image.new('RGBA', fill.size); o.putalpha(Image.fromarray(S.grow(a, 2 * r).astype(np.uint8) * 255).resize(fill.size, Image.BOX)); return o


def one(job):
    level, state, view, middle = job; parts, info = W.wreck(level, state); S.ALL[:] = parts; S._baked.clear(); n = S.C if view != 'turret' else S.TC; S.Shot.n = n * S.SS
    if view == 'turret':                                                            # tipped as it lies, but turned back to north
        p = info['pivot']; S.ALL[:] = [dict(q, mesh=q['mesh'].copy().rot('z', -info['rest_degrees'], p)) for q in parts]; axes, middle = S.TOP, (n / 2 - p[0] * S.PX, n / 2 + p[1] * S.PX)
    else: axes = R.axes(S.AZIMUTH[view], S.ELEVATION)
    f, x, y = S.fill(S.Shot([p['id'] for p in parts if p['turret'] == (view == 'turret')], axes, middle, n)); o = Image.new('RGBA', (n, n)); o.paste(f, (x, y)); return o, outline(o)


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    from preview import put, GROUND
    OUT = os.path.join(os.path.abspath(sys.argv[1]), 'wreck'); os.makedirs(OUT, exist_ok=True); mid = S.middles(); names = [(l, s) for l in P.LEVELS for s in W.STATES]; jobs = [(l, s, v, mid.get(v)) for l, s in names for v in (*S.AZIMUTH, 'turret')]
    with ProcessPoolExecutor(6) as pool: done = {j[:3]: r for j, r in zip(jobs, pool.map(one, jobs))}
    info, rows = {}, []
    for l, s in names:
        _, q = W.wreck(l, s); n = f'm8_{l}_{s}'; pivot = {}; fill, line = done[l, s, 'turret']; fill.save(os.path.join(OUT, n + '_turret.png')); line.save(os.path.join(OUT, n + '_turret_outline.png')); row = []
        for d, a in S.AZIMUTH.items():
            r, u, _ = R.axes(a, S.ELEVATION); p = np.array(q['pivot']); pivot[d] = [round(mid[d][0] + p @ r * S.PX, 2), round(mid[d][1] - p @ u * S.PX, 2)]; f, o = done[l, s, d]; h = o.copy(); h.alpha_composite(f); b = h.getbbox(); assert min(b[0], b[1], S.C - b[2], S.C - b[3]) > 1, ('cut off', n, d, b); h.save(os.path.join(OUT, f'{n}_{d}.png'))
            w = Image.new('RGBA', (1800, 1800)); put(w, h, 900, 900)
            for t in (line, fill): put(w, t, 900 - S.C / 2 + pivot[d][0], 900 - S.C / 2 + pivot[d][1], TURN[d] + q['rest_degrees'])
            row.append(w)
        rows.append(row); info[n] = dict(turret_pivot_pixels=pivot, turret_rest_degrees=q['rest_degrees'], turret_canvas=S.TC)
    json.dump(dict(canvas=S.C, cells_per_pixel=S.SPAN / S.C, elevation=S.ELEVATION, note='turret_rest_degrees: counter-clockwise. A burnt turret may keep the angle it had.', wrecks=info), open(os.path.join(OUT, 'wrecks.json'), 'w'), indent=1)
    from preview import sheet
    sheet('wreck', rows); print(len(jobs), 'pictures')
