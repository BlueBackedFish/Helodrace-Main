"""python compare_sheet.py sprite_dir out_dir [preview_dir]    Review images: the three schemes large and at game size, and the vehicle beside others at one map scale."""
import os, sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont
sys.dont_write_bytecode = True
from sprite_view import CANVAS, GUN, PPM, project
HERE = os.path.dirname(os.path.abspath(__file__)); ART = os.path.join(HERE, '..'); SRC, OUT = sys.argv[1:3]
BG = (138, 143, 128); FONT = lambda n: ImageFont.truetype('malgun.ttf', n)
NAMES = {'tan': '1  따뜻한 FDE', 'olive': '2  올리브', 'mixed': '3  올리브 차체 + FDE 보닛'}
image = lambda *p: Image.open(os.path.join(ART, *p)).convert('RGBA')
crop = lambda im: im.crop(im.getbbox())


def m2(view):
    """The existing M2HB art at its real length on the gun pintle, for this preview only."""
    a = image('HeavyMachineGuns/output/M2HB/gun_raw.png'); k = 1.654 * PPM / 1476; h = round(2048 * k * 2); a = a.resize((h, h), Image.LANCZOS)      # 1476 px = 1.654 m
    z = Image.new('RGBA', (2 * CANVAS,) * 2); x, y = project(GUN, view); at = (1024 * k * 2, 1045 * k * 2)                                              # its cradle pin
    turn = {'north': 0, 'east': -90, 'west': 90, 'south': 180}[view]; b = Image.new('RGBA', (4 * h, 4 * h)); b.paste(a, (round(2 * h - at[0]), round(2 * h - at[1]))); b = b.rotate(turn, Image.BICUBIC)
    z.paste(b, (round(CANVAS + 2 * x - 2 * h), round(CANVAS - 2 * y - 2 * h))); line = Image.new('RGBA', z.size); line.putalpha(z.getchannel('A').point(lambda v: 255 * (v > 127)).filter(ImageFilter.MaxFilter(13))); line.alpha_composite(z)
    return line.resize((CANVAS, CANVAS), Image.LANCZOS)


def car(scheme, view, turret='open', hull='full', gun=False):
    a = Image.open(os.path.join(SRC, f'HD_MATV_hull_{hull}_{scheme}_{view}.png'))
    if turret: a.alpha_composite(Image.open(os.path.join(SRC, f'HD_MATV_turret_{turret}_{scheme}_{view}.png')))
    if gun: a.alpha_composite(m2(view))
    return crop(a)


def put(g, im, cx, cy, k=1.):
    if k != 1: im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    g.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)), im)


g = Image.new('RGB', (2250, 2010), BG); d = ImageDraw.Draw(g)
for i, (s, n) in enumerate(NAMES.items()):
    x = 750 * i; d.text((x + 24, 14), n, (0, 0, 0), FONT(34)); put(g, car(s, 'east'), x + 375, 260, 1.1); put(g, car(s, 'west', 'cover'), x + 375, 675, 1.1)
    put(g, car(s, 'south'), x + 205, 1235); put(g, car(s, 'north'), x + 550, 1235)
    d.text((x + 24, 1580), '게임 크기 (한 칸 48px / 24px)', (0, 0, 0), FONT(24))
    for k, z in ((48 / 128, 1740), (24 / 128, 1925)):
        for j, (v, t) in enumerate((('east', 'open'), ('west', 'cover'), ('south', 'open'), ('north', 'open'))): put(g, car(s, v, t), x + (140, 390, 565, 680)[j], z, k)
    if i: d.line((x, 0, x, 2010), (110, 115, 102), 3)
g.save(os.path.join(OUT, 'preview_schemes.png'))

heli = crop(image('../Textures/Effects/Aircraft/MH60M/HD_MH60M_UI.png'))                                      # 64 px per cell
cat = image('BearCatG3LowPoly/sprite/HD_BearCatG3_field_black_east.png'); cat.alpha_composite(image('BearCatG3LowPoly/sprite/HD_BearCatG3_turret_black_east.png')); cat = crop(cat)
hum = crop(image('HMMWVLowPoly/sprite/HD_HMMWV_soft_tan_east.png'))
g = Image.new('RGB', (2560, 1680), BG); d = ImageDraw.Draw(g); f = FONT(26)
d.text((20, 14), '확대 (한 칸 128px), 같은 지도 배율: 수송형 MH-60M, BearCat G3, 험비, M-ATV', (0, 0, 0), f)
put(g, heli, 890, 590, 2.); put(g, cat, 2150, 210); put(g, hum, 2150, 590); put(g, car('tan', 'east'), 2150, 955)
d.line((0, 1165, 2560, 1165), (110, 115, 102), 3); d.text((20, 1180), '게임 크기 (한 칸 48px)', (0, 0, 0), f); d.text((1500, 1180), '확대: 총 거치점에 기존 M2HB 그림을 얹은 예시 (총은 이 모델에 없음)', (0, 0, 0), f)
put(g, heli, 400, 1435, 48 / 64)
for a, x, y in ((cat, 900, 1310), (hum, 900, 1450), (car('tan', 'east'), 900, 1585), (car('tan', 'south'), 1130, 1435), (car('tan', 'north'), 1290, 1435)): put(g, a, x, y, 48 / 128)
put(g, car('tan', 'east', gun=True), 1860, 1440, .95); put(g, car('tan', 'north', gun=True), 2360, 1440, .6)
g.save(os.path.join(OUT, 'preview_compare.png'))

if len(sys.argv) > 3:                                                  # pictures of preview.py: a_* closed, b_* open, c_* overhead cover
    g = Image.new('RGB', (2400, 2400), BG)
    for k, n in enumerate(('a_p1', 'a_p2', 'b_p1', 'b_p2', 'b_p3', 'c_p4')):
        a = Image.open(os.path.join(sys.argv[3], n + '.png')); r, q, b, al = a.split(); a = Image.merge('RGBA', [c.point(lambda v: min(255, round(v * 1.5))) for c in (r, q, b)] + [al]); g.paste(a, (1200 * (k % 2), 800 * (k // 2)), a)
    g.save(os.path.join(HERE, 'model', 'preview.png'))
