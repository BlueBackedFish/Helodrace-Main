"""Write the MP7 graph part Defs and the item icon from ArtSource/FullTextures/Weapons/ModularGraph/MP7/manifest.json.

The art is traced from a World of Guns model (wog_map.json) and finished by shade_parts.py. The stock is drawn fully out;
its socket has three positions, 268 px apart (half of 22.3 cm), with step 0 out and step 2 pushed in. The rods run
over the receiver and under its rear hood, so the hood is a layer of its own above the stock.

Usage:
    python -I ArtSource/MP7Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))
sys.path.insert(0, HERE)

from graph_defs_common import L, P, S, fold, write_parts_xml  # noqa: E402
from shade_parts import p as cm  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_MP7.xml")
TEX = "Weapons/ModularGraph/MP7/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "MP7")
FAMILY = "MP7"
RESEARCH = ["HelodSpecialOperationsWeapons"]

# Draw order, bottom first. A chambered round and a fired case lie at 9.5 (frame chamberLayer), under the bolt carrier.
LAYER = {
    "receiver_inner": 1,
    "follower": 3,
    "magazine": 4,
    "trigger_group": 5,
    "trigger": 6,
    "hammer": 7,
    "recoil_spring": 8,
    "charging_handle": 9,
    "gas_system": 9.2,
    "bolt": 10,
    "barrel": 11,
    "top_rail": 12,
    "receiver": 15,
    "muzzle": 15.5,
    "suppressor": 15.8,
    "foregrip": 16,
    "stock": 17,
    "receiver_cover": 18,
    "side_rail": 18.5,
    "sight": 19,
}


def at(x, y):
    """Model cm -> canvas px, to a tenth."""
    a, b = cm(x, y)
    return round(a, 1), round(b, 1)


BORE = 260
STOCK_STEP = 268
TRAVEL = 156  # 6.5 cm: at the bolt catch (0.85 of it) the bolt face has just passed the rim of the next round
BARREL_SEAT = at(-4.5, 12.68)
BOLT_SEAT = at(4.0, 13.5)
SPRING_SEAT = at(14.0, 14.17)
HANDLE_SEAT = at(15.0, 16.0)
TRIGGER_SEAT = at(3.0, 11.0)
TRIGGER_PIVOT = at(-0.74, 11.12)
HAMMER_PIVOT = at(7.35, 10.61)
GAS_SEAT = at(-13.0, 13.5)
MUZZLE_SEAT = at(-17.9, 12.68)
MUZZLE = (round(cm(-23.17, 0)[0]), BORE)
SUPPRESSOR_SEAT = at(-19.6, 12.68)
SUPPRESSOR_MUZZLE = (round(cm(-37.2, 0)[0]), BORE)
STOCK_SEAT = at(15.42, 14.0)
FOREGRIP_SEAT = at(-13.97, 9.43)
SIDE_SEAT = at(-11.51, 12.495)
RAIL_SEAT = at(0.6, 16.95)
MAGWELL = at(3.2, 10.0)
# Rail slots every 24 px, slot 14 over RAIL_SEAT; the rail line of a clamp lies 5 px under the teeth's top.
RAIL_Y = round(cm(0, 17.77)[1] + 5, 1)


def slot(n):
    return round(cm(0.6, 0)[0] + (n - 14) * 24, 1), RAIL_Y


RAIL_FRONT, RAIL_REAR = 19, 9
FRONT_SIGHT = (round(cm(-11.68, 0)[0], 1), RAIL_Y)   # cross-bolts of the sight bases
REAR_SIGHT = (round(cm(11.84, 0)[0], 1), RAIL_Y)
ROUND = (24, 97.3)       # canvas px of the art's 22x89 px box (2.2 px/mm); upright, turned 90 degrees


def corner(x, y):
    """Top left of the upright round picture whose centre lies at x, y."""
    return round(x - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1)


def stack_line(count):
    """Centre (canvas px) and tilt of each round, top first: a double column 4.18 mm a round that bends slightly forward."""
    out = []
    for k in range(count):
        x = 3.305 - (0.00175 * max(0, k - 9) ** 2 if k < 20 else 0.175 + 0.031 * (k - 19))
        out.append((*at(x, 11.68 - 0.4176 * k), round(-0.3 - 0.1 * min(k, 32), 2)))
    return out


def stack_xml(line):
    return ("<magazineStack><roundSize>%g,%g</roundSize><roundRotation>90</roundRotation><roundSourceRect>117,83,22,89</roundSourceRect><rounds>" % ROUND
            + "".join("<li>%g,%g,%g</li>" % r for r in line) + "</rounds></magazineStack>")


def part(name, slot_, label, description, layers, mass, **fields):
    fields.setdefault("requiredResearch", RESEARCH)
    return dict(defName="HDG_MP7_" + name, slot=slot_, label=label, description=description, massKg=mass, layers=layers, **fields)


def sight(name, slot_, label, description, key, mass, kind, front, **fields):
    socket, anchor, x0, x1 = (("picatinny_receiver_front", FRONT_SIGHT, -9.41, -13.91) if front
                              else ("picatinny_receiver_rear", REAR_SIGHT, 14.11, 9.61))
    step = round((anchor[0] - slot(RAIL_FRONT if front else RAIL_REAR)[0]) / 24)
    return part(name, slot_, label, description, [L(key, "sight")], mass, sight=kind,
                parents=[P(socket, anchor, True, screws=[anchor], clamp=(round(cm(x0, 0)[0]), round(cm(x1, 0)[0])), defaultStep=step)], **fields)


STACK_20, STACK_40 = stack_line(20), stack_line(40)
PARTS = [
    part("Receiver", "receiver", "MP7 receiver",
         "One-piece polymer receiver with the pistol grip, the magazine well and the trigger guard moulded into it. Steel inserts guide the "
         "bolt carrier, and the selector, the magazine catch and the bolt catch can be worked from either side.",
         [L("g_mp7_receiver_inner", "receiver_inner"), L("g_mp7_receiver", "receiver"), L("g_mp7_receiver_cover", "receiver_cover")], 0.53,
         required=True, ejectionPort=at(4.2, 12.7), chamberRound=corner(*cm(-1.85, 12.68)), firingHand=(1015, 385),
         sockets=[S("mp7_barrel", BARREL_SEAT), S("mp7_bolt", BOLT_SEAT), S("mp7_recoil_spring", SPRING_SEAT),
                  S("mp7_charging_handle", HANDLE_SEAT), S("mp7_trigger_group", TRIGGER_SEAT),
                  S("mp7_stock", STOCK_SEAT, stepPixels=STOCK_STEP, minStep=0, maxStep=2, isStockTube=True),
                  S("mp7_foregrip", FOREGRIP_SEAT), S("mp7_side_rail", SIDE_SEAT), S("mp7_top_rail", RAIL_SEAT), S("mp7_magwell", MAGWELL)],
         extraXml=["<supportHand>1245~1500</supportHand>", "<supportHandHeight>180~301</supportHandHeight>"]),
    part("Barrel", "barrel", "MP7 7.1-inch barrel",
         "Cold-forged 180mm barrel with a tight rifling twist for the long, slender 4.6mm bullet. A nut holds it in the receiver, and the "
         "port near its middle feeds the gas system.",
         [L("g_mp7_barrel", "barrel")], 0.3,
         required=True, barrelLengthInches=7.1, gasDrive=1, muzzle=(round(cm(-18.42, 0)[0]), BORE),
         parents=[P("mp7_barrel", BARREL_SEAT, True)],
         sockets=[S("mp7_gas_port", GAS_SEAT), S("mp7_muzzle", MUZZLE_SEAT)]),
    part("GasSystem", "gas_system", "MP7 gas system",
         "Short-stroke gas piston above the barrel. It taps the bolt carrier back and stops after a few millimetres, so the powder gas and its "
         "soot stay out of the receiver.",
         [L("g_mp7_gas_system", "gas_system")], 0.08,
         required=True, gasSystem=True,
         parents=[P("mp7_gas_port", GAS_SEAT, True)]),
    part("FlashHider", "muzzle", "MP7 flash hider",
         "Slotted flash hider with a groove behind the cage where a suppressor latches on.",
         [L("g_mp7_muzzle", "muzzle")], 0.04,
         muzzle=MUZZLE, muzzleDevice=dict(flashSuppression=0.6, coneSpread=14, blastGainDb=1),
         parents=[P("mp7_muzzle", MUZZLE_SEAT, True)],
         sockets=[S("mp7_suppressor", SUPPRESSOR_SEAT)]),
    part("Suppressor", "suppressor", "4.6mm quick-detach suppressor",
         "Welded steel suppressor, 40mm across, that slips over the flash hider and locks behind it. Ordinary 4.6mm bullets still crack through "
         "the air; only subsonic cartridges make the gun truly quiet.",
         [L("g_mp7_suppressor", "suppressor")], 0.34, default=False,
         muzzle=SUPPRESSOR_MUZZLE,
         muzzleDevice=dict(flashSuppression=0.95, coneSpread=3, blastGainDb=-26, baffled=True),
         internalStats=dict(recoilImpulse=-0.25, muzzleRise=-0.4, aimSpeed=-1.2, momentOfInertia=0.008, lengthExtensionMeters=0.14),
         parents=[P("mp7_suppressor", SUPPRESSOR_SEAT, True)]),
    part("BoltCarrier", "bolt", "MP7 bolt carrier group",
         "Steel carrier with a rotating bolt whose lugs lock into the barrel. Its long front arm reaches over the barrel to the gas piston. "
         "The bolt catch holds the group back after the last round.",
         [L("g_mp7_bolt", "bolt", "BoltCarrier")], 0.33,
         required=True, bufferMass=1,
         parents=[P("mp7_bolt", BOLT_SEAT, True)]),
    part("RecoilSpring", "recoil_spring", "MP7 recoil spring",
         "Recoil spring on a guide rod between the bolt carrier and the back plate of the receiver.",
         [L("g_mp7_recoil_spring", "recoil_spring", "Spring")], 0.05,
         required=True,
         parents=[P("mp7_recoil_spring", SPRING_SEAT, True)]),
    part("ChargingHandle", "charging_handle", "MP7 charging handle",
         "T-shaped charging handle at the rear of the receiver, above the stock. It can be drawn with either hand and stays still while the gun fires.",
         [L("g_mp7_charging_handle", "charging_handle", "ChargingHandle")], 0.04,
         required=True,
         parents=[P("mp7_charging_handle", HANDLE_SEAT, True)]),
    part("TriggerGroup", "trigger_group", "MP7 trigger group",
         "Trigger, hammer and sears for single shots and automatic fire. A small lever in the face of the trigger blocks it until a finger rests on it.",
         [L("g_mp7_trigger_group", "trigger_group"), L("g_mp7_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
          L("g_mp7_hammer", "hammer", "Hammer", HAMMER_PIVOT)], 0.1,
         required=True, burst=0,
         parents=[P("mp7_trigger_group", TRIGGER_SEAT, True)]),
    part("Stock", "stock", "MP7 retractable stock",
         "Butt on two rods that slide in slots along both sides of the receiver and lock in three positions. Pushed in, it leaves the gun "
         "short enough to wear in a thigh holster.",
         [L("g_mp7_stock", "stock")], 0.18,
         stock=dict(adjustable=True, retractedOffset=2, extendedOffset=0, retractedSupport=0.4, extendedSupport=0.88,
                    retractedLengthMeters=0.04, extendedLengthMeters=0.26),
         internalStats=dict(aimSpeed=2, momentOfInertia=0.002, massPositionMeters=-0.1),
         extraXml=["<stockSupport>150,430</stockSupport>"],
         parents=[P("mp7_stock", STOCK_SEAT, True, defaultStep=0)]),
    part("Foregrip", "underbarrel", "MP7 folding foregrip",
         "Vertical foregrip on a pivot under the receiver, here turned down. It keeps the support hand well behind the short muzzle.",
         [L("g_mp7_foregrip", "foregrip")], 0.07,
         internalStats=dict(massPositionMeters=0.14),
         extraXml=["<gripKind>Vertical</gripKind>", "<gripPoint>1437,440</gripPoint>"],
         parents=[P("mp7_foregrip", FOREGRIP_SEAT, True)]),
    part("Foregrip_Folded", "underbarrel", "MP7 foregrip, folded",
         "The same foregrip turned back until it lies along the receiver ahead of the trigger guard. The gun is flatter this way, and the hand "
         "closes on the grip and the receiver together.",
         [L("g_mp7_foregrip_folded", "foregrip")], 0.07, default=False,
         internalStats=dict(massPositionMeters=0.12),
         parents=[P("mp7_foregrip", FOREGRIP_SEAT, True)]),
    part("TopRail", "top_rail", "MP7 top rail",
         "MIL-STD-1913 rail along the whole top of the receiver. It carries the folding sights and leaves room for an optic between them.",
         [L("g_mp7_top_rail", "top_rail")], 0.07,
         parents=[P("mp7_top_rail", RAIL_SEAT, True)],
         sockets=[S("picatinny_receiver_front", slot(RAIL_FRONT), stepPixels=24, minStep=-RAIL_FRONT, maxStep=27 - RAIL_FRONT,
                    railTrack="mp7_top", trackOriginStep=RAIL_FRONT),
                  S("picatinny_receiver_rear", slot(RAIL_REAR), stepPixels=24, minStep=-RAIL_REAR, maxStep=27 - RAIL_REAR,
                    railTrack="mp7_top", trackOriginStep=RAIL_REAR)]),
    sight("FrontSight", "front_sight", "MP7 front sight",
          "Combination front sight, folded down. Its low blade still lines up with the notch of the folded rear sight for quick shots.",
          "g_mp7_front_sight", 0.035, "IronFront", True),
    sight("FrontSight_Up", "front_sight", "MP7 front sight, raised",
          "Combination front sight with its leaf turned up. The tall post is used with the aperture of the raised rear sight.",
          "g_mp7_front_sight_up", 0.035, "IronFront", True, default=False, internalStats=dict(aimStability=0.5, aimSpeed=-0.3)),
    sight("RearSight", "rear_sight", "MP7 rear sight",
          "Combination rear sight, folded down. The low leaf has an open notch, and the knob on the right corrects for wind.",
          "g_mp7_rear_sight", 0.045, "IronRear", False),
    sight("RearSight_Up", "rear_sight", "MP7 rear sight, raised",
          "Combination rear sight with its leaf turned up. The aperture gives a finer aim than the open notch.",
          "g_mp7_rear_sight_up", 0.045, "IronRear", False, default=False, internalStats=dict(aimStability=0.5, aimSpeed=-0.3)),
    part("SideRail", "side_rail", "MP7 side rail",
         "Short MIL-STD-1913 rail screwed to the side of the receiver above the foregrip, for a light or a laser.",
         [L("g_mp7_side_rail", "side_rail")], 0.03,
         parents=[P("mp7_side_rail", SIDE_SEAT, True)],
         sockets=[S("picatinny_handguard_side", SIDE_SEAT, stepPixels=24, minStep=-3, maxStep=3, railTrack="mp7_side", trackOriginStep=3)]),
    part("Magazine_20", "magazine", "MP7 20-round magazine",
         "Sheet steel magazine for twenty 4.6mm cartridges in two columns. It ends flush with the bottom of the pistol grip.",
         [L("g_mp7_follower", "follower"), L("g_mp7_magazine", "magazine")], 0.1,
         required=True, capacity=20, magazineRound=corner(*STACK_20[0][:2]),
         extraXml=[stack_xml(STACK_20)],
         parents=[P("mp7_magwell", MAGWELL, True)]),
    part("Magazine_40", "magazine", "MP7 40-round magazine",
         "Long sheet steel magazine for forty 4.6mm cartridges. It reaches a hand's breadth below the pistol grip.",
         [L("g_mp7_follower_40", "follower"), L("g_mp7_magazine_40", "magazine")], 0.2, default=False,
         required=True, capacity=40, magazineRound=corner(*STACK_40[0][:2]),
         internalStats=dict(aimSpeed=-0.6, momentOfInertia=0.001),
         extraXml=[stack_xml(STACK_40)],
         parents=[P("mp7_magwell", MAGWELL, True)]),
]
PARTS = fold(PARTS, "HDG_MP7_", {
    "Receiver": (["Barrel", "GasSystem", "BoltCarrier", "RecoilSpring", "ChargingHandle", "TriggerGroup"], dict(
        description="One-piece polymer receiver with the pistol grip, the magazine well and the trigger guard moulded into it. The 180mm barrel, "
                    "the short-stroke gas piston, the rotating bolt and the trigger group are fitted inside, and the T-shaped charging handle sits "
                    "at the rear. The selector, the magazine catch and the bolt catch can be worked from either side.")),
})


def compose_icon(parts, canvas):
    """The item icon, at the scale GraphWeaponImage draws the gun (0.4 px per canvas px)."""
    img = Image.new("RGBA", tuple(canvas), (0, 0, 0, 0))
    layers = [(LAYER[lay["role"]], parts[lay["key"]]) for q in PARTS if q.get("default", True) for lay in q["layers"]]
    for _, mp in sorted(layers, key=lambda t: t[0]):
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (round(mp["x"]), round(mp["y"])))
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    k = 0.4 / cells
    gun = gun.resize((round(gun.width * k), round(gun.height * k)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_MP7_Assembled.png"), optimize=True)
    return cells


SWAPS = {"suppressed_40": {"Magazine_20": "Magazine_40", "Foregrip": "Foregrip_Folded", "FrontSight": "FrontSight_Up", "RearSight": "RearSight_Up",
                           "Suppressor": "Suppressor"}}


def write_assemblies():
    """What check_art.py draws together, in drawing order, and the end poses it checks."""
    default = [q["defName"][8:] for q in PARTS if q.get("default", True)]
    builds = {"default": default}
    for name, swap in SWAPS.items():
        builds[name] = [q for q in default if q not in swap] + list(swap.values())
    layers = {q["defName"][8:]: [(LAYER[lay["role"]], lay["key"]) for lay in q["layers"]] for q in PARTS}
    path = os.path.join(HERE, "dimensions.json")
    with open(path, encoding="utf-8") as f:
        dims = json.load(f)
    dims["assemblies"] = {n: [k for _, k in sorted(lay for q in names for lay in layers[q])] for n, names in builds.items()}
    dims["assemblies"]["note"] = "drawing order of build_defs.py LAYER, bottom first"
    dims["dims"] = {"carrier_travel": {"cm": 6.5, "source": "the bolt face clears the rim of the next round on the model; no published bolt travel found"},
                    "stock_travel": {"cm": 22.3, "source": "638 mm less 415 mm overall length (en.wikipedia.org/wiki/Heckler_%26_Koch_MP7)"}}
    dims["poses"] = [{"name": "bolt_back", "move": {"g_mp7_bolt": [-TRAVEL, 0]}},
                     {"name": "charged", "move": {"g_mp7_bolt": [-TRAVEL, 0], "g_mp7_charging_handle": [-TRAVEL, 0]}},
                     {"name": "stock_in", "move": {"g_mp7_stock": [2 * STOCK_STEP, 0]}},
                     {"name": "trigger_pulled", "rotate": {"g_mp7_trigger": [-12, *TRIGGER_PIVOT]}}]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(dims, f, indent=2, ensure_ascii=False)
        f.write("\n")


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER, generator="ArtSource/MP7Vector/build_defs.py")
    write_assemblies()
    cells = compose_icon(man["parts"], man["canvas_px"])
    drawn = {lay["key"] for q in PARTS for lay in q["layers"]}
    print("mass %.2f kg, icon drawn over %.2f cells, not drawn: %s" % (
        sum(q["massKg"] for q in PARTS if q.get("default", True)), cells, sorted(set(man["parts"]) - drawn) or "none"))


if __name__ == "__main__":
    main()
