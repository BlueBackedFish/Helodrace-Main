"""Write the M7 graph part Defs and the item icon from ArtSource/FullTextures/Weapons/ModularGraph/M7/manifest.json.

The art is traced from a glTF model of the rifle (gltf_map.json). Its pistol grip, stock, scope mount and scope come from the
same model but fit AR-15 rifles too, so they are AR-15 parts (ArtSource/AR15Vector); here they sit where the model has them.

Usage:
    python -I ArtSource/M7Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [os.path.join(REPO, "ArtSource", "LegacyGraph"), HERE]

from graph_defs_common import L, P, S, fold, write_parts_xml  # noqa: E402
from variants import LONG, SHORT  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_M7.xml")
TEX = "Weapons/ModularGraph/M7/"
FULL = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph")
TEX_DIR = os.path.join(FULL, "M7")
FAMILY = "M7"
RESEARCH = ["HelodHighAutomaticRifle"]

# Draw order, bottom first. A chambered round and a fired case lie at 9.5 (frame chamberLayer), under the bolt carrier.
# AR-15 parts keep their own layers: stocks 9, pistol grips 15.5.
LAYER = {
    "receiver_inner": 1,
    "magazine": 4,
    "trigger_group": 5,
    "trigger": 6,
    "hammer": 7,
    "stock_tube": 8,
    "recoil_spring": 8.5,
    "charging_handle": 9.2,
    "bolt": 10,
    "barrel": 11,
    "gas_block": 11.5,
    "receiver_upper": 14,
    "receiver_lower": 15,
    "dust_cover": 15.1,
    "controls": 15.2,
    "stock_hinge": 15.3,
    "muzzle": 15.6,
    "suppressor": 15.8,
    "handguard": 16,
}

SCALE, X0, BORE, BORE_CM = 24.0459, 343, 300, -5.65     # gltf_map.json canvas


def at(forward, up):
    """Model cm -> canvas px, to a tenth."""
    return round(X0 + forward * SCALE, 1), round(BORE + (BORE_CM - up) * SCALE, 1)


TRAVEL = 255             # 10.6 cm: at the bolt catch (0.85 of it) the bolt face has just passed the rim of the next round
BARREL_SEAT = at(41.46, BORE_CM)
BOLT_SEAT = (1220, BORE)
SPRING_SEAT = (1019, 236)
HANDLE_SEAT = (1043, 210)
TRIGGER_SEAT = (1032, 402)
TRIGGER_PIVOT = (1032, 402)
HAMMER_PIVOT = at(30.81, -9.14)
HANDGUARD_SEAT = at(41.46, -8.19)
STOCK_THREAD = (745, 290)
# Where the model carries the AR-15 parts, as gltf_map.json of the AR-15 shifts them.
GRIP_SEAT = (876.6, 435.3)
STOCK_SEAT = (499.6, 274.4)    # the stock two steps further in than the model shows it
MAGWELL = (1220, 420)
MUZZLE_SEAT = at(73.7, BORE_CM)
MUZZLE = (round(at(77.98, 0)[0]), BORE)
SUPPRESSOR_SEAT = at(73.45, BORE_CM)
SUPPRESSOR_MUZZLE = (round(at(91.06, 0)[0]), BORE)
MLOK_SEAT = (1930, 356.5)
PITCH, RAIL_Y = 24.05, 190     # the rail line of a clamp lies 5 px under the teeth's top
RECEIVER_SLOTS, HANDGUARD_SLOTS = 34, 13
RAIL_FRONT, RAIL_REAR, RAIL_TOP = 13, 1, 4
ROUND = (36.1, 224.8)          # canvas px of the art's 30x187 px box (2 px/mm); upright, turned 90 degrees
HEAD_X, CHAMBER_HEAD_X = 1139, 1356     # case heads in the magazine and the chamber


def slot(n, first=892.9):
    """Groove n of the receiver's rail; the handguard's grooves start at 1735.5."""
    return round(first + n * PITCH, 1), RAIL_Y


def corner(head_x, y):
    """Top left of the upright round picture whose case head lies at head_x once it is turned."""
    return round(head_x + ROUND[1] / 2 - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1)


# Double column, 6.2 mm a round.
STACK = [(round(HEAD_X + ROUND[1] / 2, 1), 326 + 15 * k, 0) for k in range(25)]


def stack_xml(line):
    return ("<magazineStack><roundSize>%g,%g</roundSize><roundRotation>90</roundRotation><roundSourceRect>113,2,30,187</roundSourceRect><rounds>" % ROUND
            + "".join("<li>%g,%g,%g</li>" % r for r in line) + "</rounds></magazineStack>")


def moved(point, by):
    return round(point[0] + by, 1), point[1]


# 7.62x51mm: 2.74 kJ from 13 inches and 2.97 kJ from 16, against 1806 J; velocity from a 20-inch barrel.
def nato(energy):
    return "<cartridge><boreMm>7.82</boreMm><energy>%g</energy><velocityMs>830</velocityMs><bulletLengthMm>28.5</bulletLengthMm></cartridge>" % energy


HANDGUARD_FRONT = 2057


def part(name, slot_, label, description, layers, mass, **fields):
    fields.setdefault("requiredResearch", RESEARCH)
    return dict(defName="HDG_M7_" + name, slot=slot_, label=label, description=description, massKg=mass, layers=layers, **fields)


PARTS = [
    part("Receiver", "receiver", "M7 receiver", "",
         [L("g_m7_receiver_inner", "receiver_inner"), L("g_m7_receiver_upper", "receiver_upper"), L("g_m7_receiver_lower", "receiver_lower"),
          L("g_m7_dust_cover", "dust_cover"), L("g_m7_controls", "controls")], 1.06,
         required=True, ejectionPort=(1213, 286), chamberRound=corner(CHAMBER_HEAD_X, BORE),
         sockets=[S("m7_barrel", BARREL_SEAT), S("m7_bolt", BOLT_SEAT), S("m7_recoil_spring", SPRING_SEAT), S("m7_charging_handle", HANDLE_SEAT),
                  S("m7_trigger_group", TRIGGER_SEAT), S("m7_handguard", HANDGUARD_SEAT), S("m7_stock_rail", STOCK_THREAD),
                  S("ar15_grip_mount", GRIP_SEAT), S("m7_magwell", MAGWELL),
                  S("picatinny_receiver_front", slot(RAIL_FRONT), stepPixels=PITCH, minStep=-RAIL_FRONT, maxStep=RECEIVER_SLOTS - 1 - RAIL_FRONT,
                    railTrack="m7_top", trackOriginStep=RAIL_FRONT),
                  S("picatinny_receiver_rear", slot(RAIL_REAR), stepPixels=PITCH, minStep=-RAIL_REAR, maxStep=RECEIVER_SLOTS - 1 - RAIL_REAR,
                    railTrack="m7_top", trackOriginStep=RAIL_REAR)],
         # 6.8x51mm and 7.62x51mm cases have the same head, so one bolt serves both.
         extraXml=["<magwellGrip>1290,425</magwellGrip>", "<boltAlsoFitsMm><li>7.82</li></boltAlsoFitsMm>"]),
    part("BoltCarrier", "bolt", "M7 bolt carrier group", "",
         [L("g_m7_bolt", "bolt", "BoltCarrier")], 0.45,
         required=True, bufferMass=1,
         parents=[P("m7_bolt", BOLT_SEAT, True)]),
    part("RecoilSpring", "recoil_spring", "M7 recoil springs", "",
         [L("g_m7_recoil_spring", "recoil_spring", "Spring")], 0.05,
         required=True,
         parents=[P("m7_recoil_spring", SPRING_SEAT, True)]),
    part("ChargingHandle", "charging_handle", "M7 charging handle", "",
         [L("g_m7_charging_handle", "charging_handle", "ChargingHandle")], 0.04,
         required=True,
         parents=[P("m7_charging_handle", HANDLE_SEAT, True)]),
    part("TriggerGroup", "trigger_group", "M7 trigger group", "",
         [L("g_m7_trigger_group", "trigger_group"), L("g_m7_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
          L("g_m7_hammer", "hammer", "Hammer", HAMMER_PIVOT)], 0.1,
         required=True, burst=0,
         parents=[P("m7_trigger_group", TRIGGER_SEAT, True)]),
    part("Barrel_13", "barrel", "M7 13-inch barrel",
         "Heavy 330mm barrel for the high pressure of the 6.8mm cartridge. The gas block and the short-stroke piston sit on it under the "
         "handguard, and two screws at the front of the receiver hold it, so it can be changed in the field.",
         [L("g_m7_barrel", "barrel"), L("g_m7_gas_block", "gas_block")], 0.85,
         required=True, barrelLengthInches=13, gasDrive=1.1, gasSystem=True, muzzle=(round(at(74.5, 0)[0]), BORE),
         internalStats=dict(massPositionMeters=0.22),
         parents=[P("m7_barrel", BARREL_SEAT, True)],
         sockets=[S("m7_muzzle", MUZZLE_SEAT)]),
    part("Barrel_M8", "barrel", "M8 10.4-inch barrel",
         "Short 264mm barrel of the M8, the carbine made from this rifle for soldiers who found the first one too long and heavy. It is slimmer "
         "toward the muzzle, and the bullet leaves it a little slower. The gas block sits farther back, so it goes with the short handguard.",
         [L("g_m7_barrel_short", "barrel"), L("g_m7_gas_block_short", "gas_block")], 0.62, default=False,
         required=True, barrelLengthInches=10.4, gasDrive=1.14, gasSystem=True, muzzle=(round(at(74.5, 0)[0] - SHORT), BORE),
         internalStats=dict(massPositionMeters=0.18),
         parents=[P("m7_barrel", BARREL_SEAT, True)],
         sockets=[S("m7_muzzle", moved(MUZZLE_SEAT, -SHORT))]),
    part("Barrel_762_13", "barrel", "M7 13-inch barrel (7.62x51mm)",
         "Barrel with its gas block for 7.62mm cartridges, for those who have more of the old ammunition than of the new. The bolt and the magazine "
         "stay, since both cartridges share the same case head and length, but the muzzle needs a device bored for the wider bullet.",
         [L("g_m7_barrel", "barrel"), L("g_m7_gas_block", "gas_block")], 0.83, default=False,
         required=True, barrelLengthInches=13, gasDrive=1.1, gasSystem=True, muzzle=(round(at(74.5, 0)[0]), BORE),
         internalStats=dict(massPositionMeters=0.22, recoilImpulse=-0.4, muzzleRise=-0.3, rangeAdjustmentPercent=-4),
         extraXml=[nato(1.52)],
         parents=[P("m7_barrel", BARREL_SEAT, True)],
         sockets=[S("m7_muzzle_762", MUZZLE_SEAT)]),
    part("Barrel_762_16", "barrel", "M7 16-inch barrel (7.62x51mm)",
         "Long 406mm barrel with its gas block for 7.62mm cartridges. It gets more out of the older cartridge and steadies the rifle, but reaches "
         "well past the handguard and makes the muzzle heavy.",
         [L("g_m7_barrel_16", "barrel"), L("g_m7_gas_block", "gas_block")], 0.98, default=False,
         required=True, barrelLengthInches=16, gasDrive=1.08, gasSystem=True, muzzle=(round(at(74.5, 0)[0] + LONG), BORE),
         internalStats=dict(massPositionMeters=0.26, recoilImpulse=-0.4, muzzleRise=-0.3, rangeAdjustmentPercent=-4),
         extraXml=[nato(1.64)],
         parents=[P("m7_barrel", BARREL_SEAT, True)],
         sockets=[S("m7_muzzle_762", moved(MUZZLE_SEAT, LONG))]),
    part("Handguard", "handguard", "M7 M-LOK handguard",
         "Light aluminum handguard that does not touch the barrel. Slanted cuts keep it cool, a rail on top carries on from the receiver, and "
         "M-LOK slots run along the sides and the bottom.",
         [L("g_m7_handguard", "handguard")], 0.4,
         internalStats=dict(aimStability=0.5, massPositionMeters=0.2),
         parents=[P("m7_handguard", HANDGUARD_SEAT, True)],
         sockets=[S("picatinny_handguard_top", slot(RAIL_TOP, 1735.5), stepPixels=PITCH, minStep=-RAIL_TOP, maxStep=HANDGUARD_SLOTS - 1 - RAIL_TOP,
                    railTrack="hg_top", trackOriginStep=RAIL_TOP),
                  S("mlok_bottom", MLOK_SEAT)],
         extraXml=["<supportHand>1560~2000</supportHand>", "<supportHandHeight>205~357</supportHandHeight>",
                   "<freeFloatFront>%g</freeFloatFront>" % HANDGUARD_FRONT]),
    part("Handguard_M8", "handguard", "M8 M-LOK handguard",
         "Short handguard of the M8. Slanted cuts let the heat out behind, M-LOK slots line the sides, and the front end is stepped back so that the gas valve can be reached. It leaves the muzzle of the 10.4-inch barrel free.",
         [L("g_m7_handguard_short", "handguard")], 0.32, default=False,
         internalStats=dict(aimStability=0.3, massPositionMeters=0.17),
         parents=[P("m7_handguard", HANDGUARD_SEAT, True)],
         sockets=[S("picatinny_handguard_top", slot(RAIL_TOP - 1, 1735.5), stepPixels=PITCH, minStep=1 - RAIL_TOP, maxStep=HANDGUARD_SLOTS - 6 - RAIL_TOP,
                    railTrack="hg_top", trackOriginStep=RAIL_TOP - 1),
                  S("mlok_bottom", (1860, 350))],
         extraXml=["<supportHand>1560~1910</supportHand>", "<supportHandHeight>205~357</supportHandHeight>",
                   "<freeFloatFront>1954</freeFloatFront>"]),
    part("FlashHider", "muzzle", "M7 quick-detach flash hider",
         "Three-pronged flash hider with a tapered shoulder and lugs where a suppressor locks on.",
         [L("g_m7_muzzle", "muzzle")], 0.09,
         muzzle=MUZZLE, muzzleDevice=dict(flashSuppression=0.75, coneSpread=14, blastGainDb=1),
         shared=True, internalStats=dict(massPositionMeters=0.38),
         parents=[P("m7_muzzle", MUZZLE_SEAT, True)],
         sockets=[S("m7_suppressor", SUPPRESSOR_SEAT)]),
    part("FlashHider_762", "muzzle", "7.62mm quick-detach flash hider",
         "Three-pronged flash hider bored for 7.62mm bullets, with the same tapered shoulder and lugs as the 6.8mm one.",
         [L("g_m7_muzzle", "muzzle")], 0.09, default=False,
         muzzle=MUZZLE, muzzleDevice=dict(flashSuppression=0.75, coneSpread=14, blastGainDb=1),
         shared=True, internalStats=dict(massPositionMeters=0.38),
         parents=[P("m7_muzzle_762", MUZZLE_SEAT, True)],
         sockets=[S("m7_suppressor_762", SUPPRESSOR_SEAT)]),
    part("Suppressor", "suppressor", "6.8mm quick-detach suppressor",
         "Printed metal suppressor that locks over the flash hider with a steel collar. It leads the powder gas out at the front instead of back "
         "into the receiver, so the shooter breathes less of it. The rifle is issued with it, for its loud cartridge would give a squad away.",
         [L("g_m7_suppressor", "suppressor")], 0.66,
         muzzle=SUPPRESSOR_MUZZLE,
         muzzleDevice=dict(flashSuppression=0.95, coneSpread=8, blastGainDb=-26, baffled=True),
         shared=True, internalStats=dict(recoilImpulse=-0.6, muzzleRise=-0.7, aimSpeed=-2, momentOfInertia=0.015, lengthExtensionMeters=0.13,
                            massPositionMeters=0.46),
         parents=[P("m7_suppressor", SUPPRESSOR_SEAT, True)]),
    part("Suppressor_762", "suppressor", "7.62mm quick-detach suppressor",
         "The printed suppressor of the 6.8mm rifle with a wider bore for 7.62mm bullets. It locks over the matching flash hider with a steel collar "
         "and likewise leads the powder gas out at the front.",
         [L("g_m7_suppressor", "suppressor")], 0.65, default=False,
         muzzle=SUPPRESSOR_MUZZLE,
         muzzleDevice=dict(flashSuppression=0.95, coneSpread=8, blastGainDb=-25, baffled=True),
         shared=True, internalStats=dict(recoilImpulse=-0.6, muzzleRise=-0.7, aimSpeed=-2, momentOfInertia=0.015, lengthExtensionMeters=0.13,
                            massPositionMeters=0.46),
         parents=[P("m7_suppressor_762", SUPPRESSOR_SEAT, True)]),
    part("StockTube", "buffer_tube", "M7 folding stock tube",
         "Steel hinge on the rail at the back of the receiver, with a tube for sliding carbine stocks. The recoil springs lie above the bolt, so "
         "the tube is empty and the rifle can fire with the stock folded.",
         [L("g_m7_stock_tube", "stock_tube"), L("g_m7_stock_hinge", "stock_hinge")], 0.3,
         shared=True, internalStats=dict(massPositionMeters=-0.12),
         parents=[P("m7_stock_rail", STOCK_THREAD, True)],
         sockets=[S("ar15_stock_carbine", STOCK_SEAT, stepPixels=36, minStep=-5, maxStep=0, isStockTube=True)]),
    part("Magazine_25", "magazine", "M7 25-round magazine",
         "Polymer magazine for twenty-five 6.8mm cartridges, with steel feed lips and a grid of ribs down its sides. Cartridges of the same length "
         "as 7.62mm ones let it share the body of older rifles' magazines.",
         [L("g_m7_magazine_25", "magazine")], 0.2,
         required=True, capacity=25, magazineRound=corner(HEAD_X, STACK[0][1]),
         internalStats=dict(massPositionMeters=0.02),
         extraXml=[stack_xml(STACK)],
         parents=[P("m7_magwell", MAGWELL, True)]),
]
PARTS = fold(PARTS, "HDG_M7_", {
    "Receiver": (["BoltCarrier", "RecoilSpring", "ChargingHandle", "TriggerGroup"], dict(
        description="Aluminum receiver of the infantry's 6.8mm rifle, with a rail along its whole top. The rotating bolt, its two recoil springs "
                    "and the trigger group are fitted inside. The selector, the magazine catch and the bolt catch can be worked from either side, "
                    "and besides the charging handle at the rear there is another on the left.")),
})

# The AR-15 parts of the default rifle: file, its corner on the AR-15 canvas less the part's anchor, and seat here.
SCOPE_SEAT = slot(RAIL_FRONT)
AR15 = [("HDG_AR15_StockSlk", (207 - 430 - 72, 158 - 210), STOCK_SEAT, 9), ("HDG_AR15_ScopeTango6t", (634 - 1070, -38 - 135), SCOPE_SEAT, 1.5),
        ("HDG_AR15_ScopeMountSig", (927 - 1070, -9 - 135), SCOPE_SEAT, 19.6),
        ("HDG_AR15_GripSig", (629 - 700, 270 - 330), GRIP_SEAT, 15.5)]


def compose_icon(parts, canvas):
    """The item icon, at the scale GraphWeaponImage draws the gun (0.4 px per canvas px)."""
    img = Image.new("RGBA", (canvas[0], canvas[1] + 100), (0, 0, 0, 0))
    layers = [(LAYER[lay["role"]], os.path.join(TEX_DIR, mp["file"]), (mp["x"], mp["y"]))
              for q in PARTS if q.get("default", True) for lay in q["layers"] for mp in [parts[lay["key"]]]]
    layers += [(order, os.path.join(FULL, "AR15", name + ".png"), (seat[0] + off[0], seat[1] + off[1])) for name, off, seat, order in AR15]
    for _, path, (x, y) in sorted(layers, key=lambda t: t[0]):
        img.alpha_composite(Image.open(path).convert("RGBA"), (round(x), round(y) + 100))
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    k = 0.4 / cells
    gun = gun.resize((round(gun.width * k), round(gun.height * k)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M7_Assembled.png"), optimize=True)
    return cells


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER, generator="ArtSource/M7Vector/build_defs.py")
    cells = compose_icon(man["parts"], man["canvas_px"])
    drawn = {lay["key"] for q in PARTS for lay in q["layers"]}
    print("mass %.2f kg without AR-15 parts, icon drawn over %.2f cells, not drawn: %s" % (
        sum(q["massKg"] for q in PARTS if q.get("default", True)), cells, sorted(set(man["parts"]) - drawn) or "none"))


if __name__ == "__main__":
    main()
