"""python sprite_sheet.py <layer folder>: sprite/preview.png from the -Temp folder that sprites.ps1 used for both colours."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
T = sys.argv[1]; HERE = os.path.dirname(os.path.abspath(__file__))
s = Image.new('RGBA', (4*520, 4*400), (138, 143, 128, 255)); f = ImageFont.load_default(24); d = ImageDraw.Draw(s)
for r, (k, n) in enumerate((('base', 'M2A4, base colours'), ('base_full', 'M2A4 full, base colours'), ('tan', 'M2A4, tan'), ('tan_full', 'M2A4 full, tan'))):
    for c, q in enumerate(('north', 'east', 'south', 'west')):
        i = Image.open(f'{T}/{k}/full_{q}.png').crop((112, 112, 912, 912)).resize((400, 400), 3); s.alpha_composite(i, (c*520+60, r*400))
    d.text((8, r*400+6), n, (0, 0, 0), f)
s.convert('RGB').save(os.path.join(HERE, 'sprite/preview.png'))
