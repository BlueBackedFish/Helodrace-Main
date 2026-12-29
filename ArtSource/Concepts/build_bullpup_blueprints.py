# -*- coding: utf-8 -*-
"""과도기 불펍 전투소총 개념 설계도 생성기.

출력:
  TransitionalBullpupBR_Blueprint.svg  - 외형 설계도 (총몸 외형 + 내부 숨은선)
  TransitionalBullpupBR_Internal.svg   - 내부 기구 배치도 (내부 부품 실선, 총몸은 참고 외곽)

좌표: 1 단위 = 1 mm, 총강축 y=0, 개머리 끝 x=0, 총구 방향 +x, 아래 +y.
내부 부품은 계통별 색으로 구분한다 (가스·작동봉 / 급탄 / 리프트 / 볼트 캐리어 / 격발기·캐치 / 총열).
"""
import os

HERE = os.path.dirname(os.path.abspath(__file__))
BG = "#0e3a68"

GROUPS = [
    ('gas', '#ffa45c', '가스·작동봉 계통'),
    ('feed', '#7fe08f', '급탄 계통 (요크·급탄봉·급탄관)'),
    ('lift', '#e49bff', '경사 리프트'),
    ('bcg', '#6fd3ff', '볼트 캐리어 그룹'),
    ('fcg', '#ff8fa3', '격발기·지연 캐치'),
    ('brl', '#eaf5ff', '총열·약실'),
]

STYLE = """
text { font-family: 'Malgun Gothic','Noto Sans KR',sans-serif; fill: #eaf5ff; }
.ln { stroke: #eaf5ff; stroke-width: 1.1; fill: none; stroke-linejoin: round; }
.thin { stroke: #eaf5ff; stroke-width: .6; fill: none; }
.env { stroke: #6f9cc8; stroke-width: .6; stroke-dasharray: 1.5 2; fill: none; }
.ph { stroke: #ffd27a; stroke-width: .7; stroke-dasharray: 10 3 2 3; fill: none; }
.ctr { stroke: #8ccaff; stroke-width: .5; stroke-dasharray: 14 3 3 3; fill: none; }
.dim { stroke: #bfe3ff; stroke-width: .5; fill: none; }
.ext { stroke: #bfe3ff; stroke-width: .4; fill: none; }
.cut { stroke: #ff9a9a; stroke-width: 1.4; stroke-dasharray: 12 3 3 3; fill: none; }
.mv { stroke: #ffd27a; stroke-width: 1.2; fill: none; }
.lead { stroke: #eaf5ff; stroke-width: .45; fill: none; }
.wave { stroke-width: 1.4; fill: none; stroke-linejoin: round; }
.fill { fill: #8ccaff; fill-opacity: .45; stroke: #eaf5ff; stroke-width: .6; }
.rnd { fill: #ffd27a; fill-opacity: .32; stroke: #ffd27a; stroke-width: .7; }
.ip { stroke-width: 1.25; fill-opacity: .2; stroke-linejoin: round; }
.hp { stroke-width: .8; stroke-dasharray: 4 2.5; stroke-opacity: .9; }
.ip.brl { fill-opacity: .06; }
""" + ''.join(f".{g} {{ stroke: {c}; fill: {c}; }}\n" for g, c, _ in GROUPS) + """
.hp, .open { fill: none; }
.ns * { vector-effect: non-scaling-stroke; }
.s6 { font-size: 6.5px; }
.s7 { font-size: 7.2px; }
.s8 { font-size: 8px; }
.s9 { font-size: 9px; font-weight: bold; }
.s11 { font-size: 11px; font-weight: bold; }
.s13 { font-size: 13px; font-weight: bold; }
.dimt { fill: #bfe3ff; font-size: 7.5px; }
.wt { fill: #0e3a68; font-size: 7px; font-weight: bold; }
.bn { font-size: 8px; font-weight: bold; }
.cutt { fill: #ff9a9a; font-size: 9px; font-weight: bold; }
.yel { fill: #ffd27a; }
"""

DEFS = f"""<defs>
<pattern id="grid" width="20" height="20" patternUnits="userSpaceOnUse"><path d="M20,0 L0,0 0,20" fill="none" stroke="#174b82" stroke-width=".4"/></pattern>
<pattern id="hatch" width="4" height="4" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><line x1="0" y1="0" x2="0" y2="4" stroke="#8ccaff" stroke-width=".6"/></pattern>
<pattern id="rail" width="10.01" height="8" patternUnits="userSpaceOnUse"><rect x="0" y="0" width="5.3" height="8" fill="#8ccaff" opacity=".45"/></pattern>
<marker id="da" viewBox="0 0 10 10" refX="10" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0,2 L10,5 L0,8 Z" fill="#bfe3ff"/></marker>
<marker id="ma" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="6" markerHeight="6" orient="auto"><path d="M0,1 L10,5 L0,9 Z" fill="#ffd27a"/></marker>
<symbol id="warn" overflow="visible"><path d="M0,-7 L7,5 L-7,5 Z" fill="#ffd27a"/></symbol>
<style>{STYLE}</style>
</defs>"""


def warn(x, y, n):
    return f'<use href="#warn" x="{x}" y="{y}"/><text x="{x}" y="{y + 4.5}" text-anchor="middle" class="wt">{n}</text>'


def dimh(x1, x2, y, text, e1=None, e2=None, tx=None):
    s = ''
    if e1 is not None:
        s += f'<path class="ext" d="M{x1},{e1} V{y + (-5 if y < e1 else 5)} M{x2},{e2} V{y + (-5 if y < e2 else 5)}"/>'
    s += f'<line class="dim" x1="{x1}" y1="{y}" x2="{x2}" y2="{y}" marker-start="url(#da)" marker-end="url(#da)"/>'
    s += f'<text x="{tx if tx is not None else (x1 + x2) / 2}" y="{y - 3}" text-anchor="middle" class="dimt">{text}</text>'
    return s


def dimv(x, y1, y2, text, e1=None, e2=None):
    s = ''
    if e1 is not None:
        s += f'<path class="ext" d="M{e1},{y1} H{x - 5} M{e2},{y2} H{x - 5}"/>'
    s += f'<line class="dim" x1="{x}" y1="{y1}" x2="{x}" y2="{y2}" marker-start="url(#da)" marker-end="url(#da)"/>'
    s += f'<text transform="translate({x - 3},{(y1 + y2) / 2}) rotate(-90)" text-anchor="middle" class="dimt">{text}</text>'
    return s


def zig(x1, x2, ymid, amp, n, cls):
    pts = [f'{x1},{ymid}']
    step = (x2 - x1) / n
    for i in range(1, n):
        pts.append(f'{x1 + i * step:.1f},{ymid + (amp if i % 2 else -amp)}')
    pts.append(f'{x2},{ymid}')
    return f'<polyline class="{cls}" points="{" ".join(pts)}"/>'


