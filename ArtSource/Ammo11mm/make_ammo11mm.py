"""11x59mmR(그라) 단발 탄과 빈 탄피 텍스처 생성기: 납 보통탄, 소이탄.

윤곽 함수와 채색 방식은 Ammo3006 생성기를 그대로 불러 쓰고 치수만 바꾼다. 척도도 같은 2.15 px/mm 다.
탄피 길이 59.2, 전장 75.7, 림 지름 16.7, 탄두 지름 11.0 mm 는 IWM 소장품 치수다. 몸통·어깨·목 지름과 림 두께는
11x59mmR 도면 통용값을 반올림한 것이다. 소이탄의 식별색은 자료를 찾지 못해 칠하지 않고, 재킷 색으로만 구분한다.

    python ArtSource/Ammo11mm/make_ammo11mm.py
"""
import importlib.util, os, shutil, subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "output")
AMMO = os.path.join(ROOT, "Textures", "Weapons", "GreatWar", "Ammo", "11x59mmR")
SHELL = os.path.join(ROOT, "Textures", "Weapons", "Modular", "Ammunition", "Shell")


def load(name, *path):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, "..", *path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


m = load("make_ammo3006", "Ammo3006", "make_ammo3006.py")
fired = load("make_fired_cases", "FiredCases", "make_fired_cases.py")

m.OAL, m.CASE_L = 75.7, 59.2
m.BASE = 128.0 + m.OAL * m.S / 2
m.RIM_D, m.RIM_T = 16.7, 2.2
m.BASE_D, m.SH_D, m.NECK_D, m.BUL_D = 13.8, 13.4, 11.7, 11.0
m.GRV_D = m.BASE_D                      # 림식 탄피: 추출 홈이 없다
m.BODY_L, m.SH_L = 37.5, 42.5
f = m.f
m.CASE = [(0, m.RIM_D/2-f), (f, m.RIM_D/2), (m.RIM_T, m.RIM_D/2), (m.RIM_T, m.GRV_D/2), (2.6, m.GRV_D/2),
          (4.0, m.BASE_D/2), (m.BODY_L, m.SH_D/2), (m.SH_L, m.NECK_D/2), (m.CASE_L, m.NECK_D/2)]
m.HEAD = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'

ROUNDS = {
    "HD_11x59R_Ball": dict(cyl=3.0, rt=3.2, jacket="8b8e92", tip=None),        # 둥근 납 탄두
    "HD_11x59R_Incendiary": dict(cyl=2.0, rt=1.6, jacket=m.CU, tip=None),      # 재킷 탄두
}


def main():
    for d in (OUT, AMMO, SHELL):
        os.makedirs(d, exist_ok=True)
    ink = shutil.which("inkscape") or r"C:\Program Files\Inkscape\bin\inkscape.exe"
    images = {n: (m.round_svg(n, c), AMMO) for n, c in ROUNDS.items()}
    images["HD_Shell_11x59R"] = (fired.fired_case_svg(m, "HD_Shell_11x59R"), SHELL)
    for name, (text, target) in images.items():
        svg = os.path.join(OUT, name + ".svg")
        with open(svg, "w", encoding="utf-8") as handle:
            handle.write(text)
        png = svg[:-4] + ".png"
        subprocess.run([ink, svg, "-o", png, "-w", "256", "-h", "256"], check=True, capture_output=True)
        shutil.copyfile(png, os.path.join(target, name + ".png"))
        print(name)


if __name__ == "__main__":
    main()
