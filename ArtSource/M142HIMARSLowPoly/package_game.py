"""HIMARS 그림을 Lobos Arsenal 텍스처로 옮긴다.

    python ArtSource/M142HIMARSLowPoly/package_game.py [--mod-root <Helodrace-LobosArsenal>]

차체와 발사대는 같은 캔버스의 가운데 928px를 그대로 잘라 네 방향으로 쓴다. 크기는 1칸 = 1.34 m(M1A2, M8 기준)다.
발사대는 차체 방향과 다르게 돌 수 있으므로 회전축이 캔버스 중심에서 얼마나 떨어졌는지를 Def의 `renderProperties`에 적는다.
끝에 `drawSize`와 `renderProperties` 값을 찍는다. 로켓 포드는 M270도 쓰는 공용 물건이라 `RocketArtillery/`에 넣는다.
"""
import argparse, json
import sys
from pathlib import Path
from PIL import Image

HERE = Path(__file__).resolve().parent
SPRITE = HERE / 'sprite'
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'VehiclePipeline'))
from cell_scale import metres
SIZE, METRES_PER_CELL = 928, metres('M142')
DIRS = ('north', 'east', 'south', 'west')
# 게임 파일 이름: 원본 층 이름. 포드 그림은 빈 발사대 위에 통째로 덮어 그린다.
LAYERS = {'hull': 'hull', 'launcher': 'launcher_empty', 'launcher_raised': 'launcher_raised_empty', 'pod': 'launcher', 'pod_raised': 'launcher_raised'}
ROCKETS = {'m31a2': 'GMLRS/HD_M31A1_proj', 'm135': 'GMLRS/HD_M135_proj', 'mgm168': 'ATACMS/HD_MGM168_proj',
           'mgm140a': 'ATACMS/HD_MGM140A_proj', 'mgm140b': 'ATACMS/HD_MGM140B_proj'}

BODY = {'GMLRS': 'GMLRS/HD_M31A1_proj_off.png', 'ATACMS': 'ATACMS/HD_MGM140A_proj_off.png'}   # 추진이 끝난 그림


def sprite(name):
    return Image.open(SPRITE / f'{name}.png').convert('RGBA')


def crop(im, size=SIZE):
    """가운데 정사각형. 잘려 나가는 그림이 있으면 멈춘다."""
    a = (im.width - size) // 2
    b = im.getbbox()
    assert min(b[0], b[1]) >= a and max(b[2], b[3]) <= a + size, (b, a, size)
    return im.crop((a, a, a + size, a + size))


def save(im, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    im.save(path, optimize=True)


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal')
    root = p.parse_args().mod_root / 'Textures' / 'Vehicles'
    out, shared = root / 'M142', root / 'RocketArtillery'
    layers = json.loads((SPRITE / 'layers.json').read_text())
    for game, source in LAYERS.items():
        for d in DIRS:
            save(crop(sprite(f'{source}_{d}')), out / f'{game}_{d}.png')
    for d in DIRS:                                          # 건조 예정 그림: 접힌 빈 발사대까지 한 장으로
        im = sprite(f'hull_{d}')
        im.alpha_composite(sprite(f'launcher_empty_{d}'))
        save(crop(im), out / f'vehicle_{d}.png')
    im = sprite('hull_east')
    im.alpha_composite(sprite('launcher_east'))
    save(crop(im).resize((512, 512), Image.LANCZOS), out / 'UI.png')
    save(crop(sprite('launcher_empty_top')), out / 'launcher_top.png')   # VF 화면과 건조 위치 표시용. 게임 안에서는 네 방향 그림을 쓴다
    raised = sprite('launcher_raised_east')
    b = raised.getbbox()
    side = max(b[2] - b[0], b[3] - b[1]) + 16
    box = Image.new('RGBA', (side, side))
    box.alpha_composite(raised.crop(b), ((side - b[2] + b[0]) // 2, (side - b[3] + b[1]) // 2))
    save(box.resize((256, 256), Image.LANCZOS), out / 'Icons' / 'launcher.png')

    pod = sprite('pod_top')
    save(crop(pod, 440).resize((256, 256), Image.LANCZOS), shared / 'pod.png')
    strip = pod.crop(pod.getbbox())
    strip = strip.resize((round(strip.width * 236 / strip.height), 236), Image.LANCZOS)
    rockets = HERE.parents[1] / 'Textures' / 'Weapons' / 'ColdWar' / 'Projectiles'
    for name, path in ROCKETS.items():                      # 목록에서 알아보도록 포드 옆에 든 로켓을 함께 그린다
        r = Image.open(rockets / f'{path}.png').convert('RGBA')
        body = Image.open(rockets / BODY[path.split('/')[0]]).convert('RGBA').getbbox()   # 불꽃을 뺀 몸통 길이
        r = r.crop((r.getbbox()[0], body[1], r.getbbox()[2], body[3]))
        r = r.resize((round(r.width * 236 / r.height), 236), Image.LANCZOS)
        icon = Image.new('RGBA', (256, 256))
        x = (256 - strip.width - 24 - r.width) // 2
        icon.alpha_composite(strip, (x, 10))
        icon.alpha_composite(r, (x + strip.width + 24, 10))
        save(icon, shared / f'icon_{name}.png')

    cell = layers['pixels_per_metre'] * METRES_PER_CELL
    print(f'<drawSize>({SIZE / cell:.4f},{SIZE / cell:.4f})</drawSize>')
    axis = {d: layers['pivots'][d]['turntable'] for d in DIRS}
    print(*(f'<{d}>({(axis[d][0] - 512) / cell:.4f},{(512 - axis[d][1]) / cell:.4f})</{d}>' for d in DIRS))


if __name__ == '__main__':
    main()
