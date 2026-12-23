"""12-gauge (2-3/4" / 70mm) shotgun shell & spent-casing generator:
  - Clean solid civilian/tactical hull colors (NO bands/stripes!)
  - Uses the user's ArtSource/Ammo12ga/output/HD_Bullet_12X12.svg directly for TASER X12 XREP
  - Generates 10 shell types: 00Buck, 000Buck, No1Buck, No4Buck, Slug, APSlug, BuckAndBall, TSSBirdshot, SingleFlechette, X12
  - Generates matching spent casings (Textures/Weapons/Modular/Ammunition/Shell/HD_Shell_12ga_<type>.png)
    plus nickel-plated 9mm spent casing (HD_Shell_919_Nickel.png) for Gold Dot / HST / Critical Duty!

Usage:
    python ArtSource/Ammo12ga/make_ammo12ga.py
"""
import os
import re
import shutil
import subprocess
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "output")
MOD_AMMO_DIR = os.path.join(REPO, "Textures", "Weapons", "Modular", "Ammunition")
SHELL_DIR = os.path.join(MOD_AMMO_DIR, "Shell")
UI_ROUNDS_DIR = os.path.join(REPO, "Textures", "UI", "MixedAmmo", "Rounds")
USER_X12_SVG = os.path.join(OUT, "HD_Bullet_12X12.svg")
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.exe"

os.makedirs(OUT, exist_ok=True)
os.makedirs(SHELL_DIR, exist_ok=True)

CX = 128.0
Y_BOT = 203.0
Y_TOP = 53.0
RIM_H = 7.0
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

# Pure solid hull colors (NO bands/stripes — civilian/tactical 12ga shell style!)
SHELLS = {
    "00Buck":          dict(plain="HD_Bullet_12Buck.svg", casing=False),  # its fired case is AmmoLegacy's HD_Shell_12ga
    "000Buck":         dict(hull="7a1a22", brass="d5a515", crimp="581218", high_brass=44),
    "Slug":            dict(hull="2d6b3c", brass="d5a515", crimp="7e858f", high_brass=42, roll_slug=True),
    "BuckAndBall":     dict(hull="2a2e35", brass="d5a515", crimp="1d2025", high_brass=42),
    "TSSBirdshot":     dict(hull="34577c", brass="d5a515", crimp="26415e", high_brass=36),
    "SingleFlechette": dict(hull="5b6638", brass="d5a515", crimp="434b28", high_brass=44),
    "FlechetteLight":  dict(hull="a98c58", brass="d5a515", crimp="7e673e", high_brass=38),
    # 12-gauge shell loaded with a 12.7mm (.50 BMG) copper bullet nose barely peeking out of the mouth!
    "50BMG":           dict(hull="3e3a34", brass="d5a515", crimp="bb6b30", high_brass=46, bullet_50=True),
}

