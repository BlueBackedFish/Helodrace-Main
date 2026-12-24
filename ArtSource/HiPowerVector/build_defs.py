"""Write the Hartmann Hi-Power graph part Defs and item icon from its extracted textures.

Offsets and sizes come from ArtSource/FullTextures/Weapons/ModularGraph/HiPower/manifest.json. Points are measured on the
World of Guns model (x toward the butt, y up, bore y 10.257) and go to canvas px through at().

    python -I ArtSource/HiPowerVector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ColdWar", "ModularGraph", "GraphParts_HiPower.xml")
TEX = "Weapons/ModularGraph/HiPower/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "HiPower")
RESEARCH = ["HelodLowAutomaticRifle"]
K = 24.04592 * 1.105  # the model is a tenth smaller than the gun


def at(x, y):
    return round(578.5 - (x + 9.86) * K, 1), round(135 - (y - 10.257) * K, 1)


# Lower layers first. The slide's front below the rails goes behind the frame when the slide is back.
LAYER = {
    "follower": 2, "rounds": 3, "recoil_guide": 4, "recoil_spring": 4.5, "receiver_inner": 5, "magazine": 6,
    "slide_inner": 7, "hammer_spring": 7.5, "hammer": 8, "barrel": 11, "slide_stop": 12, "trigger": 13,
    "trigger_group": 14, "slide_lower": 14.5, "receiver": 15, "grips": 16, "slide": 17, "safety": 18,
}

MUZZLE = (578.5, 135)
SLIDE_SEAT = (360, 163)
BARREL_SEAT = (330, 135)
SPRING_SEAT = (400, 175)
HAMMER_AXIS = at(5.93, 8.70)
MAINSPRING_SEAT = at(6.45, 3.0)
TRIGGER_AXIS = at(0.13, 8.16)
GRIP_SEAT = (185, 290)
MAGWELL = (228, 180)
SPLIT = 65  # rows of the slide picture above the rail line (a whole number of game pixels)
ROUND = dict(draw_size=(24, 71), rotation=90, source_rect=(117, 96, 22, 64))
TOP_ROUND, LAST_ROUND = at(3.02, 9.25), at(4.38, 3.21)  # centres of the first and thirteenth round


def round_at(centre):
    """Top-left corner of the unrotated 24x71 round picture centred there."""
    return round(centre[0] - 12, 1), round(centre[1] - 35.5, 1)


def part(name, slot, mass, label, description, layers, **more):
    return dict(defName="HDG_HiPower_" + name, slot=slot, massKg=mass, label=label, description=description,
                layers=layers, requiredResearch=RESEARCH, **dict(dict(required=True), **more))


def seat(name, point):
    return [P("hipower_" + name, point, True)]


def parts(slide):
    w, h = slide["w"], slide["h"]
    return [
        part("Frame", "receiver", 0.32, "Hi-Power frame",
             "A blued steel frame with a deep grip wide enough for a double-column magazine. The safety levers and the slide stop sit within reach of the thumb.",
             [L("g_hipower_receiver_inner", "receiver_inner"), L("g_hipower_slide_stop", "slide_stop"),
              L("g_hipower_trigger_group", "trigger_group"), L("g_hipower_receiver", "receiver"), L("g_hipower_safety", "safety")],
             sockets=[S("hipower_slide", SLIDE_SEAT), S("hipower_barrel", BARREL_SEAT), S("hipower_recoil_spring", SPRING_SEAT),
                      S("hipower_hammer", HAMMER_AXIS), S("hipower_hammer_spring", MAINSPRING_SEAT), S("hipower_trigger", TRIGGER_AXIS),
                      S("hipower_grip", GRIP_SEAT), S("hipower_magwell", MAGWELL)],
             ejectionPort=(332, 127), chamberRound=round_at(at(-0.375, 10.28)), firingHand=(196, 246),
             internalStats=dict(aimStability=1.0)),
        part("Slide", "slide", 0.35, "Hi-Power slide",
             "A blued steel slide with an outside extractor, grasping grooves at the rear and fixed iron sights.",
             [L("g_hipower_slide_inner", "slide_inner", "BoltCarrier"),
              L("g_hipower_slide", "slide_lower", "BoltCarrier", sourceRect=(0, SPLIT, w, h - SPLIT)),
              L("g_hipower_slide", "slide", "BoltCarrier", sourceRect=(0, 0, w, SPLIT))],
             actsAs=["bolt"], blowback=True, parents=seat("slide", SLIDE_SEAT), sight="IronFront", ironPair=True,
             internalStats=dict(operatingReliability=0.002, momentOfInertia=0.003, aimSpeed=-0.5)),
        part("Barrel", "barrel", 0.11, "Hi-Power 4.7-inch barrel",
             "A 4.7-inch 9x19mm barrel. A solid cam under the chamber draws it down out of the slide as the gun recoils.",
             [L("g_hipower_barrel", "barrel", "TiltingBarrel", (560, 135), swing=-1.6, travel=5)],
             barrelLengthInches=4.7, parents=seat("barrel", BARREL_SEAT), sockets=[S("hipower_muzzle", MUZZLE)], muzzle=MUZZLE,
             internalStats=dict(mechanicalPrecision=1.0, momentOfInertia=0.001)),
        part("RecoilSpring", "recoil_spring", 0.02, "Hi-Power recoil spring",
             "A coil spring and its guide rod under the barrel, which push the slide forward again after each shot.",
             [L("g_hipower_recoil_guide", "recoil_guide"), L("g_hipower_recoil_spring", "recoil_spring", "Spring")],
             parents=seat("recoil_spring", SPRING_SEAT), internalStats=dict(operatingReliability=0.001)),
        part("Hammer", "hammer", 0.02, "Hi-Power hammer",
             "An outside spur hammer that the slide cocks on its way back.",
             [L("g_hipower_hammer", "hammer", "Hammer", HAMMER_AXIS, swing=32)],  # the spur stops above the tang
             parents=seat("hammer", HAMMER_AXIS), internalStats=dict(operatingReliability=0.001)),
        part("HammerSpring", "hammer_spring", 0.02, "Hi-Power mainspring",
             "The mainspring and the strut that carries its force to the hammer, housed in the back of the grip.",
             [L("g_hipower_hammer_spring", "hammer_spring")],
             parents=seat("hammer_spring", MAINSPRING_SEAT), internalStats=dict(operatingReliability=0.001)),
        part("Trigger", "trigger_group", 0.02, "Hi-Power trigger",
             "A pivoting single-action trigger. A safety linked to the magazine disconnects it while the magazine is out.",
             [L("g_hipower_trigger", "trigger", "Trigger", TRIGGER_AXIS)],
             burst=1, parents=seat("trigger", TRIGGER_AXIS), internalStats=dict(aimStability=0.5, operatingReliability=0.001)),
        part("Grips_Walnut", "pistol_grip", 0.06, "Hi-Power walnut grips",
             "A pair of walnut grip panels, each held to the frame by one screw.",
             [L("g_hipower_grips", "grips")],
             required=False, parents=seat("grip", GRIP_SEAT), internalStats=dict(aimSpeed=2.5, aimStability=3.0)),
        part("Magazine_13", "magazine", 0.08, "13-round Hi-Power magazine",
             "A steel magazine that holds thirteen 9x19mm rounds in two staggered columns.",
             [L("g_hipower_follower", "follower"), L("g_hipower_magazine", "magazine")],
             required=False, capacity=13, parents=seat("magwell", MAGWELL), magazineRound=round_at(TOP_ROUND),
             magazineStackSpec=dict(top_center=TOP_ROUND, bottom_center=LAST_ROUND, angle=0.0),
             internalStats=dict(momentOfInertia=0.001)),
    ]


def compose_icon(found, manifest):
    """The 1024 px item icon at the scale GraphWeaponImage draws the gun (0.4 px per canvas px)."""
    canvas = Image.new("RGBA", tuple(manifest["canvas_px"]), (0, 0, 0, 0))
    drawn = [(LAYER[lay["role"]], lay) for p in found for lay in p["layers"]]
    for _, lay in sorted(drawn, key=lambda t: t[0]):
        entry = manifest["parts"][lay["key"]]
        x, y, w, h = lay["sourceRect"] or (0, 0, entry["w"], entry["h"])
        picture = Image.open(os.path.join(TEX_DIR, entry["file"])).convert("RGBA").crop((x, y, x + w, y + h))
        canvas.alpha_composite(picture, (entry["x"] + x, entry["y"] + y))
    gun = canvas.crop(canvas.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    gun = gun.resize(tuple(round(n * 0.4 / cells) for n in gun.size), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_HiPower_Assembled.png"), optimize=True)


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    found = parts(manifest["parts"]["g_hipower_slide"])
    write_parts_xml(found, manifest["parts"], out=OUT, tex=TEX, family="HiPower", layer_order=LAYER,
                    generator="ArtSource/HiPowerVector/build_defs.py", round_stack=ROUND)
    compose_icon(found, manifest)
    # The game draws the chambered round and the rounds in the magazine itself.
    used = {manifest["parts"][lay["key"]]["file"] for p in found for lay in p["layers"]} | {"HDG_HiPower_Assembled.png"}
    for name in os.listdir(TEX_DIR):
        if name.endswith(".png") and name not in used:
            os.remove(os.path.join(TEX_DIR, name))
    print("wrote %d parts, %.2f kg" % (len(found), sum(p["massKg"] for p in found)))


if __name__ == "__main__":
    main()
