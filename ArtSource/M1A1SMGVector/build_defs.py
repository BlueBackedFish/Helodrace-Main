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

# .45 ACP round: the vertical 256 px bullet art (bullet box 115,91,26,66) turned 90 degrees; 74 px is
# 3.1 cm, the cartridge's 3.24 cm overall length at 96 %, so a round fits across the 98 px magazine.
ROUND_DRAW_SIZE = (29, 74)
ROUND_ROTATION = 90
ROUND_SOURCE_RECT = (115, 91, 26, 66)

# Draw order, bottom first: the legacy layer order (build_svg.PARTS) with the still parts in one body.
LAYER = {
    "trigger": 1,
    "magazine": 3,
    "receiver_inner": 4,
    "bolt": 5,
    "body": 6,
    "cocking_knob": 8,
    "sling_loop": 9.1,
}

MAGWELL = (1207, 250)
# The firing hand on the pistol grip (grip piece 831..1033 x 334..573): across it, a third of the way down.
FIRING_HAND = (932, 414)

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


# Animation-only gun (not moddable): one body part, which is at once the receiver, bolt, trigger group,
# barrel, stock, grip and forend, plus the magazine (the reloads move it on its own).
PARTS = [
    dict(
        defName="HDG_M1A1SMG_Body",
        slot="receiver",
        actsAs=["bolt", "trigger_group", "barrel", "stock", "pistol_grip", "handguard"],
        required=True,
        massKg=4.17,
        burst=0,
        blowback=True,
        openBolt=True,
        barrelLengthInches=10.5,
        label="M1A1 Harrington",
        description="The M1A1 Harrington as issued: milled steel receiver with the side cocking knob and a heavy blowback bolt, 10.5-inch barrel, walnut buttstock, pistol grip and forend, and swinging sling swivels.",
        layers=[
            L("g_m1a1smg_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
            L("g_m1a1smg_receiver_inner", "receiver_inner"),
            L("g_m1a1smg_bolt", "bolt", "BoltCarrier"),
            L("g_m1a1smg_body", "body"),
            L("g_m1a1smg_cocking_knob", "cocking_knob", "BoltCarrier"),
            L("g_m1a1smg_sling_loop_rear", "sling_loop", "SlingSwivel", loop_pivot("rear")),
            L("g_m1a1smg_sling_loop_front", "sling_loop", "SlingSwivel", loop_pivot("front")),
        ],
        sockets=[S("m1a1smg_magwell", MAGWELL)],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        muzzle=MUZZLE,
        sight="IronFront",
        ironPair=True,
        firingHand=FIRING_HAND,
        stock=dict(
            adjustable=False,
            retractedSupport=0.9,
            extendedSupport=0.9,
            retractedLengthMeters=0.3,
            extendedLengthMeters=0.3,
        ),
        # the former receiver, frame, barrel, stock, grip and forend points added together
        internalStats=dict(
            aimStability=6.0, aimSpeed=2.5, mechanicalPrecision=2.0, momentOfInertia=0.013,
            massPositionMeters=0.0, lengthExtensionMeters=0.27,
        ),
    ),
    dict(
        defName="HDG_M1A1SMG_Magazine_30",
        slot="magazine",
        massKg=0.3,
        capacity=30,
        label="30-round M1A1 Harrington magazine",
        description="Double-column steel box magazine for thirty .45 caliber pistol cartridges.",
        layers=[L("g_m1a1smg_magazine", "magazine")],
        parents=[P("m1a1smg_magwell", MAGWELL, True)],
        magazineRound=(1192.5, 214),
        # Straight double column in the 98 px body, rounds level and square to its walls.
        magazineStackSpec=dict(top_center=(1207, 258), bottom_center=(1210, 690), angle=0.0),
        internalStats=dict(aimSpeed=-0.4, momentOfInertia=0.002, massPositionMeters=0.02),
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
