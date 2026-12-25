"""Write the MP5 graph part Defs and the item icon from ArtSource/FullTextures/Weapons/ModularGraph/MP5/manifest.json.

The barrel carries the cocking tube, the handguard and the suppressor, although the real tube is welded to the receiver:
the integrally suppressed barrel takes only its own tube, handguard and suppressor, so the two sets cannot be mixed.

The bolt is roller-delayed blowback (``blowback``): it needs no gas system and closes again on an empty magazine. The
cocking handle stays forward while firing (ChargingHandle). The claw lugs on the receiver hold either the rail for
shared optics or the scope on its own claw mount.

Usage:
    python -I ArtSource/MP5Vector/build_defs.py
"""
import json
import math
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, fold, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_MP5.xml")
TEX = "Weapons/ModularGraph/MP5/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "MP5")
FAMILY = "MP5"
RESEARCH = ["HelodSpecialOperationsWeapons"]

# Draw order, bottom first. The bolt shows through the ejection port of the receiver's near wall; the cocking handle
# stands on the far side of its tube. Shared parts come at 16.5 (suppressor) and 19.5 (optics).
LAYER = {
    "receiver_inner": 1,
    "magazine": 4,
    "ejector": 5,
    "recoil_spring": 6,
    "bolt": 7,
    "hammer": 8,
    "trigger_box": 8.5,
    "trigger": 9,
    "charging_handle": 10,
    "barrel": 11,
    "suppressor_sd": 11.5,
    "suppressor": 12,
    "cocking_tube": 13,
    "handguard": 14,
    "front_sight": 15,
    "receiver": 17,
    "trigger_group": 18,
    "rear_sight": 18.5,
    "stock": 19,
    "claw_rail": 19.2,
    "optic": 19.5,
}

# Points on the 2480x1080 canvas (24.04592 px/cm, bore y 400), measured on the model.
BORE = 400
BARREL_SEAT = (1290, BORE)
TUBE_SEAT = (1300, 342)
HANDLE_SEAT = (1562, 342)
HANDGUARD_SEAT = (1330, BORE)
FRONT_SIGHT_SEAT = (1703, 340)
LUGS = (1719, BORE)             # rear edge of a suppressor on the muzzle lugs, just ahead of the front sight
SD_THREAD = (1330, BORE)
BOLT_SEAT = (1160, BORE)
SPRING_SEAT = (820, 340)
TRIGGER_SEAT = (1140, 555)
TRIGGER_PIVOT = (1008.5, 520.7)
HAMMER_PIVOT = (1059.2, 490.9)
REAR_SIGHT_SEAT = (870, 305)
STOCK_SEAT = (766, 472)
MAGWELL = (1205, 480)
CLAW = (1100, 310)
MUZZLE, MUZZLE_SD = (1803, BORE), (1608, BORE)
# rail teeth centred at 942 + 24k, k 0..13; a clamp's line lies 5 px under their top
RAIL_REAR, RAIL_FRONT = (1014, 282), (1182, 282)

# 9x19mm round art, tip up, 24x71 px as every 9 mm graph gun draws it.
ROUND = (24, 71)
ROUND_RECT = (117, 96, 22, 64)
ROUND_PITCH = 13.4              # 5.6 mm of stack height a round in the staggered column

# Centre line of each magazine body, top to bottom, read off the exported pictures (middle of the row between the walls).
LINE_30 = [(1204, 440), (1212.5, 505), (1222, 545), (1232, 585), (1244, 625), (1257, 665), (1272, 705), (1290, 745), (1311, 785), (1333, 825)]
LINE_15 = [(1204, 440), (1212.5, 503), (1228, 583), (1244, 663), (1260, 743)]


def corner(x, y):
    """Top-left of the upright round picture whose centre lies at x, y."""
    return round(x - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1)


