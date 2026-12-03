"""Build the FGM-148 launcher textures from the vector source (.texture/FGM-148.svg).

The source keeps the mounted pose in hidden layers: inside the command launch unit
group (g213) the tube g212 (with its cable g211) sits where the clamped launch tube
goes, rotated -18 degrees, and the outline group g251 hides the matching tube outline
rect229. This script

* shows those layers for the loaded launcher (HD_FGM148),
* leaves them hidden for the unloaded command launch unit (HD_FGM148_CLU),
* exports both from the same document area so the unit does not shift when the tube
  is removed,
* rotates the result +18 degrees so the tube lies level (muzzle right), then turns it
  back 18 degrees counterclockwise (2026-12-04, user) so the command launch unit's
  seeker faces straight ahead and the tube rises 18 degrees, and
* places it on a 1280 px canvas at the scale of the sealed round texture, where the
  tube is 1066 px long.

Run: python -I ArtSource/FGM148Javelin/compose_launcher.py [path/to/FGM-148.svg]
"""

import os
import re
import subprocess
import sys
import tempfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
DEFAULT_SOURCE = os.path.abspath(os.path.join(REPO, "..", ".texture", "FGM-148.svg"))
OUT_DIR = os.path.join(REPO, "Textures", "Weapons", "ColdWar")

CANVAS = 1280
TUBE_PIXELS = 1066          # tube length in the sealed round texture
LEVEL_DEGREES = 18.0        # the mounted tube is drawn at -18 degrees
EXPORT_DPI_SCALE = 4        # oversample before the final downscale
# Turned back counterclockwise after levelling the tube, so the unit's seeker faces ahead
# (2026-12-04, user). Equal to LEVEL_DEGREES: the source pose is kept as drawn.
AIM_DEGREES = 18.0

# Everything outside the mounted assembly g175 is reference art.
HIDE_ALWAYS = ["image1", "image1-1", "image1-7", "g115", "g136", "g332"]
MOUNTED_TUBE = ["g212", "rect229"]


def element_span(svg, element_id):
    """Return (start, end) of the opening tag of the element with this id."""
    match = re.search(r'<[a-zA-Z:]+\b[^>]*?\bid="%s"[^>]*>' % re.escape(element_id), svg)
    if not match:
        raise SystemExit("element %s not found in source" % element_id)
    return match.start(), match.end()


def set_display(svg, element_id, visible):
    start, end = element_span(svg, element_id)
    tag = svg[start:end]
    display = "display:inline" if visible else "display:none"
    if 'style="' in tag:
        if "display:" in tag:
            tag = re.sub(r"display:(none|inline)", display, tag)
        else:
            tag = tag.replace('style="', 'style="%s;' % display, 1)
    else:
        tag = tag.replace(" id=", ' style="%s" id=' % display, 1)
    return svg[:start] + tag + svg[end:]


def variant(source_text, mounted):
    svg = source_text
    for element_id in HIDE_ALWAYS:
        svg = set_display(svg, element_id, False)
    for element_id in MOUNTED_TUBE:
        svg = set_display(svg, element_id, mounted)
    return svg


def inkscape(*args):
    result = subprocess.run(["inkscape", *args], capture_output=True, text=True)
    if result.returncode != 0:
        raise SystemExit(result.stderr)
    return result.stdout


def query_bbox(svg_path, element_id):
    for line in inkscape("--query-all", svg_path).splitlines():
        parts = line.split(",")
        if parts[0] == element_id:
            x, y, w, h = (float(v) for v in parts[1:5])
            return x, y, w, h
    raise SystemExit("no bbox for %s" % element_id)


def main():
    source = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_SOURCE
    with open(source, encoding="utf-8") as handle:
        text = handle.read()

    work = tempfile.mkdtemp(prefix="fgm148_")
    paths = {}
    for name, mounted in (("loaded", True), ("unit", False)):
        path = os.path.join(work, name + ".svg")
        with open(path, "w", encoding="utf-8") as handle:
            handle.write(variant(text, mounted))
        paths[name] = path

    # Shared export area: the full mounted outline.
    x, y, w, h = query_bbox(paths["loaded"], "g251")
    # The level tube length in document px (outline rect229 runs along the tube).
    rx, ry, rw, rh = query_bbox(paths["loaded"], "rect229")
    import math
    angle = math.radians(LEVEL_DEGREES)
    # rect229's bbox is the rotated tube outline; recover its long side.
    tube_length = (rw * math.cos(angle) - rh * math.sin(angle)) / (
        math.cos(angle) ** 2 - math.sin(angle) ** 2)

    scale = TUBE_PIXELS / tube_length
    area = "%f:%f:%f:%f" % (x, y, x + w, y + h)
    pixel_width = int(round(w * scale * EXPORT_DPI_SCALE))

    for name, out_name in (("loaded", "HD_FGM148.png"), ("unit", "HD_FGM148_CLU.png")):
        raw = os.path.join(work, name + ".png")
        inkscape(paths[name], "--export-type=png", "--export-filename=" + raw,
                 "--export-area=" + area, "--export-width=%d" % pixel_width,
                 "--export-background-opacity=0")
        image = Image.open(raw).convert("RGBA")
        # PIL rotates counterclockwise: clockwise to level the tube, then back by AIM_DEGREES
        # so the unit's seeker faces ahead.
        turn = AIM_DEGREES - LEVEL_DEGREES
        if turn:
            image = image.rotate(turn, resample=Image.BICUBIC, expand=True)
        image = image.resize(
            (max(1, round(image.width / EXPORT_DPI_SCALE)),
             max(1, round(image.height / EXPORT_DPI_SCALE))),
            Image.LANCZOS)
        if image.width > CANVAS or image.height > CANVAS:
            raise SystemExit("%s does not fit the canvas: %s" % (name, image.size))
        canvas = Image.new("RGBA", (CANVAS, CANVAS), (0, 0, 0, 0))
        canvas.alpha_composite(
            image, ((CANVAS - image.width) // 2, (CANVAS - image.height) // 2))
        target = os.path.join(OUT_DIR, out_name)
        canvas.save(target)
        print("wrote", target, image.size)


if __name__ == "__main__":
    main()
