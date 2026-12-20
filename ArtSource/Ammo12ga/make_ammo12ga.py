"""12-gauge (2-3/4" / 70mm) shotgun shell texture generator (00Buck, 000Buck, Slug, BuckAndBall, TSSBirdshot)
plus conversion of the user's custom TASER X12 XREP vector (C:/Users/human/Documents/GitHub/.texture/x12.svg).

Canvas: 256x256, shell centered at (128, 128), size ~48x150 px (matching M1014 loadRounds sourceRect 104,53,48,150).
Flat 3-step curved cel shading (no outlines, no gradients, no blur) matching Ammo919 / Ammo556 style.

Usage:
    python ArtSource/Ammo12ga/make_ammo12ga.py
"""
import os
import shutil
import subprocess
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "output")
MOD_AMMO_DIR = os.path.join(REPO, "Textures", "Weapons", "Modular", "Ammunition")
UI_ROUNDS_DIR = os.path.join(REPO, "Textures", "UI", "MixedAmmo", "Rounds")
X12_SVG = r"C:\Users\human\Documents\GitHub\.texture\x12.svg"
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.exe"

os.makedirs(OUT, exist_ok=True)

# 12ga shell dimensions on 256x256 canvas (centered at x=128, y=53..203 -> h=150, body w=44, rim w=48)
CX = 128.0
Y_BOT = 203.0
Y_TOP = 53.0
RIM_H = 7.0
BRASS_H = 38.0    # high-brass head height
RIM_R = 24.0
BODY_R = 21.5

def hex2rgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))

def tone(h, fct):
    c = hex2rgb(h)
    if fct <= 1.0:
        v = [x * fct for x in c]
    else:
        v = [x + (255 - x) * (fct - 1.0) * 0.9 for x in c]
    return "#%02x%02x%02x" % tuple(max(0, min(255, round(x))) for x in v)

CURVED = [(1.00, 0.80), (0.78, 1.00), (0.38, 1.12)]

def band_rect(x0, y0, w, h, base_hex, out_lines):
    cx = x0 + w * 0.5
    for k, fct in CURVED:
        bw = w * k
        out_lines.append(f'<rect x="{cx - bw * 0.5:.2f}" y="{y0:.2f}" width="{bw:.2f}" height="{h:.2f}" fill="{tone(base_hex, fct)}"/>')

# Distinct real-world 12-gauge shell hull colors & bands:
SHELLS = {
    # Classic red tactical 00 Buckshot hull with brass head
    "00Buck":      dict(hull="b82522", brass="d5a515", band=None, crimp="8d1c19", high_brass=38),
    # Dark crimson / black-band heavy 000 Buckshot magnum hull
    "000Buck":     dict(hull="7c1d22", brass="d5a515", band=("1e2024", 18), crimp="5a1418", high_brass=44),
    # Forest green / dark green rifled Foster/Brenneke Slug hull with silver-gray slug roll-crimp top
    "Slug":        dict(hull="2d6b3c", brass="d5a515", band=("d4d8de", 14), crimp="7e858f", high_brass=42, roll_slug=True),
    # Matte black tactical Buck & Ball hull with amber/gold identification band
    "BuckAndBall": dict(hull="2b2f36", brass="d5a515", band=("d69224", 16), crimp="1e2126", high_brass=42),
    # Tungsten Super Shot (TSS) Birdshot: steel-blue / tungsten-gray hull with gold TSS band
    "TSSBirdshot": dict(hull="3a5270", brass="c8ccd2", band=("c99a2e", 14), crimp="2a3c52", high_brass=36),
}

def shell_group(c, dx=0.0):
    lines = []
    cx = CX + dx
    bh = c["high_brass"]
    hull_y = Y_TOP + 6
    hull_h = (Y_BOT - bh) - hull_y
    # 1. Crimp top (slightly tapered star crimp or recessed lead slug roll crimp)
    if c.get("roll_slug"):
        # Exposed lead slug nose peeking slightly inside roll-crimped mouth
        band_rect(cx - BODY_R + 4, Y_TOP, (BODY_R - 4) * 2, 10, c["crimp"], lines)
        band_rect(cx - BODY_R, Y_TOP + 6, BODY_R * 2, 7, c["hull"], lines)
    else:
        band_rect(cx - BODY_R + 2.5, Y_TOP, (BODY_R - 2.5) * 2, 7, c["crimp"], lines)
    # 2. Ribbed plastic hull body
    band_rect(cx - BODY_R, hull_y, BODY_R * 2, hull_h, c["hull"], lines)
    # Subtle vertical hull rib lines
    for rx in (-13, -5, 5, 13):
        lines.append(f'<rect x="{cx + rx - 0.8:.2f}" y="{hull_y + 3:.2f}" width="1.6" height="{hull_h - 6:.2f}" fill="{tone(c["hull"], 0.86)}"/>')
    # Optional identification color band
    if c["band"]:
        bcol, bheight = c["band"]
        band_rect(cx - BODY_R, hull_y + 22, BODY_R * 2, bheight, bcol, lines)
    # 3. High-brass head
    brass_y = Y_BOT - bh
    band_rect(cx - BODY_R - 0.5, brass_y, (BODY_R + 0.5) * 2, bh - RIM_H, c["brass"], lines)
    # 4. Rim flange at bottom
    band_rect(cx - RIM_R, Y_BOT - RIM_H, RIM_R * 2, RIM_H, c["brass"], lines)
    return lines