def stack(line, count):
    """count rounds down a centre line; each lies square to it, tip (right) up where the magazine curves forward."""
    out, seg, done = [], 0, 0.0
    for k in range(count):
        want = k * ROUND_PITCH
        while True:
            (x0, y0), (x1, y1) = line[seg], line[seg + 1]
            length = math.hypot(x1 - x0, y1 - y0)
            if want <= done + length or seg == len(line) - 2:
                break
            done += length
            seg += 1
        t = (want - done) / length
        out.append((x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, -math.degrees(math.atan2(x1 - x0, y1 - y0))))
    # the line is a chain of straight pieces: average the turn over neighbours so the rounds fan out evenly
    return [(x, y, sum(o[2] for o in out[max(0, i - 3):i + 4]) / len(out[max(0, i - 3):i + 4])) for i, (x, y, _) in enumerate(out)]


def stack_xml(line, count):
    return ("<magazineStack><roundSize>%d,%d</roundSize><roundRotation>90</roundRotation><roundSourceRect>%d,%d,%d,%d</roundSourceRect><rounds>"
            % (ROUND + ROUND_RECT) + "".join("<li>%.1f,%.1f,%.2f</li>" % r for r in stack(line, count)) + "</rounds></magazineStack>")


FLASHLIGHT = ("<flashlight><color>(1,0.95,0.75,0.28)</color><nearWidth>0.3</nearWidth><farWidth>1.45</farWidth><lengthOvershoot>0.3</lengthOvershoot>"
              "<circleRadius>0.7</circleRadius><closeRange>3.5</closeRange><closeRangeMinScale>0.2</closeRangeMinScale><maxRange>24</maxRange>"
              "<hediff>HD_WeaponFlashlightDazzle</hediff><intensity>1</intensity><affectsMechanoids>false</affectsMechanoids>"
              "<affectsAnimals>true</affectsAnimals></flashlight>")


def hand(x0, x1, y0, y1):
    return ["<supportHand>%d~%d</supportHand>" % (x0, x1), "<supportHandHeight>%d~%d</supportHandHeight>" % (y0, y1)]


def part(name, slot, label, description, layers, mass, **fields):
    fields.setdefault("requiredResearch", RESEARCH)
    return dict(defName="HDG_MP5_" + name, slot=slot, label=label, description=description, massKg=mass, layers=layers, **fields)


