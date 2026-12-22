"""Merge the M1's fixed parts into two pictures: ReceiverInner behind the moving parts and Body in front of them.

ReceiverInner is only the far wall seen through the opening over the bolt and the clip; the barrel and what else of the
receiver's inside shows at an edge belong to Body.

    python3 -P ArtSource/M1RifleVector/merge_body.py

The M1 is never taken apart in the game, so only what moves keeps a picture of its own. The separate pictures (svg_extract.py
of m1rifle.svg, the receiver cut in an upper and a lower half) are kept in ``parts``. Left out, because nothing of them is
ever seen in the closed or the working gun: the follower, the operating rod's spring and its tube under the handguards. The
hammer is left out too: the bolt hides it, and cocked it would hang into the trigger guard.
ArtSource/M1DVector/build_defs.py merges the M1D's the same way with its scope, cheek pad and flash hider. After a change
run this, copy the printed places to GraphParts_M1Rifle.xml, then run the M1D's script.
"""
import json
import os

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
CANVAS = (2960, 700)
# part: place on the canvas; bottom first
INNER = {"ReceiverInner": (828, 144)}
OPENING = (1005, 0, 1300, 245)   # of INNER only this stands behind the bolt and the clip; the rest lies under the body
BODY = {"Barrel": (1295, 174), "ReceiverLower": (826, 213), "Safety": (959, 259), "TriggerGroup": (840, 265), "Stock": (90, 234),
        "HandguardRear": (1458, 174), "ReceiverUpper": (849, 134), "HandguardFront": (1903, 180), "GasSystem": (2368, 141),
        "SlingSwivels": (261, 274)}


def pictures(parts, folder=os.path.join(HERE, "parts"), family="M1Rifle"):
    """[(picture, place)] of the separate parts."""
    return [(Image.open(os.path.join(folder, "HDG_%s_%s.png" % (family, n))).convert("RGBA"), at) for n, at in parts.items()]


def opening(inside):
    """INNER cut to OPENING, or without it."""
    out = []
    for im, (x, y) in pictures(INNER):
        x0, y0, x1, y1 = OPENING
        box = (max(0, x0 - x), max(0, y0 - y), min(im.width, x1 - x), min(im.height, y1 - y))
        if inside:
            out.append((im.crop(box), (x + box[0], y + box[1])))
        else:
            im.paste((0, 0, 0, 0), box)
            out.append((im, (x, y)))
    return out


def merge(pics, path):
    """Lay the pictures over each other, bottom first, and save them as one; returns its place and size."""
    canvas = Image.new("RGBA", CANVAS)
    for im, at in pics:
        canvas.alpha_composite(im, at)
    box = canvas.getchannel("A").getbbox()
    canvas.crop(box).save(path, optimize=True)
    return box[0], box[1], box[2] - box[0], box[3] - box[1]


def main():
    tex = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M1Rifle")
    with open(os.path.join(HERE, "parts", "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    manifest["parts"] = {k: v for k, v in manifest["parts"].items() if os.path.exists(os.path.join(tex, v["file"]))
                         and k != "g_m1rifle_receiver_inner"}
    for key, name, parts, pics in (("receiver_inner", "ReceiverInner", INNER, opening(True)),
                                   ("body", "Body", {**INNER, **BODY}, opening(False) + pictures(BODY))):
        x, y, w, h = merge(pics, os.path.join(tex, "HDG_M1Rifle_%s.png" % name))
        manifest["parts"]["g_m1rifle_" + key] = {"file": "HDG_M1Rifle_%s.png" % name, "x": x, "y": y, "w": w, "h": h,
                                                 "method": "W", "notes": "merged by merge_body.py: " + ", ".join(parts)}
        print(name, "offset %d,%d size %d,%d" % (x, y, w, h))
    with open(os.path.join(tex, "manifest.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")


if __name__ == "__main__":
    main()