def shell_group(c, dx=0.0, spent=False):
    if c.get("plain"):
        # The smooth paper-hull shell, drawn from real dimensions; ids are made unique for the 3-shell icon.
        with open(os.path.join(OUT, c["plain"]), encoding="utf-8") as f:
            inner = re.search(r"<svg[^>]*>(.*)</svg>", f.read(), re.S).group(1)
        inner = inner.replace("12Buck_", f"buck{int(dx) + 100}_")
        return [f'<g transform="translate({dx:.2f},0)">{inner}</g>']
    lines = []
    cx = CX + dx
    bh = c["high_brass"]
    if c.get("bullet_50") and not spent:
        # 12.7mm copper nose barely peeking out (7px above mouth at y=46..56)
        hull_y = Y_TOP + 3
        hull_h = (Y_BOT - bh) - hull_y
        for k, fct in CURVED:
            r = 12.5 * k
            pts = f"{cx:.2f},{Y_TOP - 6:.2f} {cx + r * 0.65:.2f},{Y_TOP - 1:.2f} {cx + r:.2f},{hull_y + 1:.2f} {cx - r:.2f},{hull_y + 1:.2f} {cx - r * 0.65:.2f},{Y_TOP - 1:.2f}"
            lines.append(f'<polygon points="{pts}" fill="{tone(c["crimp"], fct)}"/>')
    else:
        hull_y = Y_TOP + (3 if spent else 6)
        hull_h = (Y_BOT - bh) - hull_y
        if spent:
            band_rect(cx - BODY_R - 0.5, Y_TOP, (BODY_R + 0.5) * 2, 5, c["hull"], lines)
            lines.append(f'<rect x="{cx - BODY_R + 3:.2f}" y="{Y_TOP + 1:.2f}" width="{(BODY_R - 3) * 2:.2f}" height="3.5" fill="#181a1e"/>')
        elif c.get("roll_slug"):
            band_rect(cx - BODY_R + 4, Y_TOP, (BODY_R - 4) * 2, 10, c["crimp"], lines)
            band_rect(cx - BODY_R, Y_TOP + 6, BODY_R * 2, 7, c["hull"], lines)
        else:
            band_rect(cx - BODY_R + 2.5, Y_TOP, (BODY_R - 2.5) * 2, 7, c["crimp"], lines)

    band_rect(cx - BODY_R, hull_y, BODY_R * 2, hull_h, c["hull"], lines)
    for rx in (-13, -5, 5, 13):
        lines.append(f'<rect x="{cx + rx - 0.8:.2f}" y="{hull_y + 3:.2f}" width="1.6" height="{hull_h - 6:.2f}" fill="{tone(c["hull"], 0.86)}"/>')

    brass_y = Y_BOT - bh
    band_rect(cx - BODY_R - 0.5, brass_y, (BODY_R + 0.5) * 2, bh - RIM_H, c["brass"], lines)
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
    bullet_pairs = []
    ammo_pairs = []
    shell_pairs = []

    for name, cfg in SHELLS.items():
        # Single shell (HD_Bullet_12ga*)
        bsvg = os.path.join(OUT, f"HD_Bullet_12ga{name}.svg")
        bpng = os.path.join(OUT, f"HD_Bullet_12ga{name}.png")
        write_svg(bsvg, shell_group(cfg, 0.0, spent=False))
        actions.append(f"file-open:{bsvg};export-area-page;export-width:256;export-type:png;export-filename:{bpng};export-do;file-close")
        bullet_pairs.append((f"HD_Bullet_12ga{name}.png", bpng))

        # 3-shell bundle icon (HD_Ammunition_12ga*)
        asvg = os.path.join(OUT, f"HD_Ammunition_12ga{name}.svg")
        apng = os.path.join(OUT, f"HD_Ammunition_12ga{name}.png")
        bundle = []
        for dx in (-56.0, 0.0, 56.0):
            bundle.extend(shell_group(cfg, dx, spent=False))
        write_svg(asvg, bundle)
        actions.append(f"file-open:{asvg};export-area-page;export-width:256;export-type:png;export-filename:{apng};export-do;file-close")
        ammo_pairs.append((f"HD_Ammunition_12ga{name}.png", apng))

        if not cfg.get("casing", True):
            continue
        # Matching spent casing (HD_Shell_12ga_<name>.png)
        ssvg = os.path.join(OUT, f"HD_Shell_12ga_{name}.svg")
        spng = os.path.join(OUT, f"HD_Shell_12ga_{name}.png")
        write_svg(ssvg, shell_group(cfg, 0.0, spent=True))
        actions.append(f"file-open:{ssvg};export-area-page;export-width:256;export-type:png;export-filename:{spng};export-do;file-close")
        shell_pairs.append((f"HD_Shell_12ga_{name}.png", spng))

    # X12 spent translucent/black-base hull casing
    x12_shell_cfg = dict(hull="c4c8ce", brass="24272c", crimp="9ea3aa", high_brass=26)
    xssvg = os.path.join(OUT, "HD_Shell_12ga_X12.svg")
    xspng = os.path.join(OUT, "HD_Shell_12ga_X12.png")
    write_svg(xssvg, shell_group(x12_shell_cfg, 0.0, spent=True))
    actions.append(f"file-open:{xssvg};export-area-page;export-width:256;export-type:png;export-filename:{xspng};export-do;file-close")
    shell_pairs.append(("HD_Shell_12ga_X12.png", xspng))

    # Render user's ArtSource/Ammo12ga/output/HD_Bullet_12X12.svg directly!
    x12_bpng = os.path.join(OUT, "HD_Bullet_12gaX12.png")
    actions.append(f"file-open:{USER_X12_SVG};export-area-page;export-width:256;export-type:png;export-filename:{x12_bpng};export-do;file-close")
    bullet_pairs.append(("HD_Bullet_12gaX12.png", x12_bpng))

    subprocess.run([INKSCAPE, "--actions=" + ";".join(actions)], check=True, capture_output=True)

    # Compose 3-shell bundle icon for HD_Ammunition_12gaX12.png from the rendered HD_Bullet_12gaX12.png
    x12_im = Image.open(x12_bpng).convert("RGBA")
    bb = x12_im.getbbox()
    x12_crop = x12_im.crop(bb)
    sc3 = min(56.0 / x12_crop.width, 150.0 / x12_crop.height)
    x12_s = x12_crop.resize((max(1, int(round(x12_crop.width * sc3))), max(1, int(round(x12_crop.height * sc3)))), Image.LANCZOS)
    a_x12 = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    for dx in (-58, 0, 58):
        a_x12.alpha_composite(x12_s, (128 + dx - x12_s.width // 2, 128 - x12_s.height // 2))
    a_x12_path = os.path.join(OUT, "HD_Ammunition_12gaX12.png")
    a_x12.save(a_x12_path, optimize=True)
    ammo_pairs.append(("HD_Ammunition_12gaX12.png", a_x12_path))

    # Sync all outputs
    for bn, src in bullet_pairs:
        shutil.copy2(src, os.path.join(MOD_AMMO_DIR, bn))
        sync_ui_round(src, os.path.join(UI_ROUNDS_DIR, bn))
    for bn, src in ammo_pairs:
        shutil.copy2(src, os.path.join(MOD_AMMO_DIR, bn))
    for bn, src in shell_pairs:
        shutil.copy2(src, os.path.join(SHELL_DIR, bn))

    # Also generate silver nickel-plated 9mm spent casing from existing HD_Shell_919.png (or brass casing)
    s919 = os.path.join(SHELL_DIR, "HD_Shell_919.png")
    if os.path.exists(s919):
        arr = np.array(Image.open(s919).convert("RGBA"))
        a = arr[:, :, 3] > 0
        # Desaturate brass gold -> clean nickel silver
        lum = (0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2])
        nick = np.clip(lum * 1.15, 0, 235).astype(np.uint8)
        arr[a, 0] = np.clip(nick[a].astype(int) - 4, 0, 255).astype(np.uint8)
        arr[a, 1] = nick[a]
        arr[a, 2] = np.clip(nick[a].astype(int) + 6, 0, 255).astype(np.uint8)
        Image.fromarray(arr, "RGBA").save(os.path.join(SHELL_DIR, "HD_Shell_919_Nickel.png"), optimize=True)

    # Also export in-flight X12 dart projectile from C:\Users\human\Documents\GitHub\.texture\x12.svg -> HD_Proj_12gaX12.png
    x12_flight_svg = r"C:\Users\human\Documents\GitHub\.texture\x12.svg"
    if os.path.exists(x12_flight_svg):
        raw_p = os.path.join(OUT, "_x12_flight_raw.png")
        subprocess.run([INKSCAPE, x12_flight_svg, "--export-area-drawing", "--export-type=png", "--export-width=256", f"--export-filename={raw_p}"], check=True, capture_output=True)
        fim = Image.open(raw_p).convert("RGBA").rotate(90, resample=Image.BICUBIC, expand=True)
        fim = fim.crop(fim.getbbox())
        sc = min(180.0 / fim.width, 220.0 / fim.height)
        fim = fim.resize((max(1, int(round(fim.width * sc))), max(1, int(round(fim.height * sc)))), Image.LANCZOS)
        fcan = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
        fcan.alpha_composite(fim, ((256 - fim.width) // 2, (256 - fim.height) // 2))
        fcan.save(os.path.join(MOD_AMMO_DIR, "HD_Proj_12gaX12.png"), optimize=True)
        os.remove(raw_p)

    print(f"Generated {len(bullet_pairs)} 12ga shells, {len(shell_pairs)} matching spent casings, X12 flight proj, and 9mm nickel casing!")

if __name__ == "__main__":
    main()
