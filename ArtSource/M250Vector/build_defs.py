"""Write the M250's graph part Defs, their Korean text and the item icon from
ArtSource/FullTextures/Weapons/ModularGraph/M250/manifest.json.

Points are the photo's, as extra_art.py measured them, moved by its DX. The muzzle devices are the M7's, whose folding
stock tube fits too; the pistol grip and the fire control sight are AR-15 parts and sit where the photo shows them.

Usage:
    python3 -P ArtSource/M250Vector/build_defs.py
"""
import json
import os
import sys
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from extra_art import BELT, BIPOD_PIVOT, BORE, DX, PITCH, SHORT, SIDE_RAIL, TOOTH_TOP, RISER_TOP  # noqa: E402

TEX = "Weapons/ModularGraph/M250/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M250")
DEFS = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")
KOREAN = os.path.join(REPO, "Languages", "Korean (한국어)", "DefInjected", "Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef")
RESEARCH = ["HelodHighAutomaticRifle"]

# Draw order, bottom first. The belt climbs on the far side, behind the bolt and the receiver; its rounds are drawn 0.15 under the
# links (5.35, over feed_tray 5.2), so both rounds and links show through the feed cover's side window. The wall inside the
# ejection port (6.2) lies over the lower belt and hides it. A fired case lies at 6.4 (frame chamberLayer).
# Parts of other guns keep their own layers: stock 9, pistol grip 15.5, muzzle devices 15.6 and 15.8, sights from 18.
LAYER = {
    "forearm_inner": 1.1, "feed_tray": 5.2, "links": 5.5, "pouch_100": 6, "pouch_50": 6, "receiver_inner": 6.2,
    "bolt": 6.5, "barrel_16": 6.6, "barrel_13": 6.6, "barrel_extension": 6.7, "gas_block": 6.8, "trigger": 7, "stock_tube": 8, "stock": 9, "stock_rail": 9.8, "receiver_upper": 9.9, "receiver_lower": 10, "dust_cover": 10.1,
    "selector": 10.2, "stock_plate": 10.3, "top_cover": 11, "cover_rail": 11.1, "cover_riser": 11.2, "handguard": 11.5, "side_rail": 11.6, "bipod_leg": 11.8, "bipod_mount": 12,
}


def at(x, y):
    return round(x + DX, 1), round(y, 1)


TRAVEL = 255                    # 10.6 cm: the bolt's face stops just behind the rim of the round in the belt
BREECH = at(1249, BORE)
BARREL_SEAT, COVER_SEAT, HANDGUARD_SEAT, POUCH_SEAT = at(1394, BORE), at(1063, 268), at(1287, 203), at(1117, 428)
BIPOD_SEAT, SIDE_SEAT = at(1744, 372), at(1624, 297)
TRIGGER_PIVOT = at(682, 478)
GRIP_SEAT, STOCK_SEAT = at(502, 501), at(283, 262)
STOCK_RAIL = at(440, 277.6)      # the M7's hinge holds a stock as high as the M250's own tube does
MUZZLE_SEAT, MUZZLE = at(2206.7, BORE), at(2226, BORE)
ROUND = (36.1, 224.8)           # canvas px of the art's 30x187 px box (2 px/mm); upright, turned 90 degrees
HEAD_X = BELT[0][0] - 86.5 + DX     # case heads in the belt; the links lie on the middle of the round


def corner(head_x, y):
    """Top left of the upright round picture whose case head lies at head_x once it is turned."""
    return round(head_x + ROUND[1] / 2 - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1)


STACK = ("<magazineStack><singleStack>true</singleStack><roundSize>%g,%g</roundSize><roundRotation>90</roundRotation><roundSourceRect>113,2,30,187</roundSourceRect>"
         "<rounds>%s</rounds></magazineStack>" % (*ROUND, "".join("<li>%.1f,%g,0</li>" % (HEAD_X + ROUND[1] / 2, y) for _, y in BELT)))


def rail(kind, first, start, lo, hi, y, track):
    """A rail socket at groove ``start`` of a rail whose groove 0 lies at ``first``, taking grooves lo to hi."""
    return S(kind, at(first + PITCH * start, y), stepPixels=PITCH, minStep=lo - start, maxStep=hi - start, railTrack=track, trackOriginStep=start)


