"""python sprite_compose.py layer_dir     Pictures of the RAH-66 from the layers of sprite_render.py, the exact layer check, rail table and previews. Nothing is written outside sprite/.
No missile art is made here: the missile is Textures/Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png at the draw size of its projectile def."""
import json, math, os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.join(HERE, '..', '..'); T = os.path.join(REPO, 'Textures')
import parts as P
from outline import alpha, black, grow, shrink
from sprite_view import CANVAS as C, CELLS, CENTRE_Y, CENTRE_Z, OUTLINE, OVER, PPM, SIDE_ELEVATION, VIEWS, order, project
SRC = sys.argv[1]; OUT = os.path.join(HERE, 'sprite', 'layers'); os.makedirs(OUT, exist_ok=True)
CELL = C / CELLS; M = PPM / CELL                       # pixels per map cell, cells per metre
MSL = Image.open(os.path.join(T, 'Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png')).convert('RGBA')
SIZE = float(re.search(r'<defName>HD_AGM114K_Proj</defName>.*?<drawSize>\(([\d.]+),', open(os.path.join(REPO, 'Defs/ModernWar/Items/Hellfire_ModernWar.xml'), encoding='utf8').read(), re.S)[1])
box = MSL.getbbox(); ALONG = (MSL.width / 2 - (box[1] + box[3]) / 2) / MSL.width * SIZE       # texture centre -> middle of the missile, toward the nose
RING = round(SIZE * 1.25, 3); load = lambda n: Image.open(os.path.join(SRC, n + '.png')).convert('RGBA')
LAYER = [(v, k) for v, (_, _, near) in VIEWS.items() for k in ('body', *(['body_open'] if near else []), 'door_l', 'door_r', 'wing_l', 'wing_r')]


