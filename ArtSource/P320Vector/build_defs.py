"""Write the modular Sig Sauer P320 RXP Compact graph part Defs (16 separate parts) from
Textures/Weapons/ModularGraph/P320/manifest.json.

Usage:
    python -I ArtSource/P320Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_P320.xml")
TEX = "Weapons/ModularGraph/P320/"
TEX_DIR = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "P320")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "P320"

# Draw order on the 640x490 P320 RXP Compact canvas (higher layers cover lower ones).
# Slide sits above barrel (9) and BELOW polymer grip module (10) so the front lower recoil lug
# tucks cleanly inside the grip module's dust cover.
LAYER = {
    "grip_inner": 1,
    "follower": 2,
    "magazine_rounds": 3,
    "magazine": 4,
    "recoil_spring": 5,
    "fcu": 6,
    "trigger": 7,
    "slide_inner": 8,
    "striker": 8.5,
    "barrel": 9,
    "slide": 9.5,
    "extractor": 9.7,
    "front_sight": 9.8,
    "rear_sight": 9.8,
    "grip": 10,
    "takedown_lever": 10.5,
    "mag_catch": 10.6,
    "slide_catch": 11,
    "optic_cover": 12,
    "optic": 13,
}

# Socket points on the shared 640x490 canvas (BORE_Y = 145, scale = 24.04592 px/cm).
SLIDE_SEAT = (336, 172)
BARREL_SEAT = (380, 145)
RECOIL_SPRING_SEAT = (446, 188)
MUZZLE = (537.9, 145)
TRIGGER_SEAT = (315.6, 207.8)
GRIP_SEAT = (250, 265)
MAGWELL = (226, 205)
SLIDE_CATCH_SEAT = (284, 186)
TAKEDOWN_SEAT = (347, 190)
MAG_CATCH_SEAT = (254, 273)
STRIKER_SEAT = (218, 148)
EXTRACTOR_SEAT = (228, 142)
FRONT_SIGHT_SEAT = (514, 118)
REAR_SIGHT_SEAT = (169, 118)
OPTIC_SEAT = (239, 122)
BOTTOM_RAIL_SEAT = (468, 224)

EJECTION_PORT = (344, 134)
CHAMBER_ROUND = (318, 109.5)
MAGAZINE_ROUND = (224, 152.5)
FIRING_HAND = (206, 260)

ROUND_STACK = dict(
    draw_size=(24, 71),
    rotation=90,
    source_rect=(118, 99, 20, 58),
)


PARTS = [
    # ---- serialized stainless-steel Fire Control Unit (FCU) — the true P320 receiver
    dict(
        defName="HDG_P320_FCU",
        slot="receiver",
        required=True,
        massKg=0.12,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 Fire Control Unit",
        description="Serialized stainless-steel P320 Fire Control Unit (FCU) housing the striker sear assembly and precision frame rails.",
        layers=[
            L("g_p320_fcu", "fcu"),
        ],
        sockets=[
            S("p320_grip_module", GRIP_SEAT),
            S("p320_slide_catch", SLIDE_CATCH_SEAT),
            S("p320_slide", SLIDE_SEAT),
            S("p320_barrel", BARREL_SEAT),
            S("p320_recoil_spring", RECOIL_SPRING_SEAT),
            S("p320_trigger", TRIGGER_SEAT),
            S("p320_magwell", MAGWELL),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        firingHand=FIRING_HAND,
        internalStats=dict(aimStability=1.0),
    ),

    # ---- ambidextrous slide catch lever (mounted on FCU)
    dict(
        defName="HDG_P320_SlideCatch",
        slot="slide_catch",
        required=False,
        massKg=0.02,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 ambidextrous slide catch",
        description="Low-profile ambidextrous steel slide catch lever pinned to the Fire Control Unit, locking the slide open on an empty magazine.",
        layers=[
            L("g_p320_slide_catch", "slide_catch"),
        ],
        parents=[P("p320_slide_catch", SLIDE_CATCH_SEAT, True)],
        internalStats=dict(operatingReliability=0.001),
    ),

    # ---- polymer Compact grip module with 3-slot Picatinny accessory rail
    dict(
        defName="HDG_P320_GripModule",
        slot="pistol_grip",
        required=True,
        massKg=0.14,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 Compact grip module",
        description="Textured polymer P320 Compact grip module with an integrated 3-slot underbarrel Picatinny rail, accepting the drop-in Fire Control Unit.",
        layers=[
            L("g_p320_grip_inner", "grip_inner"),
            L("g_p320_grip", "grip"),
        ],
        parents=[P("p320_grip_module", GRIP_SEAT, True)],
        sockets=[
            S("p320_takedown_lever", TAKEDOWN_SEAT),
            S("p320_mag_catch", MAG_CATCH_SEAT),
            S("picatinny_handguard_bottom", BOTTOM_RAIL_SEAT, stepPixels=24, minStep=-1, maxStep=1,
              railTrack="hg_bottom", trackOriginStep=0),
        ],
        internalStats=dict(aimStability=1.5),
    ),

    # ---- rotating takedown lever
    dict(
        defName="HDG_P320_TakedownLever",
        slot="takedown_lever",
        required=True,
        massKg=0.02,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 takedown lever",
        description="Rotating steel takedown lever locking the Fire Control Unit and barrel cam lug into the polymer grip module for tool-free field stripping.",
        layers=[
            L("g_p320_takedown_lever", "takedown_lever"),
        ],
        parents=[P("p320_takedown_lever", TAKEDOWN_SEAT, True)],
    ),

    # ---- reversible magazine catch & stop
    dict(
        defName="HDG_P320_MagCatch",
        slot="mag_catch",
        required=True,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 magazine catch",
        description="Reversible triangular magazine release button and spring stop seated in the Compact grip module.",
        layers=[
            L("g_p320_mag_catch", "mag_catch"),
        ],
        parents=[P("p320_mag_catch", MAG_CATCH_SEAT, True)],
    ),

    # ---- Nitron stainless-steel Compact slide with front/rear angled serrations & optic cut
    dict(
        defName="HDG_P320_Slide",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.27,
        blowback=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 RXP Compact slide",
        description="Nitron-finished stainless steel P320 Compact slide machined with wide angled front and rear cocking serrations, dovetail sight cuts, and a factory ROMEO1PRO optic cut.",
        layers=[
            L("g_p320_slide_inner", "slide_inner", "BoltCarrier"),
            L("g_p320_slide", "slide", "BoltCarrier"),
        ],
        parents=[P("p320_slide", SLIDE_SEAT, True)],
        sockets=[
            S("p320_striker", STRIKER_SEAT),
            S("p320_extractor", EXTRACTOR_SEAT),
            S("p320_front_sight", FRONT_SIGHT_SEAT),
            S("p320_rear_sight", REAR_SIGHT_SEAT),
            S("p320_optic", OPTIC_SEAT),
        ],
        internalStats=dict(operatingReliability=0.003, momentOfInertia=0.002, aimSpeed=-0.5),
    ),

    # ---- striker & rear slide cover plate assembly (rides inside slide!)
    dict(
        defName="HDG_P320_Striker",
        slot="firing_pin",
        required=True,
        massKg=0.02,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 striker assembly",
        description="Spring-loaded stainless striker firing pin and removable rear slide backplate retained inside the P320 slide.",
        layers=[
            L("g_p320_striker", "striker", "BoltCarrier"),
        ],
        parents=[P("p320_striker", STRIKER_SEAT, True)],
        internalStats=dict(operatingReliability=0.002),
    ),

    # ---- external extractor & spring guide (rides on slide!)
    dict(
        defName="HDG_P320_Extractor",
        slot="extractor",
        required=True,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 extractor assembly",
        description="External pivoting steel extractor claw and coil spring guide seated in the right wall of the P320 slide.",
        layers=[
            L("g_p320_extractor", "extractor", "BoltCarrier"),
        ],
        parents=[P("p320_extractor", EXTRACTOR_SEAT, True)],
        internalStats=dict(operatingReliability=0.002),
    ),

    # ---- X-RAY3 suppressor-height front iron sight (rides on slide!)
    dict(
        defName="HDG_P320_FrontSight",
        slot="front_sight",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="X-RAY3 suppressor-height front sight",
        description="High-visibility dovetail steel front blade with bright white aiming dot, tall enough to co-witness through a slide-mounted reflex optic.",
        layers=[
            L("g_p320_front_sight", "front_sight", "BoltCarrier"),
        ],
        parents=[P("p320_front_sight", FRONT_SIGHT_SEAT, True)],
        sight="IronFront",
    ),

    # ---- X-RAY3 suppressor-height rear iron sight (rides on slide!)
    dict(
        defName="HDG_P320_RearSight",
        slot="rear_sight",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="X-RAY3 suppressor-height rear sight",
        description="Steel dovetail rear notch sight with dual white reference dots, co-witnessing with the ROMEO1PRO reflex sight.",
        layers=[
            L("g_p320_rear_sight", "rear_sight", "BoltCarrier"),
        ],
        parents=[P("p320_rear_sight", REAR_SIGHT_SEAT, True)],
        sight="IronRear",
    ),

    # ---- 3.9-inch 9x19mm carbon-steel barrel
    dict(
        defName="HDG_P320_Barrel",
        slot="barrel",
        required=True,
        massKg=0.11,
        barrelLengthInches=3.9,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 3.9-inch barrel",
        description="Compact 3.9-inch 9x19mm carbon-steel barrel with Nitron finish and Browning tilting lockup hood.",
        layers=[
            L("g_p320_barrel", "barrel", "TiltingBarrel", (520, 145), swing=-2.0, travel=3),
        ],
        parents=[P("p320_barrel", BARREL_SEAT, True)],
        sockets=[S("p320_muzzle", MUZZLE)],
        muzzle=MUZZLE,
        internalStats=dict(mechanicalPrecision=1.5, momentOfInertia=0.001),
    ),

    # ---- recoil spring & guide rod assembly
    dict(
        defName="HDG_P320_RecoilSpring",
        slot="recoil_spring",
        required=True,
        massKg=0.03,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 recoil spring assembly",
        description="Captive steel recoil guide rod and flat-wire return spring seated beneath the P320 Compact barrel.",
        layers=[
            L("g_p320_recoil_spring", "recoil_spring", "Spring"),
        ],
        parents=[P("p320_recoil_spring", RECOIL_SPRING_SEAT, True)],
    ),

    # ---- curved striker trigger
    dict(
        defName="HDG_P320_Trigger",
        slot="trigger_group",
        required=True,
        massKg=0.02,
        burst=1,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 striker trigger",
        description="Standard curved P320 striker-fired trigger with crisp break and short tactile reset.",
        layers=[
            L("g_p320_trigger", "trigger", "Trigger", TRIGGER_SEAT),
        ],
        parents=[P("p320_trigger", TRIGGER_SEAT, True)],
    ),

    # ---- 15-round 9x19mm double-stack steel magazine
    dict(
        defName="HDG_P320_Mag15",
        slot="magazine",
        required=False,
        massKg=0.09,
        capacity=15,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="15-round P320 Compact magazine",
        description="Flush-fitting 15-round double-stack 9x19mm steel magazine with polymer basepad for the P320 Compact.",
        layers=[
            L("g_p320_follower", "follower"),
            L("g_p320_magazine", "magazine"),
        ],
        parents=[P("p320_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        magazineStackSpec=dict(
            top_center=(236, 188),
            bottom_center=(192, 384),
            angle=-5.0,
        ),
        internalStats=dict(momentOfInertia=0.001),
    ),

    # ---- ROMEO1PRO 1x30mm slide-mounted reflex sight (moves with slide!)
    dict(
        defName="HDG_P320_ROMEO1PRO",
        slot="optic",
        required=False,
        massKg=0.03,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="ROMEO1PRO reflex sight",
        description="Ruggedized aircraft-aluminum miniature reflex sight mounted directly to the P320 RXP slide cut, co-witnessing with X-RAY3 suppressor-height iron sights.",
        layers=[
            L("g_p320_optic", "optic", "BoltCarrier"),
        ],
        parents=[P("p320_optic", OPTIC_SEAT, True)],
        sight="Reflex",
        internalStats=dict(aimSpeed=7.5, mechanicalPrecision=5.0, identificationDistanceMeters=45),
    ),

    # ---- factory optic-cut cover plate (optional replacement when running iron sights only)
    dict(
        defName="HDG_P320_OpticCover",
        slot="optic",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 slide optic cover plate",
        description="Flush steel filler plate that covers the P320 RXP slide optic cut when running iron sights alone.",
        layers=[
            L("g_p320_optic_cover", "optic_cover", "BoltCarrier"),
        ],
        parents=[P("p320_optic", OPTIC_SEAT, True)],
    ),
]


def compose_icon(manifest_parts: dict, canvas_px: list) -> None:
    """Compose the 1024x1024 item icon HDG_P320_Assembled.png matching GraphWeaponImage scale."""
    cw, ch = canvas_px
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    items = []
    for part in PARTS:
        if part["defName"] == "HDG_P320_OpticCover":
            continue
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
        out_png = os.path.join(TEX_DIR, "HDG_P320_Assembled.png")
        icon.save(out_png, optimize=True)
        print(f"wrote {out_png} (1024x1024, scale={scale:.4f}, body={gun.width}x{gun.height})")


def main() -> None:
    with open(MANIFEST, encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(
        PARTS,
        man["parts"],
        out=OUT,
        tex=TEX,
        family=FAMILY,
        layer_order=LAYER,
        generator="ArtSource/P320Vector/build_defs.py",
        round_stack=ROUND_STACK,
    )
    compose_icon(man["parts"], man["canvas_px"])
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used.add("HDG_P320_Assembled.png")
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular P320 parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
