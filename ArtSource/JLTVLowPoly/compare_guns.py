"""python compare_guns.py [out.png]     Review image: the roof weapons large and at game size, above the same weapons on the HMMWV. The CROWS is the HMMWV's own layer, as in the game."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
from sprite_view import project
from parts import RING
HERE = os.path.dirname(os.path.abspath(__file__)); HUM = os.path.join(HERE, '..', 'HMMWVLowPoly', 'sprite', 'HD_HMMWV_m1151_'); OUT = (sys.argv[1:] or [os.path.join(HERE, 'sprite', 'preview_guns.png')])[0]
AXIS = {'east': (-10.1, 46.3), 'south': (0, 55.3), 'north': (0, 37.2)}      # turret axis in the HMMWV sprites
NAMES = {'m2': 'M2HB (기본)', 'mk19': 'Mk 19', 'm240': 'M240B', 'crows': 'CROWS'}; FONT = lambda n: ImageFont.truetype('malgun.ttf', n); load = lambda p: Image.open(p).convert('RGBA')


def car(gun, view):
    own = lambda n: load(os.path.join(HERE, 'sprite', f'HD_JLTV_{n}_tan_{view}.png'))
    if gun != 'crows': a = own('hgc'); a.alpha_composite(own('turret_' + gun)); return a
    a = own('rws'); x, y = project(RING, view); z = Image.new('RGBA', a.size); z.paste(load(f'{HUM}turret_crows_tan_{view}.png'), (round(x - AXIS[view][0]), round(AXIS[view][1] - y))); a.alpha_composite(z); return a


def humvee(gun, view):
    a = load(f'{HUM}{"crows_" if gun == "crows" else ""}tan_{view}.png'); a.alpha_composite(load(f'{HUM}turret_{gun}_tan_{view}.png')); return a


g = Image.new('RGB', (2400, 2010), (112, 98, 80)); d = ImageDraw.Draw(g)
def put(im, cx, cy, k):
    im = im.crop(im.getbbox()); im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS); g.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)), im)
for i, (k, n) in enumerate(NAMES.items()):
    x = 600 * i; text = lambda y, t, s: d.text((x + 20, y), t, (255, 255, 255), FONT(s)); text(8, n, 34)
    put(car(k, 'east'), x + 300, 250, .9); put(car(k, 'south'), x + 160, 740, .95); put(car(k, 'north'), x + 440, 740, .95); text(1030, '게임 크기 (한 칸 48px / 24px)', 22)
    for q, v, s in ((130, 'east', .375), (310, 'south', .375), (440, 'east', .1875), (540, 'south', .1875)): put(car(k, v), x + q, 1190, s)
    text(1320, '참고: 험비 M1151의 같은 무장', 24); put(humvee(k, 'east'), x + 300, 1530, .9); put(humvee(k, 'south'), x + 300, 1840, .6)
    if i: d.line((x, 0, x, 2010), (80, 70, 58), 3)
g.save(OUT)
