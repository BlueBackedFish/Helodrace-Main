"""python preview_schemes.py out.png title=sprite_dir ...     Paint options side by side, with the helicopters already in the game at the same metres per pixel."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); T = os.path.join(HERE, '..', '..', 'Textures', 'Effects'); BG = (138, 143, 128, 255)
F = lambda n: ImageFont.truetype('C:/Windows/Fonts/malgunbd.ttf', n); G = [a.split('=', 1) for a in sys.argv[2:]]
def stack(d, *k):
    o = Image.new('RGBA', (1024, 1024))
    for x in k: o.alpha_composite(Image.open(os.path.join(d, x + '.png')).convert('RGBA'))
    return o


n = len(G); W = 740 * max(n, 3) + 20; g = Image.new('RGBA', (W, 2010), BG); d = ImageDraw.Draw(g)
for i, (t, c) in enumerate(G):
    x = i * 740 + 20; d.text((x + 10, 14), t, (0, 0, 0), F(30))
    for j, k in enumerate(('launcher_east', 'launcher_raised_east')): g.alpha_composite(stack(c, 'hull_east', k).crop((60, 200, 964, 720)).resize((722, 415), Image.LANCZOS), (x, 60 + j * 400))
    for j, v in enumerate(('north', 'south')): g.alpha_composite(stack(c, 'hull_' + v, 'launcher_' + v).crop((330, 80, 694, 1010)).resize((250, 639), Image.LANCZOS), (x + 80 + j * 310, 870))
y = 1530; d.line((0, y, W, y), (0, 0, 0), 2); d.text((30, y + 10), '같은 축척 (1칸 = 48px, 아래 작은 줄은 24px)   오른쪽: 게임에 있는 MH-60M DAP, 작은 줄 끝은 수송형 MH-60M', (0, 0, 0), F(22))
heli = [stack(os.path.join(T, 'CAS', 'MH60M'), *('HD_MH60M_DAP_East' + k for k in ('Outline', 'Body', 'Near'))), stack(os.path.join(T, 'Aircraft', 'MH60M'), 'HD_MH60M_Base')]
for px, yy in ((48, y + 50), (24, y + 330)):
    for i, (im, cells) in enumerate([(stack(c, 'hull_east', 'launcher_east'), 8) for _, c in G] + [(h, 16) for h in heli[:1 if px == 48 else 2]]):
        q = im.resize((cells * px,) * 2, Image.LANCZOS); b = q.getbbox(); q = q.crop(b); x = (30 + i * 370 if i < n else 60 + n * 370 + (i - n) * 540); g.alpha_composite(q, (x, yy))
g.convert('RGB').save(sys.argv[1])
