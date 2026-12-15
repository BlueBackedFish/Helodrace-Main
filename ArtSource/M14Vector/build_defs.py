"""Write the M14 graph part Defs from Textures/Weapons/ModularGraph/M14/manifest.json.

Image offsets and sizes come from the extraction manifest so the Defs stay in step with the
vector source. Sockets, links, draw layers, magazine stacks and part stats are declared below.

Usage:
    python -I ArtSource/M14Vector/build_defs.py
"""
import json
import math
import os
import sys
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "AR15Vector"))

import magazine_stack  # noqa: E402
from PIL import Image  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_M14.xml")
TEX = "Weapons/ModularGraph/M14/"
TEX_DIR = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "M14")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
# Existing vertical 7.62x51mm bullet textures (256x256, bullet bbox 115,46,26,143) tightly cropped and rotated 90 deg.
# Real 7.62x51mm at 24.04592 px/cm is 171x29 px; 166x28 px (~97% of real scale) fits cleanly inside both the
# straight 20-round (181 px) and 30-round (177 px) steel magazine walls and clears the 190 px bolt travel.
ROUND_PHYSICAL_PX = (166, 28)
ROUND_DRAW_SIZE = (28, 166)
ROUND_ROTATION = 90
ROUND_SOURCE_RECT = (115, 46, 26, 143)
FAMILY = "M14"

# Draw order on the 2860x620 M14 canvas (higher layers cover lower ones).
LAYER = {
    "receiver_back": 1,
    "barrel": 2,
    "op_rod_inner": 3,
    "gas_system": 4,
    "muzzle": 6,
    "magazine": 7,
    "trigger_group": 8,
    "trigger": 8.1,
    "sling_swivels": 9,
    "sling_swivel_loop": 9.1,
    "bolt": 10,
    "receiver": 11,
    "stock_wood": 12,
    "handguard": 13,
    "gas_front_band": 13.5,
    "ebr_buttstock_inner": 13.8,
    "op_rod": 14.1,
    "ebr_chassis": 14.2,
    "ebr_stock": 14.3,
    "ebr_buttstock_outer": 14.5,
    "ebr_grip": 14.6,
    "ebr_top_rail": 15,
    "optic_mount": 19.4,
    "optic": 19.5,
}

# Socket points on the shared 2860x620 canvas (pixels).
BARREL_SEAT = (1259, 183)
BOLT_CHANNEL = (1160, 180)
OP_ROD_SEAT = (1260, 176)
TRIGGER_SEAT = (970, 285)
MAGWELL = (1168, 220)
STOCK_SEAT = (1060, 240)
STRIPPER_CLIP = (1040, 128)

GAS_PORT = (2083, 200)
MUZZLE_22 = (2608, 183)
MUZZLE_18 = (2364, 183)

WOOD_HANDGUARD_SEAT = (1680, 170)
EBR_BUTTSTOCK_MOUNT = (815, 255)
EBR_GRIP_MOUNT = (720, 345)
EBR_STOCK_TUBE = (636, 260)
# Vector-measured Picatinny rails matching AR-15's 24 px/slot spec (receiver rail y = top+5, handguard top y = top, side y = center, bottom y = bottom-5).
EBR_RAIL_REAR = (1044, 98)
EBR_RAIL_FRONT = (1284, 98)
RM33_RAIL_ANCHOR = (1192, 98)
EBR_HG_TOP_RAIL = (1905, 123)
EBR_HG_SIDE_RAIL = (1959, 215)
EBR_HG_BOTTOM_RAIL = (1968, 297)
RMR_FOOTPRINT = (1192, 77)

EJECTION_PORT = (1160, 178)
# Top-left of the unrotated 28x166 bullet quad so the rotated horizontal 166x28 round sits in the barrel chamber
# (x = 1268..1434, y = 169..197, centered at 1351,183) right ahead of the closed bolt face (x = 1268).
CHAMBER_ROUND = (1337, 100)
TRIGGER_PIVOT = (936, 250)


def L(part_key, role, motion=None, pivot=None, sourceRect=None, rotation=0.0, offsetAdjust=(0, 0)):
    return {
        "key": part_key, "role": role, "motion": motion, "pivot": pivot,
        "sourceRect": sourceRect, "rotation": rotation, "offsetAdjust": offsetAdjust,
    }


