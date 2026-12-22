"""Pictures of the gun as the game poses it (carrier, lever, trigger and hammer channels), and the item icon.

    python3 -P ArtSource/WinM1873Vector/pose_view.py <out dir> [Henry]     # enlarged check pictures
The Henry is drawn from this gun (ArtSource/HenryVector/make_henry.py) and shares the poses.
The hammer picture is drawn 42 degrees forward of fallen (prep_model.py), so the assembly pictures of check_art.py show it
forward; these show it where the game does.
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
FAMILY = "WinM1873"
PX = 24.04592
FALLEN, COCKED, PUSHED = 20.3, 0.0, -3.5   # pose:hammer of the clips


def tex():
    return os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", FAMILY)


def load():
    src = os.path.join(REPO, "ArtSource", FAMILY + "Vector")
    with open(os.path.join(src, "anim_spec.json"), encoding="utf-8") as f:
        spec = json.load(f)
    with open(os.path.join(tex(), "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    with open(os.path.join(src, "dimensions.json"), encoding="utf-8") as f:
        bore = json.load(f)["datums"]["BORE_Y"]
    return spec, man, bore - spec["bore_kra_y"]


def pose(carrier=0.0, lever=0.0, hammer=COCKED, trigger=0.0, extra=None, pad=60):
    spec, man, dy = load()
    w, h = man["canvas_px"][0] + 2 * pad, man["canvas_px"][1] + 2 * pad + 200
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for name in spec["order"]:
        m = man["parts"]["g_%s_%s" % (FAMILY.lower(), name)]
        p = spec["parts"].get(name, {})
        layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        dx = -carrier * spec["travel_cm"] * PX if p.get("motion") == "BoltCarrier" else 0
        layer.paste(Image.open(os.path.join(tex(), m["file"])).convert("RGBA"), (round(m["x"] + pad + dx), m["y"] + pad))
        deg = {"Lever": lever * p.get("swing", 0), "Trigger": trigger, "Hammer": (hammer / 38 - 1) * 90}.get(p.get("motion"), 0)
        if deg:
            x, y = p["pivot_kra"]
            layer = layer.rotate(-deg, resample=Image.BICUBIC, center=(x + pad, y + dy + pad))
        out.alpha_composite(layer)
    return out


def icon():
    """Item picture as legacy_anim.write_icon makes it, with the hammer cocked as the game shows it."""
    gun = pose()
    gun = gun.crop(gun.getchannel("A").getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    s = 0.4 / cells
    gun = gun.resize((round(gun.width * s), round(gun.height * s)), Image.LANCZOS)
    im = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    im.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    im.save(os.path.join(tex(), "HDG_%s_Assembled.png" % FAMILY), optimize=True)


def main(out):
    os.makedirs(out, exist_ok=True)
    rows = {"rest": pose(), "fired": pose(hammer=FALLEN, trigger=10), "half": pose(0.5, 0.5, 8), "open": pose(1, 1, PUSHED)}
    for name, im in rows.items():
        bg = Image.new("RGBA", im.size, (225, 225, 215, 255))
        bg.alpha_composite(im)
        bg.convert("RGB").save(os.path.join(out, name + ".png"))
        z = bg.crop((600, 60, 1720, 800))
        z.resize((round(z.width * 1.5), round(z.height * 1.5)), Image.LANCZOS).convert("RGB").save(os.path.join(out, name + "_action.png"))


if __name__ == "__main__":
    FAMILY = (sys.argv[2:] or [FAMILY])[0]
    icon()
    main(sys.argv[1])
