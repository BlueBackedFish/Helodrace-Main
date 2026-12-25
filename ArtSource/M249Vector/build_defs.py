"""Write the M249's graph part Defs, their Korean text and the item icon from
ArtSource/FullTextures/Weapons/ModularGraph/M249/manifest.json.

Image offsets and sizes come from the drawing (m249.svg, made by wog_auto.py build from wog_map.json). Points were
measured on the model (make_map.py: X, Y turn gun centimetres into canvas pixels).

Usage:
    python -P ArtSource/M249Vector/build_defs.py
"""
import json
import os
import sys
from xml.sax.saxutils import escape

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, fold, write_parts_xml  # noqa: E402
from make_map import (E3_MUZZLE, HG_F0, HG_F1, HG_SLOTS, PX, RAIL_F0, RAIL_SLOTS, RAIL_TOP, SIGHT_BACK, STEP,  # noqa: E402
                      STOCK_STEP, STOCK_STEPS, TOOTH, X, Y)

TEX = "Weapons/ModularGraph/M249/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M249")
KOREAN = os.path.join(REPO, "Languages", "Korean (한국어)", "DefInjected", "Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef")
G = "g_m249_"

# Draw order, bottom first. The belt climbs on the far side, behind the box, the tray and the receiver; its rounds are drawn
# 0.15 under the links (GraphMagazineStackUtility). A fired case is drawn at 9 (GraphWeapons_M249.xml), behind the receiver.
LAYER = {
    "receiver_inner": 1, "heat_shield_inner": 1.2, "barrel": 3, "barrel_e3": 3, "bolt": 4, "buffer": 4.2, "spring": 4.3, "gas_system": 4.5,
    "muzzle_e2": 5, "muzzle_e3": 5, "links": 5.5, "port_inner": 5.9, "magazine": 6, "feed_tray": 7, "backplate": 7.1, "stock_rods": 7.2, "stock_buffer": 7.3,
    "stock_block": 7.5, "stock_e2": 7.5, "stock_e3": 7.6, "trigger": 8, "trigger_group_inner": 8.1, "trigger_group": 8.5, "receiver": 10,
    "gas_block": 11, "top_cover": 11.1, "rear_sight": 11.2, "cover_rail": 11.5, "heat_shield": 11.6, "bipod_inner": 11.9, "bipod": 12, "handguard_e2": 13,
    "handguard_e3": 13, "carry_handle": 13.5, "charging_handle": 14,
}

BORE = 256
TRAVEL = 255                        # 10.6 cm: from the sear nose back to the operating rod's notch, as measured on the model
p2 = lambda f, u: (round(X(f), 1), round(Y(u), 1))
CHAMBER = p2(8.0, 29.7)
HINGE = p2(6.2, 32.7)               # the pin the top cover and the feed tray turn on
STOCK_SEAT, TRIGGER_SEAT, TRIGGER_PIVOT = p2(-20.0, 27.5), p2(-8.0, 25.3), p2(-6.15, 23.85)
HANDGUARD_SEAT, BIPOD_SEAT, GAS_SEAT, BOX_SEAT = p2(8.1, 27.0), p2(26.5, 26.0), p2(24.0, 27.0), p2(2.05, 25.3)
MUZZLE_E2, MUZZLE_E3 = p2(53.5, 29.7), p2(E3_MUZZLE, 29.7)
FIRING_HAND = (920, 520)

# 5.56 mm round art, drawn 142 x 24 px, tip forward. Centres of the visible rounds, from the tray down into the box.
ROUND = (142, 24)
BELT_F = 2.05
BELT_U = [31.0, 31.7, 30.8, 29.85, 28.9, 28.05, 27.2, 26.1, 24.95, 23.8, 22.6, 21.4]
FIRST = (round(X(BELT_F) - ROUND[0] / 2, 1), round(Y(BELT_U[0]) - ROUND[1] / 2, 1))
STACK = ("<magazineStack><singleStack>true</singleStack><roundSize>142,24</roundSize><rounds>%s</rounds></magazineStack>"
         % "".join("<li>%.1f,%.1f,0</li>" % p2(BELT_F, u) for u in BELT_U))

