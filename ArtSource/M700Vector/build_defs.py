"""Write the M700's graph part Defs and item icon from ArtSource/FullTextures/Weapons/ModularGraph/M700/manifest.json.

The rifle's own drawing comes from ``legacy_anim.py art M700`` (anim_spec.json), the replacement parts from extra_art.py; run
both, then this. legacy_anim.py's ``defs`` step is not used: the rifle is split into the parts gunsmiths swap
(Docs/ModularWeapon_Tiers.md). The frame, clips and translations are kept by hand: Defs/ColdWar/ModularGraph/GraphWeapons_M700.xml
and Animations/GraphAnims_M700.xml.

Usage:
    python3 -P ArtSource/M700Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, variant, write_parts_xml  # noqa: E402

FAMILY, G = "M700", "g_m700_"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", FAMILY)
with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as _f:
    MAN = json.load(_f)["parts"]

# Draw order, bottom first. A round pushed in by hand is drawn at 5.4 and a fired case at 5.7 (GraphWeapons_M700.xml).
LAYER = {
    "magazine": 1, "scope": 1.5, "stock_far": 2, "follower": 2.2, "barrel": 2.4, "muzzle": 2.5, "suppressor": 2.55, "bipod_far": 2.58, "sling_studs": 2.6,
    "sling_loop_front": 3, "sling_loop_rear": 4, "bipod_leg": 4.2, "bipod_plate": 4.3, "bipod_spring": 4.4, "receiver_far": 5, "bolt": 6, "bolt_lifted": 7, "bolt_knob_lifted": 7.1, "safety": 8,
    "bolt_stop_release": 8.1, "bottom_metal_far": 8.2, "trigger_housing": 8.3, "scope_mount": 8.5, "scope_base": 8.5, "top_rail": 8.5, "trigger": 9,
    "bottom_metal": 9.5, "magazine_well": 9.6, "body": 10, "stock": 10.5, "inline_mount": 10.6, "bolt_handle": 11, "bolt_knob": 11.1,
}
SLOT, SLOTS, RAIL_MID, RAIL_Y = 24.05, 15, 1163.25, 198
BORE = 249
BARREL_SEAT, BOLT_SEAT, TRIGGER_SEAT, STOCK_SEAT, BOTTOM_SEAT = (1367, 249), (1090, 249), (946, 300), (1150, 300), (1150, 350)
MUZZLE_24, MUZZLE_20, BRAKE_MOUNT = (2775.6, BORE), (2531.3, BORE), (2497, BORE)
MUZZLE_26, SCOPE_30_SEAT, FRONT_RAIL_SEAT = (2896.8, BORE), (1160, 145), (1904, 280)
LONG_FIRST, LONG_SLOTS = 1009.5, 16
INLINE_SLOT = lambda k: round(1699.5 + SLOT * k, 1)
MAGWELL, BASE_SEAT, RING_SEAT = (1146.8, 279), (1163, 212), (1154, 194)
ROUND = (26.8, 159.9)               # 7.62x51 art, tip up; the round points are the upright image's corner
corner = lambda x, y: (round(x - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1))
BOLT_FACE = 1318
slot_x = lambda i: round(RAIL_MID + (i - SLOTS // 2) * SLOT, 1)
FRONT_SLOT, REAR_SLOT = 10, 3

RIFLE, MID, HIGH, SPECIAL = (["HelodSniperRifle", "HelodLowAutomaticRifle"], ["HelodMidAutomaticRifle"], ["HelodHighAutomaticRifle"],
                             ["HelodSpecialOperationsWeapons"])
layer = lambda name, *a, **k: L(G + name, name, *a, **k)
as_role = lambda name, role, *a, **k: L(G + name, role, *a, **k)
rail = lambda kind, i: S("picatinny_receiver_" + kind, (slot_x(i), RAIL_Y), stepPixels=SLOT, minStep=-i, maxStep=SLOTS - 1 - i,
                         railTrack="receiver_top", trackOriginStep=i)

long_rail = lambda kind, i: S("picatinny_receiver_" + kind, (round(LONG_FIRST + SLOT * i, 1), RAIL_Y), stepPixels=SLOT, minStep=-i,
                              maxStep=LONG_SLOTS - 1 - i, railTrack="receiver_top", trackOriginStep=i)
SLING = [layer("sling_studs"), layer("sling_loop_front", "SlingSwivel", (1784.1, 342)), layer("sling_loop_rear", "SlingSwivel", (251.7, 605.3))]
FIXED_STOCK = dict(adjustable=False, retractedSupport=0.9, extendedSupport=0.9, retractedLengthMeters=0.3, extendedLengthMeters=0.3)
BOX_TOP = corner(1146.8, 298.2)

PARTS = [
    dict(
        defName="HDG_M700_Receiver", label="M700 receiver", slot="receiver", required=True, massKg=0.95, requiredResearch=RIFLE,
        description="A steel tube turned on a lathe, with the recoil lug clamped between it and the barrel as a separate ring. "
                    "Being round it is easy to true up, and drilled holes along the top take a scope base. There are no iron sights.",
        ejectionPort=(1157.8, 233), chamberRound=corner(BOLT_FACE + ROUND[1] / 2, BORE), internalStats=dict(aimStability=1),
        layers=[layer("receiver_far"), layer("bolt_stop_release"), layer("body")],
        sockets=[S("m700_barrel", BARREL_SEAT), S("m700_bolt", BOLT_SEAT), S("m700_trigger", TRIGGER_SEAT),
                 S("m700_stock", STOCK_SEAT), S("m700_scope_base", BASE_SEAT)]),
    dict(
        defName="HDG_M700_Barrel_24", label="M700 24-inch barrel", slot="barrel", required=True, massKg=1.25, barrelLengthInches=24,
        requiredResearch=RIFLE, muzzle=MUZZLE_24,
        description="A 24-inch sporting barrel floating free of the stock. It is stiff enough for hunting and light enough to carry "
                    "all day, but a long string of shots heats it and opens the group.",
        internalStats=dict(massPositionMeters=0.25, momentOfInertia=0.01, lengthExtensionMeters=0.6),
        layers=[layer("barrel")], parents=[P("m700_barrel", BARREL_SEAT, True)]),
    dict(
        defName="HDG_M700_Bolt", label="M700 bolt", slot="bolt", required=True, massKg=0.35, requiredResearch=RIFLE,
        description="A one-piece bolt with two lugs at the front. Its face is sunk into a ring that closes around the head of the "
                    "case, and that ring sits inside the barrel, so three rings of steel hold the cartridge.",
        layers=[layer("bolt", "BoltCarrier"), layer("bolt_handle", "BoltCarrier")], liftedLayers=[layer("bolt_lifted", "BoltCarrier")],
        parents=[P("m700_bolt", BOLT_SEAT, True)]),
    dict(
        defName="HDG_M700_Trigger", label="M700 trigger", slot="trigger_group", required=True, massKg=0.12, burst=1, requiredResearch=RIFLE,
        description="A factory trigger in a pressed steel housing pinned under the receiver, with the safety lever on its side. "
                    "The pull is set at the factory and sealed with lacquer.",
        layers=[layer("safety"), layer("trigger_housing"), layer("trigger", "Trigger", (940.5, 356))],
        parents=[P("m700_trigger", TRIGGER_SEAT, True)]),
    dict(
        defName="HDG_M700_Stock_Walnut", label="M700 walnut stock", slot="stock", actsAs=["pistol_grip", "handguard"], required=True, massKg=0.75,
        requiredResearch=RIFLE, firingHand=(789.9, 375), stock=FIXED_STOCK,
        description="An oiled walnut stock with a raised comb. Damp air swells the wood until it presses on the receiver, so the "
                    "bedding needs regular care.",
        layers=[layer("stock_far"), *SLING, layer("stock")], parents=[P("m700_stock", STOCK_SEAT, True)],
        sockets=[S("m700_bottom_metal", BOTTOM_SEAT), S("bipod_stud", (1784, 325))]),
    # Not required by itself: a chassis has its own, and without either there is no magazine.
    dict(
        defName="HDG_M700_BottomMetal", label="M700 hinged floorplate", slot="bottom_metal", massKg=0.1, requiredResearch=RIFLE,
        description="An aluminum trigger guard and hinged floorplate, screwed to the receiver through the stock. A button in the guard "
                    "drops the plate and lets the rounds fall out from below.",
        layers=[layer("bottom_metal_far"), layer("bottom_metal")], parents=[P("m700_bottom_metal", BOTTOM_SEAT, True)],
        sockets=[S("m700_magwell", MAGWELL)]),
    dict(
        defName="HDG_M700_Magazine", label="M700 internal magazine", slot="magazine", required=True, massKg=0.1, capacity=5,
        description="A five-round magazine inside the stock, closed below by the floorplate. The scope base covers the receiver, so "
                    "rounds are pressed in singly through the open bolt.",
        requiredResearch=RIFLE, magazineRound=BOX_TOP, layers=[layer("magazine"), layer("follower")],
        parents=[P("m700_magwell", MAGWELL, True)]),
    dict(
        defName="HDG_M700_ScopeBase", label="M700 smooth scope base", slot="top_rail", massKg=0.1,
        description="A one-piece steel base screwed along the top of the receiver and cut thin over the port. The front "
                    "scope ring turns into a dovetail, and two opposed screws at the rear shift the other ring sideways "
                    "to correct for windage.",
        requiredResearch=RIFLE, layers=[layer("scope_base")], parents=[P("m700_scope_base", BASE_SEAT, True)],
        sockets=[S("m700_scope_rings", RING_SEAT)]),
    dict(
        defName="HDG_M700_TopRail", label="M700 Picatinny rail", slot="top_rail", massKg=0.12,
        description="A steel rail screwed to the receiver in place of the smooth scope base. Fifteen MIL-STD-1913 slots "
                    "run unbroken over the port and take any optic made for such a rail. The rings of the old base do "
                    "not fit it.",
        requiredResearch=["HelodHighAutomaticRifle"], layers=[layer("top_rail")],
        parents=[P("m700_scope_base", BASE_SEAT, True)],
        sockets=[rail("front", FRONT_SLOT), rail("rear", REAR_SLOT)]),
    dict(
        defName="HDG_M700_Optic_3x9", label="3-9x40 hunting telescope", slot="optic", massKg=0.48, sight="Scope",
        description="A variable telescope of 3 to 9 power in a one-inch aluminum tube, its green anodizing worn toward "
                    "bronze. Turning the power ring also moves a range scale inside the view. Two low steel rings hold "
                    "it close above the barrel.",
        requiredResearch=RIFLE, internalStats=dict(aimSpeed=-2.6), layers=[layer("scope")],
        parents=[P("m700_scope_rings", RING_SEAT, True)]),
]
DEFAULT = [p["defName"] for p in PARTS if p["defName"] != "HDG_M700_TopRail"]


def chassis(name, picture, mass, hand, bipod, support, label, description, sockets, shift=(), **stats):
    """A stock with its own trigger guard and magazine well: it replaces the floorplate and takes box magazines."""
    return dict(
        defName="HDG_M700_" + name, label=label, slot="stock", actsAs=["pistol_grip", "handguard", "bottom_metal"], required=True, massKg=mass,
        requiredResearch=HIGH, firingHand=hand, description=description, internalStats=stats,
        stock=dict(adjustable=False, retractedSupport=support, extendedSupport=support, retractedLengthMeters=0.32, extendedLengthMeters=0.32),
        layers=[as_role(picture, "stock", **({"offsetAdjust": shift[0]} if shift else {}))], parents=[P("m700_stock", STOCK_SEAT, True)],
        sockets=[S("m700_box_magwell", MAGWELL), S("bipod_stud", bipod), *sockets])


_stats = lambda name, **more: {**next(p for p in PARTS if p["defName"] == name).get("internalStats", {}), **more}
PARTS += [
    variant(PARTS, "HDG_M700_Barrel_24", "HDG_M700_Barrel_24_Heavy", label="M700 24-inch heavy barrel", massKg=1.85, requiredResearch=RIFLE,
            layers=[as_role("barrel_heavy", "barrel")],
            internalStats=_stats("HDG_M700_Barrel_24", mechanicalPrecision=4.0, momentOfInertia=0.016, aimSpeed=-1.8, aimStability=1.0),
            description="A barrel left almost as thick at the muzzle as at the chamber. It heats slowly and hardly whips when fired. "
                        "Military and police marksmen's rifles use it; hunters who walk far do not."),
    variant(PARTS, "HDG_M700_Barrel_24", "HDG_M700_Barrel_20_Threaded", label="M700 20-inch threaded barrel", massKg=1.55, requiredResearch=HIGH,
            barrelLengthInches=20, layers=[as_role("barrel_20", "barrel")], muzzle=MUZZLE_20, sockets=[S("m700_muzzle_thread", BRAKE_MOUNT)],
            internalStats=dict(mechanicalPrecision=3.0, massPositionMeters=0.2, momentOfInertia=0.009, aimSpeed=0.6, lengthExtensionMeters=0.5),
            description="A heavy barrel cut to 20 inches and threaded at the muzzle. The bullet leaves a little slower, and a suppressor "
                        "can be fitted without the rifle growing too long for a vehicle or a window."),
    dict(
        defName="HDG_M700_Brake", label="M700 muzzle brake", slot="muzzle", massKg=0.11, requiredResearch=HIGH, muzzle=(2622, BORE),
        description="A three-port steel brake with a locking taper on the outside for a suppressor. Gas thrown sideways pulls the rifle "
                    "forward against its recoil, so the shooter can watch the bullet strike. Anyone lying alongside pays for it.",
        layers=[as_role("brake", "muzzle")], parents=[P("m700_muzzle_thread", BRAKE_MOUNT, True)], sockets=[S("ar15_458_suppressor_mount", (2508, BORE))],
        muzzleDevice=dict(flashSuppression=0.25, coneSpread=6, blastGainDb=3.5, jets=[(90, 0.85), (-90, 0.85)]),
        internalStats=dict(recoilImpulse=-1.6, muzzleRise=-1.5, aimSpeed=-0.4, massPositionMeters=0.5, lengthExtensionMeters=0.04)),
    variant(PARTS, "HDG_M700_Bolt", "HDG_M700_Bolt_Knob", label="M700 bolt with large knob", massKg=0.38, requiredResearch=MID,
            layers=[layer("bolt", "BoltCarrier"), layer("bolt_handle", "BoltCarrier"), layer("bolt_knob", "BoltCarrier")],
            liftedLayers=[layer("bolt_lifted", "BoltCarrier"), layer("bolt_knob_lifted", "BoltCarrier")], internalStats=dict(aimSpeed=0.6),
            description="The factory bolt with its handle threaded for a long grooved knob. The hand can work it with the palm, without "
                        "hunting for a small ball, and the longer lever lifts a stuck case more easily."),
    variant(PARTS, "HDG_M700_Trigger", "HDG_M700_Trigger_Adjustable", label="M700 adjustable trigger", requiredResearch=MID,
            layers=[layer("safety"), layer("trigger_housing"), as_role("trigger_adjustable", "trigger", "Trigger", (940.5, 356))],
            internalStats=dict(aimStability=2.0, mechanicalPrecision=1.0),
            description="A target trigger with screws for the weight of the pull and for how far the blade moves after it breaks. Set "
                        "light, it lets go before the shooter has time to flinch."),
    variant(PARTS, "HDG_M700_Stock_Walnut", "HDG_M700_Stock_Fiberglass", label="M700 fiberglass stock", massKg=0.95, requiredResearch=MID,
            layers=[as_role("stock_fiberglass_far", "stock_far"), *SLING, as_role("stock_fiberglass", "stock")],
            internalStats=dict(aimStability=1.0, mechanicalPrecision=2.0),
            description="A green fiberglass stock in the shape of the walnut one, with the receiver bedded in epoxy. Marine armorers "
                        "turned to it after wooden stocks warped in the jungle and moved the point of impact."),
    chassis("Stock_Pro700", "stock_pro700", 2.4, (775, 440), (1933, 371), 0.98, "Magpul Pro 700 chassis",
            "An aluminum frame inside a polymer shell, with a hinge that folds the stock along the left side. The butt adjusts for length, "
            "height and cheek without tools, and slots under the fore-end take a bipod.",
            [S("m700_front_rail", FRONT_RAIL_SEAT)], aimStability=3.5, mechanicalPrecision=3.0, aimSpeed=-1.0, momentOfInertia=0.008),
    chassis("Stock_AICS", "stock_aics", 2.3, (740, 440), (1786, 371), 0.97, "AICS chassis with folding stock",
            "Accuracy International's chassis for the M700: sand-colored nylon side panels on an aluminum spine that the receiver is bolted to "
            "without any bedding. The British maker's own sniper rifles are built the same way.",
            [], aimStability=3.0, mechanicalPrecision=3.0, aimSpeed=-0.8, momentOfInertia=0.007),
    chassis("Stock_Archangel", "stock_archangel", 2.2, (725, 440), (1786, 366), 0.95, "Archangel precision stock",
            "A carbon-filled polymer stock with a steep grip and thumbwheels for the cheekpiece and butt. It costs far less than an aluminum "
            "chassis and still holds the receiver on metal pillars.",
            [], [(-40, 0)], aimStability=2.5, mechanicalPrecision=2.0, aimSpeed=-0.7, momentOfInertia=0.007),
    dict(
        defName="HDG_M700_BottomMetal_Box", label="M700 box magazine well", slot="bottom_metal", massKg=0.2, requiredResearch=MID,
        description="A trigger guard and steel well that replace the hinged floorplate and take a detachable box magazine. A lever ahead "
                    "of the guard lets the magazine go.",
        layers=[layer("bottom_metal_far"), layer("bottom_metal"), layer("magazine_well")], parents=[P("m700_bottom_metal", BOTTOM_SEAT, True)],
        sockets=[S("m700_box_magwell", MAGWELL)]),
    *(dict(
        defName="HDG_M700_Magazine_" + name, label=label, slot="magazine", required=True, massKg=mass, capacity=n, detachableMagazine=True,
        requiredResearch=MID, magazineRound=BOX_TOP, layers=[as_role(picture, "magazine")], internalStats=stats,
        parents=[P("m700_box_magwell", MAGWELL, True)], description=text)
      for name, n, picture, mass, label, stats, text in (
          ("AI5", 5, "magazine_ai_5", 0.2, "5-round AI steel magazine", dict(aimSpeed=-0.2),
           "Accuracy International's short magazine, folded from sheet steel. The rounds lie in two columns that merge into one at the lips. "
           "It barely shows below the stock and leaves room to lie flat."),
          ("AI10", 10, "magazine_ai_10", 0.3, "10-round AI steel magazine", dict(aimSpeed=-0.6, momentOfInertia=0.001),
           "The steel magazine Accuracy International made for its own rifles. So many stock makers cut their wells to fit it that it became "
           "the common pattern. A long bead pressed into each side stiffens the box, and it weighs more than a polymer one."),
          ("PMAG10", 10, "magazine_pmag_10", 0.2, "10-round PMAG AC magazine", dict(aimSpeed=-0.4, momentOfInertia=0.001),
           "A Magpul polymer magazine made to the pattern of the Accuracy International steel ones. It shrugs off a drop on concrete, "
           "and the ribs give a cold hand something to pull on."),
          ("ProMag20", 20, "magazine_promag_20", 0.32, "20-round ProMag AA70 magazine", dict(aimSpeed=-0.9, momentOfInertia=0.002),
           "A long polymer magazine for the Archangel stock and other wells of the same pattern. Twenty rounds are more than most "
           "bolt-action shooters ever need between breaths, and the rifle can no longer lie low."))),
    dict(
        defName="HDG_M700_Barrel_26_Stainless", label="Shilen 26-inch stainless barrel", slot="barrel", required=True, massKg=1.95, requiredResearch=HIGH,
        barrelLengthInches=26, muzzle=MUZZLE_26, layers=[as_role("barrel_26_stainless", "barrel", offsetAdjust=(100, 0))], parents=[P("m700_barrel", BARREL_SEAT, True)],
        description="A match barrel cut from stainless steel and lapped by hand. It holds its accuracy through thousands of rounds and gives "
                    "the bullet a little more speed, at the price of a long, front-heavy rifle.",
        internalStats=dict(mechanicalPrecision=6.0, aimStability=1.0, aimSpeed=-2.4, massPositionMeters=0.28, momentOfInertia=0.019, lengthExtensionMeters=0.65)),
    dict(
        defName="HDG_M700_FlashHider_QDC", label="KAC QDC flash hider", slot="muzzle", massKg=0.11, requiredResearch=HIGH, muzzle=(2677, BORE),
        description="Knight's Armament flash hider with open prongs that break up the burning gas. Lugs behind the prongs take the maker's "
                    "quick-change suppressor.",
        layers=[as_role("flash_hider", "muzzle")], parents=[P("m700_muzzle_thread", BRAKE_MOUNT, True)], sockets=[S("m700_kac_qdc", (2515, BORE))],
        muzzleDevice=dict(flashSuppression=0.8, coneSpread=12, blastGainDb=0.5),
        internalStats=dict(muzzleRise=-0.3, aimSpeed=-0.3, massPositionMeters=0.5, lengthExtensionMeters=0.06)),
    dict(
        defName="HDG_M700_Suppressor_PRS", label="KAC PRS QDC suppressor", slot="suppressor", massKg=0.8, requiredResearch=SPECIAL, muzzle=(3074, BORE),
        description="A long 7.62 mm suppressor for precision rifles. It slips over the flash hider and locks with a collar, returning to the "
                    "same seat each time so the point of impact stays put.",
        layers=[layer("suppressor", offsetAdjust=(300, 0))], parents=[P("m700_kac_qdc", (2515, BORE), True)],
        muzzleDevice=dict(flashSuppression=0.94, coneSpread=10, baffled=True, blastGainDb=-26),
        internalStats=dict(recoilImpulse=-2.2, muzzleRise=-2.3, aimSpeed=-4.6, momentOfInertia=0.01, lengthExtensionMeters=0.17, massPositionMeters=0.6)),
    dict(
        defName="HDG_M700_TopRail_Extended", label="M700 extended Picatinny rail", slot="top_rail", massKg=0.14, requiredResearch=HIGH,
        description="A longer MIL-STD-1913 rail that runs from the rear of the receiver out over the barrel. The extra slots let a scope sit "
                    "further forward or leave room for a second sight behind it.",
        layers=[as_role("rail_extended", "top_rail")], parents=[P("m700_scope_base", BASE_SEAT, True)],
        sockets=[long_rail("front", 12), long_rail("rear", 3)]),
    dict(
        defName="HDG_M700_ScopeMount_30", label="M700 integral 30 mm scope mount", slot="top_rail", massKg=0.24, requiredResearch=MID,
        description="Base and both rings machined from one bar and screwed straight to the receiver. With no joint between them there is "
                    "nothing to work loose, but it takes only 30 mm tubes.",
        layers=[layer("scope_mount")], parents=[P("m700_scope_base", BASE_SEAT, True)], sockets=[S("m700_scope_30", SCOPE_30_SEAT)]),
    dict(
        defName="HDG_M700_Optic_Mark4", label="Leupold Mark 4 6.5-20x50 telescope", slot="optic", massKg=0.62, sight="Scope", requiredResearch=HIGH,
        description="A long-range telescope of 6.5 to 20 power in a 30 mm tube, with tall turrets marked for correcting the aim by hand. At "
                    "full power the view is narrow, and finding a moving target in it takes practice.",
        layers=[as_role("scope_65_20", "scope")], parents=[P("m700_scope_30", SCOPE_30_SEAT, True)],
        internalStats=dict(aimSpeed=-3.2, aimStability=1.0, identificationDistanceMeters=80, momentOfInertia=0.002)),
    dict(
        defName="HDG_M700_InlineMount", label="Pro 700 inline fore-end mount", slot="front_rail", massKg=0.12, requiredResearch=HIGH,
        description="A rail that bridges the barrel ahead of the scope and stands level with the rail on the receiver. Night-vision devices "
                    "clamped to it look straight into the telescope.",
        layers=[layer("inline_mount")], parents=[P("m700_front_rail", FRONT_RAIL_SEAT, True)],
        sockets=[S("picatinny_handguard_top", (INLINE_SLOT(9), 198), stepPixels=SLOT, minStep=-9, maxStep=8, railTrack="hg_top", trackOriginStep=9)]),
    dict(
        defName="HDG_M700_Bipod_Harris", label="Harris bipod", slot="bipod", massKg=0.36, requiredResearch=MID,
        description="A folding bipod with spring-loaded legs that clamps to the front sling stud. The legs flick down in a second and lift the "
                    "rifle just clear of the ground for a shooter lying flat.",
        shared=True,
        # Leg and spring pivots; the spring's front eye stays on the leg's strap as both turn.
        layers=[layer("bipod_far"), layer("bipod_leg", "BipodLeg", (1706.5, 446.5), swing=90), layer("bipod_plate"),
                layer("bipod_spring", "BipodLeg", (1627.5, 398.5), swing=59.6)],
        parents=[P("bipod_stud", (1786, 371), True)], extraXml=["<gripKind>Bipod</gripKind>"])
]


def write_icon():
    """The factory rifle as the 1024 px item icon, at GraphWeaponImage's scale (0.4 px per canvas px)."""
    layers = sorted((LAYER[lay["role"]], lay["key"]) for p in PARTS if p["defName"] in DEFAULT for lay in p["layers"])
    img = Image.new("RGBA", (2876, 714), (0, 0, 0, 0))
    for _, key in layers:
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, MAN[key]["file"])).convert("RGBA"), (MAN[key]["x"], MAN[key]["y"]))
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    gun = gun.resize((round(gun.width * 0.4 / cells), round(gun.height * 0.4 / cells)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M700_Assembled.png"), optimize=True)


if __name__ == "__main__":
    write_parts_xml(PARTS, MAN, out=os.path.join(REPO, "Defs", "ColdWar", "ModularGraph", "GraphParts_M700.xml"),
                    tex="Weapons/ModularGraph/M700/", family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M700Vector/build_defs.py")
    write_icon()
    print("mass %.2f kg" % sum(p["massKg"] for p in PARTS if p["defName"] in DEFAULT))
    drawn = {lay["key"] for p in PARTS for lay in p["layers"] + p.get("liftedLayers", [])}
    assert drawn == set(MAN), drawn ^ set(MAN)
