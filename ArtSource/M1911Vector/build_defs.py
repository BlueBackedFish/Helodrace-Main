"""Write the modular M1911 graph part Defs from ArtSource/FullTextures/Weapons/ModularGraph/M1911/manifest.json.

Image offsets and sizes come from the WOG-traced extraction manifest so the Defs stay in step with
ArtSource/M1911Vector/wog/m1911_traced.svg. Sockets, links, draw layers, moving parts (slide,
recoil spring, hammer, hammer spring, grip safety, straight-pull trigger) and part stats are
declared below.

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

from graph_defs_common import L, P, S, variant, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "GreatWar", "ModularGraph", "GraphParts_M1911.xml")
TEX = "Weapons/ModularGraph/M1911/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M1911")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "M1911"

# Draw order on the 749x541 WOG M1911 canvas (higher layers cover lower ones).
# Slide near wall sits above the frame and grips; slide_inner sits behind the barrel so the
# barrel hood is visible through the closed ejection port.
LAYER = {
    "recoil_guide": 4,
    "recoil_spring": 4.5,
    "magazine": 6,
    "slide_inner": 7,
    "hammer_spring": 7.5,
    "hammer": 8,
    "grip_safety": 9,
    "safety": 10,
    "barrel": 11,
    "slide_stop": 12,
    "trigger": 13,
    "trigger_group": 14,
    "slide_lower": 14.5,
    "receiver": 15,
    "grips": 16,
    "slide": 17,
    "slide_sights": 17.1,
    "magazine_pad": 6.1,
    "beavertail": 9.1,
    "barrel_thread": 10.8,
    "compensator": 17.2,
}

# Socket points on the shared 748x439 canvas (BORE_Y = 84, measured from WOG colt_1911).
# Positioned on the frame seat so SlideDirection slides each part naturally away from the frame:
#   - SLIDE_SEAT on the frame rail below the slide center -> slide lifts UP over the frame.
#   - MAGWELL at the top of the magwell -> magazine drops DOWN along the 12.9-deg grip axis.
SLIDE_SEAT = (400, 139)
BARREL_SEAT = (368, 84)
RECOIL_SPRING_SEAT = (430, 127)
MUZZLE = (648.2, 84)
HAMMER_SEAT = (177.2, 134.0)       # Hummer_pin center
HAMMER_SPRING_SEAT = (158, 249)    # Inside backstrap mainspring tunnel
GRIP_SAFETY_SEAT = (150.3, 148.8)  # Safety_lock shaft pivot
TRIGGER_SEAT = (266, 186)
GRIP_SEAT = (206, 257)
MAGWELL = (255, 144)

EJECTION_PORT = (365, 74)
# Top-left of the unrotated 29x76 .45 ACP bullet quad so the rotated horizontal 76x29 round sits
# centered at (355, 84) in the chamber and (267.2, 119.7) at the top of the magazine.
CHAMBER_ROUND = (340.5, 46)
MAGAZINE_ROUND = (252.7, 81.7)
# The .45 round as the frame draws it (GraphWeapons_M1911.xml ammunition), and its places in the leaning single column: the first at the
# feed lips, each next one 28.9 px lower and 9.66 px farther back.
ROUND_STACK = dict(draw_size=(29, 76), rotation=90, source_rect=(115, 91, 26, 66))


def column(rounds):
    x, y = 267.2, 119.7
    return dict(single=True, top_center=(x, y), bottom_center=(x - 9.66 * (rounds - 1), y + 28.9 * (rounds - 1)))


FIRING_HAND = (215, 214)


PARTS = [
    # ---- receiver / frame (root)
    dict(
        defName="HDG_M1911_Frame",
        slot="receiver",
        required=True,
        massKg=0.31,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 frame",
        description="Forged blued steel frame of the Ironfang M1911 service pistol, with arched mainspring housing, lanyard loop, slide stop, thumb safety, and sear assembly.",
        layers=[
            L("g_m1911_safety", "safety"),
            L("g_m1911_slide_stop", "slide_stop"),
            L("g_m1911_trigger_group", "trigger_group"),
            L("g_m1911_receiver", "receiver"),
        ],
        sockets=[
            S("m1911_slide", SLIDE_SEAT),
            S("m1911_barrel", BARREL_SEAT),
            S("m1911_recoil_spring", RECOIL_SPRING_SEAT),
            S("m1911_hammer", HAMMER_SEAT),
            S("m1911_hammer_spring", HAMMER_SPRING_SEAT),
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

    # ---- slide (rides above frame rails; near wall above frame, far wall behind barrel)
    dict(
        defName="HDG_M1911_Slide",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.32,
        blowback=True,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 slide",
        description="Blued steel pistol slide riding above the frame rails, with fixed GI iron sights, barrel bushing, firing pin assembly, and right-side ejection port.",
        layers=[
            L("g_m1911_slide_inner", "slide_inner", "BoltCarrier"),
            L("g_m1911_slide", "slide_lower", "BoltCarrier", sourceRect=(0, 72, 489, 26)),
            L("g_m1911_slide", "slide", "BoltCarrier", sourceRect=(0, 0, 489, 72)),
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
            L("g_m1911_barrel", "barrel", "TiltingBarrel", (630, 84), swing=-1.6, travel=3),
        ],
        parents=[P("m1911_barrel", BARREL_SEAT, True)],
        sockets=[S("m1911_muzzle", MUZZLE)],
        muzzle=MUZZLE,
        internalStats=dict(mechanicalPrecision=1.0, momentOfInertia=0.001),
    ),

    # ---- recoil spring (slide return spring + guide rod; compresses with slide travel)
    dict(
        defName="HDG_M1911_RecoilSpring",
        slot="recoil_spring",
        required=True,
        massKg=0.03,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 recoil spring",
        description="Helical steel recoil spring and GI guide rod seated under the barrel, compressing inside the slide tunnel to return the slide to battery.",
        layers=[
            L("g_m1911_recoil_guide", "recoil_guide"),
            L("g_m1911_recoil_spring", "recoil_spring", "Spring"),
        ],
        parents=[P("m1911_recoil_spring", RECOIL_SPRING_SEAT, True)],
        internalStats=dict(operatingReliability=0.001),
    ),

    # ---- hammer (clean spur hammer alone, separated from strut; pivots on Hummer_pin)
    dict(
        defName="HDG_M1911_Hammer",
        slot="hammer",
        required=True,
        massKg=0.02,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 spur hammer",
        description="External spur hammer that cocks as the slide cycles and falls to strike the firing pin.",
        layers=[
            L("g_m1911_hammer", "hammer", "Hammer", HAMMER_SEAT, swing=55),
        ],
        parents=[P("m1911_hammer", HAMMER_SEAT, True)],
        internalStats=dict(operatingReliability=0.001),
    ),

    # ---- hammer spring (mainspring + cap + hammer strut)
    dict(
        defName="HDG_M1911_HammerSpring",
        slot="hammer_spring",
        required=True,
        massKg=0.02,
        requiredResearch=["HelodSamiAutomaticPistol"],
        label="M1911 hammer spring",
        description="Mainspring, cap, and hammer strut housed in the backstrap to drive the hammer forward.",
        layers=[
            L("g_m1911_hammer_spring", "hammer_spring"),
        ],
        parents=[P("m1911_hammer_spring", HAMMER_SPRING_SEAT, True)],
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

    # ---- trigger (straight-pull horizontal linear travel 8 px rearward, no rotation)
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
            L("g_m1911_magazine", "magazine"),
        ],
        magazineStackSpec=column(7),
        parents=[P("m1911_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        internalStats=dict(aimSpeed=-0.325),
    ),
]
DEFAULT = [p["defName"] for p in PARTS]

# The pistol has been rebuilt by gunsmiths for target matches since before the second war, and every part is still sold.
MID, HIGH = ["HelodMidAutomaticRifle"], ["HelodHighAutomaticRifle"]
_layers = {p["defName"]: p["layers"] for p in PARTS}
_barrel = dict(motion="TiltingBarrel", pivot=(630, 84), swing=-1.6, travel=3)
THREAD = (676, 84)
# Middle slot of the rail under the M45A1's dust cover.
RAIL_SEAT = (495, 162)
PARTS += [
    variant(PARTS, "HDG_M1911_Slide", "HDG_M1911_Slide_Target", massKg=0.335, requiredResearch=MID,
            layers=_layers["HDG_M1911_Slide"] + [L("g_m1911_slide_target", "slide_sights", "BoltCarrier")],
            internalStats=dict(operatingReliability=0.002, momentOfInertia=0.003, aimSpeed=-0.75, mechanicalPrecision=2.0, aimStability=0.5),
            label="M1911 target slide",
            description="Slide fitted to the frame by hand until it no longer rattles. The rear sight moves by clicks, the front blade is tall and square, and a second set of grooves near the muzzle gives the hand somewhere to pull."),
    variant(PARTS, "HDG_M1911_Barrel", "HDG_M1911_Barrel_Match", massKg=0.125, requiredResearch=MID,
            internalStats=dict(mechanicalPrecision=4.0, momentOfInertia=0.001), label="M1911 5-inch match barrel",
            description="Barrel left slightly oversize at the hood and lugs, then filed to one particular slide. It locks up in the same place after every shot, which matters more to a pistol's grouping than the rifling does."),
    variant(PARTS, "HDG_M1911_Barrel", "HDG_M1911_Barrel_Threaded", massKg=0.14, barrelLengthInches=5.6, requiredResearch=HIGH, muzzle=THREAD,
            layers=_layers["HDG_M1911_Barrel"] + [L("g_m1911_barrel_thread", "barrel_thread", **_barrel)],
            sockets=[S("m1911_muzzle_thread", MUZZLE)],
            internalStats=dict(mechanicalPrecision=3.0, momentOfInertia=0.0013, aimSpeed=-0.2, lengthExtensionMeters=0.012),
            label="M1911 threaded barrel",
            description="Match barrel long enough to stand clear of the slide, with a thread cut into the last half inch for a compensator."),
    dict(
        defName="HDG_M1911_Compensator", slot="muzzle", massKg=0.08, requiredResearch=HIGH, label="M1911 compensator",
        description="Steel block screwed to the barrel, with two slots cut through its top. Gas leaving upward presses the muzzle down for the next shot. The added weight slows the barrel as it unlocks, so weak loads may not cycle the slide.",
        layers=[L("g_m1911_compensator", "compensator", **_barrel)], parents=[P("m1911_muzzle_thread", MUZZLE, True)], muzzle=(712, 84),
        muzzleDevice=dict(flashSuppression=0.1, coneSpread=9, blastGainDb=2, jets=[(90, 0.7)]),
        internalStats=dict(muzzleRise=-1.0, recoilImpulse=-0.2, aimSpeed=-0.8, momentOfInertia=0.002, lengthExtensionMeters=0.015)),
    variant(PARTS, "HDG_M1911_RecoilSpring", "HDG_M1911_RecoilSpring_Heavy", massKg=0.032, requiredResearch=MID,
            internalStats=dict(operatingReliability=0.002, recoilImpulse=-0.1), label="M1911 heavy recoil spring",
            description="Spring wound from thicker wire than the factory one. It slows the slide before it strikes the frame, which spares the steel when the pistol is fed hot loads."),
    variant(PARTS, "HDG_M1911_Hammer", "HDG_M1911_Hammer_Ring", massKg=0.015, requiredResearch=MID,
            layers=[L("g_m1911_hammer_ring", "hammer", "Hammer", HAMMER_SEAT, swing=55)],
            internalStats=dict(operatingReliability=0.001, mechanicalPrecision=0.5), label="M1911 ring hammer",
            description="Hammer with a ring in place of the long spur. It weighs less, falls sooner after the trigger breaks, and no longer catches the web of the hand or the lining of a coat."),
    variant(PARTS, "HDG_M1911_GripSafety", "HDG_M1911_GripSafety_Beavertail", massKg=0.03, requiredResearch=MID,
            layers=_layers["HDG_M1911_GripSafety"] + [L("g_m1911_beavertail", "beavertail", "GripSafety", GRIP_SAFETY_SEAT, swing=-9)],
            internalStats=dict(operatingReliability=0.001, muzzleRise=-0.2, aimSpeed=0.4), label="M1911 beavertail grip safety",
            description="Grip safety with a wide upswept tail. The hand can sit higher behind the bore without being bitten by the hammer, and the recoil is spread across more of the palm."),
    variant(PARTS, "HDG_M1911_Trigger", "HDG_M1911_Trigger_Match", massKg=0.02, requiredResearch=MID,
            layers=[L("g_m1911_trigger_match", "trigger", "Trigger", travel=8)],
            internalStats=dict(aimStability=1.5, operatingReliability=0.001), label="M1911 aluminum match trigger",
            description="Long aluminum trigger with a small screw that stops it the moment the sear lets go. Being light, it does not drift back under its own weight when the slide slams shut."),
    variant(PARTS, "HDG_M1911_Grips_Walnut", "HDG_M1911_Grips_Rubber", massKg=0.11, requiredResearch=["HelodLowAutomaticRifle"],
            layers=[L("g_m1911_grips_rubber", "grips")], internalStats=dict(aimSpeed=2.0, aimStability=4.0), label="M1911 rubber grips",
            description="Soft black rubber panels over a steel core. They stick to a sweating hand and dull the sting of recoil, and they stick to a shirt just as well."),
    variant(PARTS, "HDG_M1911_Grips_Walnut", "HDG_M1911_Grips_G10", massKg=0.08, requiredResearch=HIGH,
            layers=[L("g_m1911_grips_g10", "grips")], internalStats=dict(aimSpeed=2.7, aimStability=3.5), label="M1911 G10 grips",
            description="Thin panels cut from glass cloth pressed in epoxy, with a coarse surface. Oil, sweat and cold do nothing to them, and the slimmer grip suits a smaller hand."),
    variant(PARTS, "HDG_M1911_Magazine_7", "HDG_M1911_Magazine_8", massKg=0.17, capacity=8, magazineStackSpec=column(8), requiredResearch=MID,
            layers=_layers["HDG_M1911_Magazine_7"] + [L("g_m1911_magazine_pad", "magazine_pad")], internalStats=dict(aimSpeed=-0.4),
            label="8-round M1911 magazine",
            description="Magazine with a thinner follower and a stiffer spring, which leaves room for an eighth round. The rubber pad under it lets the palm drive it home and takes the blow when it falls."),
    # The marines' rebuild: frame and slide in tan, with everything the older pistol needed a gunsmith for.
    variant(PARTS, "HDG_M1911_Frame", "HDG_M1911_Frame_M45A1", massKg=0.33, requiredResearch=HIGH,
            layers=[L("g_m1911_slide_stop", "slide_stop"), L("g_m1911_receiver_m45", "receiver")],
            sockets=PARTS[0]["sockets"] + [S("picatinny_handguard_bottom", RAIL_SEAT, stepPixels=24, minStep=-1, maxStep=1, railTrack="hg_bottom", trackOriginStep=0)],
            internalStats=dict(aimStability=1.5), label="M45A1 frame",
            description="Tan stainless steel frame with an accessory rail under the dust cover. The flat mainspring housing and two-sided thumb safety are part of it, and its back is cut higher for a beavertail grip safety."),
    variant(PARTS, "HDG_M1911_GripSafety", "HDG_M1911_GripSafety_M45A1", massKg=0.03, requiredResearch=HIGH,
            layers=[L("g_m1911_grip_safety_m45", "grip_safety", "GripSafety", GRIP_SAFETY_SEAT, swing=-7)],
            internalStats=dict(operatingReliability=0.001, muzzleRise=-0.25, aimSpeed=0.4), label="M45A1 grip safety",
            description="Tan beavertail grip safety with a raised pad at its lower end. The pad makes sure that the palm presses it in even when the hand rides high on the frame."),
    variant(PARTS, "HDG_M1911_Slide", "HDG_M1911_Slide_M45A1", massKg=0.33, requiredResearch=HIGH,
            layers=[L("g_m1911_slide_inner", "slide_inner", "BoltCarrier"),
                    L("g_m1911_slide_m45", "slide_lower", "BoltCarrier", sourceRect=(0, 65, 491, 30)),
                    L("g_m1911_slide_m45", "slide", "BoltCarrier", sourceRect=(0, 0, 491, 65)),
                    L("g_m1911_sights_novak", "slide_sights", "BoltCarrier")],
            internalStats=dict(operatingReliability=0.003, momentOfInertia=0.003, aimSpeed=-0.5, mechanicalPrecision=1.0, aimStability=0.5), label="M45A1 slide",
            description="Tan slide with slanted grooves at both ends and Novak sights. The rear sight is ramped so that it does not snag on a holster, and three pale dots line up in poor light."),
    variant(PARTS, "HDG_M1911_Grips_Walnut", "HDG_M1911_Grips_Pachmayr", massKg=0.13, requiredResearch=["HelodLowAutomaticRifle"],
            layers=[L("g_m1911_grips_pachmayr", "grips")], internalStats=dict(aimSpeed=1.8, aimStability=4.6), label="Pachmayr grips",
            description="Wood panels joined by black rubber that wraps around the front of the grip, with ridges between the fingers. The hand always lands in the same place, if it is the right size."),
    variant(PARTS, "HDG_M1911_Magazine_7", "HDG_M1911_Magazine_11", massKg=0.24, capacity=11, magazineStackSpec=column(11), requiredResearch=MID,
            layers=[L("g_m1911_magazine_11", "magazine")],
            internalStats=dict(aimSpeed=-0.9, momentOfInertia=0.001), label="11-round M1911 magazine",
            description="Long steel magazine that stands well out of the grip. It holds four rounds more than the one the pistol came with, and makes it awkward to carry in a holster."),
]


def compose_icon(manifest_parts, canvas_px):
    """Compose the 1024x1024 item icon HDG_M1911_Assembled.png matching GraphWeaponImage scale (0.4 px/canvas px)."""
    cw, ch = canvas_px
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    items = []
    for part in PARTS:
        for lay in part["layers"] if part["defName"] in DEFAULT else ():
            items.append((LAYER[lay["role"]], manifest_parts[lay["key"]], lay.get("sourceRect")))
    items.sort(key=lambda t: t[0])
    for _, mp, sr in items:
        im = Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA")
        ox, oy = int(round(mp["x"])), int(round(mp["y"]))
        if sr:
            im = im.crop((sr[0], sr[1], sr[0] + sr[2], sr[1] + sr[3]))
            ox += sr[0]
            oy += sr[1]
        img.alpha_composite(im, (ox, oy))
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
        round_stack=ROUND_STACK,
    )
    compose_icon(man["parts"], man["canvas_px"])
    # Remove unused extracted PNGs (chamber_round is drawn dynamically).
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used.add("HDG_M1911_Assembled.png")
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular M1911 parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
