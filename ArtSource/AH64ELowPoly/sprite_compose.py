"""python sprite_compose.py layer_dir name [out_dir]     Sprites of one loadout: layers, rotor frames, rail table and previews.
No missile art is made here: the missile is Textures/Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png at the draw size of its projectile def.
Everything goes to sprite/; nothing is written into the game's Textures yet. Drawing order from above:
missile outlines, Outline, Gun, missiles, Body, tail rotor, rotor, Radar. From the side: missile outlines, Outline, far missiles, (east) tail rotor,
Body, (west) tail rotor, near inner missiles, NearInner, near outer missiles, NearOuter, rotor, Radar."""
import json, math, os, re, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.join(HERE, '..', '..'); T = os.path.join(REPO, 'Textures')
import arms, parts as P
from outline import alpha, black, grow, shrink
from sprite_view import C, CELLS, CENTRE_Y, CENTRE_Z, GUN_SPAN, HUB_SPAN, INNER_LINE, LINE, PPM, SIDE_ELEVATION, VIEWS, project
SRC, KIT = sys.argv[1:3]; OUT = sys.argv[3] if len(sys.argv) > 3 else os.path.join(HERE, 'sprite'); os.makedirs(OUT, exist_ok=True)
CELL = C / CELLS; M = PPM / CELL                                               # canvas pixels per map cell, cells per metre
MSL = Image.open(os.path.join(T, 'Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png')).convert('RGBA')
defs = open(os.path.join(REPO, 'Defs/ModernWar/Items/Hellfire_ModernWar.xml'), encoding='utf8').read()
SIZE = float(re.search(r'<defName>HD_AGM114K_Proj</defName>.*?<drawSize>\(([\d.]+),', defs, re.S)[1])
box = MSL.getbbox(); N = MSL.width; ALONG = (N / 2 - (box[1] + box[3]) / 2) / N * SIZE               # texture centre -> middle of the airframe, toward the nose
RING = round(SIZE * 1.25, 3); PRE = f'HD_AH64E_{KIT}_'; NAME = {'top': '', 'east': 'East', 'west': 'West'}


def load(n):
    p = os.path.join(SRC, n + '.png'); return Image.open(p).convert('RGBA') if os.path.exists(p) else None


def visible(layer, whole):
    """Only the texels of a layer that nothing covers in the whole picture: a wing root inside the hull must not be drawn over it."""
    a, b = np.array(layer), np.array(whole); a[(np.abs(a.astype(int) - b).max(-1) > 2)] = 0; return Image.fromarray(a, 'RGBA')


def layers(view):
    L = {'Body': load(view + '_body')}
    for k, s in (('Inner', 'sum_body_inner'), ('Outer', 'sum_airframe')):
        im = load(f'{view}_{k.lower()}')
        if im: L['Near' + k] = visible(im, load(f'{view}_{s}'))
    whole = Image.new('RGBA', L['Body'].size)
    for im in L.values(): whole.alpha_composite(im)
    radar = load(view + '_radar'); full = whole.copy(); full.alpha_composite(radar)
    for n, im in (('sum_airframe', whole), ('sum_all', full)):
        d = np.abs(np.array(im).astype(int) - np.array(load(f'{view}_{n}'))).max(-1) > 2; assert not d.any(), f'{view}: {d.sum()} texels differ from {n}'
    print('layers add up:', KIT, view, [*L, 'Radar'])
    r = black(grow(alpha(radar), 2 * INNER_LINE)); r.alpha_composite(radar)
    return {k: shrink(im, C) for k, im in ({'Outline': black(grow(alpha(whole), 2 * LINE))} | L | {'Radar': r}).items()}


SPRITE = {view: layers(view) for view in VIEWS}
for view, L in SPRITE.items():
    for k, im in L.items():
        im.save(os.path.join(OUT, f'HD_AH64E_{NAME[view]}Radar.png' if k == 'Radar' else f'{PRE}{NAME[view]}{k}.png'))
