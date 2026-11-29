"""12.7x99mm(10종)·40x46mm(M381, M433, M651, 스펀지) 비행 투사체 텍스처 SVG 생성기.

기존 *_proj.png 와 같은 규격: 124x124, 탄두가 위(뾰족한 쪽이 위), x=64 중심, 끝이 y=3. 척도 0.5 px/mm
(12.7mm 탄두 폭 6px, 길이 58mm → 29px). 탄두 윤곽·색은 Ammo127/Ammo40 생성기와 같은 정의를 쓴다.
예광탄(M1, M17, M20, M962, MK300)은 반투명 글로우 대신 뒤로 가늘어지는 불투명 2단 꼬리를 단다.
셀 채색 방식은 Ammo556과 같다(외곽선·그라데이션·반투명 없음).

    python ArtSource/AmmoProjectiles/make_proj.py
"""
import importlib.util, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
OUT = os.path.join(HERE, "output")

def load(name, rel):
    spec = importlib.util.spec_from_file_location(name, os.path.join(ROOT, rel))
    m = importlib.util.module_from_spec(spec); spec.loader.exec_module(m); return m

a127 = load("a127", "Ammo127/make_ammo127.py")
a40 = load("a40", "Ammo40/make_ammo40.py")

SC, CXP, TIP_Y = 0.5, 64.0, 3.0
TRACER = {"M1", "M17", "M20", "M962", "MK300"}
HEAD = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 124 124" width="124" height="124"><defs>'

def draw(m, name, prof, segs, jacket, lo, top, tracer):
    m.S, m.CX, m.BASE = SC, CXP, TIP_Y + top*SC
    defs, body = [], []
    if tracer:   # 뒤로 가늘어지는 불투명 꼬리(바깥 어두운 빨강 + 안쪽 밝은 심)
        tail_a = lo
        for w, col in ((3.6, "#c42222"), (1.8, "#ff6a55")):
            x0, y0 = m.px(tail_a, 0)
            body.append(f'<polygon points="{x0-w:.2f},{y0:.2f} {x0+w:.2f},{y0:.2f} {x0:.2f},{y0+80*w/3.6:.2f}" fill="{col}"/>')
    bounds, a = [], top
    for col, d in segs:
        bounds.append((col, a - d, a)); a -= d
    bounds.append((jacket, lo, a))
    for i, (col, l, h) in enumerate(bounds):
        seg = m.cut_below(m.cut(prof, l), h) if h < top else m.cut(prof, l)
        body.append(f'<polygon points="{m.poly(seg)}" fill="{m.tone(col, m.CURVED[0][1])}"/>')
        m.region(f"{name}_s{i}", seg, col, defs, body)
    return HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>"

def build():
    out = {}
    for n, c in a127.TYPES.items():
        prof = a127.bullet_profile(c)
        rb = a127.BUL_D/2
        start = a127.OAL - 58.0
        prof = [(start, rb-0.9), (start+2.2, rb)] + prof[1:]      # 보트테일 밑면(탄두 전체 길이 58mm)
        out[f"HD_12X99MM{n}_proj"] = draw(a127, f"p{n}", prof, [(col, d) for col, d in c["segs"]], c["jacket"], start, a127.OAL, n in TRACER)
    for n in ("M381HE", "M433DP", "M651CS", "Sponge"):
        t = getattr(a40, {"M381HE": "t_m381", "M433DP": "t_m433", "M651CS": "t_m651", "Sponge": "t_sponge"}[n])()
        top, j, prof = t["top"], t["joint"], t["prof"]
        prof = [(j, a40.RT)] + [p for p in prof if p[0] > j]
        segs, hi_prev, lst = t["segs"], j, []
        # a40의 구간은 (끝 a, 색) 아래→위. a127 형식(끝에서부터 길이)으로 바꾼다.
        bounds = [(hi, col) for hi, col in segs]
        rev, prev_top = [], top
        for hi, col in reversed(bounds[1:]):
            pass
        lst = []
        upper = top
        for k in range(len(bounds)-1, 0, -1):
            hi, col = bounds[k]
            lo_k = bounds[k-1][0]
            lst.append((col, upper - lo_k)); upper = lo_k
        out[f"HD_40MMLow{n}_proj"] = draw(a40, f"q{n}", prof, lst, bounds[0][1], j, top, False)
    return out

def main():
    os.makedirs(OUT, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, svg in build().items():
        p = os.path.join(OUT, n + ".svg")
        open(p, "w", encoding="utf-8").write(svg)
        if ink:
            subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "124", "-h", "124"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
