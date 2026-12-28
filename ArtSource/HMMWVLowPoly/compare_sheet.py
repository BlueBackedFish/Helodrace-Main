"""python compare_sheet.py sprite_dir out_dir [preview_dir]    Review images: the three schemes large and at game size, the vehicle beside others at one map scale, and the upgrades."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); ART = os.path.join(HERE, '..'); SRC, OUT = sys.argv[1:3]
BG = (138, 143, 128); FONT = lambda n: ImageFont.truetype('malgun.ttf', n)
NAMES = {'tan': '1  따뜻한 FDE', 'olive': '2  우드랜드 올리브', 'mixed': '3  FDE 차체 + 올리브 천'}
crop = lambda p: (lambda im: im.crop(im.getbbox()))(Image.open(p).convert('RGBA'))
def car(scheme, view, variant='soft'): return crop(os.path.join(SRC, f'HD_HMMWV_{variant}_{scheme}_{view}.png'))


def put(g, im, cx, cy, k=1.):
    if k != 1: im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    g.paste(im, (round(cx - im.width / 2), round(cy - im.height / 2)), im)


g = Image.new('RGB', (2250, 1860), BG); d = ImageDraw.Draw(g)
for i, (s, n) in enumerate(NAMES.items()):
    x = 750 * i; d.text((x + 24, 14), n, (0, 0, 0), FONT(34)); put(g, car(s, 'east'), x + 375, 235, 1.15); put(g, car(s, 'west', 'open'), x + 375, 585, 1.15)
    for k, (v, w) in enumerate((('south', 'soft'), ('north', 'soft'), ('south', 'open'))): put(g, car(s, v, w), x + 135 + 240 * k, 1040, .9)
    d.text((x + 24, 1365), '게임 크기 (한 칸 48px / 24px)', (0, 0, 0), FONT(24))
    for k, z in ((48 / 128, 1500), (24 / 128, 1700)):
        for j, (v, w) in enumerate((('east', 'soft'), ('west', 'open'), ('south', 'soft'), ('north', 'open'))): put(g, car(s, v, w), x + (130, 340, 510, 630)[j], z, k)
    if i: d.line((x, 0, x, 1860), (110, 115, 102), 3)
g.save(os.path.join(OUT, 'preview_schemes.png'))

heli = crop(os.path.join(ART, '..', 'Textures/Effects/Aircraft/MH60M/HD_MH60M_UI.png'))                       # 64 px per cell
cat = crop(os.path.join(ART, 'BearCatG3LowPoly/sprite/HD_BearCatG3_field_black_east.png')); tur = os.path.join(ART, 'BearCatG3LowPoly/sprite/HD_BearCatG3_turret_black_east.png')
cat = Image.open(os.path.join(ART, 'BearCatG3LowPoly/sprite/HD_BearCatG3_field_black_east.png')).convert('RGBA'); cat.alpha_composite(Image.open(tur).convert('RGBA')); cat = cat.crop(cat.getbbox())
g = Image.new('RGB', (2560, 1500), BG); d = ImageDraw.Draw(g); f = FONT(26)
put(g, heli, 890, 560, 2.); put(g, cat, 2150, 250); d.text((20, 14), '확대 (한 칸 128px), 같은 지도 배율: 수송형 MH-60M, BearCat G3, 험비', (0, 0, 0), f)
put(g, car('tan', 'east'), 2150, 610); put(g, car('tan', 'east', 'open'), 2150, 920)
d.line((0, 1110, 2560, 1110), (110, 115, 102), 3); d.text((20, 1124), '게임 크기 (한 칸 48px)', (0, 0, 0), f)
put(g, heli, 400, 1320, 48 / 64); put(g, cat, 900, 1320, 48 / 128)
for i, s in enumerate(NAMES): put(g, car(s, 'east'), 1220 + 420 * i, 1250, 48 / 128); put(g, car(s, 'east', 'open'), 1220 + 420 * i, 1410, 48 / 128); put(g, car(s, 'south'), 1410 + 420 * i, 1320, 48 / 128)
g.save(os.path.join(OUT, 'preview_compare.png'))

def fitted(variant, view):
    im = Image.open(os.path.join(SRC, f'HD_HMMWV_{variant}_tan_{view}.png')).convert('RGBA')
    top = {'avenger': 'avenger_turret', 'losat': 'losat_sight', 'losat_ready': 'losat_sight'}.get(variant)
    if top: im.alpha_composite(Image.open(os.path.join(SRC, f'HD_HMMWV_{top}_tan_{view}.png')).convert('RGBA'))
    return im.crop(im.getbbox())
g = Image.new('RGB', (3750, 1860), BG); d = ImageDraw.Draw(g)
for i, (v, n) in enumerate((('soft', '기본  천 덮개 4인승'), ('crew', '업그레이드  4도어 하드캡'), ('avenger', '업그레이드  어벤저 방공포탑'), ('losat', '업그레이드  로샛 대전차 미사일'), ('losat_ready', '로샛 발사 자세 (앞 덮개 내림)'))):
    x = 750 * i; d.text((x + 24, 14), n, (0, 0, 0), FONT(34)); put(g, fitted(v, 'east'), x + 375, 265, 1.15); put(g, fitted(v, 'west'), x + 375, 640, 1.15)
    for k, w in enumerate(('south', 'north')): put(g, fitted(v, w), x + 205 + 340 * k, 1085, .95)
    d.text((x + 24, 1400), '게임 크기 (한 칸 48px / 24px)', (0, 0, 0), FONT(24))
    for k, z in ((48 / 128, 1530), (24 / 128, 1730)):
        for j, w in enumerate(('east', 'west', 'south', 'north')): put(g, fitted(v, w), x + (130, 340, 510, 630)[j], z, k)
    if i: d.line((x, 0, x, 1860), (110, 115, 102), 3)
g.save(os.path.join(OUT, 'preview_upgrades.png'))

GUNS = {'m2': 'M2 중기관총', 'mk19': 'Mk 19 유탄발사기', 'm240': 'M240B 기관총', 'crows': 'CROWS 원격포탑 (M2)'}
def armed(gun, view, turret=None):
    im = Image.open(os.path.join(SRC, f'HD_HMMWV_m1151{"_crows" if gun == "crows" else ""}_tan_{view}.png')).convert('RGBA'); im.alpha_composite(Image.open(os.path.join(SRC, f'HD_HMMWV_m1151_turret_{gun}_tan_{view}.png')).convert('RGBA')); return im.crop(im.getbbox())
g = Image.new('RGB', (3000, 1860), BG); d = ImageDraw.Draw(g)
for i, (v, n) in enumerate(GUNS.items()):
    x = 750 * i; d.text((x + 24, 14), 'M1151  ' + n, (0, 0, 0), FONT(34)); put(g, armed(v, 'east'), x + 375, 265, 1.15); put(g, armed(v, 'west'), x + 375, 640, 1.15)
    for k, w in enumerate(('south', 'north')): put(g, armed(v, w), x + 205 + 340 * k, 1085, .95)
    d.text((x + 24, 1400), '게임 크기 (한 칸 48px / 24px)', (0, 0, 0), FONT(24))
    for k, z in ((48 / 128, 1530), (24 / 128, 1730)):
        for j, w in enumerate(('east', 'west', 'south', 'north')): put(g, armed(v, w), x + (130, 340, 510, 630)[j], z, k)
    if i: d.line((x, 0, x, 1860), (110, 115, 102), 3)
g.save(os.path.join(OUT, 'preview_m1151.png'))

def shots(names, out):                                                 # pictures of preview.py, brightened
    g = Image.new('RGB', (2400, 800 * (len(names) // 2)), BG)
    for k, n in enumerate(names):
        a = Image.open(os.path.join(sys.argv[3], n + '.png')); r, q, b, al = a.split(); a = Image.merge('RGBA', [c.point(lambda v: min(255, round(v * 1.5))) for c in (r, q, b)] + [al]); g.paste(a, (1200 * (k % 2), 800 * (k // 2)), a)
    g.save(os.path.join(HERE, 'model', out))
if len(sys.argv) > 3:                                                  # v_* closed, o_* with the option open, t_* turn, f_* fire
    shots(('v_soft_p1', 'v_open_p2', 'o_soft_p3', 'o_open_p4'), 'preview.png'); shots(('v_crew_p1', 'v_crew_p2', 'v_avenger_p1', 'v_avenger_p2', 'o_crew_p3', 't_avenger_p1', 'v_losat_p1', 'v_losat_p2', 'f_losat_p1', 'f_losat_p3'), 'preview_upgrades.png')
    shots(('v_m1151_m2_p1', 'v_m1151_m2_p2', 'v_m1151_mk19_p1', 'v_m1151_m240_p1', 'v_m1151_crows_p1', 'v_m1151_crows_p2', 't_m1151_m2_p1', 't_m1151_crows_p1'), 'preview_m1151.png')