LOW_Y, HIGH_Y = TOOTH_TOP + 4.5, RISER_TOP + 4.5        # the rail line of a clamp lies 5 px under the teeth's top
LOW, HIGH, FRONT, SIDE = 562.7, 794.4, 1314.1, SIDE_RAIL + 19       # groove 0 of the receiver, the raised rail, the forearm and its side


def nato(energy):
    """7.62x51mm: against 1806 J; velocity from a 20-inch barrel."""
    return "<cartridge><boreMm>7.82</boreMm><energy>%g</energy><velocityMs>830</velocityMs><bulletLengthMm>28.5</bulletLengthMm></cartridge>" % energy


def layer(name, motion=None, pivot=None, **kw):
    return L("g_m250_" + name, name, motion, pivot, **kw)


def part(name, slot, label, description, ko, layers, mass, **fields):
    return dict(defName="HDG_M250_" + name, slot=slot, label=label, description=description, ko=ko, massKg=mass, layers=layers, requiredResearch=RESEARCH, **fields)


def barrel(name, length, label, description, ko, art, mass, stats, socket="m7_muzzle", back=0, **fields):
    return part(name, "barrel", label, description, ko, [layer(art), layer("gas_block")], mass, required=True, barrelLengthInches=length, gasDrive=1, gasSystem=True,
                muzzle=(round(MUZZLE[0] - back, 1), BORE), internalStats=stats, parents=[P("m250_barrel", BARREL_SEAT, True)],
                sockets=[S(socket, (round(MUZZLE_SEAT[0] - back, 1), BORE))], **fields)


def pouch(count, mass, description, ko):
    return part("Pouch_%d" % count, "magazine", "%d-round M250 belt pouch" % count, description, ("M250 %d발 탄띠 주머니" % count, ko),
                [layer("pouch_%d" % count)], mass, required=True, capacity=count, magazineRound=corner(HEAD_X, BELT[0][1]),
                parents=[P("m250_magazine", POUCH_SEAT, True)], sockets=[S("m250_belt", POUCH_SEAT)])