def write_svg(path, inner_lines):
    svg = (
        '<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">\n'
        + "\n".join(inner_lines)
        + "\n</svg>\n"
    )
    with open(path, "w", encoding="utf-8") as f:
        f.write(svg)

def sync_ui_round(src_png, ui_dst_png):
    im = Image.open(src_png).convert("RGBA")
    bb = im.getbbox()
    if not bb:
        return
    crop = im.crop(bb)
    scale = min(240.0 / crop.width, 240.0 / crop.height)
    nw = max(1, int(round(crop.width * scale)))
    nh = max(1, int(round(crop.height * scale)))
    resized = crop.resize((nw, nh), Image.LANCZOS)
    canvas = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    canvas.alpha_composite(resized, ((256 - nw) // 2, (256 - nh) // 2))
    canvas.save(ui_dst_png, optimize=True)

def main():
    actions = []
    pairs = []
    for name, cfg in SHELLS.items():
        # Single shell (HD_Bullet_12ga*)
        bsvg = os.path.join(OUT, f"HD_Bullet_12ga{name}.svg")
        bpng = os.path.join(OUT, f"HD_Bullet_12ga{name}.png")
        write_svg(bsvg, shell_group(cfg, 0.0))
        actions.append(f"file-open:{bsvg};export-area-page;export-width:256;export-type:png;export-filename:{bpng};export-do;file-close")
        pairs.append((f"HD_Bullet_12ga{name}.png", bpng, True))

        # 3-shell bundle icon (HD_Ammunition_12ga*)
        asvg = os.path.join(OUT, f"HD_Ammunition_12ga{name}.svg")
        apng = os.path.join(OUT, f"HD_Ammunition_12ga{name}.png")
        bundle = []
        for dx in (-56.0, 0.0, 56.0):
            bundle.extend(shell_group(cfg, dx))
        write_svg(asvg, bundle)
        actions.append(f"file-open:{asvg};export-area-page;export-width:256;export-type:png;export-filename:{apng};export-do;file-close")
        pairs.append((f"HD_Ammunition_12ga{name}.png", apng, False))

    subprocess.run([INKSCAPE, "--actions=" + ";".join(actions)], check=True, capture_output=True)

    # Convert user's x12.svg (TASER XREP X12) -> vertical tip-up 256x256 HD_Bullet_12gaX12.png + 3-shell HD_Ammunition_12gaX12.png
    x12_raw = os.path.join(OUT, "_x12_raw.png")
    subprocess.run([INKSCAPE, X12_SVG, "--export-area-drawing", "--export-type=png", "--export-width=360", f"--export-filename={x12_raw}"], check=True, capture_output=True)
    raw = Image.open(x12_raw).convert("RGBA")
    # x12.svg points RIGHT (electrodes on right, fins on left) -> rotate +90 deg CCW so electrodes point UP (tip-up!)
    vert = raw.rotate(90, resample=Image.BICUBIC, expand=True)
    bb = vert.getbbox()
    vert = vert.crop(bb)
    # Fit into 150px height centered at (128, 128) to match the other 12ga shells!
    sc = min(72.0 / vert.width, 150.0 / vert.height)
    vw = max(1, int(round(vert.width * sc)))
    vh = max(1, int(round(vert.height * sc)))
    v_res = vert.resize((vw, vh), Image.LANCZOS)
    b_x12 = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    b_x12.alpha_composite(v_res, ((256 - vw) // 2, (256 - vh) // 2))
    b_x12_path = os.path.join(OUT, "HD_Bullet_12gaX12.png")
    b_x12.save(b_x12_path, optimize=True)
    pairs.append(("HD_Bullet_12gaX12.png", b_x12_path, True))

    # 3-shell bundle for HD_Ammunition_12gaX12.png
    a_x12 = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    sc3 = min(64.0 / vert.width, 146.0 / vert.height)
    v3 = vert.resize((max(1, int(round(vert.width * sc3))), max(1, int(round(vert.height * sc3)))), Image.LANCZOS)
    for dx in (-68, 0, 68):
        a_x12.alpha_composite(v3, (128 + dx - v3.width // 2, 128 - v3.height // 2))
    a_x12_path = os.path.join(OUT, "HD_Ammunition_12gaX12.png")
    a_x12.save(a_x12_path, optimize=True)
    pairs.append(("HD_Ammunition_12gaX12.png", a_x12_path, False))
    os.remove(x12_raw)

    # Copy all outputs to Textures/Weapons/Modular/Ammunition/ and sync UI/MixedAmmo/Rounds/
    for bn, src, is_bullet in pairs:
        shutil.copy2(src, os.path.join(MOD_AMMO_DIR, bn))
        if is_bullet:
            sync_ui_round(src, os.path.join(UI_ROUNDS_DIR, bn))
    print(f"Generated and synced {len(pairs)} 12ga shell textures (including custom X12)!")

if __name__ == "__main__":
    main()
