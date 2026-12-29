"""BearCat G3 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/BearCatG3LowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체는 가운데 704px만 잘라 네 방향으로 쓴다. 기관총을 단 해치 링은 바로 위에서 본 그림을 회전축이 캔버스 한가운데에 오게
256px로 자른다. VF는 포탑 그림을 캔버스 중심으로 돌린다. 끝에 Def에 넣을 크기와 위치를 1칸 = 1.34 m로 바꿔 찍는다.
"""
import argparse, sys
from pathlib import Path
sys.dont_write_bytecode = True
from PIL import Image
from sprite_view import CANVAS, PPM, project
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import metres

HERE = Path(__file__).resolve().parent
HULL, TURRET, ICON, CELL = 704, 256, 256, metres('BearCatG3') * PPM          # px, px, px, 게임 한 칸의 px
AXIS = (0, -.85, 2.38)                                        # 링의 회전축(m)
MUZZLE = (0, -.24 + .54, 2.86)                                # sprite_render.py의 GUN에 총열 길이를 더한 총구(m)
DIRS = ('north', 'east', 'south', 'west')


def sprite(name, view):
    return Image.open(HERE / 'sprite' / f'HD_BearCatG3_{name}_black_{view}.png').convert('RGBA')


def crop(im, size, cx=CANVAS / 2, cy=CANVAS / 2):
    """(cx, cy)를 가운데에 둔 정사각형. 잘려 나가는 그림이 있으면 멈춘다."""
    x, y = round(cx - size / 2), round(cy - size / 2); b = im.getbbox()
    assert b[0] >= x and b[1] >= y and b[2] <= x + size and b[3] <= y + size, (b, x, y, size)
    return im.crop((x, y, x + size, y + size))


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    out = p.parse_args().mod_root / 'Textures' / 'Vehicles' / 'BearCatG3'
    out.mkdir(parents=True, exist_ok=True)
    for d in DIRS:
        crop(sprite('police', d), HULL).save(out / f'vehicle_{d}.png', optimize=True)
    x, y = project(AXIS, 'top')
    crop(sprite('turret_m240', 'top'), TURRET, CANVAS / 2 + x, CANVAS / 2 - y).save(out / 'turret_m240_north.png', optimize=True)
    ui = sprite('police', 'east'); ui.alpha_composite(sprite('turret_m240', 'east'))
    crop(ui, HULL).save(out / 'UI.png', optimize=True)
    print(f'hull drawSize {HULL / CELL:.4f}  turret drawSize {TURRET / CELL:.4f}  projectileOffset {(project(MUZZLE, "top")[1] - y) / CELL:.3f}')
    print(*(f'<{d}>({project(AXIS, d)[0] / CELL + 0:.4f},{project(AXIS, d)[1] / CELL:.4f})</{d}>' for d in DIRS))


if __name__ == '__main__':
    main()
