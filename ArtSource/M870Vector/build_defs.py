"""Write the M870's graph part Defs, its clips and its item icon from ArtSource/FullTextures/Weapons/ModularGraph/M870/manifest.json.

Image offsets and sizes come from the drawing (m870.svg, written by wog_auto.py build from wog_map.json).
Points were measured on the model (make_map.py: X, Y turn gun centimetres into canvas pixels).

Usage:
    python -P ArtSource/M870Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from make_map import HAMMER_PIN, LIFTER_PIN, RAIL_DOWN, RAIL_SLOTS, RAIL_TOP, STEP, PX, X, Y, slot_f  # noqa: E402

DEFS = os.path.join(REPO, "Defs", "ColdWar", "ModularGraph")
TEX = "Weapons/ModularGraph/M870/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M870")
FAMILY = "M870"
G = "g_m870_"
with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as _f:
    MAN = json.load(_f)

# Draw order, bottom first. The far wall lies at the bottom and the near wall, with the ejection port cut through it,
# over the bolt; the slide handle is wider than the receiver and runs back over its front. A fired case is drawn
# at 2.5 and a shell pushed into the loading port at 9.5 (GraphWeapons_M870.xml). The shells in the tube are drawn 0.15 under
# the magazine's topmost layer (GraphMagazineStackUtility), so its layers lie close together: the shells stay behind the tube.
LAYER = {
    "receiver_inner": 1, "breacher": 1.5, "mag_tube": 2.95, "barrel": 3, "bead": 3.2, "sight_rear": 3.3, "sight_front": 3.4,
    "action_bars": 4, "bolt": 5, "mag_extension": 3.04, "mag_nut": 3.06, "mag_cap_plug": 3.08, "hammer": 7, "trigger": 8,
    "trigger_group": 9, "lifter": 9.2, "stock_wood": 10, "stock_synthetic": 10, "stock_pistol_grip": 10, "shell_cuff": 10.5,
    "receiver": 12, "barrel_rib": 3.05, "barrel_field_tip": 3.04, "heat_shield": 3.2, "rail_clamp": 3.3, "forend_wood": 13, "forend_polymer": 13, "rail": 14,
}

BORE = 151
TRAVEL = 204.4                      # 8.5 cm: the bolt face clears the rear edge of the ejection port, as measured on the model
p2 = lambda f, u: (round(X(f), 1), round(Y(u), 1))
BARREL_SEAT, BOLT_SEAT = p2(4.3, 18.845), p2(-1.5, 18.6)
TRIGGER_SEAT, TRIGGER_PIVOT = p2(-11.0, 14.2), p2(-14.34, 14.57)
FOREND_SEAT, TUBE_SEAT, STOCK_SEAT, RAIL_SEAT = p2(4.3, 16.6), p2(4.3, 15.3), p2(-16.9, 16.3), p2(-12.7, 15.55)
MUZZLE = p2(52.99, 18.845)
CLAMP_SEAT, SHIELD_SEAT, BUTT_SEAT = (2406, 151), (1840, 132), (445, 380)
CLAMP_SLOT = (round(2330 + 11.5 + 6.3 + 24.05 * 3, 1), 151)     # fourth of six slots (extra_art.py)
LONGER = 61                         # px: one inch more barrel

# 12 gauge shell art, tip up, drawn 54 x 168 px and laid tip forward: the anchor is the upright image's corner
SHELL = (54, 168)
corner = lambda f, u: (round(X(f) - SHELL[0] / 2, 1), round(Y(u) - SHELL[1] / 2, 1))
TUBE_U = 15.3                       # magazine tube's axis
LIFT = -13                          # degrees: the lifter's front clears a shell on its way into the tube (pose "lever", 0..1)
FIRST, PITCH = 6.2, 7.0             # cm: centre of the shell at the shell latch, and shell to shell


def stack(count):
    rounds = "".join("<li>%.1f,%.1f,0</li>" % p2(FIRST + PITCH * k, TUBE_U) for k in range(count))
    return ("<magazineStack><singleStack>true</singleStack><roundSize>54,168</roundSize><roundRotation>90</roundRotation>"
            "<roundSourceRect>104,53,48,150</roundSourceRect><rounds>%s</rounds></magazineStack>" % rounds)


RESEARCH = ["HelodLowAutomaticRifle"]
RAIL_STEP = round(STEP * PX, 2)
RAIL_Y = round(Y(RAIL_TOP + RAIL_DOWN) + 5, 1)
rail = lambda name, k: S(name, (round(X(slot_f(k)), 1), RAIL_Y), stepPixels=RAIL_STEP, minStep=-k, maxStep=RAIL_SLOTS - 1 - k,
                         railTrack="receiver_top", trackOriginStep=k)
layer = lambda name, motion=None, pivot=None, **kw: L(G + name, name, motion, pivot, **kw)


def barrel(inches, layers, longer, mass, label, description, **stats):
    muzzle = (round(MUZZLE[0] + longer, 1), BORE)
    return dict(
        defName="HDG_M870_Barrel_%d" % inches, slot="barrel", required=True, massKg=mass, barrelLengthInches=inches,
        requiredResearch=RESEARCH, label=label, description=description, layers=layers,
        parents=[P("m870_barrel", BARREL_SEAT, True)], sockets=[S("m870_muzzle", muzzle), S("m870_barrel_clamp", CLAMP_SEAT)]
                + ([S("m870_heat_shield", SHIELD_SEAT)] if inches == 20 else []),
        muzzle=muzzle, sight="IronFront", ironPair=True, internalStats=stats)


def forend(name, art, mass, label, description, research, **stats):
    return dict(
        defName="HDG_M870_Forend_" + name, slot="handguard", required=True, massKg=mass, requiredResearch=research,
        label=label, description=description,
        layers=[layer("action_bars", "BoltCarrier"), layer(art, "BoltCarrier")],
        parents=[P("m870_forend", FOREND_SEAT, True)], internalStats=stats,
        extraXml=["<supportHand>1860~2200</supportHand>", "<supportHandHeight>161~293</supportHandHeight>", "<handSurface>Smooth</handSurface>"])


def magazine(count, layers, mass, label, description, **stats):
    return dict(
        defName="HDG_M870_Magazine_%d" % count, slot="magazine", required=True, massKg=mass, capacity=count, requiredResearch=RESEARCH,
        label=label, description=description, layers=layers, parents=[P("m870_magazine", TUBE_SEAT, True)],
        magazineRound=corner(FIRST, TUBE_U), internalStats=stats, extraXml=[stack(count)])


def stock(name, art, mass, hand, label, description, research, **stats):
    return dict(
        defName="HDG_M870_Stock_" + name, slot="stock", actsAs=["pistol_grip"], massKg=mass, requiredResearch=research,
        label=label, description=description, layers=[layer(art)], parents=[P("m870_stock", STOCK_SEAT, True)], firingHand=hand,
        sockets=[S("m870_butt", BUTT_SEAT)],
        stock=dict(adjustable=False, retractedSupport=0.92, extendedSupport=0.92, retractedLengthMeters=0.35, extendedLengthMeters=0.35),
        internalStats=stats)


_b = MAN["parts"][G + "barrel"]
FRONT = 240                         # px of the barrel's front drawn a second time, one inch on
PARTS = [
    dict(
        defName="HDG_M870_Receiver", slot="receiver", required=True, massKg=0.95, requiredResearch=RESEARCH,
        label="M870 receiver",
        description="Smooth steel receiver, closed on top and on the left. Fired shells leave through a port on the right, and fresh ones go in through an opening underneath. Two pins hold the trigger group.",
        layers=[layer("receiver_inner"), layer("receiver")],
        sockets=[S("m870_barrel", BARREL_SEAT), S("m870_bolt", BOLT_SEAT), S("m870_trigger_group", TRIGGER_SEAT), S("m870_forend", FOREND_SEAT),
                 S("m870_magazine", TUBE_SEAT), S("m870_stock", STOCK_SEAT), S("m870_rail", RAIL_SEAT)],
        ejectionPort=p2(-1.4, 18.85), chamberRound=corner(6.1, 18.845),
    ),
    barrel(20, [layer("barrel"), layer("bead")], 0, 0.95, "M870 20-inch barrel",
           "Cylinder-bore 20-inch riot barrel with a plain bead for a sight. The bolt locks into a steel extension at its rear, and a ring underneath slips over the magazine tube, so it comes off after one cap is unscrewed."),
    barrel(21, [layer("barrel"), layer("barrel", sourceRect=(_b["w"] - FRONT, 0, FRONT, _b["h"]), offsetAdjust=(LONGER, 0)),
                layer("sight_rear"), layer("sight_front")], LONGER, 1.0, "M870 21-inch barrel with rifle sights",
           "The 21-inch barrel of the marines' Mark 1, with a ramped front post and an adjustable notch at the rear. Slugs can be aimed with it instead of pointed.",
           mechanicalPrecision=3.0, aimSpeed=-1.0, momentOfInertia=0.002, lengthExtensionMeters=0.025),
    dict(
        defName="HDG_M870_Bolt", slot="bolt", required=True, massKg=0.35, requiredResearch=RESEARCH,
        label="M870 bolt",
        description="Bolt with a tilting locking block. As the slide handle reaches its forward stop, the block rises into a notch in the barrel extension; pulling the handle back drops it again.",
        layers=[layer("bolt", "BoltCarrier")], parents=[P("m870_bolt", BOLT_SEAT, True)],
    ),
    dict(
        defName="HDG_M870_TriggerGroup", slot="trigger_group", required=True, massKg=0.2, burst=1, requiredResearch=RESEARCH,
        label="M870 trigger group",
        description="Trigger plate carrying the hidden hammer, the cross-bolt safety and the shell carrier. A lock on its left side holds the action shut until the gun is fired; the serrated tab ahead of the trigger guard releases it by hand.",
        layers=[layer("hammer", "Hammer", p2(*HAMMER_PIN), swing=38), layer("trigger", "Trigger", TRIGGER_PIVOT), layer("trigger_group"),
                layer("lifter", "Lever", p2(*LIFTER_PIN), swing=LIFT)],
        parents=[P("m870_trigger_group", TRIGGER_SEAT, True)],
    ),
    forend("Walnut", "forend_wood", 0.3, "M870 walnut slide handle",
           "Walnut slide handle on a steel tube with two action bars. Pushing on both sides of the bolt, the bars keep it from binding when the gun is pumped hard.", RESEARCH),
    forend("Synthetic", "forend_polymer", 0.27, "M870 synthetic slide handle",
           "Black glass-filled nylon slide handle. It shrugs off rain and solvent and keeps its grip in a wet glove.", ["HelodMidAutomaticRifle"], aimSpeed=0.5),
    magazine(4, [layer("mag_tube"), layer("mag_nut"), layer("mag_cap_plug")], 0.2, "4-round M870 magazine tube",
             "Plain magazine tube holding four 12-gauge shells. The knurled cap at its end also holds the barrel in place."),
    magazine(7, [layer("mag_tube"), layer("mag_extension"), layer("mag_nut")], 0.4, "7-round M870 extended magazine tube",
             "Magazine tube with a screwed-on extension reaching almost to the muzzle, for seven 12-gauge shells. A clamp ties it to the barrel and carries the front sling stud.",
             aimSpeed=-1.5, aimStability=1.0, momentOfInertia=0.004),
    stock("Walnut", "stock_wood", 0.65, p2(-21.4, 14.0), "M870 walnut stock",
          "Oil-finished walnut stock with a half pistol grip and a black rubber butt pad. One long bolt through the wood holds it to the receiver.", RESEARCH),
    stock("Synthetic", "stock_synthetic", 0.6, p2(-22.3, 13.6), "M870 synthetic stock",
          "Black synthetic stock with a full pistol grip and a thick recoil pad. It neither swells nor cracks in the wet.", ["HelodMidAutomaticRifle"],
          recoilImpulse=-0.4, muzzleRise=-0.3, aimSpeed=0.5),
    dict(
        defName="HDG_M870_TopRail", slot="top_rail", massKg=0.18, requiredResearch=["HelodHighAutomaticRifle"],
        label="M870 saddle rail",
        description="Steel saddle that straddles the receiver and shares its two trigger-plate pins, with a fifteen-slot MIL-STD-1913 rail on top for reflex sights and other optics.",
        layers=[layer("rail")], parents=[P("m870_rail", RAIL_SEAT, True)],
        sockets=[rail("picatinny_receiver_front", 10), rail("picatinny_receiver_rear", 3)],
    ),
    dict(
        defName="HDG_M870_BreachingStandoff", slot="muzzle", massKg=0.12, requiredResearch=["HelodSpecialOperationsWeapons"],
        label="M870 breaching standoff",
        description="Vented steel muzzle piece with a toothed edge that bites into a door. It keeps the bore a set distance from the lock and lets the gas out sideways when a breaching slug is fired.",
        layers=[layer("breacher")], parents=[P("m870_muzzle", MUZZLE, True)], muzzle=p2(58.3, 18.845),
        muzzleDevice=dict(flashSuppression=0.1, coneSpread=14, blastGainDb=1, jets=[(90, 0.35), (-90, 0.35)]),
        internalStats=dict(aimSpeed=-0.5, momentOfInertia=0.002, lengthExtensionMeters=0.053),
    ),
]
MID, HIGH = ["HelodMidAutomaticRifle"], ["HelodHighAutomaticRifle"]
PARTS += [
    barrel(26, [layer("barrel"), layer("barrel_rib"), layer("barrel_field_tip", offsetAdjust=(400, 0))], 366, 1.12, "M870 26-inch field barrel",
           "Hunting barrel with a raised rib for the eye to follow and a bead at the end. The long sweep of it swings smoothly after a bird, and it catches on everything indoors.",
           mechanicalPrecision=3.0, aimSpeed=-2.5, aimStability=1.5, momentOfInertia=0.006, lengthExtensionMeters=0.15),
    dict(
        defName="HDG_M870_Stock_PistolGrip", slot="stock", actsAs=["pistol_grip"], massKg=0.85, requiredResearch=MID, firingHand=(880, 410),
        label="M870 pistol-grip stock",
        description="Synthetic shoulder stock with a separate pistol grip. The wrist stays straight behind the trigger, and the hand can hold the gun up while the other loads it.",
        layers=[layer("stock_pistol_grip")], parents=[P("m870_stock", STOCK_SEAT, True)],
        stock=dict(adjustable=False, retractedSupport=0.95, extendedSupport=0.95, retractedLengthMeters=0.35, extendedLengthMeters=0.35),
        internalStats=dict(aimSpeed=1.2, aimStability=1.5)),
    dict(
        defName="HDG_M870_HeatShield", slot="heat_shield", massKg=0.14, requiredResearch=MID, label="M870 heat shield",
        description="Slotted sheet steel clipped over the barrel. After a dozen fast shots the barrel burns whatever touches it, and the shield keeps a hand or a sleeve off the steel.",
        layers=[layer("heat_shield")], parents=[P("m870_heat_shield", SHIELD_SEAT, True)], internalStats=dict(aimStability=0.8, aimSpeed=-0.3)),
    dict(
        defName="HDG_M870_RailClamp", slot="side_rail", massKg=0.09, requiredResearch=HIGH, label="M870 barrel clamp rail",
        description="Pair of clamps around the barrel with a short MIL-STD-1913 rail on the side for a light. It stays put while the slide handle runs back and forth behind it.",
        layers=[layer("rail_clamp")], parents=[P("m870_barrel_clamp", CLAMP_SEAT, True)],
        sockets=[S("picatinny_handguard_side", CLAMP_SLOT, stepPixels=24.05, minStep=-3, maxStep=2, railTrack="hg_side", trackOriginStep=3)],
        internalStats=dict(aimSpeed=-0.2, momentOfInertia=0.001)),
    dict(
        defName="HDG_M870_ShellSleeve", slot="shell_carrier", massKg=0.28, requiredResearch=RESEARCH, reloadTimeFactor=0.9, label="M870 butt shell sleeve",
        description="Elastic sleeve pulled over the butt, with loops for five shells. The hand finds the next one without digging in a pocket. The rubber stretches out after a year or two and starts to drop them.",
        layers=[layer("shell_cuff")], parents=[P("m870_butt", BUTT_SEAT, True)], internalStats=dict(aimSpeed=-0.4)),
]
SWAPS = {"HDG_M870_Barrel_26", "HDG_M870_Stock_PistolGrip", "HDG_M870_HeatShield", "HDG_M870_RailClamp", "HDG_M870_ShellSleeve",
         "HDG_M870_Barrel_21", "HDG_M870_Forend_Synthetic", "HDG_M870_Magazine_7", "HDG_M870_Stock_Synthetic", "HDG_M870_TopRail",
         "HDG_M870_BreachingStandoff"}
DEFAULT = [p["defName"] for p in PARTS if p["defName"] not in SWAPS]


# ---------------------------------------------------------------- clips
REST_R, REST_L = p2(-21.4, 14.0), (1920, 293)
BACK_L = (round(REST_L[0] - TRAVEL, 1), REST_L[1])
E, O, I, HOLD = " EaseInOut", " EaseOut", " EaseIn", " Step"


def track(target, channel, *keys):
    items = "".join("<li>%g %g%s</li>" % (round(k[0], 3), round(k[1], 1), k[2] if len(k) > 2 else "") for k in keys)
    return "      <li><target>%s</target><channel>%s</channel><keys>%s</keys></li>" % (target, channel, items)


def hand(side, *keys):
    """keys: time, point, easing."""
    return [track("hand:" + side, c, *[(k[0], k[1][i]) + tuple(k[2:]) for k in keys]) for i, c in enumerate("xy")]


def clip(name, label, kind, length, tracks, events=(), variant=None, parts=(), comment=None):
    out = ["  <!-- %s -->" % comment] if comment else []
    out += ["  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", "    <defName>HDGA_M870_%s</defName>" % name,
            "    <label>%s</label>" % label, "    <family>M870</family>"]
    if parts:
        out.append("    <requiredParts>%s</requiredParts>" % "".join("<li>%s</li>" % p for p in parts))
    out.append("    <kind>%s</kind>" % kind)
    if variant:
        out.append("    <variant>%s</variant>" % variant)
    out += ["    <length>%g</length>" % round(length, 3), "    <tracks>"] + tracks + ["    </tracks>"]
    if events:
        out += ["    <events>"] + ["      <li><t>%g</t><name>%s</name></li>" % (round(t, 3), n) for t, n in events] + ["    </events>"]
    return out + ["  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", ""]


# a shell's way in: up from the belt, nose into the loading port, then forward until its whole length is inside the receiver
BELT, UNDER, NOSE_IN, HOME = p2(-13.0, 0.5), p2(-4.6, 10.2), p2(-2.6, 13.4), p2(0.7, 15.2)
FINGERS = (-34, 26)                 # the hand behind and under the shell
hold = lambda p: (round(p[0] + FINGERS[0], 1), round(p[1] + FINGERS[1], 1))
# seconds: the game plays an even share of the clip per shell and starts part-way when some are still in the tube, so every
# shell gets the same slot; its hand reaches the belt LEAD into it
LEAD, EACH = 0.2, 0.9


def loading(count, pump):
    """The whole load in one clip: ``count`` shells through the port, then (``pump``) the slide worked once to chamber one."""
    right, sx, sy, srot, shown, lifter, events = [(0, REST_R, E)], [], [], [], [(0, 0, HOLD)], [(0, 0)], []
    for k in range(count):
        t = LEAD + EACH * k
        right += [(t, hold(BELT), O), (t + .26, hold(UNDER), E), (t + .38, hold(NOSE_IN), I), (t + .54, hold(HOME), O)]
        for keys, i in ((sx, 0), (sy, 1)):
            keys += [(t, BELT[i], O), (t + .26, UNDER[i], E), (t + .38, NOSE_IN[i], I), (t + .54, HOME[i], HOLD)]
        srot += [(t, -30, O), (t + .26, -24, E), (t + .38, -16, I), (t + .54, 0, HOLD)]
        shown += [(t, 1, HOLD), (t + .54, 0, HOLD)]
        # the shell's nose pushes the lifter up into the receiver; it drops shut behind the finger
        lifter += [(t + .24, 0, E), (t + .4, 1), (t + .58, 1, I), (t + .7, 0)]
    end = LEAD + EACH * (count - 1) + .54
    right.append((end + (.4 if pump else .16), REST_R))
    tilt = [(0, 0, O), (LEAD, -9), (end, -9, E)]
    lift = [(0, 0, O), (LEAD, -12), (end, -12, E)]
    left, carrier, hammer, shift = [(0, REST_L)], [], [], []
    if pump:
        a = end + .42
        left += [(a, REST_L, O), (a + .2, BACK_L, E), (a + .27, BACK_L, E), (a + .48, REST_L)]
        carrier = [(0, 0), (a, 0, O), (a + .2, 1), (a + .27, 1, E), (a + .48, 0)]
        # the bolt running forward throws the lifter up to bring the shell to the chamber, then lets it fall
        lifter += [(a + .27, 0, O), (a + .34, 1), (a + .42, 1, E), (a + .52, 0)]
        hammer = [(0, 38), (a + .05, 38, I), (a + .18, 0)]
        shift = [(0, 0), (a, 0, O), (a + .2, -10, E), (a + .27, -10, E), (a + .48, 8, O), (a + .62, 0)]
        tilt += [(a, -4, O), (a + .2, -5.5, E), (a + .48, 1, O), (a + .7, 0)]
        lift += [(a, -4, E), (a + .48, 2, O), (a + .7, 0)]
        length = a + .72
        events.append((a + .48, "RoundChambered"))
    else:
        length = EACH * count
        tilt.append((length, 0))
        lift.append((length, 0))
    tracks = [track("weapon", "rot", *tilt), track("weapon", "y", *lift)]
    if shift:
        tracks.append(track("weapon", "x", *shift))
    tracks += hand("left", *left) + hand("right", *right)
    tracks += [track("hand:round", "x", *sx), track("hand:round", "y", *sy), track("hand:round", "rot", *srot), track("hand:round", "visible", *shown),
               track("pose", "lever", *lifter)]
    if pump:
        tracks += [track("pose", "carrier", *carrier), track("pose", "hammer", *hammer)]
    return length, tracks, events


def write_clips(path):
    lines = ['<?xml version="1.0" encoding="utf-8"?>',
             "<!-- Generated by ArtSource/M870Vector/build_defs.py. Edit the script, not this file.",
             "     M870 slide worked after each shot, and the tube loaded shell by shell through the port underneath (2876x708 canvas,",
             "     bore y 151, carrierTravel 204.4). Handle, action bars and bolt move together; the bolt going back cocks the hammer.",
             "     The pose channel \"lever\" swings the shell lifter. -->", "<Defs>"]
    lines += clip("Cycle", "M870 slide worked", "Cycle", 1, [
        track("weapon", "rot", (0, 0, O), (.12, -2, E), (.38, -4, E), (.46, -4, E), (.7, 1.2, O), (.95, 0)),
        track("weapon", "x", (0, 0), (.12, 0, O), (.38, -12, E), (.46, -12, E), (.7, 9, O), (.9, 0)),
        track("weapon", "y", (0, 0, O), (.38, -6, E), (.7, 2, O), (.95, 0)),
        *hand("left", (0, REST_L), (.12, REST_L, O), (.38, BACK_L, E), (.46, BACK_L, E), (.7, REST_L)),
        *hand("right", (0, REST_R)),
        track("pose", "carrier", (0, 0), (.12, 0, O), (.38, 1), (.46, 1, E), (.7, 0)),
        track("pose", "hammer", (0, 38), (.16, 38, I), (.34, 0))], [(.32, "Eject")])
    for count, parts in ((4, ()), (7, ("HDG_M870_Magazine_7",))):
        tag = "" if count == 4 else "_7"
        for variant, pump in (("Tactical", False), ("Empty", True)):
            length, tracks, events = loading(count, pump)
            lines += clip("Reload%s%s" % (variant, tag), "M870 %s-shell loading%s" % (count, " and chambering" if pump else ""), "Reload",
                          length, tracks, events, variant, parts,
                          "%s shells go up into the tube one after another%s." % ("Four" if count == 4 else "Extended tube: seven",
                                                                                 "; the slide is then worked once to chamber one" if pump else ""))
    lines += clip("ReadyShift", "M870 low-ready shift", "Idle", 3, [
        track("weapon", "rot", (0, 0, E), (.7, 11, E), (1.6, 12.5, E), (2.3, 10, E), (2.75, -2, E), (2.95, 0)),
        track("weapon", "x", (0, 0, E), (.7, -8, E), (2.3, -8, E), (2.7, -14, O), (2.95, 0)),
        track("weapon", "y", (0, 0, E), (.7, 18, E), (1.6, 22, E), (2.3, 16, E), (2.75, -4, E), (2.95, 0))])
    lines.append("</Defs>")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def compose():
    """The factory gun on the whole canvas."""
    img = Image.new("RGBA", tuple(MAN["canvas_px"]), (0, 0, 0, 0))
    layers = [lay for part in PARTS if part["defName"] in DEFAULT for lay in part["layers"]]
    for lay in sorted(layers, key=lambda lay: LAYER[lay["role"]]):
        mp = MAN["parts"][lay["key"]]
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (int(round(mp["x"])), int(round(mp["y"]))))
    return img


def write_icon(img):
    """The 1024 px item icon at GraphWeaponImage's scale (0.4 px per canvas px)."""
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    scale = 0.4 / cells
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M870_Assembled.png"), optimize=True)


def main():
    write_parts_xml(PARTS, MAN["parts"], out=os.path.join(DEFS, "GraphParts_M870.xml"), tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M870Vector/build_defs.py")
    write_clips(os.path.join(DEFS, "Animations", "GraphAnims_M870.xml"))
    write_icon(compose())
    print("mass %.2f kg" % sum(p["massKg"] for p in PARTS if p["defName"] in DEFAULT))
    drawn = {lay["key"] for p in PARTS for lay in p["layers"]}
    assert drawn == set(MAN["parts"]), drawn ^ set(MAN["parts"])


if __name__ == "__main__":
    main()