# ---------------------------------------------------------------- 부품 목록
PARTS = [
    ("소염기", None),
    ("총열 508 (20\") / 옵션 610 (24\")", 'brl'),
    ("쇼트스트로크 가스블록·피스톤", 'gas'),
    ("작동봉 (캐리어 구동)", 'gas'),
    ("피스톤 하부 태핏 (요크 타격)", 'gas'),
    ("요크 (총열 좌측으로 강하)", 'feed'),
    ("급탄봉 (행정 150, 지지면 10.5)", 'feed'),
    ("급탄봉 복귀 스프링·가이드 로드", 'feed'),
    ("탄창 (7.62×51mm급 신규 전용)", 'feed'),
    ("급탄관 (1발 통과, 내경 12.9, L 80)", 'feed'),
    ("경사 리프트 (후단 피벗, 하강 15°)", 'lift'),
    ("리프트 토션 스프링·트립 돌기", 'lift'),
    ("캐리어 지연 캐치", 'fcg'),
    ("볼트 캐리어 그룹 (AR-15급, 170)", 'bcg'),
    ("복좌 스프링 ×2 (상부 리시버 수납)", 'gas'),
    ("약실", 'brl'),
    ("탄피받이 (하방 유도 디플렉터)", None),
    ("모노리틱 상부 레일 (M157 직결)", None),
    ("칙패드 (진동·충격 차폐)", None),
    ("격발기 뭉치·트리거 바", 'fcg'),
    ("권총손잡이·방아쇠", None),
    ("조정간 (좌·우 대칭)", None),
    ("비왕복식 장전손잡이 (좌·우 전환)", 'bcg'),
    ("후방 완충 패드", 'bcg'),
]
GCOL = {g: c for g, c, _ in GROUPS}

BALLOONS = [
    (1, (790, -12), (800, -45)),
    (2, (720, -9), (735, -45)),
    (3, (587, -32), (600, -95)),
    (4, (490, -26), (510, -95)),
    (5, (548, -16), (555, -95)),
    (6, (523, 5), (600, 80)),
    (7, (460, 24), (490, 80)),
    (8, (600, 24), (655, 80)),
    (9, (395, 140), (450, 165)),
    (10, (290, 24), (320, 112)),
    (11, (215, 20), (135, 110)),
    (12, (172, 24), (175, 110)),
    (13, (70, 18), (95, 110)),
    (14, (120, -12), (120, -100)),
    (15, (410, -26), (432, -95)),
    (16, (275, -15), (255, -95)),
    (17, (230, 60), (215, 110)),
    (18, (650, -52), (655, -95)),
    (19, (60, -63), (60, -100)),
    (20, (128, 30), (55, 110)),
    (21, (262, 120), (262, 182)),
    (22, (266, 36), (215, 137)),
    (23, (469, -40), (470, -95)),
    (24, (6, 0), (15, 110)),
]


def balloons():
    s = ['<g>']
    for n, (tx, ty), (bx, by) in BALLOONS:
        dx, dy = tx - bx, ty - by
        d = (dx * dx + dy * dy) ** .5
        ex, ey = bx + dx / d * 8, by + dy / d * 8
        s.append(f'<path class="lead" d="M{tx},{ty} L{ex:.1f},{ey:.1f}"/><circle cx="{tx}" cy="{ty}" r="1.4" fill="#eaf5ff"/>')
    for n, _, (bx, by) in BALLOONS:
        g = PARTS[n - 1][1]
        col = GCOL[g] if g else '#eaf5ff'
        s.append(f'<circle cx="{bx}" cy="{by}" r="8" style="fill:{BG};stroke:{col};stroke-width:1.1"/>'
                 f'<text x="{bx}" y="{by + 3}" text-anchor="middle" class="bn">{n}</text>')
    s.append('</g>')
    return ''.join(s)


# ---------------------------------------------------------------- 리프트 (상승 자세 기준 국부 좌표)
LIFT_PIVOT = (172, 18)
LIFT_DOWN = 15


def lifter(c):
    o = c + ' open'
    return ('<g>'
            f'<rect class="{c}" x="184" y="8" width="66" height="3"/>'
            f'<path class="{o}" d="M184,11 L175.5,16.3 M168.4,19.4 L159.6,22.5 M250,8 V5.5"/>'
            f'<rect class="{c}" x="243" y="11" width="6" height="3.5"/>'
            f'<circle class="{c}" cx="172" cy="18" r="4"/>'
            f'<circle class="{o}" cx="172" cy="18" r="7" stroke-dasharray="2 1.5"/>'
            f'<circle class="{c}" cx="158" cy="23" r="1.8"/>'
            '</g>')


def lifter_down(c, inner=''):
    return f'<g transform="rotate({LIFT_DOWN} {LIFT_PIVOT[0]} {LIFT_PIVOT[1]})">{lifter(c)}{inner}</g>'


# ---------------------------------------------------------------- 외형
def envelope(c, ext):
    hatch = ' fill="url(#hatch)"' if ext else ''
    s = [
        f'<path class="{c}" d="M0,-52 L250,-56 L250,56 L30,56 Q6,56 0,46 Z"/>',
        f'<path class="{c}" d="M-12,-50 L0,-52 L0,46 L-12,50 Z"{hatch}/>',
        f'<rect class="{c}" x="25" y="-63" width="170" height="8" rx="3"{hatch}/>',
        f'<path class="{c}" d="M250,-44 H676 L680,-38 V24 L664,36 H328 V46 H250"/>',
        f'<path class="{"thin" if ext else c}" d="M250,4 H680"/>',
        f'<rect class="{c}" x="250" y="-52" width="422" height="8"' + (' fill="url(#rail)"' if ext else '') + '/>',
        f'<rect class="{c}" x="462" y="-42" width="14" height="12" rx="3"/>',
        f'<path class="{c}" d="M252,46 H294 L278,150 Q276,158 268,158 H242 Q234,158 235,150 Z"/>',
        f'<path class="{c}" d="M287,72 Q289,82 300,82 H322 Q328,82 328,74 V46"/>',
        f'<path class="{c}" d="M306,46 Q313,58 307,70"/>',
        f'<circle class="{c}" cx="266" cy="36" r="5"/><path class="{c}" d="M266,36 L278,31"/>',
        f'<path class="{c}" d="M176,-16 H248 V56 L236,72 H188 L176,56 Z"' + (' fill="url(#hatch)" fill-opacity=".6"' if ext else '') + '/>',
        f'<path class="{c}" d="M190,72 H234" stroke-width="2"/>',
        f'<rect class="{c}" x="328" y="36" width="78" height="6"/>',
    ]
    for x in (440, 470, 560, 610, 640):
        s.append(f'<rect class="{"thin" if ext else c}" x="{x}" y="-2" width="20" height="5" rx="2.5"/>')
    return ''.join(s)


