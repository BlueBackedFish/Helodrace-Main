"""Write the MK22 MRAD's graph part Defs, its clips and its item icon from ArtSource/FullTextures/Weapons/ModularGraph/MK22/manifest.json.

Image offsets and sizes come from the traced drawing (mk22.svg, written by wog_auto.py build from wog_map.json).
Points were read off that drawing or measured on the model (make_map.py: X, Y turn gun centimetres into canvas pixels).

Usage:
    python -P ArtSource/MK22Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, ar15_grip, fold, write_parts_xml  # noqa: E402
from make_map import X, Y  # noqa: E402

DEFS = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")
TEX = "Weapons/ModularGraph/MK22/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "MK22")
FAMILY = "MK22"
G = "g_mk22_"

# Draw order, bottom first. The closed bolt, its handle and the turned half of the bolt guide give way to the lifted
# images; the guide does not slide, so its lifted image lies fixed under the closed one. The lifted knob stands
# nearer the viewer than the telescope's rings.
LAYER = {
    "upper_inner": 1, "guide": 2, "barrel": 3, "barrel_338": 3, "barrel_762": 3, "bolt": 4, "bolt_lifted": 4.2, "guide_near_lifted": 4.4, "guide_near": 4.6,
    "trigger": 7, "magazine_catch": 8, "magazine": 9, "magazine_a": 9, "magazine_c": 9, "upper": 10, "top_rail": 10.2, "rail_bottom": 11,
    "lower": 12, "lower_pin": 12.2, "stock": 14, "bolt_handle": 16, "scope": 17,
    "scope_mount": 18, "bolt_handle_lifted": 18.5, "muzzle_brake": 19,
}

BORE = 370
TRAVEL = 312.6                      # 13.0 cm: the shroud meets the receiver's rear tower, the bolt face behind the magazine
UPPER_SEAT = (1000, 425)
BARREL_SEAT = (1333, BORE)
BOLT_SEAT = (1200, BORE)
TRIGGER_SEAT = (960, 480)
MAGWELL = (1208, 430)
GRIP_SEAT = (768, 521)              # an AR-15 grip mounts at 700,330 on its own canvas: top edge y 513, front edge on the trigger guard
STOCK_SEAT = (619, 400)
BRAKE_SEAT = (2926, BORE)
MLOK_SEAT = (2040, 428)
MUZZLE_BARE, MUZZLE_BRAKE = (2957, BORE), (3074, BORE)
TRIGGER_PIVOT = (round(X(-4.62), 1), round(Y(11.14), 1))

# Top rail: 57 slots measured on the drawing, 24.32 px apart; it falls 20 minutes of angle toward the front.
PITCH, SLOTS = 24.32, 57
slot = lambda k: round(929 + PITCH * k, 1)
RAIL_REAR, RAIL_FRONT, RAIL_GUARD = (slot(7), 293), (slot(17), 294), (slot(35), 297)
rail = lambda name, point, k: S(name, point, stepPixels=PITCH, minStep=-k, maxStep=SLOTS - 1 - k,
                                railTrack="receiver_top", trackOriginStep=k)

# .300 Norma Magnum round art (make_ammo300nm.py): 2.0 px/mm, tip up, drawn at 2.4046 px/mm.
RECT = (113, 34, 30, 187)
ROUND = (36.1, 224.8)
corner = lambda x, y: (round(x - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1))     # top-left of the upright image
CHAMBERED = corner(X((12.83 + 22.31) / 2), BORE)
# the model's rounds in the magazine (forward, up, nose-up degrees); the tenth goes on at the same spacing
STACK = [(5.44, 14.29, .6), (5.45, 13.58, 1.2), (5.49, 12.87, 1.8), (5.52, 12.18, 2.14), (5.55, 11.48, 2.7), (5.58, 10.77, 3.27),
         (5.63, 10.06, 3.82), (5.66, 9.38, 4.13), (5.70, 8.68, 4.62), (5.74, 7.98, 5.1)]
# 7.62x51mm art has its base 32 px higher in the picture: a rectangle of the same size, moved up by that, keeps the case heads
# of all three cartridges at the same place. The narrower rounds (12.0 against 14.9 mm) lie closer together.
RECT_762 = (113, 2, 30, 187)
STACK_762 = [(f, 14.29 - (14.29 - u) * 12.0 / 14.9, a) for f, u, a in STACK]


def stack_xml(stack, rect):
    return ("<magazineStack><roundSize>%g,%g</roundSize><roundRotation>90</roundRotation><roundSourceRect>%d,%d,%d,%d</roundSourceRect><rounds>"
            % (ROUND + rect) + "".join("<li>%.1f,%.1f,%.2f</li>" % (X(f), Y(u), -a) for f, u, a in stack) + "</rounds></magazineStack>")


# Calibre keys. The game matches barrel, bolt, magazine and ammunition by <cartridge><boreMm>, equal within 0.5; a mismatch
# stops the rifle from firing. .300 Norma and 7.62x51 share a 7.82 mm bullet, so real diameters cannot tell them apart:
# 7.62x51 parts and rounds carry 7.2 instead. Sound and stats read the frame's cartridge and the bullet, never these keys.
# The Norma bolt fits both magnums (same 14.93 mm rim), so its key lies between 7.82 and 8.6.
KEY_762, KEY_300, KEY_338, KEY_NORMA_BOLT = 7.2, 7.82, 8.6, 8.2
key_xml = lambda key: "<cartridge><boreMm>%g</boreMm></cartridge>" % key
# A magazine also needs the bolt of its case-head size. Three types: D feeds both Norma cartridges and carries no key, so the
# barrel alone decides which rounds go in; A (made for the longer .338 Lapua case, also rated for .338 Norma) carries the .338
# key; C is for 7.62x51. The feed link keeps A and D out of a 7.62 rifle and C out of a Norma one.
FEED_NORMA, FEED_762 = "mk22_feed_norma", "mk22_feed_762"
FEED_POINT = (1300, BORE)

RIFLE = ["HelodSniperRifle", "HelodHighAutomaticRifle"]
CUT = 122                           # px: 2 inches off the barrel, taken where the handguard covers it


def layer(name, motion=None, pivot=None, **kw):
    return L(G + name, name, motion, pivot, **kw)


def barrel(name, inches, key, layers, shift, mass, label, description, **stats):
    return dict(
        defName="HDG_MK22_Barrel_" + name, slot="barrel", required=True, massKg=mass, barrelLengthInches=inches,
        requiredResearch=RIFLE, label=label, description=description, layers=layers,
        parents=[P("mk22_barrel", BARREL_SEAT, True)],
        sockets=[S("mk22_muzzle", (BRAKE_SEAT[0] - shift, BORE))],
        muzzle=(MUZZLE_BARE[0] - shift, BORE), internalStats=stats, extraXml=[key_xml(key)])


INCH = 2.54 * 24.04592


PARTS = [
    dict(
        defName="HDG_MK22_LowerReceiver", slot="lower_receiver", required=True, massKg=0.75, requiredResearch=RIFLE,
        label="MK22 lower receiver",
        description="Machined aluminum lower with the magazine well, trigger guard and a thumb safety that turns 45 degrees. Two pins join it to the upper, so the trigger lifts out for cleaning without tools.",
        layers=[layer("magazine_catch"), layer("lower"), layer("lower_pin")],
        sockets=[S("mk22_upper", UPPER_SEAT), S("mk22_trigger_group", TRIGGER_SEAT), S("mk22_magwell", MAGWELL),
                 S("ar15_grip_mount", GRIP_SEAT), S("mk22_stock", STOCK_SEAT)],
        extraXml=["<magwellGrip>1335,470</magwellGrip>"],
    ),
    dict(
        defName="HDG_MK22_UpperReceiver", slot="upper_receiver", actsAs=["handguard"], required=True, massKg=1.35, requiredResearch=RIFLE,
        label="MK22 upper receiver",
        description="One-piece aluminum upper and handguard. A single clamp screwed down from the side holds the barrel, so a soldier can change caliber in the field. The rail along its top slopes 20 minutes of angle to leave the telescope room for long-range adjustment.",
        layers=[layer("upper_inner"), layer("upper"), layer("top_rail")],
        parents=[P("mk22_upper", UPPER_SEAT, True)],
        sockets=[S("mk22_barrel", BARREL_SEAT), S("mk22_bolt", BOLT_SEAT), S("mlok_bottom", MLOK_SEAT),
                 rail("picatinny_receiver_front", RAIL_FRONT, 17), rail("picatinny_receiver_rear", RAIL_REAR, 7),
                 rail("picatinny_handguard_top", RAIL_GUARD, 35)],
        ejectionPort=(1200, 355), chamberRound=CHAMBERED,
        # The hand room stops short of a C-clamp's reach: a rifle this heavy is cradled from below.
        extraXml=["<supportHand>1590~1930</supportHand>", "<supportHandHeight>330~428</supportHandHeight>", "<handSurface>Smooth</handSurface>"],
    ),
    barrel("26", 26, KEY_300, [layer("barrel")], 0, 2.39, "MK22 26-inch barrel (.300 Norma Magnum)",
           "Fluted 26-inch barrel with one turn of rifling in eight inches, cut for heavy .300 Norma Magnum match bullets. It touches only the receiver clamp and hangs free inside the handguard.",
           mechanicalPrecision=2.0),
    barrel("24", 24, KEY_300, [layer("barrel", sourceRect=(0, 0, 897, 94)), layer("barrel", sourceRect=(897 + CUT, 0, 605, 94), offsetAdjust=(-CUT, 0))],
           CUT, 1.95, "MK22 24-inch barrel (.300 Norma Magnum)",
           "Lighter 24-inch barrel with one turn of rifling in ten inches. It is easier to carry and swings faster, but gives up some muzzle velocity.",
           mechanicalPrecision=1.0, aimSpeed=1.5, momentOfInertia=-0.006),
    barrel("338_27", 27, KEY_338, [layer("barrel_338")], round(-INCH, 1), 2.39, "MK22 27-inch barrel (.338 Norma Magnum)",
           "Fluted 27-inch barrel with one turn of rifling in 9.4 inches for 300-grain .338 Norma Magnum bullets. It takes the same bolt and magazine as .300 Norma Magnum and hits harder at long range, with more recoil.",
           mechanicalPrecision=2.0, recoilImpulse=1.7, muzzleRise=1.1, aimSpeed=-0.6, momentOfInertia=0.004),
    barrel("762_20", 20, KEY_762, [layer("barrel_762")], round(6 * INCH, 1), 1.80, "MK22 20-inch barrel (7.62x51mm)",
           "Short 20-inch barrel with one turn of rifling in eight inches. Snipers fit it to train with common 7.62x51mm ammunition or to work at closer range. It needs the 7.62mm bolt and magazine.",
           mechanicalPrecision=1.5, recoilImpulse=-3.2, muzzleRise=-2.4, aimSpeed=3.5, momentOfInertia=-0.02, rangeAdjustmentPercent=-14),
    dict(
        defName="HDG_MK22_MuzzleBrake", slot="muzzle", massKg=0.18, requiredResearch=RIFLE,
        label="MK22 muzzle brake",
        description="Two-port steel brake that turns propellant gas sideways to soften the recoil of magnum cartridges. The blast to either side is heavy. A locking collar behind the ports takes a quick-detach suppressor.",
        layers=[layer("muzzle_brake")],
        parents=[P("mk22_muzzle", BRAKE_SEAT, True)],
        muzzle=MUZZLE_BRAKE,
        muzzleDevice=dict(flashSuppression=0.2, coneSpread=7, blastGainDb=4, brake=True, jets=[(100, 0.9), (-100, 0.9)]),
        internalStats=dict(recoilImpulse=-1.8, muzzleRise=-1.6, aimSpeed=-0.4, lengthExtensionMeters=0.049),
    ),
    dict(
        defName="HDG_MK22_Bolt", slot="bolt", required=True, massKg=0.55, requiredResearch=RIFLE,
        label="MK22 bolt (Norma Magnum)",
        description="Turn bolt with nine locking lugs in three rows, opened by a 60-degree lift that also cocks the striker. It slides in a polymer guide that needs no oil and keeps sand out of the action. Its face fits the .300 and .338 Norma Magnum, which share a case head.",
        layers=[layer("guide"), layer("bolt", "BoltCarrier"), layer("guide_near_lifted"), layer("guide_near", "BoltCarrier"),
                layer("bolt_handle", "BoltCarrier")],
        liftedLayers=[layer("bolt_lifted", "BoltCarrier"), layer("bolt_handle_lifted", "BoltCarrier")],
        parents=[P("mk22_bolt", BOLT_SEAT, True)],
        sockets=[S(FEED_NORMA, FEED_POINT)],
        extraXml=[key_xml(KEY_NORMA_BOLT)],
    ),
    dict(
        defName="HDG_MK22_TriggerGroup", slot="trigger_group", required=True, massKg=0.12, burst=1, requiredResearch=RIFLE,
        label="MK22 trigger module",
        description="Self-contained trigger module, adjustable for weight and travel, that drops out of the lower receiver in one piece.",
        layers=[layer("trigger", "Trigger", TRIGGER_PIVOT)],
        parents=[P("mk22_trigger_group", TRIGGER_SEAT, True)],
    ),
    dict(
        defName="HDG_MK22_Magazine_10", slot="magazine", required=True, massKg=0.21, capacity=10, requiredResearch=RIFLE,
        label="10-round MK22 magazine, type D (Norma Magnum)",
        description="Polymer box magazine shaped for the short shoulder of the .300 and .338 Norma Magnum, holding ten rounds in two columns. The letter D is molded low on its side, and six ribs down the front give the hand a grip.",
        layers=[layer("magazine")],
        parents=[P("mk22_magwell", MAGWELL, True), P(FEED_NORMA)],
        magazineRound=corner(X(5.44), Y(14.29)),
        extraXml=["<magazineGrip>1215,560</magazineGrip>", stack_xml(STACK, RECT)],
    ),
    dict(
        defName="HDG_MK22_Stock_Folding", slot="stock", massKg=1.05, requiredResearch=RIFLE,
        label="MK22 folding stock",
        description="Aluminum stock that folds to the right and latches around the bolt handle. The butt pad and cheek rest set to the shooter without tools, and a short rail under the toe takes a rear monopod.",
        layers=[layer("stock")],
        parents=[P("mk22_stock", STOCK_SEAT, True)],
        stock=dict(adjustable=False, retractedSupport=0.95, extendedSupport=0.95, retractedLengthMeters=0.22, extendedLengthMeters=0.22),
        internalStats=dict(recoilImpulse=-0.8, muzzleRise=-0.6, aimStability=4.0),
        extraXml=["<stockSupport>300,575</stockSupport>"],
    ),
    dict(
        defName="HDG_MK22_Optic_5x25", slot="optic", massKg=1.1, requiredResearch=["HelodAdvancedWeaponOptics"],
        label="5-25x56 telescopic sight",
        description="Variable telescope of 5 to 25 power with a 56mm objective lens on a 35mm tube. Its reticle lies in the first focal plane, so the holdover marks stay true at any magnification. Two rings clamp it to the receiver rail.",
        layers=[layer("scope"), layer("scope_mount")],
        parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=[(slot(4), 293), (slot(14), 293)],
                   clamp=(slot(4) - 32.5, slot(14) + 32.5), body=(742, 1700))],
        sight="Scope", internalStats=dict(aimSpeed=-3.0),
    ),
    dict(
        defName="HDG_MK22_RailSection", slot="underbarrel", shared=True, massKg=0.06, requiredResearch=RIFLE,
        label="nine-slot rail section",
        description="Aluminum MIL-STD-1913 rail section screwed into the M-LOK slots under the handguard. It carries a foregrip or another rail-mounted accessory.",
        layers=[layer("rail_bottom")],
        parents=[P("mlok_bottom", MLOK_SEAT, True)],
        # nine slots at 24.05 px, the first one 17.8 px from the rear end (make_map.py hand_svg)
        sockets=[S("picatinny_handguard_bottom", (round(1925 + 17.8 + 24.05 * 4, 1), 446), stepPixels=24.05, minStep=-4, maxStep=4,
                   railTrack="hg_bottom", trackOriginStep=4)],
    ),
]


def variant(name, **changes):
    return dict(next(p for p in PARTS if p["defName"] == name), **changes)


# The 7.62x51mm bolt reuses the magnum bolt's images: the face that differs is hidden inside the receiver.
PARTS += [
    variant("HDG_MK22_Bolt", defName="HDG_MK22_Bolt_762", massKg=0.56, label="MK22 bolt (7.62x51mm)",
            description="Bolt with a smaller face and extractor cut for the 7.62x51mm case. Everything else matches the magnum bolt, so handling stays the same after a caliber change.",
            sockets=[S(FEED_762, FEED_POINT)], extraXml=[key_xml(KEY_762)]),
    variant("HDG_MK22_Magazine_10", defName="HDG_MK22_Magazine_762_10", massKg=0.19, label="10-round MK22 magazine, type C (7.62x51mm)",
            layers=[layer("magazine_c")],
            description="Polymer magazine for ten 7.62x51mm rounds. It fits the same well as the magnum types but is a little shorter, with only three ribs on the front, so a soldier can tell it apart by touch in the dark.",
            parents=[P("mk22_magwell", MAGWELL, True), P(FEED_762)],
            extraXml=[key_xml(KEY_762), "<magazineGrip>1215,560</magazineGrip>", stack_xml(STACK_762, RECT_762)]),
    variant("HDG_MK22_Magazine_10", defName="HDG_MK22_Magazine_A_10", label="10-round MK22 magazine, type A (.338)",
            layers=[layer("magazine_a")],
            description="Polymer magazine first made for the longer .338 Lapua Magnum case. It also feeds ten .338 Norma Magnum rounds, but not the .300. Only the molded letter A sets it apart from the type D outside.",
            extraXml=[key_xml(KEY_338), "<magazineGrip>1215,560</magazineGrip>", stack_xml(STACK, RECT)]),
]
PARTS = fold(PARTS, "HDG_MK22_", {
    "LowerReceiver": (["UpperReceiver", "TriggerGroup", "Stock_Folding"], dict(
        label="MK22 chassis",
        description="Upper and lower receivers milled from aluminum, with the handguard, trigger group and right-folding stock already fitted. One clamp screw at the side holds the barrel, so barrel and caliber can be changed in the field. The top rail slopes 20 minutes of angle forward, which leaves the scope room to adjust at long range.")),
})
OPTIONAL = {"HDG_MK22_Barrel_24", "HDG_MK22_Barrel_338_27", "HDG_MK22_Barrel_762_20", "HDG_MK22_Bolt_762", "HDG_MK22_Magazine_762_10", "HDG_MK22_Magazine_A_10"}
DEFAULT = [p["defName"] for p in PARTS if p["defName"] not in OPTIONAL]


# ---------------------------------------------------------------- clips
REST_R = (785.5, 566.3)             # where the game puts the firing hand on the pistol grip
REST_L = (1650, 428)                # and the support hand under the handguard
KNOB, KNOB_UP = (973, 453), (973, 311)
KNOB_BACK = (round(KNOB_UP[0] - TRAVEL, 1), KNOB_UP[1])
E, O, I = " EaseInOut", " EaseOut", " EaseIn"


def track(target, channel, *keys):
    items = "".join("<li>%g %g%s</li>" % (k[0], k[1], k[2] if len(k) > 2 else "") for k in keys)
    return "      <li><target>%s</target><channel>%s</channel><keys>%s</keys></li>" % (target, channel, items)


def hand(side, *keys):
    """keys: time, point, easing."""
    return [track("hand:" + side, c, *[(k[0], k[1][i]) + tuple(k[2:]) for k in keys]) for i, c in enumerate("xy")]


def work_bolt(t0, up, back, hold, home, down):
    """Handle up at ``up`` (from t0), bolt back at ``back``, forward from ``hold`` to ``home``, handle down at ``down``."""
    lift = [(0, 0), (t0, 0, O), (up, 1), (home, 1, I), (down, 0)]
    carrier = [(0, 0), (up, 0, O), (back, 1), (hold, 1, E), (home, 0)]
    return [track("pose", "lift", *lift), track("pose", "carrier", *carrier)]


def clip(name, label, kind, length, tracks, events=(), variant=None, comment=None):
    out = ["  <!-- %s -->" % comment] if comment else []
    out += ["  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", "    <defName>HDGA_MK22_%s</defName>" % name,
            "    <label>%s</label>" % label, "    <family>MK22</family>", "    <kind>%s</kind>" % kind]
    if variant:
        out.append("    <variant>%s</variant>" % variant)
    out += ["    <length>%g</length>" % length, "    <tracks>"] + tracks + ["    </tracks>"]
    if events:
        out += ["    <events>"] + ["      <li><t>%g</t><name>%s</name></li>" % e for e in events] + ["    </events>"]
    return out + ["  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", ""]


STOW = (560, 960)                   # off the rifle, at the shooter's belt
MAG_HAND = (1215, 610)              # palm on the magazine
at = lambda dx, dy: (MAG_HAND[0] + dx, MAG_HAND[1] + dy)
OUT = STOW[0] - MAG_HAND[0], STOW[1] - MAG_HAND[1]


def write_clips(path):
    lines = ['<?xml version="1.0" encoding="utf-8"?>',
             "<!-- Generated by ArtSource/MK22Vector/build_defs.py. Edit the script, not this file.",
             "     MK22 bolt cycle and magazine changes (3173x860 canvas, bore y 370, carrierTravel 312.6). The bolt turns 60 degrees;",
             "     its lifted state is a traced image of its own, shown while lift is at least 0.5. -->", "<Defs>"]
    lines += clip("Cycle", "MK22 bolt", "Cycle", 1, [
        track("weapon", "rot", (0, 0, O), (.14, -1.5, E), (.26, -3.5, O), (.44, -5, E), (.52, -4.5, E), (.7, -1.5, I), (.82, .8, O), (1, 0)),
        track("weapon", "x", (0, 0), (.26, 0, O), (.44, -14, E), (.52, -14, E), (.7, 9, O), (.84, 0)),
        track("weapon", "y", (0, 0, O), (.14, -3, E), (.26, -7, O), (.44, -9, E), (.7, -3, I), (.82, 2, O), (1, 0)),
        *hand("right", (0, REST_R, E), (.14, KNOB, O), (.26, KNOB_UP, O), (.44, KNOB_BACK, E), (.52, KNOB_BACK, E), (.7, KNOB_UP, I),
              (.82, KNOB, E), (1, REST_R)),
        *work_bolt(.14, .26, .44, .52, .7, .82)], [(.42, "Eject")])

    lines += clip("ReloadTactical", "MK22 magazine change", "Reload", 3.2, [
        track("weapon", "rot", (0, 0, O), (.35, -7, E), (1.9, -7, O), (2.02, -9.5, E), (2.18, -6.5, E), (2.7, -6, E), (3.15, 0)),
        track("weapon", "y", (0, 0, O), (.35, -10, E), (1.9, -10, O), (2.02, -20, E), (2.18, -10, E), (2.7, -9, E), (3.15, 0)),
        *hand("left", (0, REST_L, E), (.4, MAG_HAND, E), (.55, MAG_HAND), (.8, at(-6, 190), E), (1.1, STOW, " Step"), (1.3, STOW, O),
              (1.7, at(-6, 190)), (1.98, MAG_HAND, E), (2.25, MAG_HAND, E), (2.8, REST_L)),
        track("hand:left", "visible", (0, 1, " Step"), (1.1, 0, " Step"), (1.3, 1, " Step")),
        *hand("right", (0, REST_R)),
        track("slot:magazine", "x", (0, 0), (.55, 0), (.8, -6, E), (1.1, OUT[0], " Step"), (1.98, 0)),
        track("slot:magazine", "y", (0, 0), (.55, 0), (.8, 190, E), (1.1, OUT[1], " Step"), (1.98, 0)),
        track("slot:magazine", "rot", (0, 0), (.8, 0, E), (1.1, -25, " Step"), (1.98, 0)),
        track("slot:magazine", "visible", (0, 1, " Step"), (1.1, 0, " Step"), (1.98, 1, " Step")),
        track("spare:magazine", "visible", (0, 0, " Step"), (1.3, 1, " Step"), (1.98, 0, " Step")),
        track("spare:magazine", "x", (0, OUT[0], " Step"), (1.3, OUT[0], O), (1.7, -6), (1.98, 0)),
        track("spare:magazine", "y", (0, OUT[1], " Step"), (1.3, OUT[1], O), (1.7, 190), (1.98, 0)),
        track("spare:magazine", "rot", (0, -25, " Step"), (1.3, -25, O), (1.7, 0), (1.98, 0))],
        [(.55, "MagOut"), (1.98, "MagIn"), (1.98, "Refill")], "Tactical",
        "A round is still chambered: the old magazine slides straight down to the belt, and a fresh spare:magazine goes straight up.")

    lines += clip("ReloadEmpty", "MK22 empty reload", "Reload", 3.6, [
        track("weapon", "rot", (0, 0, O), (.3, -7, E), (1.5, -7, O), (1.62, -9.5, E), (1.78, -6.5, E), (2.2, -5, E), (2.55, -7, E), (2.7, -6.5, E),
              (2.95, -3, I), (3.12, .8, O), (3.5, 0)),
        track("weapon", "x", (0, 0), (2.28, 0, O), (2.55, -14, E), (2.68, -14, E), (2.95, 9, O), (3.15, 0)),
        track("weapon", "y", (0, 0, O), (.3, -10, E), (1.5, -10, O), (1.62, -20, E), (1.78, -10, E), (2.68, -10, E), (3.12, 2, O), (3.5, 0)),
        *hand("left", (0, REST_L, E), (.34, MAG_HAND, I), (.62, STOW, " Step"), (.95, STOW, O), (1.3, at(-6, 190)), (1.58, MAG_HAND, E),
              (1.8, MAG_HAND, E), (2.25, REST_L)),
        track("hand:left", "visible", (0, 1, " Step"), (.62, 0, " Step"), (.95, 1, " Step")),
        *hand("right", (0, REST_R), (1.8, REST_R, E), (2.08, KNOB, O), (2.28, KNOB_UP, O), (2.55, KNOB_BACK, E), (2.68, KNOB_BACK, E),
              (2.95, KNOB_UP, I), (3.12, KNOB, E), (3.5, REST_R)),
        track("slot:magazine", "x", (0, 0), (.34, 0), (.62, -10, " Step"), (1.58, 0)),
        track("slot:magazine", "y", (0, 0), (.34, 0), (.62, 430, " Step"), (1.58, 0)),
        track("slot:magazine", "visible", (0, 1, " Step"), (.62, 0, " Step"), (1.58, 1, " Step")),
        track("spare:magazine", "visible", (0, 0, " Step"), (.95, 1, " Step"), (1.58, 0, " Step")),
        track("spare:magazine", "x", (0, OUT[0], " Step"), (.95, OUT[0], O), (1.3, -6), (1.58, 0)),
        track("spare:magazine", "y", (0, OUT[1], " Step"), (.95, OUT[1], O), (1.3, 190), (1.58, 0)),
        track("spare:magazine", "rot", (0, -25, " Step"), (.95, -25, O), (1.3, 0), (1.58, 0)),
        *work_bolt(2.08, 2.28, 2.55, 2.68, 2.95, 3.12)],
        [(.34, "MagOut"), (.34, "MagDrop"), (1.58, "MagIn"), (1.58, "Refill"), (3.12, "RoundChambered")], "Empty",
        "The empty magazine drops free; a fresh spare:magazine is drawn from the belt, then the bolt is worked once to chamber a round.")

    lines += clip("ReadyShift", "MK22 low-ready shift", "Idle", 3.2, [
        track("weapon", "rot", (0, 0, E), (.7, 10, E), (1.7, 11.5, E), (2.4, 9.5, E), (2.9, -2, E), (3.15, 0)),
        track("weapon", "x", (0, 0, E), (.7, -8, E), (2.4, -8, E), (2.85, -16, O), (3.15, 0)),
        track("weapon", "y", (0, 0, E), (.7, 18, E), (1.7, 22, E), (2.4, 16, E), (2.9, -4, E), (3.15, 0))])
    lines.append("</Defs>")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def compose(manifest_parts, canvas_px):
    """The factory rifle on the whole canvas."""
    img = Image.new("RGBA", tuple(canvas_px), (0, 0, 0, 0))
    layers = [lay for part in PARTS if part["defName"] in DEFAULT for lay in part["layers"]]
    for lay in sorted(layers, key=lambda lay: LAYER[lay["role"]]):
        mp = manifest_parts[lay["key"]]
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (int(round(mp["x"])), int(round(mp["y"]))))
    path, at = ar15_grip("HDG_AR15_Grip_MOE", GRIP_SEAT)
    img.alpha_composite(Image.open(path).convert("RGBA"), at)
    return img


def write_icon(img):
    """The 1024 px item icon at GraphWeaponImage's scale (0.4 px per canvas px)."""
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    scale = 0.4 / cells
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_MK22_Assembled.png"), optimize=True)


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=os.path.join(DEFS, "GraphParts_MK22.xml"), tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/MK22Vector/build_defs.py")
    write_clips(os.path.join(DEFS, "Animations", "GraphAnims_MK22.xml"))
    write_icon(compose(man["parts"], man["canvas_px"]))
    print("mass %.2f kg" % sum(p["massKg"] for p in PARTS if p["defName"] in DEFAULT))
    drawn = {lay["key"] for p in PARTS for f in ("layers", "liftedLayers") for lay in p.get(f, ())}
    assert drawn == set(man["parts"]), drawn ^ set(man["parts"])


if __name__ == "__main__":
    main()
