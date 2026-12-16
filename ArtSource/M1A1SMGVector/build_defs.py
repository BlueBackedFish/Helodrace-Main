"""Write the M1A1 Harrington graph part Defs from Textures/Weapons/ModularGraph/M1A1SMG/manifest.json.

Image offsets and sizes come from the extraction manifest so the Defs stay in step with the
vector source (build_svg.py). Sockets, links, draw layers, the magazine stack and part stats are
declared below. Canvas: 2200 x 820, 24.04592 px/cm, bore at y 220.

Usage:
    python -I ArtSource/M1A1SMGVector/build_defs.py
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))
sys.path.insert(0, HERE)

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from build_svg import LOOPS, LOOP_W, SPAN_KRA, BORE_KRA_Y  # noqa: E402

OUT = os.path.join(REPO, "Defs", "GreatWar", "ModularGraph", "GraphParts_M1A1SMG.xml")
TEX = "Weapons/ModularGraph/M1A1SMG/"
MANIFEST = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "M1A1SMG", "manifest.json")
FAMILY = "M1A1SMG"
RESEARCH = ["HelodBasicModernRifle"]

# .45 ACP round: the vertical 256 px bullet art (bullet box 115,91,26,66) turned 90 degrees; 74 px is
# 3.1 cm, the cartridge's 3.24 cm overall length at 96 %, so a round fits across the 98 px magazine.
ROUND_DRAW_SIZE = (29, 74)
ROUND_ROTATION = 90
ROUND_SOURCE_RECT = (115, 91, 26, 66)

# Draw order, bottom first: the legacy layer order (build_svg.PARTS).
LAYER = {
    "trigger": 1,
    "barrel": 2,
    "magazine": 3,
    "receiver_inner": 4,
    "bolt": 5,
    "receiver": 6,
    "frame": 7,
    "cocking_knob": 8,
    "sling_base": 9,
    "sling_loop": 9.1,
    "stock": 10,
    "grip": 11,
    "forend": 12,
}

# Socket points on the canvas (pixels).
BARREL_SEAT = (1371, 220)      # barrel shoulder at the receiver front
BOLT_CHANNEL = (1200, 220)
FRAME_SEAT = (900, 281)        # frame rails under the receiver
MAGWELL = (1207, 250)
FOREND_SEAT = (1384, 260)
STOCK_SEAT = (604, 300)        # stock tang at the frame's rear
GRIP_SEAT = (930, 334)

EJECTION_PORT = (1240, 205)
# Top-left of the unrotated 29 x 74 round so the turned round lies in the chamber ahead of the closed
# bolt face (x 1311): centre (1348, 220).
CHAMBER_ROUND = (1333.5, 183)
MUZZLE = (2055, 220)
TRIGGER_PIVOT = (1062, 340)


def loop_pivot(name):
    """Canvas centre of a sling loop's pin (build_svg draws the loop round it)."""
    k = (MUZZLE[0] - 100) / (SPAN_KRA[1] - SPAN_KRA[0])
    x, y = LOOPS[name]
    return (round(100 + (x - SPAN_KRA[0]) * k, 1), round(220 + (y - BORE_KRA_Y) * k, 1))


