"""Write the modular M1014 (Benelli M4) graph part Defs from ArtSource/FullTextures/Weapons/ModularGraph/M1014/manifest.json.

Image offsets and sizes come from the WOG-traced extraction manifest so the Defs stay in step with
ArtSource/M1014Vector/wog/m1014_traced.svg. M14-level part separation: 11 modular parts including
receiver with ghost-ring rear sight, Picatinny top rail, 18.5-inch barrel, ARGO dual-piston gas
system, rotating bolt + charging handle, trigger group (live trigger + hammer), twin-shell
handguard, 7-round tubular magazine, rubber pistol grip, buffer tube, recoil buffer, and
collapsible stock.

Usage:
    python -I ArtSource/M1014Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_M1014.xml")
TEX = "Weapons/ModularGraph/M1014/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M1014")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "M1014"

# Draw order on the 2631x855 WOG M1014 canvas (higher layers cover lower ones).
# Bolt body sits behind receiver near wall (visible in ejection port), while bolt_handle sits
# above receiver near wall so the charging handle protrudes cleanly on the right side.
LAYER = {
    "buffer_tube_inner": 1,
    "gas_system": 2,
    "handguard_inner": 3,
    "pistol_grip_inner": 4,
    "receiver_inner": 5,
    "hammer": 6,
    "barrel_inner": 7,
    "magazine": 8,
    "stock_inner": 9,
    "top_rail": 10,
    "trigger": 11,
    "trigger_group": 12,
    "buffer": 13,
    "barrel": 14,
    "bolt": 15,
    "buffer_tube": 16,
    "pistol_grip": 17,
    "handguard": 18,
    "receiver": 19,
    "bolt_handle": 20,
    "stock": 21,
}

# Socket points on the shared 2631x855 canvas (pixels, measured from WOG benelli_m4 at 101.0 cm).
BARREL_SEAT = (1460, 409)
GAS_PORT = (1592, 420)
MUZZLE = (2529.2, 409)
BOLT_CHANNEL = (1346, 390)
TRIGGER_SEAT = (1182, 450)
HANDGUARD_SEAT = (1475, 444)
MAG_TUBE_SEAT = (1462, 453)
TOP_RAIL_SEAT = (1317, 355)
PISTOL_GRIP_SEAT = (963, 450)
BUFFER_TUBE_SEAT = (980, 440)
BUFFER_SEAT = (960, 450)
STOCK_SEAT = (620, 535)

# Picatinny top rail: 12 slots at 24 px/slot (x 1175..1463, rail y = top+5 = 343).
TOP_RAIL_REAR = (1235, 343)
TOP_RAIL_FRONT = (1379, 343)

EJECTION_PORT = (1355, 390)
CHAMBER_ROUND = (1348, 306)
TRIGGER_PIVOT = (1084.4, 465.8)    # trigger_pin_02
HAMMER_PIVOT = (1194.7, 446.1)     # trigger_pin_bushing
FIRING_HAND = (910, 580)
SUPPORT_HAND = (1700, 455)


PARTS = [
    # ---- receiver (root, with ghost-ring rear sight)
    dict(
        defName="HDG_M1014_Receiver",
        slot="receiver",
        required=True,
        massKg=0.72,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 receiver",
        description="Machined aluminum alloy receiver of the M1014 combat shotgun, fitted with an adjustable ghost-ring rear aperture sight and shell stop.",
        layers=[
            L("g_m1014_receiver_inner", "receiver_inner"),
            L("g_m1014_receiver", "receiver"),
        ],
        sockets=[
            S("m1014_barrel", BARREL_SEAT),
            S("m1014_bolt", BOLT_CHANNEL),
            S("m1014_trigger_group", TRIGGER_SEAT),
            S("m1014_handguard", HANDGUARD_SEAT),
            S("m1014_mag_tube", MAG_TUBE_SEAT),
            S("m1014_top_rail", TOP_RAIL_SEAT),
            S("m1014_pistol_grip", PISTOL_GRIP_SEAT),
            S("m1014_buffer_tube", BUFFER_TUBE_SEAT),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        sight="IronRear",
    ),

    # ---- Picatinny top rail (accepts shared picatinny optics)
    dict(
        defName="HDG_M1014_TopRail",
        slot="top_rail",
        required=False,
        massKg=0.08,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 Picatinny rail",
        description="Twelve-slot MIL-STD-1913 top rail bolted to the M1014 receiver for mounting reflex sights and optics.",
        layers=[
            L("g_m1014_top_rail", "top_rail"),
        ],
        parents=[P("m1014_top_rail", TOP_RAIL_SEAT, True)],
        sockets=[
            S("picatinny_receiver_front", TOP_RAIL_FRONT, stepPixels=24, minStep=-8, maxStep=3,
              railTrack="m1014_top", trackOriginStep=8),
            S("picatinny_receiver_rear", TOP_RAIL_REAR, stepPixels=24, minStep=-2, maxStep=9,
              railTrack="m1014_top", trackOriginStep=2),
        ],
    ),

    # ---- 18.5-inch barrel + front ghost-ring sight
    dict(
        defName="HDG_M1014_Barrel",
        slot="barrel",
        required=True,
        massKg=0.92,
        barrelLengthInches=18.5,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 18.5-inch barrel",
        description="Chrome-lined 18.5-inch 12-gauge steel barrel with barrel extension, threaded choke, front sling plate, and protected post front sight.",
        layers=[
            L("g_m1014_barrel_inner", "barrel_inner"),
            L("g_m1014_barrel", "barrel"),
        ],
        parents=[P("m1014_barrel", BARREL_SEAT, True)],
        sockets=[
            S("m1014_gas_system", GAS_PORT),
            S("m1014_muzzle", MUZZLE),
        ],
        muzzle=MUZZLE,
        sight="IronFront",
        internalStats=dict(mechanicalPrecision=1.0),
    ),

    # ---- ARGO dual-piston gas system
    dict(
        defName="HDG_M1014_GasSystem",
        slot="gas_system",
        required=True,
        massKg=0.22,
        gasSystem=True,
        gasDrive=1.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 ARGO gas system",
        description="Auto-regulating dual short-stroke stainless steel gas pistons and self-cleaning plugs mounted directly ahead of the chamber.",
        layers=[
            L("g_m1014_gas_system", "gas_system"),
        ],
        parents=[P("m1014_gas_system", GAS_PORT, True)],
    ),

    # ---- rotating bolt carrier + charging handle
    dict(
        defName="HDG_M1014_Bolt",
        slot="bolt",
        required=True,
        massKg=0.38,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 rotating bolt",
        description="Dual-lug rotating bolt head, carrier, extractor, firing pin, and reciprocating right-side charging handle.",
        layers=[
            L("g_m1014_bolt", "bolt", "BoltCarrier"),
            L("g_m1014_bolt_handle", "bolt_handle", "BoltCarrier"),
        ],
        parents=[P("m1014_bolt", BOLT_CHANNEL, True)],
    ),

    # ---- trigger group (housing + shell carrier + live rotating trigger & hammer)
    dict(
        defName="HDG_M1014_TriggerGroup",
        slot="trigger_group",
        required=True,
        massKg=0.24,
        burst=1,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 trigger group",
        description="Removable semi-automatic trigger housing with shell lifter, cross-bolt safety, internal hammer, and curved trigger.",
        layers=[
            L("g_m1014_hammer", "hammer", "Hammer", HAMMER_PIVOT),
            L("g_m1014_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
            L("g_m1014_trigger_group", "trigger_group"),
        ],
        parents=[P("m1014_trigger_group", TRIGGER_SEAT, True)],
    ),

    # ---- twin-shell polymer handguard
    dict(
        defName="HDG_M1014_Handguard",
        slot="handguard",
        required=False,
        massKg=0.22,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 polymer handguard",
        description="Two-piece textured polymer forearm enclosing the ARGO gas cylinders and forward magazine tube.",
        layers=[
            L("g_m1014_handguard_inner", "handguard_inner"),
            L("g_m1014_handguard", "handguard"),
        ],
        parents=[P("m1014_handguard", HANDGUARD_SEAT, True)],
        supportHand=SUPPORT_HAND,
        internalStats=dict(aimStability=1.5),
    ),

    # ---- 7-round tubular magazine
    dict(
        defName="HDG_M1014_Magazine_7",
        slot="magazine",
        required=True,
        massKg=0.28,
        capacity=7,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="7-round M1014 magazine tube",
        description="Full-length steel under-barrel tubular magazine holding seven 12-gauge shells, with internal coil spring, follower, and knurled end cap.",
        layers=[
            L("g_m1014_magazine", "magazine"),
        ],
        parents=[P("m1014_mag_tube", MAG_TUBE_SEAT, True)],
    ),

    # ---- rubberized pistol grip
    dict(
        defName="HDG_M1014_PistolGrip",
        slot="pistol_grip",
        required=False,
        massKg=0.16,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 pistol grip",
        description="Contoured rubberized polymer pistol grip wrapping the receiver tang for recoil control.",
        layers=[
            L("g_m1014_pistol_grip_inner", "pistol_grip_inner"),
            L("g_m1014_pistol_grip", "pistol_grip"),
        ],
        parents=[P("m1014_pistol_grip", PISTOL_GRIP_SEAT, True)],
        firingHand=FIRING_HAND,
        internalStats=dict(aimSpeed=2.0, aimStability=2.0),
    ),

    # ---- receiver extension / buffer tube
    dict(
        defName="HDG_M1014_BufferTube",
        slot="buffer_tube",
        required=True,
        massKg=0.20,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 recoil spring tube",
        description="Three-position notched steel receiver extension tube guiding the collapsible buttstock and housing the recoil spring.",
        layers=[
            L("g_m1014_buffer_tube_inner", "buffer_tube_inner"),
            L("g_m1014_buffer_tube", "buffer_tube"),
        ],
        parents=[P("m1014_buffer_tube", BUFFER_TUBE_SEAT, True)],
        sockets=[
            S("m1014_buffer", BUFFER_SEAT),
            S("m1014_stock", STOCK_SEAT, isStockTube=True),
        ],
    ),

    # ---- recoil buffer spring & plunger
    dict(
        defName="HDG_M1014_Buffer",
        slot="buffer",
        required=True,
        massKg=0.12,
        bufferMass=1.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 recoil spring and plunger",
        description="Action spring, recoil plunger, and hinged bolt link seated inside the receiver extension tube.",
        layers=[
            L("g_m1014_buffer", "buffer"),
        ],
        parents=[P("m1014_buffer", BUFFER_SEAT, True)],
    ),

    # ---- collapsible buttstock
    dict(
        defName="HDG_M1014_Stock_Collapsible",
        slot="stock",
        required=False,
        massKg=0.38,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M1014 collapsible stock",
        description="Telescoping polymer combat buttstock with raised cheek rest, locking release button, and thick rubber recoil pad.",
        layers=[
            L("g_m1014_stock_inner", "stock_inner"),
            L("g_m1014_stock", "stock"),
        ],
        parents=[P("m1014_stock", STOCK_SEAT, True)],
        stock=dict(adjustable=True, retractedSupport=0.85, extendedSupport=0.95,
                   retractedLengthMeters=0.22, extendedLengthMeters=0.34),
        internalStats=dict(recoilImpulse=-0.8, muzzleRise=-0.6, aimStability=4.0),
    ),
]


def compose_icon(manifest_parts, canvas_px):
    """Compose the 1024x1024 item icon HDG_M1014_Assembled.png matching GraphWeaponImage scale (0.4 px/canvas px)."""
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
        icon.save(os.path.join(TEX_DIR, "HDG_M1014_Assembled.png"), optimize=True)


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
        generator="ArtSource/M1014Vector/build_defs.py",
    )
    compose_icon(man["parts"], man["canvas_px"])
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used.add("HDG_M1014_Assembled.png")
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular M1014 parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
