"""Logos, wordmarks, hero banners, icons and nine-slice shapes for the Vesenica intranet browser
(Docs/Vesenica_Intranet.md).

python ArtSource/IntranetUI/make_intranet_art.py  ->  ArtSource/IntranetUI/output/*.svg
                                                      Textures/UI/Intranet/**/*.png
                                                      ArtSource/IntranetUI/output/HD_Intranet_LogoSheet.png (review sheet)

Every picture is an SVG with its lettering turned into outlines; Inkscape renders it. Logos are 256 px marks with a
transparent background so that the same file works as a favicon, a portal shortcut and a page logo.
"""
import math
import subprocess
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "ArtSource/IntranetUI/output"
TEX = ROOT / "Textures/UI/Intranet"
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.com"

jobs = []  # (svg name, texture path relative to TEX, width, height, kind)


def svg(name, w, h, body, defs="", tex=None, px=None, kind="art"):
    """kind: art = colour picture, mask = white shape tinted in game."""
    OUT.mkdir(parents=True, exist_ok=True)
    text = (f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" '
            f'width="{w}" height="{h}" viewBox="0 0 {w} {h}"><defs>{defs}</defs>{body}</svg>')
    (OUT / f"{name}.svg").write_text(text, encoding="utf-8")
    scale = 1 if px is None else px / w
    jobs.append((name, tex, round(w * scale), round(h * scale), kind))


def star(cx, cy, r, inner=0.40, points=5, rot=-90):
    pts = []
    for i in range(points * 2):
        a = math.radians(rot + i * 180 / points)
        rr = r if i % 2 == 0 else r * inner
        pts.append(f"{cx + rr * math.cos(a):.2f},{cy + rr * math.sin(a):.2f}")
    return " ".join(pts)


def poly(points, **kw):
    attrs = " ".join(f'{k.replace("_", "-")}="{v}"' for k, v in kw.items())
    return f'<polygon points="{points}" {attrs}/>'


def ngon(cx, cy, r, n, rot=0):
    return " ".join(f"{cx + r * math.cos(math.radians(rot + i * 360 / n)):.2f},"
                    f"{cy + r * math.sin(math.radians(rot + i * 360 / n)):.2f}" for i in range(n))


# ---- Company marks ------------------------------------------------------------------------------------------------

def mark_vanguard(ink="#171717"):
    # Redrawn from the earlier company mark (Textures/Icons/HD_VEG.png): slanted VEG run through by two arrows.
    # Coordinates are that picture enlarged to 900 px; the group fits the drawing to the 256 px canvas.
    arrow = f'''<g fill="{ink}"><path d="M611 812 L445 628 L490 604 L566 690 L545 575 L563 567 Z"/>
    <path d="M482 553 H512 L553 639 L533 650 Z"/>
    <path d="M347 291 H373 L345 236 L340 151 L316 152 L318 190 L309 172 L305 87 L281 88 L285 147 L235 111 L221 129 L294 181 L303 197
    L269 175 L256 192 L321 241 Z"/></g>'''
    letters = (f'<text transform="translate(464 543) skewX(-13)" x="0" y="0" text-anchor="middle" font-family="Britannic Bold" '
               f'font-size="368" letter-spacing="-4" fill="{ink}">VEG</text>')
    return (f'<g transform="translate(128 128) scale(.334) translate(-468 -449)">{arrow}'
            f'<g transform="translate(120.5 0)">{arrow}</g>{letters}</g>')


def mark_gridcore():
    # A power core: hexagon cell, three feeders meeting it, bolt in the middle.
    feeders = "".join(
        f'<g transform="rotate({a} 128 128)"><rect x="119" y="10" width="18" height="46" fill="#0f3d63"/>'
        f'<circle cx="128" cy="20" r="16" fill="#0f3d63"/><circle cx="128" cy="20" r="7" fill="#ffffff"/></g>'
        for a in (0, 60, 120, 180, 240, 300))
    return f'''{feeders}
    {poly(ngon(128, 128, 88, 6, 30), fill="#0f3d63", stroke="#0f3d63", stroke_width="10", stroke_linejoin="round")}
    {poly(ngon(128, 128, 74, 6, 30), fill="#ffb81c", stroke="#ffb81c", stroke_width="6", stroke_linejoin="round")}
    <path d="M142 70 L92 138 H122 L112 190 L166 116 H134 Z" fill="#0f3d63" stroke="#0f3d63" stroke-width="5" stroke-linejoin="round"/>'''


def mark_forward():
    # Forward-leaning F whose arms are two fast arrows.
    return '''
    <rect x="14" y="14" width="228" height="228" rx="46" fill="#e8501f"/>
    <path d="M14 178 L242 100 V196 A46 46 0 0 1 196 242 H60 A46 46 0 0 1 14 196 Z" fill="#d13f12"/>
    <path d="M92 56 H186 L216 82 L178 108 H116 Z" fill="#ffffff"/>
    <path d="M92 56 H128 L98 204 H58 Z" fill="#ffffff"/>
    <path d="M112 124 H158 L186 148 L150 172 H104 Z" fill="#ffd9c9"/>'''