def internals(b):
    """b = 'ip' (내부도 실선) 또는 'hp' (외형도 숨은선)."""
    def k(g, open_=False):
        return f'{b} {g}' + (' open' if open_ else '')
    rnd = 'rnd' if b == 'ip' else 'hp rnd open'
    s = [
        f'<path class="{k("brl")}" d="M250,-15 H305 L312,-10 H680 V10 H312 L305,15 H250 Z"/>',
        f'<rect class="{rnd}" x="252" y="-6" width="60" height="12" rx="1"/>',
        f'<rect class="{k("gas")}" x="572" y="-32" width="30" height="44"/>',
        f'<path class="{k("gas", 1)}" d="M587,-10 V-21"/>',
        f'<rect class="{k("gas")}" x="566" y="-30" width="20" height="16"/>',
        f'<rect class="{k("gas")}" x="528" y="-18" width="38" height="4"/>',
        f'<rect class="{k("gas")}" x="234" y="-28.5" width="332" height="5"/>',
        zig(236, 420, -26, 6, 22, k("gas", 1)),
        f'<rect class="{k("gas")}" x="420" y="-34" width="4" height="16"/>',
        f'<path class="{k("bcg", 1)}" d="M234,-38 H462 M234,-35.5 H462 M234,-38 V-30"/>',
        f'<rect class="{k("feed")}" x="518" y="-18" width="10" height="45"/>',
        f'<rect class="{k("feed")}" x="404" y="21" width="121" height="6"/>',
        f'<rect class="{k("feed")}" x="400" y="18.75" width="4" height="10.5"/>',
        f'<path class="{k("feed", 1)}" d="M406,17.5 H535 M406,30.5 H535 M535,17.5 V30.5"/>',
        f'<rect class="{k("feed")}" x="528" y="23" width="140" height="2"/>',
        f'<rect class="{k("feed")}" x="636" y="18" width="4" height="12"/>',
        zig(640, 664, 24, 4, 8, k("feed", 1)),
        f'<rect class="{k("feed")}" x="664" y="19" width="4" height="10"/>',
        f'<path class="{k("feed")}" d="M250,16 H330 V32 H250 Z"/>',
        f'<path class="{k("feed", 1)}" d="M250,17.55 H330 M250,30.45 H330"/>',
        '<rect class="ph" x="262" y="18" width="60" height="12" rx="1"/>',
        f'<rect class="{rnd}" x="340" y="18" width="60" height="12" rx="1"/>',
        f'<path class="{k("feed", 1)}" d="M340,44 H400 M344,46 L396,52 L348,58 L392,64 L352,70 L388,76"/>',
        f'<rect class="{k("bcg")}" x="80" y="-12.5" width="156" height="25" rx="2"/>',
        f'<rect class="{k("bcg")}" x="236" y="-8" width="14" height="16"/>',
        f'<rect class="{k("bcg")}" x="200" y="-26" width="34" height="13.5"/>',
        f'<path class="{k("bcg", 1)}" d="M130,0 H248" stroke-dasharray="3 2"/>',
        f'<rect class="{k("bcg")}" x="2" y="-12" width="8" height="24"/>',
        f'<path class="{k("fcg")}" d="M60,24 H80 L84,14 H79 L77,19 H62 Z"/><circle class="{k("fcg")}" cx="64" cy="21.5" r="1.6"/>',
        f'<path class="{k("fcg", 1)}" d="M80,26 H148 L157,22"/>',
        f'<circle class="{k("fcg")}" cx="122" cy="34" r="2.5"/>',
        f'<path class="{k("fcg")}" d="M118,37 L136,13.5 L142,15 L128,38 Z"/>',
        f'<rect class="{k("fcg")}" x="100" y="30" width="18" height="14"/>',
        f'<path class="{k("fcg", 1)}" d="M118,42 H302 L306,46"/>',
        lifter_down(k('lift')),
        f'<circle class="{k("lift")}" cx="172" cy="18" r="1.5"/>',
        f'<rect class="{k("bcg", 1)}" x="186" y="-10" width="60" height="20" rx="3" stroke-opacity=".5"/>',
    ]
    return ''.join(s)


def main_view(sheet):
    ext = sheet == 'ext'
    s = ['<g transform="translate(150,255)">',
         '<line class="ctr" x1="-30" y1="0" x2="830" y2="0"/>']
    if ext:
        s.append(envelope('ln', True))
        s.append(internals('hp'))
    else:
        s.append(envelope('env', False))
        s.append(internals('ip'))
    s.append('<rect class="ln" x="680" y="-9" width="78" height="18"/>'
             '<rect class="ln" x="758" y="-12" width="50" height="24" rx="2"/>'
             '<path class="thin" d="M770,-12 V-4 M782,-12 V-4 M794,-12 V-4 M770,12 V4 M782,12 V4 M794,12 V4"/>')
    mag = 'M332,42 H402 L410,176 Q396,186 344,183 L338,176 Z'
    if ext:
        s.append(f'<path class="ln" d="{mag}"/><path class="thin" d="M334.1,90 H404.9 M335.9,130 H407.3 M337.5,165 H409.3"/>')
    else:
        s.append(f'<path class="ip feed" d="{mag}" style="fill-opacity:.08"/>')
    s.append(lifter('ph'))
    s.append('<path class="ph" d="M280,-52 V-61 H295 V-108 H395 V-61 H400 V-52"/><circle class="ph" cx="380" cy="-85" r="10"/>'
             '<text x="335" y="-82" text-anchor="middle" class="s7 yel">M157 (참고)</text>')
    s.append('<text x="292" y="12" text-anchor="middle" class="s6 yel">이송 중 1발</text>')
    if not ext:
        s.append('<rect class="ph" x="10" y="-12.5" width="156" height="25" rx="2"/><rect class="ph" x="166" y="-8" width="14" height="16"/>'
                 '<text x="40" y="-20" text-anchor="middle" class="s6 yel">캐리어 후퇴 위치</text>'
                 '<rect class="ph" x="250" y="18.75" width="4" height="10.5"/><rect class="ph" x="368" y="-18" width="10" height="45"/>'
                 '<text x="374" y="-46" text-anchor="middle" class="s6 yel">요크 행정 끝</text>')
    if ext:
        s.append('<path class="cut" d="M300,8 V40"/><text x="304" y="8" class="cutt">A</text><text x="304" y="48" class="cutt">A</text>'
                 '<path class="cut" d="M215,-72 V92"/><text x="206" y="-75" class="cutt">C</text><text x="219" y="100" class="cutt">C</text>')
    else:
        s.append('<path class="cut" d="M523,-60 V44"/><text x="527" y="-62" class="cutt">D</text><text x="527" y="52" class="cutt">D</text>')
    s.append(dimh(-12, 808, -150, '전장 820 (20" 총열 기준)', -52, -14, tx=397))
    s.append(dimh(250, 758, -132, '총열 508 (20") · 옵션 610 (24")', -54, -11, tx=600))
    s.append(dimh(0, 250, -120, '후방 하우징 250 (작동부 수납)', -54, -58))
    s.append(dimh(80, 250, -78, 'BCG 170', -66, -58, tx=165))
    if not ext:
        s.append(dimh(180, 250, -88, '행정 70', None, None, tx=215))
        s.append('<path class="ext" d="M180,-14 V-93"/>')
        s.append(dimh(250, 400, 60, '급탄봉 행정 150', 32, 32))
    s.append(dimv(-45, -63, 56, '119', 23, -2))
    s.append(warn(316, 38, 1) + warn(620, -40, 2) + warn(244, 86, 3) + warn(175, -36, 4))
    s.append(balloons())
    s.append('</g>')
    return ''.join(s)


def parts_table():
    rh = 12.5
    h = 16 + rh * len(PARTS)
    s = ['<g transform="translate(975,30)">',
         f'<rect class="ln" x="0" y="0" width="197" height="{h}"/>',
         '<rect class="thin" x="0" y="0" width="197" height="16" style="fill:#174b82"/>'
         '<text x="98" y="11.5" text-anchor="middle" class="s9">부품 목록</text>',
         f'<path class="thin" d="M24,16 V{h}"/>']
    for i, (name, g) in enumerate(PARTS):
        y = 16 + rh * (i + 1)
        if i < len(PARTS) - 1:
            s.append(f'<path class="thin" d="M0,{y} H197"/>')
        if g:
            s.append(f'<rect x="3" y="{y - rh + 3}" width="3" height="{rh - 6}" fill="{GCOL[g]}"/>')
        s.append(f'<text x="14" y="{y - 3.5}" text-anchor="middle" class="s7">{i + 1}</text>'
                 f'<text x="29" y="{y - 3.5}" class="s7">{name}</text>')
    s.append('</g>')
    return ''.join(s), 30 + h


