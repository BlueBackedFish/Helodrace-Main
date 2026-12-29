"""MGM-166D LOSAT II 미사일과 발사관 그림.   python ArtSource/MGM166LosatII/make_sprites.py [out_dir]

레퍼런스 모델에서 잰 단면(축 위치, 반지름)만 적고 새로 그린다. 원본의 꼭짓점과 텍스처는 복사하지 않는다.
미사일은 헬파이어 그림처럼 위쪽이 앞이고 회전축(캔버스 가운데)이 꼬리 가까이에 있다. 발사관은 TOW처럼 오른쪽이 앞이다.
"""
import sys
from pathlib import Path
from PIL import Image, ImageChops, ImageDraw, ImageFilter

HERE = Path(__file__).resolve().parent
SS = 4                                        # 확대해서 그리고 줄인다
CELLS_PER_M = .785                            # 험비, MH-60M과 같은 배율
BODY, NOSE, BAND, PORT = (74, 76, 80), (74, 76, 80), (104, 106, 109), (38, 39, 42)
COLLAR, FIN, RING, NOZZLE = (60, 62, 66), (92, 94, 98), (168, 168, 164), (46, 47, 50)
TUBE, TUBE_COLLAR, TUBE_CAP, TUBE_CLAMP, TUBE_DARK = (92, 99, 70), (107, 115, 82), (74, 80, 57), (124, 132, 97), (52, 56, 41)
FLAME = ((255, 0, 0), (255, 92, 0), (255, 170, 0), (255, 255, 255))     # 헬파이어 그림의 불꽃 색

# 미사일: 앞에서 뒤로 (꼬리 끝에서 앞쪽으로 잰 거리 m, 반지름 m). 전체 2.85 m, 지름 0.162 m
OGIVE = [(2.85, .004), (2.82, .012), (2.76, .024), (2.52, .049), (2.28, .063), (2.10, .070), (1.86, .074), (1.77, .075)]
MISSILE = OGIVE + [(.56, .075), (.53, .081), (.155, .081), (.155, .074), (.075, .074), (.075, .066), (0, .080)]


def canvas(px): return Image.new('RGBA', (px * SS, px * SS))