def mark_halberd():
    # A halberd whose shaft is a climbing missile.
    return '''
    <circle cx="128" cy="128" r="116" fill="#141d2b"/>
    <circle cx="128" cy="128" r="104" fill="none" stroke="#b9c4d1" stroke-width="4"/>
    <g transform="rotate(38 128 128)">
      <path d="M140 74 C168 66 190 72 206 92 C196 104 194 122 204 138 C184 150 160 146 140 132 Z" fill="#c92a2a"/>
      <path d="M140 84 C160 78 176 82 190 94 C184 106 184 118 188 130 C172 136 156 132 140 122 Z" fill="#e8484a"/>
      <path d="M116 86 L70 98 L88 106 L70 114 L116 122 Z" fill="#b9c4d1"/>
      <path d="M128 14 C138 30 142 46 142 62 V206 H114 V62 C114 46 118 30 128 14 Z" fill="#f4f6f9"/>
      <path d="M128 14 C138 30 142 46 142 62 V206 H128 Z" fill="#cfd8e2"/>
      <path d="M114 58 H142 V68 H114 Z" fill="#141d2b"/>
      <path d="M114 172 L90 200 V218 L114 206 Z M142 172 L166 200 V218 L142 206 Z" fill="#c92a2a"/>
      <path d="M118 210 H138 L128 240 Z" fill="#ffb347"/>
    </g>'''


def mark_loomwing():
    # Wing made of three warp threads crossed by the weft, the loom of the name.
    return '''
    <path d="M12 176 C60 172 104 150 138 112 C168 78 200 58 246 50 C236 74 220 92 200 106 C160 136 110 180 12 176 Z" fill="#0b4f8a"/>
    <path d="M34 200 C92 200 138 180 172 146 C188 130 206 118 228 112 C218 134 202 152 182 166 C142 196 96 210 34 200 Z" fill="#1c86c8"/>
    <path d="M74 220 C120 222 156 208 182 188 C192 180 202 176 214 174 C204 192 190 206 172 216 C142 232 110 234 74 220 Z" fill="#5fc3ea"/>
    <path d="M118 96 L150 224 M150 72 L180 208 M88 122 L116 226" stroke="#ffffff" stroke-width="9" stroke-linecap="round"/>
    <circle cx="206" cy="74" r="8" fill="#ffffff"/>'''


def mark_harvest():
    # Market basket full of the harvest: ear of wheat between a tomato and greens.
    grains = "".join(
        f'<ellipse cx="{128 + s * 15}" cy="{y}" rx="9" ry="17" transform="rotate({s * 32} {128 + s * 15} {y})" fill="#f6b73c" stroke="#a86a12" stroke-width="4"/>'
        for y in (112, 88, 64) for s in (-1, 1))
    slats = "".join(f'<path d="M{x} 150 L{x2} 226" stroke="#1d6b33" stroke-width="9"/>' for x, x2 in ((76, 88), (111, 115), (146, 142), (181, 169)))
    return f'''
    <circle cx="74" cy="112" r="37" fill="#e23d2e"/><path d="M74 82 L62 66 M74 82 L86 68 M74 82 L74 62" stroke="#2f8f3e" stroke-width="9" stroke-linecap="round"/>
    <path d="M178 144 C140 126 154 76 206 62 C224 108 214 138 178 144 Z" fill="#7cc142"/><path d="M178 142 C182 116 192 94 204 74" stroke="#3f8f2c" stroke-width="7" fill="none" stroke-linecap="round"/>
    <path d="M128 150 V60" stroke="#a86a12" stroke-width="7"/>{grains}
    <ellipse cx="128" cy="40" rx="10" ry="19" fill="#f6b73c" stroke="#a86a12" stroke-width="4"/>
    <path d="M20 140 H236 L212 232 Q210 240 200 240 H56 Q46 240 44 232 Z" fill="#2f9e4a"/>
    {slats}<path d="M34 186 H222" stroke="#1d6b33" stroke-width="9"/>
    <rect x="10" y="130" width="236" height="28" rx="14" fill="#1d6b33"/>'''


def mark_provnet():
    # Providence State network: four linked quarters around a guiding star.
    return f'''
    <circle cx="128" cy="128" r="114" fill="#1a56c4"/>
    <path d="M128 14 A114 114 0 0 1 242 128 H128 Z" fill="#3f86f2"/><path d="M128 242 A114 114 0 0 1 14 128 H128 Z" fill="#0f3a8c"/>
    <circle cx="128" cy="128" r="80" fill="none" stroke="#ffffff" stroke-width="8"/>
    <path d="M14 128 H242 M128 14 V242" stroke="#ffffff" stroke-width="8"/>
    <circle cx="128" cy="128" r="48" fill="#ffffff"/>
    {poly(star(128, 131, 38), fill="#f0a818")}'''


def mark_mail():
    # ProvNet webmail: an envelope closed with the network's star seal.
    return f'''
    <rect x="16" y="46" width="224" height="164" rx="22" fill="#0f3a8c"/>
    <path d="M24 192 L108 124 H148 L232 192 A20 20 0 0 1 218 202 H38 A20 20 0 0 1 24 192 Z" fill="#3f86f2"/>
    <path d="M24 62 A20 20 0 0 1 40 54 H216 A20 20 0 0 1 232 62 L140 146 Q128 156 116 146 Z" fill="#8fbcff"/>
    <circle cx="128" cy="142" r="36" fill="#ffffff"/>
    {poly(star(128, 145, 27), fill="#f0a818")}'''