def legend(y0, sheet):
    ext = sheet == 'ext'
    rows = ([('ln', '외형선'), ('hp brl', '숨은선 (내부)')] if ext else
            [('env', '총몸 외곽 (참고)'), ('ip brl', '내부 부품')])
    rows += [('ph', '가상선 (이동·참고)'), ('ctr', '중심선'), ('cut', '절단선')]
    s = [f'<g transform="translate(975,{y0})"><rect class="ln" x="0" y="0" width="197" height="110"/>'
         '<text x="8" y="13" class="s9">범례</text>']
    y = 26
    for cls, t in rows:
        s.append(f'<line class="{cls}" x1="6" y1="{y}" x2="30" y2="{y}"/><text x="34" y="{y + 2.5}" class="s6">{t}</text>')
        y += 12
    s.append(f'<use href="#warn" x="18" y="{y + 1}"/><text x="34" y="{y + 2.5}" class="s6">설계 제약</text>')
    y = 26
    for g, c, t in GROUPS:
        s.append(f'<rect x="100" y="{y - 4}" width="12" height="7" fill="{c}" fill-opacity=".35" stroke="{c}"/>'
                 f'<text x="116" y="{y + 2.5}" class="s6">{t.split(" (")[0]}</text>')
        y += 12
    s.append(f'<rect x="100" y="{y - 4}" width="12" height="7" class="rnd"/><text x="116" y="{y + 2.5}" class="s6">탄 (CTA)</text>')
    s.append('</g>')
    return ''.join(s)


def title_block(title, no, extra):
    return (f'<g transform="translate(830,730)"><rect class="ln" width="342" height="85"/>'
            f'<text x="171" y="17" text-anchor="middle" class="s11">{title}</text>'
            '<path class="thin" d="M0,24 H342 M0,44 H342 M0,64 H342 M171,24 V85 M40,24 V85 M211,24 V85"/>'
            '<g class="s7">'
            '<text x="8" y="37">구분</text><text x="48" y="37">개념안 (검토용)</text>'
            f'<text x="179" y="37">도번</text><text x="219" y="37">{no}</text>'
            '<text x="8" y="57">척도</text><text x="48" y="57">1:1 (별도 표기 외)</text>'
            '<text x="179" y="57">단위</text><text x="219" y="57">mm</text>'
            f'<text x="8" y="78">기준</text><text x="48" y="78">{extra}</text>'
            '<text x="179" y="78">일자</text><text x="219" y="78">2026-12-17</text>'
            '</g></g>')


def notes(lines, cons, h=220):
    s = [f'<g transform="translate(830,505)"><rect class="thin" width="342" height="{h}"/>'
         '<text x="8" y="15" class="s9">주기 (설계 기준)</text><g class="s7">']
    y = 28
    for ind, t in lines:
        s.append(f'<text x="{8 + ind * 10}" y="{y}">{t}</text>')
        y += 10.2
    y += 3
    s.append(f'</g><text x="8" y="{y}" class="s9">설계 제약</text><g class="s7">')
    y += 13
    for n, ts in cons:
        s.append(warn(14, y - 3, n))
        for t in ts:
            s.append(f'<text x="26" y="{y}">{t}</text>')
            y += 10
        y += 4
    s.append('</g></g>')
    return ''.join(s)


CONS = [
    (1, ["급탄 경로 오염·마찰: 탄매·먼지가 리프트·급탄관에 누적,",
         "스테인리스 탄피 마찰, CTA 탄피 선단 턱 걸림 가능"]),
    (2, ["작동 마진 축소: 극한 환경·정비 소홀·탄약 압력 편차 시 여유 좁음"]),
    (3, ["디플렉터 돌출: 장비·엄폐물 걸림, 하부 청소 동선 번거로움"]),
    (4, ["잔여 2차 반동: 캐리어·급탄봉·리프트 행정 끝단 충돌"]),
]


def page(body):
    return ('<?xml version="1.0" encoding="UTF-8"?>\n'
            '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1189 841" width="1189" height="841">'
            + DEFS +
            f'<rect width="1189" height="841" fill="{BG}"/><rect width="1189" height="841" fill="url(#grid)"/>'
            '<rect x="12" y="12" width="1165" height="817" class="ln"/><rect x="16" y="16" width="1157" height="809" class="thin"/>'
            + body + '</svg>\n')


def panel_aa():
    f = GCOL['feed']
    return ('<g><rect class="thin" x="30" y="505" width="195" height="310"/>'
            '<text x="127" y="522" text-anchor="middle" class="s9">단면 A-A (4:1)</text>'
            '<text x="127" y="534" text-anchor="middle" class="s7">급탄관 (10)</text>'
            '<g transform="translate(127,620)">'
            f'<path stroke="{f}" stroke-width="1.1" fill="url(#hatch)" fill-rule="evenodd" d="M-31.8,0 a31.8,31.8 0 1,0 63.6,0 a31.8,31.8 0 1,0 -63.6,0 Z M-25.8,0 a25.8,25.8 0 1,0 51.6,0 a25.8,25.8 0 1,0 -51.6,0 Z"/>'
            f'<rect x="-12" y="-34" width="24" height="10.6" fill="{BG}"/><rect x="24" y="-5" width="10" height="10" fill="{BG}"/>'
            f'<path stroke="{f}" stroke-width="1.1" fill="none" d="M-12,-29.4 V-22.8 L-9.5,-24 M12,-29.4 V-22.8 L9.5,-24 M25.3,-5 H31.4 M25.3,5 H31.4"/>'
            '<circle class="ph" r="24"/><circle class="ph" r="15"/>'
            '<path class="ctr" d="M-40,0 H40 M0,-40 V40"/>'
            '<line class="dim" x1="-25.8" y1="12" x2="25.8" y2="12" marker-start="url(#da)" marker-end="url(#da)"/>'
            '<text x="0" y="9" text-anchor="middle" class="dimt">∅12.9</text>'
            '<path class="ext" d="M-31.8,2 V49 M31.8,2 V49"/>'
            '<line class="dim" x1="-31.8" y1="45" x2="31.8" y2="45" marker-start="url(#da)" marker-end="url(#da)"/>'
            '<text x="0" y="42" text-anchor="middle" class="dimt">∅15.9</text>'
            '<path class="lead" d="M10,-27 L34,-52 H48"/><text x="36" y="-55" class="s6">가이드 립</text><text x="36" y="-46" class="s6">상부 슬롯 폭 6.0</text>'
            '<path class="lead" d="M31,3 L46,18 H60"/><text x="44" y="27" class="s6">청소·배출 슬롯</text>'
            '<path class="lead" d="M-17,-17 L-38,-44 H-60"/><text x="-90" y="-47" class="s6">이송 중 탄 ∅12.0</text><text x="-90" y="-38" class="s6">(가상선, CTA)</text>'
            '<text x="0" y="66" text-anchor="middle" class="s6">내경 12.6~13.2 = 탄피 ∅12 + 공차 0.6~1.2</text>'
            '</g>'
            '<g transform="translate(127,736)">'
            '<text x="0" y="-14" text-anchor="middle" class="s7">급탄관 측면 (1:1) — 1발 통과</text>'
            f'<rect x="-40" y="-8" width="80" height="16" stroke="{f}" stroke-width="1.1" fill="none"/>'
            f'<path stroke="{f}" stroke-width=".7" stroke-dasharray="4 2.5" d="M-40,-6.45 H40 M-40,6.45 H40"/>'
            '<rect class="ph" x="-30" y="-6" width="60" height="12" rx="1"/>'
            '<text x="-40" y="-24" class="s6">← 리프트</text><text x="40" y="-24" text-anchor="end" class="s6">탄창 →</text>'
            '<path class="ext" d="M-40,10 V28 M40,10 V28"/>'
            '<line class="dim" x1="-40" y1="24" x2="40" y2="24" marker-start="url(#da)" marker-end="url(#da)"/>'
            '<text x="0" y="21" text-anchor="middle" class="dimt">80 (허용 80~130)</text>'
            '<text x="0" y="42" text-anchor="middle" class="s6">평상시 비어 있음, 이송 중에만 1발</text>'
            + warn(-70, 60, 1) + '<text x="-58" y="63" class="s6">탄매·먼지 누적 / 탄피 마찰</text>'
            '</g></g>')


