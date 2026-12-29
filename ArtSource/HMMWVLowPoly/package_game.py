"""험비 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/HMMWVLowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체는 가운데 640px만 잘라 네 방향으로 쓴다. 돌아가는 포탑은 바로 위에서 본 그림(`top`)을 회전축이 캔버스 한가운데에
오게 384px로 자른다. VF는 포탑 그림을 캔버스 중심으로 돌린다. 배율은 `VehiclePipeline/cell_scale.py`를 따른다.
CROWS 받침판은 M1151 차체 위에 덧그리는 겹침 그림이다. 끝에 Def의 `renderProperties`에 넣을 값을 찍는다.
"""
import argparse, sys
from pathlib import Path
from PIL import Image, ImageChops
sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import GROWN

HERE = Path(__file__).resolve().parent
PX = 128 / GROWN['HMMWV']                    # 1칸(처음에는 128px)
HULL, TURRET, ICON = 640, 384, 256
DIRS = ('north', 'east', 'south', 'west')
HULLS = ('soft', 'open', 'crew', 'avenger', 'losat', 'm1151')
M1151 = {'east': (-10.1, 46.3), 'west': (10.1, 46.3), 'north': (0, 37.2), 'south': (0, 55.3), 'top': (0, -10.1)}
# 회전축: 1024px 캔버스 중심에서 (오른쪽, 위) px. README의 표와 같다.
TURRETS = {
    'avenger_turret': {'east': (-100.5, 15.9), 'west': (100.5, 15.9), 'north': (0, -74.5), 'south': (0, 106.2), 'top': (0, -100.5)},
    'losat_sight': {'east': (-5.0, 62.1), 'west': (5.0, 62.1), 'north': (0, 57.6), 'south': (0, 66.6), 'top': (0, -5.0)},
    'm1151_turret_m2': M1151, 'm1151_turret_mk19': M1151, 'm1151_turret_m240': M1151, 'm1151_turret_crows': M1151,
    'm1151_turret_tow': M1151,
}
ICONS = {'soft': ('soft', None), 'open': ('open', None), 'crew': ('crew', None), 'avenger': ('avenger', 'avenger_turret'),
         'losat': ('losat', 'losat_sight'), 'm1151': ('m1151', None), 'm2': ('m1151', 'm1151_turret_m2'),
         'mk19': ('m1151', 'm1151_turret_mk19'), 'm240': ('m1151', 'm1151_turret_m240'), 'crows': ('m1151_crows', 'm1151_turret_crows'),
         'tow': ('m1151', 'm1151_turret_tow')}
MISSILE = HERE.parent / 'MGM166LosatII' / 'output'      # LOSAT II 비행체와 발사관


def sprite(layer, view):
    return Image.open(HERE / 'sprite' / f'HD_HMMWV_{layer}_tan_{view}.png').convert('RGBA')


def crop(im, size, cx=512, cy=512):
    """(cx, cy)를 가운데에 둔 정사각형. 잘려 나가는 그림이 있으면 멈춘다."""
    x, y = round(cx - size / 2), round(cy - size / 2)
    b = im.getbbox()
    assert b[0] >= x and b[1] >= y and b[2] <= x + size and b[3] <= y + size, (b, x, y, size)
    return im.crop((x, y, x + size, y + size))


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    out = p.parse_args().mod_root / 'Textures' / 'Vehicles' / 'HMMWV'
    (out / 'Icons').mkdir(parents=True, exist_ok=True)
    for name in HULLS:
        for d in DIRS:
            crop(sprite(name, d), HULL).save(out / f'{name}_{d}.png', optimize=True)
    for d in DIRS:
        plain, plate = crop(sprite('m1151', d), HULL), crop(sprite('m1151_crows', d), HULL)
        diff = ImageChops.difference(plain, plate).convert('RGBA')
        mask = Image.new('L', plain.size)
        for band in diff.split():
            mask = ImageChops.lighter(mask, band)
        layer = Image.new('RGBA', plain.size)
        layer.paste(plate, mask=mask.point(lambda v: 255 if v else 0))
        layer.save(out / f'crows_plate_{d}.png', optimize=True)
        assert ImageChops.difference(Image.alpha_composite(plain, layer), plate).getbbox() is None, d
    for name, axis in TURRETS.items():
        x, y = axis['top']
        crop(sprite(name, 'top'), TURRET, 512 + x, 512 - y).save(out / f'{name}_north.png', optimize=True)
        print(name, *(f'<{d}>({axis[d][0] / PX:.4f},{axis[d][1] / PX:.4f})</{d}>' for d in DIRS))
    for name, (hull, turret) in ICONS.items():
        im = sprite(hull, 'east')
        if turret:
            im.alpha_composite(sprite(turret, 'east'))
        im = crop(im, HULL)
        im.resize((ICON, ICON), Image.LANCZOS).save(out / 'Icons' / f'{name}.png', optimize=True)
        if name == 'soft':
            im.save(out / 'UI.png', optimize=True)
    for f in sorted(MISSILE.glob('HDA_*.png')):
        Image.open(f).save(out / f.name, optimize=True)


if __name__ == '__main__':
    main()