def small(im):
    """outline.shrink of the whole canvas, worked out on the drawn part only."""
    x0, y0, x1, y1 = im.getbbox(); m = 8 * OVER; x0, y0 = ((max(0, q - m) // OVER) * OVER for q in (x0, y0)); n = min(-(-(max(x1 - x0, y1 - y0) + m) // OVER) * OVER, C * OVER); g = Image.new('RGBA', (C, C))
    g.paste(shrink(im.crop((x0, y0, x0 + n, y0 + n)), n // OVER), (x0 // OVER, y0 // OVER)); return g


def rim(im):
    """The black edge of one layer, worked out on its own box only."""
    a = alpha(im); w = OUTLINE * OVER; ys, xs = np.nonzero(a.any(1))[0], np.nonzero(a.any(0))[0]; q = np.s_[max(0, ys[0] - w - 2):ys[-1] + w + 3, max(0, xs[0] - w - 2):xs[-1] + w + 3]
    o = np.zeros_like(a); o[q] = grow(a[q], w); return black(o)


NAME = {'top': '', 'east': 'East', 'west': 'West'}
def file(v, k): return os.path.join(OUT, f'RAH66_{NAME[v]}{"".join(q.title() for q in k.split("_"))}.png')


def solid(im): q = np.array(im); q[q[..., 3] <= 127] = 0; return q


def one_view(v):
    """Writes the pictures of one view and returns the check: every state, the fills laid over each other against the aircraft rendered in one piece, pixel by
    pixel at the full render size. Where the engine deck covers the root of a wing or door that is laid over the body, that part is cut from the wing or door."""
    whole = {}
    for w in (0, 1):
        for d in (0, 1): whole[w, d] = solid(load(f'{v}_whole_{w}{d}'))
    big = {}
    for k in (k for u, k in LAYER if u == v):
        q = solid(load(f'{v}_{k}'))
        if k.startswith(('wing', 'door')) and VIEWS[v][2] in (None, k[-1]) and (v, k[:4]) != ('top', 'door'): q[(q != whole[(1, 0) if k[0] == 'w' else (0, 1)]).any(-1)] = 0
        big[k] = q
    bad = {}
    for (w, d), t in whole.items():
        f = np.zeros_like(t)
        for k in order(v, w, d):
            if k in big: m = big[k][..., 3] > 0; f[m] = big[k][m]
        bad[f'{v} wings={w} doors={d}'] = int((t != f).any(-1).sum())
    for k, q in big.items(): im = Image.fromarray(q, 'RGBA'); small(im).save(file(v, k)); small(rim(im)).save(file(v, k + '_outline'))
    small(load(v + '_hub')).save(file(v, 'hub')); return bad


if len(sys.argv) > 2: print(json.dumps(one_view(sys.argv[2]))); sys.exit()
jobs = [subprocess.Popen([sys.executable, __file__, SRC, v], stdout=subprocess.PIPE, text=True) for v in VIEWS]; CHECK = {}

m = Image.new('RGBA', (640, 640)); m.paste(MSL.resize((512, 512)), (64, 64)); ring = shrink(black(grow(alpha(m), OUTLINE / CELL / SIZE * 512)), 512)

# --- where the missiles hang, in cells from the draw position: to starboard, toward the nose, up. Wings first, lower before upper, then the bays from the outside in
FIRE = [f'{n}_{k}' for n in ('wing_3', 'wing_1', 'wing_4', 'wing_2', 'bay_3', 'bay_2', 'bay_1') for k in 'rl']
def swung(p):
    """Bay missile with its door open."""
    h = np.array(P.PIVOT['door_r']); a, b = math.radians(P.DOOR_PITCH), math.radians(-P.OPEN)
    X = np.array([[1, 0, 0], [0, math.cos(a), -math.sin(a)], [0, math.sin(a), math.cos(a)]]); Y = np.array([[math.cos(b), 0, math.sin(b)], [0, 1, 0], [-math.sin(b), 0, math.cos(b)]]); return X @ Y @ X.T @ (np.array(p) - h) + h
rails = []
for n, node, p, _ in P.MOUNTS:
    q = swung(p) if node == 'door' else p
    for k, s in (('r', 1), ('l', -1)): rails.append(dict(name=f'{n}_{k}', z=float(q[2]), fire=FIRE.index(f'{n}_{k}'), at=(round(float(s * q[0]) * M, 3), round(float((q[1] - CENTRE_Y) * M - ALONG), 3), round(float((q[2] - CENTRE_Z) * M), 3))))
rails.sort(key=lambda r: (r['z'], r['at'][0]))
def on_screen(p, view): return project((p[0], p[1] + CENTRE_Y, p[2] + CENTRE_Z), view)          # same turn for an offset in cells
def height(view): return math.sin(math.radians(SIDE_ELEVATION if VIEWS[view][2] else 90))       # how flat a level disc looks


# --- main rotor: blades of parts.PLAN, five, anticlockwise, with a smear behind each and a paler after-image between them. One round picture, flattened by the view
ROTOR_CELLS, ROTOR_PIXELS, Z, STEPS = 10, 640, 3, 80
def fade(f): return 1 - f * f * (3 - 2 * f)


def spinning(plan, count, turn, smear, peaks, at, size, colour):
    """at(r, w) -> pixel, for a point r along the blade and w ahead of it, both already turned to the angle given."""
    images = []; edge = [(r, a) for r, a, _ in plan] + [(r, -b) for r, _, b in plan[::-1]]; step_angle = 360 / count
    for first, peak in zip((0, step_angle / 2), peaks):
        im = Image.new('L', (size * Z, size * Z)); g = ImageDraw.Draw(im); images.append(im)
        for step in range(STEPS, -1, -1):
            for b in range(count):
                a = math.radians(turn + first + step_angle * b - smear * step / STEPS); c, s = math.cos(a), math.sin(a)
                g.polygon([tuple(q * Z for q in at(r * c - w * s, r * s + w * c)) for r, w in edge], fill=round(peak * fade(step / STEPS)))
    f = Image.new('RGBA', (size, size), (*colour, 0)); f.putalpha(Image.fromarray(np.maximum(*map(np.array, images))).resize((size, size), Image.LANCZOS)); return f


BLADE = ((.42, .16, .16), (.74, .26, .27), (1.10, .22, .30), *P.PLAN)
def rotor(k): return spinning(BLADE, 5, 90 + 18 * k, 18, (229, 105), lambda x, y: (ROTOR_PIXELS / 2 + x * PPM, ROTOR_PIXELS / 2 - y * PPM), ROTOR_PIXELS, (58, 58, 58))


def fan(view, k):
    """The eight fan blades as the view sees them, only where they show through the duct."""
    n = 192; c, s = math.cos(math.radians(P.CANT)), math.sin(math.radians(P.CANT)); x0, y0, z0 = P.PIVOT['fan']; X, Y = project((x0, y0, z0), view); left, top = round(C / 2 + X * PPM - n / 2), round(C / 2 - Y * PPM - n / 2)
    def at(a, b): X, Y = project((x0 - s * b, y0 + a, z0 + c * b), view); return C / 2 + X * PPM - left, C / 2 - Y * PPM - top
    hub = [(at(.23 * math.cos(a), .23 * math.sin(a))) for a in np.linspace(0, 2 * math.pi, 24, False)]
    f = spinning(((.20, .07, .07), (.68, .07, .07)), 8, 11.25 * k, 16, (230, 110), at, n, (112, 112, 112)); g = Image.new('RGBA', (n * Z, n * Z)); ImageDraw.Draw(g).polygon([(x * Z, y * Z) for x, y in hub], fill='#555555'); f.alpha_composite(shrink(g, n)); mask = np.array(small(load(f'{view}_fan_mask')).crop((left, top, left + n, top + n)), float); q = np.array(f)
    q[..., 3] = (q[..., 3] * mask[..., 0] / 255 * mask[..., 3] / 255).astype(np.uint8); g = Image.new('RGBA', (C, C)); g.paste(Image.fromarray(q, 'RGBA'), (left, top)); return g


with ThreadPoolExecutor(4) as pool:
    ROTOR = list(pool.map(rotor, range(4))); FAN = dict(zip([(v, k) for v in ('east', 'west') for k in range(4)], pool.map(lambda a: fan(*a), [(v, k) for v in ('east', 'west') for k in range(4)])))

for j in jobs:
    out = j.communicate()[0]; assert j.returncode == 0, 'a view failed'; CHECK.update(json.loads(out))
print('layer check, differing pixels of', (C * OVER) ** 2, CHECK)
FILL = {k: Image.open(file(*k)).convert('RGBA') for k in LAYER}; EDGE = {(v, k): Image.open(file(v, k + '_outline')).convert('RGBA') for v, k in LAYER}; HUB = {v: Image.open(file(v, 'hub')).convert('RGBA') for v in VIEWS}
HEAD = (0, round(-CENTRE_Y * M, 3), round((P.Z - CENTRE_Z) * M, 3))


SIZED = {}                                             # drawn part of a picture, already scaled; holds the picture too, so that its id stays its own
def put(dst, im, size, off):
    """What Graphics.DrawMesh does with a plane: size and offset in cells."""
    c = CELL * dst.width / C; w, h = (round(q * c) for q in (size if isinstance(size, tuple) else (size, size)))
    if (id(im), w, h) not in SIZED: b = im.getbbox() or (0, 0, 1, 1); kx, ky = w / im.width, h / im.height; q = (max(0, b[0] - 3), max(0, b[1] - 3), min(im.width, b[2] + 3), min(im.height, b[3] + 3)); SIZED[id(im), w, h] = im, im.resize((round((q[2] - q[0]) * kx), round((q[3] - q[1]) * ky)), Image.BICUBIC, q), round(q[0] * kx), round(q[1] * ky)
    _, t, x, y = SIZED[id(im), w, h]; x += round(dst.width / 2 + off[0] * c - w / 2); y += round(dst.height / 2 - off[1] * c - h / 2); dst.alpha_composite(t, (max(0, x), max(0, y)), (max(0, -x), max(0, -y)))


TURNED = {a: (MSL.rotate(a), ring.rotate(a)) for a in (0, -90, 90)}
def frame(fired=0, view='top', wings=True, doors=True, turning=0, z=2):
    f = Image.new('RGBA', (C * z, C * z)); turn = {'top': 0, 'east': -90, 'west': 90}[view]; missile, edge = TURNED[turn]; todo = order(view, wings, doors)
    hang = {k: [r for r in rails if r['fire'] >= fired and r['name'][0] == {'b': 'b', 'm': 'w'}[k[0]] and r['name'][-1] == k[-1]] for k in todo if k.startswith(('bay', 'missiles'))}
    for v in hang.values():
        for r in v: put(f, edge, RING, on_screen(r['at'], view))
    for k in todo:
        if (view, k) in EDGE: put(f, EDGE[view, k], CELLS, (0, 0))
    for k in todo:
        if k in hang:
            for r in hang[k]: put(f, missile, SIZE, on_screen(r['at'], view))
        else: put(f, FILL[view, k], CELLS, (0, 0))
        if k.startswith('body') and turning is not None and view != 'top': put(f, FAN[view, turning], CELLS, (0, 0))
    if turning is not None: put(f, ROTOR[turning], (ROTOR_CELLS, ROTOR_CELLS * height(view)), on_screen(HEAD, view)); put(f, HUB[view], CELLS, (0, 0))
    return f


def dap(view):
    """The MH-60M DAP as the game puts it together, without missiles, for the scale and colour comparison."""
    f = Image.new('RGBA', (C * 2, C * 2)); d = os.path.join(T, 'Effects', 'CAS', 'MH60M'); n = {'top': '', 'east': 'East', 'west': 'West'}[view]; im = lambda k: Image.open(os.path.join(d, f'HD_MH60M_DAP_{k}.png')).convert('RGBA')
    for k in ('Outline', 'Body', *(['Near'] if n else [])): put(f, im(n + k), CELLS, (0, 0))
    k = height(view) / math.sin(math.radians(64)); hub = (0, 2.0 * M, (3.7 - 1.8) * M); r, u, _ = VIEWS[view]; h = [sum(a * b for a, b in zip(hub, e)) for e in (r, u)]
    put(f, im('Rotor1'), (16, 16 * k), (h[0] + (C / 2 - 596) / CELL, h[1] + (443 - C / 2) / CELL * k)); return f


if __name__ == '__main__':
    for k in range(4):
        ROTOR[k].save(os.path.join(OUT, f'RAH66_Rotor{k + 1}.png'))
        for v in ('east', 'west'): FAN[v, k].save(os.path.join(OUT, f'RAH66_{NAME[v]}Fan{k + 1}.png'))
    ring.save(os.path.join(OUT, 'RAH66_MissileOutline.png')); shrink(frame(), 256).save(os.path.join(OUT, 'RAH66_UI.png'))
    json.dump(dict(canvas=C, draw_size_cells=CELLS, cells_per_metre=round(M, 5), missile_draw_size=SIZE, missile_outline_draw_size=RING, rotor_draw_size=ROTOR_CELLS, rotor_centre=HEAD, rotor_flattening={v: round(height(v), 4) for v in VIEWS},
                   order={f'{v}{" wings" * w}{" doors open" * d}': order(v, w, d) for v in VIEWS for w in (0, 1) for d in (0, 1)}, missiles_starboard_nose_up_cells=[{k: r[k] for k in ('name', 'fire', 'at')} for r in rails],
                   layer_check_differing_pixels=CHECK), open(os.path.join(HERE, 'sprite', 'layers.json'), 'w'), indent=1)
    font = ImageFont.load_default(26); bg = (138, 143, 128, 255)
    def tile(f, crop, size, text=None):
        t = Image.new('RGBA', f.size, bg); t.alpha_composite(f); t = t.crop(crop).resize(size, Image.LANCZOS)
        if text: ImageDraw.Draw(t).text((12, 8), text, (0, 0, 0), font)
        return t.convert('RGB')
    sheet = lambda w, h: Image.new('RGB', (w, h), bg[:3]); save = lambda g, n: g.save(os.path.join(HERE, 'sprite', n)); full = (0, 0, 2 * C, 2 * C); mid = (704, 490, 1344, 1130)
    def page(name, w, h, tiles):
        """tiles: (picture maker, crop, size, text, place)"""
        g = sheet(w, h)
        with ThreadPoolExecutor(4) as pool:
            for im, q in zip(pool.map(lambda q: tile(q[0](), *q[1:4]), tiles), tiles): g.paste(im, q[4])
        save(g, name)


    F = lambda *a, **k: (lambda: frame(*a, **k)); wide = (0, 400, 2048, 1648)
    page('preview_top.png', 2400, 1200, [(F(), full, (1200, 1200), None, (0, 0))] + [(F(n, turning=None), mid, (400, 400), f'{14 - n} left', (1200 + i % 3 * 400, i // 3 * 400)) for i, n in enumerate((0, 2, 4, 6, 8, 14))]
         + [(F(), full, (400, 400), None, (1200, 800)), (F(), full, (200, 200), None, (1700, 900))])
    q = []; states = ((0, 1, 1, '14 left'), (4, 1, 1, '10 left'), (8, 1, 1, '6 left, wings empty'), (14, 1, 1, '0 left'), (8, 0, 1, 'no wings, doors open'), (8, 0, 0, 'no wings, doors closed'))
    for i, v in enumerate(('east', 'west')):
        near = (800, 780, 1600, 1380) if v == 'east' else (448, 780, 1248, 1380); q.append((F(view=v), wide, (1200, 731), v, (i * 1200, 0)))
        q += [(F(n, v, w, d, None), near, (600, 450), text, (i * 1200 + j % 2 * 600, 740 + j // 2 * 406)) for j, (n, w, d, text) in enumerate(states)]
    page('preview_side.png', 2400, 1960, q)
    page('preview_clean.png', 2400, 1200, [(F(14, wings=False, doors=False), full, (1200, 1200), 'clean, doors closed', (0, 0)), (F(8, wings=False), full, (1200, 1200), 'doors open', (1200, 0))])
    page('beside_mh60m.png', 2400, 1931, [(f, c, z, n, (x, y)) for x, n, top, east in ((0, 'MH-60M DAP', lambda: dap('top'), lambda: dap('east')), (1200, 'RAH-66', F(8), F(8, 'east'))) for f, c, z, y in ((top, full, (1200, 1200), 0), (east, wide, (1200, 731), 1200))])
    page('preview_rotor.png', 1600, 800, [q for k in range(4) for q in ((F(14, wings=False, doors=False, turning=k), full, (400, 400), f'frame {k + 1}', (k * 400, 0)), (F(14, 'east', False, False, k), full, (400, 400), None, (k * 400, 400)))])