def panel_b():
    f = GCOL['feed']
    return ('<g><rect class="thin" x="230" y="505" width="170" height="310"/>'
            '<text x="315" y="522" text-anchor="middle" class="s9">상세 B (3:1)</text>'
            '<text x="315" y="534" text-anchor="middle" class="s7">급탄봉 (7) 선단</text>'
            '<g transform="translate(300,640)">'
            f'<rect x="0" y="-9" width="70" height="18" stroke="{f}" stroke-width="1.1" fill="{f}" fill-opacity=".2"/>'
            f'<rect x="-6" y="-15.75" width="6" height="31.5" stroke="{f}" stroke-width="1.1" fill="url(#hatch)"/>'
            '<rect class="rnd" x="-45" y="-18" width="39" height="36"/>'
            '<path class="ph" d="M-6,-8 H-20 V8 H-6"/>'
            '<path class="thin" d="M-45,-22 l-4,8 l6,8 l-6,8 l6,8 l-6,8 l4,6"/>'
            '<path class="ctr" d="M-55,0 H78"/>'
            '<line class="mv" x1="60" y1="28" x2="0" y2="28" marker-end="url(#ma)"/>'
            '<text x="30" y="40" text-anchor="middle" class="s6">격발 시 후방 행정</text>'
            '<text x="-26" y="-24" text-anchor="middle" class="s6 yel">탄피 전면</text>'
            '<text x="68" y="-13" class="s6" text-anchor="end">급탄봉</text>'
            '<text x="0" y="62" text-anchor="middle" class="s6">선단 지지면 10.5 (10~11)</text>'
            '<text x="0" y="73" text-anchor="middle" class="s6">볼트가 탄을 빼내듯 탄창 최상단 탄의</text>'
            '<text x="0" y="84" text-anchor="middle" class="s6">CTA 평면 선단 링부를 뒤로 밀어</text>'
            '<text x="0" y="95" text-anchor="middle" class="s6">급탄관 → 리프트까지 한 번에 이송</text>'
            '<text x="0" y="110" text-anchor="middle" class="s6">탄두는 탄피 안 — 지지면과 비접촉</text>'
            + warn(-60, 128, 1) + '<text x="-48" y="131" class="s6">선단 턱 걸림 주의</text>'
            '</g></g>')


def panel_cc():
    return ('<g><rect class="thin" x="405" y="505" width="105" height="310"/>'
            '<text x="457" y="522" text-anchor="middle" class="s9">단면 C-C</text>'
            '<text x="457" y="534" text-anchor="middle" class="s7">(1:1, 후방에서)</text>'
            '<g transform="translate(450,640)">'
            '<rect class="ln" x="-20" y="-63" width="40" height="8" rx="3" fill="url(#hatch)"/>'
            '<path class="ln" fill="url(#hatch)" fill-rule="evenodd" d="M-20,-55 H20 V56 H-20 Z M-17.5,-52.5 H17.5 V53.5 H-17.5 Z"/>'
            f'<rect x="16.5" y="-10" width="4" height="20" fill="{BG}"/>'
            '<circle class="ip bcg" r="12.5"/><circle class="ip bcg open" r="4"/>'
            '<rect class="ip bcg" x="-6" y="-26" width="12" height="13.5"/>'
            '<path class="ip lift open" d="M-7,15 V22 H7 V15"/><rect class="ip lift" x="-6" y="19.4" width="12" height="2.6"/>'
            '<rect class="ip fcg" x="-1.5" y="41" width="3" height="2"/>'
            '<path class="ln" d="M20,-16 H38 V56 L30,72 M20,56 L22,72"/>'
            '<rect class="fill" x="23" y="60" width="6" height="10"/>'
            '<line class="mv" x1="26" y1="74" x2="26" y2="88" marker-end="url(#ma)"/>'
            '<path class="ctr" d="M-26,0 H44 M0,-68 V62"/>'
            '<path class="ext" d="M-20,58 V100 M20,58 V100"/>'
            '<line class="dim" x1="-20" y1="96" x2="20" y2="96" marker-start="url(#da)" marker-end="url(#da)"/>'
            '<text x="0" y="93" text-anchor="middle" class="dimt">40</text>'
            '<path class="ext" d="M20,-18 V-38 M38,-18 V-38"/>'
            '<line class="dim" x1="20" y1="-34" x2="38" y2="-34" marker-start="url(#da)" marker-end="url(#da)"/>'
            '<text x="29" y="-37" text-anchor="middle" class="dimt">18</text>'
            + dimv(-34, -63, 56, '119', -22, -22) +
            '<text x="7" y="116" text-anchor="middle" class="s6">캐리어 · 키 · 리프트(하강)</text>'
            '<text x="7" y="126" text-anchor="middle" class="s6">하부: 트리거 바</text>'
            '<text x="7" y="136" text-anchor="middle" class="s6">우: 디플렉터 돌출 18</text>'
            '<text x="7" y="146" text-anchor="middle" class="s6">하방 낙하 배출</text>'
            + warn(7, 162, 3) +
            '</g></g>')


def cycle_panel(ox, oy, title, caps, carrier, lift_up, round_on_lift, rod, arrows, extra=''):
    rod_x = {'rest': 125, 'mid': 104, 'end': 84}[rod]
    s = [f'<g transform="translate({ox},{oy})"><rect class="thin" width="150" height="150"/>'
         f'<text x="8" y="16" class="s9">{title}</text>'
         '<rect class="ip brl" x="84" y="39" width="62" height="12"/>'
         '<rect class="ip gas" x="128" y="31" width="14" height="6"/>'
         '<path class="ip feed open" d="M84,54 H104 M84,66 H104"/>'
         '<rect class="ip feed" x="106" y="66" width="18" height="34" style="fill-opacity:.08"/>']
    if rod == 'rest':
        s.append('<rect class="rnd" x="107" y="56" width="16" height="8"/>')
    if rod == 'mid':
        s.append('<rect class="rnd" x="86" y="56" width="17" height="8"/>')
    s.append(f'<rect class="ip feed" x="{rod_x}" y="58" width="22" height="4"/>'
             f'<path class="ip feed open" d="M{rod_x + 22},60 H{rod_x + 24} V38 H128"/>')
    cx = 14 if carrier == 'r' else 46
    s.append(f'<rect class="ip bcg" x="{cx}" y="38" width="38" height="14"/>')
    if carrier == 'r':
        s.append('<path class="ip fcg" d="M26,60 L30,52 L34,60 Z"/>')
    tray = '<rect class="ip lift" x="54" y="49" width="30" height="2"/><path class="ip lift open" d="M54,51 L36,52"/>'
    rnd = '<rect class="rnd" x="56" y="41" width="26" height="8"/>' if round_on_lift else ''
    if lift_up:
        s.append(f'<g>{tray}{rnd}</g>')
    else:
        s.append(f'<g transform="rotate(17 34 52)">{tray}{rnd}</g>')
    s.append('<circle class="ip lift" cx="34" cy="52" r="2.2"/>')
    s.append(extra)
    for a in arrows:
        s.append(f'<line class="mv" x1="{a[0]}" y1="{a[1]}" x2="{a[2]}" y2="{a[3]}" marker-end="url(#ma)"/>')
    for i, c in enumerate(caps):
        s.append(f'<text x="8" y="{120 + 11 * i}" class="s6">{c}</text>')
    s.append('</g>')
    return ''.join(s)


