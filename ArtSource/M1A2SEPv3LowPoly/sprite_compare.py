"""python sprite_compare.py out.png [arsenal_folder]     This M1A2 beside the M2A4 and beside the M8 and M1A2 pictures now in the game, all with the same number of pixels per map cell."""
import json, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__))
from PIL import Image, ImageDraw, ImageFont
import sprite_sheet as Q
Q.D = os.path.join(HERE, 'sprite'); GAME = os.path.join(sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, '../../../Helodrace-LobosArsenal'), 'Textures', 'Vehicles'); CELL = 400 / (6.5 * 832 / 1024)      # the M2A4 sheet shows 832 of 1024 px in 400
L = json.load(open(os.path.join(Q.D, 'layers.json'))); T = Q.turret(L); m2 = Image.open(os.path.join(HERE, '../M2A4LowPoly/sprite/preview.png')).convert('RGBA'); m2.paste(Q.GROUND, (0, 0, 130, 36)); W, H = 720, 620
def fit(im, cells): n = round(cells * CELL); return im.convert('RGBA').resize((n, n), Image.LANCZOS)
rows = {'M1A2 SEPv3, new': lambda i, d: fit(Q.vehicle(L, d, T), 6.5 * 1.5), 'M2A4': lambda i, d: m2.crop((i * 520 + 60, 0, i * 520 + 460, 400)), 'M8 in the game now': lambda i, d: fit(Image.open(f'{GAME}/M8/vehicle_{d}.png'), 12.0615), 'M1A2 in the game now': lambda i, d: fit(Image.open(f'{GAME}/M1A2SEPv3/vehicle_{d}.png'), 10.614)}
g = Image.new('RGBA', (4 * W, len(rows) * H), Q.GROUND); dr = ImageDraw.Draw(g); f = ImageFont.load_default(30)
for r, (n, get) in enumerate(rows.items()):
    for i, d in enumerate(Q.VIEWS):
        im = get(i, d); bb = im.getbbox() if n != 'M2A4' else (0, 0, *im.size); im = im.crop(bb); q = Image.new('RGBA', g.size); q.paste(im, (i * W + (W - im.width) // 2, r * H + (H - im.height) // 2)); g.alpha_composite(q)
    dr.text((12, r * H + 8), n, (0, 0, 0), f)
g.convert('RGB').save(sys.argv[1])