# the thick black edge of one missile, its own sprite so that it leaves with the missile
m = Image.new('RGBA', (640, 640)); m.paste(MSL.resize((512, 512)), (64, 64)); ring = shrink(black(grow(alpha(m), LINE / CELL / SIZE * 512)), 512); ring.save(os.path.join(OUT, 'HD_AH64E_MissileOutline.png'))
# the gun from above, muzzle up, its pivot in the middle
g = load('gun'); q = black(grow(alpha(g), 4 * INNER_LINE)); q.alpha_composite(g); GUN = shrink(q, 256); GUN.save(os.path.join(OUT, 'HD_AH64E_Gun.png'))
GUN_AT = tuple(round(a * M, 3) for a in (P.PIVOT['gun'][0], P.PIVOT['gun'][1] - CENTRE_Y, P.PIVOT['gun'][2] - CENTRE_Z))

# --- rails, in cells from the draw position: to starboard, toward the nose, up. Listed bottom to top.
# outer launchers first, then the inner ones; in each column the lower missile first; sides alternate
used = {w.split('_')[1] for w in arms.LOADOUTS[KIT.lower()] if w.startswith('m299')} - {w.split('_')[1] for w in arms.LOADOUTS[KIT.lower()] if w.startswith('dagr')}
order = [f'hellfire_mount_{i}_{k}' for st, ids in (('outer', (7, 5, 8, 6)), ('inner', (3, 1, 4, 2))) if st in used for i in ids for k in 'rl']
rails = []
for sd, k in ((1, 'r'), (-1, 'l')):
    for name, st, _, p in arms.MOUNTS:
        if st in used: rails.append(dict(z=round(p[2], 3), st=st, fire=order.index(f'{name}_{k}'), at=(round(sd * (P.STATION[st] + p[0]) * M, 3), round((p[1] - CENTRE_Y) * M - ALONG, 3), round((p[2] - CENTRE_Z) * M, 3))))
rails.sort(key=lambda r: (r['z'], r['at'][0])); FULL = len(rails)
def on_screen(p, view): return project((p[0], p[1] + CENTRE_Y, p[2] + CENTRE_Z), view)       # same turn for an offset in cells


# --- rotors: round pictures seen along their axis, flattened by the game as each view asks
SMEAR, STEPS, Z = 22, 110, 3                             # degrees behind the blade, in this many steps; supersampling
HUB = tuple(round(a * M, 3) for a in (0, -CENTRE_Y, P.PIVOT['main_rotor'][2] - CENTRE_Z)); TAIL = tuple(round(a * M, 3) for a in (-.74, P.PIVOT['tail_rotor'][1] - CENTRE_Y, P.PIVOT['tail_rotor'][2] - CENTRE_Z))
PLAN = [(.86, .09, .09), *((r, -a, b) for r, a, b, _ in P.BLADE)]; TAIL_PLAN = ((.10, .045, .045), (.34, .05, .05), (.56, .12, .13), (1.40, .12, .13)); TAIL_SPAN, TAIL_PIXELS = 3.2, 256
def fade(f): return 1 - f * f * (3 - 2 * f)


def blades(plan, angles, after, smear, peaks, scale, n):
    """Coverage of the blades with their smear behind them, and of paler after-images `after` degrees on. Counter-clockwise."""
    images = []; edge = [(r, a) for r, a, _ in plan] + [(r, -b) for r, _, b in plan[::-1]]
    for first, peak in zip((0, after), peaks):
        im = Image.new('L', (n * Z, n * Z)); d = ImageDraw.Draw(im); images.append(im)
        for step in range(STEPS, -1, -1):                # faintest first, the blade itself last
            for b in angles:
                a = math.radians(b + first - smear * step / STEPS); co, si = math.cos(a), math.sin(a)
                d.polygon([((n / 2 + (r * co - w * si) * scale) * Z, (n / 2 - (r * si + w * co) * scale) * Z) for r, w in edge], fill=round(peak * fade(step / STEPS)))
    f = Image.new('RGBA', (n, n), (58, 58, 58, 0)); f.putalpha(Image.fromarray(np.maximum(*map(np.array, images))).resize((n, n), Image.LANCZOS)); return f


