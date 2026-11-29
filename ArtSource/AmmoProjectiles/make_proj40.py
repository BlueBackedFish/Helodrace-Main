"""40x46mm 유탄 비행 투사체(탄피 없는 탄두) 텍스처 SVG 생성기: M381, M433, M651, 스펀지(+ 신규 M441, XM1060).

기존 *_proj.png 와 같은 규격: 124x124, 탄두 끝이 위, x=64 중심, 끝이 y=3. 척도 0.5 px/mm.
형상은 TM 43-0001-28 M381 단면도와 M433 단면 사진을 따른다: 얇은 오자이브(탄두 윗덮개) 아래 신관부, 몸통 원통,
회전 밴드, 그리고 탄피 안에 들어 있던 아랫부분이 둥글게 닫힌 밑면(전체 탄두 길이 약 75~95mm, 지름 40mm).
채색·오자이브 윤곽은 Ammo40/make_ammo40.py 와 같은 정의를 쓴다. 셀 채색(외곽선·그라데이션·반투명 없음).

    python ArtSource/AmmoProjectiles/make_proj40.py
"""
import importlib.util, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(HERE, "output")

def load(name, rel):
    spec = importlib.util.spec_from_file_location(name, os.path.join(ROOT, rel))
    m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m); return m

a40 = load("a40", "Ammo40/make_ammo40.py")
SC, CXP, TIP_Y = 0.5, 64.0, 3.0
COPPER = "a8672f"
HEAD = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 124 124" width="124" height="124"><defs>'

def projectile(fn, a_b, bounds_fn):
    """탄두 윤곽: 둥근 밑면(a_b) + 몸통 + 이음선의 회전 밴드 + 윗부분(Ammo40과 동일)."""
    t = fn(); j, top, prof = t["joint"], t["top"], t["prof"]
    RT = a40.RT
    i0 = next(i for i, p in enumerate(prof) if p == (j, RT))
    lower = [(a_b, RT-6.0), (a_b+0.8, RT-3.4), (a_b+2.5, RT-1.6), (a_b+5.0, RT-0.5), (j-0.5, RT-0.5)]
    return top, j, lower + prof[i0:], bounds_fn(t, j, top)

def draw(name, top, prof, bounds, lo):
    m = a40
    m.S, m.CX, m.BASE = SC, CXP, TIP_Y + top*SC
    defs, body = [], []
    for i, (hi, col) in enumerate(bounds):
        last = i == len(bounds)-1
        seg = m.cut_below(m.cut(prof, lo), hi + (0 if last else 0.4)) if not last else m.cut(prof, lo)
        body.append(f'<polygon points="{m.poly(seg)}" fill="{m.tone(col, m.CURVED[0][1])}"/>')
        m.region(f"{name}_s{i}", seg, col, defs, body)
        lo = hi
    return HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>"

def b_m381(t, j, top):   # 은회색 몸통 + 구리 밴드 + 주황 오자이브
    return [(j, a40.STEELGRAY), (j+3.6, COPPER), (top-32.8, a40.STEELGRAY), (top, a40.ORANGE)]
def b_m433(t, j, top):
    return [(j, a40.BLACK), (j+3.6, COPPER), (69.0, a40.BLACK), (73.5, a40.ALU), (top, a40.GOLD)]
def b_m651(t, j, top):
    return [(j, "9aa0a6"), (65.0, "d5421c"), (top, "d3d0c2")]
def b_sponge(t, j, top):
    return [(j, a40.BLACK), (j+3.6, COPPER), (62.0, a40.BLACK), (top, "2b7fc2")]
def b_m441(t, j, top):
    return [(j, "2f8f7c"), (j+3.6, COPPER), (73.0, "2f8f7c"), (75.0, a40.ALU), (top, "cdb676")]
def b_xm1060(t, j, top):
    return [(j, "7b6e50"), (j+3.6, COPPER), (108.0, "7b6e50"), (111.0, a40.ALU), (top, "e39a1d")]

# (이름, 생성 함수, 밑면 a_b, 구간 함수)
TYPES = [("M381HE", a40.t_m381, 19.0, b_m381), ("M433DP", a40.t_m433, 20.0, b_m433),
         ("M651CS", a40.t_m651, 22.0, b_m651), ("Sponge", a40.t_sponge, 24.0, b_sponge),
         ("M441", a40.t_m441, 19.0, b_m441), ("XM1060", a40.t_xm1060, 24.0, b_xm1060)]

def main():
    os.makedirs(OUT, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, fn, a_b, bf in TYPES:
        top, j, prof, bounds = projectile(fn, a_b, bf)
        svg = draw(f"p{n}", top, prof, bounds, a_b)
        p = os.path.join(OUT, f"HD_40MMLow{n}_proj.svg")
        open(p, "w", encoding="utf-8").write(svg)
        if ink:
            subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "124", "-h", "124"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
