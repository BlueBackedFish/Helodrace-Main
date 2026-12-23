"""Write the M700's graph part Defs from Textures/Weapons/ModularGraph/M700/manifest.json.

The drawing and its textures come from ``legacy_anim.py art M700`` (anim_spec.json); that script's ``defs`` step is not
used, because the telescope and its base are parts of their own. The frame, clips and translations are kept by hand:
Defs/ColdWar/ModularGraph/GraphWeapons_M700.xml and Animations/GraphAnims_M700.xml.

Usage:
    python -P ArtSource/M700Vector/build_defs.py
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

FAMILY, G = "M700", "g_m700_"
with open(os.path.join(REPO, "Textures", "Weapons", "ModularGraph", FAMILY, "manifest.json"), encoding="utf-8") as _f:
    MAN = json.load(_f)["parts"]

# Draw order, bottom first. A round pushed in by hand is drawn at 5.4 and a fired case at 5.7 (GraphWeapons_M700.xml).
LAYER = {
    "magazine": 1, "scope": 1.5, "fixed_1": 2, "sling_loop_front": 3, "sling_loop_rear": 4, "fixed_2": 5, "bolt": 6,
    "bolt_lifted": 7, "fixed_3": 8, "scope_base": 8.5, "top_rail": 8.5, "trigger": 9, "body": 10, "bolt_handle": 11,
}
BORE = 249
MAGWELL, BASE_SEAT, RING_SEAT = (1146.8, 279), (1163, 212), (1154, 194)
ROUND = (26.8, 159.9)               # 7.62x51 art, tip up; the round points are the upright image's corner
corner = lambda x, y: (round(x - ROUND[0] / 2, 1), round(y - ROUND[1] / 2, 1))
BOLT_FACE = 1318
SLOT, SLOTS, MID, RAIL_Y = 24.05, 15, 1163.25, 198
slot_x = lambda i: round(MID + (i - SLOTS // 2) * SLOT, 1)
FRONT_SLOT, REAR_SLOT = 10, 3

RIFLE = ["HelodSniperRifle", "HelodLowAutomaticRifle"]
layer = lambda name, *a, **k: L(G + name, name, *a, **k)
rail = lambda kind, i: S("picatinny_receiver_" + kind, (slot_x(i), RAIL_Y), stepPixels=SLOT, minStep=-i, maxStep=SLOTS - 1 - i,
                         railTrack="receiver_top", trackOriginStep=i)

PARTS = [
    dict(
        defName="HDG_M700_Body", label="M700 barreled action and stock", slot="receiver", required=True, massKg=3.52,
        description="A heavy 24-inch barrel floating free of an oiled walnut stock, with no iron sights. The receiver is "
                    "a plain steel tube, drilled along the top for a scope base. Damp air swells the walnut, so the "
                    "bedding needs regular care.",
        actsAs=["bolt", "trigger_group", "barrel", "stock", "pistol_grip", "handguard"], requiredResearch=RIFLE,
        burst=1, barrelLengthInches=24, ejectionPort=(1157.8, 233), chamberRound=corner(BOLT_FACE + ROUND[1] / 2, BORE),
        muzzle=(2775.6, BORE), firingHand=(789.9, 375), internalStats=dict(aimStability=1),
        stock=dict(adjustable=False, retractedSupport=0.9, extendedSupport=0.9, retractedLengthMeters=0.3, extendedLengthMeters=0.3),
        layers=[layer("fixed_1"), layer("sling_loop_front", "SlingSwivel", (1784.1, 342)),
                layer("sling_loop_rear", "SlingSwivel", (251.7, 605.3)), layer("fixed_2"), layer("bolt", "BoltCarrier"),
                layer("fixed_3"), layer("trigger", "Trigger", (940.5, 356)), layer("body"), layer("bolt_handle", "BoltCarrier")],
        liftedLayers=[layer("bolt_lifted", "BoltCarrier")],
        sockets=[S("m700_magwell", MAGWELL), S("m700_scope_base", BASE_SEAT)]),
    dict(
        defName="HDG_M700_Magazine", label="M700 internal magazine", slot="magazine", required=True, massKg=0.1, capacity=5,
        description="A five-round magazine inside the stock, closed below by a hinged aluminum floorplate. The scope base "
                    "covers the receiver, so rounds are pressed in singly through the open bolt.",
        requiredResearch=RIFLE, magazineRound=corner(1146.8, 298.2), layers=[layer("magazine")],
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

if __name__ == "__main__":
    write_parts_xml(PARTS, MAN, out=os.path.join(REPO, "Defs", "ColdWar", "ModularGraph", "GraphParts_M700.xml"),
                    tex="Weapons/ModularGraph/M700/", family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M700Vector/build_defs.py")
