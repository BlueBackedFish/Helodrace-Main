"""M-ATV 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/MATVLowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체는 가운데 720px만 잘라 네 방향으로 쓴다. 포탑은 바로 위에서 본 그림(`top`)에 이미 있는 M2HB 그림을 거치점에 얹고, 회전축이
캔버스 한가운데에 오게 384px로 자른다. VF는 포탑 그림을 캔버스 중심으로 돌린다. 원본은 1 m = 100.5px이고 게임은 1칸 = 1.34 m라
1칸이 134.7px다. 끝에 Def에 넣을 drawSize, renderProperties, projectileOffset을 찍는다.
"""
import argparse
import sys
from pathlib import Path
from PIL import Image

sys.dont_write_bytecode = True
from gun_art import K, MUZZLE, PIN, m2
from sprite_view import GUN, PPM, TURRET, project

HERE = Path(__file__).resolve().parent
TILE = 1.34 * PPM
HULL, ROOF, ICON = 720, 384, 640
DIRS = ('north', 'east', 'south', 'west')


def sprite(layer, view):
    return Image.open(HERE / 'sprite' / f'HD_MATV_{layer}_tan_{view}.png').convert('RGBA')


def crop(im, size, cx=512, cy=512):
    """(cx, cy)를 가운데에 둔 정사각형. 잘려 나가는 그림이 있으면 멈춘다."""
    x, y = round(cx - size / 2), round(cy - size / 2)
    b = im.getbbox()
    assert b[0] >= x and b[1] >= y and b[2] <= x + size and b[3] <= y + size, (b, x, y, size)
    return im.crop((x, y, x + size, y + size))


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    out = p.parse_args().mod_root / 'Textures' / 'Vehicles' / 'MATV'
    out.mkdir(parents=True, exist_ok=True)
    for d in DIRS:
        crop(sprite('hull_full', d), HULL).save(out / f'vehicle_{d}.png', optimize=True)
    x, y = project(TURRET, 'top')
    roof = sprite('turret_open', 'top')
    roof.alpha_composite(m2('top'))
    crop(roof, ROOF, 512 + x, 512 - y).save(out / 'turret_m2_north.png', optimize=True)
    icon = sprite('hull_full', 'east')
    for layer in (sprite('turret_open', 'east'), m2('east')):
        icon.alpha_composite(layer)
    crop(icon, HULL).resize((ICON, ICON), Image.LANCZOS).save(out / 'UI.png', optimize=True)
    muzzle = GUN[1] - TURRET[1] + (PIN[1] - MUZZLE) * K / PPM
    print(f'drawSize {HULL / TILE:.4f}, turret drawSize {ROOF / TILE:.4f}, projectileOffset {muzzle / 1.34:.3f}')
    print(*(f'<{d}>({project(TURRET, d)[0] / TILE:.4f},{project(TURRET, d)[1] / TILE:.4f})</{d}>' for d in DIRS))


if __name__ == '__main__':
    main()
