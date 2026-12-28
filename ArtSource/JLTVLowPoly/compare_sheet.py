"""python compare_sheet.py sprite_dir out_dir     Review image: the three schemes large and at game size. The rws column shows the CROWS art that is already in the game on its mount."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
from sprite_view import CANVAS, CELLS, project
from parts import MOUNT
HERE = os.path.dirname(os.path.abspath(__file__)); SRC, OUT = sys.argv[1:3]; CROWS = os.path.join(HERE, '..', '..', 'Textures/Buildings/Security/CROWSII/HD_CROWSII_M2_%s.png')
BG = (138, 143, 128); FONT = lambda n: ImageFont.truetype('malgun.ttf', n)
NAMES = {'tan': '1  따뜻한 FDE', 'olive': '2  올리브', 'mixed': '3  FDE 차체 + 올리브 포탑'}


def car(scheme, view, variant='hgc'):
    a = Image.open(os.path.join(SRC, f'HD_JLTV_{variant}_{scheme}_{view}.png')).convert('RGBA')
    if variant == 'hgc': a.alpha_composite(Image.open(os.path.join(SRC, f'HD_JLTV_turret_{scheme}_{view}.png')).convert('RGBA'))
    if variant == 'rws':
        n = round(3.6 * CANVAS / CELLS); w = Image.open(CROWS % view).convert('RGBA').resize((n, n), Image.LANCZOS); x, y = project(MOUNT['crows_mount'][0], view); a.alpha_composite(w, (round(CANVAS / 2 + x - n / 2), round(CANVAS / 2 - y - n / 2)))
    return a.crop(a.getbbox())


def put(g, im, cx, cy, k=1.):
    if k != 1: im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    g.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)), im)


g = Image.new('RGB', (2250, 1960), BG); d = ImageDraw.Draw(g)
for i, (s, n) in enumerate(NAMES.items()):
    x = 750 * i; d.text((x + 24, 14), n, (0, 0, 0), FONT(34)); put(g, car(s, 'east'), x + 375, 265); put(g, car(s, 'west', 'rws'), x + 375, 675)
    for k, (v, w) in enumerate((('south', 'hgc'), ('north', 'hgc'), ('south', 'gp'))): put(g, car(s, v, w), x + 135 + 240 * k, 1165, .68)
    d.text((x + 24, 1430), '게임 크기 (한 칸 48px / 24px)', (0, 0, 0), FONT(24))
    for k, z in ((48 / 128, 1610), (24 / 128, 1830)):
        for j, (v, w) in enumerate((('east', 'hgc'), ('west', 'rws'), ('south', 'hgc'), ('north', 'gp'))): put(g, car(s, v, w), x + (135, 385, 565, 685)[j], z, k)
    if i: d.line((x, 0, x, 1960), (110, 115, 102), 3)
g.save(os.path.join(OUT, 'preview_schemes.png'))
