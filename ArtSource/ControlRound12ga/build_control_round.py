"""ACM control round art: the 12-gauge X12 XREP drawings painted lime, with radio antennas.

Reads the X12 vectors and never writes to them:
  - ArtSource/Ammo12ga/output/HD_Bullet_12X12.svg (loaded shell) and HD_Shell_12ga_X12.svg (fired hull)
  - ArtSource/ControlRound12ga/x12_dart.svg (the dart HD_Proj_12gaX12 was exported from)
Writes vectors to output/ and the game textures of the control round.

Usage:
    python ArtSource/ControlRound12ga/build_control_round.py
"""
import os
import re
import subprocess
from concurrent.futures import ThreadPoolExecutor
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "output")
X12 = os.path.join(REPO, "ArtSource", "Ammo12ga", "output")
AMMO = os.path.join(REPO, "Textures", "Weapons", "Modular", "Ammunition")
ROUNDS = os.path.join(REPO, "Textures", "UI", "MixedAmmo", "Rounds")
EMBEDDED = os.path.join(REPO, "Textures", "Foundation", "ControlRound")
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.exe"

# X12 paint -> lime paint. Black plastic and the circuit board stay as they are.
LIME = {
    "#172c7d": "#4f8a0e",  # capacitor winding
    "#0cb755": "#eaff9a",  # probe bases
    "#fbf313": "#a6f01e", "#fbf36a": "#bdf552", "#fffd94": "#d4ff7c",  # nose cap and base band
    "#bfbfc0": "#a5dd3a", "#c1c1c2": "#a9e03f", "#ffffff": "#c6f560",  # housing
    "#999999": "#86c423", "#ff8623": "#e8ff8a",
}
HULL = {  # fired hull
    "#9da0a5": "#79ad22", "#c4c8ce": "#97d62b", "#caced3": "#a9e445", "#a9acb1": "#82bb25",
}
DARK, MID, TIP = "#15171a", "#3a3f45", "#b8ff2e"


def recolor(text, table):
    return re.sub("|".join(table), lambda m: table[m.group(0).lower()], text, flags=re.I)


