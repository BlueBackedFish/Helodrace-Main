"""Write the modular Sig Sauer P320 graph part Defs (33 parts: Compact RXP, M17 Tan,
4.7" Full-Size, Threaded Barrels, 15/17/21/30rd Mags, Flat Trigger, ROMEO1PRO/RMR,
SRD9 Suppressor, X300/TLR-7X/DBAL-PL, Flux Raider Black/Tan Chassis + Stock)
from ArtSource/FullTextures/Weapons/ModularGraph/P320/manifest.json.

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
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "P320")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "P320"

# Draw order on the 640x490 P320 canvas (higher layers cover lower ones).
LAYER = {
    "grip_inner": 1,
    "front_mag": 3.5,
    "follower": 2,
    "magazine_rounds": 3,
    "magazine": 4,
    "recoil_spring": 5,
    "fcu": 6,
    "trigger": 7,
    "slide_inner": 8,
    "striker": 8.5,
    "barrel": 9,
    "muzzle": 9.2,
    "optic_cover": 9.3,
    "slide": 9.5,
    "optic_slide": 9.6,
    "extractor": 9.7,
    "front_sight": 9.8,
    "rear_sight": 9.8,
    "grip": 10,
    "takedown_lever": 10.5,
    "mag_catch": 10.6,
    "slide_catch": 11,
    "stock": 11.2,
    "flux_up": 11.5,
    "rail_bottom": 11.8,
    "optic_mount": 19.4,
    "optic": 19.5,
}

# Socket points on the shared 640x490 canvas (BORE_Y = 145, scale = 24.04592 px/cm).
SLIDE_SEAT = (336, 172)
BARREL_SEAT = (380, 145)
RECOIL_SPRING_SEAT = (446, 188)
MUZZLE_39 = (537.9, 145)
MUZZLE_39_TH = (555.9, 145)
MUZZLE_47 = (556.9, 145)
MUZZLE_47_TH = (574.9, 145)
TRIGGER_SEAT = (315.6, 207.8)
GRIP_SEAT = (250, 265)
MAGWELL = (226, 205)
SLIDE_CATCH_SEAT = (284, 186)
TAKEDOWN_SEAT = (347, 190)
MAG_CATCH_SEAT = (254, 273)
STRIKER_SEAT = (218, 148)
EXTRACTOR_SEAT = (228, 142)
FRONT_SIGHT_SEAT_39 = (514, 118)
FRONT_SIGHT_SEAT_47 = (533, 118)
REAR_SIGHT_SEAT = (169, 118)
OPTIC_SEAT = (239, 122)
BOTTOM_RAIL_SEAT = (468, 224)
FLUX_BOTTOM_RAIL_SEAT = (588, 245)
FLUX_TOP_RAIL_SEAT = (72, 73)
FLUX_TOP_RAIL_REAR = (48, 73)
T2_FOOTPRINT_SEAT = (72, 55)
FLUX_FRONT_MAG_SEAT = (420, 310)
FLUX_STOCK_SEAT = (160, 228)

EJECTION_PORT = (344, 134)
CHAMBER_ROUND = (318, 109.5)
MAGAZINE_ROUND = (224, 152.5)
FIRING_HAND = (206, 260)

ROUND_STACK = dict(
    draw_size=(24, 71),
    rotation=90,
    source_rect=(117, 96, 22, 64),
)


def _grip_sockets(bottom_rail_pt=BOTTOM_RAIL_SEAT):
    return [
        S("p320_takedown_lever", TAKEDOWN_SEAT),
        S("picatinny_handguard_bottom", bottom_rail_pt, stepPixels=24, minStep=-1, maxStep=1,
          railTrack="hg_bottom", trackOriginStep=0),
    ]


def _slide_sockets(front_sight_pt=FRONT_SIGHT_SEAT_39):
    return [
        S("p320_striker", STRIKER_SEAT),
        S("p320_extractor", EXTRACTOR_SEAT),
        S("p320_front_sight", front_sight_pt),
        S("p320_rear_sight", REAR_SIGHT_SEAT),
        S("p320_optic", OPTIC_SEAT),
    ]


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
        layers=[L("g_p320_fcu", "fcu")],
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
        layers=[L("g_p320_slide_catch", "slide_catch")],
        parents=[P("p320_slide_catch", SLIDE_CATCH_SEAT, True)],
        internalStats=dict(operatingReliability=0.001),
    ),

    # ---- Grip Modules / Chassis (MagCatch integrated directly into grip module layers!)
    dict(
        defName="HDG_P320_GripModule",
        slot="pistol_grip",
        required=True,
        massKg=0.15,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 Compact grip module",
        description="Textured polymer P320 Compact grip module with integrated reversible magazine catch and 3-slot underbarrel Picatinny rail.",
        layers=[L("g_p320_grip_inner", "grip_inner"), L("g_p320_grip", "grip"), L("g_p320_mag_catch", "mag_catch")],
        parents=[P("p320_grip_module", GRIP_SEAT, True)],
        sockets=_grip_sockets(),
        internalStats=dict(aimStability=1.5),
    ),
    dict(
        defName="HDG_P320_GripModule_M17Tan",
        slot="pistol_grip",
        required=True,
        massKg=0.16,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="M17 coyote tan grip module",
        description="Coyote tan M17 polymer grip module with integrated magazine catch and underbarrel Picatinny rail.",
        layers=[L("g_p320_grip_inner_m17tan", "grip_inner"), L("g_p320_grip_m17tan", "grip"), L("g_p320_mag_catch", "mag_catch")],
        parents=[P("p320_grip_module", GRIP_SEAT, True)],
        sockets=_grip_sockets(),
        internalStats=dict(aimStability=1.6),
    ),
    dict(
        defName="HDG_P320_FluxRaider",
        slot="pistol_grip",
        required=True,
        massKg=0.42,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="Flux Raider P320 chassis",
        description="Black PDW chassis housing the P320 Fire Control Unit with a forward spare magazine well, top optic Picatinny rail, side brace rails, and underbarrel Picatinny rail.",
        layers=[L("g_p320_flux_down", "grip"), L("g_p320_flux_up", "flux_up")],
        parents=[P("p320_grip_module", GRIP_SEAT, True)],
        sockets=[
            S("p320_flux_stock", FLUX_STOCK_SEAT, stepPixels=48, minStep=-5, maxStep=0, isStockTube=True),
            S("p320_flux_front_mag", FLUX_FRONT_MAG_SEAT),
            S("picatinny_receiver_front", FLUX_TOP_RAIL_SEAT, stepPixels=24, minStep=-2, maxStep=2,
              railTrack="receiver_top", trackOriginStep=2),
            S("picatinny_receiver_rear", FLUX_TOP_RAIL_REAR, stepPixels=24, minStep=-1, maxStep=3,
              railTrack="receiver_top", trackOriginStep=1),
            S("picatinny_handguard_bottom", FLUX_BOTTOM_RAIL_SEAT, stepPixels=24, minStep=-2, maxStep=1,
              railTrack="hg_bottom", trackOriginStep=2),
        ],
        internalStats=dict(aimStability=4.5, recoilImpulse=-0.25, aimSpeed=-1.5),
    ),
    dict(
        defName="HDG_P320_FluxRaider_Tan",
        slot="pistol_grip",
        required=True,
        massKg=0.42,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="Flux Raider tan P320 chassis",
        description="Coyote tan PDW chassis housing the P320 Fire Control Unit with a forward spare magazine well, top optic Picatinny rail, side brace rails, and underbarrel Picatinny rail.",
        layers=[L("g_p320_flux_tan_down", "grip"), L("g_p320_flux_tan_up", "flux_up")],
        parents=[P("p320_grip_module", GRIP_SEAT, True)],
        sockets=[
            S("p320_flux_stock", FLUX_STOCK_SEAT, stepPixels=48, minStep=-5, maxStep=0, isStockTube=True),
            S("p320_flux_front_mag", FLUX_FRONT_MAG_SEAT),
            S("picatinny_receiver_front", FLUX_TOP_RAIL_SEAT, stepPixels=24, minStep=-2, maxStep=2,
              railTrack="receiver_top", trackOriginStep=2),
            S("picatinny_receiver_rear", FLUX_TOP_RAIL_REAR, stepPixels=24, minStep=-1, maxStep=3,
              railTrack="receiver_top", trackOriginStep=1),
            S("picatinny_handguard_bottom", FLUX_BOTTOM_RAIL_SEAT, stepPixels=24, minStep=-2, maxStep=1,
              railTrack="hg_bottom", trackOriginStep=2),
        ],
        internalStats=dict(aimStability=4.5, recoilImpulse=-0.25, aimSpeed=-1.5),
    ),
    dict(
        defName="HDG_P320_FluxStock",
        slot="stock",
        required=False,
        massKg=0.28,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="Flux Raider retractable stock",
        description="Spring-deployed dual-rod steel stock sliding along the Flux Raider P320 chassis rails for shoulder-fired stability.",
        layers=[L("g_p320_flux_stock", "stock")],
        parents=[P("p320_flux_stock", FLUX_STOCK_SEAT, True, defaultStep=0)],
        internalStats=dict(muzzleRise=-1.4, aimStability=6.0, aimSpeed=3.0),
    ),

    # ---- rotating takedown lever
    dict(
        defName="HDG_P320_TakedownLever",
        slot="takedown_lever",
        required=False,
        massKg=0.02,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 takedown lever",
        description="Rotating steel takedown lever locking the Fire Control Unit and barrel cam lug into the polymer grip module for tool-free field stripping.",
        layers=[L("g_p320_takedown_lever", "takedown_lever")],
        parents=[P("p320_takedown_lever", TAKEDOWN_SEAT, True)],
    ),

    # ---- Flux Raider forward spare magazines (17 / 21 / 30 rounds)
    dict(
        defName="HDG_P320_FrontMag17",
        slot="front_magazine",
        required=False,
        massKg=0.22,
        reloadTimeFactor=0.68,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="17-round Flux Raider spare magazine",
        description="17-round spare 9x19mm magazine seated in the forward magazine well of the Flux Raider chassis, doubling as an angled foregrip.",
        layers=[L("g_p320_front_mag17", "front_mag")],
        parents=[P("p320_flux_front_mag", FLUX_FRONT_MAG_SEAT, True)],
        internalStats=dict(aimStability=1.2),
    ),
    dict(
        defName="HDG_P320_FrontMag21",
        slot="front_magazine",
        required=False,
        massKg=0.26,
        reloadTimeFactor=0.65,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="21-round Flux Raider spare magazine",
        description="21-round extended spare 9x19mm magazine seated in the forward magazine well of the Flux Raider chassis.",
        layers=[L("g_p320_front_mag21", "front_mag")],
        parents=[P("p320_flux_front_mag", FLUX_FRONT_MAG_SEAT, True)],
        internalStats=dict(aimStability=1.5),
    ),
    dict(
        defName="HDG_P320_FrontMag30",
        slot="front_magazine",
        required=False,
        massKg=0.35,
        reloadTimeFactor=0.62,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="30-round Flux Raider spare magazine",
        description="30-round extended spare 9x19mm stick magazine seated in the forward magazine well of the Flux Raider chassis.",
        layers=[L("g_p320_front_mag30", "front_mag")],
        parents=[P("p320_flux_front_mag", FLUX_FRONT_MAG_SEAT, True)],
        internalStats=dict(aimStability=1.8, aimSpeed=-0.5),
    ),

    # ---- PointSight T2 low Picatinny mount + T2 reflex sight (separate optic_mount -> optic!)
    dict(
        defName="HDG_P320_OpticMount_T2Low",
        slot="optic_mount",
        required=False,
        shared=True,
        massKg=0.04,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="PointSight T2 low Picatinny mount",
        description="Low-profile Picatinny rail mount with Aimpoint Micro T2 footprint.",
        layers=[L("g_p320_optic_mount_t2", "optic_mount")],
        parents=[P("picatinny_receiver_front", FLUX_TOP_RAIL_SEAT, True, defaultStep=0)],
        sockets=[S("p320_t2_footprint", T2_FOOTPRINT_SEAT)],
    ),
    dict(
        defName="HDG_P320_Optic_T2",
        slot="optic",
        required=False,
        shared=True,
        massKg=0.10,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="PointSight T2 reflex sight",
        description="Compact tube reflex sight mounting onto an Aimpoint Micro T2 footprint mount.",
        layers=[L("g_p320_optic_t2", "optic")],
        parents=[P("p320_t2_footprint", T2_FOOTPRINT_SEAT, True)],
        sight="Reflex",
        internalStats=dict(aimSpeed=8.5, mechanicalPrecision=7.0, identificationDistanceMeters=55),
    ),

    # ---- Slides (4 variants: 3.9" Compact Black/Tan, 4.7" Full-Size Black/M17 Tan)
    dict(
        defName="HDG_P320_Slide",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.27,
        blowback=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 RXP Compact slide",
        description="Nitron-finished stainless steel 3.9-inch P320 Compact slide machined with wide angled front and rear cocking serrations and a factory optic cut.",
        layers=[L("g_p320_slide_inner", "slide_inner", "BoltCarrier"), L("g_p320_slide", "slide", "BoltCarrier")],
        parents=[P("p320_slide", SLIDE_SEAT, True)],
        sockets=_slide_sockets(FRONT_SIGHT_SEAT_39),
        internalStats=dict(operatingReliability=0.003, momentOfInertia=0.002, aimSpeed=-0.5),
    ),
    dict(
        defName="HDG_P320_Slide_M17Tan",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.27,
        blowback=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 Compact tan slide",
        description="Coyote PVD-finished 3.9-inch P320 Compact slide with wide angled cocking serrations and a factory optic cut.",
        layers=[L("g_p320_slide_inner_m17tan", "slide_inner", "BoltCarrier"), L("g_p320_slide_m17tan", "slide", "BoltCarrier")],
        parents=[P("p320_slide", SLIDE_SEAT, True)],
        sockets=_slide_sockets(FRONT_SIGHT_SEAT_39),
        internalStats=dict(operatingReliability=0.003, momentOfInertia=0.002, aimSpeed=-0.5),
    ),
    dict(
        defName="HDG_P320_Slide47",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.31,
        blowback=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 4.7-inch full-size slide",
        description="Nitron-finished 4.7-inch full-size P320 stainless steel slide with extended sight radius, angled cocking serrations, and optic cut.",
        layers=[L("g_p320_slide47_inner", "slide_inner", "BoltCarrier"), L("g_p320_slide47", "slide", "BoltCarrier")],
        parents=[P("p320_slide", SLIDE_SEAT, True)],
        sockets=_slide_sockets(FRONT_SIGHT_SEAT_47),
        internalStats=dict(operatingReliability=0.004, momentOfInertia=0.003, aimSpeed=-0.8),
    ),
    dict(
        defName="HDG_P320_Slide47_M17Tan",
        slot="slide",
        actsAs=["bolt"],
        required=True,
        massKg=0.31,
        blowback=True,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="M17 tan 4.7-inch slide",
        description="Coyote PVD-finished M17 service 4.7-inch full-size slide with extended sight radius, angled cocking serrations, and optic cut.",
        layers=[L("g_p320_slide47_inner_m17tan", "slide_inner", "BoltCarrier"), L("g_p320_slide47_m17tan", "slide", "BoltCarrier")],
        parents=[P("p320_slide", SLIDE_SEAT, True)],
        sockets=_slide_sockets(FRONT_SIGHT_SEAT_47),
        internalStats=dict(operatingReliability=0.004, momentOfInertia=0.003, aimSpeed=-0.8),
    ),

    # ---- slide internals & iron sights
    dict(
        defName="HDG_P320_Striker",
        slot="firing_pin",
        required=True,
        massKg=0.02,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 striker assembly",
        description="Spring-loaded stainless striker firing pin and removable rear slide backplate retained inside the P320 slide.",
        layers=[L("g_p320_striker", "striker", "BoltCarrier")],
        parents=[P("p320_striker", STRIKER_SEAT, True)],
        internalStats=dict(operatingReliability=0.002),
    ),
    dict(
        defName="HDG_P320_Extractor",
        slot="extractor",
        required=True,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 extractor assembly",
        description="External pivoting steel extractor claw and coil spring guide seated in the right wall of the P320 slide.",
        layers=[L("g_p320_extractor", "extractor", "BoltCarrier")],
        parents=[P("p320_extractor", EXTRACTOR_SEAT, True)],
        internalStats=dict(operatingReliability=0.002),
    ),
    dict(
        defName="HDG_P320_FrontSight",
        slot="front_sight",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="X-RAY3 suppressor-height front sight",
        description="High-visibility dovetail steel front blade with bright white aiming dot, tall enough to co-witness through a slide-mounted reflex optic.",
        layers=[L("g_p320_front_sight", "front_sight", "BoltCarrier")],
        parents=[P("p320_front_sight", FRONT_SIGHT_SEAT_39, True)],
        sight="IronFront",
    ),
    dict(
        defName="HDG_P320_RearSight",
        slot="rear_sight",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="X-RAY3 suppressor-height rear sight",
        description="Steel dovetail rear notch sight with dual white reference dots, co-witnessing with slide-mounted reflex sights.",
        layers=[L("g_p320_rear_sight", "rear_sight", "BoltCarrier")],
        parents=[P("p320_rear_sight", REAR_SIGHT_SEAT, True)],
        sight="IronRear",
    ),

    # ---- Barrels (4 variants: 3.9", 3.9" threaded, 4.7", 4.7" threaded — all with TiltingBarrel!)
    dict(
        defName="HDG_P320_Barrel",
        slot="barrel",
        required=True,
        massKg=0.11,
        barrelLengthInches=3.9,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 3.9-inch barrel",
        description="Compact 3.9-inch 9x19mm carbon-steel barrel with Nitron finish and Browning tilting lockup hood.",
        layers=[L("g_p320_barrel", "barrel", "TiltingBarrel", (520, 145), swing=-2.0, travel=3)],
        parents=[P("p320_barrel", BARREL_SEAT, True)],
        muzzle=MUZZLE_39,
        internalStats=dict(mechanicalPrecision=1.5, momentOfInertia=0.001),
    ),
    dict(
        defName="HDG_P320_Barrel39Threaded",
        slot="barrel",
        required=True,
        massKg=0.12,
        barrelLengthInches=4.3,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 3.9-inch threaded barrel",
        description="Compact 9x19mm barrel extended with 1/2x28 muzzle threads for 9mm suppressors and thread protectors.",
        layers=[L("g_p320_barrel39_threaded", "barrel", "TiltingBarrel", (520, 145), swing=-2.0, travel=3)],
        parents=[P("p320_barrel", BARREL_SEAT, True)],
        sockets=[S("ar15_9mm_muzzle_thread", MUZZLE_39_TH)],
        muzzle=MUZZLE_39_TH,
        internalStats=dict(mechanicalPrecision=1.8, momentOfInertia=0.001),
    ),
    dict(
        defName="HDG_P320_Barrel47",
        slot="barrel",
        required=True,
        massKg=0.13,
        barrelLengthInches=4.7,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 4.7-inch barrel",
        description="Full-size 4.7-inch 9x19mm service barrel offering higher muzzle velocity and tighter dispersion.",
        layers=[L("g_p320_barrel47", "barrel", "TiltingBarrel", (539, 145), swing=-1.8, travel=3)],
        parents=[P("p320_barrel", BARREL_SEAT, True)],
        muzzle=MUZZLE_47,
        internalStats=dict(mechanicalPrecision=2.5, momentOfInertia=0.002),
    ),
    dict(
        defName="HDG_P320_Barrel47Threaded",
        slot="barrel",
        required=True,
        massKg=0.14,
        barrelLengthInches=5.2,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 4.7-inch threaded barrel",
        description="Full-size 4.7-inch 9x19mm barrel with 1/2x28 threaded muzzle for mounting 9mm suppressors.",
        layers=[L("g_p320_barrel47_threaded", "barrel", "TiltingBarrel", (539, 145), swing=-1.8, travel=3)],
        parents=[P("p320_barrel", BARREL_SEAT, True)],
        sockets=[S("ar15_9mm_muzzle_thread", MUZZLE_47_TH)],
        muzzle=MUZZLE_47_TH,
        internalStats=dict(mechanicalPrecision=2.8, momentOfInertia=0.002),
    ),

    # ---- Muzzle devices (shared 1/2x28 9mm thread compatible with AR9 & P320!)
    dict(
        defName="HDG_P320_ThreadProtector",
        slot="muzzle",
        required=False,
        shared=True,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="9mm thread protector",
        description="Knurled steel thread protector safeguarding 1/2x28 pistol muzzle threads when shooting unsuppressed.",
        layers=[L("g_p320_muzzle_protector", "muzzle", "TiltingBarrel", (520, 145), swing=-2.0, travel=3)],
        parents=[P("ar15_9mm_muzzle_thread", MUZZLE_39_TH, True)],
    ),
    dict(
        defName="HDG_P320_Suppressor_SRD9",
        slot="muzzle",
        required=False,
        shared=True,
        massKg=0.34,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="Helvetic SRD9 suppressor",
        description="Direct-thread 9x19mm pistol suppressor with Nielsen booster assembly, cutting muzzle blast and flash.",
        layers=[L("g_p320_muzzle_srd9", "muzzle", "TiltingBarrel", (520, 145), swing=-2.0, travel=3)],
        parents=[P("ar15_9mm_muzzle_thread", MUZZLE_39_TH, True)],
        muzzle=(820, 145),
        extraXml=["<suppressed>true</suppressed>"],
        internalStats=dict(muzzleRise=-0.9, aimSpeed=-4.5, momentOfInertia=0.004),
    ),

    # ---- recoil spring & triggers (curved standard + adapted flat trigger!)
    dict(
        defName="HDG_P320_RecoilSpring",
        slot="recoil_spring",
        required=True,
        massKg=0.03,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 recoil spring assembly",
        description="Captive steel recoil guide rod and flat-wire return spring seated beneath the P320 barrel.",
        layers=[L("g_p320_recoil_spring", "recoil_spring", "Spring")],
        parents=[P("p320_recoil_spring", RECOIL_SPRING_SEAT, True)],
    ),
    dict(
        defName="HDG_P320_Trigger",
        slot="trigger_group",
        required=True,
        massKg=0.02,
        burst=1,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 curved striker trigger",
        description="Standard curved P320 striker-fired trigger with crisp break and short tactile reset.",
        layers=[L("g_p320_trigger", "trigger", "Trigger", TRIGGER_SEAT)],
        parents=[P("p320_trigger", TRIGGER_SEAT, True)],
    ),
    dict(
        defName="HDG_P320_Trigger_Flat",
        slot="trigger_group",
        required=True,
        massKg=0.02,
        burst=1,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 flat trigger",
        description="Straight X-Series flat-faced striker trigger offering consistent leverage and a cleaner 90-degree break.",
        layers=[L("g_p320_trigger_flat", "trigger", "Trigger", TRIGGER_SEAT)],
        parents=[P("p320_trigger", TRIGGER_SEAT, True)],
        internalStats=dict(mechanicalPrecision=1.2, aimSpeed=1.0),
    ),

    # ---- Magazines (15rd Compact, 17rd Full-Size, 21rd Extended, 30rd Extended)
    dict(
        defName="HDG_P320_Mag15",
        slot="magazine",
        required=False,
        massKg=0.09,
        capacity=15,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="15-round P320 Compact magazine",
        description="Flush-fitting 15-round double-stack 9x19mm steel magazine with polymer basepad for the P320 Compact.",
        layers=[L("g_p320_follower", "follower"), L("g_p320_magazine", "magazine")],
        parents=[P("p320_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        magazineStackSpec=dict(top_center=(236, 188), bottom_center=(192, 384), angle=-5.0),
        internalStats=dict(momentOfInertia=0.001),
    ),
    dict(
        defName="HDG_P320_Mag17",
        slot="magazine",
        required=False,
        massKg=0.10,
        capacity=17,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="17-round P320 magazine",
        description="Standard full-size 17-round double-stack 9x19mm steel magazine for the P320 and M17.",
        layers=[L("g_p320_follower", "follower"), L("g_p320_mag17", "magazine")],
        parents=[P("p320_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        magazineStackSpec=dict(top_center=(236, 188), bottom_center=(189, 398), angle=-5.0),
        internalStats=dict(momentOfInertia=0.0012),
    ),
    dict(
        defName="HDG_P320_Mag21",
        slot="magazine",
        required=False,
        massKg=0.12,
        capacity=21,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="21-round P320 extended magazine",
        description="Extended 21-round double-stack 9x19mm magazine with polymer sleeve extension.",
        layers=[L("g_p320_follower", "follower"), L("g_p320_mag21", "magazine")],
        parents=[P("p320_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        magazineStackSpec=dict(top_center=(236, 188), bottom_center=(183, 424), angle=-5.0),
        internalStats=dict(momentOfInertia=0.0018, aimSpeed=-0.4),
    ),
    dict(
        defName="HDG_P320_Mag30",
        slot="magazine",
        required=False,
        massKg=0.17,
        capacity=30,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="30-round P320 extended magazine",
        description="High-capacity 30-round extended 9x19mm stick magazine suited for sustained fire and Flux Raider PDW builds.",
        layers=[L("g_p320_follower", "follower"), L("g_p320_mag30", "magazine")],
        parents=[P("p320_magwell", MAGWELL, True)],
        magazineRound=MAGAZINE_ROUND,
        magazineStackSpec=dict(top_center=(236, 188), bottom_center=(171, 476), angle=-5.0),
        internalStats=dict(momentOfInertia=0.003, aimSpeed=-1.2),
    ),

    # ---- Slide Optics & Cover Plates (ROMEO1PRO, Black Cover, M17 Tan Cover)
    dict(
        defName="HDG_P320_ROMEO1PRO",
        slot="optic",
        required=False,
        massKg=0.03,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="ROMEO1PRO reflex sight",
        description="Ruggedized aircraft-aluminum miniature reflex sight mounted directly to the P320 slide cut, co-witnessing with X-RAY3 suppressor-height iron sights.",
        layers=[L("g_p320_optic", "optic_slide", "BoltCarrier")],
        parents=[P("p320_optic", OPTIC_SEAT, True)],
        sight="Reflex",
        internalStats=dict(aimSpeed=7.5, mechanicalPrecision=5.0, identificationDistanceMeters=45),
    ),
    dict(
        defName="HDG_P320_OpticCover",
        slot="optic",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="P320 slide optic cover plate",
        description="Flush black steel filler plate covering the P320 slide optic cut when running iron sights alone.",
        layers=[L("g_p320_optic_cover", "optic_cover", "BoltCarrier")],
        parents=[P("p320_optic", OPTIC_SEAT, True)],
    ),
    dict(
        defName="HDG_P320_OpticCover_M17Tan",
        slot="optic",
        required=False,
        massKg=0.01,
        requiredResearch=["HelodHighAutomaticRifle"],
        label="M17 tan slide optic cover plate",
        description="Coyote tan steel filler plate covering the M17/P320 slide optic cut when running iron sights alone.",
        layers=[L("g_p320_optic_cover_m17tan", "optic_cover", "BoltCarrier")],
        parents=[P("p320_optic", OPTIC_SEAT, True)],
    ),

    # ---- Underbarrel Picatinny Lights & Laser (adapted from existing Modular textures!)
    dict(
        defName="HDG_P320_Light_X300",
        slot="rail_handguard_bottom",
        required=False,
        massKg=0.11,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="X300 pistol weapon light",
        description="Full-size high-output pistol weapon light clamped to the P320 underbarrel Picatinny rail.",
        layers=[L("g_p320_light_x300", "rail_bottom")],
        parents=[P("picatinny_handguard_bottom", BOTTOM_RAIL_SEAT, True, defaultStep=0)],
        internalStats=dict(aimSpeed=-0.6, aimStability=0.8),
    ),
    dict(
        defName="HDG_P320_Light_TLR7X",
        slot="rail_handguard_bottom",
        required=False,
        massKg=0.075,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="TLR-7 X compact pistol light",
        description="Compact flush-fitting weapon light mounted on the P320 underbarrel Picatinny rail.",
        layers=[L("g_p320_light_tlr7x", "rail_bottom")],
        parents=[P("picatinny_handguard_bottom", BOTTOM_RAIL_SEAT, True, defaultStep=0)],
        internalStats=dict(aimSpeed=0.05, aimStability=0.5),
    ),
    dict(
        defName="HDG_P320_Laser_DBALPL",
        slot="rail_handguard_bottom",
        required=False,
        massKg=0.13,
        requiredResearch=["HelodAdvancedWeaponOptics"],
        label="DBAL-PL pistol laser",
        description="Compact visible/IR pistol aiming laser module clamped to the P320 underbarrel Picatinny rail.",
        layers=[L("g_p320_laser_dbalpl", "rail_bottom")],
        parents=[P("picatinny_handguard_bottom", BOTTOM_RAIL_SEAT, True, defaultStep=0)],
        internalStats=dict(aimSpeed=1.5),
    ),
]


DEFAULT_ICON_PARTS = {
    "HDG_P320_FCU",
    "HDG_P320_SlideCatch",
    "HDG_P320_GripModule",
    "HDG_P320_TakedownLever",
    "HDG_P320_Slide",
    "HDG_P320_Striker",
    "HDG_P320_Extractor",
    "HDG_P320_FrontSight",
    "HDG_P320_RearSight",
    "HDG_P320_Barrel",
    "HDG_P320_RecoilSpring",
    "HDG_P320_Trigger",
    "HDG_P320_Mag15",
    "HDG_P320_ROMEO1PRO",
}


def compose_icon(manifest_parts: dict, canvas_px: list) -> None:
    """Compose the 1024x1024 item icon HDG_P320_Assembled.png matching GraphWeaponImage scale."""
    cw, ch = canvas_px
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    items = []
    for part in PARTS:
        if part["defName"] not in DEFAULT_ICON_PARTS:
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
