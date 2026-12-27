"""python sprite_compose.py layer_dir [out_dir]     Game layers + where each existing AGM-114 texture goes (sprite/hellfire_layout.json) + previews.
No missile art is made here: the missile is Textures/Weapons/ModernWar/Projectiles/HD_AGM114K|L_proj_off.png at the draw size of its projectile def."""
import json, math, os, re, sys
sys.dont_write_bytecode = True
import numpy as np
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.join(HERE, '..', '..')
import arms
SRC = sys.argv[1]; OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, 'sprite'); os.makedirs(OUT, exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']; C, ppm, W = v['canvas'], v['pixels_per_meter'], v['outline_pixels_1024']
CELL = C / v['draw_size_cells']                                                # canvas pixels per map cell
TEX = 'Weapons/ModernWar/Projectiles/HD_AGM114%s_proj_off'
MSL = {k: Image.open(os.path.join(REPO, 'Textures', TEX % k + '.png')).convert('RGBA') for k in 'KL'}
defs = open(os.path.join(REPO, 'Defs/ModernWar/Items/Hellfire_ModernWar.xml'), encoding='utf8').read()
SIZE = float(re.search(r'<defName>HD_AGM114K_Proj</defName>.*?<drawSize>\(([\d.]+),', defs, re.S)[1])
box = MSL['K'].getbbox(); N = MSL['K'].width; ALONG = (N / 2 - (box[1] + box[3]) / 2) / N * SIZE      # texture centre -> middle of the airframe, toward the nose
OUTLINE_SIZE = round(SIZE * 1.25, 3)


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


big = {k: Image.open(os.path.join(SRC, k + '.png')).convert('RGBA') for k in ('under', 'body', 'rotor')}
bottom = black(grow(alpha(big['under']) | alpha(big['body']), 2 * W)); bottom.alpha_composite(big['under'])
L = {'Bottom': shrink(bottom, C), 'Body': shrink(big['body'], C)}
for k, im in L.items(): im.save(os.path.join(OUT, f'HD_MH60M_Hellfire_{k}.png'))
# the thick black edge of one missile, its own sprite so that it leaves with the missile
m = Image.new('RGBA', (640, 640)); m.paste(MSL['K'].resize((512, 512)), (64, 64)); ring = shrink(black(grow(alpha(m), W / CELL / SIZE * 512)), 512)
ring.save(os.path.join(OUT, 'HD_AGM114_RailOutline.png'))

# --- rails -> offsets from the aircraft's draw position, in cells (x east = nose, z north), aircraft facing east
e = math.radians(v['elevation_deg']); st = {'inner': arms.INNER, 'outer': arms.OUTER}; tilt = math.degrees(math.atan(math.tan(math.radians(2)) * math.cos(e)))
rails = []
for sd, k in ((1, 'r'), (-1, 'l')):
    for name, s, _, p in arms.MOUNTS:
        x = sd * (st[s] + p[0]); px = v['hub_pixel'][0] + p[1] * ppm; py = v['hub_pixel'][1] - ((p[2] - 3.6) * math.cos(e) - x * math.sin(e)) * ppm
        a = math.radians(tilt)
        rails.append(dict(name=f'{name}_{k}', launcher='M299' if s == 'inner' else 'M310', depth=round(x * math.cos(e) + p[2] * math.sin(e), 3),
                          missile_centre=[round((px - C / 2) / CELL, 3), round((C / 2 - py) / CELL, 3)],
                          draw_offset=[round((px - C / 2) / CELL - ALONG * math.cos(a), 3), round((C / 2 - py) / CELL - ALONG * math.sin(a), 3)]))
# outer launchers first, sides alternating, so the load stays even
order = [f'hellfire_mount_{i}_{k}' for i in (5, 6, 3, 4, 1, 2) for k in 'rl']
for r in rails: r['fire_order'] = order.index(r['name']) + 1
rails.sort(key=lambda r: r['depth'])
json.dump(dict(note='Aircraft facing east, no tilt. Turn every offset with the aircraft rotation. Draw layers bottom to top, and the missiles in the order of this list.',
               aircraft_draw_size=v['draw_size_cells'], missile_textures=[TEX % k for k in 'KL'], missile_draw_size=SIZE, missile_angle_deg=round(90 - tilt, 2),
               outline_texture='HD_AGM114_RailOutline', outline_draw_size=OUTLINE_SIZE,
               layers=['outline of every loaded missile', 'HD_MH60M_Hellfire_Bottom', 'loaded missiles', 'HD_MH60M_Hellfire_Body', 'rotors'],
               rails=rails), open(os.path.join(OUT, 'hellfire_layout.json'), 'w'), indent=1)


def put(dst, im, size, off, z=2):
    """What Graphics.DrawMesh does with a square plane: size in cells, offset in cells, turned clockwise by missile_angle_deg."""
    n = dst.width; c = CELL * n / C; f = im.width / (size * c); t = math.radians(90 - tilt); cx, cy = n / 2 + off[0] * c, n / 2 - off[1] * c
    ca, sa = math.cos(t) * f, math.sin(t) * f
    dst.alpha_composite(im.transform((n, n), Image.AFFINE, (ca, sa, im.width / 2 - ca * cx - sa * cy, -sa, ca, im.width / 2 + sa * cx - ca * cy), Image.BICUBIC))


def frame(loaded, kind=lambda r: 'K', rotor=False, z=2):
    """loaded = names of rails that still hold a missile."""
    n = C * z; f = Image.new('RGBA', (n, n)); up = {k: im.resize((n, n), Image.BICUBIC) for k, im in L.items()}; on = [r for r in rails if r['name'] in loaded]
    for r in on: put(f, ring, OUTLINE_SIZE, r['draw_offset'])
    f.alpha_composite(up['Bottom'])
    for r in on: put(f, MSL[kind(r)], SIZE, r['draw_offset'])
    f.alpha_composite(up['Body'])
    if rotor: f.alpha_composite(big['rotor'].resize((n, n)))
    return f


if __name__ == '__main__':
    from PIL import ImageDraw, ImageFont
    font = ImageFont.load_default(26); bg = (138, 143, 128, 255); tiles = []
    for fired in (0, 1, 4, 8, 12):
        f = frame(order[fired:]); t = Image.new('RGBA', f.size, bg); t.alpha_composite(f); t = t.crop((800, 540, 1800, 1360)); ImageDraw.Draw(t).text((14, 10), f'{12 - fired} left', (0, 0, 0), font); tiles.append(t)
    f = frame(order, rotor=True); t = Image.new('RGBA', f.size, bg); t.alpha_composite(f); t = t.crop((0, 200, 2048, 1600)).resize((1000, 684), Image.LANCZOS); u = Image.new('RGBA', (1000, 820), bg); u.paste(t, (0, 68)); tiles.insert(0, u)
    g = Image.new('RGB', (3000, 1640))
    for i, t in enumerate(tiles): g.paste(t.convert('RGB'), (i % 3 * 1000, i // 3 * 820))
    g.resize((2100, 1148), Image.LANCZOS).save(os.path.join(OUT, 'preview_hellfire.png'))
    print('rails', len(rails), 'size', SIZE, 'length cells', round((box[3] - box[1]) / N * SIZE, 3), 'metres', round((box[3] - box[1]) / N * SIZE * CELL / ppm, 3), 'tilt', round(tilt, 2))