PARTS = [
    part("Receiver", "receiver", "MP5 receiver",
         "Receiver stamped and welded from sheet steel, with long ribs that stiffen its thin walls. The magazine well is part of it, "
         "and the lugs on top take a claw mount.",
         [L("g_mp5_receiver_inner", "receiver_inner"), L("g_mp5_receiver", "receiver")], 0.6,
         required=True, ejectionPort=(1146, 357), chamberRound=corner(1291.5, BORE),
         sockets=[S("mp5_barrel", BARREL_SEAT), S("mp5_bolt", BOLT_SEAT), S("mp5_recoil_spring", SPRING_SEAT),
                  S("mp5_trigger_group", TRIGGER_SEAT), S("mp5_stock", STOCK_SEAT), S("mp5_rear_sight", REAR_SIGHT_SEAT),
                  S("mp5_claw", CLAW), S("mp5_magwell", MAGWELL)],
         extraXml=["<magwellGrip>1254,490</magwellGrip>"]),
    part("Bolt", "bolt", "MP5 bolt group",
         "Two-piece bolt with a pair of rollers in its head. The rollers must be squeezed out of the barrel extension before the heavy "
         "carrier can run back, which holds the breech shut until the pressure falls. It closes again on an empty magazine.",
         [L("g_mp5_bolt", "bolt", "BoltCarrier")], 0.45,
         required=True, blowback=True,
         parents=[P("mp5_bolt", BOLT_SEAT, True)]),
    part("RecoilSpring", "recoil_spring", "MP5 recoil spring",
         "Recoil spring on a guide rod that sits in the top of the bolt carrier and rests against the back plate of the stock.",
         [L("g_mp5_recoil_spring", "recoil_spring", "Spring")], 0.05,
         required=True,
         parents=[P("mp5_recoil_spring", SPRING_SEAT, True)]),
    part("TriggerGroup", "trigger_group", "MP5 trigger group",
         "Plastic grip housing that holds the trigger, the hammer, the ejector and the fire selector in one pack. Two pins hold it under the receiver.",
         [L("g_mp5_ejector", "ejector"), L("g_mp5_hammer", "hammer", "Hammer", HAMMER_PIVOT), L("g_mp5_trigger_box", "trigger_box"),
          L("g_mp5_trigger", "trigger", "Trigger", TRIGGER_PIVOT), L("g_mp5_trigger_group", "trigger_group")], 0.38,
         required=True, burst=0, firingHand=(818, 625),
         parents=[P("mp5_trigger_group", TRIGGER_SEAT, True)]),
    part("Barrel", "barrel", "MP5 8.9-inch barrel",
         "Cold-forged 225mm barrel pressed into the receiver. Its chamber is fluted so that gas floats the case free, and three lugs "
         "behind the muzzle take a quick-detach suppressor.",
         [L("g_mp5_barrel", "barrel")], 0.32,
         required=True, barrelLengthInches=8.9, muzzle=MUZZLE,
         parents=[P("mp5_barrel", BARREL_SEAT, True)],
         sockets=[S("mp5_cocking_tube", TUBE_SEAT), S("mp5_handguard", HANDGUARD_SEAT), S("ar15_9mm_suppressor_mount", LUGS)]),
    part("Barrel_SD", "barrel", "MP5SD ported barrel",
         "146mm barrel with rows of small ports just ahead of the chamber. They bleed gas into the surrounding suppressor, "
         "so ordinary ammunition leaves the muzzle below the speed of sound.",
         [L("g_mp5_barrel_sd", "barrel")], 0.28,
         required=True, default=False, barrelLengthInches=5.7, muzzle=MUZZLE_SD,
         parents=[P("mp5_barrel", BARREL_SEAT, True)],
         sockets=[S("mp5_cocking_tube_sd", TUBE_SEAT), S("mp5_handguard_sd", HANDGUARD_SEAT), S("mp5_suppressor_sd", SD_THREAD)]),
    part("CockingTube", "cocking_tube", "MP5 cocking tube",
         "Steel tube over the barrel that guides the cocking handle. The notch at its rear end holds the handle back, and its front end "
         "steadies the barrel and carries the front sight.",
         [L("g_mp5_cocking_tube", "cocking_tube")], 0.12,
         required=True,
         parents=[P("mp5_cocking_tube", TUBE_SEAT, True)],
         sockets=[S("mp5_cocking_handle", HANDLE_SEAT), S("mp5_front_sight", FRONT_SIGHT_SEAT)]),
    part("CockingTube_SD", "cocking_tube", "MP5SD cocking tube",
         "Cocking tube without the barrel support at its front end, which leaves room under it for the thick integral suppressor.",
         [L("g_mp5_cocking_tube_sd", "cocking_tube")], 0.12,
         required=True, default=False,
         parents=[P("mp5_cocking_tube_sd", TUBE_SEAT, True)],
         sockets=[S("mp5_cocking_handle", HANDLE_SEAT), S("mp5_front_sight_sd", FRONT_SIGHT_SEAT)]),
    part("CockingHandle", "charging_handle", "MP5 cocking handle",
         "Folding handle on the left side of the cocking tube. It pushes the bolt back when it is drawn and stays still while the gun fires. "
         "Turned up into the notch at the rear, it holds the bolt open.",
         [L("g_mp5_charging_handle", "charging_handle", "ChargingHandle")], 0.04,
         required=True,
         parents=[P("mp5_cocking_handle", HANDLE_SEAT, True)]),
    part("Handguard_Slim", "handguard", "MP5 slim handguard",
         "Narrow plastic handguard with long grooves, held under the cocking tube by a single pin.",
         [L("g_mp5_handguard_slim", "handguard")], 0.11,
         extraXml=hand(1350, 1650, 351, 450),
         parents=[P("mp5_handguard", HANDGUARD_SEAT, True)]),
    part("Handguard_Light", "handguard", "MP5 light handguard",
         "Handguard with a tactical light built into its lower half. A pressure pad under the fingers of the support hand switches the lamp on.",
         [L("g_mp5_handguard_light", "handguard")], 0.37, default=False,
         internalStats=dict(aimSpeed=-0.6, momentOfInertia=0.002, identificationDistanceMeters=40),
         extraXml=hand(1350, 1650, 351, 475) + ["<flashlightEmitter>1863,467</flashlightEmitter>", "<thumbSwitch>1613,414</thumbSwitch>", FLASHLIGHT],
         parents=[P("mp5_handguard", HANDGUARD_SEAT, True)]),
    part("Handguard_SD", "handguard", "MP5SD handguard",
         "Thick grooved handguard that wraps the rear of the integral suppressor and keeps its heat off the support hand.",
         [L("g_mp5_handguard_sd", "handguard")], 0.16, default=False,
         extraXml=hand(1350, 1715, 356, 477),
         parents=[P("mp5_handguard_sd", HANDGUARD_SEAT, True)]),
    part("FrontSight", "front_sight", "MP5 front sight",
         "Front sight post inside a round hood, on a tower that clamps the end of the cocking tube to the barrel.",
         [L("g_mp5_front_sight", "front_sight")], 0.04, sight="IronFront",
         parents=[P("mp5_front_sight", FRONT_SIGHT_SEAT, True)]),
    part("FrontSight_SD", "front_sight", "MP5SD front sight",
         "Hooded front sight on a short tower that ends at the cocking tube, clear of the suppressor below it.",
         [L("g_mp5_front_sight_sd", "front_sight")], 0.03, sight="IronFront", default=False,
         parents=[P("mp5_front_sight_sd", FRONT_SIGHT_SEAT, True)]),
    part("RearSight", "rear_sight", "MP5 rear sight",
         "Rear sight with a slanted drum. Turning the drum brings up one of four apertures of different width for near or careful aiming.",
         [L("g_mp5_rear_sight", "rear_sight")], 0.03, sight="IronRear",
         parents=[P("mp5_rear_sight", REAR_SIGHT_SEAT, True)]),
    part("Stock_A2", "stock", "MP5A2 fixed stock",
         "Fixed plastic buttstock with a rubber pad. It closes the rear of the receiver and gives the cheek a steady rest.",
         [L("g_mp5_stock_a2", "stock")], 0.4,
         required=True,
         stock=dict(adjustable=False, extendedSupport=0.95, extendedLengthMeters=0.27),
         internalStats=dict(aimStability=2),
         extraXml=["<stockSupport>420,590</stockSupport>"],
         parents=[P("mp5_stock", STOCK_SEAT, True)]),
    part("Stock_A3", "stock", "MP5A3 retractable stock",
         "Sliding stock on two steel rails that run along the sides of the receiver. Pushed in, it shortens the gun for vehicles and doorways.",
         [L("g_mp5_stock_a3", "stock")], 0.74, default=False,
         required=True,
         stock=dict(adjustable=False, extendedSupport=0.85, extendedLengthMeters=0.25),
         internalStats=dict(aimSpeed=1, aimStability=-1),
         extraXml=["<stockSupport>200,560</stockSupport>"],
         parents=[P("mp5_stock", STOCK_SEAT, True)]),
    part("Magazine_30", "magazine", "MP5 30-round magazine",
         "Curved sheet steel magazine for thirty 9mm cartridges. The curve follows their slight taper, so the last rounds rise as smoothly as the first.",
         [L("g_mp5_magazine_30", "magazine")], 0.17,
         required=True, capacity=30, magazineRound=corner(*LINE_30[0]),
         extraXml=["<magazineGrip>1262,680</magazineGrip>", stack_xml(LINE_30, 30)],
         parents=[P("mp5_magwell", MAGWELL, True)]),
    part("Magazine_15", "magazine", "MP5 15-round magazine",
         "Short straight magazine for fifteen 9mm cartridges, easier to carry under a coat and out of the way when shooting prone.",
         [L("g_mp5_magazine_15", "magazine")], 0.12, default=False,
         required=True, capacity=15, magazineRound=corner(*LINE_15[0]),
         extraXml=["<magazineGrip>1242,655</magazineGrip>", stack_xml(LINE_15, 15)],
         parents=[P("mp5_magwell", MAGWELL, True)]),
    part("ClawRail", "optic_mount", "MP5 claw mount rail",
         "MIL-STD-1913 rail on two claws that grip the lugs of the receiver. It comes off and goes back on without tools.",
         [L("g_mp5_claw_rail", "claw_rail")], 0.14, default=False,
         requiredResearch=RESEARCH + ["HelodAdvancedWeaponOptics"],
         parents=[P("mp5_claw", CLAW, True)],
         sockets=[S("picatinny_receiver_front", RAIL_FRONT, stepPixels=24, minStep=-10, maxStep=3, railTrack="mp5_claw", trackOriginStep=10),
                  S("picatinny_receiver_rear", RAIL_REAR, stepPixels=24, minStep=-3, maxStep=10, railTrack="mp5_claw", trackOriginStep=3)]),
    part("Optic_ClawScope", "optic", "4x24 scope on claw mount",
         "Four-power telescope on a tall steel claw mount. The space under the tube leaves the iron sights usable.",
         [L("g_mp5_scope", "optic")], 0.62, default=False,
         requiredResearch=RESEARCH + ["HelodAdvancedWeaponOptics"],
         sight="Scope", internalStats=dict(aimSpeed=-1.8, momentOfInertia=0.001),
         parents=[P("mp5_claw", CLAW, True)]),
    part("Suppressor", "suppressor", "MP5 quick-detach suppressor",
         "Aluminium suppressor that locks onto the three lugs behind the muzzle with a push and a turn.",
         [L("g_mp5_suppressor", "suppressor")], 0.45, default=False,
         muzzle=(2370, BORE),
         muzzleDevice=dict(flashSuppression=0.95, coneSpread=3, blastGainDb=-22, baffled=True),
         internalStats=dict(recoilImpulse=-0.4, muzzleRise=-0.5, aimSpeed=-1.2, momentOfInertia=0.01, lengthExtensionMeters=0.236),
         parents=[P("ar15_9mm_suppressor_mount", LUGS, True)]),
    part("Suppressor_SD", "suppressor", "MP5SD integral suppressor",
         "Aluminium suppressor tube that encloses the whole barrel. The rear chamber takes in the gas from the ports and the front one breaks up "
         "the blast at the muzzle. It screws off for cleaning.",
         [L("g_mp5_suppressor_sd", "suppressor_sd")], 0.42, default=False,
         muzzle=(2042, BORE),
         muzzleDevice=dict(flashSuppression=0.98, coneSpread=3, blastGainDb=-28, baffled=True),
         internalStats=dict(recoilImpulse=-0.5, muzzleRise=-0.6, aimSpeed=-0.8, momentOfInertia=0.008, lengthExtensionMeters=0.18),
         parents=[P("mp5_suppressor_sd", SD_THREAD, True)]),
]
PARTS = fold(PARTS, "HDG_MP5_", {
    "Receiver": (["Bolt", "RecoilSpring", "RearSight"], dict(
        description="Pressed steel receiver with the magazine well welded on. Inside, a bolt with two rollers waits for the pressure to drop before it "
                    "moves back, and a spring on a guide rod closes it again. A drum with four apertures at the rear serves as the sight.")),
    "Barrel": (["CockingTube", "FrontSight"], dict(
        description="8.9-inch barrel pressed into the receiver, with the cocking tube above it and a hooded front sight at the end. "
                    "Three lugs behind the muzzle take a quick-detach suppressor.")),
    "Barrel_SD": (["CockingTube_SD", "FrontSight_SD"], dict(
        description="5.7-inch barrel with rows of small ports that bleed gas into the suppressor and hold ordinary 9mm bullets below the speed of sound. "
                    "It comes with its own cocking tube and front sight.")),
})