MARKS = {
    "Vanguard": mark_vanguard, "GridCore": mark_gridcore, "ForwardDynamics": mark_forward, "Halberd": mark_halberd,
    "Loomwing": mark_loomwing, "HarvestMart": mark_harvest, "ProvNet": mark_provnet, "Mail": mark_mail,
}


def marks():
    for name, draw in MARKS.items():
        svg(f"HD_Logo_{name}", 256, 256, draw(), tex=f"Logos/HD_Logo_{name}")
    # For the company's own dark page header and footer.
    svg("HD_Logo_VanguardLight", 256, 256, mark_vanguard("#f3ead2"), tex="Logos/HD_Logo_VanguardLight")


# ---- Wordmarks: the lettering each site carries in its page header ------------------------------------------------

def word(name, w, h, body, defs=""):
    svg(f"HD_Wordmark_{name}", w, h, body, defs, tex=f"Logos/HD_Wordmark_{name}")


def text(x, y, size, family, fill, value, weight="normal", spacing=0, anchor="start", style="normal", extra=""):
    return (f'<text x="{x}" y="{y}" font-family="{family}" font-size="{size}" font-weight="{weight}" font-style="{style}" '
            f'letter-spacing="{spacing}" text-anchor="{anchor}" fill="{fill}" {extra}>{value}</text>')


def wordmarks():
    # All 4:1-ish strips at twice their on-screen height (about 40 px).
    word("Vanguard", 440, 80,
         f'<g transform="translate(12 0) skewX(-13)">{text(0, 48, 58, "Britannic Bold", "#f3ead2", "VANGUARD", spacing=1)}</g>'
         + text(5, 72, 20, "Bahnschrift", "#d9b566", "EXPEDITIONARY GROUP", spacing=8.6))
    word("GridCore", 340, 80,
         text(2, 50, 52, "Segoe UI", "#0f3d63", 'grid<tspan fill="#e39a00">core</tspan>', weight="bold", spacing=-1.5)
         + text(5, 73, 18, "Segoe UI", "#5f7487", "ENERGY", weight="bold", spacing=9))
    word("ForwardDynamics", 400, 80,
         text(2, 40, 42, "Arial Black", "#1d1d1f", "FORWARD", style="italic", spacing=-1)
         + text(2, 73, 32, "Arial", "#e8501f", "DYNAMICS", weight="bold", style="italic", spacing=6.5))
    word("Halberd", 440, 80,
         text(2, 50, 54, "Bahnschrift", "#f4f6f9", "HALBERD", spacing=13)
         + text(4, 74, 18, "Bahnschrift", "#b9c4d1", "AEROSPACE", spacing=26))
    word("Loomwing", 340, 80, text(0, 57, 60, "Candara", "#0b4f8a", 'loom<tspan fill="#1c86c8">wing</tspan>', weight="bold", style="italic"))
    word("HarvestMart", 400, 80,
         text(2, 48, 52, "Gill Sans Ultra Bold", "#1d6b33", "Harvest", spacing=-1, extra='textLength="236" lengthAdjust="spacingAndGlyphs"')
         + text(242, 48, 52, "Gill Sans Ultra Bold", "#e8891c", "Mart", extra='textLength="142" lengthAdjust="spacingAndGlyphs"')
         + text(4, 74, 20, "Trebuchet MS", "#4c7a55", "PROVISIONS", weight="bold", spacing=11))
    word("ProvNet", 480, 150,
         text(240, 112, 116, "Trebuchet MS", "#1a56c4", 'prov<tspan fill="#0f3a8c">net</tspan>', weight="bold", anchor="middle", spacing=-3))
    word("Mail", 200, 80, text(2, 56, 50, "Trebuchet MS", "#5f6368", "Mail"))


# ---- Hero banners --------------------------------------------------------------------------------------------------

def grad(i, stops, x1=0, y1=0, x2=0, y2=1):
    s = "".join(f'<stop offset="{o}" stop-color="{c}" stop-opacity="{a}"/>' for o, c, a in stops)
    return f'<linearGradient id="{i}" x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}">{s}</linearGradient>'


def ridge(seed, y, amp, w, h, step=64):
    rng = np.random.default_rng(seed)
    pts = [f"0,{h}"]
    for x in range(0, w + step, step):
        pts.append(f"{x},{y + rng.uniform(-amp, amp):.0f}")
        pts.append(f"{x + step / 2:.0f},{y + rng.uniform(-amp * 0.4, amp * 0.8):.0f}")
    pts.append(f"{w + step},{h}")
    return " ".join(pts)


def helicopter(x, y, s, c):
    return (f'<g transform="translate({x} {y}) scale({s})" fill="{c}"><path d="M-46 0 C-46 -16 -26 -22 0 -22 H26 C40 -22 46 -14 56 -10 L120 -16 V-6 L52 8 C40 16 20 18 -10 18 C-34 18 -46 12 -46 0 Z"/>'
            f'<path d="M116 -34 H128 L126 -2 H118 Z"/><rect x="0" y="-34" width="8" height="14"/><rect x="-92" y="-37" width="196" height="4"/>'
            f'<path d="M-30 18 V28 M20 18 V28 M-42 28 H34" stroke="{c}" stroke-width="4" fill="none"/></g>')