def rotor_head(turn):
    """The cross-shaped rotor head, smeared like the blades, over the dark swashplate."""
    a = np.array(load('hub'), np.float32) / 255; a[..., :3] *= a[..., 3:]; n = len(a); w = [fade(s / SMEAR) for s in range(SMEAR + 1)]
    planes = [Image.fromarray(a[..., i]) for i in range(4)]
    o = sum(w[s] * np.stack([np.array(p.rotate(turn - s, Image.BILINEAR)) for p in planes], -1) for s in range(SMEAR + 1)) / sum(w)
    o *= np.minimum(1.25, 1 / np.maximum(o[..., 3:], 1e-6)); o[..., :3] /= np.maximum(o[..., 3:], 1e-6)
    r = .37 / HUB_SPAN * n; g = Image.new('RGBA', (n, n)); ImageDraw.Draw(g).ellipse((n / 2 - r, n / 2 - r, n / 2 + r, n / 2 + r), fill='#1f1f1f')
    g.alpha_composite(Image.fromarray((np.clip(o, 0, 1) * 255 + .5).astype(np.uint8), 'RGBA')); return g


def rotor_frame(k):
    turn = 45 + 22.5 * (k - 1); f = blades(PLAN, [turn + 90 * i for i in range(4)], 45, SMEAR, (229, 113), PPM, C)
    w = round(HUB_SPAN * PPM); f.alpha_composite(rotor_head(turn).resize((w, w), Image.LANCZOS), (round(C / 2 - w / 2),) * 2); return f


def tail_frame(k):
    n = TAIL_PIXELS; t = 22.5 * (k - 1); f = blades(TAIL_PLAN, [t + a for a in (32.5, 147.5, 212.5, 327.5)], 45, 34, (215, 120), n / TAIL_SPAN, n)
    g = Image.new('RGBA', (n * Z, n * Z)); r = .10 / TAIL_SPAN * n * Z; o = n * Z / 2; ImageDraw.Draw(g).ellipse((o - r, o - r, o + r, o + r), fill='#454545'); f.alpha_composite(shrink(g, n)); return f


FLAT = math.sin(math.radians(SIDE_ELEVATION))
def rotor_size(view): return CELLS, round(CELLS * (FLAT if VIEWS[view][2] else 1), 3)
def tail_size(view): return tuple(round(a * M, 3) for a in ((TAIL_SPAN, TAIL_SPAN * FLAT) if VIEWS[view][2] else (.30, TAIL_SPAN)))   # edge on from above
rotors = [rotor_frame(k) for k in (1, 2, 3, 4)]; tails = [tail_frame(k) for k in (1, 2, 3, 4)]
for k, (a, b) in enumerate(zip(rotors, tails), 1): a.save(os.path.join(OUT, f'HD_AH64E_Rotor{k}.png')); b.save(os.path.join(OUT, f'HD_AH64E_TailRotor{k}.png'))


def put(dst, im, size, off):
    """What Graphics.DrawMesh does with a plane: size and offset in cells."""
    c = CELL * dst.width / C; w, h = (size if isinstance(size, tuple) else (size, size)); w, h = max(1, round(w * c)), max(1, round(h * c))
    x, y = round(dst.width / 2 + off[0] * c - w / 2), round(dst.height / 2 - off[1] * c - h / 2); a, b = max(0, -x), max(0, -y)
    dst.alpha_composite(im.resize((w, h), Image.BICUBIC), (x + a, y + b), (a, b))


