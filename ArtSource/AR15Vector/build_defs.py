"""Write the experimental AR-15 graph part Defs from manifest.json.

Image offsets and sizes come from the extraction manifest, so re-running
extract_parts.py followed by this script keeps the Defs in step with the
vector source. Sockets, links and part data are declared below.

Usage:
    python -I build_defs.py
"""
import json
import os
import sys
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)  # python -I leaves the script's folder off the path

import magazine_stack  # noqa: E402
from extra_art import DOWN  # noqa: E402
OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_AR15.xml")
TEX = "Weapons/ModularGraph/AR15/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15")
# Every cartridge image is the same size; this one sizes the rounds in a magazine stack.
STACK_ROUND = "HDG_AR15_Round_M855"
FAMILY = "AR15"

# Draw order follows the M4A1 group order in the source (later groups cover earlier ones).
LAYER = {
    # A telescope lies over the middle of the gun: behind its rings, the rail and the handles on the near side.
    "upper_back": 1, "scope": 1.5, "gas_tube": 2, "trigger_body": 3, "trigger": 3.1, "hammer": 3.2,
    "spring": 3.8, "buffer": 3.9, "bolt": 4, "carrier": 4.05, "magazine": 5, "lower": 6, "buffer_tube": 8, "stock": 9,
    "buffer_tube_rear": 5.9, "barrel": 10, "charging_handle": 11, "upper": 12, "charging_handle_upper": 12.5, "carry_handle": 13, "handguard_upper": 14,
    "handguard_lower": 15, "muzzle": 16, "delta_ring": 17, "handguard_cap": 17.5, "front_sight": 18,
    # Above the lower receivers of the other rifles that take these grips (M107 15, MK22 12.2).
    "grip": 15.5,
    "rear_sight": 18, "backup_optic": 19.7, "gas_block_low": 13.5, "optic_mount": 19.4, "foregrip": 14.5, "suppressor": 16.5, "magnifier": 19, "optic": 19.5,
    # The M5 rail system is drawn over the launcher's body, which hangs from its lower rail.
    "ris_lower": 13.8, "ras_lower": 14.2, "ras_upper": 14.6, "scope_mount": 19.6,
    # The launcher hangs below the upper handguard, so it is drawn under it (its rear housing rises behind the handguard's lower edge).
    # The cartridge (drawn by the window while loading) lies under the body and the barrel it slides into.
    "launcher_back": 13.10, "launcher_trigger": 13.11, "launcher_round": 13.12, "launcher_body": 13.13, "launcher_barrel": 13.14,
    "eml_handguard": 14.5, "rail_panel_top": 15.1, "rail_panel_side": 15.2, "rail_panel_bottom": 15.3,
    "rail_top": 16.2, "rail_side": 16.5, "rail_bottom": 16.3,
}

# Socket points on the shared canvas (pixels).
UPPER_PINS = (900, 160)
BUFFER_THREAD = (665, 210)
GRIP_MOUNT = (700, 330)
FCG_POCKET = (840, 280)
MAGWELL = (1000, 250)
BARREL_SEAT = (1170, 205)
BOLT_CHANNEL = (800, 190)
GAS_KEY_PORT = (1100, 160)
RAIL_FRONT = (1070, 135)
RAIL_REAR = (830, 135)
EJECTION_PORT = (1040, 205)
CASE_DEFLECTOR = (921, 195)
# Where the TA11 scope's mounting boss meets its carrier: on the TA51 saddle (as drawn) or atop the carrying handle.
TA_SCOPE_SEAT = (960, 122)
TA_HANDLE_TOP = (960, 57)
# Axis of the tube midway between the low scope rings. Telescope mounts come in two sizes: scope_tube_30mm and scope_tube_1in.
LOW_RINGS = (1030.5, 70.5)
# The same point of the one-piece mounts, which hold the tube higher and further forward.
GEISSELE_RINGS, SIG_RINGS = (1085.5, 34.5), (1072, 36)
# Where a small reflex sight's saddle straps onto the TA11's eyepiece.
TA11_EYEPIECE = (735, 24)
# The collar ahead of the gas block that the HK416's front sight closes around.
HK416_SIGHT_COLLAR = (1941, 205)
# Fixed handles: the groove sits 7px under the handle's top edge at that x (M16A1 top y=46, M16A2 y=49).
TA_FIXED_HANDLE_A1 = (960, 53)
TA_FIXED_HANDLE_A2 = (960, 56)
CARBINE_STOCK = (430, 210)
RIFLE_STOCK = (300, 205)
BUFFER_BORE = (600, 210)
CARBINE_GAS = (1594, 150)
RIFLE_GAS = (1921, 150)
CARBINE_MUZZLE = (2028, 205)
RIFLE_MUZZLE = (2377, 205)
SHORT_MUZZLE = (1785, 205)
BARREL_16_MUZZLE = (2120, 205)
CHARLIE_ASR_SUPP = (1746, 205)
BUFFER_FACE = (700, 205)
# Suppressor mount on the A2 flash hider, in the hider's own (14.5-inch) position.
HIDER_MOUNT = (1990, 205)
SHORT_SHIFT = SHORT_MUZZLE[0] - CARBINE_MUZZLE[0]
RIS_BOTTOM_RAIL = (1392, 262)
RAS_BOTTOM_RAIL = (1392, 268)
# Where the lower half of each handguard sits: the seat that the lower half (or a launcher) takes.
HG_LOWER_M4 = (1182, 204)
HG_LOWER_A2 = (1182, 206)
HG_LOWER_RIS = (1195, 195)
HG_LOWER_RAS = (1184, 175)
UBGL_MOUNT = (1184, 175)   # under the barrel, ahead of the receiver: where the launcher clamps on
CH_SEAT = (900, 150)       # where the upper receiver holds the charging handle
CARRIER_BOLT = (1000, 205)  # where the carrier holds the bolt

TRIGGER_PIVOT = (858, 302)
HAMMER_PIVOT = (907, 282)


def L(texture, role, motion=None, pivot=None):
    return {"texture": texture, "role": role, "motion": motion, "pivot": pivot}


def S(type_, point, capacity=1, stepPixels=None, minStep=None, maxStep=None, railTrack=None, trackOriginStep=None, isStockTube=False):
    return {"type": type_, "point": point, "capacity": capacity,
            "stepPixels": stepPixels, "minStep": minStep, "maxStep": maxStep,
            "railTrack": railTrack, "trackOriginStep": trackOriginStep,
            "isStockTube": isStockTube}


def P(type_, anchor=None, positions=False, loose=(), penalty=0.03, screws=(), clamp=None, body=None, otherRails=()):
    """A parent link. Rail mounts give their clamp screws, the clamp base along the rail (from, to) and,
    for parts standing off the rail, their body along it (from, to): canvas x as drawn. otherRails names
    further rail sockets the same clamp fits, tried in order once the link's own rail has no room."""
    return {"type": type_, "anchor": anchor, "positions": positions, "loose": list(loose), "penalty": penalty,
            "screws": list(screws), "clamp": clamp, "body": body, "otherRails": list(otherRails)}


# The flat-top receiver rail, measured on the M4A1 upper: teeth from 830 (slot 4) to 1118 (slot 16), 24px apart.
RECEIVER_RAIL = [
    S("picatinny_receiver_front", RAIL_FRONT, stepPixels=24, minStep=-10, maxStep=2, railTrack="receiver_top", trackOriginStep=14),
    S("picatinny_receiver_rear", RAIL_REAR, stepPixels=24, minStep=0, maxStep=12, railTrack="receiver_top", trackOriginStep=4)]
# A reflex sight or magnifier clamps onto the receiver rail, or ahead onto the handguard's top rail.
TOP_RAILS = ("picatinny_handguard_top",)

# Rails of the handguard: each rail-mounted part names the rail it clamps to as its slot.
RAIL_TOP, RAIL_SIDE, RAIL_BOTTOM = "rail_handguard_top", "rail_handguard_side", "rail_handguard_bottom"
TOP_RAIL, SIDE_RAIL = (1560, 130), (1400, 204)
# A KAC panel hooks over the rail at both ends; it covers every slot along its length.
PANEL_FULL, PANEL_SHORT = (1200, 1576), (1200, 1415)


def panel_link(type_, anchor, span):
    return P(type_, anchor, True, screws=[(span[0] + 12, anchor[1]), (span[1] - 12, anchor[1])], clamp=span)