def compose_icon(parts, canvas):
    """The item icon, at the scale GraphWeaponImage draws the gun (0.4 px per canvas px)."""
    img = Image.new("RGBA", tuple(canvas), (0, 0, 0, 0))
    layers = [(LAYER[lay["role"]], parts[lay["key"]]) for p in PARTS if p.get("default", True) for lay in p["layers"]]
    for _, mp in sorted(layers, key=lambda t: t[0]):
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (round(mp["x"]), round(mp["y"])))
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    k = 0.4 / cells
    gun = gun.resize((round(gun.width * k), round(gun.height * k)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_MP5_Assembled.png"), optimize=True)
    return cells


SWAPS = {
    "a3_light": {"Stock_A2": "Stock_A3", "Handguard_Slim": "Handguard_Light", "Suppressor": "Suppressor", "Optic_ClawScope": "Optic_ClawScope"},
    "sd": {"Barrel": "Barrel_SD", "Handguard_Slim": "Handguard_SD",
           "Suppressor_SD": "Suppressor_SD", "Stock_A2": "Stock_A3", "Magazine_30": "Magazine_15", "ClawRail": "ClawRail"},
}


def write_assemblies():
    """What check_art.py draws together, in drawing order, and the straight sections and end poses it checks."""
    default = [p["defName"][8:] for p in PARTS if p.get("default", True)]
    builds = {"default": default}
    for name, swap in SWAPS.items():
        builds[name] = [p for p in default if p not in swap] + list(swap.values())
    layers = {p["defName"][8:]: [(LAYER[lay["role"]], lay["key"]) for lay in p["layers"]] for p in PARTS}
    path = os.path.join(HERE, "dimensions.json")
    with open(path, encoding="utf-8") as f:
        dims = json.load(f)
    dims["assemblies"] = {n: [k for _, k in sorted(lay for p in parts for lay in layers[p])] for n, parts in builds.items()}
    dims["assemblies"]["note"] = "drawing order of build_defs.py LAYER, bottom first"
    dims["dims"] = {"carrier_travel": {"cm": 7.8, "source": "cocking handle from its forward seat to the notch, on the model; no published bolt travel found"}}
    dims["poses"] = [{"name": "bolt_back", "move": {"g_mp5_bolt": [-187.6, 0]}},
                     {"name": "handle_in_notch", "move": {"g_mp5_bolt": [-187.6, 0], "g_mp5_charging_handle": [-187.6, -6]}},
                     {"name": "trigger_pulled", "rotate": {"g_mp5_trigger": [-12, *TRIGGER_PIVOT]}}]
    open_air = [("suppressor", "handguard_light"), ("suppressor", "front_sight")] + [(r, p) for r in ("receiver", "receiver_inner") for p in ("rear_sight", "scope", "claw_rail")]
    dims["allowGaps"] = [["g_mp5_" + a, "g_mp5_" + b] for a, b in open_air]
    dims["allowGapsNote"] = ("the lamp and the suppressor pass each other with open air between them; the suppressor's rear edge is chamfered; the sight and the claws stand "
                             "beside the sloped ends of the receiver's lugs, which leaves a notch of 1-4 px")
    dims["cylinders"] = [{"part": "g_mp5_barrel", "x": [1360, 1660]}, {"part": "g_mp5_barrel_sd", "x": [1350, 1570]},
                         {"part": "g_mp5_suppressor", "x": [1860, 2340]}, {"part": "g_mp5_suppressor_sd", "x": [1340, 2020]}]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(dims, f, indent=2)
        f.write("\n")


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/MP5Vector/build_defs.py")
    write_assemblies()
    cells = compose_icon(man["parts"], man["canvas_px"])
    drawn = {lay["key"] for p in PARTS for lay in p["layers"]}
    print("mass %.2f kg, icon drawn over %.2f cells, not drawn: %s" % (
        sum(p["massKg"] for p in PARTS if p.get("default", True)), cells, sorted(set(man["parts"]) - drawn) or "none"))


if __name__ == "__main__":
    main()
