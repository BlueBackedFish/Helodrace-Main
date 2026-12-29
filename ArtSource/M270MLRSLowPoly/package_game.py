"""M270 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/M270MLRSLowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체(`hull`), 빈 발사대, 좌우 포드 덧그림을 네 방향씩 같은 캔버스로 자른다. 발사대와 포드는 접힌 것과 45° 든 것이 있다.
같은 방향의 그림은 그대로 겹치면 맞고, 발사대가 돌면 공용 발사대 코드(`RocketLauncherExtension`, `directional`)가
가장 가까운 방향의 그림을 회전축 둘레로 돌린다. 모든 그림의 배율이 같다. 1칸 = 1.34 m(M1A2, M8과 같음).
끝에 Def에 넣을 `drawSize`, 회전축(`renderProperties`), 포드 간격(`podSpacing`)을 찍는다.
"""
import argparse, sys
from pathlib import Path
from PIL import Image
HERE = Path(__file__).resolve().parent; sys.dont_write_bytecode = True; sys.path.insert(0, str(HERE))
import parts as P
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import metres

METRES, SIZE = metres('M270'), 896                   # 1칸, 모든 그림의 캔버스
CELL = PPM * METRES                          # 1칸의 픽셀 수
LAYERS = {'hull': 'hull', **{f'{n}{s}': f'{n}{s}' for n in ('launcher_empty', 'pod_l', 'pod_r') for s in ('', '_raised')}}


def crop(name):
    im = Image.open(HERE / 'sprite' / f'{name}.png').convert('RGBA'); a, b = (CANVAS - SIZE) // 2, im.getbbox()
    assert min(b[:2]) >= a and max(b[2:]) <= a + SIZE, (name, b)
    return im.crop((a, a, a + SIZE, a + SIZE))


def main():
    p = argparse.ArgumentParser(); p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    out = p.parse_args().mod_root / 'Textures' / 'Vehicles' / 'M270'; out.mkdir(parents=True, exist_ok=True)
    for to, name in LAYERS.items():
        for v in VIEWS: crop(f'{name}_{v}').save(out / f'{to}_{v}.png', optimize=True)
    for v in VIEWS:                          # 건조 예정 그림: 접힌 빈 발사대까지 한 장으로
        im = crop(f'hull_{v}'); im.alpha_composite(crop(f'launcher_empty_{v}')); im.save(out / f'vehicle_{v}.png', optimize=True)
    ui = crop('hull_east'); ui.alpha_composite(crop('launcher_east')); ui.resize((512, 512), Image.LANCZOS).save(out / 'UI.png', optimize=True)
    crop('launcher_empty_top').save(out / 'launcher_top.png', optimize=True)      # VF 화면과 건조 위치 표시용. 게임 안에서는 네 방향 그림을 쓴다
    im = Image.open(HERE / 'sprite' / 'launcher_raised_east.png').convert('RGBA'); im = im.crop(im.getbbox()); side = max(im.size) + 16
    icon = Image.new('RGBA', (side, side)); icon.alpha_composite(im, ((side - im.width) // 2, (side - im.height) // 2)); (out / 'Icons').mkdir(exist_ok=True)
    icon.resize((256, 256), Image.LANCZOS).save(out / 'Icons' / 'launcher.png', optimize=True)
    q = [a - b for a, b in zip(P.NODES['launcher_yaw'][0], CENTRE)]; print('drawSize %.6f' % (SIZE / CELL), 'podSpacing %.4f' % (2 * P.POD_X / METRES))
    for v, axes in VIEWS.items(): print(f'<{v}>(%.6f,%.6f)</{v}>' % tuple(sum(a * b for a, b in zip(q, e)) / METRES + 0 for e in axes))


if __name__ == '__main__': main()