def cycles():
    s = ['<text x="670" y="500" text-anchor="middle" class="s8">작동 사이클 (개략, 척도 없음)</text>']
    s.append(cycle_panel(518, 505, '① 격발 및 후퇴',
                         ['작동봉 → 캐리어 후퇴, 탄피 측방→하방',
                          '태핏 → 요크 → 급탄봉 동시 후방 행정,',
                          '최상단 탄을 탄창에서 빼내기 시작'],
                         'r', False, False, 'mid',
                         [(70, 30, 20, 30), (60, 70, 60, 96), (130, 106, 100, 106)],
                         '<rect class="ph" x="55" y="62" width="10" height="6"/>'))
    s.append(cycle_panel(673, 505, '② 이송',
                         ['급탄봉이 탄을 급탄관(1발)으로 통과시켜',
                          '하강한 경사 리프트 위로 이송',
                          '끝단에서 리프트 트립 돌기를 침'],
                         'r', False, True, 'end',
                         [(120, 106, 88, 106), (80, 74, 62, 68)]))
    s.append(cycle_panel(518, 660, '③ 승강',
                         ['트립된 리프트가 토션 스프링으로 상승',
                          '상승 끝에서 지연 캐치 해제',
                          '급탄봉 복귀 → 다음 탄이 탄창에서 상승'],
                         'r', True, True, 'rest',
                         [(76, 68, 76, 54), (100, 106, 140, 106)]))
    s.append(cycle_panel(673, 660, '④ 장전·폐쇄',
                         ['캐리어 전진 → 탄 약실 장전·폐쇄',
                          '캐리어가 리프트를 눌러 하강·재걸림',
                          '행정 끝단 충돌 → 잔여 2차 반동'],
                         'b', False, False, 'rest',
                         [(18, 30, 64, 30), (76, 52, 76, 66)],
                         '<rect class="rnd" x="85" y="41" width="24" height="8"/>' + warn(140, 22, 4)))
    return ''.join(s)


EXT_NOTES = [
    (0, "1. 포지션: NGSW(M7) 이후 · LANCE 이전 과도기 불펍 전투소총(BR)"),
    (0, "2. 탄약: 7.62×51mm급 CTA(리세스드 탄두) + .277 퓨리 계열 스테인리스"),
    (1, "하이브리드 탄피, 고압탄 → 장총열(20~24\") 요구. 탄 길이 60 가정"),
    (0, "3. 급탄: M1014 관형탄창 자리에 탄창을 꽂은 구성. 격발 시 급탄봉이"),
    (1, "볼트처럼 탄창 최상단 탄을 뒤로 빼내 급탄관(1발)을 지나 리프트로"),
    (0, "4. 구동: 피스톤 → 상부 작동봉(캐리어) + 하부 태핏 → 요크 → 급탄봉"),
    (1, "리프트는 급탄봉 끝단 트립 → 토션 스프링 상승, 캐리어가 눌러 하강"),
    (0, "5. 600 RPM 이하: 가스 감량 + 지연 캐치가 리프트 상승까지 캐리어 정지"),
    (0, "6. 레일: 모노리틱 상부 피카티니, M157 사통장치 직결"),
    (0, "7. 개머리: 고정형, SCAR 부트 스톡 체급 내 작동부 수납, 칙패드 차폐"),
    (0, "8. 양손: 대칭 조정간, 비왕복식 장전손잡이(좌·우 전환), 하방 배출"),
]


def sheet_ext():
    pt, pend = parts_table()
    body = ('<text x="30" y="40" class="s13">외형 설계도 — 측면도 (우측) · 척도 1:1 · 단위 mm</text>'
            '<text x="30" y="55" class="s7">외형선 / 숨은선(내부 기구, 폐쇄 상태, 계통별 색) / 가상선(리프트 상승 위치·이송 중 탄·참고 외형)</text>'
            + main_view('ext') + pt + legend(pend + 6, 'ext')
            + panel_aa() + panel_b() + panel_cc() + cycles()
            + notes(EXT_NOTES, CONS)
            + title_block('과도기 불펍 전투소총 (가칭) — 외형 설계도', 'CONCEPT-BR-001', '20" 총열 (24" 옵션)'))
    return page(body)


def panel_plan():
    X0 = 120

    def X(x):
        return 40 + (x - X0)

    def Z(z):
        return 540 + z

    def R(x1, x2, z1, z2, cls, extra=''):
        return f'<rect class="{cls}" x="{X(x1):.1f}" y="{Z(z1):.1f}" width="{x2 - x1:.1f}" height="{z2 - z1:.1f}"{extra}/>'

    s = ['<g><rect class="thin" x="30" y="465" width="440" height="150"/>'
         '<text x="38" y="478" class="s9">평면 단면 (1:1, 부분)</text>'
         '<text x="160" y="478" class="s6">총강축 높이 · 상부는 숨은선, 하부 급탄계통 생략 · 위가 좌측</text>'
         '<clipPath id="planclip"><rect x="40" y="496" width="420" height="90"/></clipPath>'
         '<g clip-path="url(#planclip)">']
    s.append('<line class="ctr" x1="0" y1="540" x2="470" y2="540"/>')
    for a in [(0, 250, -20, 20), (250, 680, -23, 23), (176, 248, 20, 38)]:
        s.append(R(*a, 'env'))
    s.append(R(250, 305, -15, 15, 'ip brl') + R(305, 680, -10, 10, 'ip brl'))
    s.append(R(80, 236, -12.5, 12.5, 'ip bcg') + R(236, 250, -8, 8, 'ip bcg'))
    s.append(R(518, 528, -17, 4, 'ip feed'))
    s.append(R(234, 566, -2.5, 2.5, 'hp gas') + R(200, 234, -6, 6, 'hp bcg') + R(528, 566, -2, 2, 'hp gas'))
    for z in (-8.5, 8.5):
        pts = ' '.join(f'{X(236 + i * 8.36):.1f},{Z(z + (4 if i % 2 else -4)):.1f}' for i in range(23))
        s.append(f'<polyline class="hp gas" points="{pts}"/>')
    s.append(R(420, 424, -14, 14, 'hp gas'))
    s.append(R(462, 476, -29, -23, 'ip bcg') + R(462, 476, 23, 29, 'ph') + R(274, 282, -23, -20, 'ln') + R(274, 282, 20, 23, 'ln'))
    s.append('</g>')
    for bx in (40, 460):
        s.append(f'<path class="thin" d="M{bx},496 l-3,10 l6,10 l-6,10 l6,10 l-6,10 l6,10 l-6,10 l6,10 l-3,10"/>')

    def lab(t, tx, tz, px, py, anchor='start'):
        up = py < 540
        return (f'<path class="lead" d="M{X(tx):.1f},{Z(tz):.1f} L{px:.1f},{py + (2 if up else -8)}"/>'
                f'<text x="{px}" y="{py}" class="s6" text-anchor="{anchor}">{t}</text>')
    s.append(lab('복좌 스프링 ×2 · 작동봉 (상부)', 300, -8.5, 70, 492))
    s.append(lab('장전손잡이 좌·우 전환', 469, -26, 260, 492))
    s.append(lab('요크 (총열 좌측으로 강하)', 523, -15, 462, 492, 'end'))
    s.append(lab('캐리어', 160, 6, 50, 602))
    s.append(lab('디플렉터 (우측 돌출 18)', 212, 34, 100, 602))
    s.append(lab('조정간 양측', 278, 22, 220, 602))
    s.append(lab('약실·총열', 400, 9, 300, 602))
    s.append(f'<line class="dim" x1="452" y1="{Z(-23)}" x2="452" y2="{Z(23)}" marker-start="url(#da)" marker-end="url(#da)"/>')
    s.append('<text transform="translate(449,540) rotate(-90)" text-anchor="middle" class="dimt">46</text>')
    s.append(f'<line class="dim" x1="66" y1="{Z(-20)}" x2="66" y2="{Z(20)}" marker-start="url(#da)" marker-end="url(#da)"/>')
    s.append('<text transform="translate(63,540) rotate(-90)" text-anchor="middle" class="dimt">40</text>')
    s.append('</g>')
    return ''.join(s)