PARTS = [
    dict(
        defName="HDG_M1A1SMG_Receiver",
        slot="receiver",
        required=True,
        massKg=1.35,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington receiver",
        description="Milled steel receiver of the M1A1 Harrington, cut with the side cocking slot and the ejection port and topped by a fixed L-shaped rear sight.",
        layers=[L("g_m1a1smg_receiver_inner", "receiver_inner"), L("g_m1a1smg_receiver", "receiver")],
        sockets=[
            S("m1a1smg_barrel", BARREL_SEAT),
            S("m1a1smg_bolt", BOLT_CHANNEL),
            S("m1a1smg_frame", FRAME_SEAT),
            S("m1a1smg_magwell", MAGWELL),
            S("m1a1smg_forend", FOREND_SEAT),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        sight="IronRear",
    ),
    dict(
        defName="HDG_M1A1SMG_Bolt",
        slot="bolt",
        required=True,
        massKg=0.45,
        blowback=True,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington bolt",
        description="Heavy steel blowback bolt with a fixed firing pin, worked by the round cocking knob on its right side.",
        layers=[L("g_m1a1smg_bolt", "bolt", "BoltCarrier"), L("g_m1a1smg_cocking_knob", "cocking_knob", "BoltCarrier")],
        parents=[P("m1a1smg_bolt", BOLT_CHANNEL, True)],
    ),
    dict(
        defName="HDG_M1A1SMG_Frame",
        slot="trigger_group",
        required=True,
        massKg=0.55,
        burst=0,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington trigger frame",
        description="Lower frame holding the trigger, sear, fire selector and safety lever. The buttstock and the pistol grip fit onto it.",
        layers=[L("g_m1a1smg_frame", "frame"), L("g_m1a1smg_trigger", "trigger", "Trigger", TRIGGER_PIVOT)],
        parents=[P("m1a1smg_frame", FRAME_SEAT, True)],
        sockets=[S("m1a1smg_stock", STOCK_SEAT), S("m1a1smg_grip", GRIP_SEAT)],
        internalStats=dict(aimStability=0.5),
    ),
    dict(
        defName="HDG_M1A1SMG_Barrel_105",
        slot="barrel",
        required=True,
        massKg=0.75,
        barrelLengthInches=10.5,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington 10.5-inch barrel",
        description="Plain 10.5-inch .45 caliber barrel with a protected blade front sight at the muzzle.",
        layers=[L("g_m1a1smg_barrel", "barrel")],
        parents=[P("m1a1smg_barrel", BARREL_SEAT, True)],
        muzzle=MUZZLE,
        sight="IronFront",
        internalStats=dict(
            mechanicalPrecision=2.0, aimSpeed=-0.5, momentOfInertia=0.006,
            massPositionMeters=0.2, lengthExtensionMeters=0.27,
        ),
    ),
    dict(
        defName="HDG_M1A1SMG_Magazine_30",
        slot="magazine",
        massKg=0.3,
        capacity=30,
        requiredResearch=RESEARCH,
        label="30-round M1A1 Harrington magazine",
        description="Double-column steel box magazine for thirty .45 caliber pistol cartridges.",
        layers=[L("g_m1a1smg_magazine", "magazine")],
        parents=[P("m1a1smg_magwell", MAGWELL, True)],
        magazineRound=(1192.5, 214),
        # Straight double column in the 98 px body, rounds level and square to its walls.
        magazineStackSpec=dict(top_center=(1207, 258), bottom_center=(1210, 690), angle=0.0),
        internalStats=dict(aimSpeed=-0.4, momentOfInertia=0.002, massPositionMeters=0.02),
    ),
    dict(
        defName="HDG_M1A1SMG_Stock",
        slot="stock",
        massKg=0.75,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington buttstock",
        description="Walnut buttstock with a steel buttplate and the rear sling swivel, fastened to the trigger frame.",
        layers=[
            L("g_m1a1smg_sling_base_rear", "sling_base"),
            L("g_m1a1smg_sling_loop_rear", "sling_loop", "SlingSwivel", loop_pivot("rear")),
            L("g_m1a1smg_stock", "stock"),
        ],
        parents=[P("m1a1smg_stock", STOCK_SEAT, True)],
        stock=dict(
            adjustable=False,
            retractedSupport=0.9,
            extendedSupport=0.9,
            retractedLengthMeters=0.3,
            extendedLengthMeters=0.3,
        ),
        internalStats=dict(aimStability=2.5, momentOfInertia=0.007, aimSpeed=1.0, massPositionMeters=-0.2),
    ),
    dict(
        defName="HDG_M1A1SMG_Grip",
        slot="pistol_grip",
        massKg=0.12,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington pistol grip",
        description="Walnut pistol grip with finger grooves, set behind the trigger guard.",
        layers=[L("g_m1a1smg_grip", "grip")],
        parents=[P("m1a1smg_grip", GRIP_SEAT, True)],
        internalStats=dict(aimSpeed=2.0, aimStability=2.0, massPositionMeters=-0.05),
    ),
    dict(
        defName="HDG_M1A1SMG_Forend",
        slot="handguard",
        massKg=0.2,
        requiredResearch=RESEARCH,
        label="M1A1 Harrington forend",
        description="Horizontal walnut forend under the barrel with a finger groove along each side and the front sling swivel.",
        layers=[
            L("g_m1a1smg_sling_base_front", "sling_base"),
            L("g_m1a1smg_sling_loop_front", "sling_loop", "SlingSwivel", loop_pivot("front")),
            L("g_m1a1smg_forend", "forend"),
        ],
        parents=[P("m1a1smg_forend", FOREND_SEAT, True)],
        internalStats=dict(aimStability=1.0, massPositionMeters=0.15),
    ),
]


ICON = os.path.join(os.path.dirname(MANIFEST), "HDG_M1A1SMG_Assembled.png")
ICON_WIDTH = 800   # the legacy icon's gun width on its 1024 px canvas (outline included)


def write_icon(manifest):
    """Item icon: the default assembly at rest (drawing order from dimensions.json), 800 px wide on 1024."""
    from PIL import Image
    with open(os.path.join(HERE, "dimensions.json"), encoding="utf-8") as f:
        order = json.load(f)["assemblies"]["default"]
    w, h = 2200, 820
    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for key in order:
        e = manifest[key]
        canvas.alpha_composite(Image.open(os.path.join(os.path.dirname(MANIFEST), e["file"])).convert("RGBA"), (e["x"], e["y"]))
    gun = canvas.crop(canvas.getchannel("A").getbbox())
    gun = gun.resize((ICON_WIDTH, round(gun.height * ICON_WIDTH / gun.width)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(ICON, optimize=True)


def write_xml():
    with open(MANIFEST, encoding="utf-8") as f:
        manifest = json.load(f)
    write_parts_xml(PARTS, manifest["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M1A1SMGVector/build_defs.py",
                    round_stack=dict(draw_size=ROUND_DRAW_SIZE, rotation=ROUND_ROTATION, source_rect=ROUND_SOURCE_RECT))
    write_icon(manifest["parts"])


if __name__ == "__main__":
    write_xml()
