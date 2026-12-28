"""python sprite_preview.py out.png label=sprite_dir [label=sprite_dir ...]     The sprites next to art already in the game, all at one world scale:
three colour rows at most, close up (96 px per map cell) and at the size seen in play (32 and 16 px per cell)."""
import os, sys
sys.dont_write_bytecode = True
from PIL import Image, ImageDraw, ImageFont
from sprite_compose import read, stacked, shrink
from sprite_view import DRAW_SIZE
HERE = os.path.dirname(os.path.abspath(__file__)); T = os.path.join(HERE, '..', '..', 'Textures'); GROUND = (138, 143, 128, 255)
def tex(p): return Image.open(os.path.join(T, p)).convert('RGBA')
def pile(*p):
    im = tex(p[0])
    for q in p[1:]: im.alpha_composite(tex(q))
    return im


H, A = 'Buildings/Security/HeavyMachineGunsFDE/HD_M2HB_', 'Effects/Aircraft/MH60M/'
# (picture, cells its canvas covers in the game)
NEAR = [(pile(H + 'Tripod.png', H + 'Barrel.png', H + 'Body.png'), 2.699), (tex('Buildings/Security/CROWSII/FixedMount/HD_CROWSII_FixedMount_Station_east.png'), 3.2)]
HELI = (pile('Effects/CAS/MH60M/HD_MH60M_DAP_EastOutline.png', 'Effects/CAS/MH60M/HD_MH60M_DAP_EastBody.png', 'Effects/CAS/MH60M/HD_MH60M_DAP_EastNear.png'), 16)
OLD = (pile(A + 'HD_MH60M_Base.png', A + 'HD_MH60M_1Fly.png'), 16)


def cut(im, cells, px):
    """Scaled to px per cell, cropped to what is drawn."""
    n = round(cells * px); im = shrink(im, n); return im.crop(im.getbbox())


def row(items, px, w, h, gap):
    g = Image.new('RGBA', (w, h), GROUND); x = gap
    for im, cells in items:
        c = cut(im, cells, px); g.alpha_composite(c, (min(x, w - c.width), max(0, (h - c.height) // 2))); x += c.width + gap
    return g


if __name__ == '__main__':
    out, sets = sys.argv[1], [a.split('=', 1) for a in sys.argv[2:]]; font = ImageFont.load_default(30); W, RH = 2760, 470; g = Image.new('RGB', (W, 520 + len(sets) * RH), GROUND[:3]); d = ImageDraw.Draw(g)
    g.paste(row([HELI, OLD], 40, W, 420, 60).convert('RGB'), (0, 60)); d.text((20, 14), 'already in the game (MH-60M at 40 px per cell)', (0, 0, 0), font)
    for i, (name, src) in enumerate(sets):
        S = read(src); y = 520 + i * RH; four = [(stacked(S, v), DRAW_SIZE) for v in ('east', 'south', 'north', 'west')] + [(stacked(S, 'east', False), DRAW_SIZE)]
        g.paste(row(four + NEAR, 96, 2150, RH - 40, 26).convert('RGB'), (0, y + 40)); d.text((20, y + 4), f'{name}   96 px per cell', (0, 0, 0), font)
        for px, yy, h in ((32, y + 40, 220), (16, y + 280, 130)): g.paste(row(four[:4] + NEAR[:1], px, 580, h, 14).convert('RGB'), (2170, yy)); d.text((2170, yy - 36), f'{px} px per cell', (0, 0, 0), font)
    g.save(out)
