"""JLTV 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/JLTVLowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체는 가운데 720px만 잘라 네 방향으로 쓴다. 돌아가는 포탑은 바로 위에서 본 그림(`top`)을 회전축이 캔버스 한가운데에 오게
384px로 자른다. 1칸 = 1.34 m가 되도록 그림 크기는 그대로 두고 `drawSize`로 맞춘다. CROWS 포탑은 험비가 이미 쓰는 텍스처를
같은 배율로 다시 쓰므로 복사하지 않는다. 끝에 Def에 넣을 `drawSize`, `renderProperties`, `projectileOffset`을 찍는다.
"""
import argparse, sys
from pathlib import Path
from PIL import Image
sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import metres

HERE = Path(__file__).resolve().parent
PX = 1024 / 8 * 50.25 / 64 * metres('JLTV')   # 1칸의 px
HULL, TURRET, ICON = 720, 384, 256
DIRS = ('north', 'east', 'south', 'west')
HULLS = {'hgc': 'vehicle', 'rws': 'crows', 'gp': 'hatch'}
# 회전축: 1024px 캔버스 중심에서 (오른쪽, 위) px. README의 표와 같다.
AXIS = {'north': (0, 8.5), 'east': (-55.3, 58.2), 'south': (0, 107.8), 'west': (55.3, 58.2), 'top': (0, -55.3)}
CROWS_ART = HERE.parent / 'HMMWVLowPoly' / 'sprite' / 'HD_HMMWV_m1151_turret_crows_tan_east.png'
CROWS_AXIS = (-10.1, 46.3)                   # 험비 그림 안에서의 회전축(동쪽)
GUNS = ('m2', 'mk19', 'm240')
MUZZLE = {'m2': 1.655, 'mk19': 1.065, 'm240': 1.15, 'crows': .85 * 1.27}  # 회전축에서 총구까지 m. crows는 험비를 처음 만들 때의 값(1칸 = 1.27 m)


def sprite(layer, view):
    return Image.open(HERE / 'sprite' / f'HD_JLTV_{layer}_tan_{view}.png').convert('RGBA')


def crop(im, size, cx=512, cy=512):
    """(cx, cy)를 가운데에 둔 정사각형. 잘려 나가는 그림이 있으면 멈춘다."""
    x, y = round(cx - size / 2), round(cy - size / 2)
    b = im.getbbox()
    assert b[0] >= x and b[1] >= y and b[2] <= x + size and b[3] <= y + size, (b, x, y, size)
    return im.crop((x, y, x + size, y + size))


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    out = p.parse_args().mod_root / 'Textures' / 'Vehicles' / 'JLTV'
    (out / 'Icons').mkdir(parents=True, exist_ok=True)
    for layer, name in HULLS.items():
        for d in DIRS:
            crop(sprite(layer, d), HULL).save(out / f'{name}_{d}.png', optimize=True)
    whole = {}
    for gun in GUNS:
        crop(sprite(f'turret_{gun}', 'top'), TURRET, 512 + AXIS['top'][0], 512 - AXIS['top'][1]).save(out / f'turret_{gun}_north.png', optimize=True)
        whole[gun] = sprite('hgc', 'east')
        whole[gun].alpha_composite(sprite(f'turret_{gun}', 'east'))
    crop(whole['m2'], HULL).save(out / 'UI.png', optimize=True)
    crows = sprite('rws', 'east')
    station = Image.new('RGBA', crows.size)
    station.paste(Image.open(CROWS_ART).convert('RGBA'), (round(AXIS['east'][0] - CROWS_AXIS[0]), round(CROWS_AXIS[1] - AXIS['east'][1])))
    crows.alpha_composite(station)
    for name, im in {'mk19': whole['mk19'], 'm240': whole['m240'], 'crows': crows, 'hatch': sprite('gp', 'east')}.items():
        crop(im, HULL).resize((ICON, ICON), Image.LANCZOS).save(out / 'Icons' / f'{name}.png', optimize=True)
    print(f'drawSize hull {HULL / PX:.4f} turret {TURRET / PX:.4f}')
    print('renderProperties', *(f'<{d}>({AXIS[d][0] / PX:.4f},{AXIS[d][1] / PX:.4f})</{d}>' for d in DIRS))
    print('projectileOffset', *(f'{k} {v / metres('JLTV'):.3f}' for k, v in MUZZLE.items()))


if __name__ == '__main__':
    main()
