"""Metal finishes for graph weapon art: one colour rule for source SVGs and exported PNGs.

The first graph guns painted all steel with a blue-grey ladder (hue about 218, saturation about
0.17). That blue now belongs to blued steel only, kept dark; parkerized steel and anodized
aluminium are near-neutral grey (Docs/ModularWeapon_WOG_Conversion.md, metal finishes).

A colour is metal paint when its hue lies in METAL_HUE, its HLS saturation is below METAL_MAX_S
and its lightness below METAL_MAX_L. Wood, brass, copper, lens glass and markings fall outside and
are left alone. The finish scales the saturation (and, for bluing, the lightness):

* parkerized - phosphate steel and anodized aluminium (M1, M14, AR-15): saturation x 0.25
* blued      - blued steel (M1903 and other pre-war guns): saturation x 0.55, lightness x 0.9

Usage:
    python3 -P metal_tone.py svg <file.svg> --finish parkerized [--out OUT]
    python3 -P metal_tone.py png <dir-or-file> [...] --finish parkerized
    python3 -P metal_tone.py ladder --finish blued        (the WOG ladder for a finish)
"""
import argparse
import colorsys
import os
import re
import sys

import numpy as np
from PIL import Image

METAL_HUE = (190.0, 250.0)
METAL_MAX_S = 0.35
METAL_MAX_L = 0.55
FINISHES = {"parkerized": (0.25, 1.0), "blued": (0.55, 0.9)}
# the blue-grey ladder the first graph guns used (wog_auto.MATERIALS before the finishes)
BASE_LADDER = ["#1a1e25", "#22272f", "#2b313b", "#353c48", "#404856", "#4d5767"]
BASE_CLIP = ["#3e444f", "#484f5b", "#535a67", "#5e6573", "#69717f", "#757d8c"]
HEX = re.compile(r"#[0-9a-fA-F]{6}\b")


def tone_rgb(r, g, b, finish):
    """r, g, b in 0..1 -> toned r, g, b (unchanged when the colour is not metal paint)."""
    ks, kl = FINISHES[finish]
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    if not (METAL_HUE[0] <= h * 360 <= METAL_HUE[1] and s < METAL_MAX_S and l < METAL_MAX_L):
        return r, g, b
    return colorsys.hls_to_rgb(h, l * kl, s * ks)


def tone_hex(hx, finish):
    r, g, b = (int(hx[i:i + 2], 16) / 255 for i in (1, 3, 5))
    r, g, b = tone_rgb(r, g, b, finish)
    return "#%02x%02x%02x" % tuple(int(round(v * 255)) for v in (r, g, b))


def ladder(finish, base=BASE_LADDER):
    return [tone_hex(h, finish) for h in base]


def tone_svg(path, finish, out=None):
    text = open(path, encoding="utf-8").read()
    changed = set()

    def sub(m):
        new = tone_hex(m.group(0), finish)
        if new.lower() != m.group(0).lower():
            changed.add(m.group(0).lower())
        return new
    text = HEX.sub(sub, text)
    with open(out or path, "w", encoding="utf-8", newline="") as f:
        f.write(text)
    return len(changed)


def tone_png(path, finish):
    im = Image.open(path)
    mode = im.mode
    a = np.asarray(im.convert("RGBA")).astype(np.float64) / 255
    rgb = a[..., :3]
    mx, mn = rgb.max(-1), rgb.min(-1)
    l = (mx + mn) / 2
    d = mx - mn
    with np.errstate(divide="ignore", invalid="ignore"):
        s = np.where(d == 0, 0, np.where(l <= 0.5, d / (mx + mn), d / (2 - mx - mn)))
        r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
        h = np.where(d == 0, 0, np.where(mx == r, ((g - b) / d) % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4))) * 60
    sel = (h >= METAL_HUE[0]) & (h <= METAL_HUE[1]) & (s < METAL_MAX_S) & (l < METAL_MAX_L) & (a[..., 3] > 0)
    if not sel.any():
        return 0
    ks, kl = FINISHES[finish]
    # scale saturation and lightness about the grey of the same lightness: c' = l' + (c - l) * ks * kl'
    l2 = l * kl
    c = l2[..., None] + (rgb - l[..., None]) * ks * np.where(l2 <= 0.5, kl, 1)[..., None]
    # (for l <= 0.5 the HLS chroma is s * 2l, so scaling l by kl scales the chroma by kl too)
    rgb[sel] = np.clip(c[sel], 0, 1)
    a[..., :3] = rgb
    out = Image.fromarray((a * 255 + 0.5).astype(np.uint8), "RGBA")
    out.save(path) if mode == "RGBA" else out.convert(mode).save(path)
    return int(sel.sum())


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("what", choices=("svg", "png", "ladder"))
    ap.add_argument("paths", nargs="*")
    ap.add_argument("--finish", choices=sorted(FINISHES), required=True)
    ap.add_argument("--out")
    args = ap.parse_args()
    if args.what == "ladder":
        print(ladder(args.finish), ladder(args.finish, BASE_CLIP))
        return
    for p in args.paths:
        if args.what == "svg":
            print("%s: %d colours toned" % (p, tone_svg(p, args.finish, args.out)))
            continue
        files = [os.path.join(p, f) for f in sorted(os.listdir(p)) if f.lower().endswith(".png")] if os.path.isdir(p) else [p]
        total = 0
        for f in files:
            total += tone_png(f, args.finish)
        print("%s: %d png, %d px toned" % (p, len(files), total))


if __name__ == "__main__":
    sys.exit(main())