def tent(x, y, s, c):
    return f'<path transform="translate({x} {y}) scale({s})" d="M0 0 L12 -34 H78 L92 0 Z M34 0 L45 -26 L56 0 Z" fill="{c}" fill-rule="evenodd"/>'


def hero(name, body, defs=""):
    svg(f"HD_Hero_{name}", 1040, 260, body, defs, tex=f"Heroes/HD_Hero_{name}")


def heroes():
    # Vanguard: a forward base at dusk below a mountain line, support inbound.
    wire = "".join(f'<path d="M{x} 226 q14 -16 28 0 q14 16 28 0" fill="none" stroke="#0c100a" stroke-width="2.5"/>' for x in range(0, 1040, 28))
    hero("Vanguard", f'''<rect width="1040" height="260" fill="url(#s)"/><circle cx="760" cy="120" r="46" fill="#f5d08a" opacity=".85"/>
      {poly(ridge(3, 128, 30, 1040, 260), fill="#6b6b4a")}{poly(ridge(8, 164, 20, 1040, 260, 90), fill="#434a32")}
      <rect y="212" width="1040" height="48" fill="#171c12"/>
      {tent(560, 214, 1, "#171c12")}{tent(640, 214, .8, "#171c12")}{tent(826, 214, 1.1, "#171c12")}
      <path d="M752 214 V120 H780 V214 M744 120 H788 V96 H744 Z M740 96 L766 82 L792 96 Z" fill="#171c12"/>
      <path d="M948 214 V70 M948 76 L928 214 M948 76 L968 214 M938 150 H958 M934 180 H962" stroke="#171c12" stroke-width="4" fill="none"/>
      {helicopter(610, 62, .62, "#171c12")}{helicopter(884, 44, .42, "#2c3122")}{wire}
      <rect width="1040" height="260" fill="url(#f)"/>''',
         grad("s", [(0, "#3b4a55", 1), (.55, "#b98c58", 1), (1, "#e3b673", 1)])
         + grad("f", [(0, "#12160f", .94), (.45, "#12160f", .55), (.8, "#12160f", 0)], x2=1, y2=0))

    # GridCore: transmission line over a lit town in the morning.
    def pylon(x, y, s):
        return (f'<path transform="translate({x} {y}) scale({s})" d="M-22 0 L-7 -120 V-176 L0 -192 L7 -176 V-120 L22 0 M-44 -150 L0 -166 L44 -150 Z M-36 -118 L0 -132 L36 -118 Z M-18 -30 L14 -64 M18 -30 L-14 -64 M-13 -72 L9 -104 M13 -72 L-9 -104" '
                f'fill="none" stroke="#0f3d63" stroke-width="{4 / s ** .5:.2f}" stroke-linejoin="round"/>')
    spans = []
    ps = [(470, 236, .82), (680, 230, 1.0), (930, 238, 1.2)]
    for (x1, y1, s1), (x2, y2, s2) in zip([(200, 230, .6)] + ps, ps + [(1240, 236, 1.4)]):
        for dx, dy in ((-44, -150), (44, -150), (-36, -118), (36, -118)):
            ax, ay, bx, by = x1 + dx * s1, y1 + dy * s1, x2 + dx * s2, y2 + dy * s2
            spans.append(f'<path d="M{ax:.0f} {ay:.0f} Q{(ax + bx) / 2:.0f} {(ay + by) / 2 + 34:.0f} {bx:.0f} {by:.0f}" fill="none" stroke="#0f3d63" stroke-width="1.6" opacity=".7"/>')
    rng = np.random.default_rng(5)
    town = "".join(f'<path d="M{x} 260 V{y:.0f} L{x + 14} {y - 10:.0f} L{x + 28} {y:.0f} V260 Z" fill="#2b6f9e"/><rect x="{x + 9}" y="{y + 8:.0f}" width="8" height="8" fill="#ffd66b"/>'
                   for x, y in ((x, rng.uniform(214, 232)) for x in range(420, 1040, 31)))
    hero("GridCore", f'''<rect width="1040" height="260" fill="url(#s)"/><circle cx="820" cy="150" r="72" fill="#ffd66b" opacity=".9"/>
      {poly(ridge(12, 196, 10, 1040, 260, 120), fill="#8fc0d8")}{"".join(spans)}{"".join(pylon(*p) for p in ps)}{town}
      <rect width="1040" height="260" fill="url(#f)"/>''',
         grad("s", [(0, "#9bd0ee", 1), (.7, "#e9f3f3", 1), (1, "#fbe9bf", 1)])
         + grad("f", [(0, "#ffffff", .96), (.4, "#ffffff", .75), (.7, "#ffffff", 0)], x2=1, y2=0))

    # HarvestMart: produce crates under a striped awning.
    awning = "".join(f'<path d="M{x} 0 H{x + 52} V44 A26 22 0 0 1 {x} 44 Z" fill="{"#2f9e4a" if i % 2 else "#ffffff"}"/>' for i, x in enumerate(range(0, 1040, 52)))
    def crate(x, items, label):
        return (f'<g transform="translate({x} 0)">{items}<path d="M0 178 H176 L166 260 H10 Z" fill="#c98f4e"/><path d="M0 178 H176 M5 206 H171 M9 234 H167" stroke="#94612c" stroke-width="7"/>'
                f'<rect x="58" y="194" width="60" height="32" rx="4" fill="#fffdf3"/><circle cx="88" cy="210" r="9" fill="{label}"/></g>')
    def balls(c, hi, r, n, rows=2):
        out = ""
        for row in range(rows):
            m = n - row
            for i in range(m):
                cx = 88 + (i - (m - 1) / 2) * r * 1.75
                cy = 172 - row * r * 1.35
                out += f'<circle cx="{cx:.0f}" cy="{cy:.0f}" r="{r}" fill="{c}"/><circle cx="{cx - r * .3:.0f}" cy="{cy - r * .35:.0f}" r="{r * .28:.1f}" fill="{hi}"/>'
        return out
    corn = "".join(f'<g transform="translate({x} 182) rotate({a})"><ellipse cx="0" cy="-44" rx="17" ry="46" fill="#f8c630"/><path d="M-9 -80 V-10 M0 -86 V-10 M9 -80 V-10" stroke="#dc9e12" stroke-width="3"/><path d="M-20 -46 C-26 -14 -12 2 0 4 C12 2 26 -14 20 -46 C12 -26 6 -18 0 -16 C-6 -18 -12 -26 -20 -46 Z" fill="#6cb33f"/></g>'
                   for x, a in ((30, -16), (66, -5), (106, 6), (146, 16)))
    greens = "".join(f'<path d="M{x} 182 C{x - 30} 150 {x - 22} 116 {x} 100 C{x + 22} 116 {x + 30} 150 {x} 182 Z" fill="{c}"/><path d="M{x} 180 V116" stroke="#e6f5cf" stroke-width="4"/>'
                     for x, c in ((26, "#4fa63d"), (68, "#6cbf49"), (110, "#4fa63d"), (150, "#6cbf49")))
    hero("HarvestMart", f'''<rect width="1040" height="260" fill="url(#s)"/>
      {crate(462, balls("#c39a5c", "#e2c48e", 23, 4), "#c39a5c")}{crate(652, corn, "#f8c630")}{crate(842, balls("#e23d2e", "#ff9a8a", 23, 4), "#e23d2e")}
      <g transform="translate(272 0)">{greens}<path d="M0 178 H176 L166 260 H10 Z" fill="#c98f4e"/><path d="M0 178 H176 M5 206 H171 M9 234 H167" stroke="#94612c" stroke-width="7"/></g>
      <rect width="1040" height="260" fill="url(#f)"/>{awning}<rect y="0" width="1040" height="6" fill="#1d6b33"/>''',
         grad("s", [(0, "#fff7dd", 1), (1, "#ffe7a8", 1)])
         + grad("f", [(0, "#fff7dd", 1), (.3, "#fff4d0", .95), (.5, "#fff4d0", 0)], x2=1, y2=0))

    # Forward Dynamics: stacked transit cases on a warehouse floor.
    def case(x, y, w, h, c, d):
        return (f'<g transform="translate({x} {y})"><rect width="{w}" height="{h}" rx="7" fill="{c}"/><rect y="{h * .36:.0f}" width="{w}" height="6" fill="{d}"/>'
                f'<rect x="{w * .16:.0f}" y="{h * .28:.0f}" width="16" height="{h * .24:.0f}" rx="3" fill="{d}"/><rect x="{w * .84 - 16:.0f}" y="{h * .28:.0f}" width="16" height="{h * .24:.0f}" rx="3" fill="{d}"/>'
                f'<path d="M{w * .36:.0f} {h * .72:.0f} H{w * .64:.0f}" stroke="{d}" stroke-width="7" stroke-linecap="round"/></g>')
    stripes = "".join(f'<path d="M{x} 260 l28 -16 h28 l-28 16 Z" fill="#1d1d1f"/>' for x in range(420, 1060, 56))
    racks = "".join(f'<path d="M{x} 0 V260" stroke="#b9bec5" stroke-width="7"/>' for x in range(480, 1060, 142)) + '<path d="M440 74 H1040 M440 150 H1040" stroke="#b9bec5" stroke-width="6"/>'
    hero("ForwardDynamics", f'''<rect width="1040" height="260" fill="#e9ebee"/>{racks}
      {case(500, 28, 96, 43, "#c8ccd2", "#a5abb3")}{case(646, 18, 104, 53, "#c8ccd2", "#a5abb3")}{case(930, 24, 90, 47, "#c8ccd2", "#a5abb3")}{case(790, 98, 100, 49, "#c8ccd2", "#a5abb3")}
      <rect x="0" y="236" width="1040" height="24" fill="#f3b62b"/>{stripes}
      {case(560, 140, 170, 100, "#4d5a45", "#2f3a2b")}{case(746, 160, 150, 80, "#e8501f", "#a9360f")}{case(908, 126, 118, 114, "#3a4048", "#1f2328")}{case(590, 72, 128, 68, "#8a7a58", "#5d5138")}
      <path d="M770 160 V146 H872 V160" fill="none" stroke="#1d1d1f" stroke-width="6"/>
      <rect width="1040" height="260" fill="url(#f)"/><path d="M0 0 H360 L300 260 H0 Z" fill="#ffffff" opacity=".9"/><path d="M372 0 H392 L332 260 H312 Z" fill="#e8501f"/>''',
         grad("f", [(0, "#ffffff", 1), (.38, "#ffffff", .85), (.56, "#ffffff", 0)], x2=1, y2=0))

    # Halberd: a missile crossing a radar plot.
    rings = "".join(f'<circle cx="800" cy="150" r="{r}" fill="none" stroke="#3c5876" stroke-width="1.5" opacity=".8"/>' for r in (50, 100, 150, 200, 250))
    grid = "".join(f'<path d="M{x} 0 V260" stroke="#22344a" stroke-width="1"/>' for x in range(0, 1040, 40)) + "".join(f'<path d="M0 {y} H1040" stroke="#22344a" stroke-width="1"/>' for y in range(20, 260, 40))
    hero("Halberd", f'''<rect width="1040" height="260" fill="url(#s)"/>{grid}{rings}
      <path d="M800 150 L1010 40 A238 238 0 0 1 1038 150 Z" fill="#c92a2a" opacity=".22"/><path d="M800 150 H1040 M800 150 V-90 M800 150 H540 M800 150 V260" stroke="#3c5876" stroke-width="1.5"/>
      <path d="M430 262 C560 230 640 196 700 166" stroke="url(#t)" stroke-width="16" fill="none" stroke-linecap="round"/>
      <g transform="translate(806 118) rotate(-25)">
        <path d="M-118 -11 H62 C92 -11 112 -5 124 0 C112 5 92 11 62 11 H-118 Z" fill="#e8edf3"/><path d="M-118 0 H124 C112 5 92 11 62 11 H-118 Z" fill="#aab6c4"/>
        <path d="M76 -10 C96 -9 114 -4 124 0 C114 4 96 9 76 10 Z" fill="#2b3a4d"/><rect x="34" y="-11" width="7" height="22" fill="#c92a2a"/><rect x="-60" y="-11" width="7" height="22" fill="#e0b23a"/>
        <path d="M-108 -11 L-124 -36 H-100 L-78 -11 Z M-108 11 L-124 36 H-100 L-78 11 Z M0 -11 L-14 -28 H4 L22 -11 Z M0 11 L-14 28 H4 L22 11 Z" fill="#c92a2a"/>
        <path d="M-118 -8 L-168 0 L-118 8 Z" fill="#ffb347"/><path d="M-118 -4 L-144 0 L-118 4 Z" fill="#fff2cf"/></g>
      <g fill="none" stroke="#ff5a55" stroke-width="3"><path d="M944 30 h-14 v14 M976 30 h14 v14 M944 76 h-14 v-14 M976 76 h14 v-14"/><circle cx="960" cy="53" r="3"/></g>
      <rect width="1040" height="260" fill="url(#f)"/>''',
         grad("s", [(0, "#0c131d", 1), (1, "#17273a", 1)])
         + grad("t", [(0, "#8fa3b8", 0), (1, "#dfe7ef", .8)], x2=1, y2=0)
         + grad("f", [(0, "#0c131d", 1), (.4, "#0c131d", .6), (.6, "#0c131d", 0)], x2=1, y2=0))

    # Loomwing: a long-winged aircraft above a sea of cloud.
    def cloud(x, y, s, a):
        return f'<path transform="translate({x} {y}) scale({s})" d="M0 0 C-30 0 -34 -34 -4 -38 C2 -70 56 -78 70 -46 C96 -62 132 -42 124 -14 C150 -12 148 0 130 0 Z" fill="#ffffff" opacity="{a}"/>'
    hero("Loomwing", f'''<rect width="1040" height="260" fill="url(#s)"/><circle cx="560" cy="60" r="110" fill="#ffffff" opacity=".35"/>
      {cloud(420, 226, 1.2, .55)}{cloud(860, 206, 1.5, .5)}{cloud(640, 236, 1.6, .6)}
      <g transform="translate(742 116) rotate(-8)">
        <path d="M-30 6 L-250 -34 L-252 -42 L6 -14 Z" fill="#b9cbd9"/>
        <path d="M-120 8 L-162 -40 H-146 L-96 4 Z" fill="#8ea6b9"/>
        <path d="M-150 10 C-90 -2 20 -10 74 -26 C106 -36 146 -28 158 -6 C160 6 142 16 104 18 C20 22 -80 20 -150 10 Z" fill="#f7fafc"/>
        <path d="M-150 10 C-80 14 60 8 158 -4 C158 8 142 16 104 18 C20 22 -80 20 -150 10 Z" fill="#c4d3df"/>
        <path d="M20 8 L250 66 L236 72 L-34 18 Z" fill="#e4edf4"/><path d="M236 72 L250 66 L262 52 L258 50 L240 62 Z" fill="#1c86c8"/>
        <path d="M-126 14 L-176 42 H-160 L-98 16 Z" fill="#a9bdcd"/><circle cx="122" cy="26" r="11" fill="#27445c"/><circle cx="125" cy="28" r="4" fill="#5fc3ea"/>
        <path d="M-154 -22 V42" stroke="#5d7488" stroke-width="4"/><rect x="60" y="0" width="70" height="4" fill="#1c86c8"/></g>
      {cloud(500, 268, 1.7, .95)}{cloud(760, 276, 2.0, .95)}{cloud(980, 262, 1.6, .9)}{cloud(330, 280, 1.8, .9)}
      <rect width="1040" height="260" fill="url(#f)"/>''',
         grad("s", [(0, "#4aa3dc", 1), (.75, "#c4e6f7", 1), (1, "#eaf6fc", 1)])
         + grad("f", [(0, "#ffffff", .95), (.32, "#ffffff", .7), (.52, "#ffffff", 0)], x2=1, y2=0))