def antenna(points, width, coil=None, tip=5.0):
    """A whip: dark rod with a light core, an optional loading coil (x, y0, y1, half width) and a lime tip."""
    d = "M" + " L".join(f"{x:.1f},{y:.1f}" for x, y in points)
    x, y = points[-1]
    out = [f'<path d="{d}" fill="none" stroke="{DARK}" stroke-width="{width}" stroke-linecap="round" stroke-linejoin="round"/>',
           f'<path d="{d}" fill="none" stroke="{MID}" stroke-width="{width * 0.4:.2f}" stroke-linecap="round" stroke-linejoin="round"/>']
    if coil:
        cx, y0, y1, half = coil
        n = max(2, round((y1 - y0) / (width * 1.1)))
        for i in range(n):
            cy = y0 + (y1 - y0) * (i + 0.5) / n
            out.append(f'<rect x="{cx - half:.1f}" y="{cy - width * 0.36:.1f}" width="{half * 2:.1f}" height="{width * 0.72:.1f}" rx="{width * 0.36:.1f}" fill="{DARK}"/>')
    out.append(f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{tip}" fill="{DARK}"/><circle cx="{x:.1f}" cy="{y:.1f}" r="{tip * 0.68:.1f}" fill="{TIP}"/>')
    return "\n".join(out)


def svg(inner):
    return f'<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">\n{inner}\n</svg>\n'


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def write(name, text):
    path = os.path.join(OUT, name)
    with open(path, "w", encoding="utf-8") as f:
        f.write(text)
    return path


def render(path, drawing=False, width=256):
    png = path[:-4] + ".png"
    subprocess.run([INKSCAPE, path, "--export-area-drawing" if drawing else "--export-area-page", "--export-type=png",
                    f"--export-width={width}", f"--export-filename={png}"], check=True, capture_output=True)
    return Image.open(png).convert("RGBA")


def fit(im, w, h):
    s = min(w / im.width, h / im.height)
    return im.resize((max(1, round(im.width * s)), max(1, round(im.height * s))), Image.LANCZOS)


def page(im, x, y):
    canvas = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    canvas.alpha_composite(im, (round(x), round(y)))
    return canvas


def main():
    for folder in (OUT, EMBEDDED):
        os.makedirs(folder, exist_ok=True)

    # Loaded shell: the whip lies along the dart inside the clear hull and leaves through the mouth.
    # The guns crop y 53..203 of this picture, so the chambered round keeps the X12 outline.
    shell = recolor(read(os.path.join(X12, "HD_Bullet_12X12.svg")), LIME)
    whip = antenna([(141, 184), (141, 30)], 3.6, coil=(141, 100, 124, 5.0), tip=5.2)
    shell = shell.replace("</svg>", f'<g id="antenna">{whip}</g></svg>')
    # Dart in flight: the whips spring out from the tail.
    whips_svg = svg(antenna([(110, 168), (92, 188), (46, 246)], 6, tip=8) + antenna([(146, 168), (164, 188), (210, 246)], 6, tip=8))
    with ThreadPoolExecutor(4) as pool:
        jobs = [pool.submit(render, write(name, text), drawing) for name, text, drawing in (
            ("HD_Bullet_12gaControl.svg", shell, False),
            ("HD_Shell_12ga_Control.svg", recolor(read(os.path.join(X12, "HD_Shell_12ga_X12.svg")), HULL), False),
            ("x12_dart_lime.svg", recolor(read(os.path.join(HERE, "x12_dart.svg")), LIME), True),
            ("dart_antennas.svg", whips_svg, False))]
        bullet, hull, dart, whips = (job.result() for job in jobs)

    bullet.save(os.path.join(AMMO, "HD_Bullet_12gaControl.png"), optimize=True)
    crop = bullet.crop(bullet.getbbox())
    ui = fit(crop, 240, 240)
    page(ui, (256 - ui.width) / 2, (256 - ui.height) / 2).save(os.path.join(ROUNDS, "HD_Bullet_12gaControl.png"), optimize=True)

    three = fit(crop, 56, 173)
    box = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    for dx in (-58, 0, 58):
        box.alpha_composite(three, (128 + dx - three.width // 2, 128 - three.height // 2))
    box.save(os.path.join(AMMO, "HD_Ammunition_12gaControl.png"), optimize=True)

    hull.save(os.path.join(AMMO, "Shell", "HD_Shell_12ga_Control.png"), optimize=True)

    # Nose up, with the whips behind the dart.
    dart = dart.rotate(90, resample=Image.BICUBIC, expand=True)
    dart = fit(dart.crop(dart.getbbox()), 150, 176)
    flight = page(whips, 0, 0)
    flight.alpha_composite(dart, ((256 - dart.width) // 2, 6))
    flight.save(os.path.join(AMMO, "HD_Proj_12gaControl.png"), optimize=True)

    # Stuck in a pawn: the probes are inside the body, so only the part behind them is drawn, tail up and out.
    tail = flight.copy()
    tail.paste((0, 0, 0, 0), (0, 0, 256, 6 + round(dart.height * 0.115)))
    tail = fit(tail.crop(tail.getbbox()), 190, 190)
    tail = page(tail, (256 - tail.width) / 2, (256 - tail.height) / 2)
    for facing, angle in (("south", 145), ("north", 215), ("east", 130)):
        tail.rotate(angle, resample=Image.BICUBIC).save(os.path.join(EMBEDDED, f"HD_EmbeddedControlRound_{facing}.png"), optimize=True)

    for name in os.listdir(OUT):
        if name.endswith(".png"):
            os.remove(os.path.join(OUT, name))


if __name__ == "__main__":
    main()