def finish(im, line):
    """검은 윤곽선을 두르고 줄인다. line은 완성 크기 px."""
    a = im.getchannel('A').point(lambda v: 255 if v > 127 else 0); r = round(line * SS)
    big = a
    for _ in range(r // 4): big = big.filter(ImageFilter.MaxFilter(9)) if _ % 2 else ImageChops.lighter(big, disc(big, 4))
    out = Image.new('RGBA', im.size); out.putalpha(big); out.alpha_composite(im)
    return out.resize((im.width // SS, im.height // SS), Image.BOX)


def disc(a, r):
    """원형 팽창."""
    out = a
    for dx in range(-r, r + 1):
        dy = int((r * r - dx * dx) ** .5)
        s = ImageChops.offset(a, dx, 0); out = ImageChops.lighter(out, s.filter(ImageFilter.MaxFilter(3)) if dy < 2 else s)
        for y in (-dy, dy): out = ImageChops.lighter(out, ImageChops.offset(a, dx, y))
    return out


def missile(px, cells, flame=False, jet=0):
    im = canvas(px); d = ImageDraw.Draw(im); k = px * SS / cells * CELLS_PER_M; cx = px * SS / 2
    tail = px * SS * .575                                                   # 꼬리의 세로 위치
    P = lambda x, y: (cx + x * k, tail - y * k)
    poly = lambda pts, c: d.polygon([P(*p) for p in pts], fill=c)
    band = lambda a, b, r, c: poly([(-r, a), (r, a), (r, b), (-r, b)], c)
    # 펴진 꼬리날개: 접힌 판의 길이 0.23 m, 편 폭은 접힌 호의 길이
    for s in (1, -1): poly([(s * .07, .386), (s * .115, .30), (s * .185, .22), (s * .185, .155), (s * .07, .155)], FIN)
    poly([(r, y) for y, r in MISSILE] + [(-r, y) for y, r in MISSILE[::-1]], BODY)
    band(.155, .56, .081, COLLAR); band(.075, .155, .074, RING); poly([(-.066, .075), (.066, .075), (.080, 0), (-.080, 0)], NOZZLE)
    band(1.59, 1.77, .075, BAND)                                            # 측면 추력기 띠
    for i in range(3):
        for x in ((-.045, 0, .045) if i % 2 == 0 else (-.0225, .0225)):
            c, r = P(x, 1.63 + .05 * i), .0145 * k; d.ellipse((c[0] - r, c[1] - r, c[0] + r, c[1] + r), fill=PORT)
    out = finish(im, px / cells * .02)
    if flame or jet:
        fl = canvas(px); f = ImageDraw.Draw(fl)
        if flame:
            for n, (w, l, c) in enumerate(zip((.105, .078, .052, .030), (1.90, 1.62, 1.32, .95), FLAME)):
                side = [(w * .72, 0), (w, .16 * l), (w * .93, .40 * l), (w * .55, .72 * l), (0, l)]
                f.polygon([P(x, -y) for x, y in side] + [P(-x, -y) for x, y in side[::-1]], fill=c)
        if jet:                                                             # 추력기 분사. 쏘는 쪽의 반대로 밀린다
            for w, l, c in zip((.085, .058, .030), (.30, .23, .15), FLAME[1:]):
                f.polygon([P(jet * .072, 1.68 + w), P(jet * (.075 + l * .55), 1.68 + w * .62), P(jet * (.075 + l), 1.66), P(jet * (.075 + l * .55), 1.68 - w * .75), P(jet * .072, 1.68 - w)], fill=c)
        fl = fl.resize((px, px), Image.BOX); fl.alpha_composite(out); out = fl
    return out


def tube(px, cells):
    im = canvas(px); d = ImageDraw.Draw(im); c = px * SS / 2; k = px * SS * .86 / 2.98
    R = lambda a, b, lo, hi, col: d.rectangle((c + a * k, c - hi * k, c + b * k, c - lo * k), fill=col)
    # 축 위치는 가운데에서 앞쪽(+). 반지름 0.1125 m, 두꺼운 테 0.115 m
    R(-1.49, 1.49, -.111, .111, TUBE)
    for a, b in ((-1.45, -1.06), (.01, .14), (.55, .78)): R(a, b, -.1165, .1165, TUBE_COLLAR)
    R(1.06, 1.15, -.1165, .1165, TUBE_COLLAR)
    for a, b in ((-1.49, -1.45), (1.45, 1.49)): R(a, b, -.119, .119, TUBE_CAP)
    R(-.86, -.70, .100, .135, TUBE_CLAMP); R(-.70, -.50, .108, .124, TUBE_DARK); R(-.50, -.43, .100, .135, TUBE_CLAMP)
    return finish(im, px / cells * .02)


def main():
    out = Path(sys.argv[1]) if len(sys.argv) > 1 else HERE / 'output'; out.mkdir(parents=True, exist_ok=True)
    for name, a in {'HDA_MGM166D': {}, 'HDA_MGM166D_Fire': dict(flame=True), 'HDA_MGM166D_FireLeft': dict(flame=True, jet=-1), 'HDA_MGM166D_FireRight': dict(flame=True, jet=1)}.items():
        im = missile(1024, 4.4, **a); b = im.getbbox(); assert min(b[:2]) > 2 and max(b[2:]) < 1022, (name, b); assert b[0] > 386 and b[2] < 638; im.crop((384, 0, 640, 1024)).save(out / f'{name}.png', optimize=True); print(name, b)      # 좁은 캔버스: 게임이 짧은 변으로 그림자 크기를 정한다
    im = tube(512, 1.5); im.save(out / 'HDA_MGM166D_Tube.png', optimize=True); print('tube', im.getbbox())


if __name__ == '__main__': main()
