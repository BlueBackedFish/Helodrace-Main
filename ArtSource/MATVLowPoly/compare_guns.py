"""python compare_guns.py [sprite_dir] [out.png]     The four roof weapons on the M-ATV, four directions each, as the game puts them together, and each turret beside the one of the HMMWV."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
sys.dont_write_bytecode = True
from gun_art import m2
from sprite_view import CROWS, TURRET, project
HERE = os.path.dirname(os.path.abspath(__file__)); SRC = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'sprite'); OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, 'sprite', 'preview_guns.png')
HUM = os.path.join(HERE, '..', 'HMMWVLowPoly', 'sprite'); HUM_AXIS = {'east': (-10.1, 46.3), 'west': (10.1, 46.3), 'north': (0, 37.2), 'south': (0, 55.3), 'top': (0, -10.1)}      # axis of the M1151 turrets in their own pictures
BG = (138, 143, 128); FONT = lambda n: ImageFont.truetype('malgun.ttf', n)
NAMES = {'m2': 'M2HB (기본)', 'mk19': 'Mk 19', 'm240': 'M240B', 'crows': 'CROWS + M2'}
own = lambda n, v: Image.open(os.path.join(SRC, f'HD_MATV_{n}_tan_{v}.png')).convert('RGBA')
hum = lambda n, v: Image.open(os.path.join(HUM, f'HD_HMMWV_{n}_tan_{v}.png')).convert('RGBA')


def top(gun, view):
    """The turning layer over the body, on the canvas of the M-ATV."""
    if gun == 'crows':
        a, b = project(CROWS, view), HUM_AXIS[view]; z = Image.new('RGBA', (1024, 1024)); z.paste(hum('m1151_turret_crows', view), (round(a[0] - b[0]), round(b[1] - a[1]))); return z
    if gun != 'm2': return own(f'turret_{gun}', view)
    z = own('turret_open', view); z.alpha_composite(m2(view)); return z


def car(gun, view):
    a = own('hull_crows' if gun == 'crows' else 'hull_full', view); a.alpha_composite(top(gun, view)); return a.crop(a.getbbox())


def put(g, im, cx, cy, k=1.):
    im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS); g.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)), im)


if __name__ == '__main__':
    g = Image.new('RGB', (2560, 2080), BG); d = ImageDraw.Draw(g)
    for i, (k, n) in enumerate(NAMES.items()):
        x = 640 * i; d.text((x + 20, 12), n, (0, 0, 0), FONT(34)); put(g, car(k, 'east'), x + 320, 250, .84); put(g, car(k, 'west'), x + 320, 620, .84); put(g, car(k, 'north'), x + 165, 1080, .9); put(g, car(k, 'south'), x + 475, 1080, .9)
        d.text((x + 20, 1385), '게임 크기 (한 칸 36px)', (0, 0, 0), FONT(22))
        for j, v in enumerate(('east', 'west', 'north', 'south')): put(g, car(k, v), x + (105, 300, 450, 560)[j], 1500, 36 / 134.7)
        d.text((x + 20, 1605), '위에서: M-ATV / 험비 M1151', (0, 0, 0), FONT(22))
        for j, t in enumerate((top(k, 'top'), hum(f'm1151_turret_{k}', 'top'))): put(g, t.crop(t.getbbox()), x + 170 + 300 * j, 1850, 1.3)
        if i: d.line((x, 0, x, 2080), (110, 115, 102), 3)
    g.save(OUT)
