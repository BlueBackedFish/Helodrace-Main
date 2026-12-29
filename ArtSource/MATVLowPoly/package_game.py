"""M-ATV 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/MATVLowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체는 가운데 720px만 잘라 네 방향으로 쓴다. 포탑은 바로 위에서 본 그림(`top`)에 이미 있는 M2HB 그림을 거치점에 얹고, 회전축이
캔버스 한가운데에 오게 384px로 자른다. VF는 포탑 그림을 캔버스 중심으로 돌린다. 원본은 1 m = 100.5px이고 게임의 1칸은 `VehiclePipeline/cell_scale.py`를 따르므로
1칸이 134.7px다. Mk 19와 M240B 포탑은 총까지 그려진 그림이 따로 있고, CROWS는 험비가 이미 쓰는 텍스처를 같은 배율로 다시 쓰므로 복사하지
않는다(차체 `crows_*`와 아이콘만 만든다). `Icons/`는 업그레이드 화면의 그림이다. 끝에 Def에 넣을 drawSize, renderProperties, projectileOffset을 찍는다.
"""
import argparse
import sys
from pathlib import Path
from PIL import Image

sys.dont_write_bytecode = True
from compare_guns import top
from gun_art import K, MUZZLE, PIN
from sprite_view import CROWS, GUN, PPM, TURRET, project
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import metres

HERE = Path(__file__).resolve().parent
TILE = metres('MATV') * PPM
HULL, ROOF, ICON, KIT_ICON = 720, 384, 640, 256
DIRS = ('north', 'east', 'south', 'west')
HULLS = {'hull_full': 'vehicle', 'hull_crows': 'crows'}
GUNS = ('m2', 'mk19', 'm240')
# 회전축에서 총구까지 m. mk19와 m240은 sprite_render.py가 찍는 값, crows는 험비를 처음 만들 때의 값(1칸 = 1.27 m)
AHEAD = {'m2': GUN[1] - TURRET[1] + (PIN[1] - MUZZLE) * K / PPM, 'mk19': 1.015, 'm240': 1.10, 'crows': .85 * 1.27}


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
    (out / 'Icons').mkdir(parents=True, exist_ok=True)
    for layer, name in HULLS.items():
        for d in DIRS:
            crop(sprite(layer, d), HULL).save(out / f'{name}_{d}.png', optimize=True)
    x, y = project(TURRET, 'top')
    for gun in GUNS:
        crop(top(gun, 'top'), ROOF, 512 + x, 512 - y).save(out / f'turret_{gun}_north.png', optimize=True)
    for gun in (*GUNS, 'crows'):
        icon = sprite('hull_crows' if gun == 'crows' else 'hull_full', 'east')
        icon.alpha_composite(top(gun, 'east'))
        name, size = ('UI', ICON) if gun == 'm2' else (f'Icons/{gun}', KIT_ICON)
        crop(icon, HULL).resize((size, size), Image.LANCZOS).save(out / f'{name}.png', optimize=True)
    print(f'drawSize {HULL / TILE:.4f}, turret drawSize {ROOF / TILE:.4f}')
    print('projectileOffset', *(f'{k} {v / metres('MATV'):.3f}' for k, v in AHEAD.items()))
    for name, axis in (('turret', TURRET), ('crows', CROWS)):
        print(name, *(f'<{d}>({project(axis, d)[0] / TILE:.4f},{project(axis, d)[1] / TILE:.4f})</{d}>' for d in DIRS))


if __name__ == '__main__':
    main()