def S(type_, point, capacity=1, stepPixels=None, minStep=None, maxStep=None,
      railTrack=None, trackOriginStep=None, isStockTube=False):
    return {
        "type": type_, "point": point, "capacity": capacity,
        "stepPixels": stepPixels, "minStep": minStep, "maxStep": maxStep,
        "railTrack": railTrack, "trackOriginStep": trackOriginStep,
        "isStockTube": isStockTube,
    }


def P(type_, anchor=None, positions=False, loose=(), penalty=0.03,
      railSpanMin=None, railSpanMax=None, defaultStep=None):
    return {
        "type": type_, "anchor": anchor, "positions": positions,
        "loose": list(loose), "penalty": penalty,
        "railSpanMin": railSpanMin, "railSpanMax": railSpanMax,
        "defaultStep": defaultStep,
    }


PARTS = [
    # ---- receiver (root)
    dict(
        defName="HDG_M14_Receiver",
        slot="receiver",
        required=True,
        massKg=1.05,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 receiver",
        description="Forged steel receiver of the M14 battle rifle, housing the rotating bolt, feeding path, and rear aperture sight.",
        layers=[L("g_m14_receiver_back", "receiver_back"), L("g_m14_receiver", "receiver")],
        sockets=[
            S("m14_barrel", BARREL_SEAT),
            S("m14_bolt", BOLT_CHANNEL),
            S("m14_op_rod_receiver", OP_ROD_SEAT),
            S("m14_trigger_group", TRIGGER_SEAT),
            S("m14_magwell", MAGWELL),
            S("m14_stock", STOCK_SEAT),
            S("m14_stripper_clip", STRIPPER_CLIP),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        sight="IronRear",
    ),

    # ---- bolt & operating rod
    dict(
        defName="HDG_M14_Bolt",
        slot="bolt",
        required=True,
        massKg=0.28,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 bolt",
        description="Two-lug rotating bolt that strips 7.62x51mm cartridges from the magazine and locks into the receiver recesses.",
        layers=[L("g_m14_bolt", "bolt", "BoltCarrier")],
        parents=[P("m14_bolt", BOLT_CHANNEL, True)],
    ),
    dict(
        defName="HDG_M14_OpRod",
        slot="op_rod",
        required=True,
        massKg=0.38,
        bufferMass=1.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 operating rod",
        description="Forged steel operating rod linking the gas piston to the bolt cam lug, carrying the right-side charging handle and recoil spring.",
        layers=[
            L("g_m14_op_rod_inner", "op_rod_inner", "BoltCarrier"),
            L("g_m14_op_rod", "op_rod", "BoltCarrier"),
        ],
        parents=[P("m14_op_rod_receiver", OP_ROD_SEAT, True)],
    ),

    # ---- trigger group
    dict(
        defName="HDG_M14_TriggerGroup",
        slot="trigger_group",
        required=True,
        massKg=0.42,
        burst=0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 trigger group",
        description="Detachable Garand-pattern trigger housing with a selective-fire sear and hinged trigger guard that locks the action into the stock.",
        layers=[
            L("g_m14_trigger_group", "trigger_group"),
            L("g_m14_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
        ],
        parents=[P("m14_trigger_group", TRIGGER_SEAT, True)],
        internalStats=dict(aimStability=0.5),
    ),

    # ---- barrels
    dict(
        defName="HDG_M14_Barrel_22",
        slot="barrel",
        required=True,
        massKg=1.15,
        barrelLengthInches=22.0,
        gasDrive=1.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 22-inch barrel",
        description="Standard 22-inch 7.62x51mm service barrel giving full muzzle velocity and long sight radius.",
        layers=[L("g_m14_barrel_22", "barrel")],
        parents=[P("m14_barrel", BARREL_SEAT, True)],
        sockets=[
            S("m14_gas_port", GAS_PORT),
            S("m14_muzzle_thread", MUZZLE_22),
        ],
        muzzle=MUZZLE_22,
        internalStats=dict(
            mechanicalPrecision=4.0,
            aimSpeed=-1.5,
            momentOfInertia=0.014,
            massPositionMeters=0.22,
            lengthExtensionMeters=0.56,
        ),
    ),
    dict(
        defName="HDG_M14_Barrel_18",
        slot="barrel",
        required=True,
        massKg=0.98,
        barrelLengthInches=18.0,
        gasDrive=1.12,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR 18-inch barrel",
        description="Medium-weight 18-inch 7.62x51mm barrel shortened for the MK14 EBR, trading a little velocity for quicker handling.",
        layers=[L("g_m14_ebr_barrel_18", "barrel")],
        parents=[P("m14_barrel", BARREL_SEAT, True)],
        sockets=[
            S("m14_gas_port", GAS_PORT),
            S("m14_muzzle_thread", MUZZLE_18),
        ],
        muzzle=MUZZLE_18,
        internalStats=dict(
            mechanicalPrecision=3.0,
            aimSpeed=0.8,
            momentOfInertia=0.008,
            massPositionMeters=0.17,
            lengthExtensionMeters=0.46,
        ),
    ),

    # ---- gas systems
    dict(
        defName="HDG_M14_GasSystem_Standard",
        slot="gas_system",
        massKg=0.26,
        gasSystem=True,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 gas system",
        description="White cutoff-and-expansion gas cylinder and front band beneath the barrel that drives the operating rod.",
        layers=[
            L("g_m14_gas_system", "gas_system"),
            L("g_m14_gas_front_band", "gas_front_band"),
        ],
        parents=[P("m14_gas_port", GAS_PORT, True)],
        internalStats=dict(massPositionMeters=0.26),
    ),
    dict(
        defName="HDG_M14_GasSystem_EBR",
        slot="gas_system",
        massKg=0.28,
        gasSystem=True,
        adjustableGas=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR gas system",
        description="MK14 EBR gas cylinder with a dovetailed front sight base on the gas lock and a tunable gas plug.",
        layers=[L("g_m14_ebr_gas_system", "gas_system")],
        parents=[P("m14_gas_port", GAS_PORT, True)],
        sight="IronFront",
        internalStats=dict(massPositionMeters=0.26),
    ),

    # ---- muzzle devices
    dict(
        defName="HDG_M14_Muzzle_FlashHider",
        slot="muzzle",
        massKg=0.14,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 flash suppressor",
        description="Slotted GI flash suppressor with a bayonet lug and an integral dovetailed front sight post.",
        layers=[L("g_m14_muzzle", "muzzle")],
        parents=[P("m14_muzzle_thread", MUZZLE_22, True)],
        muzzle=(2793, 183),
        sight="IronFront",
        muzzleDevice=dict(
            flashSuppression=0.65, coneSpread=7, blastGainDb=-0.5,
            jets=[(75, 0.45), (-75, 0.45)],
        ),
        internalStats=dict(
            muzzleRise=-0.5, recoilImpulse=-0.3, aimSpeed=-0.25,
            massPositionMeters=0.46, lengthExtensionMeters=0.07,
        ),
    ),
    dict(
        defName="HDG_M14_Muzzle_Vortex",
        slot="muzzle",
        massKg=0.11,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="SEI Vortex flash eliminator",
        description="Four-prong helical flash eliminator fitted to the MK14 EBR that disperses muzzle flash without adding heavy blast.",
        layers=[L("g_m14_ebr_muzzle_vortex", "muzzle")],
        parents=[P("m14_muzzle_thread", MUZZLE_18, True)],
        muzzle=(2527, 183),
        muzzleDevice=dict(
            flashSuppression=0.82, coneSpread=6, blastGainDb=-1.0,
            jets=[(65, 0.3), (-65, 0.3)],
        ),
        internalStats=dict(
            muzzleRise=-0.9, recoilImpulse=-0.6, aimSpeed=-0.2,
            massPositionMeters=0.42, lengthExtensionMeters=0.055,
        ),
    ),
    dict(
        defName="HDG_M14_Muzzle_762_ASRBrake",
        slot="muzzle",
        massKg=0.105,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="SilencerCo ASR muzzle brake (7.62mm)",
        description="Three-port 5/8x24 steel muzzle brake (AC591) with an external Active Spring Retention taper mount for SilencerCo Hybrid 46M suppressors. Vents propellant gas laterally to cut recoil and muzzle climb.",
        layers=[L("g_m14_muzzle_asr_brake", "muzzle")],
        parents=[P("m14_muzzle_thread", MUZZLE_18, True)],
        muzzle=(2485, 183),
        sockets=[S("ar15_458_suppressor_mount", (2325, 183))],
        muzzleDevice=dict(
            flashSuppression=0.25, coneSpread=6, blastGainDb=3.5,
            jets=[(90, 0.85), (-90, 0.85)],
        ),
        internalStats=dict(
            recoilImpulse=-1.5, muzzleRise=-1.7, aimSpeed=-0.4,
            massPositionMeters=0.44, lengthExtensionMeters=0.066,
        ),
    ),

    # ---- stocks & chassis
    dict(
        defName="HDG_M14_Stock_Wood",
        slot="chassis",
        massKg=0.95,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 walnut stock",
        description="Full-length American walnut rifle stock with a hinged steel buttplate and front and rear sling swivels.",
        layers=[
            # Fixed rear stud and front swivel base plate
            L("g_m14_sling_swivels", "sling_swivels", sourceRect=(0, 212, 17, 41)),
            L("g_m14_sling_swivels", "sling_swivels", sourceRect=(1605, 0, 96, 8)),
            # Hinged swinging rear and front sling swivel loops (damped pendulum physics)
            L("g_m14_sling_swivels", "sling_swivel_loop", "SlingSwivel", (266, 533), sourceRect=(3, 249, 13, 49)),
            L("g_m14_sling_swivels", "sling_swivel_loop", "SlingSwivel", (1868, 287.5), sourceRect=(1605, 4, 13, 46)),
            L("g_m14_stock_wood", "stock_wood"),
        ],
        parents=[P("m14_stock", STOCK_SEAT, True)],
        sockets=[S("m14_wood_handguard", WOOD_HANDGUARD_SEAT)],
        stock=dict(
            adjustable=False,
            retractedSupport=0.90,
            extendedSupport=0.90,
            retractedLengthMeters=0.34,
            extendedLengthMeters=0.34,
        ),
        internalStats=dict(
            aimStability=2.5, momentOfInertia=0.008, aimSpeed=1.0,
            massPositionMeters=-0.10,
        ),
    ),
    dict(
        defName="HDG_M14_Handguard_Wood",
        slot="handguard",
        massKg=0.15,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M14 upper handguard",
        description="Slotted fiberglass upper handguard that shields the shooter's support hand from barrel heat.",
        layers=[L("g_m14_handguard", "handguard")],
        parents=[P("m14_wood_handguard", WOOD_HANDGUARD_SEAT, True)],
        internalStats=dict(aimStability=0.8, massPositionMeters=0.14),
    ),
    dict(
        defName="HDG_M14_Chassis_EBR",
        slot="chassis",
        massKg=0.85,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR aluminum chassis",
        description="Machined aluminum Enhanced Battle Rifle stock chassis with an integrated quad-rail forend and rigid bedding block.",
        layers=[L("g_m14_ebr_chassis", "ebr_chassis")],
        parents=[P("m14_stock", STOCK_SEAT, True)],
        sockets=[
            S("m14_ebr_buttstock_mount", EBR_BUTTSTOCK_MOUNT),
            # Full handguard top rail: 28 slots (teeth x=1306..1961, y=123); the cantilever top rail clamps onto its rear.
            S("picatinny_handguard_top", EBR_HG_TOP_RAIL, stepPixels=24, minStep=-25, maxStep=2,
              railTrack="hg_top", trackOriginStep=25),
            # Front side rail: 10 ribs / 9 slots (x=1759..1986, center y=215).
            S("picatinny_handguard_side", EBR_HG_SIDE_RAIL, stepPixels=24, minStep=-8, maxStep=1,
              railTrack="hg_side", trackOriginStep=8),
            # Front bottom rail: 9 teeth / 8 slots (x=1776..1980, bottom y=302 -> socket y=297).
            S("picatinny_handguard_bottom", EBR_HG_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=0,
              railTrack="hg_bottom", trackOriginStep=8),
        ],
        internalStats=dict(
            aimStability=1.5, mechanicalPrecision=2.0,
            momentOfInertia=0.009, aimSpeed=0.65, massPositionMeters=0.14,
        ),
    ),
    dict(
        defName="HDG_M14_EBR_ButtstockAdapter",
        slot="stock_adapter",
        massKg=0.22,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR buttstock adapter",
        description="Rear receiver block of the EBR chassis carrying the pistol grip boss and twin guide channels for the telescoping stock.",
        layers=[
            # Right-side mounting tang/bolts tuck INSIDE the EBR chassis (layer 13.8 < chassis 14.2).
            L("g_m14_ebr_buttstock", "ebr_buttstock_inner", sourceRect=(148, 0, 56, 201)),
            # Left/upper clamp housing and top rail sit OVER the telescoping stock rods (layer 14.5 > stock 14.0).
            L("g_m14_ebr_buttstock", "ebr_buttstock_outer", sourceRect=(0, 0, 148, 201)),
        ],
        parents=[P("m14_ebr_buttstock_mount", EBR_BUTTSTOCK_MOUNT, True)],
        sockets=[
            S("m14_ebr_grip_mount", EBR_GRIP_MOUNT),
            S("m14_ebr_stock_tube", EBR_STOCK_TUBE, stepPixels=48, minStep=0, maxStep=5, isStockTube=True),
        ],
        internalStats=dict(massPositionMeters=-0.10),
    ),
    dict(
        defName="HDG_M14_EBR_Grip",
        slot="pistol_grip",
        massKg=0.09,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR pistol grip",
        description="Contoured ergonomic pistol grip mounted beneath the EBR buttstock adapter for improved trigger control.",
        layers=[L("g_m14_ebr_grip", "ebr_grip")],
        parents=[P("m14_ebr_grip_mount", EBR_GRIP_MOUNT, True)],
        internalStats=dict(aimSpeed=2.3, aimStability=3.0, massPositionMeters=-0.08),
    ),
    dict(
        defName="HDG_M14_EBR_Stock",
        slot="stock",
        massKg=0.45,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR telescoping stock",
        description="Twin-rod telescoping metal buttstock with an adjustable Kydex cheek rest and rubber recoil pad.",
        layers=[L("g_m14_ebr_stock", "ebr_stock")],
        parents=[P("m14_ebr_stock_tube", EBR_STOCK_TUBE, True)],
        stock=dict(
            adjustable=True,
            retractedOffset=0.025,
            extendedOffset=-0.025,
            retractedSupport=0.50,
            extendedSupport=0.96,
            retractedLengthMeters=0.21,
            extendedLengthMeters=0.29,
        ),
        internalStats=dict(
            momentOfInertia=0.005, aimSpeed=2.25, massPositionMeters=-0.16,
        ),
    ),

    # ---- EBR top rail & optics
    dict(
        defName="HDG_M14_EBR_TopRail",
        slot="top_rail",
        massKg=0.12,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="MK14 EBR cantilever top rail",
        description="Picatinny optics rail bridging the EBR handguard and the receiver's stripper-clip dovetail.",
        layers=[L("g_m14_ebr_top_rail", "ebr_top_rail")],
        parents=[
            # Clamped fixed onto the rear of the handguard top rail; its screws, clamp and fixedStep are kept in the XML
            # (this generator predates screw-based rail mounting).
            P("picatinny_handguard_top", EBR_HG_TOP_RAIL, True),
            P("m14_stripper_clip"),
        ],
        sockets=[
            # Cantilever top rail: 18 teeth (17 slots, x=967..1396, top y=93 -> socket y=98), 240 px rear-to-front spacing matching AR-15.
            S("picatinny_receiver_front", EBR_RAIL_FRONT, stepPixels=24, minStep=-13, maxStep=4,
              railTrack="receiver_top", trackOriginStep=13),
            S("picatinny_receiver_rear", EBR_RAIL_REAR, stepPixels=24, minStep=-3, maxStep=14,
              railTrack="receiver_top", trackOriginStep=3),
        ],
        internalStats=dict(momentOfInertia=0.001, aimSpeed=-0.325, massPositionMeters=0.08),
    ),
    dict(
        defName="HDG_M14_OpticMount_RM33",
        slot="optic_mount",
        shared=True,
        massKg=0.04,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="RM33 low Picatinny mount",
        description="Low-profile Picatinny rail adapter machined for compact open-reflex sights.",
        layers=[L("g_m14_ebr_rm33_mount", "optic_mount")],
        parents=[P("picatinny_receiver_front", RM33_RAIL_ANCHOR, True, railSpanMin=-2, railSpanMax=2, defaultStep=-4)],
        sockets=[S("m14_rmr_footprint", RMR_FOOTPRINT)],
        internalStats=dict(aimSpeed=-0.1, massPositionMeters=0.02),
    ),
    dict(
        defName="HDG_M14_Optic_RMR",
        slot="optic",
        shared=True,
        massKg=0.034,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="Lumicon RMR reflex sight",
        description="Compact ruggedized open-reflex sight with a crisp illuminated aiming dot for fast target acquisition.",
        layers=[L("g_m14_ebr_rmr", "optic")],
        parents=[P("m14_rmr_footprint", RMR_FOOTPRINT, True)],
        sight="Reflex",
        internalStats=dict(aimSpeed=2.0, aimStability=1.0, massPositionMeters=0.02),
    ),

    # ---- magazines
    dict(
        defName="HDG_M14_Magazine_20",
        slot="magazine",
        massKg=0.24,
        capacity=20,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="20-round M14 magazine",
        description="Standard 20-round double-stack steel box magazine for 7.62x51mm NATO cartridges.",
        layers=[L("g_m14_mag_20", "magazine")],
        parents=[P("m14_magwell", MAGWELL, True)],
        magazineRound=(1148, 128),
        # Straight-line double-stack column centered inside Mag20's -5.45 deg body, rounds perpendicular to magazine walls.
        magazineStackSpec=dict(top_center=(1161, 224), bottom_center=(1188, 514), angle=-5.45),
        internalStats=dict(massPositionMeters=0.01),
    ),
    dict(
        defName="HDG_M14_Magazine_30",
        slot="magazine",
        massKg=0.34,
        capacity=30,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="30-round M14 magazine",
        description="Extended 30-round steel box magazine holding ten extra 7.62x51mm cartridges at the cost of extra bulk.",
        # Cant the straight 30-round body forward by -5.5 deg to match the 20-round magazine's angle in the magwell.
        layers=[L("g_m14_mag_30", "magazine", rotation=-5.5, offsetAdjust=(16, 4))],
        parents=[P("m14_magwell", MAGWELL, True)],
        magazineRound=(1148, 128),
        # Straight-line double-stack column centered inside the -5.5 deg canted Mag30 body, rounds perpendicular to magazine walls.
        magazineStackSpec=dict(top_center=(1163, 224), bottom_center=(1204, 646), angle=-5.5),
        internalStats=dict(aimSpeed=-0.8, momentOfInertia=0.003, massPositionMeters=0.01),
    ),
]


def fmt_pt(p):
    return f"{p[0]:g},{p[1]:g}"


def write_xml():
    manifest = json.load(open(MANIFEST, encoding="utf-8"))
    mparts = manifest["parts"]

    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        '<!-- Generated by ArtSource/M14Vector/build_defs.py from manifest.json. Edit the script, not this file. -->',
        '<Defs>',
    ]

    for part in PARTS:
        lines.append('  <Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef>')
        lines.append(f'    <defName>{part["defName"]}</defName>')
        lines.append(f'    <label>{escape(part["label"])}</label>')
        lines.append(f'    <description>{escape(part["description"])}</description>')
        lines.append(f'    <family>{FAMILY}</family>')
        if part.get("shared"):
            lines.append('    <shared>true</shared>')
        lines.append(f'    <slot>{part["slot"]}</slot>')
        if part.get("requiredResearch"):
            req = "".join(f"<li>{r}</li>" for r in part["requiredResearch"])
            lines.append(f'    <requiredResearch>{req}</requiredResearch>')
        if part.get("massKg"):
            lines.append(f'    <massKg>{part["massKg"]:g}</massKg>')
        if part.get("barrelLengthInches"):
            lines.append(f'    <barrelLengthInches>{part["barrelLengthInches"]:g}</barrelLengthInches>')
        if part.get("gasDrive"):
            lines.append(f'    <gasDrive>{part["gasDrive"]:g}</gasDrive>')
        if part.get("bufferMass"):
            lines.append(f'    <bufferMass>{part["bufferMass"]:g}</bufferMass>')
        if part.get("gasSystem"):
            lines.append('    <gasSystem>true</gasSystem>')
        if part.get("adjustableGas"):
            lines.append('    <adjustableGas>true</adjustableGas>')
        if "burst" in part:
            lines.append(f'    <burst>{part["burst"]}</burst>')
        if part.get("capacity"):
            lines.append(f'    <capacity>{part["capacity"]}</capacity>')
        if part.get("required"):
            lines.append('    <required>true</required>')
        if part.get("ejectionPort"):
            lines.append(f'    <ejectionPort>{fmt_pt(part["ejectionPort"])}</ejectionPort>')
        if part.get("chamberRound"):
            lines.append(f'    <chamberRound>{fmt_pt(part["chamberRound"])}</chamberRound>')
        if part.get("muzzle"):
            lines.append(f'    <muzzle>{fmt_pt(part["muzzle"])}</muzzle>')
        if part.get("magazineRound"):
            lines.append(f'    <magazineRound>{fmt_pt(part["magazineRound"])}</magazineRound>')
        if part.get("sight"):
            lines.append(f'    <sight><kind>{part["sight"]}</kind></sight>')
        if part.get("muzzleDevice"):
            md = part["muzzleDevice"]
            lines.append('    <muzzleDevice>')
            lines.append(f'      <flashSuppression>{md["flashSuppression"]:g}</flashSuppression>')
            lines.append(f'      <coneSpread>{md["coneSpread"]:g}</coneSpread>')
            lines.append(f'      <blastGainDb>{md["blastGainDb"]:g}</blastGainDb>')
            if md.get("baffled"):
                lines.append('      <baffled>true</baffled>')
            if md.get("brake"):
                lines.append('      <brake>true</brake>')
            if md.get("jets"):
                lines.append('      <jets>')
                for angle, strength in md["jets"]:
                    lines.append(f'        <li><angle>{angle:g}</angle><strength>{strength:g}</strength></li>')
                lines.append('      </jets>')
            lines.append('    </muzzleDevice>')
        if part.get("stock"):
            st = part["stock"]
            inner = "".join(f"<{k}>{str(v).lower() if isinstance(v, bool) else f'{v:g}'}</{k}>" for k, v in st.items())
            lines.append(f'    <stock>{inner}</stock>')
        if part.get("internalStats"):
            inner = "".join(f"<{k}>{v:g}</{k}>" for k, v in part["internalStats"].items())
            lines.append(f'    <internalStats>{inner}</internalStats>')

        # Straight-line magazine stack (M14 box magazines are straight, not curved like 5.56 STANAG).
        if part.get("magazineStackSpec"):
            spec = part["magazineStackSpec"]
            tx, ty = spec["top_center"]
            bx, by = spec["bottom_center"]
            ang = spec.get("angle", 0.0)
            cap = part["capacity"]
            lines.append('    <magazineStack>')
            lines.append(f'      <roundSize>{ROUND_DRAW_SIZE[0]},{ROUND_DRAW_SIZE[1]}</roundSize>')
            lines.append(f'      <roundRotation>{ROUND_ROTATION}</roundRotation>')
            lines.append(f'      <roundSourceRect>{ROUND_SOURCE_RECT[0]},{ROUND_SOURCE_RECT[1]},{ROUND_SOURCE_RECT[2]},{ROUND_SOURCE_RECT[3]}</roundSourceRect>')
            lines.append('      <rounds>')
            for k in range(cap):
                t = k / (cap - 1) if cap > 1 else 0.0
                px = tx + (bx - tx) * t
                py = ty + (by - ty) * t
                lines.append(f'        <li>{px:.1f},{py:.1f},{ang:.2f}</li>')
            lines.append('      </rounds>')
            lines.append('    </magazineStack>')

        # Layers
        lines.append('    <layers>')
        for lay in part["layers"]:
            mp = mparts[lay["key"]]
            tex_name = os.path.splitext(mp["file"])[0]
            sr = lay.get("sourceRect")
            adj = lay.get("offsetAdjust", (0, 0))
            ox = (mp["x"] + sr[0] if sr else mp["x"]) + adj[0]
            oy = (mp["y"] + sr[1] if sr else mp["y"]) + adj[1]
            ow = sr[2] if sr else mp["w"]
            oh = sr[3] if sr else mp["h"]
            lines.append('      <li>')
            lines.append(f'        <texPath>{TEX}{tex_name}</texPath>')
            lines.append(f'        <offset>{ox:g},{oy:g}</offset>')
            lines.append(f'        <size>{ow:g},{oh:g}</size>')
            lines.append(f'        <layer>{LAYER[lay["role"]]:g}</layer>')
            if lay.get("rotation"):
                lines.append(f'        <rotation>{lay["rotation"]:g}</rotation>')
            if sr:
                lines.append(f'        <sourceRect>{sr[0]:g},{sr[1]:g},{sr[2]:g},{sr[3]:g}</sourceRect>')
            if lay.get("motion"):
                lines.append(f'        <motion>{lay["motion"]}</motion>')
            if lay.get("pivot"):
                lines.append(f'        <pivot>{fmt_pt(lay["pivot"])}</pivot>')
            lines.append('      </li>')
        lines.append('    </layers>')

        # Parents
        if part.get("parents"):
            lines.append('    <parents>')
            for par in part["parents"]:
                lines.append('      <li>')
                lines.append(f'        <type>{par["type"]}</type>')
                if par.get("positions"):
                    lines.append('        <positions>true</positions>')
                if par.get("anchor"):
                    lines.append(f'        <anchor>{fmt_pt(par["anchor"])}</anchor>')
                if par.get("loose"):
                    lt = "".join(f"<li>{x}</li>" for x in par["loose"])
                    lines.append(f'        <looseTypes>{lt}</looseTypes>')
                    lines.append(f'        <loosePenalty>{par["penalty"]:g}</loosePenalty>')
                if par.get("railSpanMin") is not None:
                    lines.append(f'        <railSpanMin>{par["railSpanMin"]}</railSpanMin>')
                if par.get("railSpanMax") is not None:
                    lines.append(f'        <railSpanMax>{par["railSpanMax"]}</railSpanMax>')
                if par.get("defaultStep") is not None:
                    lines.append(f'        <defaultStep>{par["defaultStep"]}</defaultStep>')
                lines.append('      </li>')
            lines.append('    </parents>')

        # Sockets
        if part.get("sockets"):
            lines.append('    <sockets>')
            for sock in part["sockets"]:
                extra = ""
                if sock.get("capacity", 1) != 1:
                    extra += f'<capacity>{sock["capacity"]}</capacity>'
                if sock.get("stepPixels"):
                    extra += f'<stepPixels>{sock["stepPixels"]:g}</stepPixels>'
                if sock.get("minStep") is not None:
                    extra += f'<minStep>{sock["minStep"]}</minStep>'
                if sock.get("maxStep") is not None:
                    extra += f'<maxStep>{sock["maxStep"]}</maxStep>'
                if sock.get("railTrack"):
                    extra += f'<railTrack>{sock["railTrack"]}</railTrack>'
                if sock.get("trackOriginStep") is not None:
                    extra += f'<trackOriginStep>{sock["trackOriginStep"]}</trackOriginStep>'
                if sock.get("isStockTube"):
                    extra += '<isStockTube>true</isStockTube>'
                lines.append(f'      <li><type>{sock["type"]}</type><point>{fmt_pt(sock["point"])}</point>{extra}</li>')
            lines.append('    </sockets>')

        lines.append('  </Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef>')
        lines.append('')

    lines.append('</Defs>')
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print(f"Wrote {len(PARTS)} M14 parts to {OUT}")


if __name__ == "__main__":
    write_xml()
