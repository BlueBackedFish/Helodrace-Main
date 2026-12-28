"""The existing M2HB art (../HeavyMachineGuns) at its real length on the gun pintle: a 1024 px layer over the turret sprites. The model itself has no gun."""
import os
from PIL import Image, ImageFilter
from sprite_view import CANVAS, GUN, PPM, project
SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'HeavyMachineGuns/output/M2HB/gun_raw.png')
K = 1.654 * PPM / 1476                    # 1476 px of the source = 1.654 m
PIN, MUZZLE = (1024, 1045), 92            # its cradle pin, and the source row of the muzzle


def m2(view):
    a = Image.open(SRC).convert('RGBA'); h = round(2048 * K * 2); a = a.resize((h, h), Image.LANCZOS); at = [v * K * 2 for v in PIN]
    z = Image.new('RGBA', (2 * CANVAS,) * 2); x, y = project(GUN, view)
    turn = {'north': 0, 'top': 0, 'east': -90, 'west': 90, 'south': 180}[view]; b = Image.new('RGBA', (4 * h, 4 * h)); b.paste(a, (round(2 * h - at[0]), round(2 * h - at[1]))); b = b.rotate(turn, Image.BICUBIC)
    z.paste(b, (round(CANVAS + 2 * x - 2 * h), round(CANVAS - 2 * y - 2 * h))); line = Image.new('RGBA', z.size); line.putalpha(z.getchannel('A').point(lambda v: 255 * (v > 127)).filter(ImageFilter.MaxFilter(13))); line.alpha_composite(z)
    return line.resize((CANVAS, CANVAS), Image.LANCZOS)
