"""python sprite_compose.py layer_dir [out_dir]     Close air support sprite of the DAP: textures, rail table for the C# side, preview.
No missile art is made here: the missile is Textures/Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png at the draw size of its projectile def.
Textures go to ../../Textures/Effects/CAS/MH60M unless out_dir is given."""
import json, math, os, re, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.join(HERE, '..', '..'); T = os.path.join(REPO, 'Textures')
import arms
from sprite_view import CENTRE_Y, CENTRE_Z, HUB_SPAN, SIDE_ELEVATION, VIEWS, project
SRC = sys.argv[1]; OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(T, 'Effects', 'CAS', 'MH60M'); os.makedirs(OUT, exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']; C, ppm, W = v['canvas'], v['pixels_per_meter'], v['outline_pixels_1024']
CELL = C / v['draw_size_cells']; M = ppm / CELL                                # canvas pixels per map cell, cells per metre
MSL = Image.open(os.path.join(T, 'Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png')).convert('RGBA')
defs = open(os.path.join(REPO, 'Defs/ModernWar/Items/Hellfire_ModernWar.xml'), encoding='utf8').read()
SIZE = float(re.search(r'<defName>HD_AGM114K_Proj</defName>.*?<drawSize>\(([\d.]+),', defs, re.S)[1])
box = MSL.getbbox(); N = MSL.width; ALONG = (N / 2 - (box[1] + box[3]) / 2) / N * SIZE               # texture centre -> middle of the airframe, toward the nose
RING = round(SIZE * 1.25, 3)


def grow(a, r):
    """Round dilation of a boolean mask."""
    h, w = a.shape; o = np.zeros_like(a); c = np.pad(np.cumsum(a, 1), ((0, 0), (1, 0))); x = np.arange(w); q = int(r)
    for dy in range(-q, q + 1):
        k = int(math.sqrt(r * r - dy * dy)); row = c[:, np.minimum(x + k + 1, w)] - c[:, np.maximum(x - k, 0)] > 0
        o[max(0, dy):h + min(0, dy)] |= row[max(0, -dy):h + min(0, -dy)]
    return o


def black(mask): z = np.zeros(mask.shape + (4,), np.uint8); z[..., 3] = mask * 255; return Image.fromarray(z, 'RGBA')
def alpha(im): return np.array(im)[..., 3] > 127


def shrink(im, n):
    """Premultiplied, so transparent pixels do not darken the edge."""
    a = np.array(im, np.float32); a[..., :3] *= a[..., 3:] / 255
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize((n, n), Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al
    return Image.fromarray(np.clip(a + .5, 0, 255).astype(np.uint8), 'RGBA')


def layers(view):
    """Outline, Body and, for a side view, Near: the wing in front of the missiles."""
    body, near = (Image.open(p).convert('RGBA') if os.path.exists(p) else None for p in (os.path.join(SRC, f'{view}_{k}.png') for k in ('body', 'near')))
    solid = alpha(body) | (alpha(near) if near else False)
    L = {'Outline': black(grow(solid, 2 * W)), 'Body': body}
    if near: L['Near'] = near
    return {k: shrink(im, C) for k, im in L.items()}


NAME = {'top': '', 'east': 'East', 'west': 'West'}
SPRITE = {view: layers(view) for view in VIEWS}
for view, L in SPRITE.items():
    for k, im in L.items(): im.save(os.path.join(OUT, f'HD_MH60M_DAP_{NAME[view]}{k}.png'))
# the thick black edge of one missile, its own sprite so that it leaves with the missile
m = Image.new('RGBA', (640, 640)); m.paste(MSL.resize((512, 512)), (64, 64)); ring = shrink(black(grow(alpha(m), W / CELL / SIZE * 512)), 512)
ring.save(os.path.join(OUT, 'HD_MH60M_DAP_MissileOutline.png'))

# --- rails, in cells from the draw position: to starboard, toward the nose, up. Listed bottom to top.
st = {'inner': arms.INNER, 'outer': arms.OUTER}
# outer launchers first, then each column of the inner ones lower missile first; sides alternate
order = [f'hellfire_mount_{i}_{k}' for i in (5, 6, 3, 1, 4, 2) for k in 'rl']
rails = []
for sd, k in ((1, 'r'), (-1, 'l')):
    for name, s, _, p in arms.MOUNTS:
        rails.append(dict(z=round(p[2], 3), fire=order.index(f'{name}_{k}'), at=(round(sd * (st[s] + p[0]) * M, 3), round((p[1] - CENTRE_Y) * M - ALONG, 3), round((p[2] - CENTRE_Z) * M, 3))))
rails.sort(key=lambda r: (r['z'], r['at'][0]))
# the rotor frames keep the canvas of the transport's, seen by a camera at 64 degrees; stretched back to a circle
HUB = (0, round(-CENTRE_Y * M, 3), round((3.7 - CENTRE_Z) * M, 3)); hub = v['hub_pixel']


def rotor_plane(view):
    """Size and offset from the hub of the rotor texture, in cells, so that its disc is as flat as the view asks."""
    k = math.sin(math.radians(SIDE_ELEVATION if VIEWS[view][2] else 90)) / math.sin(math.radians(v['elevation_deg']))
    return (v['draw_size_cells'], round(v['draw_size_cells'] * k, 3)), (round((C / 2 - hub[0]) / CELL, 3), round((hub[1] - C / 2) / CELL * k, 3))


def on_screen(p, view): return project((p[0], p[1] + CENTRE_Y, p[2] + CENTRE_Z), view)       # same turn for an offset in cells


# main rotor, for the DAP only: the blades of parts.py (distance from the axis, leading and trailing edge offset in metres), turning counter-clockwise
PLAN = ((.3, .17, .355), (5.55, .17, .355), (5.60, .17, .405), (7.00, .17, .405), (7.05, .17, .355), (7.44, .17, .355), (8.03, -.10, .60))
SMEAR, STEPS, Z = 22, 110, 3                             # degrees behind the blade, in this many steps; supersampling
def fade(f): return 1 - f * f * (3 - 2 * f)


def rotor_head(turn):
    """The cross-shaped rotor head, smeared like the blades, over the dark swashplate."""
    a = np.array(Image.open(os.path.join(SRC, 'hub.png')).convert('RGBA'), np.float32) / 255; a[..., :3] *= a[..., 3:]; n = len(a); w = [fade(s / SMEAR) for s in range(SMEAR + 1)]
    planes = [Image.fromarray(a[..., i]) for i in range(4)]
    o = sum(w[s] * np.stack([np.array(p.rotate(turn - s, Image.BILINEAR)) for p in planes], -1) for s in range(SMEAR + 1)) / sum(w)
    o *= np.minimum(1.25, 1 / np.maximum(o[..., 3:], 1e-6)); o[..., :3] /= np.maximum(o[..., 3:], 1e-6)
    r = .5 / HUB_SPAN * n; g = Image.new('RGBA', (n, n)); ImageDraw.Draw(g).ellipse((n / 2 - r, n / 2 - r, n / 2 + r, n / 2 + r), fill='#1f1f1f')
    g.alpha_composite(Image.fromarray((np.clip(o, 0, 1) * 255 + .5).astype(np.uint8), 'RGBA')); return g


def blades(plan, turn, smear, peaks, centre, scale, squash, n):
    """Coverage of four blades with their smear, and of paler after-images half way between, on n pixels square."""
    images = []; edge = [(r, a) for r, a, _ in plan] + [(r, -b) for r, _, b in plan[::-1]]
    for first, peak in zip((0, 45), peaks):
        im = Image.new('L', (n * Z, n * Z)); g = ImageDraw.Draw(im); images.append(im)
        for step in range(STEPS, -1, -1):                # faintest first, the blade itself last
            for blade in range(4):
                a = math.radians(turn + first + 90 * blade - smear * step / STEPS); c, s = math.cos(a), math.sin(a)
                g.polygon([((centre[0] + (r * c - w * s) * scale) * Z, (centre[1] - (r * s + w * c) * scale * squash) * Z) for r, w in edge], fill=round(peak * fade(step / STEPS)))
    f = Image.new('RGBA', (n, n), (58, 58, 58, 0)); f.putalpha(Image.fromarray(np.maximum(*map(np.array, images))).resize((n, n), Image.LANCZOS)); return f


def rotor_frame(k):
    """Squashed for a camera at 64 degrees like the transport's frames."""
    q = math.sin(math.radians(v['elevation_deg'])); turn = 45 + 22.5 * (k - 1); f = blades(PLAN, turn, SMEAR, (229, 113), hub, ppm, q, C)
    w, h = round(HUB_SPAN * ppm), round(HUB_SPAN * ppm * q); f.alpha_composite(rotor_head(turn).resize((w, h), Image.LANCZOS), (round(hub[0] - w / 2), round(hub[1] - h / 2))); return f


# tail rotor, on the starboard side and canted 20 degrees: one round picture, flattened by the game as each view asks
TAIL_PLAN = ((.06, .05, .05), (.30, .05, .05), (.58, .07, .09), (.80, .07, .19), (1.62, .07, .19)); TAIL_SPAN, TAIL_PIXELS, CANT = 3.5, 256, math.radians(20)
TAIL_HUB = (round(.37 * M, 3), round((-10.25 - CENTRE_Y) * M, 3), round((3.79 - CENTRE_Z) * M, 3))


def tail_size(view):
    d = (-math.sin(CANT), 0, math.cos(CANT)); r, u, _ = VIEWS[view]; along = [abs(sum(a * b for a, b in zip(d, e))) for e in (r, u)]     # the disc's other axis lies along the fuselage
    return tuple(round(TAIL_SPAN * M * k, 3) for k in ((along[0], 1) if view == 'top' else (1, along[1])))


def tail_frame(k):
    n = TAIL_PIXELS; f = blades(TAIL_PLAN, 45 + 22.5 * (k - 1), 34, (215, 120), (n / 2, n / 2), n / TAIL_SPAN, 1, n)
    g = Image.new('RGBA', (n * Z, n * Z)); r = .13 / TAIL_SPAN * n * Z; o = n * Z / 2; ImageDraw.Draw(g).ellipse((o - r, o - r, o + r, o + r), fill='#454545'); f.alpha_composite(shrink(g, n)); return f


rotors = [rotor_frame(k) for k in (1, 2, 3, 4)]
for k, im in enumerate(rotors, 1): im.save(os.path.join(OUT, f'HD_MH60M_DAP_Rotor{k}.png'))
tails = [tail_frame(k) for k in (1, 2, 3, 4)]
for k, im in enumerate(tails, 1): im.save(os.path.join(OUT, f'HD_MH60M_DAP_TailRotor{k}.png'))


def put(dst, im, size, off):
    """What Graphics.DrawMesh does with a plane: size and offset in cells."""
    c = CELL * dst.width / C; w, h = (size if isinstance(size, tuple) else (size, size)); w, h = round(w * c), round(h * c)
    t = Image.new('RGBA', dst.size); t.paste(im.resize((w, h), Image.BICUBIC), (round(dst.width / 2 + off[0] * c - w / 2), round(dst.height / 2 - off[1] * c - h / 2))); dst.alpha_composite(t)


def frame(fired, rotor=False, view='top', z=2):
    f = Image.new('RGBA', (C * z, C * z)); S = v['draw_size_cells']; on = [r for r in rails if r['fire'] >= fired]; L = SPRITE[view]
    turn = {'top': 0, 'east': -90, 'west': 90}[view]; missile, edge = MSL.rotate(turn), ring.rotate(turn); sign = {'r': 1, 'l': -1}.get(VIEWS[view][2], 0)
    for r in on: put(f, edge, RING, on_screen(r['at'], view))
    put(f, L['Outline'], S, (0, 0))
    for r in on:
        if r['at'][0] * sign <= 0: put(f, missile, SIZE, on_screen(r['at'], view))
    if rotor and sign < 0: put(f, tails[0], tail_size(view), on_screen(TAIL_HUB, view))       # behind the fin
    put(f, L['Body'], S, (0, 0))
    if rotor and sign >= 0: put(f, tails[0], tail_size(view), on_screen(TAIL_HUB, view))
    if sign:
        for r in on:
            if r['at'][0] * sign > 0: put(f, missile, SIZE, on_screen(r['at'], view))
        put(f, L['Near'], S, (0, 0))
    if rotor: size, at = rotor_plane(view); h = on_screen(HUB, view); put(f, rotors[0], size, (h[0] + at[0], h[1] + at[1]))
    return f


if __name__ == '__main__':
    shrink(frame(0, True), 256).save(os.path.join(OUT, 'HD_MH60M_DAP_UI.png'))
    print('// x, y in cells at draw size', v['draw_size_cells'], '- bottom to top'); [print(f"new Rail({r['at'][0]}f, {r['at'][1]}f, {r['at'][2]}f, {r['fire']}),") for r in rails]
    print('missile', SIZE, 'ring', RING, 'hub', HUB, 'rotor from above', rotor_plane('top'), 'from the side', rotor_plane('east'))
    print('tail rotor hub', TAIL_HUB, 'size', {view: tail_size(view) for view in VIEWS})
    font = ImageFont.load_default(26); bg = (138, 143, 128, 255)
    def tile(f, crop, size): t = Image.new('RGBA', f.size, bg); t.alpha_composite(f); return t.crop(crop).resize(size, Image.LANCZOS)
    g = Image.new('RGB', (2400, 1200), bg[:3]); g.paste(tile(frame(0, True), (0, 0, 2048, 2048), (1200, 1200)).convert('RGB'), (0, 0))
    for i, fired in enumerate((0, 2, 4, 6, 8, 12)):
        t = tile(frame(fired), (664, 500, 1384, 1220), (400, 400)); ImageDraw.Draw(t).text((12, 8), f'{12 - fired} left', (0, 0, 0), font); g.paste(t.convert('RGB'), (1200 + i % 3 * 400, i // 3 * 400))
    a = tile(frame(0, True), (0, 0, 2048, 2048), (400, 400)); g.paste(a.convert('RGB'), (1200, 800))          # about the size on screen when zoomed in
    g.paste(a.resize((200, 200), Image.LANCZOS).convert('RGB'), (1700, 900)); g.save(os.path.join(HERE, 'sprite', 'preview_dap.png'))
    g = Image.new('RGB', (2400, 1500), bg[:3])
    for i, view in enumerate(('east', 'west')):
        g.paste(tile(frame(0, True, view), (0, 240, 2048, 1488), (1200, 731)).convert('RGB'), (i * 1200, 0))
        for k, fired in enumerate((0, 6, 12)):
            t = tile(frame(fired, view=view), (724, 674, 1424, 1374) if i == 0 else (624, 674, 1324, 1374), (400, 400)); ImageDraw.Draw(t).text((12, 8), f'{12 - fired} left', (0, 0, 0), font); g.paste(t.convert('RGB'), (i * 1200 + k * 400, 740))
        g.paste(tile(frame(0, True, view), (0, 240, 2048, 1488), (400, 244)).convert('RGB'), (i * 1200 + 400, 1180))
    g.save(os.path.join(HERE, 'sprite', 'preview_dap_side.png'))
