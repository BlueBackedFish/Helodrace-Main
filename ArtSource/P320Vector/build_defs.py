"""Write the modular Sig Sauer P320 RXP Compact graph part Defs from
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
# Slide near wall sits above the grip module and barrel; slide_inner sits behind the barrel so
# the chamber hood is visible through the closed ejection port.
LAYER = {
    "grip_inner": 1,
    "follower": 2,
    "magazine_rounds": 3,
    "magazine": 4,
    "recoil_spring": 5,
    "fcu": 6,
    "trigger": 7,
    "slide_inner": 8,
    "barrel": 9,
    "slide": 9.5,
    "grip": 10,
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
OPTIC_SEAT = (239, 122)

EJECTION_PORT = (344, 134)
# Top-left of unrotated 24x71 9x19mm bullet quad so rotated horizontal 71x24 round sits
# centered at (330, 145) in the chamber and (236, 188) at the top of the magazine.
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
        massKg=0.14,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 Fire Control Unit",
        description="Serialized stainless-steel P320 Fire Control Unit (FCU) housing the striker sear assembly, frame rails, and ambidextrous slide catch lever.",
        layers=[
            L("g_p320_fcu", "fcu"),
            L("g_p320_slide_catch", "slide_catch"),
        ],
        sockets=[
            S("p320_grip_module", GRIP_SEAT),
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

    # ---- polymer Compact grip module with 3-slot Picatinny rail, takedown lever & mag catch
    dict(
        defName="HDG_P320_GripModule",
        slot="pistol_grip",
        required=True,
        massKg=0.16,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 Compact grip module",
        description="Textured polymer P320 Compact grip module with integrated 3-slot Picatinny accessory rail, reversible magazine catch, and takedown lever.",
        layers=[
            L("g_p320_grip_inner", "grip_inner"),
            L("g_p320_grip", "grip"),
        ],
        parents=[P("p320_grip_module", GRIP_SEAT, True)],
        internalStats=dict(aimStability=1.5),
    ),

    # ---- Nitron stainless-steel Compact slide with X-RAY3 suppressor-height iron sights & optic cut
    dict(
        defName="HDG_P320_Slide",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.31,
        blowback=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 RXP Compact slide",
        description="Nitron-finished stainless steel P320 Compact slide with front and rear serrations, X-RAY3 suppressor-height iron sights, striker assembly, and factory ROMEO1PRO optic cut.",
        layers=[
            L("g_p320_slide_inner", "slide_inner", "BoltCarrier"),
            L("g_p320_slide", "slide", "BoltCarrier"),
        ],
        parents=[P("p320_slide", SLIDE_SEAT, True)],
        sockets=[
            S("p320_optic", OPTIC_SEAT),
        ],
        sight="IronFront",
        ironPair=True,
        internalStats=dict(operatingReliability=0.003, momentOfInertia=0.002, aimSpeed=-0.5),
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
            L("g_p320_barrel", "barrel"),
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
            L("g_p320_recoil_spring", "recoil_spring", "RecoilSpring"),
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
