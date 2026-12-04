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
OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_AR15.xml")
TEX = "Weapons/ModularGraph/AR15/"
TEX_DIR = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "AR15")
# Every cartridge image is the same size; this one sizes the rounds in a magazine stack.
STACK_ROUND = "HDG_AR15_Round_M855"
FAMILY = "AR15"

# Draw order follows the M4A1 group order in the source (later groups cover earlier ones).
LAYER = {
    "upper_back": 1, "gas_tube": 2, "trigger_body": 3, "trigger": 3.1, "hammer": 3.2,
    "spring": 3.8, "buffer": 3.9, "bolt": 4, "carrier": 4.05, "magazine": 5, "lower": 6, "grip": 7, "buffer_tube": 8, "stock": 9,
    "buffer_tube_rear": 5.9, "barrel": 10, "charging_handle": 11, "upper": 12, "charging_handle_upper": 12.5, "carry_handle": 13, "handguard_upper": 14,
    "handguard_lower": 15, "muzzle": 16, "delta_ring": 17, "handguard_cap": 17.5, "front_sight": 18,
    "gas_block_low": 13.5, "optic_mount": 19.4, "foregrip": 14.5, "suppressor": 16.5, "magnifier": 19, "optic": 19.5,
    # The M5 rail system is drawn over the launcher's body, which hangs from its lower rail.
    "ras_lower": 14.2, "ras_upper": 14.6, "scope_mount": 19.6,
    # The launcher hangs below the upper handguard, so it is drawn under it (its rear housing rises behind the handguard's lower edge).
    # The cartridge (drawn by the window while loading) lies under the body and the barrel it slides into.
    "launcher_back": 13.10, "launcher_trigger": 13.11, "launcher_round": 13.12, "launcher_body": 13.13, "launcher_barrel": 13.14,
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
HG_LOWER_RIS_SEAT = (1195, 215)  # the lower half hangs 20px below where it was drawn, under the upper half's body
HG_LOWER_RAS = (1184, 175)
UBGL_MOUNT = (1184, 175)   # under the barrel, ahead of the receiver: where the launcher clamps on
CH_SEAT = (900, 150)       # where the upper receiver holds the charging handle
CARRIER_BOLT = (1000, 205)  # where the carrier holds the bolt

TRIGGER_PIVOT = (858, 302)
HAMMER_PIVOT = (907, 282)


def L(texture, role, motion=None, pivot=None):
    return {"texture": texture, "role": role, "motion": motion, "pivot": pivot}


def S(type_, point, capacity=1):
    return {"type": type_, "point": point, "capacity": capacity}


def P(type_, anchor=None, positions=False, loose=(), penalty=0.03):
    return {"type": type_, "anchor": anchor, "positions": positions, "loose": list(loose), "penalty": penalty}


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

    # ---- grips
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

    # ---- buffer tubes
    dict(defName="HDG_AR15_Buffer_Carbine", slot="buffer_tube", massKg=0.10,
         label="carbine buffer tube",
         description="Short receiver extension notched for a sliding stock. It houses the carbine buffer and action spring.",
         layers=[L("HDG_AR15_M4A1_ColtStockTube", "buffer_tube")],
         parents=[P("ar15_buffer_thread", BUFFER_THREAD, True)],
         sockets=[S("ar15_buffer_bore_carbine", BUFFER_BORE), S("ar15_stock_carbine", CARBINE_STOCK)]),
    dict(defName="HDG_AR15_Buffer_Rifle", slot="buffer_tube", massKg=0.12,
         label="rifle buffer tube",
         description="Full-length receiver extension inside a fixed stock. It houses the rifle buffer and the long action spring.",
         layers=[L("HDG_AR15_M16A1_ColtStockTube", "buffer_tube_rear")],
         parents=[P("ar15_buffer_thread", BUFFER_THREAD, True)],
         sockets=[S("ar15_buffer_bore_rifle", BUFFER_BORE), S("ar15_stock_rifle", RIFLE_STOCK)]),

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
                  S("ar15_gas_key_port", GAS_KEY_PORT), S("picatinny_receiver_front", RAIL_FRONT),
                  S("picatinny_receiver_rear", RAIL_REAR)],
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
                  S("ar15_gas_key_port", GAS_KEY_PORT), S("picatinny_receiver_front", RAIL_FRONT),
                  S("picatinny_receiver_rear", RAIL_REAR)],
         ejectionPort=EJECTION_PORT, caseDeflector=CASE_DEFLECTOR),
    dict(defName="HDG_AR15_CarryHandle", slot="carry_handle", massKg=0.15,
         label="detachable carrying handle",
         description="Carrying handle with an adjustable rear sight that clamps onto a flat-top rail.",
         layers=[L("HDG_AR15_M4A1_CarringHandle", "carry_handle")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True), P("picatinny_receiver_rear")],
         sockets=[S("ar15_ta_scope_mount", TA_HANDLE_TOP)]),
    dict(defName="HDG_AR15_Optic_EXPS3", slot="optic", massKg=0.32,
         label="holographic sight",
         description="Holographic reflex sight with a laser-lit reticle seen through a window, in a boxy housing with a quick-release rail clamp.",
         layers=[L("HDG_AR15_MK18_EotechG33Exps3", "optic")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True)]),
    dict(defName="HDG_AR15_Magnifier_G33", slot="magnifier", massKg=0.34,
         label="three-power magnifier",
         description="Short magnifying telescope placed behind a reflex sight. Its mount flips it aside when the shooter wants the unmagnified view.",
         layers=[L("HDG_AR15_MK18_EotechG33G33", "magnifier")],
         parents=[P("picatinny_receiver_rear", RAIL_REAR, True)]),

    dict(defName="HDG_AR15_Optic_Vudu", slot="optic", massKg=0.82,
         label="variable-power scope",
         description="Telescopic sight in a 30mm tube with a turret and an illuminated reticle, held in two ring mounts that clamp onto the rail. Its eyepiece reaches back over the rear of the receiver.",
         layers=[L("HDG_AR15_M16A4_Vudu", "optic"), L("HDG_AR15_M16A4_30mmscopemount1", "scope_mount"),
                 L("HDG_AR15_M16A4_30mmscopemount2", "scope_mount")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True), P("picatinny_receiver_rear")]),
    dict(defName="HDG_AR15_OpticMount_TA51", slot="optic_mount", massKg=0.09,
         label="Lumicon TA51 rail mount",
         description="Low saddle mount that clamps a compact fixed-power scope onto a flat-top rail. The scope's mounting boss bolts down into the saddle.",
         layers=[L("HDG_AR15_M16A4_Ta51", "optic_mount")],
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True), P("picatinny_receiver_rear")],
         sockets=[S("ar15_ta_scope_mount", TA_SCOPE_SEAT)]),
    dict(defName="HDG_AR15_Optic_TA11", slot="optic", massKg=0.4,
         label="Lumicon TA11 3.5x scope",
         description="Compact prismatic scope of fixed 3.5x power with a 35mm objective lens, in a forged aluminium housing. A strip of light-gathering fibre lights its reticle by day and a tritium lamp by night, and marks below the centre allow for bullet drop at range. Its mounting boss bolts onto a rail mount or into the groove atop a carrying handle.",
         layers=[L("HDG_AR15_M16A4_Ta11", "optic")],
         parents=[P("ar15_ta_scope_mount", TA_SCOPE_SEAT, True)]),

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
    dict(defName="HDG_AR15_GasTube_Carbine", slot="gas_tube", massKg=0.03, gasSystem=True,
         label="carbine gas tube",
         description="Short gas tube running from a carbine-length gas block back into the upper receiver.",
         layers=[L("HDG_AR15_M4A1_M4CarbineGasTube", "gas_tube")],
         parents=[P("ar15_gas_port_carbine", CARBINE_GAS, True), P("ar15_gas_key_port", GAS_KEY_PORT)]),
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
    dict(defName="HDG_AR15_Handguard_RIS2", slot="handguard", massKg=0.18,
         label="free-floating rail handguard",
         description="Upper half of an aluminium rail system clamped to the barrel nut without touching the barrel. It closes over a low-profile gas block.",
         layers=[L("HDG_AR15_MK18_CBRISIIUpper", "handguard_upper")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_gas_block_low")],
         sockets=[S("ar15_hg_lower", HG_LOWER_RIS_SEAT), S("ar15_hg_lower_ris", HG_LOWER_RIS_SEAT)]),
    dict(defName="HDG_AR15_HandguardLower_RIS2", slot="handguard_lower", massKg=0.18,
         label="free-floating rail handguard lower half",
         description="Lower half of the free-floating rail system. Rails on its underside carry grips and lights.",
         layers=[L("HDG_AR15_MK18_CBRISIIUnder", "handguard_lower")],
         parents=[P("ar15_hg_lower", HG_LOWER_RIS, True), P("ar15_hg_lower_ris")],
         sockets=[S("picatinny_handguard_bottom", RIS_BOTTOM_RAIL)]),
    dict(defName="HDG_AR15_Handguard_M5RAS", slot="handguard", massKg=0.23,
         label="rifle rail system handguard",
         description="Upper half of a two-piece aluminium rail system that clamps around a rifle-length barrel ahead of the delta ring. Rails run along its top and sides.",
         layers=[L("HDG_AR15_M16A4_M5RasUpper", "ras_upper"),
                 L("HDG_AR15_M16A4_HandguardBarrelCapHandguardCap", "handguard_cap")],
         parents=[P("ar15_delta_ring", BARREL_SEAT, True), P("ar15_hg_cap_rifle")],
         sockets=[S("ar15_hg_lower", HG_LOWER_RAS), S("ar15_hg_lower_ras", HG_LOWER_RAS)]),
    dict(defName="HDG_AR15_HandguardLower_M5RAS", slot="handguard_lower", massKg=0.22,
         label="rifle rail system handguard lower half",
         description="Lower half of the rifle rail system, with a rail along its underside for grips and lights.",
         layers=[L("HDG_AR15_M16A4_M5RasUnder", "ras_lower")],
         parents=[P("ar15_hg_lower", HG_LOWER_RAS, True), P("ar15_hg_lower_ras")],
         sockets=[S("picatinny_handguard_bottom", RAS_BOTTOM_RAIL)]),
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
    dict(defName="HDG_AR15_Foregrip_TDVG", slot="foregrip", massKg=0.08,
         label="vertical foregrip",
         description="Short ribbed polymer grip clamped under the handguard rail.",
         layers=[L("HDG_AR15_MK18_TDVG", "foregrip")],
         parents=[P("picatinny_handguard_bottom", RIS_BOTTOM_RAIL, True)]),

    # ---- muzzle devices
    dict(defName="HDG_AR15_Muzzle_A2", slot="muzzle", massKg=0.05,
         label="A2 flash hider",
         description="Birdcage flash hider closed on the underside to keep dust down when firing prone.",
         layers=[L("HDG_AR15_M4A1_USGIA2FlashHider", "muzzle")],
         parents=[P("ar15_muzzle_thread", CARBINE_MUZZLE, True)], muzzle=(2097, 206),
         muzzleDevice=dict(flashSuppression=0.62, coneSpread=7, blastGainDb=-0.5, jets=[(78, 0.55), (60, 0.3)])),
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
    dict(defName="HDG_AR15_Muzzle_A1", slot="muzzle", massKg=0.05,
         label="A1 flash hider",
         description="Birdcage flash hider with open slots all round.",
         layers=[L("HDG_AR15_M16A1_USGIA1FlashHider", "muzzle")],
         parents=[P("ar15_muzzle_thread", RIFLE_MUZZLE, True)], muzzle=(2446, 206),
         muzzleDevice=dict(flashSuppression=0.5, coneSpread=8, blastGainDb=-0.5, jets=[(72, 0.45), (-72, 0.45)])),

    # ---- magazines
    dict(defName="HDG_AR15_Magazine_30", slot="magazine", massKg=0.12, capacity=30,
         label="30-round STANAG magazine",
         description="Curved aluminium box magazine holding thirty 5.56mm rounds.",
         layers=[L("HDG_AR15_M4A1_Stanag30", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_20", slot="magazine", massKg=0.09, capacity=20,
         label="20-round STANAG magazine",
         description="Straight aluminium box magazine holding twenty 5.56mm rounds.",
         layers=[L("HDG_AR15_M16A1_Stanag20", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_EPM30", slot="magazine", massKg=0.12, capacity=30,
         label="30-round enhanced performance magazine",
         description="Tan box magazine with deep ribs along its curved body and a hard follower, holding thirty 5.56mm rounds.",
         layers=[L("HDG_AR15_M16A4_Stanag30EPM", "magazine")],
         parents=[P("ar15_magwell", MAGWELL, True)]),
    dict(defName="HDG_AR15_Magazine_PMAG30", slot="magazine", massKg=0.12, capacity=30,
         label="30-round polymer magazine",
         description="Impact-resistant polymer box magazine with a ribbed window down its side, holding thirty 5.56mm rounds.",
         layers=[L("HDG_AR15_M16A4_Pmag30", "magazine")],
         # Rounds of a full magazine, measured on its image (magazine_stack.py): plain body walls between
         # rows 40 and 418 (below the feed lips, above the floor plate); the last round's case head at
         # row 371, above the follower and the compressed spring.
         magazineStack=dict(bodyTop=40, bodyBottom=418, followerY=371),
         parents=[P("ar15_magwell", MAGWELL, True)]),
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


PART_STATS = {
    # Fire control and grips
    "HDG_AR15_Trigger_Auto": dict(stats=ST(aimStability=0.5)),
    "HDG_AR15_Trigger_AutoA1": dict(stats=ST(aimStability=0.5)),
    # The burst cam changes the pull weight from shot to shot.
    "HDG_AR15_Trigger_Burst": dict(stats=ST(aimStability=-0.5)),
    "HDG_AR15_Grip_A1": dict(stats=ST(aimSpeed=2.0, aimStability=2.5, massPositionMeters=-0.05)),
    "HDG_AR15_Grip_A2": dict(stats=ST(aimSpeed=2.3, aimStability=3, massPositionMeters=-0.05)),
    "HDG_AR15_Buffer_Carbine": dict(stats=ST(massPositionMeters=-0.15)),
    "HDG_AR15_Buffer_Rifle": dict(stats=ST(massPositionMeters=-0.2)),
    "HDG_AR15_ActionBuffer_Carbine": dict(stats=ST(massPositionMeters=-0.15)),
    "HDG_AR15_ActionBuffer_Rifle": dict(stats=ST(massPositionMeters=-0.2)),
    # Stocks
    "HDG_AR15_Stock_M4": dict(stats=ST(aimSpeed=2.95, momentOfInertia=0.002, massPositionMeters=-0.12),
                              stock=dict(support=0.9, lengthMeters=0.22)),
    "HDG_AR15_Stock_A1": dict(stats=ST(aimSpeed=1.8, momentOfInertia=0.004, massPositionMeters=-0.12),
                              stock=dict(support=0.94, lengthMeters=0.255)),
    "HDG_AR15_Stock_A2": dict(stats=ST(aimSpeed=1.6, momentOfInertia=0.005, massPositionMeters=-0.12),
                              stock=dict(support=0.95, lengthMeters=0.27)),
    "HDG_AR15_Stock_B5": dict(stats=ST(aimSpeed=2.8, momentOfInertia=0.003, massPositionMeters=-0.12),
                              stock=dict(support=0.93, lengthMeters=0.22)),
    # Uppers and sights
    "HDG_AR15_Upper_M4A1": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_Upper_M16A1": dict(stats=ST(aimSpeed=-0.325), sight="IronRear"),
    "HDG_AR15_Upper_M16A2": dict(stats=ST(aimSpeed=-0.325), sight="IronRear"),
    "HDG_AR15_Upper_M16A4": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_CarryHandle": dict(stats=ST(aimSpeed=-0.325), sight="IronRear"),
    "HDG_AR15_Optic_EXPS3": dict(stats=ST(aimSpeed=-0.975), sight="Holographic"),
    "HDG_AR15_Magnifier_G33": dict(stats=ST(aimSpeed=-1.3), sight="Magnifier"),
    "HDG_AR15_Optic_Vudu": dict(stats=ST(aimSpeed=-2.6, momentOfInertia=0.002), sight="LowPowerVariableOptic"),
    "HDG_AR15_OpticMount_TA51": dict(stats=ST(aimSpeed=-0.325)),
    "HDG_AR15_Optic_TA11": dict(stats=ST(aimSpeed=-1.95), sight="Scope"),
    # Barrels: a longer barrel adds velocity and range and settles the muzzle, but swings slower.
    "HDG_AR15_Barrel_145": dict(stats=ST(mechanicalPrecision=1, momentOfInertia=0.008, massPositionMeters=0.18415)),
    "HDG_AR15_Barrel_103": dict(stats=ST(mechanicalPrecision=-2, momentOfInertia=0.004, rangeAdjustmentPercent=-12,
                                         massPositionMeters=0.13081)),
    "HDG_AR15_Barrel_20A2": dict(stats=ST(mechanicalPrecision=4, muzzleRise=-0.15, momentOfInertia=0.012,
                                          rangeAdjustmentPercent=8, massPositionMeters=0.254)),
    "HDG_AR15_Barrel_20Pencil": dict(stats=ST(mechanicalPrecision=2, momentOfInertia=0.009, rangeAdjustmentPercent=5,
                                              massPositionMeters=0.254)),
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
    "HDG_AR15_Foregrip_TDVG": dict(stats=ST(aimSpeed=1.65, aimStability=3, muzzleRise=-0.3, massPositionMeters=0.2)),
    # Muzzle devices: ports that push the muzzle down, or a suppressor's baffle stack.
    "HDG_AR15_Muzzle_A1": dict(stats=ST(recoilImpulse=-0.6, muzzleRise=-0.6, aimSpeed=-0.325, massPositionMeters=0.48,
                                        lengthExtensionMeters=0.04)),
    "HDG_AR15_Muzzle_A2": dict(stats=ST(recoilImpulse=-0.8, muzzleRise=-1.2, aimSpeed=-0.325, massPositionMeters=0.48,
                                        lengthExtensionMeters=0.035)),
    "HDG_AR15_Muzzle_SF4F": dict(stats=ST(recoilImpulse=-0.6, muzzleRise=-0.8, aimSpeed=-0.65, massPositionMeters=0.48,
                                          lengthExtensionMeters=0.05)),
    "HDG_AR15_Suppressor_RC2": dict(stats=ST(recoilImpulse=-2, muzzleRise=-2.1, aimSpeed=-4.3, momentOfInertia=0.008,
                                             massPositionMeters=0.55, lengthExtensionMeters=0.16)),
    # Magazines: a longer magazine sticks further below the rifle.
    "HDG_AR15_Magazine_30": dict(stats=ST(aimSpeed=-0.65, momentOfInertia=0.002, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_20": dict(stats=ST(aimSpeed=-0.325, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_EPM30": dict(stats=ST(aimSpeed=-0.65, momentOfInertia=0.002, massPositionMeters=-0.04)),
    "HDG_AR15_Magazine_PMAG30": dict(stats=ST(aimSpeed=-0.65, momentOfInertia=0.002, massPositionMeters=-0.04)),
}
STAT_ORDER = ("recoilImpulse", "muzzleRise", "aimSpeed", "aimStability", "mechanicalPrecision", "momentOfInertia",
              "rangeAdjustmentPercent", "lengthExtensionMeters", "massPositionMeters")


def point(p):
    return "%g,%g" % p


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
    # Where a cartridge's image sits (top-left) when chambered, and at the top of a magazine.
    for part in PARTS:
        if part["slot"] == "upper_receiver":
            part["chamberRound"] = rounds["chamber"]
        elif part["slot"] == "magazine":
            part["magazineRound"] = rounds["magazine"]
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
        for key in ("massKg", "gasDrive", "bufferMass", "capacity", "barrelLengthInches"):
            if key in part:
                out.append("    <%s>%g</%s>" % (key, part[key], key))
        if "burst" in part:
            out.append("    <burst>%d</burst>" % part["burst"])
        for key in ("required", "gasSystem", "adjustableGas"):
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
        for key in ("ejectionPort", "muzzle", "chamberRound", "magazineRound"):
            if key in part:
                out.append("    <%s>%s</%s>" % (key, point(part[key]), key))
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
            out.append("    <stock><retractedSupport>%g</retractedSupport><extendedSupport>%g</extendedSupport>"
                       "<retractedLengthMeters>%g</retractedLengthMeters><extendedLengthMeters>%g</extendedLengthMeters></stock>"
                       % (stock["support"], stock["support"], stock["lengthMeters"], stock["lengthMeters"]))
        if extra.get("sight"):
            out.append("    <sight><kind>%s</kind></sight>" % extra["sight"])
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
                out.append("      </li>")
            out.append("    </parents>")
        if part.get("sockets"):
            out.append("    <sockets>")
            for socket in part["sockets"]:
                capacity = "" if socket["capacity"] == 1 else "<capacity>%d</capacity>" % socket["capacity"]
                out.append("      <li><type>%s</type><point>%s</point>%s</li>" % (socket["type"], point(socket["point"]), capacity))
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