PARTS = [
    # ---- lower receivers
    dict(defName="HDG_AR15_Lower_M4A1", slot="lower_receiver", required=True, massKg=0.25,
         label="M4A1 lower receiver",
         description="Forged aluminium lower receiver of a carbine with an automatic fire-control pocket. It holds the trigger group, magazine, pistol grip and buffer tube, and the upper receiver pins onto it.",
         layers=[L("HDG_AR15_M4A1_M4a1under", "lower")],
         sockets=[S("ar15_upper_pins", UPPER_PINS), S("ar15_buffer_thread", BUFFER_THREAD),
                  S("ar15_grip_mount", GRIP_MOUNT), S("ar15_fcg_pocket", FCG_POCKET), S("ar15_magwell", MAGWELL)]),
    dict(defName="HDG_AR15_Lower_M16A1", slot="lower_receiver", required=True, massKg=0.25,
         label="M16A1 lower receiver",
         description="Early pattern rifle lower receiver without the fence around the magazine release.",
         layers=[L("HDG_AR15_M16A1_M16a1under", "lower")],
         sockets=[S("ar15_upper_pins", UPPER_PINS), S("ar15_buffer_thread", BUFFER_THREAD),
                  S("ar15_grip_mount", GRIP_MOUNT), S("ar15_fcg_pocket", FCG_POCKET), S("ar15_magwell", MAGWELL)]),
    dict(defName="HDG_AR15_Lower_M16A2", slot="lower_receiver", required=True, massKg=0.25,
         label="M16A2 lower receiver",
         description="Later rifle lower receiver with a raised fence protecting the magazine release.",
         layers=[L("HDG_AR15_M16A2_M16a2under", "lower")],
         sockets=[S("ar15_upper_pins", UPPER_PINS), S("ar15_buffer_thread", BUFFER_THREAD),
                  S("ar15_grip_mount", GRIP_MOUNT), S("ar15_fcg_pocket", FCG_POCKET), S("ar15_magwell", MAGWELL)]),

    # ---- trigger groups
    dict(defName="HDG_AR15_Trigger_Auto", slot="trigger_group", required=True, massKg=0.08, burst=0,
         label="automatic trigger group",
         description="Hammer, trigger, disconnector and auto sear for safe, semi-automatic and automatic fire.",
         layers=[L("HDG_AR15_M4A1_M4a1TriggerSet", "trigger_body"),
                 L("HDG_AR15_M4A1_M4a1TriggerSetTriggerM16", "trigger", "Trigger", TRIGGER_PIVOT),
                 L("HDG_AR15_M4A1_M4a1TriggerSetHammer", "hammer", "Hammer", HAMMER_PIVOT)],
         parents=[P("ar15_fcg_pocket", FCG_POCKET, True)]),
    dict(defName="HDG_AR15_Trigger_AutoA1", slot="trigger_group", required=True, massKg=0.08, burst=0,
         label="M16A1 trigger group",
         description="Early automatic fire-control group in an unpolished grey finish.",
         layers=[L("HDG_AR15_M16A1_M4a1TriggerSet", "trigger_body"),
                 L("HDG_AR15_M16A1_M4a1TriggerSetTriggerM16", "trigger", "Trigger", TRIGGER_PIVOT),
                 L("HDG_AR15_M16A1_M4a1TriggerSetHammer", "hammer", "Hammer", HAMMER_PIVOT)],
         parents=[P("ar15_fcg_pocket", FCG_POCKET, True)]),
    dict(defName="HDG_AR15_Trigger_Burst", slot="trigger_group", required=True, massKg=0.09, burst=3,
         label="three-round burst trigger group",
         description="Fire-control group whose burst cam stops the rifle after three rounds for each pull of the trigger.",
         layers=[L("HDG_AR15_M16A2_M16a2TriggerSet", "trigger_body"),
                 L("HDG_AR15_M4A1_M4a1TriggerSetTriggerM16", "trigger", "Trigger", TRIGGER_PIVOT),
                 L("HDG_AR15_M16A2_M16a2TriggerSetHammer", "hammer", "Hammer", HAMMER_PIVOT)],
         parents=[P("ar15_fcg_pocket", FCG_POCKET, True)]),

    # ---- grips: the M107 and MK22 lowers take them too
    dict(defName="HDG_AR15_Grip_A1", slot="pistol_grip", massKg=0.06,
         label="A1 pistol grip",
         description="Smooth early pistol grip without a finger swell.",
         layers=[L("HDG_AR15_M16A1_ColtA1PistolGrip", "grip")],
         parents=[P("ar15_grip_mount", GRIP_MOUNT, True)]),
    dict(defName="HDG_AR15_Grip_A2", slot="pistol_grip", massKg=0.07,
         label="A2 pistol grip",
         description="Pistol grip with a finger swell and a checkered surface.",
         layers=[L("HDG_AR15_M4A1_ColtA2PistolGrip", "grip")],
         parents=[P("ar15_grip_mount", GRIP_MOUNT, True)]),

    dict(defName="HDG_AR15_Grip_MOE", slot="pistol_grip", massKg=0.08,
         label="MOE pistol grip",
         description="One-piece polymer pistol grip with a beavertail that fills the hand behind the receiver. Its sides are pebbled and both straps are ribbed, and a cap in the base closes a small storage space.",
         layers=[L("HDG_AR15_Grip_MOE", "grip")],
         parents=[P("ar15_grip_mount", GRIP_MOUNT, True)]),

    # ---- buffer tubes
    dict(defName="HDG_AR15_Buffer_Carbine", slot="buffer_tube", massKg=0.10,
         label="carbine buffer tube",
         description="Short receiver extension notched for a sliding stock. It houses the carbine buffer and action spring.",
         layers=[L("HDG_AR15_M4A1_ColtStockTube", "buffer_tube")],
         parents=[P("ar15_buffer_thread", BUFFER_THREAD, True)],
         sockets=[S("ar15_buffer_bore_carbine", BUFFER_BORE),
                  S("ar15_stock_carbine", CARBINE_STOCK, stepPixels=36, minStep=-5, maxStep=0, isStockTube=True),
                  S("ar15_stock_fixed", CARBINE_STOCK)]),
    dict(defName="HDG_AR15_Buffer_HK", slot="buffer_tube", massKg=0.11,
         label="HK enhanced buffer tube",
         description="Reinforced six-position HK416/M27 receiver extension with an enlarged castle nut and drainage ports, notched for collapsible carbine stocks.",
         layers=[L("HDG_AR15_M27_BufferTube", "buffer_tube")],
         parents=[P("ar15_buffer_thread", BUFFER_THREAD, True)],
         sockets=[S("ar15_buffer_bore_carbine", BUFFER_BORE),
                  S("ar15_stock_carbine", CARBINE_STOCK, stepPixels=36, minStep=-5, maxStep=0, isStockTube=True),
                  S("ar15_stock_fixed", CARBINE_STOCK)]),
    dict(defName="HDG_AR15_Buffer_Rifle", slot="buffer_tube", massKg=0.12,
         label="rifle buffer tube",
         description="Full-length receiver extension inside a fixed stock. It houses the rifle buffer and the long action spring.",
         layers=[L("HDG_AR15_M16A1_ColtStockTube", "buffer_tube_rear")],
         parents=[P("ar15_buffer_thread", BUFFER_THREAD, True)],
         sockets=[S("ar15_buffer_bore_rifle", BUFFER_BORE), S("ar15_stock_rifle", RIFLE_STOCK),
                  S("ar15_stock_fixed", CARBINE_STOCK)]),

    # ---- buffers: the buffer weight and the action spring behind it, sized to one tube length
    dict(defName="HDG_AR15_ActionBuffer_Carbine", slot="buffer", required=True, massKg=0.09, bufferMass=0.92,
         label="carbine buffer and action spring",
         description="Light weighted buffer and the short action spring that returns the carrier.",
         layers=[L("HDG_AR15_ActionSpring_Carbine", "spring", "Spring"), L("HDG_AR15_M4A1_BoltBuffer", "buffer", "BoltCarrier")],
         parents=[P("ar15_buffer_bore_carbine", BUFFER_BORE, True)],
         sockets=[S("ar15_buffer_face", BUFFER_FACE)]),
    dict(defName="HDG_AR15_ActionBuffer_Rifle", slot="buffer", required=True, massKg=0.12, bufferMass=1.0,
         label="rifle buffer and action spring",
         description="Heavier rifle buffer and the long action spring that fills the full-length receiver extension.",
         layers=[L("HDG_AR15_ActionSpring_Rifle", "spring", "Spring"), L("HDG_AR15_M16A1_BoltBuffer", "buffer", "BoltCarrier")],
         parents=[P("ar15_buffer_bore_rifle", BUFFER_BORE, True)],
         sockets=[S("ar15_buffer_face", BUFFER_FACE)]),

    # ---- stocks
    dict(defName="HDG_AR15_Stock_M4", slot="stock", massKg=0.25,
         label="M4 sliding stock",
         description="Four-position collapsible stock that slides along the carbine buffer tube.",
         layers=[L("HDG_AR15_M4A1_M4ss", "stock")],
         parents=[P("ar15_stock_carbine", CARBINE_STOCK, True)]),
    dict(defName="HDG_AR15_Stock_A1", slot="stock", massKg=0.30,
         label="A1 fixed stock",
         description="Original fixed rifle stock with a trapdoor butt for the cleaning kit.",
         layers=[L("HDG_AR15_M16A1_M16Stock", "stock")],
         parents=[P("ar15_stock_rifle", RIFLE_STOCK, True)]),
    dict(defName="HDG_AR15_Stock_A2", slot="stock", massKg=0.35,
         label="A2 fixed stock",
         description="Lengthened and strengthened fixed rifle stock of reinforced polymer.",
         layers=[L("HDG_AR15_M16A2_M16Stock", "stock")],
         parents=[P("ar15_stock_rifle", RIFLE_STOCK, True)]),
    dict(defName="HDG_AR15_Stock_B5", slot="stock", massKg=0.29,
         label="B5 SOPMOD stock",
         description="Collapsible carbine stock with a broad cheek rest and a rubber recoil pad.",
         layers=[L("HDG_AR15_MK18_B5SOPMODStock", "stock")],
         parents=[P("ar15_stock_carbine", CARBINE_STOCK, True)]),

    # ---- upper receivers
    dict(defName="HDG_AR15_Upper_M4A1", slot="upper_receiver", required=True, massKg=0.20,
         label="M4A1 flat-top upper receiver",
         description="Flat-top upper receiver with a rail on top and M4 feed-ramp cuts at the barrel seat.",
         layers=[L("HDG_AR15_M4A1_M4a1upperBack", "upper_back"), L("HDG_AR15_M4A1_M4a1upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("ar15_barrel_m4ramp", BARREL_SEAT), S("ar15_bolt_channel", BOLT_CHANNEL), S("ar15_charging_handle", CH_SEAT),
                  S("ar15_gas_key_port", GAS_KEY_PORT), *RECEIVER_RAIL],
         ejectionPort=EJECTION_PORT, caseDeflector=CASE_DEFLECTOR),
    dict(defName="HDG_AR15_Upper_M4A1_458", slot="upper_receiver", required=True, massKg=0.20,
         label=".458 SOCOM flat-top upper receiver",
         description="Flat-top carbine upper receiver with an enlarged ejection port milled to clear .458 SOCOM cases.",
         layers=[L("HDG_AR15_M4A1_M4a1upperBack", "upper_back"), L("HDG_AR15_M4A1_M4a1458upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("ar15_barrel_458", BARREL_SEAT), S("ar15_barrel_m4ramp", BARREL_SEAT),
                  S("ar15_bolt_channel", BOLT_CHANNEL), S("ar15_charging_handle", CH_SEAT),
                  S("ar15_gas_key_port", GAS_KEY_PORT), *RECEIVER_RAIL],
         ejectionPort=EJECTION_PORT, caseDeflector=CASE_DEFLECTOR),
    dict(defName="HDG_AR15_Upper_M16A1", slot="upper_receiver", required=True, massKg=0.30,
         label="M16A1 upper receiver",
         description="Upper receiver with a fixed carrying handle and a simple flip rear sight.",
         layers=[L("HDG_AR15_M16A1_M16a1upperBack", "upper_back"), L("HDG_AR15_M16A1_M16a1upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("ar15_barrel_rifle", BARREL_SEAT), S("ar15_barrel_m4ramp", BARREL_SEAT), S("ar15_bolt_channel", BOLT_CHANNEL), S("ar15_charging_handle", CH_SEAT),
                  S("ar15_gas_key_port", GAS_KEY_PORT), S("ar15_ta_scope_mount", TA_FIXED_HANDLE_A1)],
         ejectionPort=EJECTION_PORT),
    dict(defName="HDG_AR15_Upper_M16A2", slot="upper_receiver", required=True, massKg=0.31,
         label="M16A2 upper receiver",
         description="Upper receiver with a fixed carrying handle, an adjustable rear sight and a case deflector.",
         layers=[L("HDG_AR15_M16A2_M16a2upperBack", "upper_back"), L("HDG_AR15_M16A2_M16a2upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("ar15_barrel_rifle", BARREL_SEAT), S("ar15_barrel_m4ramp", BARREL_SEAT), S("ar15_bolt_channel", BOLT_CHANNEL), S("ar15_charging_handle", CH_SEAT),
                  S("ar15_gas_key_port", GAS_KEY_PORT), S("ar15_ta_scope_mount", TA_FIXED_HANDLE_A2)],
         ejectionPort=EJECTION_PORT, caseDeflector=CASE_DEFLECTOR),
    dict(defName="HDG_AR15_Upper_M16A4", slot="upper_receiver", required=True, massKg=0.31,
         label="M16A4 flat-top upper receiver",
         description="Rifle upper receiver with a rail along the top in place of the fixed carrying handle, and a case deflector behind the ejection port. Sights, a carrying handle or a scope clamp onto the rail.",
         layers=[L("HDG_AR15_M16A2_M16a2upperBack", "upper_back"), L("HDG_AR15_M16A4_M16a4upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("ar15_barrel_rifle", BARREL_SEAT), S("ar15_barrel_m4ramp", BARREL_SEAT), S("ar15_bolt_channel", BOLT_CHANNEL), S("ar15_charging_handle", CH_SEAT),
                  S("ar15_gas_key_port", GAS_KEY_PORT), *RECEIVER_RAIL],
         ejectionPort=EJECTION_PORT, caseDeflector=CASE_DEFLECTOR),
    dict(defName="HDG_AR15_CarryHandle", slot="carry_handle", massKg=0.15,
         label="detachable carrying handle",
         description="Carrying handle with an adjustable rear sight that clamps onto a flat-top rail.",
         layers=[L("HDG_AR15_M4A1_CarringHandle", "carry_handle")],
         # Two thumb screws at either end; the base runs the length of the rail.
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(846, 135), (1112, 135)], clamp=(818, 1130), body=(720, 1142))],
         sockets=[S("ar15_ta_scope_mount", TA_HANDLE_TOP)]),
    dict(defName="HDG_AR15_Optic_EXPS3", slot="optic", shared=True, massKg=0.32,
         label="holographic sight",
         description="Holographic reflex sight with a laser-lit reticle seen through a window, in a boxy housing with a quick-release rail clamp.",
         layers=[L("HDG_AR15_MK18_EotechG33Exps3", "optic")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(1072, 135)], clamp=(967, 1125), body=(962, 1180),
                    otherRails=TOP_RAILS)]),
    dict(defName="HDG_AR15_Magnifier_G33", slot="magnifier", shared=True, massKg=0.34,
         label="three-power magnifier",
         description="Short magnifying telescope placed behind a reflex sight. Its mount flips it aside when the shooter wants the unmagnified view.",
         layers=[L("HDG_AR15_MK18_EotechG33G33", "magnifier")],
         parents=[P("picatinny_receiver_rear", RAIL_REAR, True, screws=[(907, 135)], clamp=(865, 949), body=(715, 955),
                    otherRails=TOP_RAILS)]),

    dict(defName="HDG_AR15_Optic_Vudu", slot="optic", shared=True, massKg=0.6,
         label="variable-power scope",
         description="Telescopic sight in a 30 mm tube with a turret and an illuminated reticle. At its lowest power it can be used with both eyes open, like a reflex sight. Its eyepiece reaches back over the rear of the receiver.",
         layers=[L("HDG_AR15_M16A4_Vudu", "scope")],
         parents=[P("scope_tube_30mm", LOW_RINGS, True, body=(600, 1252))]),
    dict(defName="HDG_AR15_ScopeMount_30Low", slot="optic_mount", shared=True, massKg=0.22,
         label="low 30 mm scope rings",
         description="Two separate rings that clamp onto a Picatinny rail and close around a 30 mm tube. They hold the scope close above the receiver, so the cheek stays down on the stock.",
         layers=[L("HDG_AR15_M16A4_30mmscopemount1", "scope_mount"), L("HDG_AR15_M16A4_30mmscopemount2", "scope_mount")],
         sockets=[S("scope_tube_30mm", LOW_RINGS)],
         # The rings clamp to the receiver only: forward on the handguard the eyepiece would sit too far from the eye.
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(945, 135), (1115, 135)], clamp=(924, 1136), body=(924, 1136))]),
    dict(defName="HDG_AR15_OpticMount_TA51", slot="optic_mount", shared=True, massKg=0.09,
         label="Lumicon TA51 rail mount",
         description="Low saddle mount that clamps a compact fixed-power scope onto a flat-top rail. The scope's mounting boss bolts down into the saddle.",
         layers=[L("HDG_AR15_M16A4_Ta51", "optic_mount")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(887, 135), (1032, 135)], clamp=(856, 1069), body=(856, 1069))],
         sockets=[S("ar15_ta_scope_mount", TA_SCOPE_SEAT)]),
    dict(defName="HDG_AR15_Optic_TA11", slot="optic", shared=True, massKg=0.4,
         label="Lumicon TA11 3.5x scope",
         description="Compact prismatic scope of fixed 3.5x power with a 35mm objective lens, in a forged aluminium housing. A strip of light-gathering fibre lights its reticle by day and a tritium lamp by night, and marks below the centre allow for bullet drop at range. Its mounting boss bolts onto a rail mount or into the groove atop a carrying handle.",
         layers=[L("HDG_AR15_M16A4_Ta11", "optic")],
         parents=[P("ar15_ta_scope_mount", TA_SCOPE_SEAT, True)],
         sockets=[S("ta11_eyepiece", TA11_EYEPIECE)]),
    dict(defName="HDG_AR15_Optic_RMR_RM35", slot="backup_optic", shared=True, massKg=0.06,
         label="Lumicon RMR on RM35 saddle",
         description="Tiny reflex sight on a saddle that straps around the eyepiece of a TA11 scope. The shooter lifts their head a little and uses the dot up close, then drops back to the scope for a longer shot.",
         layers=[L("HDG_AR15_OpticRmrRm35", "backup_optic")],
         parents=[P("ta11_eyepiece", TA11_EYEPIECE, True)]),
    dict(defName="HDG_AR15_Optic_Razor", slot="optic", shared=True, massKg=0.61,
         label="Razor 1-6x scope",
         description="Variable-power scope in a bronze-coloured 30 mm tube, from true 1x to 6x, with a bright dot at the centre of its reticle. The wide eyepiece is forgiving of where the shooter's head is.",
         layers=[L("HDG_AR15_ScopeRazor", "scope")],
         parents=[P("scope_tube_30mm", GEISSELE_RINGS, True, body=(709, 1327))]),
    dict(defName="HDG_AR15_Optic_Tango6T", slot="optic", shared=True, massKg=0.63,
         label="Tango6T 1-6x scope",
         description="Rugged variable-power scope in a tan 30 mm tube, from 1x to 6x. A ribbed ring in front of the eyepiece changes the power, and its reticle carries marks for bullet drop.",
         layers=[L("HDG_AR15_ScopeTango6t", "scope")],
         parents=[P("scope_tube_30mm", SIG_RINGS, True, body=(634, 1293))]),
    dict(defName="HDG_AR15_Optic_M157", slot="optic", shared=True, massKg=1.21,
         label="M157 fire control sight",
         description="Variable-power scope from 1x to 8x that shares a housing with a laser rangefinder and a small computer. It measures the distance to the target and the air around the shooter, works out the bullet's drop and shows where to aim inside the view. Its mount is part of the housing, and marks etched in the glass still serve when the batteries run out.",
         layers=[L("HDG_AR15_OpticM157", "optic")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(853.6, 135), (1046, 135)], clamp=(818, 1119), body=(670, 1311))]),
    dict(defName="HDG_AR15_ScopeMount_Geissele", slot="optic_mount", shared=True, massKg=0.2,
         label="Geissele 30 mm scope mount",
         description="One-piece aluminium mount that holds a 30 mm tube in two rings over a bridge. The front ring reaches ahead of the clamp, so the scope sits forward and high enough for an upright head.",
         layers=[L("HDG_AR15_ScopeMountGeissele", "scope_mount")],
         sockets=[S("scope_tube_30mm", GEISSELE_RINGS)],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(902, 135), (1094, 135)], clamp=(883, 1112), body=(883, 1225))]),
    dict(defName="HDG_AR15_ScopeMount_SIG", slot="optic_mount", shared=True, massKg=0.21,
         label="SIG Alpha4 30 mm scope mount",
         description="One-piece tan mount with two rings for a 30 mm tube and windows cut through its bridge to save weight. It holds the scope at the height of a head-up stance.",
         layers=[L("HDG_AR15_ScopeMountSig", "scope_mount")],
         sockets=[S("scope_tube_30mm", SIG_RINGS)],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(950, 135), (1070, 135)], clamp=(927, 1100), body=(927, 1217))]),

    # ---- folding iron sights: the same sight folded or raised
    dict(defName="HDG_AR15_RearSight_KAC", slot="rear_sight", shared=True, massKg=0.05,
         label="KAC folding rear sight",
         description="Rail-mounted rear sight with its aperture folded down flat, out of the way of a scope. It has to be raised before it can be used.",
         layers=[L("HDG_AR15_SightRearKac", "rear_sight")],
         parents=[P("picatinny_receiver_rear", RAIL_REAR, True, screws=[(806, 135)], clamp=(794, 818))],
         # A scope in the low rings lies where the folded aperture is.
         conflicts=[dict(part="HDG_AR15_ScopeMount_30Low", reasonKey="HDG_Conflict_LowRingsRearSight")]),
    dict(defName="HDG_AR15_RearSight_KAC_Up", slot="rear_sight", shared=True, massKg=0.05,
         label="KAC folding rear sight, raised",
         description="Rail-mounted rear sight with its aperture standing up. A drum on its side sets the range. It needs a front sight to aim with.",
         layers=[L("HDG_AR15_SightRearKacUp", "rear_sight")],
         parents=[P("picatinny_receiver_rear", RAIL_REAR, True, screws=[(806, 135)], clamp=(794, 818), body=(770, 842))],
         conflicts=[dict(part="HDG_AR15_ScopeMount_30Low", reasonKey="HDG_Conflict_LowRingsRearSight")]),
    dict(defName="HDG_AR15_FrontSight_KAC", slot="front_sight", shared=True, massKg=0.05,
         label="KAC folding front sight",
         description="Rail-mounted front sight with its post folded down flat, so that it does not show in a scope. It has to be raised before it can be used.",
         layers=[L("HDG_AR15_SightFrontKac", "front_sight")],
         parents=[P("picatinny_handguard_top", TOP_RAIL, True, screws=[(1680, 131)], clamp=(1660, 1697), body=(1576, 1697))]),
    dict(defName="HDG_AR15_FrontSight_KAC_Up", slot="front_sight", shared=True, massKg=0.05,
         label="KAC folding front sight, raised",
         description="Rail-mounted front sight with its post standing up at the end of the handguard. It needs a rear sight to aim with.",
         layers=[L("HDG_AR15_SightFrontKacUp", "front_sight")],
         parents=[P("picatinny_handguard_top", TOP_RAIL, True, screws=[(1680, 131)], clamp=(1660, 1697), body=(1578, 1697))]),
    dict(defName="HDG_AR15_FrontSight_HK416", slot="front_sight", massKg=0.09,
         label="HK416 front sight",
         description="Tall front sight that folds on a steel collar around the barrel, ahead of the handguard. The long barrel of the M27 has a seat for it. It needs a rear sight to aim with.",
         layers=[L("HDG_AR15_SightFrontHk416", "front_sight")],
         parents=[P("hk416_front_sight_seat", HK416_SIGHT_COLLAR, True)]),

    # ---- bolt, carrier and charging handle: the carrier is carried by the upper receiver and the buffer tube together
    dict(defName="HDG_AR15_Carrier_M4A1", slot="bolt_carrier", required=True, massKg=0.22,
         label="bolt carrier",
         description="Steel carrier with the gas key on top and a chamber for the bolt. It runs in the upper receiver and pushes the buffer back against the action spring.",
         layers=[L("HDG_AR15_M4A1_BoltCarrier", "carrier", "BoltCarrier")],
         parents=[P("ar15_bolt_channel", BOLT_CHANNEL, True), P("ar15_buffer_face")],
         sockets=[S("ar15_carrier_bolt", CARRIER_BOLT)]),
    dict(defName="HDG_AR15_Carrier_M16A1", slot="bolt_carrier", required=True, massKg=0.22,
         label="M16A1 bolt carrier",
         description="Early bolt carrier in a bare grey finish.",
         layers=[L("HDG_AR15_M16A1_BoltCarrier", "carrier", "BoltCarrier")],
         parents=[P("ar15_bolt_channel", BOLT_CHANNEL, True), P("ar15_buffer_face")],
         sockets=[S("ar15_carrier_bolt", CARRIER_BOLT)]),
    dict(defName="HDG_AR15_Carrier_M16A2", slot="bolt_carrier", required=True, massKg=0.22,
         label="M16A2 bolt carrier",
         description="Phosphate-finished bolt carrier of the later rifles.",
         layers=[L("HDG_AR15_M16A2_BoltCarrier", "carrier", "BoltCarrier")],
         parents=[P("ar15_bolt_channel", BOLT_CHANNEL, True), P("ar15_buffer_face")],
         sockets=[S("ar15_carrier_bolt", CARRIER_BOLT)]),
    dict(defName="HDG_AR15_Bolt_Standard", slot="bolt", required=True, massKg=0.07,
         label="bolt",
         description="Seven-lug rotating bolt with an extractor and gas rings. It locks into the barrel extension and rides in the carrier.",
         layers=[L("HDG_AR15_M4A1_BoltHead", "bolt", "BoltCarrier")],
         parents=[P("ar15_carrier_bolt", CARRIER_BOLT, True)]),
    dict(defName="HDG_AR15_Bolt_M16A1", slot="bolt", required=True, massKg=0.07,
         label="M16A1 bolt",
         description="Early rotating bolt in a bare grey finish.",
         layers=[L("HDG_AR15_M16A1_BoltHead", "bolt", "BoltCarrier")],
         parents=[P("ar15_carrier_bolt", CARRIER_BOLT, True)]),
    dict(defName="HDG_AR15_Bolt_458", slot="bolt", required=True, massKg=0.07,
         label=".458 SOCOM bolt",
         description="Seven-lug rotating bolt with a widened .473-inch bolt face and extractor for .458 SOCOM cartridges.",
         cartridge=dict(boreMm=11.63),
         layers=[L("HDG_AR15_M4A1_Bolt458", "bolt", "BoltCarrier")],
         parents=[P("ar15_carrier_bolt", CARRIER_BOLT, True)]),
    dict(defName="HDG_AR15_ChargingHandle_M4A1", slot="charging_handle", required=True, massKg=0.04,
         label="charging handle",
         description="Latched handle riding in the top of the upper receiver. Pulling it back cocks the rifle and chambers a round.",
         layers=[L("HDG_AR15_M4A1_M4ChargeHandle", "charging_handle", "ChargingHandle"),
                 L("HDG_AR15_M4A1_M4ChargeHandleUpper", "charging_handle_upper", "ChargingHandle")],
         parents=[P("ar15_charging_handle", CH_SEAT, True)]),
    dict(defName="HDG_AR15_ChargingHandle_M16A1", slot="charging_handle", required=True, massKg=0.04,
         label="M16A1 charging handle",
         description="Early charging handle in a bare grey finish.",
         layers=[L("HDG_AR15_M16A1_M16a1ChargeHandle", "charging_handle", "ChargingHandle"),
                 L("HDG_AR15_M16A1_M16a1ChargeHandleUpper", "charging_handle_upper", "ChargingHandle")],
         parents=[P("ar15_charging_handle", CH_SEAT, True)]),
    dict(defName="HDG_AR15_ChargingHandle_M16A2", slot="charging_handle", required=True, massKg=0.04,
         label="M16A2 charging handle",
         description="Phosphate-finished charging handle of the later rifles.",
         layers=[L("HDG_AR15_M16A2_M4BoltCarrier", "charging_handle", "ChargingHandle")],
         parents=[P("ar15_charging_handle", CH_SEAT, True)]),
    dict(defName="HDG_AR15_ChargingHandle_M16A4", slot="charging_handle", required=True, massKg=0.04,
         label="M16A4 charging handle",
         description="Charging handle of the flat-top rifle, with its latch rising above the rail.",
         layers=[L("HDG_AR15_M16A2_M4BoltCarrier", "charging_handle", "ChargingHandle"),
                 L("HDG_AR15_M16A4_M4ChargeHandleUpper", "charging_handle_upper", "ChargingHandle")],
         parents=[P("ar15_charging_handle", CH_SEAT, True)]),
    # ---- barrels
    dict(defName="HDG_AR15_Barrel_145", slot="barrel", required=True, massKg=0.70, gasDrive=1.15,
         barrelLengthInches=14.5, muzzle=CARBINE_MUZZLE,
         label="14.5-inch carbine barrel",
         description="Carbine barrel with M4 feed ramps, a carbine-length gas port and a step cut for an under-barrel launcher.",
         layers=[L("HDG_AR15_M4A1_Ar15M414_5Barrel", "barrel"), L("HDG_AR15_M4A1_HandguardBarrelCapBarrelCap", "delta_ring")],
         parents=[P("ar15_barrel_m4ramp", BARREL_SEAT, True)],
         sockets=[S("ar15_muzzle_thread", CARBINE_MUZZLE), S("ar15_gas_journal", CARBINE_GAS),
                  S("ar15_gas_port_carbine", CARBINE_GAS), S("ar15_delta_ring", BARREL_SEAT),
                  S("ar15_hg_cap_carbine", (1579, 205)),
                  S("ar15_ubgl_mount", UBGL_MOUNT)]),
    dict(defName="HDG_AR15_Barrel_103", slot="barrel", required=True, massKg=0.55, gasDrive=1.18,
         barrelLengthInches=10.3, muzzle=SHORT_MUZZLE,
         label="10.3-inch short barrel",
         description="Short carbine barrel for close-quarters work. Its carbine-length gas port sits close to the muzzle, so the carrier is driven hard.",
         layers=[L("HDG_AR15_MK18_Ar15M410_5Barrel", "barrel")],
         parents=[P("ar15_barrel_m4ramp", BARREL_SEAT, True)],
         sockets=[S("ar15_muzzle_thread", SHORT_MUZZLE), S("ar15_gas_journal", CARBINE_GAS),
                  S("ar15_gas_port_carbine", CARBINE_GAS), S("ar15_delta_ring", BARREL_SEAT),
                  S("ar15_hg_cap_carbine", (1579, 205)),
                  S("ar15_ubgl_mount", UBGL_MOUNT)]),
    dict(defName="HDG_AR15_Barrel_20A2", slot="barrel", required=True, massKg=1.00, gasDrive=1.0,
         barrelLengthInches=20, muzzle=RIFLE_MUZZLE,
         label="20-inch A2 rifle barrel",
         description="Rifle barrel with a thickened muzzle section and a rifle-length gas port.",
         layers=[L("HDG_AR15_M16A2_Ar15M16a220Barrel", "barrel"), L("HDG_AR15_M4A1_HandguardBarrelCapBarrelCap", "delta_ring")],
         parents=[P("ar15_barrel_rifle", BARREL_SEAT, True, loose=["ar15_barrel_m4ramp"], penalty=0.01)],
         sockets=[S("ar15_muzzle_thread", RIFLE_MUZZLE), S("ar15_gas_journal", RIFLE_GAS),
                  S("ar15_gas_port_rifle", RIFLE_GAS), S("ar15_delta_ring", BARREL_SEAT),
                  S("ar15_hg_cap_rifle", (1909, 205)),
                  S("ar15_ubgl_mount", UBGL_MOUNT)]),
    dict(defName="HDG_AR15_Barrel_20Pencil", slot="barrel", required=True, massKg=0.85, gasDrive=1.0,
         barrelLengthInches=20, muzzle=RIFLE_MUZZLE,
         label="20-inch pencil barrel",
         description="Thin early rifle barrel with a rifle-length gas port.",
         layers=[L("HDG_AR15_M16A1_Ar15M16a120PencilBarrel", "barrel"), L("HDG_AR15_M16A1_HandguardBarrelCap", "delta_ring")],
         parents=[P("ar15_barrel_rifle", BARREL_SEAT, True, loose=["ar15_barrel_m4ramp"], penalty=0.01)],
         sockets=[S("ar15_muzzle_thread", RIFLE_MUZZLE), S("ar15_gas_journal", RIFLE_GAS),
                  S("ar15_gas_port_rifle", RIFLE_GAS), S("ar15_delta_ring", BARREL_SEAT),
                  S("ar15_hg_cap_rifle", (1906, 205)),
                  S("ar15_ubgl_mount", UBGL_MOUNT)]),
    dict(defName="HDG_AR15_Barrel_458_105", slot="barrel", required=True, massKg=0.68, gasDrive=1.22,
         barrelLengthInches=10.5, muzzle=SHORT_MUZZLE,
         cartridge=dict(boreMm=11.63, energy=2.1, velocityMs=580, bulletLengthMm=32),
         label="10.5-inch .458 SOCOM gunner barrel",
         description="Short heavy-bore carbine barrel chambered in .458 SOCOM with a carbine-length .875 gas journal.",
         layers=[L("HDG_AR15_M4A1_Faxon10_5_458SocomGunnerBarrel", "barrel")],
         parents=[P("ar15_barrel_458", BARREL_SEAT, True)],
         sockets=[S("ar15_458_muzzle_thread", SHORT_MUZZLE), S("ar15_gas_journal_875", CARBINE_GAS),
                  S("ar15_gas_port_carbine_875", CARBINE_GAS), S("ar15_delta_ring", BARREL_SEAT),
                  S("ar15_hg_cap_carbine", (1579, 205)),
                  S("ar15_ubgl_mount", UBGL_MOUNT)]),
    dict(defName="HDG_AR15_Barrel_458_16", slot="barrel", required=True, massKg=0.92, gasDrive=1.12,
         barrelLengthInches=16.0, muzzle=BARREL_16_MUZZLE,
         cartridge=dict(boreMm=11.63, energy=2.1, velocityMs=580, bulletLengthMm=32),
         label="16-inch .458 SOCOM gunner barrel",
         description="Sixteen-inch gunner-profile barrel chambered in .458 SOCOM with a carbine-length .875 gas journal.",
         layers=[L("HDG_AR15_M4A1_Faxon16_458SocomGunnerBarrel", "barrel")],
         parents=[P("ar15_barrel_458", BARREL_SEAT, True)],
         sockets=[S("ar15_458_muzzle_thread", BARREL_16_MUZZLE), S("ar15_gas_journal_875", CARBINE_GAS),
                  S("ar15_gas_port_carbine_875", CARBINE_GAS), S("ar15_delta_ring", BARREL_SEAT),
                  S("ar15_hg_cap_carbine", (1579, 205)),
                  S("ar15_ubgl_mount", UBGL_MOUNT)]),

    # ---- gas
    dict(defName="HDG_AR15_FrontSightBlock", slot="gas_block", massKg=0.15,
         label="front sight gas block",
         description="Forged front sight post and gas block pinned over the barrel's gas port.",
         layers=[L("HDG_AR15_M4A1_M4a1FSB", "front_sight")],
         parents=[P("ar15_gas_journal", CARBINE_GAS, True)]),
    dict(defName="HDG_AR15_GasBlock_LowProfile", slot="gas_block", massKg=0.05,
         label="low-profile gas block",
         description="Small gas block clamped over the gas port, low enough to sit under a free-floating rail.",
         layers=[L("HDG_AR15_MK18_M4a1LowProfile", "gas_block_low")],
         parents=[P("ar15_gas_journal", CARBINE_GAS, True)],
         sockets=[S("ar15_gas_block_low", CARBINE_GAS)]),
    dict(defName="HDG_AR15_GasBlock_SLRSentry", slot="gas_block", massKg=0.07, adjustableGas=True,
         label="sentry gas block",
         description="Compact gas block with a low front sight post, clamped over the rifle-length gas port so that a rail system can close around it. A screw in its side meters the gas passed back to the tube.",
         layers=[L("HDG_AR15_M16A4_SLRSentry", "gas_block_low")],
         parents=[P("ar15_gas_journal", RIFLE_GAS, True)],
         sockets=[S("ar15_gas_block_low", RIFLE_GAS)]),
    dict(defName="HDG_AR15_GasBlock_LowProfile875", slot="gas_block", massKg=0.06,
         label=".875 low-profile gas block",
         description="Bored-out .875-inch low-profile gas block sized for heavy .458 SOCOM barrels under a free-floating rail.",
         layers=[L("HDG_AR15_M4A1_M4a1LowProfile875", "gas_block_low")],
         parents=[P("ar15_gas_journal_875", CARBINE_GAS, True)],
         sockets=[S("ar15_gas_block_low", CARBINE_GAS)]),
    dict(defName="HDG_AR15_GasBlock_SLRSentry8", slot="gas_block", massKg=0.08, adjustableGas=True,
         label="Sentry 8 adjustable gas block (.875)",
         description="Adjustable .875-inch gas block with a metering screw to tame heavy .458 SOCOM loads under a rail.",
         layers=[L("HDG_AR15_M4A1_SLRSentry8", "gas_block_low")],
         parents=[P("ar15_gas_journal_875", CARBINE_GAS, True)],
         sockets=[S("ar15_gas_block_low", CARBINE_GAS)]),
    dict(defName="HDG_AR15_GasTube_Carbine", slot="gas_tube", massKg=0.03, gasSystem=True,
         label="carbine gas tube",
         description="Short gas tube running from a carbine-length gas block back into the upper receiver.",
         layers=[L("HDG_AR15_M4A1_M4CarbineGasTube", "gas_tube")],
         parents=[P("ar15_gas_port_carbine", CARBINE_GAS, True), P("ar15_gas_key_port", GAS_KEY_PORT)]),
    dict(defName="HDG_AR15_GasTube_Carbine875", slot="gas_tube", massKg=0.03, gasSystem=True,
         label=".875 carbine gas tube",
         description="Carbine-length gas tube aligned for a .875-inch heavy-barrel gas block.",
         layers=[L("HDG_AR15_M4A1_Carbine_875GasTube", "gas_tube")],
         parents=[P("ar15_gas_port_carbine_875", CARBINE_GAS, True), P("ar15_gas_key_port", GAS_KEY_PORT)]),
    dict(defName="HDG_AR15_GasTube_Rifle", slot="gas_tube", massKg=0.04, gasSystem=True,
         label="rifle gas tube",
         description="Long gas tube running from a rifle-length gas block back into the upper receiver.",
         layers=[L("HDG_AR15_M16A1_M4RifleGasTube", "gas_tube")],
         parents=[P("ar15_gas_port_rifle", RIFLE_GAS, True), P("ar15_gas_key_port", GAS_KEY_PORT)]),

    # ---- handguards: held by the delta ring and the front handguard cap
    dict(defName="HDG_AR15_Handguard_M4", slot="handguard", massKg=0.13,
         label="M4 carbine handguard",
         description="Upper half of the ribbed two-piece carbine handguard.",
         layers=[L("HDG_AR15_M4A1_ColtM4HandguardUpper", "handguard_upper"),
                 L("HDG_AR15_M4A1_HandguardBarrelCapHandguardCap", "handguard_cap")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_hg_cap_carbine")],
         sockets=[S("ar15_hg_lower", HG_LOWER_M4), S("ar15_hg_lower_m4", HG_LOWER_M4)]),
    dict(defName="HDG_AR15_HandguardLower_M4", slot="handguard_lower", massKg=0.12,
         label="M4 carbine handguard lower half",
         description="Lower half of the ribbed two-piece carbine handguard.",
         layers=[L("HDG_AR15_M4A1_ColtM4HandguardUnder", "handguard_lower")],
         parents=[P("ar15_hg_lower", HG_LOWER_M4, True), P("ar15_hg_lower_m4")]),
    dict(defName="HDG_AR15_Handguard_A1", slot="handguard", massKg=0.30,
         label="A1 triangular handguard",
         description="Early triangular rifle handguard made as left and right halves.",
         layers=[L("HDG_AR15_M16A1_ColtM16a1Handguard", "handguard_upper"),
                 L("HDG_AR15_M16A1_HandguardBarrelCapHandguardCap", "handguard_cap")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_hg_cap_rifle")]),
    dict(defName="HDG_AR15_Handguard_A2", slot="handguard", massKg=0.17,
         label="A2 round handguard",
         description="Upper half of the round ribbed rifle handguard.",
         layers=[L("HDG_AR15_M16A2_ColtM16a2HandguardUpper", "handguard_upper"),
                 L("HDG_AR15_M16A2_HandguardBarrelCapHandguardCap", "handguard_cap")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_hg_cap_rifle")],
         sockets=[S("ar15_hg_lower", HG_LOWER_A2), S("ar15_hg_lower_a2", HG_LOWER_A2)]),
    dict(defName="HDG_AR15_HandguardLower_A2", slot="handguard_lower", massKg=0.16,
         label="A2 round handguard lower half",
         description="Lower half of the round ribbed rifle handguard. The two halves are interchangeable.",
         layers=[L("HDG_AR15_M16A2_ColtM16a2HandguardUnder", "handguard_lower")],
         parents=[P("ar15_hg_lower", HG_LOWER_A2, True), P("ar15_hg_lower_a2")]),
    dict(defName="HDG_AR15_Handguard_RIS2", slot="handguard", freeFloat=True, massKg=0.18,
         label="free-floating rail handguard",
         description="Upper half of an aluminium rail system clamped to the barrel nut without touching the barrel. It closes over a low-profile gas block.",
         layers=[L("HDG_AR15_MK18_CBRISIIUpper", "handguard_upper")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_gas_block_low")],
         sockets=[S("ar15_hg_lower", HG_LOWER_RIS), S("ar15_hg_lower_ris", HG_LOWER_RIS),
                  S("picatinny_handguard_top", (1560, 130), stepPixels=24, minStep=-15, maxStep=6, railTrack="hg_top", trackOriginStep=15),
                  S("picatinny_handguard_side", (1400, 204), stepPixels=24, minStep=-8, maxStep=13, railTrack="hg_side", trackOriginStep=8)]),
    dict(defName="HDG_AR15_HandguardLower_RIS2", slot="handguard_lower", massKg=0.18,
         label="free-floating rail handguard lower half",
         description="Lower half of the free-floating rail system. Rails on its underside carry grips and lights.",
         layers=[L("HDG_AR15_MK18_CBRISIIUnder", "ris_lower")],
         parents=[P("ar15_hg_lower", HG_LOWER_RIS, True), P("ar15_hg_lower_ris")],
         sockets=[S("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=12, railTrack="hg_bottom", trackOriginStep=8)]),
    dict(defName="HDG_AR15_Handguard_M5RAS", slot="handguard", massKg=0.23,
         label="rifle rail system handguard",
         description="Upper half of a two-piece aluminium rail system that clamps around a rifle-length barrel ahead of the delta ring. Rails run along its top and sides.",
         layers=[L("HDG_AR15_M16A4_M5RasUpper", "ras_upper"),
                 L("HDG_AR15_M16A4_HandguardBarrelCapHandguardCap", "handguard_cap")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_hg_cap_rifle")],
         sockets=[S("ar15_hg_lower", HG_LOWER_RAS), S("ar15_hg_lower_ras", HG_LOWER_RAS),
                  S("picatinny_handguard_top", (1560, 130), stepPixels=24, minStep=-15, maxStep=14, railTrack="hg_top", trackOriginStep=15),
                  S("picatinny_handguard_side", (1400, 204), stepPixels=24, minStep=-8, maxStep=21, railTrack="hg_side", trackOriginStep=8)]),
    dict(defName="HDG_AR15_HandguardLower_M5RAS", slot="handguard_lower", massKg=0.22,
         label="rifle rail system handguard lower half",
         description="Lower half of the rifle rail system, with a rail along its underside for grips and lights.",
         layers=[L("HDG_AR15_M16A4_M5RasUnder", "ras_lower")],
         parents=[P("ar15_hg_lower", HG_LOWER_RAS, True), P("ar15_hg_lower_ras")],
         sockets=[S("picatinny_handguard_bottom", RAS_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=20, railTrack="hg_bottom", trackOriginStep=8)]),
    dict(defName="HDG_AR15_Handguard_M4RAS", slot="handguard", massKg=0.16,
         label="M4 carbine rail system handguard",
         description="Upper half of a two-piece aluminium carbine rail system that locks between the delta ring and carbine handguard cap. Rails run along its top and sides.",
         layers=[L("HDG_AR15_M4A1_M4RasUpper", "ras_upper"),
                 L("HDG_AR15_M4A1_RASHandguardCap", "handguard_cap")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_hg_cap_carbine")],
         sockets=[S("ar15_hg_lower", (1184, 193)), S("ar15_hg_lower_m4ras", (1184, 193)),
                  S("picatinny_handguard_top", (1560, 130), stepPixels=24, minStep=-15, maxStep=1, railTrack="hg_top", trackOriginStep=15),
                  S("picatinny_handguard_side", (1400, 204), stepPixels=24, minStep=-8, maxStep=8, railTrack="hg_side", trackOriginStep=8)]),
    dict(defName="HDG_AR15_HandguardLower_M4RAS", slot="handguard_lower", massKg=0.15,
         label="M4 carbine rail system handguard lower half",
         description="Lower half of the carbine rail system, with a bottom rail for foregrips and rail panels.",
         layers=[L("HDG_AR15_M4A1_M4RasUnder", "ras_lower")],
         parents=[P("ar15_hg_lower", (1184, 193), True), P("ar15_hg_lower_m4ras")],
         sockets=[S("picatinny_handguard_bottom", RAS_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=7, railTrack="hg_bottom", trackOriginStep=8)]),
    # ---- KAC rail panels, AN/PEQ-15 & SureFire M600
    dict(defName="HDG_AR15_RailPanel_Side_11Rib", slot=RAIL_SIDE, shared=True, massKg=0.04,
         label="11-rib side rail panel",
         description="Full-length ribbed polymer rail cover (6.125 in) snapped onto the side Picatinny rail for heat shielding and grip.",
         layers=[L("HDG_AR15_M4A1_KacPanelSide", "rail_panel_side")],
         parents=[panel_link("picatinny_handguard_side", SIDE_RAIL, PANEL_FULL)]),
    dict(defName="HDG_AR15_RailPanel_Side_6Rib", slot=RAIL_SIDE, shared=True, massKg=0.025,
         label="6-rib short side rail panel",
         description="Short ribbed polymer rail cover (3.5 in) for the side rail, leaving room forward for a weapon light.",
         layers=[L("HDG_AR15_M4A1_KacPanelSideShort", "rail_panel_side")],
         parents=[panel_link("picatinny_handguard_side", SIDE_RAIL, PANEL_SHORT)]),
    dict(defName="HDG_AR15_RailPanel_Top_11Rib", railVariantOf="HDG_AR15_RailPanel_Side_11Rib", slot=RAIL_TOP, shared=True, massKg=0.04,
         label="11-rib upper rail panel",
         description="Full-length ribbed polymer rail cover (6.125 in) snapped onto the top handguard rail.",
         layers=[L("HDG_AR15_M4A1_KacPanelUpper", "rail_panel_top")],
         parents=[panel_link("picatinny_handguard_top", TOP_RAIL, PANEL_FULL)]),
    dict(defName="HDG_AR15_RailPanel_Top_6Rib", railVariantOf="HDG_AR15_RailPanel_Side_6Rib", slot=RAIL_TOP, shared=True, massKg=0.025,
         label="6-rib short upper rail panel",
         description="Short ribbed polymer rail cover (3.5 in) for the rear of the top handguard rail, leaving room forward for a laser aiming module.",
         layers=[L("HDG_AR15_M4A1_KacPanelUpperShort", "rail_panel_top")],
         parents=[panel_link("picatinny_handguard_top", TOP_RAIL, PANEL_SHORT)]),
    dict(defName="HDG_AR15_RailPanel_Bottom_11Rib", railVariantOf="HDG_AR15_RailPanel_Side_11Rib", slot=RAIL_BOTTOM, shared=True, massKg=0.04,
         label="11-rib lower rail panel",
         description="Full-length ribbed polymer rail cover (6.125 in) snapped onto the bottom handguard rail when no foregrip is fitted.",
         layers=[L("HDG_AR15_M4A1_KacPanelLower", "rail_panel_bottom")],
         parents=[panel_link("picatinny_handguard_bottom", RAS_BOTTOM_RAIL, PANEL_FULL)]),
    dict(defName="HDG_AR15_RailPanel_Bottom_6Rib", railVariantOf="HDG_AR15_RailPanel_Side_6Rib", slot=RAIL_BOTTOM, shared=True, massKg=0.025,
         label="6-rib short lower rail panel",
         description="Short ribbed polymer rail cover (3.5 in) for the rear of the bottom handguard rail, sized to sit behind a vertical foregrip.",
         layers=[L("HDG_AR15_M4A1_KacPanelLowerShort", "rail_panel_bottom")],
         parents=[panel_link("picatinny_handguard_bottom", RAS_BOTTOM_RAIL, PANEL_SHORT)]),
    dict(defName="HDG_AR15_Laser_ANPEQ15", slot=RAIL_TOP, shared=True, massKg=0.21,
         label="AN/PEQ-15 aiming laser",
         description="Rail-mounted visible and infrared aiming laser with an integrated illuminator, clamped to the top handguard rail.",
         laserEmitter=(1750, 112),
         laser=dict(color="(1,0.08,0.05,0.85)", beamWidth=0.018, dotSize=0.12, drawDot=True, maxLength=40),
         layers=[L("HDG_AR15_MK18_AnPeq15", "rail_top")],
         parents=[P("picatinny_handguard_top", TOP_RAIL, True, screws=[(1554, 137)], clamp=(1527, 1585), body=(1469, 1750))]),
    dict(defName="HDG_AR15_Laser_ANPEQ15_Side", railVariantOf="HDG_AR15_Laser_ANPEQ15", slot=RAIL_SIDE, shared=True, massKg=0.21,
         label="AN/PEQ-15 aiming laser (side)",
         description="Rail-mounted visible and infrared aiming laser with an integrated illuminator, clamped to the side handguard rail.",
         laserEmitter=(1753, 199),
         laser=dict(color="(1,0.08,0.05,0.85)", beamWidth=0.018, dotSize=0.12, drawDot=True, maxLength=40),
         layers=[L("HDG_AR15_MK18_AnPeq15Side", "rail_side")],
         parents=[P("picatinny_handguard_side", SIDE_RAIL, True, screws=[(1557, 204)], clamp=(1530, 1588), body=(1472, 1753))]),
    dict(defName="HDG_AR15_Laser_ANPEQ15_Bottom", railVariantOf="HDG_AR15_Laser_ANPEQ15", slot=RAIL_BOTTOM, shared=True, massKg=0.21,
         label="AN/PEQ-15 aiming laser (bottom)",
         description="Rail-mounted visible and infrared aiming laser with an integrated illuminator, clamped upside down under the bottom handguard rail.",
         laserEmitter=(1774, 281),
         laser=dict(color="(1,0.08,0.05,0.85)", beamWidth=0.018, dotSize=0.12, drawDot=True, maxLength=40),
         layers=[L("HDG_AR15_MK18_AnPeq15Bottom", "rail_bottom")],
         parents=[P("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, True, screws=[(1578, 256)], clamp=(1551, 1609), body=(1493, 1774))]),
    dict(defName="HDG_AR15_Light_M600", slot=RAIL_SIDE, shared=True, massKg=0.14,
         label="M600 scout weapon light",
         description="High-output LED weapon light with a remote pressure switch, mounted on the side handguard rail.",
         flashlightEmitter=(1761, 192),
         flashlight=dict(color="(1,0.95,0.75,0.28)", nearWidth=0.3, farWidth=1.45, lengthOvershoot=0.3, circleRadius=0.7,
                         closeRange=3.5, closeRangeMinScale=0.2, maxRange=24, hediff="HD_WeaponFlashlightDazzle",
                         intensity=1, affectsMechanoids=False, affectsAnimals=True),
         layers=[L("HDG_AR15_MK18_SureFireM600", "rail_side")],
         parents=[P("picatinny_handguard_side", SIDE_RAIL, True, screws=[(1555, 204)], clamp=(1522, 1589), body=(1427, 1761))]),
    dict(defName="HDG_AR15_Light_M600_Top", railVariantOf="HDG_AR15_Light_M600", slot=RAIL_TOP, shared=True, massKg=0.14,
         label="M600 scout weapon light (top)",
         description="High-output LED weapon light with a remote pressure switch, mounted on the top handguard rail.",
         flashlightEmitter=(1763, 107),
         flashlight=dict(color="(1,0.95,0.75,0.28)", nearWidth=0.3, farWidth=1.45, lengthOvershoot=0.3, circleRadius=0.7,
                         closeRange=3.5, closeRangeMinScale=0.2, maxRange=24, hediff="HD_WeaponFlashlightDazzle",
                         intensity=1, affectsMechanoids=False, affectsAnimals=True),
         layers=[L("HDG_AR15_MK18_SureFireM600Top", "rail_top")],
         parents=[P("picatinny_handguard_top", TOP_RAIL, True, screws=[(1554, 131)], clamp=(1518, 1590), body=(1427, 1762))]),
    dict(defName="HDG_AR15_Light_M600_Bottom", railVariantOf="HDG_AR15_Light_M600", slot=RAIL_BOTTOM, shared=True, massKg=0.14,
         label="M600 scout weapon light (bottom)",
         description="High-output LED weapon light with a remote pressure switch, hung under the bottom handguard rail.",
         flashlightEmitter=(1787, 285),
         flashlight=dict(color="(1,0.95,0.75,0.28)", nearWidth=0.3, farWidth=1.45, lengthOvershoot=0.3, circleRadius=0.7,
                         closeRange=3.5, closeRangeMinScale=0.2, maxRange=24, hediff="HD_WeaponFlashlightDazzle",
                         intensity=1, affectsMechanoids=False, affectsAnimals=True),
         layers=[L("HDG_AR15_MK18_SureFireM600Bottom", "rail_bottom")],
         parents=[P("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, True, screws=[(1579, 261)], clamp=(1542, 1614), body=(1451, 1786))]),
    dict(defName="HDG_AR15_Underbarrel_M203", slot="underbarrel", massKg=1.36,
         label="40mm grenade launcher",
         description="Single-shot 40mm launcher that takes the place of the lower half of the handguard. Its barrel slides forward in the receiver so that a grenade can be pushed into the breech, then slides back and locks. A trigger guard and a flip-up sight sit behind it.",
         launcher="HD_ModularPart_Underbarrel_M203A2_Part", launcherTravel=340, launcherRoundLayer="launcher_round",
         launcherRounds=[("HD_40mmM381HE_Round", "HDG_AR15_Grenade_M381HE"),
                         ("HD_40mmM441HE_Round", "HDG_AR15_Grenade_M441"),
                         ("HD_40mmXM1060_Round", "HDG_AR15_Grenade_XM1060"),
                         ("HD_40mmM433HEDP_Round", "HDG_AR15_Grenade_M433HEDP"),
                         ("HD_40mmM576MP_Round", "HDG_AR15_Grenade_M576MP"),
                         ("HD_40mmM651CS_Round", "HDG_AR15_Grenade_M651CS"),
                         ("HD_40mmSponge_Round", "HDG_AR15_Grenade_Sponge")],
         layers=[L("HDG_AR15_M16A4_M203Back", "launcher_back", "LauncherBarrel"), L("HDG_AR15_M16A4_M203Trigger", "launcher_trigger"),
                 L("HDG_AR15_M16A4_M203Body", "launcher_body"), L("HDG_AR15_M16A4_M203Barrel", "launcher_barrel", "LauncherBarrel")],
         parents=[P("ar15_ubgl_mount", UBGL_MOUNT, True), P("ar15_hg_lower")]),
    dict(defName="HDG_AR15_Foregrip_TDVG", slot=RAIL_BOTTOM, shared=True, massKg=0.08,
         label="vertical foregrip",
         description="Short ribbed polymer grip clamped under the handguard rail.",
         layers=[L("HDG_AR15_MK18_TDVG", "foregrip")],
         parents=[P("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, True, screws=[(1392, 264)], clamp=(1336, 1449), body=(1336, 1449))]),

    dict(defName="HDG_AR15_BipodAdapter_KAC", slot=RAIL_BOTTOM, shared=True, massKg=0.07,
         label="KAC bipod adapter",
         description="Steel block that clamps under a handguard rail and carries a sling stud, so that a bipod made for hunting rifles fits a rail.",
         layers=[L("HDG_AR15_BipodAdapter", "rail_bottom")],
         parents=[P("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, True, screws=[(1632, 262), (1680, 262)], clamp=(1586, 1714), body=(1586, 1714))],
         sockets=[S("bipod_stud", (1657, 288))]),

    # ---- muzzle devices
    dict(defName="HDG_AR15_Muzzle_A2", slot="muzzle", massKg=0.05,
         label="A2 flash hider",
         description="Birdcage flash hider closed on the underside to keep dust down when firing prone.",
         layers=[L("HDG_AR15_M4A1_USGIA2FlashHider", "muzzle")],
         parents=[P("ar15_muzzle_thread", CARBINE_MUZZLE, True)], muzzle=(2097, 206),
         sockets=[S("ar15_a2_suppressor_mount", HIDER_MOUNT)],
         muzzleDevice=dict(flashSuppression=0.62, coneSpread=7, blastGainDb=-0.5, jets=[(78, 0.55), (60, 0.3)])),
    dict(defName="HDG_AR15_Muzzle_NT4", slot="muzzle", massKg=0.075,
         label="QDSS-NT4 flash hider",
         description="A2-pattern quick-detach flash hider with shallow labyrinth grooves around its cage and a precision rear locking groove for the QDSS-NT4 sound suppressor.",
         layers=[L("HDG_AR15_M4A1_NT4FlashHider", "muzzle")],
         parents=[P("ar15_muzzle_thread", CARBINE_MUZZLE, True)], muzzle=(2097, 206),
         sockets=[S("ar15_nt4_suppressor_mount", HIDER_MOUNT)],
         muzzleDevice=dict(flashSuppression=0.65, coneSpread=7, blastGainDb=-0.5, jets=[(78, 0.55), (60, 0.3)])),
    dict(defName="HDG_AR15_Muzzle_SF4F", slot="muzzle", massKg=0.11,
         label="four-prong flash hider",
         description="Long flash hider with four slotted prongs and a collar ahead of its thread. The collar locks a sound suppressor on.",
         layers=[L("HDG_AR15_MK18_SF4F", "muzzle")],
         parents=[P("ar15_muzzle_thread", SHORT_MUZZLE, True)], muzzle=(1910, 205),
         sockets=[S("ar15_suppressor_mount", (HIDER_MOUNT[0] + SHORT_SHIFT, HIDER_MOUNT[1]))],
         muzzleDevice=dict(flashSuppression=0.68, coneSpread=7, blastGainDb=-0.5, jets=[(72, 0.4), (-72, 0.4)])),
    dict(defName="HDG_AR15_Suppressor_RC2", slot="suppressor", massKg=0.58,
         label="sound suppressor",
         description="Stainless baffle stack in a tan tube that slips over a four-prong flash hider and locks onto its collar. The baffles trap and slow the propellant gas.",
         layers=[L("HDG_AR15_MK18_RC2Suppresor", "suppressor")],
         parents=[P("ar15_suppressor_mount", (HIDER_MOUNT[0] + SHORT_SHIFT, HIDER_MOUNT[1]), True)],
         muzzle=(2117, 204),
         muzzleDevice=dict(flashSuppression=0.95, coneSpread=10, baffled=True, blastGainDb=-26, jets=[])),
    dict(defName="HDG_AR15_Suppressor_NT4", slot="suppressor", massKg=0.62,
         label="QDSS-NT4 5.56mm sound suppressor",
         description="Quick-detach 5.56mm sound suppressor with a perforated heat shroud that slips over a QDSS-NT4 flash hider and locks onto its rear groove with a gate latch.",
         layers=[L("HDG_AR15_Suppressor_NT4", "suppressor")],
         parents=[P("ar15_nt4_suppressor_mount", HIDER_MOUNT, True, loose=["ar15_a2_suppressor_mount"], penalty=0.04)],
         muzzle=(2382, 205),
         muzzleDevice=dict(flashSuppression=0.94, coneSpread=10, baffled=True, blastGainDb=-25, jets=[])),
    dict(defName="HDG_AR15_Muzzle_A1", slot="muzzle", massKg=0.05,
         label="A1 flash hider",
         description="Birdcage flash hider with open slots all round.",
         layers=[L("HDG_AR15_M16A1_USGIA1FlashHider", "muzzle")],
         parents=[P("ar15_muzzle_thread", RIFLE_MUZZLE, True)], muzzle=(2446, 206),
         muzzleDevice=dict(flashSuppression=0.5, coneSpread=8, blastGainDb=-0.5, jets=[(72, 0.45), (-72, 0.45)])),
    dict(defName="HDG_AR15_Muzzle_3Prong", slot="muzzle", massKg=0.05,
         label="three-prong flash hider",
         description="Early flash hider with three long open prongs. It breaks up the flash well, but the open prongs catch on brush.",
         layers=[L("HDG_AR15_Muzzle3prong", "muzzle")],
         parents=[P("ar15_muzzle_thread", RIFLE_MUZZLE, True)], muzzle=(2446, 205),
         muzzleDevice=dict(flashSuppression=0.6, coneSpread=9, blastGainDb=-0.5, jets=[(60, 0.4), (-60, 0.4)])),
    dict(defName="HDG_AR15_Muzzle_556_CharlieASR", slot="muzzle", massKg=0.10,
         label="Charlie ASR muzzle brake (5.56mm)",
         description="Three-chamber 5.56mm muzzle brake with an external ASR taper mount for the Hybrid 46M sound suppressor.",
         layers=[L("HDG_AR15_M4A1_CharlieAsrBrake_556", "muzzle")],
         parents=[P("ar15_muzzle_thread", SHORT_MUZZLE, True)], muzzle=(1883, 205),
         sockets=[S("ar15_458_suppressor_mount", CHARLIE_ASR_SUPP)],
         muzzleDevice=dict(flashSuppression=0.25, coneSpread=6, blastGainDb=3.0, jets=[(90, 0.75), (-90, 0.75)])),
    dict(defName="HDG_AR15_Muzzle_458_CharlieASR", slot="muzzle", massKg=0.12,
         label="Charlie ASR muzzle brake (.458)",
         description="Heavy big-bore muzzle brake with dual side baffles and an external taper mount for a .458 suppressor.",
         layers=[L("HDG_AR15_M4A1_CharlieAsrMountWithMuzzleBrake", "muzzle")],
         parents=[P("ar15_458_muzzle_thread", SHORT_MUZZLE, True)], muzzle=(1896, 205),
         sockets=[S("ar15_458_suppressor_mount", CHARLIE_ASR_SUPP)],
         muzzleDevice=dict(flashSuppression=0.25, coneSpread=6, blastGainDb=3.5, jets=[(90, 0.8), (-90, 0.8)])),
    dict(defName="HDG_AR15_Muzzle_458_KVPLinear", slot="muzzle", massKg=0.10,
         label="KVP linear compensator (.458)",
         description="Forward-directing linear compensator bored for .458 SOCOM, pushing muzzle blast and concussion downrange.",
         layers=[L("HDG_AR15_M4A1_KawValleyPrecisionLinearComp_458", "muzzle")],
         parents=[P("ar15_458_muzzle_thread", SHORT_MUZZLE, True)], muzzle=(1872, 205),
         muzzleDevice=dict(flashSuppression=0.55, coneSpread=4, blastGainDb=-2.0, jets=[])),
    dict(defName="HDG_AR15_Suppressor_Hybrid46M", slot="suppressor", shared=True, massKg=0.45,
         label="Hybrid 46M sound suppressor",
         description="Modular multi-caliber sound suppressor rated up to .46 cal (.458 SOCOM and 7.62x51mm) that locks onto a SilencerCo ASR mount.",
         layers=[L("HDG_AR15_M4A1_SilencercoHybrid46m", "suppressor")],
         parents=[P("ar15_458_suppressor_mount", CHARLIE_ASR_SUPP, True)],
         muzzle=(2217, 205),
         muzzleDevice=dict(flashSuppression=0.92, coneSpread=10, baffled=True, blastGainDb=-24, jets=[])),

    # ---- magazines
    dict(defName="HDG_AR15_Magazine_30", slot="magazine", massKg=0.12, capacity=30, capacity458=10,
         label="30-round STANAG magazine",
         description="Curved aluminium box magazine holding thirty 5.56mm rounds, or ten .458 SOCOM rounds single-stack.",
         layers=[L("HDG_AR15_M4A1_Stanag30", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_20", slot="magazine", massKg=0.09, capacity=20, capacity458=7,
         label="20-round STANAG magazine",
         description="Straight aluminium box magazine holding twenty 5.56mm rounds, or seven .458 SOCOM rounds single-stack.",
         layers=[L("HDG_AR15_M16A1_Stanag20", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_EPM30", slot="magazine", massKg=0.12, capacity=30, capacity458=10,
         label="30-round enhanced performance magazine",
         description="Tan box magazine with deep ribs along its curved body and a hard follower, holding thirty 5.56mm rounds or ten .458 SOCOM rounds single-stack.",
         layers=[L("HDG_AR15_M16A4_Stanag30EPM", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_PMAG30", slot="magazine", massKg=0.12, capacity=30, capacity458=10,
         label="30-round polymer magazine",
         description="Impact-resistant polymer box magazine with a ribbed window down its side, holding thirty 5.56mm rounds or ten .458 SOCOM rounds single-stack.",
         layers=[L("HDG_AR15_M16A4_Pmag30", "magazine")],
         # Rounds of a full magazine, measured on its image (magazine_stack.py): plain body walls between
         # rows 40 and 418 (below the feed lips, above the floor plate); the last round's case head at
         # row 371, above the follower and the compressed spring.
         magazineStack=dict(bodyTop=40, bodyBottom=418, followerY=371),
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_Surefire60", slot="magazine", massKg=0.22, capacity=60,
         cartridge=dict(boreMm=5.56),
         label="60-round quad-stack magazine",
         description="High-capacity SureFire MAG5-60 anodized aluminium quad-stack casket magazine holding sixty 5.56x45mm rounds in a wider lower body that tapers into a standard AR-15 magwell.",
         layers=[L("HDG_AR15_M4A1_SurefireMag60", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),

    dict(defName="HDG_AR15_Magazine_PMAG40", slot="magazine", massKg=0.15, capacity=40, capacity458=13,
         label="40-round polymer magazine",
         description="Tan polymer box magazine, longer than the usual one, with a waffle pattern pressed into its sides. Holds forty 5.56mm rounds.",
         layers=[L("HDG_AR15_MagPmag40", "magazine")],
         magazineStack=dict(bodyTop=40, bodyBottom=525, followerY=478),
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_D60", slot="magazine", massKg=0.3, capacity=60,
         cartridge=dict(boreMm=5.56),
         label="60-round polymer drum",
         description="Polymer drum magazine that hangs no lower than a box magazine half its size. A lever on its side takes the spring's load off while it is filled. Holds sixty 5.56mm rounds.",
         layers=[L("HDG_AR15_MagD60", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Grip_SIG", slot="pistol_grip", massKg=0.08,
         label="SIG pistol grip",
         description="Tan polymer pistol grip with a steep angle, a high beavertail and roughened side panels.",
         layers=[L("HDG_AR15_GripSig", "grip")],
         parents=[P("ar15_grip_mount", GRIP_MOUNT, True)]),
    dict(defName="HDG_AR15_Stock_SLK", slot="stock", massKg=0.24,
         label="SL-K compact stock",
         description="Short tan collapsible stock with a sloping cheek rest and a rubber butt pad. A shroud keeps its release lever from catching on gear.",
         layers=[L("HDG_AR15_StockSlk", "stock")],
         parents=[P("ar15_stock_carbine", CARBINE_STOCK, True)]),

    # ---- CMMG Banshee 9x19mm Radial Delayed Blowback conversion suite (MkGs + Mk4)
    dict(defName="HDG_AR15_Lower_BansheeMkGs", slot="lower_receiver", required=True, massKg=0.24,
         label="CMMG Banshee MkGs 9mm lower receiver",
         description="Billet-style 9x19mm AR lower receiver with an angled, flared Glock-pattern magazine well, integrated trigger guard, and extended magazine release.",
         layers=[L("HDG_AR15_Banshee_LowerMkGs", "lower")],
         sockets=[S("ar15_upper_pins", UPPER_PINS), S("ar15_buffer_thread", BUFFER_THREAD),
                  S("ar15_grip_mount", GRIP_MOUNT), S("ar15_fcg_pocket", FCG_POCKET), S("ar15_magwell_glock", MAGWELL)]),
    dict(defName="HDG_AR15_Grip_Zeroed", slot="pistol_grip", massKg=0.075,
         label="CMMG ZEROED pistol grip",
         description="Modern tactical pistol grip with a steeper ergonomic angle, high beavertail, and stippled grip surface.",
         layers=[L("HDG_AR15_Banshee_ZeroedGrip", "grip")],
         parents=[P("ar15_grip_mount", GRIP_MOUNT, True)]),
    dict(defName="HDG_AR15_Stock_RipStock", slot="stock", massKg=0.19,
         label="CMMG RipStock compact stock",
         description="Ultra-compact five-position telescoping carbine stock with a minimalist buttpad and fast-deploying P3 latch.",
         layers=[L("HDG_AR15_Banshee_RipStock", "stock")],
         parents=[P("ar15_stock_carbine", CARBINE_STOCK, True)]),
    dict(defName="HDG_AR15_Upper_9mm", slot="upper_receiver", required=True, massKg=0.19,
         ejectionPort=(1055, 205), caseDeflector=(960, 195),
         label="CMMG Banshee 9mm slick-side upper receiver",
         description="Faceted flat-top CMMG Banshee 9mm upper receiver with an enlarged Radial Delayed Blowback ejection port, low-profile angular brass deflector, and no forward assist.",
         layers=[L("HDG_AR15_M4A1_M4a1upperBack", "upper_back"), L("HDG_AR15_Banshee_Upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("ar15_barrel_9mm", BARREL_SEAT), S("ar15_bolt_channel_9mm", BOLT_CHANNEL),
                  S("ar15_charging_handle", CH_SEAT),
                  S("picatinny_receiver_front", RAIL_FRONT, stepPixels=24, minStep=-14, maxStep=2, railTrack="receiver_top", trackOriginStep=14),
                  S("picatinny_receiver_rear", RAIL_REAR, stepPixels=24, minStep=-4, maxStep=12, railTrack="receiver_top", trackOriginStep=4)]),
    dict(defName="HDG_AR15_Carrier_9mm", slot="bolt_carrier", required=True, massKg=0.28, gasSystem=True,
         label="CMMG 9mm RDB bolt carrier",
         description="Radial Delayed Blowback steel bolt carrier for CMMG Banshee 9x19mm uppers. Runs without a gas tube and uses a rotating cam slot for significantly softer recoil than straight blowback.",
         layers=[L("HDG_AR15_Banshee_RDBCarrier", "carrier", "BoltCarrier")],
         parents=[P("ar15_bolt_channel_9mm", BOLT_CHANNEL, True), P("ar15_buffer_face")],
         sockets=[S("ar15_carrier_bolt_9mm", CARRIER_BOLT)]),
    dict(defName="HDG_AR15_Bolt_9mm", slot="bolt", required=True, massKg=0.055,
         cartridge=dict(boreMm=9.02),
         label="CMMG 9mm RDB rotating bolt",
         description="Multi-lug rotating 9x19mm bolt with beveled locking lugs that mechanically delay unlocking under chamber pressure.",
         layers=[L("HDG_AR15_Banshee_RDBBolt", "bolt", "BoltCarrier")],
         parents=[P("ar15_carrier_bolt_9mm", CARRIER_BOLT, True)]),
    dict(defName="HDG_AR15_Barrel_9mm_5", slot="barrel", required=True, massKg=0.32, gasDrive=0.95,
         barrelLengthInches=5, muzzle=(1452, 205),
         cartridge=dict(boreMm=9.02, energy=0.30, velocityMs=345, bulletLengthMm=15),
         label="CMMG Banshee 5-inch 9mm RDB barrel",
         description="Ultra-compact 5-inch medium-taper 4140CM steel barrel chambered in 9x19mm Parabellum for Radial Delayed Blowback uppers, threaded 1/2x28 with no gas port.",
         layers=[L("HDG_AR15_Banshee_Barrel5", "barrel")],
         parents=[P("ar15_barrel_9mm", BARREL_SEAT, True)],
         sockets=[S("ar15_9mm_muzzle_thread", (1452, 205)), S("ar15_delta_ring", BARREL_SEAT)]),
    dict(defName="HDG_AR15_Barrel_9mm_8", slot="barrel", required=True, massKg=0.46, gasDrive=0.95,
         barrelLengthInches=8, muzzle=(1633, 205),
         cartridge=dict(boreMm=9.02, energy=0.34, velocityMs=375, bulletLengthMm=15),
         label="CMMG Banshee 8-inch 9mm RDB barrel",
         description="Balanced 8-inch medium-taper 4140CM steel barrel chambered in 9x19mm Parabellum for Radial Delayed Blowback uppers, threaded 1/2x28 with no gas port.",
         layers=[L("HDG_AR15_Banshee_Barrel8", "barrel")],
         parents=[P("ar15_barrel_9mm", BARREL_SEAT, True)],
         sockets=[S("ar15_9mm_muzzle_thread", (1633, 205)), S("ar15_delta_ring", BARREL_SEAT)]),
    dict(defName="HDG_AR15_Handguard_EML4", slot="handguard", freeFloat=True, massKg=0.14,
         label="CMMG EML4 M-LOK handguard",
         description="Compact 4.25-inch free-floating aluminium M-LOK handguard with a full top Picatinny rail and an integrated angled front handstop lip, sized for 5-inch Banshee barrels.",
         layers=[L("HDG_AR15_Banshee_EML4", "eml_handguard")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True)],
         sockets=[S("picatinny_handguard_top", (1560, 130), stepPixels=24, minStep=-15, maxStep=-7, railTrack="hg_top", trackOriginStep=15),
                  S("picatinny_handguard_side", (1400, 204), stepPixels=24, minStep=-8, maxStep=0, railTrack="hg_side", trackOriginStep=8),
                  S("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=0, railTrack="hg_bottom", trackOriginStep=8)]),
    dict(defName="HDG_AR15_Handguard_EML7", slot="handguard", freeFloat=True, massKg=0.19,
         label="CMMG EML7 M-LOK handguard",
         description="Seven-inch free-floating aluminium M-LOK handguard with split front and rear top Picatinny rails, three M-LOK slots per side, and an integrated front handstop lip, sized for 8-inch Banshee barrels.",
         layers=[L("HDG_AR15_Banshee_EML7", "eml_handguard")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True)],
         sockets=[S("picatinny_handguard_top", (1560, 130), stepPixels=24, minStep=-15, maxStep=0, railTrack="hg_top", trackOriginStep=15),
                  S("picatinny_handguard_side", (1400, 204), stepPixels=24, minStep=-8, maxStep=6, railTrack="hg_side", trackOriginStep=8),
                  S("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=7, railTrack="hg_bottom", trackOriginStep=8)]),
    dict(defName="HDG_AR15_Muzzle_9mm_ZeroedLinear", slot="muzzle", shared=True, massKg=0.075, muzzle=(1726, 205),
         muzzleDevice=dict(flashSuppression=0.55, coneSpread=4, blastGainDb=-2.5),
         label="CMMG ZEROED 9mm linear compensator",
         description="Compact fluted 9mm linear compensator that directs muzzle blast and noise forward downrange, standard on CMMG Banshee pistols and SBRs.",
         layers=[L("HDG_AR15_Banshee_ZeroedLinearComp", "muzzle")],
         parents=[P("ar15_9mm_muzzle_thread", (1633, 205), True)]),
    dict(defName="HDG_AR15_Muzzle_9mm_3Lug", slot="muzzle", shared=True, massKg=0.06, muzzle=(1836, 205),
         muzzleDevice=dict(flashSuppression=0.35, coneSpread=6, blastGainDb=-1),
         label="9mm 3-lug quick-detach mount",
         description="Three-lug quick-detach barrel adapter and knurled thread protector for 9x19mm submachine gun suppressors.",
         layers=[L("HDG_AR15_M4A1_Ar9_3LugMount", "muzzle")],
         parents=[P("ar15_9mm_muzzle_thread", (1784, 205), True)],
         sockets=[S("ar15_9mm_suppressor_mount", (1745, 205))]),
    dict(defName="HDG_AR15_Muzzle_9mm_CharlieASR", slot="muzzle", shared=True, massKg=0.09, muzzle=(1861, 205),
         muzzleDevice=dict(flashSuppression=0.30, coneSpread=6, blastGainDb=2.0, jets=[(90, 0.65), (-90, 0.65)]),
         label="Charlie ASR muzzle brake (9mm)",
         description="Compact dual-chamber 9x19mm muzzle brake with an external ASR taper mount for the Hybrid 46M sound suppressor.",
         layers=[L("HDG_AR15_Banshee_CharlieAsrBrake_9mm", "muzzle")],
         parents=[P("ar15_9mm_muzzle_thread", SHORT_MUZZLE, True)],
         sockets=[S("ar15_458_suppressor_mount", CHARLIE_ASR_SUPP)]),
    dict(defName="HDG_AR15_Suppressor_9mm", slot="suppressor", shared=True, massKg=0.31, muzzle=(2217, 205),
         muzzleDevice=dict(flashSuppression=0.95, coneSpread=3, baffled=True, blastGainDb=-22),
         label="Obsidian 9 modular 9mm suppressor",
         description="Slim modular 9x19mm pistol-caliber suppressor locking onto a 3-lug muzzle mount.",
         layers=[L("HDG_AR15_M4A1_Ar9_9mmSuppressor", "suppressor")],
         parents=[P("ar15_9mm_suppressor_mount", (1745, 205), True)]),
    dict(defName="HDG_AR15_Magazine_Glock33", slot="magazine", massKg=0.18, capacity=33,
         cartridge=dict(boreMm=9.02), magazineRound=(1008, 208),
         label="Glock 33-round 9mm magazine",
         description="Extended polymer-over-steel 33-round double-stack 9x19mm Glock stick magazine for CMMG Banshee MkGs lower receivers.",
         layers=[L("HDG_AR15_Banshee_GlockMag33", "magazine")],
         parents=[P("ar15_magwell_glock", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_Glock17", slot="magazine", massKg=0.11, capacity=17,
         cartridge=dict(boreMm=9.02), magazineRound=(1008, 208),
         label="Glock 17-round 9mm magazine",
         description="Standard-length polymer-over-steel 17-round 9x19mm Glock magazine for compact CMMG Banshee MkGs builds.",
         layers=[L("HDG_AR15_Banshee_GlockMag17", "magazine")],
         parents=[P("ar15_magwell_glock", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_9mm_ARC33", slot="magazine", massKg=0.19, capacity=33,
         cartridge=dict(boreMm=9.02), magazineRound=(1014, 204),
         label="CMMG Gen II 33-round 9mm AR magazine",
         description="Curved polymer 9x19mm AR conversion magazine holding thirty-three rounds, allowing standard AR-15 Mk4 lower receivers to feed CMMG Radial Delayed Blowback uppers without a magwell adapter.",
         layers=[L("HDG_AR15_Banshee_ARCMag33", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),

    # ---- M27 IAR / HK416D Short-Stroke Gas Piston Suite (shares AR-15 mags, FCG, buffer, muzzle, optics)
    dict(defName="HDG_AR15_Lower_M27IAR", slot="lower_receiver", required=True, massKg=0.27,
         label="M27 IAR / HK416D lower receiver",
         description="Forged aluminium HK416D lower receiver for the USMC M27 Infantry Automatic Rifle, featuring a straight STANAG-compatible magazine well, oversized winter trigger guard, and ambidextrous safety selector.",
         layers=[L("HDG_AR15_M27_Lower", "lower")],
         sockets=[S("ar15_upper_pins", UPPER_PINS), S("ar15_buffer_thread", BUFFER_THREAD),
                  S("ar15_grip_mount", GRIP_MOUNT), S("ar15_fcg_pocket", FCG_POCKET), S("ar15_magwell", MAGWELL)]),
    dict(defName="HDG_AR15_Upper_M27IAR", slot="upper_receiver", required=True, massKg=0.26,
         ejectionPort=EJECTION_PORT, caseDeflector=CASE_DEFLECTOR,
         label="M27 IAR / HK416 upper receiver",
         description="Reinforced raised-rail (+9mm) HK416 upper receiver machined to clear the short-stroke gas piston operating rod while keeping a continuous top Picatinny rail with the free-float handguard.",
         layers=[L("HDG_AR15_M4A1_M4a1upperBack", "upper_back"), L("HDG_AR15_M27_Upper", "upper")],
         parents=[P("ar15_upper_pins", UPPER_PINS, True)],
         sockets=[S("hk416_barrel_seat", BARREL_SEAT), S("hk416_bolt_channel", BOLT_CHANNEL),
                  S("ar15_charging_handle", CH_SEAT),
                  # 13 rail slots on the raised (+15px) HK416 top rail, matching the 13 teeth of HDG_AR15_M27_Upper.
                  S("picatinny_receiver_front", (1072, 120), stepPixels=24, minStep=-11, maxStep=1, railTrack="receiver_top", trackOriginStep=11),
                  S("picatinny_receiver_rear", (832, 120), stepPixels=24, minStep=-1, maxStep=11, railTrack="receiver_top", trackOriginStep=1)]),
    dict(defName="HDG_AR15_Carrier_HK416", slot="bolt_carrier", required=True, massKg=0.29, gasSystem=True,
         label="HK416 short-stroke piston bolt carrier",
         description="Heavy steel HK416 bolt carrier with an integral solid piston strike anvil in place of a gas key and enlarged rear anti-tilt skis for sustained automatic fire.",
         layers=[L("HDG_AR15_M27_PistonCarrier", "carrier", "BoltCarrier")],
         parents=[P("hk416_bolt_channel", BOLT_CHANNEL, True), P("ar15_buffer_face")],
         sockets=[S("ar15_carrier_bolt", CARRIER_BOLT)]),
    dict(defName="HDG_AR15_Bolt_HK416", slot="bolt", required=True, massKg=0.07,
         label="HK416 reinforced bolt",
         description="Darkened high-strength steel seven-lug HK416 rotating bolt without gas rings, built for short-stroke piston operation and sustained automatic fire.",
         layers=[L("HDG_AR15_M27_BoltHead", "bolt", "BoltCarrier")],
         parents=[P("ar15_carrier_bolt", CARRIER_BOLT, True)]),
    dict(defName="HDG_AR15_ChargingHandle_HK", slot="charging_handle", required=True, massKg=0.04,
         label="HK extended-latch charging handle",
         description="Forged aluminium charging handle fitted with an enlarged HK tactical latch for positive manipulation under optics.",
         layers=[L("HDG_AR15_M27_ChargingHandle", "charging_handle", "ChargingHandle"),
                 L("HDG_AR15_M27_ChargingHandleUpper", "charging_handle_upper", "ChargingHandle")],
         parents=[P("ar15_charging_handle", CH_SEAT, True)]),
    dict(defName="HDG_AR15_Barrel_M27_165", slot="barrel", required=True, massKg=0.92, gasDrive=1.05,
         barrelLengthInches=16.5, muzzle=(2151, 205),
         cartridge=dict(boreMm=5.56, energy=1.04, velocityMs=915, bulletLengthMm=23),
         label="M27 IAR 16.5-inch heavy barrel",
         description="Cold hammer-forged 16.5-inch free-floating heavy 5.56x45mm barrel for the M27 IAR, fitted with an integral bayonet lug and heavy HK barrel nut.",
         layers=[L("HDG_AR15_M27_Barrel165", "barrel")],
         parents=[P("hk416_barrel_seat", BARREL_SEAT, True)],
         sockets=[S("ar15_muzzle_thread", (2151, 205)), S("hk416_gas_journal", (1660, 185)), S("hk416_handguard_mount", BARREL_SEAT),
                  S("hk416_front_sight_seat", HK416_SIGHT_COLLAR)]),
    dict(defName="HDG_AR15_GasBlock_M27", slot="gas_block", required=True, massKg=0.14, adjustableGas=True,
         label="HK416 / M27 piston gas block",
         description="Pinned steel short-stroke piston gas block with a forward gas cylinder regulator and integrated side sling loop.",
         layers=[L("HDG_AR15_M27_GasBlock", "gas_block_low")],
         parents=[P("hk416_gas_journal", (1660, 185), True)],
         sockets=[S("hk416_piston_port", (1612, 158))]),
    dict(defName="HDG_AR15_Piston_HK416", slot="gas_tube", required=True, massKg=0.11, gasSystem=True,
         label="HK416 short-stroke gas piston & rod",
         description="Self-regulating short-stroke gas piston head with steel sealing rings, operating push rod, and return spring that drive the HK416 bolt carrier without blowing hot propellant gas into the receiver.",
         layers=[L("HDG_AR15_M27_PistonRod", "gas_tube")],
         parents=[P("hk416_piston_port", (1612, 158), True)]),
    dict(defName="HDG_AR15_Handguard_M27Quad", slot="handguard", freeFloat=True, massKg=0.34,
         label="M27 IAR 11-inch HK quad-rail handguard",
         description="Free-floating 11-inch aluminium quad-rail handguard locking onto the HK416 barrel nut with a single cross-bolt, matching the raised upper receiver rail height.",
         layers=[L("HDG_AR15_M27_QuadRail11", "eml_handguard")],
         parents=[P("hk416_handguard_mount", BARREL_SEAT, True)],
         sockets=[S("picatinny_handguard_top", (1560, 116), stepPixels=24, minStep=-15, maxStep=6, railTrack="hg_top", trackOriginStep=15),
                  S("picatinny_handguard_side", (1400, 204), stepPixels=24, minStep=-8, maxStep=12, railTrack="hg_side", trackOriginStep=8),
                  S("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, stepPixels=24, minStep=-8, maxStep=12, railTrack="hg_bottom", trackOriginStep=8)]),
    dict(defName="HDG_AR15_Stock_HKE1", slot="stock", massKg=0.32,
         label="HK E1 convex buttstock",
         description="Reinforced polymer six-position collapsible stock with a wide cheek weld, ribbed convex rubber recoil pad, and integral sling loop, standard on the M27 IAR.",
         layers=[L("HDG_AR15_M27_StockHKE1", "stock")],
         parents=[P("ar15_stock_carbine", CARBINE_STOCK, True)]),
    dict(defName="HDG_AR15_Grip_HKV2", slot="pistol_grip", massKg=0.08,
         label="HK V2 battle grip",
         description="Ergonomic polymer pistol grip with a high beavertail backstrap and internal storage compartment, standard on HK416 and M27 IAR rifles.",
         layers=[L("HDG_AR15_M27_GripHKV2", "grip")],
         parents=[P("ar15_grip_mount", GRIP_MOUNT, True)]),
]


# Handling and precision points of each part, in the units of the tree-modded parts
# (ModularWeaponInternalStats; Patches/ModularWeapon_Balance.xml holds their values). Mass comes
# from massKg and barrel length from barrelLengthInches. Positions are metres from the receiver,
# forward positive. The rifle's own points are the frame's internalStats in GraphWeapons_AR15.xml;
# reliability and gas flow come from the graph's own cycling model, not from these points.
# "stock": shoulder support and added length (a collapsible stock at its usual setting).
# "sight": the sight the part is or carries (ModularSightKind).
def ST(**stats):
    return stats


# How the support hand meets each part (GraphWeaponSetup): the hand room along each handguard (rear end at
# the delta ring or barrel nut, front end at the cap, handstop lip or gas block), the tube's top and
# underside, what the hand closes on, grip points, the magazine-well and magazine holds, the stock
# underside used on a bipod, and the switch a C-clamp thumb works.
SETUP = {
    "HDG_AR15_Handguard_M4": dict(supportHand=(1195, 1575), supportHandHeight=(130, 280)),
    "HDG_AR15_Handguard_A1": dict(supportHand=(1195, 1905), supportHandHeight=(132, 288)),
    "HDG_AR15_Handguard_A2": dict(supportHand=(1195, 1905), supportHandHeight=(134, 278)),
    "HDG_AR15_Handguard_RIS2": dict(supportHand=(1200, 1690), supportHandHeight=(132, 268), handSurface="Picatinny"),
    "HDG_AR15_Handguard_M5RAS": dict(supportHand=(1200, 1900), supportHandHeight=(132, 273), handSurface="Picatinny"),
    "HDG_AR15_Handguard_M4RAS": dict(supportHand=(1200, 1578), supportHandHeight=(132, 273), handSurface="Picatinny"),
    "HDG_AR15_Handguard_EML4": dict(supportHand=(1170, 1395), supportHandHeight=(132, 275)),
    "HDG_AR15_Handguard_EML7": dict(supportHand=(1165, 1570), supportHandHeight=(132, 273)),
    "HDG_AR15_Handguard_M27Quad": dict(supportHand=(1160, 1705), supportHandHeight=(118, 280), handSurface="Picatinny"),
    "HDG_AR15_Foregrip_TDVG": dict(gripKind="Vertical", gripPoint=(1392, 400)),
    "HDG_AR15_Lower_M4A1": dict(magwellGrip=(1100, 320)),
    "HDG_AR15_Lower_M16A1": dict(magwellGrip=(1100, 320)),
    "HDG_AR15_Lower_M16A2": dict(magwellGrip=(1100, 320)),
    "HDG_AR15_Lower_BansheeMkGs": dict(magwellGrip=(1095, 320)),
    "HDG_AR15_Lower_M27IAR": dict(magwellGrip=(1100, 325)),
    "HDG_AR15_Magazine_30": dict(magazineGrip=(1060, 470)),
    "HDG_AR15_Magazine_20": dict(magazineGrip=(1030, 420)),
    "HDG_AR15_Magazine_EPM30": dict(magazineGrip=(1060, 470)),
    "HDG_AR15_Magazine_PMAG30": dict(magazineGrip=(1055, 460)),
    "HDG_AR15_Magazine_Surefire60": dict(magazineGrip=(1080, 500)),
    "HDG_AR15_Magazine_PMAG40": dict(magazineGrip=(1060, 470)),
    "HDG_AR15_Magazine_D60": dict(magazineGrip=(1085, 480)),
    "HDG_AR15_Magazine_Glock33": dict(magazineGrip=(990, 470)),
    "HDG_AR15_Magazine_Glock17": dict(magazineGrip=(1005, 400)),
    "HDG_AR15_Magazine_9mm_ARC33": dict(magazineGrip=(1070, 470)),
    "HDG_AR15_Stock_M4": dict(stockSupport=(420, 440)),
    "HDG_AR15_Stock_A1": dict(stockSupport=(360, 430)),
    "HDG_AR15_Stock_A2": dict(stockSupport=(340, 430)),
    "HDG_AR15_Stock_B5": dict(stockSupport=(390, 440)),
    "HDG_AR15_Stock_RipStock": dict(stockSupport=(390, 420)),
    "HDG_AR15_Stock_HKE1": dict(stockSupport=(370, 430)),
    "HDG_AR15_Stock_SLK": dict(stockSupport=(310, 365)),
    "HDG_AR15_Light_M600": dict(thumbSwitch=(1442, 204)),
    "HDG_AR15_Light_M600_Top": dict(thumbSwitch=(1442, 131)),
    "HDG_AR15_Light_M600_Bottom": dict(thumbSwitch=(1466, 261)),
    "HDG_AR15_Laser_ANPEQ15": dict(thumbSwitch=(1490, 137)),
    "HDG_AR15_Laser_ANPEQ15_Side": dict(thumbSwitch=(1493, 204)),
    "HDG_AR15_Laser_ANPEQ15_Bottom": dict(thumbSwitch=(1514, 256)),
}


PART_STATS = {
    # Fire control and grips
    "HDG_AR15_Trigger_Auto": dict(stats=ST(aimStability=0.5)),
    "HDG_AR15_Trigger_AutoA1": dict(stats=ST(aimStability=0.5)),
    # The burst cam changes the pull weight from shot to shot.
    "HDG_AR15_Trigger_Burst": dict(stats=ST(aimStability=-0.5)),
    "HDG_AR15_Grip_A1": dict(stats=ST(aimSpeed=2.0, aimStability=2.5, massPositionMeters=-0.05)),
    "HDG_AR15_Grip_A2": dict(stats=ST(aimSpeed=2.3, aimStability=3, massPositionMeters=-0.05)),
    "HDG_AR15_Grip_MOE": dict(stats=ST(aimSpeed=2.6, aimStability=3.2, massPositionMeters=-0.05)),
    "HDG_AR15_Buffer_Carbine": dict(stats=ST(massPositionMeters=-0.15)),
    "HDG_AR15_Buffer_HK": dict(stats=ST(massPositionMeters=-0.15)),
    "HDG_AR15_Buffer_Rifle": dict(stats=ST(massPositionMeters=-0.2)),
    "HDG_AR15_ActionBuffer_Carbine": dict(stats=ST(massPositionMeters=-0.15)),
    "HDG_AR15_ActionBuffer_Rifle": dict(stats=ST(massPositionMeters=-0.2)),
    # Stocks
    "HDG_AR15_Stock_M4": dict(stats=ST(aimSpeed=2.95, momentOfInertia=0.002, massPositionMeters=-0.12),
                              stock=dict(adjustable=True, retractedOffset=0, extendedOffset=-5,
                                         retractedSupport=0.84, extendedSupport=0.92,
                                         retractedLengthMeters=0.18, extendedLengthMeters=0.26)),
    "HDG_AR15_Stock_A1": dict(stats=ST(aimSpeed=1.8, momentOfInertia=0.004, massPositionMeters=-0.12),
                              stock=dict(support=0.94, lengthMeters=0.255)),
    "HDG_AR15_Stock_A2": dict(stats=ST(aimSpeed=1.6, momentOfInertia=0.005, massPositionMeters=-0.12),
                              stock=dict(support=0.95, lengthMeters=0.27)),
    "HDG_AR15_Stock_B5": dict(stats=ST(aimSpeed=2.8, momentOfInertia=0.003, massPositionMeters=-0.12),
                              stock=dict(adjustable=True, retractedOffset=0, extendedOffset=-5,
                                         retractedSupport=0.87, extendedSupport=0.95,
                                         retractedLengthMeters=0.19, extendedLengthMeters=0.27)),
    # Uppers and sights
    "HDG_AR15_Upper_M4A1": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_Upper_M4A1_458": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_Upper_M16A1": dict(stats=ST(aimSpeed=-0.325), sight="IronRear"),
    "HDG_AR15_Upper_M16A2": dict(stats=ST(aimSpeed=-0.325), sight="IronRear"),
    "HDG_AR15_Upper_M16A4": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_CarryHandle": dict(stats=ST(aimSpeed=-0.325), sight="IronRear"),
    "HDG_AR15_Optic_EXPS3": dict(stats=ST(aimSpeed=-0.975), sight="Holographic"),
    "HDG_AR15_Magnifier_G33": dict(stats=ST(aimSpeed=-1.3), sight="Magnifier"),
    "HDG_AR15_Optic_Vudu": dict(stats=ST(aimSpeed=-2.6, momentOfInertia=0.002), sight="LowPowerVariableOptic"),
    "HDG_AR15_OpticMount_TA51": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_Optic_TA11": dict(stats=ST(aimSpeed=-1.95), sight="Scope"),
    "HDG_AR15_Optic_RMR_RM35": dict(stats=ST(aimSpeed=-0.3), sight="Reflex"),
    "HDG_AR15_Optic_Razor": dict(stats=ST(aimSpeed=-2.6, momentOfInertia=0.002), sight="LowPowerVariableOptic"),
    "HDG_AR15_Optic_Tango6T": dict(stats=ST(aimSpeed=-2.7, momentOfInertia=0.002), sight="LowPowerVariableOptic"),
    # Heavier than a scope with its mount, and set higher.
    "HDG_AR15_Optic_M157": dict(stats=ST(aimSpeed=-3.6, momentOfInertia=0.003), sight="FireControl", fireControl=(0.5, 10)),
    "HDG_AR15_ScopeMount_Geissele": dict(stats=ST(aimSpeed=-0.3)),
    "HDG_AR15_ScopeMount_SIG": dict(stats=ST(aimSpeed=-0.3)),
    # A folded sight has no sight line; it only weighs a little.
    "HDG_AR15_RearSight_KAC": dict(stats=ST(aimSpeed=-0.05)),
    "HDG_AR15_RearSight_KAC_Up": dict(stats=ST(aimSpeed=-0.15), sight="IronRear"),
    "HDG_AR15_FrontSight_KAC": dict(stats=ST(aimSpeed=-0.05, massPositionMeters=0.3)),
    "HDG_AR15_FrontSight_KAC_Up": dict(stats=ST(aimSpeed=-0.15, massPositionMeters=0.3), sight="IronFront"),
    "HDG_AR15_FrontSight_HK416": dict(stats=ST(aimSpeed=-0.15, massPositionMeters=0.38), sight="IronFront"),
    "HDG_AR15_BipodAdapter_KAC": dict(stats=ST(massPositionMeters=0.28)),
    "HDG_AR15_Muzzle_3Prong": dict(stats=ST(recoilImpulse=-0.4, muzzleRise=-0.4, aimSpeed=-0.325, massPositionMeters=0.48,
                                            lengthExtensionMeters=0.04)),
    "HDG_AR15_Magazine_PMAG40": dict(stats=ST(aimSpeed=-0.9, momentOfInertia=0.003, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_D60": dict(stats=ST(aimSpeed=-1.45, momentOfInertia=0.005, massPositionMeters=-0.03)),
    "HDG_AR15_Grip_SIG": dict(stats=ST(aimSpeed=2.8, aimStability=3, massPositionMeters=-0.05)),
    "HDG_AR15_Stock_SLK": dict(stats=ST(aimSpeed=3.1, momentOfInertia=0.002, massPositionMeters=-0.12),
                               stock=dict(adjustable=True, retractedOffset=0, extendedOffset=-5,
                                          retractedSupport=0.85, extendedSupport=0.93,
                                          retractedLengthMeters=0.18, extendedLengthMeters=0.26)),
    # Barrels: a longer barrel adds velocity and range and settles the muzzle, but swings slower.
    "HDG_AR15_Barrel_145": dict(stats=ST(mechanicalPrecision=1, momentOfInertia=0.008, massPositionMeters=0.18415)),
    "HDG_AR15_Barrel_103": dict(stats=ST(mechanicalPrecision=-2, momentOfInertia=0.004, rangeAdjustmentPercent=-12,
                                         massPositionMeters=0.13081)),
    "HDG_AR15_Barrel_20A2": dict(stats=ST(mechanicalPrecision=4, muzzleRise=-0.15, momentOfInertia=0.012,
                                          rangeAdjustmentPercent=8, massPositionMeters=0.254)),
    "HDG_AR15_Barrel_20Pencil": dict(stats=ST(mechanicalPrecision=2, momentOfInertia=0.009, rangeAdjustmentPercent=5,
                                              massPositionMeters=0.254)),
    "HDG_AR15_Barrel_458_105": dict(stats=ST(mechanicalPrecision=-2.5, momentOfInertia=0.005, rangeAdjustmentPercent=-18,
                                              massPositionMeters=0.14)),
    "HDG_AR15_Barrel_458_16": dict(stats=ST(mechanicalPrecision=1.5, momentOfInertia=0.009, rangeAdjustmentPercent=-8,
                                             massPositionMeters=0.20)),
    # Gas blocks with a front sight post
    "HDG_AR15_FrontSightBlock": dict(stats=ST(aimSpeed=-0.065, massPositionMeters=0.35), sight="IronFront"),
    "HDG_AR15_GasBlock_SLRSentry": dict(stats=ST(aimSpeed=-0.065, massPositionMeters=0.45), sight="IronFront"),
    # Handguards: the support hand's grip. A free-floating rail keeps hand pressure off the barrel.
    "HDG_AR15_Handguard_M4": dict(stats=ST(aimSpeed=0.65, momentOfInertia=0.002, massPositionMeters=0.16)),
    "HDG_AR15_HandguardLower_M4": dict(stats=ST(aimSpeed=0.65, momentOfInertia=0.002, massPositionMeters=0.16)),
    "HDG_AR15_Handguard_A1": dict(stats=ST(aimSpeed=1.3, momentOfInertia=0.003, massPositionMeters=0.2)),
    "HDG_AR15_Handguard_A2": dict(stats=ST(aimSpeed=0.65, momentOfInertia=0.002, massPositionMeters=0.2)),
    "HDG_AR15_HandguardLower_A2": dict(stats=ST(aimSpeed=0.65, momentOfInertia=0.002, massPositionMeters=0.2)),
    "HDG_AR15_Handguard_RIS2": dict(stats=ST(aimSpeed=0.25, mechanicalPrecision=1, momentOfInertia=0.003,
                                             massPositionMeters=0.16)),
    "HDG_AR15_HandguardLower_RIS2": dict(stats=ST(aimSpeed=0.225, momentOfInertia=0.002, massPositionMeters=0.16)),
    "HDG_AR15_Handguard_M5RAS": dict(stats=ST(aimSpeed=0.2, momentOfInertia=0.004, massPositionMeters=0.18)),
    "HDG_AR15_HandguardLower_M5RAS": dict(stats=ST(aimSpeed=0.2, momentOfInertia=0.003, massPositionMeters=0.18)),
    # The launcher is a second weapon: it only adds its weight, hung under the handguard.
    "HDG_AR15_Underbarrel_M203": dict(stats=ST(massPositionMeters=0.12)),
    # The grip's handling comes from the hold it gives (GraphGripStyleDef stats); the part adds only its weight.
    "HDG_AR15_Foregrip_TDVG": dict(stats=ST(massPositionMeters=0.2)),
    # Muzzle devices: ports that push the muzzle down, or a suppressor's baffle stack.
    "HDG_AR15_Muzzle_A1": dict(stats=ST(recoilImpulse=-0.6, muzzleRise=-0.6, aimSpeed=-0.325, massPositionMeters=0.48,
                                        lengthExtensionMeters=0.04)),
    "HDG_AR15_Muzzle_A2": dict(stats=ST(recoilImpulse=-0.8, muzzleRise=-1.2, aimSpeed=-0.325, massPositionMeters=0.48,
                                        lengthExtensionMeters=0.035)),
    "HDG_AR15_Muzzle_NT4": dict(stats=ST(recoilImpulse=-0.85, muzzleRise=-1.25, aimSpeed=-0.4, massPositionMeters=0.48,
                                         lengthExtensionMeters=0.038)),
    "HDG_AR15_Muzzle_SF4F": dict(stats=ST(recoilImpulse=-0.6, muzzleRise=-0.8, aimSpeed=-0.65, massPositionMeters=0.48,
                                          lengthExtensionMeters=0.05)),
    "HDG_AR15_Suppressor_RC2": dict(stats=ST(recoilImpulse=-2, muzzleRise=-2.1, aimSpeed=-4.3, momentOfInertia=0.008,
                                             massPositionMeters=0.55, lengthExtensionMeters=0.16)),
    "HDG_AR15_Suppressor_NT4": dict(stats=ST(recoilImpulse=-2.1, muzzleRise=-2.2, aimSpeed=-4.5, momentOfInertia=0.0085,
                                             massPositionMeters=0.56, lengthExtensionMeters=0.167)),
    "HDG_AR15_Muzzle_556_CharlieASR": dict(stats=ST(recoilImpulse=-1.4, muzzleRise=-1.6, aimSpeed=-0.45, massPositionMeters=0.48,
                                                    lengthExtensionMeters=0.05)),
    "HDG_AR15_Muzzle_458_CharlieASR": dict(stats=ST(recoilImpulse=-1.6, muzzleRise=-1.8, aimSpeed=-0.45, massPositionMeters=0.48,
                                                    lengthExtensionMeters=0.05)),
    "HDG_AR15_Muzzle_458_KVPLinear": dict(stats=ST(recoilImpulse=-0.9, muzzleRise=-1.0, aimSpeed=-0.35, massPositionMeters=0.48,
                                                   lengthExtensionMeters=0.045)),
    "HDG_AR15_Suppressor_Hybrid46M": dict(stats=ST(recoilImpulse=-2.2, muzzleRise=-2.2, aimSpeed=-3.8, momentOfInertia=0.007,
                                                   massPositionMeters=0.55, lengthExtensionMeters=0.17)),
    # Magazines: a longer magazine sticks further below the rifle.
    "HDG_AR15_Magazine_30": dict(stats=ST(aimSpeed=-0.65, momentOfInertia=0.002, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_20": dict(stats=ST(aimSpeed=-0.325, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_EPM30": dict(stats=ST(aimSpeed=-0.65, momentOfInertia=0.002, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_PMAG30": dict(stats=ST(aimSpeed=-0.65, momentOfInertia=0.002, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_Surefire60": dict(stats=ST(aimSpeed=-1.35, momentOfInertia=0.005, massPositionMeters=-0.03)),
    # M4 RAS, KAC panels, AN/PEQ-15 & M600
    "HDG_AR15_Handguard_M4RAS": dict(stats=ST(aimSpeed=0.3, momentOfInertia=0.003, massPositionMeters=0.16)),
    "HDG_AR15_HandguardLower_M4RAS": dict(stats=ST(aimSpeed=0.3, momentOfInertia=0.003, massPositionMeters=0.16)),
    "HDG_AR15_RailPanel_Side_11Rib": dict(stats=ST(aimSpeed=0.35, aimStability=0.7, massPositionMeters=0.16)),
    "HDG_AR15_RailPanel_Side_6Rib": dict(stats=ST(aimSpeed=0.2, aimStability=0.4, massPositionMeters=0.14)),
    "HDG_AR15_RailPanel_Top_11Rib": dict(stats=ST(aimSpeed=0.35, aimStability=0.7, massPositionMeters=0.16)),
    "HDG_AR15_RailPanel_Top_6Rib": dict(stats=ST(aimSpeed=0.2, aimStability=0.4, massPositionMeters=0.14)),
    "HDG_AR15_RailPanel_Bottom_11Rib": dict(stats=ST(aimSpeed=0.35, aimStability=0.7, massPositionMeters=0.16)),
    "HDG_AR15_RailPanel_Bottom_6Rib": dict(stats=ST(aimSpeed=0.2, aimStability=0.4, massPositionMeters=0.14)),
    "HDG_AR15_Laser_ANPEQ15": dict(stats=ST(aimSpeed=2.0, aimStability=1.5, mechanicalPrecision=1.0, momentOfInertia=0.002, massPositionMeters=0.24)),
    "HDG_AR15_Laser_ANPEQ15_Side": dict(stats=ST(aimSpeed=2.0, aimStability=1.5, mechanicalPrecision=1.0, momentOfInertia=0.002, massPositionMeters=0.24)),
    "HDG_AR15_Laser_ANPEQ15_Bottom": dict(stats=ST(aimSpeed=2.0, aimStability=1.5, mechanicalPrecision=1.0, momentOfInertia=0.002, massPositionMeters=0.24)),
    "HDG_AR15_Light_M600": dict(stats=ST(aimSpeed=0.8, identificationDistanceMeters=40, momentOfInertia=0.001, massPositionMeters=0.24)),
    "HDG_AR15_Light_M600_Top": dict(stats=ST(aimSpeed=0.8, identificationDistanceMeters=40, momentOfInertia=0.001, massPositionMeters=0.24)),
    "HDG_AR15_Light_M600_Bottom": dict(stats=ST(aimSpeed=0.8, identificationDistanceMeters=40, momentOfInertia=0.001, massPositionMeters=0.24)),
    # CMMG Banshee 9mm suite
    "HDG_AR15_Lower_BansheeMkGs": dict(stats=ST(aimSpeed=0.35)),
    "HDG_AR15_Grip_Zeroed": dict(stats=ST(aimSpeed=2.6, aimStability=3.2, massPositionMeters=-0.05)),
    "HDG_AR15_Stock_RipStock": dict(stats=ST(aimSpeed=3.4, momentOfInertia=0.0015, massPositionMeters=-0.1),
                                    stock=dict(adjustable=True, retractedOffset=0, extendedOffset=-5,
                                               retractedSupport=0.78, extendedSupport=0.88,
                                               retractedLengthMeters=0.14, extendedLengthMeters=0.22)),
    "HDG_AR15_Upper_9mm": dict(stats=ST(aimSpeed=-0.15)),
    "HDG_AR15_Carrier_9mm": dict(stats=ST(recoilImpulse=-0.6, muzzleRise=-0.5)),
    "HDG_AR15_Barrel_9mm_5": dict(stats=ST(recoilImpulse=-1.5, muzzleRise=-1.1, aimSpeed=2.4, mechanicalPrecision=-4.2, momentOfInertia=0.002, rangeAdjustmentPercent=-32, massPositionMeters=0.08)),
    "HDG_AR15_Barrel_9mm_8": dict(stats=ST(recoilImpulse=-1.6, muzzleRise=-1.3, aimSpeed=1.6, mechanicalPrecision=-3.2, momentOfInertia=0.003, rangeAdjustmentPercent=-26, massPositionMeters=0.11)),
    "HDG_AR15_Handguard_EML4": dict(stats=ST(aimSpeed=0.85, aimStability=0.8, mechanicalPrecision=0.8, momentOfInertia=0.0015, massPositionMeters=0.1)),
    "HDG_AR15_Handguard_EML7": dict(stats=ST(aimSpeed=0.55, aimStability=1.1, mechanicalPrecision=1.0, momentOfInertia=0.0022, massPositionMeters=0.13)),
    "HDG_AR15_Muzzle_9mm_ZeroedLinear": dict(stats=ST(recoilImpulse=-0.5, muzzleRise=-0.6, aimSpeed=-0.15, lengthExtensionMeters=0.038, massPositionMeters=0.4)),
    "HDG_AR15_Muzzle_9mm_3Lug": dict(stats=ST(lengthExtensionMeters=0.03, massPositionMeters=0.44)),
    "HDG_AR15_Muzzle_9mm_CharlieASR": dict(stats=ST(recoilImpulse=-0.8, muzzleRise=-0.9, aimSpeed=-0.25, massPositionMeters=0.44,
                                                    lengthExtensionMeters=0.045)),
    "HDG_AR15_Suppressor_9mm": dict(stats=ST(recoilImpulse=-0.4, muzzleRise=-0.5, aimSpeed=-0.9, momentOfInertia=0.008, lengthExtensionMeters=0.17, massPositionMeters=0.5)),
    "HDG_AR15_Magazine_Glock33": dict(stats=ST(aimSpeed=-0.3, momentOfInertia=0.0018, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_Glock17": dict(stats=ST(aimSpeed=0.1, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_9mm_ARC33": dict(stats=ST(aimSpeed=-0.35, momentOfInertia=0.002, massPositionMeters=-0.04)),
    # M27 IAR / HK416D short-stroke piston suite
    "HDG_AR15_Lower_M27IAR": dict(stats=ST(aimSpeed=0.15, aimStability=0.4)),
    "HDG_AR15_Upper_M27IAR": dict(stats=ST(aimSpeed=-0.25, mechanicalPrecision=0.5)),
    "HDG_AR15_Carrier_HK416": dict(stats=ST(recoilImpulse=-0.2, muzzleRise=-0.25, aimStability=0.5)),
    "HDG_AR15_ChargingHandle_HK": dict(stats=ST(aimSpeed=0.2)),
    "HDG_AR15_Barrel_M27_165": dict(stats=ST(recoilImpulse=-0.6, muzzleRise=-0.5, aimSpeed=-0.4, mechanicalPrecision=2.2, momentOfInertia=0.004, rangeAdjustmentPercent=8, massPositionMeters=0.22)),
    "HDG_AR15_GasBlock_M27": dict(stats=ST(massPositionMeters=0.24)),
    "HDG_AR15_Piston_HK416": dict(stats=ST(recoilImpulse=-0.3, muzzleRise=-0.35, aimStability=0.6, massPositionMeters=0.18)),
    "HDG_AR15_Handguard_M27Quad": dict(stats=ST(aimSpeed=0.15, aimStability=1.4, mechanicalPrecision=1.2, momentOfInertia=0.004, massPositionMeters=0.18)),
    "HDG_AR15_Stock_HKE1": dict(stats=ST(aimSpeed=2.7, aimStability=0.8, momentOfInertia=0.003, massPositionMeters=-0.12),
                                stock=dict(adjustable=True, retractedOffset=0, extendedOffset=-5,
                                           retractedSupport=0.88, extendedSupport=0.96,
                                           retractedLengthMeters=0.20, extendedLengthMeters=0.28)),
    "HDG_AR15_Grip_HKV2": dict(stats=ST(aimSpeed=2.5, aimStability=3.4, massPositionMeters=-0.05)),
}
STAT_ORDER = ("recoilImpulse", "muzzleRise", "aimSpeed", "aimStability", "mechanicalPrecision", "momentOfInertia",
              "identificationDistanceMeters", "rangeAdjustmentPercent", "lengthExtensionMeters", "massPositionMeters")


def point(p):
    return "%g,%g" % p


def part_research(def_name):
    if any(k in def_name for k in ("_Optic_", "_Magnifier_", "_OpticMount_", "_ScopeMount_")):
        return ["HelodAdvancedWeaponOptics"]
    if any(k in def_name for k in ("_Suppressor_", "_SF4F", "_458")):
        return ["HelodSpecialOperationsWeapons"]
    if "_Underbarrel_M203" in def_name:
        return ["HelodHighAutomaticRifle", "HelodLowVelocityGrenades"]
    if any(k in def_name for k in (
        "_M16A4", "_Grip_MOE", "_RIS2", "_M5RAS", "_M4RAS", "_RailPanel_", "_Light_",
        "_Foregrip_", "_Barrel_103", "_Stock_B5", "_Buffer_HK",
        "_GasBlock_LowProfile", "_GasBlock_SLRSentry", "_Mag_PMAG", "_Magazine_PMAG40", "_Magazine_D60",
        "_Grip_SIG", "_Stock_SLK", "RearSight_KAC", "FrontSight_KAC", "_BipodAdapter_",
    )):
        return ["HelodHighAutomaticRifle"]
    if any(k in def_name for k in (
        "_M16A1", "_AutoA1", "_Grip_A1", "_Stock_A1", "_20Pencil",
        "_Handguard_A1", "_Muzzle_A1", "_Muzzle_3Prong", "_Mag_20", "_ActionBuffer_Rifle",
        "_Buffer_Rifle", "_GasTube_Rifle", "_FrontSightBlock",
    )):
        return ["HelodLowAutomaticRifle"]
    return ["HelodMidAutomaticRifle"]


def build():
    names = {part["defName"] for part in PARTS}
    assert not set(PART_STATS) - names, set(PART_STATS) - names
    with open(os.path.join(HERE, "manifest.json"), encoding="utf-8") as f:
        manifest = json.load(f)
    boxes = {}
    rounds = {}
    for entry in manifest["parts"]:
        boxes.setdefault(entry["texture"], (entry["x"], entry["y"], entry["width"], entry["height"]))
        if entry["variant"] in ("chamber", "magazine"):
            rounds.setdefault(entry["variant"], (entry["x"], entry["y"]))
    # Accessories traced from other models have their own manifest, on a canvas that stands lower (extra_art.py).
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        for entry in json.load(f)["parts"].values():
            boxes[entry["file"][:-4]] = (entry["x"], entry["y"] - DOWN, entry["w"], entry["h"])
    # Where a cartridge's image sits (top-left) when chambered, and at the top of a magazine.
    by_name = {part["defName"]: part for part in PARTS}
    assert not set(SETUP) - set(by_name), set(SETUP) - set(by_name)
    for name, extra in SETUP.items():
        by_name[name].update(extra)
    for part in PARTS:
        # Other guns take AR-15 grips, and stocks that slide on a carbine buffer tube.
        if part["slot"] == "pistol_grip" or any(link["type"] == "ar15_stock_carbine" for link in part.get("parents", ())):
            part["shared"] = True
        # Rail panels give the hand something to hold where they cover the teeth.
        if "_RailPanel_" in part["defName"]:
            part["railCover"] = True
        # A free-floating tube's front lip is the front edge of its picture.
        if part.get("freeFloat"):
            part["freeFloatFront"] = max(boxes[layer["texture"]][0] + boxes[layer["texture"]][2] for layer in part["layers"])
        if part["slot"] == "upper_receiver":
            part["chamberRound"] = rounds["chamber"]
        elif part["slot"] == "magazine":
            part.setdefault("magazineRound", rounds["magazine"])
    out = ['<?xml version="1.0" encoding="utf-8"?>',
           "<!-- Generated by ArtSource/AR15Vector/build_defs.py from manifest.json. Edit the script, not this file. -->",
           "<Defs>"]
    for part in PARTS:
        out.append("  <Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef>")
        out.append("    <defName>%s</defName>" % part["defName"])
        out.append("    <label>%s</label>" % escape(part["label"]))
        out.append("    <description>%s</description>" % escape(part["description"]))
        out.append("    <family>%s</family>" % FAMILY)
        out.append("    <slot>%s</slot>" % part["slot"])
        if part.get("railVariantOf"):
            assert part["railVariantOf"] in names, part["railVariantOf"]
            out.append("    <railVariantOf>%s</railVariantOf>" % part["railVariantOf"])
        research = part_research(part["defName"])
        if research:
            out.append("    <requiredResearch>%s</requiredResearch>" % "".join("<li>%s</li>" % r for r in research))
        for key in ("massKg", "gasDrive", "bufferMass", "capacity", "capacity458", "barrelLengthInches"):
            if key in part:
                out.append("    <%s>%g</%s>" % (key, part[key], key))
        cart = part.get("cartridge")
        if cart:
            out.append("    <cartridge>")
            for ckey in ("boreMm", "energy", "velocityMs", "bulletLengthMm"):
                if ckey in cart:
                    out.append("      <%s>%g</%s>" % (ckey, cart[ckey], ckey))
            out.append("    </cartridge>")
        if "burst" in part:
            out.append("    <burst>%d</burst>" % part["burst"])
        for key in ("shared", "required", "gasSystem", "adjustableGas"):
            if part.get(key):
                out.append("    <%s>true</%s>" % (key, key))
        if part.get("launcher"):
            out.append("    <launcher>%s</launcher>" % part["launcher"])
            out.append("    <launcherTravel>%d</launcherTravel>" % part["launcherTravel"])
            out.append("    <launcherRoundLayer>%g</launcherRoundLayer>" % LAYER[part["launcherRoundLayer"]])
            first = boxes[part["launcherRounds"][0][1]]
            out.append("    <launcherRound>%d,%d</launcherRound>" % (first[0], first[1]))
            out.append("    <launcherRounds>")
            for ammo, texture in part["launcherRounds"]:
                x, y, w, h = boxes[texture]
                assert (x, y) == (first[0], first[1]), "all cartridges of a launcher start at one point"
                out.append("      <li><ammo>%s</ammo><texPath>%s%s</texPath><size>%d,%d</size></li>" % (ammo, TEX, texture, w, h))
            out.append("    </launcherRounds>")
        for key in ("ejectionPort", "muzzle", "chamberRound", "magazineRound", "laserEmitter", "flashlightEmitter"):
            if key in part:
                out.append("    <%s>%s</%s>" % (key, point(part[key]), key))
        if "freeFloatFront" in part:
            out.append("    <freeFloatFront>%g</freeFloatFront>" % part["freeFloatFront"])
        for key in ("supportHand", "supportHandHeight"):
            if key in part:
                out.append("    <%s>%g~%g</%s>" % (key, part[key][0], part[key][1], key))
        for key in ("handSurface", "gripKind"):
            if key in part:
                out.append("    <%s>%s</%s>" % (key, part[key], key))
        if part.get("railCover"):
            out.append("    <railCover>true</railCover>")
        for key in ("gripPoint", "magwellGrip", "magazineGrip", "stockSupport", "thumbSwitch"):
            if key in part:
                out.append("    <%s>%s</%s>" % (key, point(part[key]), key))
        if part.get("laser"):
            las = part["laser"]
            out.append("    <laser>")
            for lk in ("color", "beamWidth", "dotSize", "drawDot", "maxLength"):
                if lk in las:
                    v = "true" if las[lk] is True else ("false" if las[lk] is False else las[lk])
                    out.append("      <%s>%s</%s>" % (lk, v, lk))
            out.append("    </laser>")
        if part.get("flashlight"):
            fl = part["flashlight"]
            out.append("    <flashlight>")
            for fk in ("color", "nearWidth", "farWidth", "lengthOvershoot", "circleRadius", "closeRange",
                       "closeRangeMinScale", "maxRange", "hediff", "intensity", "affectsMechanoids", "affectsAnimals"):
                if fk in fl:
                    v = "true" if fl[fk] is True else ("false" if fl[fk] is False else fl[fk])
                    out.append("      <%s>%s</%s>" % (fk, v, fk))
            out.append("    </flashlight>")
        if "caseDeflector" in part:
            out.append("    <!-- Front face of the brass deflector, just behind the port. -->")
            out.append("    <caseDeflector>%s</caseDeflector>" % point(part["caseDeflector"]))
        stack = part.get("magazineStack")
        if stack:
            # Image pixels from magazine_stack, written as canvas points like the other markers.
            texture = part["layers"][0]["texture"]
            mx, my = boxes[texture][:2]
            round_size = boxes[STACK_ROUND][2:]
            top_round = (part["magazineRound"][0] - mx, part["magazineRound"][1] - my)
            poses, _ = magazine_stack.stack_poses(os.path.join(TEX_DIR, texture + ".png"), top_round, round_size,
                                                  part["capacity"], stack["bodyTop"], stack["bodyBottom"], stack["followerY"])
            out.append("    <magazineStack>")
            out.append("      <roundSize>%d,%d</roundSize>" % round_size)
            out.append("      <rounds>")
            for x, y, angle in poses:
                out.append("        <li>%.1f,%.1f,%.1f</li>" % (mx + x, my + y, angle))
            out.append("      </rounds>")
            out.append("    </magazineStack>")
            if part.get("capacity458") and "HDG_AR15_Round_458Socom" in boxes:
                round_size_458 = boxes["HDG_AR15_Round_458Socom"][2:]
                poses_458, _ = magazine_stack.stack_poses(os.path.join(TEX_DIR, texture + ".png"), top_round, round_size_458,
                                                          part["capacity458"], stack["bodyTop"], stack["bodyBottom"], stack["followerY"])
                out.append("    <magazineStack458>")
                out.append("      <singleStack>true</singleStack>")
                out.append("      <roundSize>%d,%d</roundSize>" % round_size_458)
                out.append("      <rounds>")
                for x, y, angle in poses_458:
                    out.append("        <li>%.1f,%.1f,%.1f</li>" % (mx + x, my + y, angle))
                out.append("      </rounds>")
                out.append("    </magazineStack458>")
        device = part.get("muzzleDevice")
        if device:
            out.append("    <muzzleDevice>")
            out.append("      <flashSuppression>%g</flashSuppression>" % device["flashSuppression"])
            out.append("      <coneSpread>%g</coneSpread>" % device["coneSpread"])
            if device.get("baffled"):
                out.append("      <baffled>true</baffled>")
            if device.get("blastGainDb"):
                out.append("      <blastGainDb>%g</blastGainDb>" % device["blastGainDb"])
            if device.get("jets"):
                out.append("      <jets>")
                for angle, strength in device["jets"]:
                    out.append("        <li><angle>%g</angle><strength>%g</strength></li>" % (angle, strength))
                out.append("      </jets>")
            out.append("    </muzzleDevice>")
        extra = PART_STATS.get(part["defName"], {})
        stats = extra.get("stats")
        if stats:
            unknown = set(stats) - set(STAT_ORDER)
            assert not unknown, (part["defName"], unknown)
            out.append("    <internalStats>%s</internalStats>" % "".join(
                "<%s>%g</%s>" % (key, stats[key], key) for key in STAT_ORDER if key in stats))
        if extra.get("stock"):
            stock = extra["stock"]
            if stock.get("adjustable"):
                out.append("    <stock><adjustable>true</adjustable><retractedOffset>%g</retractedOffset><extendedOffset>%g</extendedOffset>"
                           "<retractedSupport>%g</retractedSupport><extendedSupport>%g</extendedSupport>"
                           "<retractedLengthMeters>%g</retractedLengthMeters><extendedLengthMeters>%g</extendedLengthMeters></stock>"
                           % (stock["retractedOffset"], stock["extendedOffset"],
                              stock["retractedSupport"], stock["extendedSupport"],
                              stock["retractedLengthMeters"], stock["extendedLengthMeters"]))
            else:
                out.append("    <stock><retractedSupport>%g</retractedSupport><extendedSupport>%g</extendedSupport>"
                           "<retractedLengthMeters>%g</retractedLengthMeters><extendedLengthMeters>%g</extendedLengthMeters></stock>"
                           % (stock["support"], stock["support"], stock["lengthMeters"], stock["lengthMeters"]))
        if extra.get("sight"):
            out.append("    <sight><kind>%s</kind></sight>" % extra["sight"])
        if extra.get("fireControl"):
            out.append("    <fireControl><baseAccuracy>%g</baseAccuracy><minDistance>%g</minDistance></fireControl>" % extra["fireControl"])
        out.append("    <layers>")
        for layer in part["layers"]:
            x, y, w, h = boxes[layer["texture"]]
            out.append("      <li>")
            out.append("        <texPath>%s%s</texPath>" % (TEX, layer["texture"]))
            out.append("        <offset>%d,%d</offset>" % (x, y))
            out.append("        <size>%d,%d</size>" % (w, h))
            out.append("        <layer>%g</layer>" % LAYER[layer["role"]])
            if layer["motion"]:
                out.append("        <motion>%s</motion>" % layer["motion"])
            if layer["pivot"]:
                out.append("        <pivot>%s</pivot>" % point(layer["pivot"]))
            out.append("      </li>")
        out.append("    </layers>")
        if part.get("parents"):
            out.append("    <parents>")
            for link in part["parents"]:
                out.append("      <li>")
                out.append("        <type>%s</type>" % link["type"])
                if link["positions"]:
                    out.append("        <positions>true</positions>")
                if link["anchor"]:
                    out.append("        <anchor>%s</anchor>" % point(link["anchor"]))
                if link["loose"]:
                    out.append("        <looseTypes>%s</looseTypes>" % "".join("<li>%s</li>" % t for t in link["loose"]))
                    out.append("        <loosePenalty>%g</loosePenalty>" % link["penalty"])
                if link["screws"]:
                    out.append("        <screws>%s</screws>" % "".join("<li>%s</li>" % point(sc) for sc in link["screws"]))
                if link["clamp"]:
                    out.append("        <clamp>%g~%g</clamp>" % link["clamp"])
                if link["body"]:
                    out.append("        <body>%g~%g</body>" % link["body"])
                if link["otherRails"]:
                    out.append("        <otherRails>%s</otherRails>" % "".join("<li>%s</li>" % t for t in link["otherRails"]))
                out.append("      </li>")
            out.append("    </parents>")
        if part.get("conflicts"):
            out.append("    <conflicts>")
            for c in part["conflicts"]:
                out.append("      <li>")
                out.append("        <part>%s</part>" % c["part"])
                if c.get("whenAnyParts"):
                    out.append("        <whenAnyParts>%s</whenAnyParts>" % "".join("<li>%s</li>" % w for w in c["whenAnyParts"]))
                out.append("        <reasonKey>%s</reasonKey>" % c["reasonKey"])
                out.append("      </li>")
            out.append("    </conflicts>")
        if part.get("sockets"):
            out.append("    <sockets>")
            for socket in part["sockets"]:
                extra_s = ""
                if socket["capacity"] != 1:
                    extra_s += "<capacity>%d</capacity>" % socket["capacity"]
                for sk in ("stepPixels", "minStep", "maxStep", "railTrack", "trackOriginStep"):
                    if socket.get(sk) is not None:
                        extra_s += "<%s>%s</%s>" % (sk, socket[sk], sk)
                if socket.get("isStockTube"):
                    extra_s += "<isStockTube>true</isStockTube>"
                out.append("      <li><type>%s</type><point>%s</point>%s</li>" % (socket["type"], point(socket["point"]), extra_s))
            out.append("    </sockets>")
        out.append("  </Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef>")
        out.append("")
    out.append("</Defs>")
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out) + "\n")
    used = {layer["texture"] for part in PARTS for layer in part["layers"]}
    # Cartridge images belong to the frames' ammunition lists (GraphWeapons_AR15.xml), not to parts.
    used |= {t for part in PARTS for _, t in part.get("launcherRounds", [])}
    unused = sorted(t for t in set(boxes) - used if not t.startswith("HDG_AR15_Round_"))
    print("wrote", OUT, "parts:", len(PARTS))
    if unused:
        print("unused textures:", ", ".join(unused))


if __name__ == "__main__":
    build()