def panel_timing():
    x0, x1 = 112, 455
    W = x1 - x0

    def P(pct):
        return x0 + W * pct / 100

    rows = [
        ('캐리어', 'bcg', '폐쇄', '후퇴 70', 628, [(0, 0), (16, 1), (19, .92), (21, 1), (62, 1), (84, 0), (86, .06), (88, 0), (100, 0)]),
        ('급탄봉', 'feed', '탄창 앞', '리프트 150', 668, [(0, 0), (4, 0), (40, 1), (44, 1), (70, 0), (100, 0)]),
        ('리프트', 'lift', '하강', '상승', 708, [(0, 0), (44, 0), (52, 1), (68, 1), (78, 0), (100, 0)]),
        ('지연 캐치', 'fcg', '해제', '걸림', 746, [(0, 0), (16, 0), (16, 1), (52, 1), (52, 0), (100, 0)]),
    ]
    s = ['<g><rect class="thin" x="30" y="620" width="440" height="195"/>'
         '<text x="38" y="634" class="s9">작동 타이밍 (1 사이클 ≈ 100 ms @ 600 RPM)</text>']
    phases = [(0, 16, '①'), (16, 44, '②'), (44, 62, '③'), (62, 100, '④')]
    for a, b, t in phases:
        s.append(f'<text x="{(P(a) + P(b)) / 2}" y="642" text-anchor="middle" class="s8 yel">{t}</text>')
        s.append(f'<path class="ctr" d="M{P(a)},645 V790"/>')
    s.append(f'<path class="ctr" d="M{P(100)},645 V790"/>')
    for name, g, top, bot, y, pts in rows:
        h = 22 if name != '지연 캐치' else 16
        y = y + 22
        s.append(f'<rect x="34" y="{y + h / 2 - 3}" width="3" height="6" fill="{GCOL[g]}"/><text x="40" y="{y + h / 2 + 3}" class="s7">{name}</text>')
        s.append(f'<text x="{x0 - 4}" y="{y + 3}" text-anchor="end" class="s6">{top}</text>'
                 f'<text x="{x0 - 4}" y="{y + h + 2}" text-anchor="end" class="s6">{bot}</text>')
        s.append(f'<path class="thin" d="M{x0},{y} H{x1} M{x0},{y + h} H{x1}" stroke-opacity=".35"/>')
        s.append(f'<polyline class="wave" stroke="{GCOL[g]}" points="' + ' '.join(f'{P(p):.1f},{y + v * h:.1f}' for p, v in pts) + '"/>')
    for pct, yy in ((17, 668), (44, 712), (86, 650)):
        s.append(warn(P(pct) + 9, yy, 4))
    for pct in (0, 25, 50, 75, 100):
        s.append(f'<text x="{P(pct)}" y="800" text-anchor="middle" class="s6">{pct}%</text>')
    s.append('<text x="38" y="810" class="s6">①~④는 외형 설계도 작동 사이클과 같음. 급탄봉은 요크와 한 몸으로 움직임.</text>')
    s.append('</g>')
    return ''.join(s)


def panel_dd():
    def Q(z, y):
        return 537 + 2 * z, 630 + 2 * y
    s = ['<g><rect class="thin" x="475" y="465" width="125" height="350"/>'
         '<text x="537" y="480" text-anchor="middle" class="s9">단면 D-D (2:1)</text>'
         '<text x="537" y="492" text-anchor="middle" class="s6">요크 위치 · 후방에서</text>'
         '<g class="ns" transform="translate(537,630) scale(2)">'
         '<path class="env" fill="url(#hatch)" fill-rule="evenodd" d="M-23,-40 L-19,-44 H19 L23,-40 V30 L17,36 H-17 L-23,30 Z M-20.5,-41.5 H20.5 V29 L16,33.5 H-16 L-20.5,29 Z"/>'
         '<rect class="env" x="-10.5" y="-52" width="21" height="8"/>'
         '<path class="ip brl" fill-rule="evenodd" d="M-10,0 a10,10 0 1,0 20,0 a10,10 0 1,0 -20,0 Z M-3.9,0 a3.9,3.9 0 1,0 7.8,0 a3.9,3.9 0 1,0 -7.8,0 Z" style="fill-opacity:.15"/>'
         '<circle class="ip gas" cx="0" cy="-26" r="2.5"/>'
         '<path class="ip feed" d="M4,-18 H-17 V15 H-1.5 V21 H1.5 V11.5 H-13 V-13 H4 Z" style="fill-opacity:.35"/>'
         '<path class="ip feed open" d="M-5,17.5 V30.5 H5 V17.5"/><circle class="ip feed" cx="0" cy="24" r="3" style="fill-opacity:.5"/>'
         '<path class="ctr" d="M-27,0 H27 M0,-56 V40"/>'
         '</g>']
    for n, (z, y), (lz, ly) in [(4, (0, -26), (12, -34)), (6, (-17, -5), (-15, -30)),
                                 (2, (6, 6), (16, 12)), (7, (2.5, 24), (14, 24))]:
        px, py = Q(z, y)
        bx, by = Q(lz, ly)
        col = GCOL[PARTS[n - 1][1]]
        s.append(f'<path class="lead" d="M{px},{py} L{bx},{by}"/><circle cx="{bx}" cy="{by}" r="6" style="fill:{BG};stroke:{col}"/>'
                 f'<text x="{bx}" y="{by + 2.5}" text-anchor="middle" class="s6" font-weight="bold">{n}</text>')
    s.append('<path class="ext" d="M491,704 V722 M583,704 V722"/>'
             '<line class="dim" x1="491" y1="718" x2="583" y2="718" marker-start="url(#da)" marker-end="url(#da)"/>'
             '<text x="537" y="715" text-anchor="middle" class="dimt">46</text>'
             '<path class="ext" d="M516,526 H480 M502,702 H480"/>'
             '<line class="dim" x1="484" y1="526" x2="484" y2="702" marker-start="url(#da)" marker-end="url(#da)"/>'
             '<text transform="translate(481,614) rotate(-90)" text-anchor="middle" class="dimt">88</text>')
    for i, t in enumerate(['요크: 상판에서 태핏 타격,', '총열 좌측 틈(3)으로 강하,', '총열 아래 선반 → 중앙 탭이',
                           '탄창 립 사이로 급탄봉에 결합', '', '가스블록과 42 떨어져 배치']):
        s.append(f'<text x="537" y="{740 + 11 * i}" text-anchor="middle" class="s6">{t}</text>')
    s.append('</g>')
    return ''.join(s)