# ---- White shapes, tinted in game ----------------------------------------------------------------------------------

def shapes():
    # Widgets.DrawAtlas uses a corner of a quarter of the texture width, so a 4r x 4r texture has corners of radius r.
    for r in (4, 8, 12, 16):
        s = r * 4
        svg(f"HD_Round{r}", s, s, f'<rect width="{s}" height="{s}" rx="{r}" fill="#fff"/>', tex=f"Shapes/HD_Round{r}", kind="mask")
        svg(f"HD_RoundTop{r}", s, s, f'<path d="M0 {s} V{r} A{r} {r} 0 0 1 {r} 0 H{s - r} A{r} {r} 0 0 1 {s} {r} V{s} Z" fill="#fff"/>', tex=f"Shapes/HD_RoundTop{r}", kind="mask")
    svg("HD_Circle", 128, 128, '<circle cx="64" cy="64" r="63" fill="#fff"/>', tex="Shapes/HD_Circle", kind="mask")
    svg("HD_FlareLeft", 32, 32, '<path d="M32 0 V32 H0 A32 32 0 0 0 32 0 Z" fill="#fff"/>', tex="Shapes/HD_FlareLeft", kind="mask")
    svg("HD_FlareRight", 32, 32, '<path d="M0 0 V32 H32 A32 32 0 0 1 0 0 Z" fill="#fff"/>', tex="Shapes/HD_FlareRight", kind="mask")
    blur = '<filter id="b" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="5"/></filter>'
    svg("HD_Shadow", 64, 64, '<rect x="13" y="13" width="38" height="38" rx="8" fill="#fff" filter="url(#b)"/>', blur, tex="Shapes/HD_Shadow", kind="mask")


