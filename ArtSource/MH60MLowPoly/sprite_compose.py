"""python sprite_compose.py layer_dir [out_dir]     Close air support sprite of the DAP: textures, rail table for the C# side, preview.
No missile art is made here: the missile is Textures/Weapons/ModernWar/Projectiles/HD_AGM114K_proj_off.png at the draw size of its projectile def.
Textures go to ../../Textures/Effects/CAS/MH60M unless out_dir is given."""
import json, math, os, re, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.join(HERE, '..', '..'); T = os.path.join(REPO, 'Textures')
import arms
from sprite_view import CENTRE_Y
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


body = Image.open(os.path.join(SRC, 'body.png')).convert('RGBA'); edge = black(grow(alpha(body), 2 * W))
# tail rotor: canted 20 degrees, so from above its spinning disc is a narrow ellipse (colours of HD_MH60M_WingFly)
disc = Image.new('RGBA', body.size); cx, cy = C + .37 * 2 * ppm, C + (CENTRE_Y + 10.25) * 2 * ppm; rx, ry = 1.66 * math.sin(math.radians(20)) * 2 * ppm, 1.66 * 2 * ppm
ImageDraw.Draw(disc).ellipse((cx - rx, cy - ry, cx + rx, cy + ry), (120, 122, 118, 120), (62, 64, 60, 215), 14)
body.alpha_composite(disc)
L = {'Outline': shrink(edge, C), 'Body': shrink(body, C)}
for k, im in L.items(): im.save(os.path.join(OUT, f'HD_MH60M_DAP_{k}.png'))
# the thick black edge of one missile, its own sprite so that it leaves with the missile
m = Image.new('RGBA', (640, 640)); m.paste(MSL.resize((512, 512)), (64, 64)); ring = shrink(black(grow(alpha(m), W / CELL / SIZE * 512)), 512)
ring.save(os.path.join(OUT, 'HD_MH60M_DAP_MissileOutline.png'))

# --- rails, in cells from the draw position: x to starboard, y toward the nose. Listed bottom to top.
st = {'inner': arms.INNER, 'outer': arms.OUTER}
# outer launchers first, then each column of the inner ones lower missile first; sides alternate
order = [f'hellfire_mount_{i}_{k}' for i in (5, 6, 3, 1, 4, 2) for k in 'rl']
rails = []
for sd, k in ((1, 'r'), (-1, 'l')):
    for name, s, _, p in arms.MOUNTS:
        rails.append(dict(z=round(p[2], 3), fire=order.index(f'{name}_{k}'), at=(round(sd * (st[s] + p[0]) * M, 3), round((p[1] - CENTRE_Y) * M - ALONG, 3))))
rails.sort(key=lambda r: (r['z'], r['at'][0]))
# main rotor: the spinning frames of the transport sprite, drawn for a camera at 64 degrees; stretched back to a circle
squash = math.sin(math.radians(v['elevation_deg'])); hub = v['hub_pixel']
ROTOR = dict(size=(v['draw_size_cells'], round(v['draw_size_cells'] / squash, 3)),
             at=(round((C / 2 - hub[0]) / CELL, 3), round((hub[1] - C / 2) / CELL / squash, 3)), hub=(0, round(-CENTRE_Y * M, 3)))


def rotor_frame(k):
    """Frame k of the transport's rotor without its yellow bands, for the DAP only."""
    a = np.array(Image.open(os.path.join(T, f'Effects/Aircraft/MH60M/HD_MH60M_{k}Fly.png')).convert('RGBA')).astype(float); c = a[..., :3]
    w = np.clip((c[..., 0] - c[..., 2] - 10) / 90, 0, 1)[..., None]; a[..., :3] = c * (1 - w) + 58 * w; a[..., 3] *= .9
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')


rotors = [rotor_frame(k) for k in (1, 2, 3, 4)]
for k, im in enumerate(rotors, 1): im.save(os.path.join(OUT, f'HD_MH60M_DAP_Rotor{k}.png'))


def put(dst, im, size, off):
    """What Graphics.DrawMesh does with a plane: size and offset in cells."""
    c = CELL * dst.width / C; w, h = (size if isinstance(size, tuple) else (size, size)); w, h = round(w * c), round(h * c)
    t = Image.new('RGBA', dst.size); t.paste(im.resize((w, h), Image.BICUBIC), (round(dst.width / 2 + off[0] * c - w / 2), round(dst.height / 2 - off[1] * c - h / 2))); dst.alpha_composite(t)


def frame(fired, rotor=False, z=2):
    f = Image.new('RGBA', (C * z, C * z)); S = v['draw_size_cells']; on = [r for r in rails if r['fire'] >= fired]
    for r in on: put(f, ring, RING, r['at'])
    put(f, L['Outline'], S, (0, 0))
    for r in on: put(f, MSL, SIZE, r['at'])
    put(f, L['Body'], S, (0, 0))
    if rotor: put(f, rotors[0], ROTOR['size'], (ROTOR['hub'][0] + ROTOR['at'][0], ROTOR['hub'][1] + ROTOR['at'][1]))
    return f


if __name__ == '__main__':
    shrink(frame(0, True), 256).save(os.path.join(OUT, 'HD_MH60M_DAP_UI.png'))
    print('// x, y in cells at draw size', v['draw_size_cells'], '- bottom to top'); [print(f"new Rail({r['at'][0]}f, {r['at'][1]}f, {r['fire']}),") for r in rails]
    print('missile', SIZE, 'ring', RING, 'rotor', ROTOR)
    font = ImageFont.load_default(26); bg = (138, 143, 128, 255); tiles = []
    def tile(f, crop, size): t = Image.new('RGBA', f.size, bg); t.alpha_composite(f); return t.crop(crop).resize(size, Image.LANCZOS)
    g = Image.new('RGB', (2400, 1200), bg[:3]); g.paste(tile(frame(0, True), (0, 0, 2048, 2048), (1200, 1200)).convert('RGB'), (0, 0))
    for i, fired in enumerate((0, 2, 4, 6, 8, 12)):
        t = tile(frame(fired), (664, 500, 1384, 1220), (400, 400)); ImageDraw.Draw(t).text((12, 8), f'{12 - fired} left', (0, 0, 0), font); g.paste(t.convert('RGB'), (1200 + i % 3 * 400, i // 3 * 400))
    a = tile(frame(0, True), (0, 0, 2048, 2048), (400, 400)); g.paste(a.convert('RGB'), (1200, 800))          # about the size on screen when zoomed in
    g.paste(a.resize((200, 200), Image.LANCZOS).convert('RGB'), (1700, 900)); g.save(os.path.join(HERE, 'sprite', 'preview_dap.png'))