def panel_lift():
    k = 1.7

    def T(x, y, oy):
        return 611 + (x - 140) * k, oy + y * k

    def state(oy, up, label, sub):
        s = [f'<text x="611" y="{oy - 50}" class="s8" font-weight="bold">{label}</text>'
             f'<text x="611" y="{oy - 40}" class="s6">{sub}</text>'
             f'<g class="ns" transform="translate({611 - 140 * k},{oy}) scale({k})">'
             '<line class="ctr" x1="140" y1="0" x2="262" y2="0"/>'
             '<path class="ip brl open" d="M250,-15 H262 M250,15 H262 M250,-15 V15"/>'
             '<path class="ip feed" d="M250,16 H262 V32 H250 Z" style="fill-opacity:.08"/><path class="ip feed open" d="M250,17.55 H262 M250,30.45 H262"/>'
             '<circle class="ip lift" cx="172" cy="18" r="1.5"/>']
        rnd = '<rect class="rnd" x="184" y="-4" width="60" height="12" rx="1"/>'
        if up:
            s.append(lifter('ip lift') + rnd)
            s.append('<rect class="ip bcg" x="140" y="-12.5" width="26" height="25"/><rect class="ip bcg" x="166" y="-8" width="14" height="16"/>')
            s.append(lifter_down('ph'))
        else:
            s.append(lifter_down('ip lift', rnd))
            s.append('<rect class="ph" x="140" y="-12.5" width="26" height="25"/><rect class="ph" x="166" y="-8" width="14" height="16"/>')
            s.append('<rect class="ip feed" x="250" y="18.75" width="4" height="10.5"/><rect class="ip feed" x="254" y="21" width="8" height="6"/>')
            s.append('<path class="ctr" d="M172,18 H258"/>')
        s.append('</g>')
        return ''.join(s)

    s = ['<g><rect class="thin" x="605" y="465" width="220" height="350"/>'
         '<text x="715" y="480" text-anchor="middle" class="s9">상세 E — 경사 리프트 (1.7:1)</text>'
         '<text x="715" y="492" text-anchor="middle" class="s6">M1014 캐리어식 후단 피벗 · 하강 15° · 스프링 상승</text>']
    oyA, oyB = 560, 706
    s.append(state(oyA, False, 'E1. 하강 — 수탄', '급탄봉이 밀어 넣은 탄이 경사면을 타고 볼트 면 쪽으로'))
    s.append(state(oyB, True, 'E2. 상승 — 장전 대기', '탄 중심 총강축 −2, 약실 급탄 경사로 보정'))
    fl = T(225, 24, oyA)
    s.append(f'<path class="lead" d="M{fl[0]:.1f},{fl[1]:.1f} L742,642"/><text x="700" y="650" class="s6">경사 15° — 탄 후단이 위로</text>')
    a1 = T(240, 18, oyA)
    a2 = T(237.7, 35.6, oyA)
    s.append(f'<path class="thin" d="M{a1[0]:.1f},{a1[1]:.1f} A{68 * k:.1f},{68 * k:.1f} 0 0 1 {a2[0]:.1f},{a2[1]:.1f}"/>')
    s.append(f'<text x="{a2[0] - 22:.1f}" y="{a2[1] + 8:.1f}" class="dimt">15°</text>')
    pv = T(172, 18, oyA)
    s.append(f'<path class="lead" d="M{pv[0]:.1f},{pv[1]:.1f} L{pv[0] + 6:.1f},{pv[1] + 34:.1f}"/>'
             f'<text x="{pv[0] - 30:.1f}" y="{pv[1] + 42:.1f}" class="s6">후단 피벗·토션 스프링</text>')
    s.append(f'<text x="611" y="{oyA - 27}" class="s6 yel">볼트 면 (캐치로 정지)</text>')
    tr = T(250, 30, oyA)
    s.append(f'<path class="lead" d="M{tr[0]:.1f},{tr[1]:.1f} L{tr[0] + 4:.1f},{tr[1] + 14:.1f}"/>'
             f'<text x="818" y="{tr[1] + 22:.1f}" class="s6" text-anchor="end">급탄봉 끝단 → 트립</text>')
    s.append(f'<line class="mv" x1="630" y1="{oyB + 52}" x2="690" y2="{oyB + 52}" marker-end="url(#ma)"/>'
             f'<text x="696" y="{oyB + 55}" class="s6">볼트 전진 → 약실 장전</text>')
    s.append(f'<text x="611" y="{oyB + 70}" class="s6">상승 끝 → 지연 캐치 해제, 캐리어 통과 시 눌려 하강</text>')
    s.append(warn(812, 800, 1))
    s.append('</g>')
    return ''.join(s)


INT_NOTES = [
    (0, "1. 복좌 스프링 2개를 SCAR식으로 상부 리시버 작동봉 양옆에 수납"),
    (1, "→ 후방 버퍼관 없음. 개머리 안은 캐리어 행정 70 + 완충 패드 10"),
    (0, "2. 피스톤 하부 태핏이 요크를 친다. 요크는 가스블록에서 42 뒤로 떼어"),
    (1, "총열 좌측 틈으로 내려와 총열 아래에서 급탄봉 앞끝에 결합"),
    (0, "3. 급탄봉 행정 150: 탄창 앞 대기 → 최상단 탄을 뒤로 빼내 리프트까지"),
    (1, "복귀 스프링은 총열 아래 가이드 로드에 수납"),
    (0, "4. 급탄관 L 80: 탄 1발만 통과, 약실 바로 아래(간극 1) → 승강 22"),
    (0, "5. 리프트: 하강 시 15° 경사, 급탄봉 끝단 트립으로 스프링 상승,"),
    (1, "캐리어 전진 시 눌려 하강·재걸림 (M1014 캐리어 래치 원리)"),
    (0, "6. 개머리 하부: 지연 캐치 → 격발기 → 리프트 피벗 순 밀착 배치"),
    (0, "7. 폐쇄 상태: 약실 1발, 탄창 최상단 1발, 급탄관 비어 있음"),
]


def sheet_int():
    pt, pend = parts_table()
    body = ('<text x="30" y="40" class="s13">내부 기구 배치도 — 측면 (우측) · 척도 1:1 · 단위 mm</text>'
            '<text x="30" y="55" class="s7">계통별 색 구분. 총몸은 점선 외곽(참고). 폐쇄·장전 완료 상태, 가상선은 캐리어 후퇴·요크 행정 끝·리프트 상승·이송 중 탄</text>'
            + main_view('int') + pt + legend(pend + 6, 'int')
            + panel_plan() + panel_timing() + panel_dd() + panel_lift()
            + notes(INT_NOTES, CONS)
            + title_block('과도기 불펍 전투소총 (가칭) — 내부 기구 배치도', 'CONCEPT-BR-002', '외형 설계도 BR-001과 같은 좌표'))
    return page(body)


if __name__ == '__main__':
    for name, fn in (('TransitionalBullpupBR_Blueprint.svg', sheet_ext), ('TransitionalBullpupBR_Internal.svg', sheet_int)):
        with open(os.path.join(HERE, name), 'w', encoding='utf-8') as f:
            f.write(fn())
        print('wrote', name)
