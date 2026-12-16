"""Write the M3A1 Grease Gun graph part Defs from Textures/Weapons/ModularGraph/M3A1SMG/manifest.json.

Image offsets and sizes come from the extraction manifest so the Defs stay in step with the
vector source (build_svg.py). Canvas: 2050 x 960, 24.04592 px/cm, bore at y 240.

Usage:
    python -I ArtSource/M3A1SMGVector/build_defs.py
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))
sys.path.insert(0, HERE)

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from build_svg import LOOPS, SPAN_KRA, BORE_KRA_Y  # noqa: E402

OUT = os.path.join(REPO, "Defs", "GreatWar", "ModularGraph", "GraphParts_M3A1SMG.xml")
TEX = "Weapons/ModularGraph/M3A1SMG/"
MANIFEST = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "M3A1SMG", "manifest.json")
FAMILY = "M3A1SMG"

ROUND_DRAW_SIZE = (29, 74)
ROUND_ROTATION = 90
ROUND_SOURCE_RECT = (115, 91, 26, 66)

# Draw order, bottom first: the legacy layer order (build_svg.PARTS).
LAYER = {
    "trigger": 1,
    "magazine": 3,
    "receiver_inner": 4,
    "bolt": 5,
    "body": 6,
    "sling_loop": 8.1,
}

MAGWELL = (1354, 426)

EJECTION_PORT = (1280, 211)
CHAMBER_ROUND = (1385, 203)
MUZZLE = (1920, 240)
TRIGGER_PIVOT = (895, 372)


def loop_pivot(name):
    """Canvas centre of a sling loop's pin (build_svg draws the loop round it)."""
    k = (MUZZLE[0] - 100) / (SPAN_KRA[1] - SPAN_KRA[0])
    x, y = LOOPS[name]
    return (round(100 + (x - SPAN_KRA[0]) * k, 1), round(240 + (y - BORE_KRA_Y) * k, 1))


# Animation-only gun (not moddable): one body part, which is at once the receiver, bolt, trigger group,
# barrel and stock, plus the magazine (the reloads move it on its own).
PARTS = [
    dict(
        defName="HDG_M3A1SMG_Body",
        slot="receiver",
        actsAs=["bolt", "trigger_group", "barrel", "stock"],
        required=True,
        massKg=3.35,
        burst=0,
        blowback=True,
        openBolt=True,
        barrelLengthInches=8,
        label="M3A1",
        description="The M3A1 as issued: pressed sheet-metal receiver with a hinged ejection port cover and a heavy open bolt cocked through the port, 8-inch barrel under a knurled collar, telescoping wire buttstock and a swinging front sling swivel.",
        layers=[
            L("g_m3a1smg_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
            L("g_m3a1smg_receiver_inner", "receiver_inner"),
            L("g_m3a1smg_bolt", "bolt", "BoltCarrier"),
            L("g_m3a1smg_body", "body"),
            L("g_m3a1smg_sling_loop_front", "sling_loop", "SlingSwivel", loop_pivot("front")),
        ],
        sockets=[S("m3a1smg_magwell", MAGWELL)],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        muzzle=MUZZLE,
        # The right hand round the pistol grip (the middle of the grip panel on the review assembly).
        firingHand=(790, 440),
        sight="IronFront",
        ironPair=True,
        stock=dict(
            adjustable=False,
            retractedSupport=0.75,
            extendedSupport=0.75,
            retractedLengthMeters=0.28,
            extendedLengthMeters=0.28,
        ),
        # the former receiver, trigger group, barrel and stock points added together
        internalStats=dict(
            aimStability=2.1, aimSpeed=0.9, mechanicalPrecision=1.5, momentOfInertia=0.009,
            massPositionMeters=0.01, lengthExtensionMeters=0.20,
        ),
    ),
    dict(
        defName="HDG_M3A1SMG_Magazine_30",
        slot="magazine",
        massKg=0.35,
        capacity=30,
        label="30-round M3A1 magazine",
        description="Single-feed thirty-round steel box magazine for .45 caliber pistol cartridges.",
        layers=[L("g_m3a1smg_magazine", "magazine")],
        parents=[P("m3a1smg_magwell", MAGWELL, True)],
        magazineRound=(1340, 390),
        magazineStackSpec=dict(top_center=(1354, 444), bottom_center=(1354, 838), angle=0.0),
        internalStats=dict(aimSpeed=-0.3, momentOfInertia=0.002, massPositionMeters=0.02),
    ),
]


ICON = os.path.join(os.path.dirname(MANIFEST), "HDG_M3A1SMG_Assembled.png")


def write_icon(manifest):
    """Item icon: the default assembly at rest (drawing order from dimensions.json) at the game picture scale on 1024."""
    from PIL import Image
    with open(os.path.join(HERE, "dimensions.json"), encoding="utf-8") as f:
        order = json.load(f)["assemblies"]["default"]
    w, h = 2050, 960
    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for key in order:
        e = manifest[key]
        canvas.alpha_composite(Image.open(os.path.join(os.path.dirname(MANIFEST), e["file"])).convert("RGBA"), (e["x"], e["y"]))
    gun = canvas.crop(canvas.getchannel("A").getbbox())
    # At the game's picture scale (GraphWeaponImage): 0.4 item-texture px per canvas px within one cell.
    size_cells = max(1.0, (max(gun.width, gun.height) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    scale = 0.4 / size_cells
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(ICON, optimize=True)


def write_xml():
    with open(MANIFEST, encoding="utf-8") as f:
        manifest = json.load(f)
    write_parts_xml(PARTS, manifest["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M3A1SMGVector/build_defs.py",
                    round_stack=dict(draw_size=ROUND_DRAW_SIZE, rotation=ROUND_ROTATION, source_rect=ROUND_SOURCE_RECT))
    write_icon(manifest["parts"])


if __name__ == "__main__":
    write_xml()
