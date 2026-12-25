"""Write the M107 graph part Defs and the item icon from ArtSource/FullTextures/Weapons/ModularGraph/M107/manifest.json.

The art is traced from a World of Guns model (ArtSource/M107Vector/wog_map.json, wog_auto.py build). The
rifle is split at M14 level: lower and upper receiver, rail, barrel, muzzle brake, bolt carrier with the
charging handle fixed to it, main spring, trigger group, butt, monopod, bipod, magazine,
carrying handle and telescope. The pistol grip is any AR-15 one (ArtSource/AR15Vector).

The real barrel recoils about 25 mm with the bolt before they unlock. The engine has no moving barrel, so
the barrel is drawn still and only the bolt carrier runs; ``blowback`` makes the action load itself without
a gas system, and the bolt does not stay back on an empty magazine (TM 9-1005-239-10).

Usage:
    python -I ArtSource/M107Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, ar15_grip, fold, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "GraphParts_M107.xml")
TEX = "Weapons/ModularGraph/M107/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M107")
FAMILY = "M107"
RESEARCH = ["HelodHighAutomaticRifle"]

# Draw order, bottom first. The bolt carrier shows through the ejection port of the upper receiver's near
# wall; the charging handle stands out of the port and is drawn over the wall. A chambered round and a
# fired case lie at 9.5 (frame chamberLayer), under the carrier and the barrel.
LAYER = {
    "upper_receiver_inner": 1,
    "optic": 1.5,     # behind its rings; in the other rifles that take it, behind the bolt handle too
    "receiver_inner": 2,
    "follower": 3,
    "magazine": 4,
    "trigger": 5,
    "trigger_group": 6,
    "recoil_spring": 7,
    "monopod": 8,
    "top_rail": 9,
    "bolt": 10,       # the head goes into the barrel extension
    "barrel": 11,
    "muzzle": 12,
    "bipod": 13,
    "carry_handle": 14,
    "receiver": 15,
    "rear_sight": 16,
    "upper_receiver": 17,
    "stock": 18,
    "optic_mount": 20,
    "charging_handle": 21,
}

# Points on the 3668x966 canvas (24.04592 px/cm, bore y 404), measured on the model.
UPPER_SEAT = (560, 420)
BARREL_SEAT = (1660, 404)
MUZZLE_SEAT = (3340, 404)
MUZZLE = (3568, 404)
BOLT_SEAT = (1262, 404)
SPRING_SEAT = (600, 410)
TRIGGER_SEAT = (960, 480)
TRIGGER_PIVOT = (999.3, 511.8)
# An AR-15 grip mounts at 700,330 on its own canvas; this puts its top edge under the receiver and its front edge against
# the trigger guard, over the lug.
GRIP_SEAT = (849, 552)
REAR_SIGHT_SEAT = (916, 322)
STOCK_SEAT = (186, 500)
MONOPOD_SEAT = (209, 660)
BIPOD_SEAT = (2103, 480)
MAGWELL = (1300, 440)
RAIL_SEAT = (1650, 338)
CARRY_SEAT = (1833, 320)
# Rail slots every 24 px from x 930; the rail line of a clamp lies 5 px under the teeth's top.
RAIL_REAR = (1134, 320)      # slot 8
RAIL_FRONT = (1422, 320)     # slot 20
SCOPE_SCREWS = ((1216.3, 320), (1409.4, 320))
RINGS_SEAT = (1316.6, 214)   # axis of the tube, midway between the rings


def part(name, slot, label, description, layers, mass, **fields):
    return dict(defName="HDG_M107_" + name, slot=slot, label=label, description=description, massKg=mass,
                requiredResearch=RESEARCH, layers=layers, **fields)


PARTS = [
    part("LowerReceiver", "lower_receiver", "M107 lower receiver",
         "Welded sheet steel lower receiver that carries the magazine well, the trigger housing and the frame of the butt. "
         "Two pins join it to the upper receiver, so the rifle breaks down for carrying.",
         [L("g_m107_receiver_inner", "receiver_inner"), L("g_m107_receiver", "receiver")], 2.3,
         required=True,
         sockets=[S("m107_upper", UPPER_SEAT), S("m107_trigger_group", TRIGGER_SEAT), S("ar15_grip_mount", GRIP_SEAT),
                  S("m107_stock", STOCK_SEAT), S("m107_bipod", BIPOD_SEAT), S("m107_magwell", MAGWELL)],
         extraXml=["<magwellGrip>1505,535</magwellGrip>"]),
    part("UpperReceiver", "upper_receiver", "M107 upper receiver",
         "Sheet steel upper receiver with a row of cooling slots over the barrel and a long ejection port on the right side. "
         "A folding front sight stands on its rail.",
         [L("g_m107_upper_receiver_inner", "upper_receiver_inner"), L("g_m107_upper_receiver", "upper_receiver")], 1.85,
         required=True,
         parents=[P("m107_upper", UPPER_SEAT, True)],
         sockets=[S("m107_barrel", BARREL_SEAT), S("m107_bolt", BOLT_SEAT), S("m107_recoil_spring", SPRING_SEAT),
                  S("m107_top_rail", RAIL_SEAT), S("m107_rear_sight", REAR_SIGHT_SEAT)],
         ejectionPort=(1400, 385), chamberRound=(1560.6, 380.2),
         sight="IronFront"),
    part("RearSight", "rear_sight", "M107 rear sight",
         "Folding aperture sight with a range scale and a windage knob, pinned between two ears at the rear of the upper receiver. "
         "It serves as a spare when the telescope fails.",
         [L("g_m107_rear_sight", "rear_sight")], 0.1,
         sight="IronRear",
         parents=[P("m107_rear_sight", REAR_SIGHT_SEAT, True)]),
    part("TopRail", "top_rail", "M107 top rail",
         "MIL-STD-1913 rail screwed along the top of the upper receiver, long enough for a telescope and a night sight in front of it.",
         [L("g_m107_top_rail", "top_rail")], 0.25,
         parents=[P("m107_top_rail", RAIL_SEAT, True)],
         sockets=[S("picatinny_receiver_front", RAIL_FRONT, stepPixels=24, minStep=-14, maxStep=9,
                    railTrack="m107_top", trackOriginStep=20),
                  S("picatinny_receiver_rear", RAIL_REAR, stepPixels=24, minStep=-4, maxStep=20,
                    railTrack="m107_top", trackOriginStep=8),
                  S("m107_carry_handle", CARRY_SEAT)]),
    part("Barrel", "barrel", "M107 29-inch barrel",
         "Fluted 29-inch barrel held in the receiver by two springs. It slides back a short way with the bolt on every shot, "
         "which spreads the recoil of the 12.7mm cartridge over a longer time.",
         [L("g_m107_barrel", "barrel")], 3.03,
         required=True, barrelLengthInches=29,
         parents=[P("m107_barrel", BARREL_SEAT, True)],
         sockets=[S("m107_muzzle", MUZZLE_SEAT)],
         muzzle=(3380, 404)),
    part("MuzzleBrake", "muzzle", "M107 muzzle brake",
         "Two-chamber arrowhead muzzle brake that turns the powder gas out and back to both sides. It takes up much of the recoil "
         "and raises a cloud of dust around the firing position.",
         [L("g_m107_muzzle", "muzzle")], 0.55,
         parents=[P("m107_muzzle", MUZZLE_SEAT, True)],
         muzzle=MUZZLE,
         muzzleDevice=dict(flashSuppression=0.35, coneSpread=16, blastGainDb=4, brake=True, jets=[(125, 0.9), (-125, 0.9)])),
    part("BoltCarrier", "bolt", "M107 bolt carrier",
         "Heavy bolt carrier with a three-lug rotating bolt, the cocking lever and the sear. The charging handle on the right side "
         "is fixed to it and moves with it on every shot. The bolt closes again on an empty magazine.",
         [L("g_m107_bolt", "bolt", "BoltCarrier"), L("g_m107_charging_handle", "charging_handle", "BoltCarrier")], 1.35,
         required=True, blowback=True,
         parents=[P("m107_bolt", BOLT_SEAT, True)]),
    part("MainSpring", "recoil_spring", "M107 main spring",
         "Main spring and its rubber buffer in the rear of the receiver. The spring stops the bolt carrier and sends it forward again.",
         [L("g_m107_recoil_spring", "recoil_spring", "Spring")], 0.25,
         required=True,
         parents=[P("m107_recoil_spring", SPRING_SEAT, True)]),
    part("TriggerGroup", "trigger_group", "M107 trigger group",
         "Semi-automatic trigger with its disconnector and the transfer bar that trips the sear in the bolt carrier.",
         [L("g_m107_trigger", "trigger", "Trigger", TRIGGER_PIVOT), L("g_m107_trigger_group", "trigger_group")], 0.2,
         required=True, burst=1,
         parents=[P("m107_trigger_group", TRIGGER_SEAT, True)]),
    part("Butt", "stock", "M107 butt",
         "Thick rubber recoil pad with a rear hand grip under the receiver, where the free hand steadies the butt while the "
         "rifle rests on its bipod.",
         [L("g_m107_stock", "stock")], 0.5,
         parents=[P("m107_stock", STOCK_SEAT, True)],
         sockets=[S("m107_monopod", MONOPOD_SEAT)],
         stock=dict(adjustable=False, extendedSupport=0.95, extendedLengthMeters=0.3),
         internalStats=dict(recoilImpulse=-0.5, aimStability=3),
         extraXml=["<stockSupport>420,650</stockSupport>"]),
    part("Monopod", "monopod", "M107 rear monopod",
         "Screw-adjusted foot under the butt that holds the rifle on a distant target for long watches.",
         [L("g_m107_monopod", "monopod")], 0.2,
         parents=[P("m107_monopod", MONOPOD_SEAT, True)],
         internalStats=dict(aimStability=2)),
    part("Bipod", "bipod", "M107 bipod",
         "Folding steel bipod with spiked feet, hung from a yoke under the front of the lower receiver.",
         [L("g_m107_bipod", "bipod")], 0.75,
         parents=[P("m107_bipod", BIPOD_SEAT, True)],
         extraXml=["<gripKind>Bipod</gripKind>"]),
    part("Magazine_10", "magazine", "M107 10-round magazine",
         "Sheet steel box magazine that holds ten 12.7mm cartridges in two columns. Its front edge hooks into the magazine well "
         "and its rear swings up to the catch.",
         [L("g_m107_follower", "follower"), L("g_m107_magazine", "magazine")], 0.45,
         required=True, capacity=10,
         parents=[P("m107_magwell", MAGWELL, True)]),
    part("Magazine_5", "magazine", "M107 5-round magazine",
         "Short sheet steel magazine for five 12.7mm cartridges. It barely shows below the magazine well, so the rifle lies "
         "lower on its bipod.",
         [L("g_m107_follower_5", "follower"), L("g_m107_magazine_5", "magazine")], 0.3,
         required=True, capacity=5, default=False,
         parents=[P("m107_magwell", MAGWELL, True)]),
    part("CarryHandle", "carry_handle", "M107 carrying handle",
         "Swinging carrying handle clamped to the rail near the balance point. It hangs on the left side when it is let go.",
         [L("g_m107_carry_handle", "carry_handle")], 0.1,
         parents=[P("m107_carry_handle", CARRY_SEAT, True)]),
    part("ScopeMount_30High", "optic_mount", "high 30 mm scope rings",
         "Two broad steel rings that clamp onto a Picatinny rail and hold a 30 mm tube high above it, with room for a large "
         "objective lens and its cover. Hex nuts tighten them hard enough to stand the recoil of a 12.7mm rifle.",
         [L("g_m107_scope_rings", "optic_mount")], 0.3, shared=True,
         parents=[P("picatinny_receiver_front", RAIL_FRONT, True, screws=SCOPE_SCREWS, clamp=(1181, 1453), body=(1181, 1453))],
         sockets=[S("scope_tube_30mm", RINGS_SEAT)]),
    part("Optic_Scope", "optic", "4.5-14x50 long-range scope",
         "Variable-power telescope with a 50 mm objective lens on a 30 mm tube. Its reticle marks let the "
         "shooter estimate range and hold over at well past a kilometre.",
         [L("g_m107_optic", "optic")], 0.6,
         sight="Scope", shared=True,
         parents=[P("scope_tube_30mm", RINGS_SEAT, True, body=(895, 1736))],
         internalStats=dict(aimSpeed=-2.6, momentOfInertia=0.002)),
]
# The brake cannot come off, so its cut in recoil is in the frame's recoilImpulse and muzzleRise.
PARTS = fold(PARTS, "HDG_M107_", {
    "LowerReceiver": (["UpperReceiver", "RearSight", "TopRail", "Barrel", "MuzzleBrake", "BoltCarrier", "MainSpring", "TriggerGroup", "Butt",
                       "Monopod", "CarryHandle"], dict(
        muzzle=MUZZLE, label="M107 rifle",
        description="Sheet steel receivers joined by two pins, with the 29-inch barrel, two-chamber muzzle brake, bolt carrier and butt fitted. "
                    "The barrel slides back a short way with every shot and spreads the kick over time. A long top rail takes the "
                    "telescope, and folding iron sights stand by in case it breaks.")),
})


def compose_icon(parts, canvas):
    """The item icon, at the scale GraphWeaponImage draws the gun (0.4 px per canvas px)."""
    img = Image.new("RGBA", tuple(canvas), (0, 0, 0, 0))
    layers = [(LAYER[lay["role"]], parts[lay["key"]]) for p in PARTS if p.get("default", True) for lay in p["layers"]]
    for _, mp in sorted(layers, key=lambda t: t[0]):
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (round(mp["x"]), round(mp["y"])))
    path, corner = ar15_grip("HDG_AR15_M4A1_ColtA2PistolGrip", GRIP_SEAT)
    img.alpha_composite(Image.open(path).convert("RGBA"), corner)
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    k = 0.4 / cells
    gun = gun.resize((round(gun.width * k), round(gun.height * k)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M107_Assembled.png"), optimize=True)
    return cells


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=OUT, tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M107Vector/build_defs.py")
    cells = compose_icon(man["parts"], man["canvas_px"])
    drawn = {lay["key"] for p in PARTS for lay in p["layers"]}
    print("mass %.2f kg, icon drawn over %.2f cells, not drawn: %s" % (
        sum(p["massKg"] for p in PARTS if p.get("default", True)), cells, sorted(set(man["parts"]) - drawn) or "none"))


if __name__ == "__main__":
    main()
