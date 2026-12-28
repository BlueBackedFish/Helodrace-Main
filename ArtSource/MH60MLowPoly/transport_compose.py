"""python transport_compose.py fde_layer_dir black_layer_dir     Transport sprite: textures in both paints and sprite/preview_transport.png.
Run sprite_compose.py first: the spinning rotors are taken from the DAP textures. The door is drawn in its open position, like the old
hand-drawn sprite; the game moves it DOOR cells toward the nose to close it."""
import json, math, os, sys
sys.dont_write_bytecode = True
from PIL import Image, ImageDraw, ImageFont
from outline import alpha, black, grow, shrink
HERE = os.path.dirname(os.path.abspath(__file__)); T = os.path.join(HERE, '..', '..', 'Textures', 'Effects'); OUT = os.path.join(T, 'Aircraft', 'MH60M'); os.makedirs(os.path.join(OUT, 'Black'), exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']; C, ppm, W, (hx, hy) = v['canvas'], v['pixels_per_meter'], v['outline_pixels_1024'], v['hub_pixel']
CELL = C / v['draw_size_cells']; DOOR = 1.42; TAIL, CANT, SPAN = (.37, -10.25, 3.79), math.radians(20), 3.5            # tail rotor: hub in metres, tilt, width of its picture
s, c = math.sin(math.radians(v['elevation_deg'])), math.cos(math.radians(v['elevation_deg']))
def load(*p): return Image.open(os.path.join(*p)).convert('RGBA')
def slide(im, cells): t = Image.new('RGBA', im.size); t.paste(im, (round(cells * CELL * im.width / C), 0)); return t
def stack(*ims):
    f = Image.new('RGBA', ims[0].size)
    for im in ims: f.alpha_composite(im)
    return f


paints = {}
for paint, src in zip(('', 'Black'), sys.argv[1:3]):
    body, door = load(src, 'body.png'), slide(load(src, 'door.png'), -DOOR)
    paints[paint] = dict(Base=shrink(stack(black(grow(alpha(body), 2 * W)), body), C), DoorFront=shrink(door, C)); edge = shrink(black(grow(alpha(door), 2 * W)), C)
edge.save(os.path.join(OUT, 'HD_MH60M_DoorOutline.png'))
fly = []
for k in (1, 2, 3, 4):                                   # both rotors in one frame; the tail rotor is on the side that faces the camera
    f = load(T, 'CAS', 'MH60M', f'HD_MH60M_DAP_Rotor{k}.png'); w, h = SPAN * ppm, SPAN * ppm * (math.sin(CANT) * s + math.cos(CANT) * c)
    x, y = hx + TAIL[1] * ppm, hy - (-TAIL[0] * s + (TAIL[2] - 3.7) * c) * ppm; t = Image.new('RGBA', f.size)
    t.paste(load(T, 'CAS', 'MH60M', f'HD_MH60M_DAP_TailRotor{k}.png').resize((round(w), round(h)), Image.LANCZOS), (round(x - w / 2), round(y - h / 2))); f = stack(f, t); fly.append(f); f.save(os.path.join(OUT, f'HD_MH60M_{k}Fly.png'))


def scene(p, opened, rotor=True):
    q = 0 if opened else DOOR; return stack(slide(edge, q), p['Base'], slide(p['DoorFront'], q), *([fly[0]] if rotor else []))


font = ImageFont.load_default(24); g = Image.new('RGB', (2010, 900), (138, 143, 128))
for i, (paint, p) in enumerate(paints.items()):
    for k, im in p.items(): im.save(os.path.join(OUT, paint, f'HD_MH60M_{k}.png'))
    scene(p, False).save(os.path.join(OUT, paint, 'HD_MH60M_UI.png'))
    for x, im, crop, size, t in ((0, scene(p, False, False), (0, 330, 880, 670), (880, 340), 'closed'), (890, scene(p, True, False), (370, 420, 690, 620), (544, 340), 'open'), (1440, scene(p, True), (0, 60, 1024, 830), (560, 421), 'in game')):
        b = stack(Image.new('RGBA', im.size, (138, 143, 128, 255)), im); g.paste(b.crop(crop).resize(size, Image.LANCZOS).convert('RGB'), (x, i * 450 + 28)); ImageDraw.Draw(g).text((x + 8, i * 450), f"{paint or 'FDE'}, {t}", (0, 0, 0), font)
g.save(os.path.join(HERE, 'sprite', 'preview_transport.png')); print('door slides', DOOR, 'cells')
