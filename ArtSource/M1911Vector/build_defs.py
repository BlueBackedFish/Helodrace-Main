"""Write the modular M1911 graph part Defs from Textures/Weapons/ModularGraph/M1911/manifest.json.

Image offsets and sizes come from the WOG-traced extraction manifest so the Defs stay in step with
ArtSource/M1911Vector/wog/m1911_traced.svg. Sockets, links, draw layers, moving parts (slide,
hammer, grip safety, straight-pull trigger) and part stats are declared below.

Usage:
    python -I ArtSource/M1911Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "GreatWar", "ModularGraph", "GraphParts_M1911.xml")
TEX = "Weapons/ModularGraph/M1911/"
TEX_DIR = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "M1911")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "M1911"

# Draw order on the 749x541 WOG M1911 canvas (higher layers cover lower ones).
LAYER = {
    "barrel_inner": 1,
    "follower": 2,
    "magazine_rounds": 3,
    "receiver_inner": 4,
    "magazine": 5,
    "slide_inner": 6,
    "hammer": 7,
    "grip_safety": 8,
    "safety": 9,
    "barrel": 10,
    "slide_stop": 11,
    "trigger": 12,
    "trigger_group": 13,
    "receiver": 14,
    "grips": 15,
    "slide": 16,
}

# Socket points on the shared 749x541 canvas (pixels, measured from WOG colt_1911).
SLIDE_SEAT = (400, 153)
BARREL_SEAT = (368, 135)
MUZZLE = (648.2, 135)
HAMMER_SEAT = (177.2, 185.0)       # Hummer_pin center
GRIP_SAFETY_SEAT = (150.3, 199.8)  # Safety_lock shaft pivot
TRIGGER_SEAT = (266, 237)
GRIP_SEAT = (206, 308)
MAGWELL = (190.7, 430.6)

EJECTION_PORT = (365, 125)
# Top-left of the unrotated 29x76 .45 ACP bullet quad so the rotated horizontal 76x29 round sits
# centered at (355, 135) in the chamber and (267.2, 170.7) at the top of the magazine.
CHAMBER_ROUND = (340.5, 97)
MAGAZINE_ROUND = (252.7, 132.7)
FIRING_HAND = (215, 265)


PARTS = [
    # ---- receiver / frame (root)
    dict(
        defName="HDG_M1911_Frame",
        slot="receiver",
        required=True,
        massKg=0.35,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 frame",
        description="Forged blued steel frame of the Ironfang M1911 service pistol, with arched mainspring housing, lanyard loop, slide stop, thumb safety, and sear assembly.",
        layers=[
            L("g_m1911_receiver_inner", "receiver_inner"),
            L("g_m1911_safety", "safety"),
            L("g_m1911_slide_stop", "slide_stop"),
            L("g_m1911_trigger_group", "trigger_group"),
            L("g_m1911_receiver", "receiver"),
        ],
        sockets=[
            S("m1911_slide", SLIDE_SEAT),
            S("m1911_barrel", BARREL_SEAT),
            S("m1911_hammer", HAMMER_SEAT),
            S("m1911_grip_safety", GRIP_SAFETY_SEAT),
            S("m1911_trigger", TRIGGER_SEAT),
            S("m1911_grip", GRIP_SEAT),
            S("m1911_magwell", MAGWELL),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        firingHand=FIRING_HAND,
        internalStats=dict(aimStability=1.0),
    ),

    # ---- slide (bolt carrier + integrated iron sights)
    dict(
        defName="HDG_M1911_Slide",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.32,
        blowback=True,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 slide",
        description="Blued steel pistol slide with fixed GI iron sights, barrel bushing, firing pin assembly, and right-side ejection port.",
        layers=[
            L("g_m1911_slide_inner", "slide_inner", "BoltCarrier"),
            L("g_m1911_slide", "slide", "BoltCarrier"),
        ],
        parents=[P("m1911_slide", SLIDE_SEAT, True)],
        sight="IronFront",
        ironPair=True,
        internalStats=dict(operatingReliability=0.002, momentOfInertia=0.003, aimSpeed=-0.65),
    ),

    # ---- barrel
    dict(
        defName="HDG_M1911_Barrel",
        slot="barrel",
        required=True,
        massKg=0.12,
        barrelLengthInches=5.0,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 5-inch barrel",
        description="Five-inch .45 ACP steel barrel with dual locking lugs and swinging barrel link.",
        layers=[
            L("g_m1911_barrel_inner", "barrel_inner"),
            L("g_m1911_barrel", "barrel"),
        ],
        parents=[P("m1911_barrel", BARREL_SEAT, True)],
        sockets=[S("m1911_muzzle", MUZZLE)],
        muzzle=MUZZLE,
        internalStats=dict(mechanicalPrecision=1.0, momentOfInertia=0.001),
    ),

    # ---- hammer (pivots on Hummer_pin, 55 deg fallen-to-cocked arc)
    dict(
        defName="HDG_M1911_Hammer",
        slot="hammer",
        required=True,
        massKg=0.02,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 spur hammer",
        description="External spur hammer with mainspring strut that cocks as the slide cycles and falls to strike the firing pin.",
        layers=[
            L("g_m1911_hammer", "hammer", "Hammer", HAMMER_SEAT, swing=55),
        ],
        parents=[P("m1911_hammer", HAMMER_SEAT, True)],
        internalStats=dict(operatingReliability=0.001),
    ),

    # ---- grip safety (pivots inward -9 deg around Safety_lock shaft when gripped)
    dict(
        defName="HDG_M1911_GripSafety",
        slot="grip_safety",
        required=False,
        massKg=0.02,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 grip safety",
        description="Passive tang grip safety at the back of the frame that depresses inward under the shooter's palm to clear the trigger bow.",
        layers=[
            L("g_m1911_grip_safety", "grip_safety", "GripSafety", GRIP_SAFETY_SEAT, swing=-9),
        ],
        parents=[P("m1911_grip_safety", GRIP_SAFETY_SEAT, True)],
        internalStats=dict(operatingReliability=0.001),
    ),

    # ---- trigger (straight-pull linear travel 8 px rearward)
    dict(
        defName="HDG_M1911_Trigger",
        slot="trigger_group",
        required=True,
        massKg=0.03,
        burst=1,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 trigger",
        description="Short single-action straight-pull steel trigger that slides directly rearward inside the frame channel.",
        layers=[
            L("g_m1911_trigger", "trigger", "Trigger", travel=8),
        ],
        parents=[P("m1911_trigger", TRIGGER_SEAT, True)],
        internalStats=dict(aimStability=0.5, operatingReliability=0.001),
    ),

    # ---- walnut grip panels
    dict(
        defName="HDG_M1911_Grips_Walnut",
        slot="pistol_grip",
        required=False,
        massKg=0.09,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 walnut grips",
        description="Paired walnut grip panels secured to the frame with four steel grip screws.",
        layers=[
            L("g_m1911_grips", "grips"),
        ],
        parents=[P("m1911_grip", GRIP_SEAT, True)],
        internalStats=dict(aimSpeed=2.3, aimStability=3.0),
    ),

    # ---- 7-round magazine
    dict(
        defName="HDG_M1911_Magazine_7",
        slot="magazine",
        required=False,
        massKg=0.15,
        capacity=7,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="7-round M1911 magazine",
        description="Single-column steel box magazine holding seven .45 ACP rounds, with side witness holes and a flush base plate.",
        layers=[
            L("g_m1911_follower", "follower"),
            L("g_m1911_magazine_rounds", "magazine_rounds"),
            L("g_m1911_magazine", "magazine"),
        ],
        parents=[P("m1911_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        internalStats=dict(aimSpeed=-0.325),
    ),
]


def compose_icon(manifest_parts, canvas_px):
    """Compose the 1024x1024 item icon HDG_M1911_Assembled.png matching GraphWeaponImage scale (0.4 px/canvas px)."""
    cw, ch = canvas_px
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    items = []
    for part in PARTS:
        for lay in part["layers"]:
            items.append((LAYER[lay["role"]], manifest_parts[lay["key"]]))
    items.sort(key=lambda t: t[0])
    for _, mp in items:
        im = Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA")
        img.alpha_composite(im, (int(round(mp["x"])), int(round(mp["y"]))))
    bbox = img.getbbox()
    if bbox:
        gun = img.crop(bbox)
        size_cells = max(1.0, (max(gun.width, gun.height) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
        scale = 0.4 / size_cells
        gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
        icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
        icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
        icon.save(os.path.join(TEX_DIR, "HDG_M1911_Assembled.png"), optimize=True)


def main():
    with open(MANIFEST, encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(
        PARTS,
        man["parts"],
        out=OUT,
        tex=TEX,
        family=FAMILY,
        layer_order=LAYER,
        generator="ArtSource/M1911Vector/build_defs.py",
    )
    compose_icon(man["parts"], man["canvas_px"])
    # Remove unused extracted PNGs (chamber_round and op_rod_spring are not part layers).
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used.add("HDG_M1911_Assembled.png")
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular M1911 parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