def frame(fired=0, rotor=0, view='top', radar=True, aim=0, z=2):
    """rotor = frame number, 0 leaves the rotors out; aim = degrees the gun is turned to port, from above only."""
    f = Image.new('RGBA', (C * z, C * z)); on = [r for r in rails if r['fire'] >= fired]; L = SPRITE[view]
    turn = {'top': 0, 'east': -90, 'west': 90}[view]; missile, edge = MSL.rotate(turn), ring.rotate(turn); sign = {'r': 1, 'l': -1}.get(VIEWS[view][2], 0)
    tail = lambda: rotor and put(f, tails[rotor - 1], tail_size(view), on_screen(TAIL, view))
    def hang(pick): [put(f, missile, SIZE, on_screen(r['at'], view)) for r in on if pick(r)]
    for r in on: put(f, edge, RING, on_screen(r['at'], view))
    put(f, L['Outline'], CELLS, (0, 0))
    if not sign: put(f, GUN.rotate(aim, Image.BICUBIC), GUN_SPAN * M, GUN_AT)
    hang(lambda r: r['at'][0] * sign <= 0)
    if sign > 0: tail()                                  # on the port side: behind the fin seen from starboard
    put(f, L['Body'], CELLS, (0, 0))
    if sign <= 0: tail()
    if sign:
        for st in ('inner', 'outer'):
            hang(lambda r: r['at'][0] * sign > 0 and r['st'] == st); put(f, L['Near' + st.capitalize()], CELLS, (0, 0))
    if rotor: put(f, rotors[rotor - 1], rotor_size(view), on_screen(HUB, view))
    if radar: put(f, L['Radar'], CELLS, (0, 0))
    return f


if __name__ == '__main__':
    shrink(frame(0, 1), 256).save(os.path.join(OUT, PRE + 'UI.png'))
    json.dump(dict(draw_size_cells=CELLS, missile_size=SIZE, missile_outline_size=RING, rotor_hub=HUB, rotor_size={k: rotor_size(k) for k in VIEWS}, tail_rotor_hub=TAIL, tail_rotor_size={k: tail_size(k) for k in VIEWS}, gun_pivot=GUN_AT, gun_size=round(GUN_SPAN * M, 3),
                   rails=[dict(at=r['at'], station=r['st'], fire=r['fire']) for r in rails]), open(os.path.join(OUT, f'rails_{KIT}.json'), 'w'), indent=1)
    font = ImageFont.load_default(26); bg = (138, 143, 128, 255)
    def tile(f, crop, size, text=''):
        t = Image.new('RGBA', f.size, bg); t.alpha_composite(f); t = t.crop(crop).resize(size, Image.LANCZOS); ImageDraw.Draw(t).text((12, 8), text, (0, 0, 0), font); return t.convert('RGB')
    g = Image.new('RGB', (2400, 1200), bg[:3]); g.paste(tile(frame(0, 1), (0, 0, 2048, 2048), (1200, 1200)), (0, 0)); step = FULL // 4
    for i, fired in enumerate((0, step, 2 * step, 3 * step, FULL)): g.paste(tile(frame(fired), (664, 520, 1384, 1240), (400, 400), f'{FULL - fired} left'), (1200 + i % 3 * 400, i // 3 * 400))
    g.paste(tile(frame(0, radar=False, aim=70), (664, 380, 1384, 1100), (400, 400), 'no radar,\ngun turned'), (2000, 400))
    g.paste(tile(frame(0, 1), (0, 0, 2048, 2048), (400, 400)), (1200, 800)); g.paste(tile(frame(0, 1, radar=False), (0, 0, 2048, 2048), (400, 400)), (1600, 800)); g.paste(tile(frame(0, 1), (0, 0, 2048, 2048), (200, 200)), (2100, 900))
    g.save(os.path.join(OUT, f'preview_{KIT.lower()}_top.png'))
    g = Image.new('RGB', (2400, 1500), bg[:3])
    for i, view in enumerate(('east', 'west')):
        g.paste(tile(frame(0, 1, view), (0, 200, 2048, 1448), (1200, 731)), (i * 1200, 0)); a = (660, 700, 1360, 1400) if i == 0 else (690, 700, 1390, 1400)
        for k, fired in enumerate((0, FULL // 2, FULL)): g.paste(tile(frame(fired, view=view), a, (400, 400), f'{FULL - fired} left'), (i * 1200 + k * 400, 740))
        g.paste(tile(frame(0, 1, view), (0, 200, 2048, 1448), (400, 244)), (i * 1200 + 100, 1180)); g.paste(tile(frame(0, 1, view, radar=False), (0, 200, 2048, 1448), (400, 244)), (i * 1200 + 620, 1180))
    g.save(os.path.join(OUT, f'preview_{KIT.lower()}_side.png'))
