"""Write the M14 graph part Defs from ArtSource/FullTextures/Weapons/ModularGraph/M14/manifest.json.

Image offsets and sizes come from the extraction manifest so the Defs stay in step with the
vector source. Sockets, links, draw layers, magazine stacks and part stats are declared below.

Usage:
    python -I ArtSource/M14Vector/build_defs.py
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, fold, variant, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_M14.xml")
TEX = "Weapons/ModularGraph/M14/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M14")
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
    "scope_mount": 15,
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
MUZZLE_16 = (2251, 183)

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
# Receiver scope mount: 13 slots at 24.05 px, middle of the first at x 1003.4, top y = 86 -> socket y = 91 (extra_art.py).
MOUNT_SLOT = lambda k: (round(1003.4 + 24.05 * k, 1), 91)

EJECTION_PORT = (1160, 178)
# Top-left of the unrotated 28x166 bullet quad so the rotated horizontal 166x28 round sits in the barrel chamber
# (x = 1268..1434, y = 169..197, centered at 1351,183) right ahead of the closed bolt face (x = 1268).
CHAMBER_ROUND = (1337, 100)
TRIGGER_PIVOT = (936, 250)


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
            # Clamped fixed onto the rear of the handguard top rail by two screws.
            P("picatinny_handguard_top", EBR_HG_TOP_RAIL, True, screws=[(1382, 125), (1516, 125)], clamp=(1306, 1543),
              fixedStep=True),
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
        parents=[P("picatinny_receiver_front", RM33_RAIL_ANCHOR, True, defaultStep=-4, screws=[(1157, 95), (1232, 95)],
                   clamp=(1137, 1247), otherRails=["picatinny_handguard_top"])],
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
PARTS = fold(PARTS, "HDG_M14_", {
    "Receiver": (["Bolt", "OpRod"], dict(
        description="Forged steel receiver with a rotating bolt and the operating rod that drives it along the right side. The aperture rear sight adjusts for range and wind, and a clip guide ahead of it lets loose rounds be pushed straight into the magazine.")),
})

MID, HIGH = ["HelodMidAutomaticRifle"], ["HelodHighAutomaticRifle"]
# Civilian and special models: the rifle sold to target shooters, the short scout rifle and the scoped rifle.
PARTS += [
    variant(PARTS, "HDG_M14_TriggerGroup", "HDG_M14_TriggerGroup_Semi", burst=1, internalStats=dict(aimStability=1.0),
            requiredResearch=["HelodLowAutomaticRifle"], label="M14 semi-automatic trigger group",
            description="Trigger group of the rifle sold to civilians and issued to most squads. The selector shaft is gone, so nothing trips the sear while the bolt is moving, and the hammer hooks are stoned for a clean two-stage pull."),
    variant(PARTS, "HDG_M14_Barrel_22", "HDG_M14_Barrel_22_Match", massKg=1.32, requiredResearch=MID,
            internalStats=dict(mechanicalPrecision=7.0, aimSpeed=-2.3, momentOfInertia=0.017, massPositionMeters=0.22, lengthExtensionMeters=0.56),
            label="M14 22-inch match barrel",
            description="Thicker 22-inch barrel, air-gauged along its length and cut to a tight chamber for target shooting. The extra steel keeps it from wandering as it heats, and it can be felt at the end of a long march."),
    variant(PARTS, "HDG_M14_Barrel_18", "HDG_M14_Barrel_16", massKg=0.9, barrelLengthInches=16.25, gasDrive=1.18, requiredResearch=MID,
            layers=[L("g_m14_barrel_16", "barrel")], muzzle=MUZZLE_16, sockets=[S("m14_gas_port_short", GAS_PORT)],
            internalStats=dict(mechanicalPrecision=3.0, aimSpeed=1.8, momentOfInertia=0.005, massPositionMeters=0.15, lengthExtensionMeters=0.41),
            label="M14 16-inch barrel",
            description="Barrel cut to just over 16 inches, ending right ahead of the gas cylinder. It has no thread of its own: the brake is part of the lock that holds the cylinder on."),
    dict(
        defName="HDG_M14_GasSystem_Short", slot="gas_system", massKg=0.4, gasSystem=True, requiredResearch=MID,
        label="M14 gas system with muzzle brake",
        description="Gas cylinder whose lock ring carries on past the muzzle as a slotted brake with the front sight on top. The gas port is opened up a little, since the short barrel leaves less time to push the piston.",
        layers=[L("g_m14_gas_system_16", "gas_system"), L("g_m14_gas_front_band", "gas_front_band")],
        parents=[P("m14_gas_port_short", GAS_PORT, True)], sight="IronFront", muzzle=(2395, 183),
        muzzleDevice=dict(flashSuppression=0.15, coneSpread=8, blastGainDb=3, jets=[(90, 0.8), (-90, 0.8)]),
        internalStats=dict(recoilImpulse=-1.2, muzzleRise=-1.3, aimSpeed=-0.3, massPositionMeters=0.3, lengthExtensionMeters=0.06)),
    variant(PARTS, "HDG_M14_Stock_Wood", "HDG_M14_Stock_Synthetic", massKg=1.02, requiredResearch=MID,
            layers=[dict(lay, key="g_m14_stock_synthetic") if lay["key"] == "g_m14_stock_wood" else lay
                    for lay in next(p for p in PARTS if p["defName"] == "HDG_M14_Stock_Wood")["layers"]],
            internalStats=dict(aimStability=3.0, mechanicalPrecision=1.0, momentOfInertia=0.008, aimSpeed=0.8, massPositionMeters=-0.10),
            label="M14 fiberglass stock",
            description="Black fiberglass stock in the shape of the walnut one. Wood swells in the jungle and pushes against the receiver; this does not, so the rifle keeps its zero through the rains."),
    variant(PARTS, "HDG_M14_Handguard_Wood", "HDG_M14_Handguard_Synthetic", requiredResearch=MID, massKg=0.13,
            layers=[L("g_m14_handguard_synthetic", "handguard")], label="M14 black handguard",
            description="Upper handguard molded in black fiberglass to match the synthetic stock. It clips to the barrel and carries off the shimmer of heat that would blur the sights."),
    dict(
        defName="HDG_M14_ScopeMount", slot="top_rail", massKg=0.2, requiredResearch=HIGH,
        label="M14 receiver scope mount",
        description="Steel mount held by one large screw in the groove on the left of the receiver and by a block in the clip guide. A short MIL-STD-1913 rail sits high enough to leave the iron sights usable underneath.",
        layers=[L("g_m14_scope_mount", "scope_mount")], parents=[P("m14_stripper_clip", STRIPPER_CLIP, True)],
        sockets=[S("picatinny_receiver_front", MOUNT_SLOT(11), stepPixels=24.05, minStep=-11, maxStep=1, railTrack="receiver_top", trackOriginStep=11),
                 S("picatinny_receiver_rear", MOUNT_SLOT(1), stepPixels=24.05, minStep=-1, maxStep=11, railTrack="receiver_top", trackOriginStep=1)],
        internalStats=dict(momentOfInertia=0.001, aimSpeed=-0.4, massPositionMeters=0.03)),
]


def write_xml():
    with open(MANIFEST, encoding="utf-8") as f:
        manifest = json.load(f)
    write_parts_xml(PARTS, manifest["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M14Vector/build_defs.py",
                    round_stack=dict(draw_size=ROUND_DRAW_SIZE, rotation=ROUND_ROTATION, source_rect=ROUND_SOURCE_RECT))


if __name__ == "__main__":
    write_xml()