MID, HIGH = ["HelodMidAutomaticRifle"], ["HelodHighAutomaticRifle"]
layer = lambda name, motion=None, pivot=None, **kw: L(G + name, name, motion, pivot, **kw)
slot_x = lambda f0, k: round(X(f0 + STEP * k + (TOOTH + STEP) / 2), 1)      # middle of the k-th slot of a rail that starts at f0


def rail(kind, f0, count, k, y, track):
    return S(kind, (slot_x(f0, k), y), stepPixels=24, minStep=-k, maxStep=count - 1 - k, railTrack=track, trackOriginStep=k)


PARTS = [
    dict(
        defName="HDG_M249_Receiver", slot="receiver", required=True, massKg=1.65, requiredResearch=MID,
        label="M249 receiver",
        description="Receiver of folded sheet steel, riveted and welded around a steel trunnion. The bolt group runs on rails welded inside it, and spent cases drop out of a covered port low on the right side.",
        ko=("M249 총몸", "강판을 접어 강철 약실 받침에 리벳과 용접으로 이어 붙인 총몸입니다. 안쪽에 용접한 레일 위로 노리쇠 뭉치가 오가고, 탄피는 오른쪽 아래의 덮개 달린 구멍으로 빠집니다."),
        layers=[layer("receiver_inner"), layer("port_inner"), layer("receiver")],
        sockets=[S("m249_barrel", CHAMBER), S("m249_bolt", p2(0, 29.7)), S("m249_buffer", p2(-16, 28.2)), S("m249_charging_handle", p2(3.5, 29.6)),
                 S("m249_trigger_group", TRIGGER_SEAT), S("m249_feed_tray", HINGE), S("m249_top_cover", HINGE), S("m249_gas_system", GAS_SEAT),
                 S("m249_handguard", HANDGUARD_SEAT), S("m249_stock", STOCK_SEAT), S("m249_bipod", BIPOD_SEAT), S("m249_magazine", BOX_SEAT)],
        ejectionPort=p2(2.2, 27.5), chamberRound=(round(X(8.0), 1), BORE - 12),
    ),
    dict(
        defName="HDG_M249_FeedTray", slot="feed_tray", required=True, massKg=0.2, requiredResearch=MID,
        label="M249 feed tray",
        description="Steel tray the belt lies on, hinged on the same pin as the top cover. A slot through its middle lets the bolt push each round down out of its link.",
        ko=("M249 급탄판", "탄띠를 얹는 강철 판으로, 급탄 덮개와 같은 핀에 달려 있습니다. 가운데로 난 홈을 지나는 노리쇠가 탄을 링크에서 밀어 내립니다."),
        layers=[layer("feed_tray")], parents=[P("m249_feed_tray", HINGE, True)],
    ),
    dict(
        defName="HDG_M249_TopCover_E2", slot="top_cover", required=True, massKg=0.55, requiredResearch=MID,
        label="M249 E2 feed cover",
        description="Stamped steel cover, latched at the rear and hinged at the front. A curved lever inside swings with the bolt and pulls the belt across one round at a time. The rear sight sits on top.",
        ko=("M249 E2 급탄 덮개", "뒤쪽 걸쇠로 잠기고 앞쪽 경첩으로 열리는 강판 덮개입니다. 안쪽의 굽은 레버가 노리쇠를 따라 흔들리며 탄띠를 한 발씩 끌어옵니다. 위에는 가늠자가 붙어 있습니다."),
        layers=[layer("top_cover"), layer("rear_sight")], parents=[P("m249_top_cover", HINGE, True)], sight="IronRear",
    ),
    dict(
        defName="HDG_M249_TopCover_E3", slot="top_cover", required=True, massKg=0.7, requiredResearch=HIGH,
        label="M249 E3 railed feed cover",
        description="Feed cover with a full-length MIL-STD-1913 rail along its top. The rear sight is moved back to make room for an optic, which swings up with the cover when the gun is loaded.",
        ko=("M249 E3 레일 급탄 덮개", "윗면 전체에 MIL-STD-1913 레일을 얹은 급탄 덮개입니다. 조준경 자리를 내려고 가늠자를 뒤로 물렸으며, 탄띠를 걸 때는 조준경도 덮개와 함께 들립니다."),
        layers=[layer("top_cover"), layer("rear_sight", offsetAdjust=(round(SIGHT_BACK * PX, 1), 0)), layer("cover_rail")],
        parents=[P("m249_top_cover", HINGE, True)], sight="IronRear",
        sockets=[rail("picatinny_receiver_front", RAIL_F0, RAIL_SLOTS, 12, round(Y(RAIL_TOP) + 5, 1), "m249_cover"),
                 rail("picatinny_receiver_rear", RAIL_F0, RAIL_SLOTS, 3, round(Y(RAIL_TOP) + 5, 1), "m249_cover")],
        internalStats=dict(aimSpeed=-0.3),
    ),
    dict(
        defName="HDG_M249_Bolt", slot="bolt", required=True, massKg=0.95, openBolt=True, requiredResearch=MID,
        label="M249 bolt and operating rod",
        description="Rotating bolt in a carrier pinned to the operating rod, with the gas piston at its front end. The group waits at the rear on the sear, so air can flow through the barrel between bursts.",
        ko=("M249 노리쇠와 작동봉", "회전 노리쇠를 품은 운반체에 작동봉을 핀으로 이은 뭉치로, 작동봉 앞 끝은 가스 피스톤입니다. 쏘지 않을 때는 뒤쪽 시어에 걸려 있어 점사 사이에 총열 속으로 바람이 통합니다."),
        layers=[layer("bolt", "BoltCarrier")], parents=[P("m249_bolt", p2(0, 29.7), True)],
    ),
    dict(
        defName="HDG_M249_Buffer", slot="buffer", required=True, massKg=0.3, bufferMass=1.0, requiredResearch=MID,
        label="M249 main spring and buffer",
        description="Operating spring on its guide rod, seated against a buffer at the back of the receiver.",
        ko=("M249 복좌용수철과 완충기", "안내봉에 끼운 복좌용수철로, 총몸 뒤쪽의 완충기에 기대어 있습니다."),
        layers=[layer("buffer"), layer("spring", "Spring")], parents=[P("m249_buffer", p2(-16, 28.2), True)],
    ),
    dict(
        defName="HDG_M249_ChargingHandle", slot="charging_handle", required=True, massKg=0.08, requiredResearch=MID,
        label="M249 charging handle",
        description="Handle sliding in a slot on the right of the receiver. It draws the bolt back to the sear and is pushed forward again by hand; it stays still while the gun fires.",
        ko=("M249 장전손잡이", "총몸 오른쪽 홈을 따라 움직이는 손잡이입니다. 노리쇠를 시어에 걸릴 때까지 당긴 뒤 손으로 다시 앞으로 밀어 두며, 쏘는 동안에는 움직이지 않습니다."),
        layers=[layer("charging_handle", "ChargingHandle")], parents=[P("m249_charging_handle", p2(3.5, 29.6), True)],
    ),
    dict(
        defName="HDG_M249_TriggerGroup", slot="trigger_group", actsAs=["pistol_grip"], required=True, massKg=0.45, burst=0, requiredResearch=MID,
        label="M249 trigger group",
        description="Trigger housing with a ribbed pistol grip and a cross-bolt safety, held in the receiver by a single pin. It has no single-shot setting.",
        ko=("M249 방아쇠 뭉치", "골이 진 권총손잡이와 누름식 안전장치가 달린 방아쇠 뭉치입니다. 핀 하나로 총몸에 고정하며 단발 조정간은 없습니다."),
        layers=[layer("trigger", "Trigger", TRIGGER_PIVOT), layer("trigger_group_inner"), layer("trigger_group")],
        parents=[P("m249_trigger_group", TRIGGER_SEAT, True)], firingHand=FIRING_HAND,
    ),
    dict(
        defName="HDG_M249_GasSystem", slot="gas_system", required=True, massKg=0.35, gasSystem=True, gasDrive=1.0, requiredResearch=MID,
        label="M249 gas cylinder",
        description="Steel tube under the barrel that guides the gas piston. The bipod hangs from its front end.",
        ko=("M249 가스 실린더", "총열 아래에서 가스 피스톤을 감싸 이끄는 강철 관입니다. 앞쪽 끝에 양각대가 매달립니다."),
        layers=[layer("gas_system")], parents=[P("m249_gas_system", GAS_SEAT, True)],
    ),
    dict(
        defName="HDG_M249_Barrel_E2", slot="barrel", required=True, massKg=1.75, barrelLengthInches=18.3, requiredResearch=MID,
        label="M249 E2 18-inch barrel",
        description="Heavy chrome-lined 18-inch barrel with the gas block, the front sight and a folding handle. The handle lets a gunner twist a hot barrel out and lock a cool one in without gloves.",
        ko=("M249 E2 18인치 총열", "가스 블록과 가늠쇠, 접이식 손잡이가 달린 18인치 크롬 도금 중총열입니다. 달아오른 총열도 손잡이를 잡고 비틀어 빼면 장갑 없이 식은 총열로 바꿀 수 있습니다."),
        layers=[layer("barrel"), layer("gas_block"), layer("carry_handle")], parents=[P("m249_barrel", CHAMBER, True)],
        sockets=[S("m249_muzzle", MUZZLE_E2)], muzzle=MUZZLE_E2, sight="IronFront",
        internalStats=dict(mechanicalPrecision=2.0, aimSpeed=-1.5, momentOfInertia=0.016, massPositionMeters=0.24, lengthExtensionMeters=0.465),
    ),
    dict(
        defName="HDG_M249_Barrel_E3", slot="barrel", required=True, massKg=1.45, barrelLengthInches=13.7, requiredResearch=HIGH,
        label="M249 E3 14-inch barrel",
        description="Short barrel of just under 14 inches for paratroopers and for fighting inside buildings. It handles faster and flashes brighter, and the bullets leave it slower.",
        ko=("M249 E3 14인치 총열", "공수부대와 실내 전투를 위해 14인치가 조금 안 되게 줄인 총열입니다. 총을 돌리기는 쉬워지지만 화염이 커지고 탄속은 떨어집니다."),
        layers=[layer("barrel_e3"), layer("gas_block"), layer("carry_handle")], parents=[P("m249_barrel", CHAMBER, True)],
        sockets=[S("m249_muzzle", MUZZLE_E3)], muzzle=MUZZLE_E3, sight="IronFront",
        internalStats=dict(mechanicalPrecision=0.5, aimSpeed=0.8, momentOfInertia=0.008, massPositionMeters=0.18, lengthExtensionMeters=0.349),
    ),
    dict(
        defName="HDG_M249_Muzzle_E2", slot="muzzle", massKg=0.06, requiredResearch=MID,
        label="M249 E2 flash hider",
        description="Slotted birdcage flash hider, closed underneath to keep dust down when firing prone.",
        ko=("M249 E2 소염기", "홈을 낸 새장형 소염기입니다. 엎드려 쏠 때 흙먼지가 덜 일도록 아래쪽은 막혀 있습니다."),
        layers=[layer("muzzle_e2")], parents=[P("m249_muzzle", MUZZLE_E2, True)], muzzle=(2596, BORE),
        muzzleDevice=dict(flashSuppression=0.62, coneSpread=7, blastGainDb=-0.5, jets=[(78, 0.55), (60, 0.3)]),
        internalStats=dict(recoilImpulse=-0.8, muzzleRise=-1.2, aimSpeed=-0.3, lengthExtensionMeters=0.032, massPositionMeters=0.48),
    ),
    dict(
        defName="HDG_M249_Muzzle_E3", slot="muzzle", massKg=0.08, requiredResearch=HIGH,
        label="M249 E3 flash hider",
        description="Longer flash hider with slots all round, made for the brighter flash of the short barrel.",
        ko=("M249 E3 소염기", "사방에 홈을 낸 긴 소염기입니다. 짧은 총열에서 커지는 화염에 맞춰 만들었습니다."),
        layers=[layer("muzzle_e3")], parents=[P("m249_muzzle", MUZZLE_E3, True)], muzzle=(round(X(46.2), 1), BORE),
        muzzleDevice=dict(flashSuppression=0.66, coneSpread=8, blastGainDb=-0.5, jets=[(72, 0.45), (-72, 0.45)]),
        internalStats=dict(recoilImpulse=-0.6, muzzleRise=-0.6, aimSpeed=-0.3, lengthExtensionMeters=0.043, massPositionMeters=0.4),
    ),
    dict(
        defName="HDG_M249_Handguard_E2", slot="handguard", massKg=0.35, requiredResearch=MID,
        label="M249 E2 handguard",
        description="Deep polymer handguard that also holds the cleaning kit, with a vented steel heat shield over the barrel.",
        ko=("M249 E2 총열덮개", "안에 손질 도구를 넣어 두는 깊은 폴리머 총열덮개입니다. 총열 위에는 구멍 뚫린 강철 방열판을 덮습니다."),
        layers=[layer("heat_shield_inner"), layer("heat_shield"), layer("handguard_e2")], parents=[P("m249_handguard", HANDGUARD_SEAT, True)],
        internalStats=dict(aimStability=1.0),
        extraXml=["<supportHand>1450~1770</supportHand>", "<supportHandHeight>245~440</supportHandHeight>", "<handSurface>Smooth</handSurface>"],
    ),
    dict(
        defName="HDG_M249_Handguard_E3", slot="handguard", massKg=0.45, requiredResearch=HIGH,
        label="M249 E3 railed handguard",
        description="Shallow handguard with MIL-STD-1913 rails on the sides and underneath for a grip, a light or a laser.",
        ko=("M249 E3 레일 총열덮개", "옆면과 아랫면에 MIL-STD-1913 레일을 붙인 얕은 총열덮개입니다. 손잡이나 조명, 레이저를 물릴 수 있습니다."),
        layers=[layer("handguard_e3")], parents=[P("m249_handguard", HANDGUARD_SEAT, True)],
        sockets=[rail("picatinny_handguard_side", HG_F0, HG_SLOTS, 8, round(Y(26.0), 1), "hg_side"),
                 rail("picatinny_handguard_bottom", HG_F0, HG_SLOTS - 1, 8, round(Y(22.95) - 11, 1), "hg_bottom")],
        internalStats=dict(aimSpeed=0.3, aimStability=0.6),
        extraXml=["<supportHand>%d~%d</supportHand>" % (X(HG_F0) + 8, X(HG_F1) - 8), "<supportHandHeight>280~415</supportHandHeight>",
                  "<handSurface>Picatinny</handSurface>"],
    ),
    dict(
        defName="HDG_M249_Stock_E2", slot="stock", massKg=0.65, requiredResearch=MID,
        label="M249 E2 fixed stock",
        description="Fixed polymer stock with a curved toe the free hand can hook while the bipod carries the front. A plate at its front end closes the receiver.",
        ko=("M249 E2 고정식 개머리판", "양각대를 받치고 쏠 때 남는 손으로 아래쪽 굽은 턱을 잡을 수 있는 고정식 폴리머 개머리판입니다. 앞쪽 끝의 판이 총몸 뒤를 막습니다."),
        layers=[layer("backplate"), layer("stock_e2")], parents=[P("m249_stock", STOCK_SEAT, True)],
        stock=dict(adjustable=False, retractedSupport=0.95, extendedSupport=0.95, retractedLengthMeters=0.28, extendedLengthMeters=0.28),
        internalStats=dict(aimStability=1.0, momentOfInertia=0.006, massPositionMeters=-0.2),
        extraXml=["<stockSupport>%g,%g</stockSupport>" % p2(-36.0, 18.8)],
    ),
    dict(
        defName="HDG_M249_StockAdapter_E3", slot="stock_adapter", massKg=0.4, requiredResearch=HIGH,
        label="M249 E3 stock housing",
        description="Receiver end plate with two guide channels for the sliding stock and a hydraulic buffer between them.",
        ko=("M249 E3 개머리판 받침", "신축식 개머리판의 봉이 지나는 통로 두 개와 그 사이의 유압 완충기를 갖춘 총몸 뒤판입니다."),
        layers=[layer("backplate"), layer("stock_buffer"), layer("stock_block")], parents=[P("m249_stock", STOCK_SEAT, True)],
        sockets=[S("m249_stock_rods", p2(-26.0, 27.5), stepPixels=STOCK_STEP, minStep=0, maxStep=STOCK_STEPS, isStockTube=True)],
        internalStats=dict(massPositionMeters=-0.1),
    ),
    dict(
        defName="HDG_M249_Stock_E3", slot="stock", massKg=0.35, requiredResearch=HIGH,
        label="M249 E3 collapsible stock",
        description="Butt plate on two steel rods that locks in five positions. Pushed in, it shortens the gun by about 12 centimetres for vehicles and doorways.",
        ko=("M249 E3 신축식 개머리판", "강철 봉 두 개에 어깨받이를 달아 다섯 단계로 고정하는 개머리판입니다. 끝까지 밀어 넣으면 총이 12cm쯤 짧아져 차량이나 문간에서 다루기 쉽습니다."),
        layers=[layer("stock_rods"), layer("stock_e3")], parents=[P("m249_stock_rods", p2(-26.0, 27.5), True)],
        stock=dict(adjustable=True, retractedOffset=STOCK_STEPS, extendedOffset=0, retractedSupport=0.6, extendedSupport=0.88,
                   retractedLengthMeters=0.12, extendedLengthMeters=0.24),
        internalStats=dict(aimSpeed=1.5, momentOfInertia=0.004, massPositionMeters=-0.18),
        extraXml=["<stockSupport>%g,%g</stockSupport>" % p2(-41.5, 22.8)],
    ),
    dict(
        defName="HDG_M249_Bipod", slot="bipod", massKg=0.5, requiredResearch=MID,
        label="M249 bipod",
        description="Folding bipod with telescoping steel legs, hung from the gas cylinder.",
        ko=("M249 양각대", "다리 길이를 조절하는 접이식 강철 양각대입니다. 가스 실린더에 매달려 있습니다."),
        layers=[layer("bipod_inner"), layer("bipod")], parents=[P("m249_bipod", BIPOD_SEAT, True)], extraXml=["<gripKind>Bipod</gripKind>"],
    ),
    dict(
        defName="HDG_M249_Magazine_200", slot="magazine", massKg=0.35, capacity=200, requiredResearch=MID,
        label="200-round M249 belt box",
        description="Green plastic box that clips under the receiver and holds 200 linked 5.56 mm rounds. A lid at the top lets the end of the belt out.",
        ko=("M249 200발 탄띠 상자", "총몸 아래에 끼우는 녹색 플라스틱 상자로, 링크로 이은 5.56mm탄 200발이 들어갑니다. 위쪽 뚜껑 틈으로 탄띠 끝을 빼냅니다."),
        layers=[layer("magazine")], parents=[P("m249_magazine", BOX_SEAT, True)], sockets=[S("m249_belt", BOX_SEAT)], magazineRound=FIRST,
    ),
    dict(
        defName="HDG_M249_Belt", slot="belt", massKg=0.4, capacity=200, requiredResearch=MID,
        label="M249 link belt",
        description="Disintegrating belt of small steel links. Each round holds two links together, and as it is pushed out the empty links fall away to the right.",
        ko=("M249 링크 탄띠", "작은 강철 링크를 이어 만든 분리식 탄띠입니다. 탄 한 발이 링크 두 개를 묶고 있어, 탄이 빠지면 빈 링크가 오른쪽으로 떨어져 나갑니다."),
        layers=[layer("links")], parents=[P("m249_belt", BOX_SEAT, True)], extraXml=[STACK],
    ),
]
PARTS = fold(PARTS, "HDG_M249_", {
    "Receiver": (["FeedTray", "Bolt", "Buffer", "ChargingHandle", "TriggerGroup", "GasSystem"], dict(
        description="Receiver of folded steel sheet, riveted and welded to a steel trunnion. It holds the feed tray, the bolt and its long operating rod, the return spring and the trigger group with its grip; the gas cylinder below the barrel carries the bipod. The bolt waits at the rear, so air passes through the barrel between bursts.",
        ko=("M249 총몸", "강판을 접어 강철 약실 받침에 리벳과 용접으로 이어 붙인 총몸입니다. 급탄판과 노리쇠, 긴 작동봉, 복좌용수철, 손잡이가 달린 방아쇠 뭉치가 들어 있고, 총열 아래 가스 실린더에는 양각대가 매달립니다. 쏘지 않을 때는 노리쇠가 뒤에 걸려 있어 점사 사이에 총열 속으로 바람이 통합니다."))),
    "Barrel_E2": (["Muzzle_E2"], dict(
        muzzle=(2596, BORE),
        description="18-inch heavy barrel, chrome-lined, with its gas block, front sight, cage flash hider and folding handle. The handle keeps the hand off hot steel, so a gunner can twist a hot barrel out and lock in a cool one without gloves. The underside of the flash hider is closed to kick up less dust when firing prone.",
        ko=("M249 E2 18인치 총열", "가스 블록과 가늠쇠, 새장형 소염기, 접이식 손잡이가 달린 18인치 크롬 도금 중총열입니다. 달아오른 총열도 손잡이를 잡고 비틀어 빼면 장갑 없이 식은 총열로 바꿀 수 있습니다. 소염기 아래쪽은 막혀 있어 엎드려 쏠 때 흙먼지가 덜 일어납니다."))),
    "Barrel_E3": (["Muzzle_E3"], dict(
        muzzle=(2344.7, BORE),
        description="Barrel cut to just under 14 inches for airborne troops and fighting indoors, with a long flash hider slotted all around to tame the bigger flash. The gun swings faster, but the bullets leave slower.",
        ko=("M249 E3 14인치 총열", "공수부대와 실내 전투를 위해 14인치가 조금 안 되게 줄인 총열입니다. 짧은 총열에서 커지는 화염을 잡으려고 사방에 홈을 낸 긴 소염기를 달았습니다. 총을 돌리기는 쉬워지지만 탄속은 떨어집니다."))),
})
DEFAULT = ["Receiver", "TopCover_E2", "Barrel_E2", "Handguard_E2", "Stock_E2", "Bipod", "Magazine_200", "Belt"]


def compose_icon(man):
    """The factory gun (E2 set) on a 1024 x 1024 item icon, scaled as the other graph guns' icons are."""
    img = Image.new("RGBA", tuple(man["canvas_px"]), (0, 0, 0, 0))
    items = [(LAYER[lay["role"]], man["parts"][lay["key"]]) for p in PARTS if p["defName"][len("HDG_M249_"):] in DEFAULT for lay in p["layers"]]
    for _, mp in sorted(items, key=lambda t: t[0]):
        im = Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA")
        img.alpha_composite(im, (int(round(mp["x"])), int(round(mp["y"]))))
    gun = img.crop(img.getbbox())
    scale = 0.4 / max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M249_Assembled.png"), optimize=True)


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_M249.xml"), tex=TEX,
                    family="M249", layer_order=LAYER, generator="ArtSource/M249Vector/build_defs.py")
    rows = "".join("  <{0}.label>{1}</{0}.label>\n  <{0}.description>{2}</{0}.description>\n".format(p["defName"], *map(escape, p["ko"])) for p in PARTS)
    with open(os.path.join(KOREAN, "GraphParts_M249.xml"), "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n<LanguageData>\n' + rows + "</LanguageData>\n")
    compose_icon(man)


if __name__ == "__main__":
    main()
