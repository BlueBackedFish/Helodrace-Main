"""python compare_sheet.py sprite_dir out_dir     Review images: the three schemes, and the vehicle beside sprites that are already in the game at one map scale."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); REPO = os.path.join(HERE, '..', '..'); SRC, OUT = sys.argv[1:3]
BG = (138, 143, 128); FONT = lambda n: ImageFont.truetype('malgun.ttf', n)
NAMES = {'tan': '1  따뜻한 FDE', 'black': '2  검정', 'olive': '3  올리브'}


def car(scheme, view, variant='police'):
    a = Image.open(os.path.join(SRC, f'HD_BearCatG3_{variant}_{scheme}_{view}.png')); a.alpha_composite(Image.open(os.path.join(SRC, f'HD_BearCatG3_turret_{scheme}_{view}.png'))); return a.crop(a.getbbox())


def put(g, im, cx, cy, k=1.):
    if k != 1: im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    g.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)), im)


g = Image.new('RGB', (2250, 1500), BG); d = ImageDraw.Draw(g)
for i, (s, n) in enumerate(NAMES.items()):
    x = 750 * i; d.text((x + 24, 14), n, (0, 0, 0), FONT(34)); put(g, car(s, 'east'), x + 375, 270); put(g, car(s, 'west', 'slick'), x + 375, 640, .8)
    put(g, car(s, 'north'), x + 200, 1130, .9); put(g, car(s, 'south'), x + 550, 1130, .9)
    if i: d.line((x, 0, x, 1500), (110, 115, 102), 3)
g.save(os.path.join(OUT, 'preview_schemes.png'))

# everything at 128 px per map cell on top, and at the size on screen below
crop = lambda p: (lambda im: im.crop(im.getbbox()))(Image.open(os.path.join(REPO, p)).convert('RGBA'))
heli = crop('Textures/Effects/Aircraft/MH60M/HD_MH60M_UI.png')                       # 64 px per cell
g = Image.new('RGB', (2560, 1620), BG); d = ImageDraw.Draw(g); f = FONT(26)
put(g, heli, 890, 610, 2.); d.text((20, 14), '확대 (한 칸 128px)', (0, 0, 0), f); d.text((20, 50), '왼쪽: 게임의 수송형 MH-60M', (0, 0, 0), f); d.text((20, 86), '같은 지도 배율', (0, 0, 0), f)
for i, s in enumerate(NAMES): put(g, car(s, 'east'), 2200, 215 + 365 * i)
d.line((0, 1150, 2560, 1150), (110, 115, 102), 3); d.text((20, 1164), '게임 크기 (한 칸 48px)', (0, 0, 0), f); d.text((2180, 1164), '한 칸 24px', (0, 0, 0), f)
put(g, heli, 400, 1400, 48 / 64)
for i, s in enumerate(NAMES):
    put(g, car(s, 'east'), 920 + 430 * i, 1400, 48 / 128); put(g, car(s, 'south'), 1120 + 430 * i, 1400, 48 / 128)
    put(g, car(s, 'east'), 2260, 1270 + 132 * i, 24 / 128); put(g, car(s, 'south'), 2400, 1270 + 132 * i, 24 / 128)
g.save(os.path.join(OUT, 'preview_compare.png'))