ICONS = {  # 24-unit grid, stroke icons
    "Back": '<path d="M20 12 H5 M11 5.5 L4.5 12 L11 18.5"/>',
    "Forward": '<path d="M4 12 H19 M13 5.5 L19.5 12 L13 18.5"/>',
    "Reload": '<path d="M19.2 9 A8 8 0 1 0 20 13"/><path d="M20 4 V9.6 H14.4"/>',
    "Home": '<path d="M4 11 L12 4 L20 11 M6 9.5 V20 H10 V14 H14 V20 H18 V9.5"/>',
    "Close": '<path d="M6 6 L18 18 M18 6 L6 18"/>',
    "Plus": '<path d="M12 5 V19 M5 12 H19"/>',
    "Minus": '<path d="M5 12 H19"/>',
    "Lock": '<rect x="5.5" y="10.5" width="13" height="9.5" rx="1.6" fill="#fff"/><path d="M8.5 10 V7.5 A3.5 3.5 0 0 1 15.5 7.5 V10"/>',
    "Search": '<circle cx="10.5" cy="10.5" r="6"/><path d="M15 15 L20 20"/>',
    "Star": f'<polygon points="{star(12, 12.6, 9, .45)}"/>',
    "Cart": '<path d="M2.5 4.5 H5.5 L8 15.5 H18 L20.5 7.5 H6.3"/><circle cx="9.3" cy="19.3" r="1.2" fill="#fff"/><circle cx="16.8" cy="19.3" r="1.2" fill="#fff"/>',
    "Trash": '<path d="M4.5 7 H19.5 M9 7 V4.5 H15 V7 M6.5 7 L7.5 20 H16.5 L17.5 7 M10 10.5 V16.5 M14 10.5 V16.5"/>',
    "Inbox": '<path d="M4 13 L6.5 5 H17.5 L20 13 V19 H4 Z M4 13 H9 A3 3 0 0 0 15 13 H20"/>',
    "Unread": '<rect x="3.5" y="6" width="17" height="12.5" rx="1.6"/><path d="M4 7.5 L12 13.5 L20 7.5"/>',
    "Quest": '<path d="M7 3.8 H17 V20.2 L12 16.4 L7 20.2 Z"/>',
    "Check": '<path d="M3 12.5 L7.5 17 L16 7.5 M11.5 16 L12.5 17 L21 7.5"/>',
    "Person": '<circle cx="12" cy="8.5" r="4"/><path d="M4.5 20 C5 15.5 8.5 14 12 14 C15.5 14 19 15.5 19.5 20"/>',
    "Pin": '<path d="M12 21 C7 15 5.5 12.5 5.5 9.5 A6.5 6.5 0 0 1 18.5 9.5 C18.5 12.5 17 15 12 21 Z"/><circle cx="12" cy="9.5" r="2.2"/>',
    "Truck": '<path d="M2.5 6 H14 V16.5 H2.5 Z M14 9.5 H18.5 L21.5 13 V16.5 H14"/><circle cx="7" cy="18" r="1.9" fill="#fff"/><circle cx="17.5" cy="18" r="1.9" fill="#fff"/>',
    "Chevron": '<path d="M6 9 L12 15 L18 9"/>',
    "Bolt": '<path d="M13.5 3 L5 13.5 H11 L10 21 L19 10 H12.6 Z" fill="#fff"/>',
    "Offline": '<path d="M7 18 A4.5 4.5 0 0 1 7 9 A6 6 0 0 1 18.4 10.4 A3.9 3.9 0 0 1 18 18 Z M9.5 11 L14.5 16 M14.5 11 L9.5 16"/>',
}


