"""M113A3 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/M113A3LowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체 네 방향은 1024px 캔버스를 그대로 쓴다. 큐폴라와 M2는 함께 도는 포탑 한 장이다. 바로 위에서 본 두 층을 겹치고, 큐폴라 축이
한가운데인 정사각형으로 자른다. VF는 포탑 그림을 캔버스 중심으로 돌린다. 끝에 Def에 넣을 값을 찍는다. 배율은 `VehiclePipeline/cell_scale.py`를 따른다.
"""
import argparse, sys
from pathlib import Path
sys.dont_write_bytecode = True
from PIL import Image
from sprite_view import CANVAS, PPM, VIEWS, project
import parts
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import metres

HERE = Path(__file__).resolve().parent
CELL = metres('M113A3')
PX = PPM * CELL                               # 1칸
TURRET, UI = 640, 512
LINE = 5                                      # 큐폴라·M2 윤곽선 두께(px)


def sprite(layer, view):
    return Image.open(HERE / 'sprite' / f'HD_M113A3_{layer}_{view}.png').convert('RGBA')


def stack(view, *layers):
    im = sprite(layers[0], view)
    for k in layers[1:]:
        im.alpha_composite(sprite(k, view))
    return im


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    out = p.parse_args().mod_root / 'Textures' / 'Vehicles' / 'M113A3'
    out.mkdir(parents=True, exist_ok=True)
    for d in VIEWS:
        sprite('Hull', d).save(out / f'vehicle_{d}.png', optimize=True)
    m = (CANVAS - TURRET) // 2
    top = stack('top', 'Cupola', 'M2')
    b = top.getbbox()
    assert min(b[0], b[1]) >= m and max(b[2], b[3]) <= m + TURRET, b
    top.crop((m, m, m + TURRET, m + TURRET)).save(out / 'turret_north.png', optimize=True)
    side = stack('east', 'Hull', 'Cupola', 'M2')
    side.resize((UI, UI), Image.LANCZOS).save(out / 'UI.png', optimize=True)
    print(f'hull drawSize {CANVAS / PX:.4f}  turret drawSize {TURRET / PX:.4f}  projectileOffset {(CANVAS / 2 - b[1] - LINE) / PX:.3f}')
    for d in VIEWS:
        x, y = project((*parts.CUP, 2.0), d)          # 큐폴라 윗면 높이
        print(f'<{d}>({x / CELL:.4f},{y / CELL:.4f})</{d}>')


if __name__ == '__main__':
    main()