PARTS = [
    part("Receiver", "receiver", "M250 receiver",
         "Aluminum receiver riveted along steel rails, in one piece with the lower half of the forearm. The barrel and the bolt slide back together against "
         "their own spring at every shot, which softens the kick of the 6.8mm cartridge. The bolt waits at the rear between bursts so that air passes through "
         "the barrel, and the charging handle on the left stays still while the gun fires.",
         ("M250 총몸", "강철 레일을 따라 리벳으로 이은 알루미늄 총몸으로, 총열덮개 아래쪽 절반과 한 덩어리입니다. 쏠 때마다 총열과 노리쇠가 함께 전용 용수철을 누르며 "
          "뒤로 밀려 6.8mm 탄약의 반동을 누그러뜨립니다. 점사 사이에는 노리쇠가 뒤에 걸려 있어 총열 속으로 바람이 통하고, 왼쪽의 장전 손잡이는 쏘는 동안 움직이지 않습니다."),
         [layer("receiver_inner"), layer("forearm_inner"), layer("feed_tray"), layer("bolt", "BoltCarrier"), layer("barrel_extension"), layer("trigger", "Trigger", TRIGGER_PIVOT), layer("stock_rail"),
          layer("receiver_upper"), layer("receiver_lower"), layer("dust_cover"), layer("selector")], 2.4,
         actsAs=["bolt", "trigger_group"], required=True, openBolt=True, bufferMass=1, burst=0, ejectionPort=at(1077, 322), chamberRound=corner(BREECH[0], BORE),
         internalStats=dict(massPositionMeters=0.03, momentOfInertia=0.012),
         # 6.8x51mm and 7.62x51mm cases have the same head, so one bolt serves both.
         extraXml=["<boltAlsoFitsMm><li>7.82</li></boltAlsoFitsMm>"],
         sockets=[S("m250_barrel", BARREL_SEAT), S("m250_top_cover", COVER_SEAT), S("m250_handguard", HANDGUARD_SEAT), S("m250_magazine", POUCH_SEAT),
                  S("m250_bipod", BIPOD_SEAT), S("m250_side_rail", SIDE_SEAT), S("ar15_grip_mount", GRIP_SEAT), S("m7_stock_rail", STOCK_RAIL)]),
    part("StockTube", "buffer_tube", "M250 stock tube",
         "Plate that closes the back of the receiver, clamped to the short upright rail there by two screws, with a tube for sliding stocks. The recoil springs lie inside the "
         "receiver, so the tube is empty.",
         ("M250 개머리판 튜브", "총몸 뒤쪽의 짧은 세로 레일에 나사 두 개로 조여 총몸 뒤를 막는 판과, 길이를 조절하는 개머리판을 끼우는 튜브입니다. 복좌 용수철이 총몸 안에 있어 튜브 속은 비어 있습니다."),
         [layer("stock_tube"), layer("stock_plate")], 0.25, internalStats=dict(massPositionMeters=-0.1), parents=[P("m7_stock_rail", STOCK_RAIL, True)],
         sockets=[S("ar15_stock_carbine", STOCK_SEAT, stepPixels=36, minStep=-5, maxStep=0, isStockTube=True)]),
    part("Stock", "stock", "M250 stock",
         "Tan polymer stock of the issued gun, which slides on its tube to fit body armor. A thick ribbed rubber pad spreads the push of long bursts over the shoulder, and a "
         "sling passes through the slot in the toe.",
         ("M250 개머리판", "보급형 총에 달리는 황갈색 폴리머 개머리판으로, 튜브 위에서 밀어 방탄복에 맞게 길이를 조절합니다. 골이 진 두꺼운 고무판이 긴 연사의 반동을 어깨에 고르게 나누고, "
          "아래쪽 구멍으로 멜빵을 꿸 수 있습니다."),
         [layer("stock")], 0.27, parents=[P("ar15_stock_carbine", STOCK_SEAT, True)], internalStats=dict(aimSpeed=2.8, momentOfInertia=0.002, massPositionMeters=-0.12),
         extraXml=["<stockSupport>%g,%g</stockSupport>" % at(163, 417),
                   "<stock><adjustable>true</adjustable><retractedOffset>0</retractedOffset><extendedOffset>-5</extendedOffset><retractedSupport>0.87</retractedSupport>"
                   "<extendedSupport>0.95</extendedSupport><retractedLengthMeters>0.18</retractedLengthMeters><extendedLengthMeters>0.26</extendedLengthMeters></stock>"]),
    part("TopCover", "top_cover", "M250 feed cover with raised rail",
         "Feed cover hinged along its right edge, so that it swings aside and not up into the sight. A raised rail bridges it and the back of the receiver and brings the "
         "sight to eye height. The window in the side shows whether a belt lies in the feed tray.",
         ("M250 높임 레일 급탄 덮개", "오른쪽 모서리의 경첩으로 옆으로 열려, 위에 얹은 조준경에 걸리지 않는 급탄 덮개입니다. 총몸 뒤쪽까지 걸친 높은 레일이 조준경을 눈높이에 맞춥니다. "
          "옆면의 창으로 급탄판에 탄띠가 걸려 있는지 볼 수 있습니다."),
         [layer("top_cover"), layer("cover_riser")], 0.62, required=True, parents=[P("m250_top_cover", COVER_SEAT, True)],
         sockets=[rail("picatinny_receiver_front", HIGH, 9, -1, 11, HIGH_Y, "riser_top"), rail("picatinny_receiver_rear", HIGH, 1, -1, 11, HIGH_Y, "riser_top")]),
    part("TopCover_Low", "top_cover", "M250 low-rail feed cover",
         "Feed cover as the maker first offered it, with a rail level with the receiver's. A sight sits lower over the barrel, and one that needs little room leaves the "
         "receiver's rail free for folding sights.",
         ("M250 낮은 레일 급탄 덮개", "제조사가 처음 내놓은 형태의 급탄 덮개로, 윗면 레일의 높이가 총몸 레일과 같습니다. 조준경이 총열에 더 가까이 놓이고, 짧은 조준경을 쓰면 "
          "총몸 레일이 비어 접이식 가늠자를 달 수 있습니다."),
         [layer("top_cover"), layer("cover_rail")], 0.5, default=False, required=True, parents=[P("m250_top_cover", COVER_SEAT, True)], internalStats=dict(aimSpeed=0.3),
         sockets=[rail("picatinny_receiver_front", LOW, 25, 15, 27, LOW_Y, "m250_top"), rail("picatinny_receiver_rear", LOW, 2, 0, 13, LOW_Y, "m250_top")]),
    barrel("Barrel_16", 16, "M250 16-inch barrel",
           "Heavy 406mm barrel with its gas block and a ring-shaped regulator at the front. It is fixed in the receiver, unlike the barrels of older machine guns, so a gunner "
           "lets it cool and fires in short bursts.",
           ("M250 16인치 총열", "가스 블록과 고리 모양 가스 조절기가 달린 406mm 중총열입니다. 예전 기관총과 달리 총몸에 고정되어 있어, 사수는 짧게 끊어 쏘며 식을 틈을 줍니다."),
           "barrel_16", 1.55, dict(massPositionMeters=0.28, momentOfInertia=0.012)),
    barrel("Barrel_13", 13, "M250A1 13-inch barrel",
           "Slim 330mm barrel of the M250A1, made after gunners asked for a gun that is easier to carry through doors and vehicles. It gives up some speed and heats sooner.",
           ("M250A1 13인치 총열", "가늘고 짧은 330mm M250A1용 총열입니다. 문이나 차량을 드나들기 쉬운 총을 바란 사수들의 의견으로 만들었습니다. 탄이 조금 느려지고 더 빨리 달아오릅니다."),
           "barrel_13", 1.05, dict(massPositionMeters=0.22, momentOfInertia=0.006), back=SHORT, default=False),
    barrel("Barrel_762_16", 16, "M250 16-inch barrel (7.62x51mm)",
           "Barrel with its gas block for 7.62mm cartridges. The bolt and the feed tray stay, since both cartridges share the same case head and length, but the muzzle needs "
           "a device bored for the wider bullet.",
           ("M250 16인치 총열 (7.62x51mm)", "7.62mm 탄약용 총열과 가스 블록입니다. 두 탄약은 탄피 바닥과 길이가 같아 노리쇠와 급탄판은 그대로 쓰지만, 총구에는 더 굵은 탄자에 맞춰 "
            "뚫은 장치를 달아야 합니다."),
           "barrel_16", 1.52, dict(massPositionMeters=0.28, momentOfInertia=0.012, recoilImpulse=-0.4, muzzleRise=-0.3, rangeAdjustmentPercent=-4), socket="m7_muzzle_762",
           default=False, extraXml=[nato(1.64)]),
    part("Handguard", "handguard", "M250 forearm cover",
         "Upper half of the forearm, screwed to the receiver above the barrel. Slanted windows let the heat rise away, and the rail on top lines up with the receiver's.",
         ("M250 총열덮개 윗판", "총열 위로 총몸에 나사로 고정하는 총열덮개 위쪽 절반입니다. 비스듬한 창으로 열이 빠져나가고, 윗면 레일은 총몸 레일과 높이가 같습니다."),
         [layer("handguard")], 0.25, internalStats=dict(aimStability=0.8, massPositionMeters=0.24), parents=[P("m250_handguard", HANDGUARD_SEAT, True)],
         sockets=[rail("picatinny_handguard_top", FRONT, 4, 0, 11, LOW_Y, "hg_top")],
         extraXml=["<supportHand>%d~%d</supportHand>" % (1240 + DX, 1690 + DX), "<supportHandHeight>196~428</supportHandHeight>"]),
    part("SideRail", "side_rail", "M250 side rail section",
         "Aluminum MIL-STD-1913 rail section screwed into the M-LOK slots on the side of the forearm, for a light or an aiming laser.",
         ("M250 측면 레일", "총열덮개 옆면의 M-LOK 홈에 나사로 고정하는 알루미늄 MIL-STD-1913 레일입니다. 조명이나 조준 레이저를 답니다."),
         [layer("side_rail")], 0.05, default=False, parents=[P("m250_side_rail", SIDE_SEAT, True)],
         sockets=[rail("picatinny_handguard_side", SIDE, 3, 0, 6, 297, "hg_side")]),
    part("BipodMount", "bipod_mount", "M250 bipod mount",
         "Steel collar around the gas tube, just ahead of the forearm, with an arm that holds the axle of the bipod's legs. It stays on the gun when the legs are taken off.",
         ("M250 양각대 연결부", "총열덮개 바로 앞에서 가스관을 감싸는 강철 고리로, 양각대 다리의 축을 잡는 팔이 달려 있습니다. 다리를 떼어 내도 총에 그대로 남습니다."),
         [layer("bipod_mount")], 0.13, required=True, internalStats=dict(massPositionMeters=0.3), parents=[P("m250_bipod", BIPOD_SEAT, True)],
         sockets=[S("m250_bipod_legs", at(*BIPOD_PIVOT))]),
    part("Bipod", "bipod", "M250 bipod legs",
         "Pair of tan aluminum legs with steel feet, hung from the axle of the mount. They fold back along the forearm, and a collar on each one locks its sliding lower half.",
         ("M250 양각대 다리", "연결부의 축에 거는 황갈색 알루미늄 다리 한 쌍으로, 끝에 강철 발이 달려 있습니다. 총열덮개를 따라 뒤로 접히고, 다리마다 달린 고리가 밀어 넣는 아래쪽 절반을 고정합니다."),
         [layer("bipod_leg", "BipodLeg", at(*BIPOD_PIVOT), swing=-90)], 0.32,
         internalStats=dict(massPositionMeters=0.26), parents=[P("m250_bipod_legs", at(*BIPOD_PIVOT), True)], extraXml=["<gripKind>Bipod</gripKind>"]),
    pouch(100, 0.40,
          "Tall padded cloth case for one hundred linked 6.8mm cartridges, bolted to a black steel plate that hangs from a latch under the receiver. Stiff walls keep the belt in even folds, and it does not rattle as a metal box does.",
          "링크로 이은 6.8mm 탄약 백 발이 들어가는 높은 천 주머니입니다. 총몸 아래 걸쇠에 거는 검은 강철판에 볼트로 고정되어 있습니다. 속을 덧댄 단단한 벽이 접힌 탄띠를 가지런히 잡아 주고, 금속 상자처럼 달그락거리지 않습니다."),
    dict(pouch(50, 0.20,
               "Low padded cloth case for fifty linked 6.8mm cartridges. It keeps the gun light on patrol and clears the ground when the gunner lies flat.",
               "링크로 이은 6.8mm 탄약 쉰 발이 들어가는 낮은 천 주머니입니다. 정찰할 때 총이 가볍고, 엎드려 쏠 때 땅에 닿지 않습니다."), default=False),
    part("Belt", "belt", "M250 link belt",
         "Disintegrating belt of black steel M13 links climbing from the pouch into the side-loading feed tray. The side window in the feed cover shows the linked cartridges seated in the tray.",
         ("M250 탄띠", "탄띠 주머니에서 측면 급탄구로 올라가는 분리형 강철 링크 탄띠입니다. 급탄 덮개 옆면 창으로 급탄판에 물린 탄띠와 탄약이 보입니다."),
         [layer("links")], 0.25, required=True, capacity=100, extraXml=[STACK],
         parents=[P("m250_belt", POUCH_SEAT, True)]),
]


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=os.path.join(DEFS, "GraphParts_M250.xml"), tex=TEX, family="M250", layer_order=LAYER, generator="ArtSource/M250Vector/build_defs.py")
    rows = "".join("  <{0}.label>{1}</{0}.label>\n  <{0}.description>{2}</{0}.description>\n".format(p["defName"], *map(escape, p["ko"])) for p in PARTS)
    with open(os.path.join(KOREAN, "GraphParts_M250.xml"), "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n<LanguageData>\n' + rows + "</LanguageData>\n")
    if os.path.exists(os.path.join(DEFS, "GraphWeapons_M250.xml")):
        icon()
    drawn = {lay["key"] for q in PARTS for lay in q["layers"]}
    print("mass %.2f kg without the parts of other guns, not drawn: %s" % (sum(q["massKg"] for q in PARTS if q.get("default", True)), sorted(set(man["parts"]) - drawn) or "none"))


def icon():
    """The item icon: the frame's default parts, assembled as in game, at the scale GraphWeaponImage draws the gun (0.4 px per canvas px)."""
    from PIL import Image
    import render_preview as rp
    defs, frames = rp.load_defs()
    parts = [rp.Part(defs[li.text]) for li in frames["HDG_Frame_M250"].findall("defaultParts/li")]
    rp.solve(parts)
    line, rp.outline = rp.outline, lambda alpha, radius: alpha * 0.0       # the game draws the outline itself
    gun = rp.render(parts)
    rp.outline = line
    gun = gun.crop(gun.getbbox())
    k = 0.4 / max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    gun = gun.resize((round(gun.width * k), round(gun.height * k)), Image.LANCZOS)
    out = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    out.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    out.save(os.path.join(TEX_DIR, "HDG_M250_Assembled.png"), optimize=True)


if __name__ == "__main__":
    main()