def icons():
    for name, body in ICONS.items():
        svg(f"HD_Icon_{name}", 24, 24, f'<g fill="none" stroke="#fff" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">{body}</g>',
            tex=f"Icons/HD_Icon_{name}", px=64, kind="mask")


# ---- Rendering -----------------------------------------------------------------------------------------------------

def render():
    tmp = OUT / "_render"
    tmp.mkdir(exist_ok=True)
    lines = []
    for name, tex, w, h, kind in jobs:
        src = (OUT / f"{name}.svg").as_posix()
        lines += [f"file-open:{src}"]
        if "<text" in (OUT / f"{name}.svg").read_text(encoding="utf-8"):
            lines += ["select-all:all", "object-to-path", f"export-filename:{src}", "export-plain-svg", "export-overwrite", "export-type:svg", "export-do"]
        lines += [f"export-filename:{(tmp / (name + '.png')).as_posix()}", "export-type:png", "export-area-page",
                  f"export-width:{w}", f"export-height:{h}", "export-do", "file-close"]
    script = "\n".join(lines) + "\nquit\n"
    run = subprocess.run([INKSCAPE, "--shell"], input=script, text=True, capture_output=True, encoding="utf-8", errors="replace")
    for name, tex, w, h, kind in jobs:
        png = tmp / f"{name}.png"
        if not png.exists():
            raise SystemExit(f"not rendered: {name}\n{run.stderr[-2000:]}")
        im = np.array(Image.open(png).convert("RGBA"))
        if kind == "mask":
            im[..., :3] = 255
        else:
            bleed(im)
        dst = TEX / f"{tex}.png"
        dst.parent.mkdir(parents=True, exist_ok=True)
        Image.fromarray(im).save(dst)
        png.unlink()
    tmp.rmdir()


def bleed(im, steps=6):
    """Spread edge colours into transparent pixels so that minified logos get no dark fringe."""
    known = im[..., 3] > 0
    rgb = im[..., :3].astype(float)
    for _ in range(steps):
        total, count = np.zeros_like(rgb), np.zeros(known.shape)
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            k = np.roll(known, (dy, dx), (0, 1))
            total += np.roll(rgb, (dy, dx), (0, 1)) * k[..., None]
            count += k
        fill = ~known & (count > 0)
        rgb[fill] = total[fill] / count[fill][:, None]
        known = known | fill
    im[..., :3] = rgb.round().astype(np.uint8)


def sheet():
    font = ImageFont.truetype("malgun.ttf", 20)
    small = ImageFont.truetype("malgun.ttf", 15)
    names = [("Vanguard", "뱅가드 원정 그룹", "#1b2116"), ("GridCore", "그리드코어 에너지", "#ffffff"), ("ForwardDynamics", "포워드 다이나믹스", "#ffffff"),
             ("Halberd", "핼버드 항공우주", "#141d2b"), ("Loomwing", "룸윙", "#ffffff"), ("HarvestMart", "하베스트마트 식료품", "#ffffff"),
             ("ProvNet", "프로브넷 포털", "#ffffff"), ("Mail", "메일", "#ffffff")]
    cw, ch = 460, 330
    im = Image.new("RGB", (cw * 4, ch * 2), "#eef1f5")
    d = ImageDraw.Draw(im)
    for i, (key, label, bg) in enumerate(names):
        x, y = i % 4 * cw, i // 4 * ch
        d.rounded_rectangle((x + 10, y + 10, x + cw - 10, y + ch - 10), 14, fill="white")
        d.text((x + 28, y + 20), label, font=font, fill="#202124")
        logo = Image.open(TEX / f"Logos/HD_Logo_{key}.png")
        im.paste(logo.resize((150, 150), Image.LANCZOS), (x + 28, y + 56), logo.resize((150, 150), Image.LANCZOS))
        d.ellipse((x + 210, y + 70, x + 282, y + 142), fill="#f1f3f4")
        for size, px, py in ((40, 226, 86), (32, 308, 90), (16, 360, 98)):
            s = logo.resize((size, size), Image.LANCZOS)
            im.paste(s, (x + px, y + py), s)
        d.text((x + 210, y + 154), "즐겨찾기 · 32px · 탭 16px", font=small, fill="#70757a")
        d.rounded_rectangle((x + 28, y + 224, x + cw - 28, y + ch - 26), 8, fill=bg, outline="#dadce0")
        wm = Image.open(TEX / f"Logos/HD_Wordmark_{key}.png")
        k = min(56 / wm.height, 380 / wm.width)
        wm = wm.resize((round(wm.width * k), round(wm.height * k)), Image.LANCZOS)
        im.paste(wm, (x + 44, y + 236), wm)
    im.save(OUT / "HD_Intranet_LogoSheet.png")


if __name__ == "__main__":
    marks(); wordmarks(); heroes(); shapes(); icons()
    render()
    sheet()
    print(len(jobs), "textures")
