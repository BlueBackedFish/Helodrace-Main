"""Write the modular M60E3 general-purpose machine gun graph part Defs from
ArtSource/FullTextures/Weapons/ModularGraph/M60E3/manifest.json.

Image offsets and sizes come from the WOG-traced extraction manifest so the Defs stay in step with
ArtSource/M60E3Vector/wog/m60e3_traced.svg (base M60 traced from WOG m60 + M60E3 vertical foregrip
and 100-round cloth belt pouch grafted from ArtSource/M60E3Vector/m60e3.svg).

Usage:
    python -I ArtSource/M60E3Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, fold, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ColdWar", "ModularGraph", "GraphParts_M60E3.xml")
TEX = "Weapons/ModularGraph/M60E3/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M60E3")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "M60E3"

# Draw order on the 2859x1009 WOG M60E3 canvas (higher layers cover lower ones).
LAYER = {
    "magazine": 1,
    "buffer": 3,
    "receiver_inner": 4,
    "bolt": 6,
    "gas_system": 7,
    "barrel": 8,
    "muzzle": 9,
    "receiver": 10,
    "charging_handle": 11,
    "handguard": 12,
    "stock": 14,
    "top_cover": 15,
    "trigger": 16,
    "trigger_group": 17,
    "foregrip": 18,
}

# Socket points on the shared 2859x1009 canvas (pixels, measured from WOG m60 at 107.7 cm).
TOP_COVER_SEAT = (1110, 290)
BARREL_SEAT = (1180, 369)
GAS_PORT = (1860, 445)
MUZZLE_THREAD = (2550, 369)
MUZZLE_TIP = (2758, 369)
BOLT_CHANNEL = (1060, 369)
CHARGING_HANDLE_SEAT = (1060, 452)
TRIGGER_SEAT = (960, 495)
HANDGUARD_SEAT = (1200, 420)
FOREGRIP_SEAT = (1760, 530)
BUFFER_SEAT = (440, 450)
STOCK_SEAT = (445, 420)
MAGWELL_SEAT = (1000, 360)

EJECTION_PORT = (1005, 348)
CHAMBER_ROUND = (1005, 369)
MAGAZINE_ROUND = (970, 325)
TRIGGER_PIVOT = (994.5, 506.9)   # trigger_pin in WOG m60
FIRING_HAND = (855, 650)


PARTS = [
    # ---- stamped steel receiver (root, with raised ladder rear sight)
    dict(
        defName="HDG_M60E3_Receiver",
        slot="receiver",
        required=True,
        massKg=2.45,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 receiver",
        description="Stamped sheet-steel receiver of the M60E3 general-purpose machine gun with machined trunnion, feed tray, ejection port cover, and folding ladder rear sight.",
        layers=[
            L("g_m60e3_receiver_inner", "receiver_inner"),
            L("g_m60e3_receiver", "receiver"),
        ],
        sockets=[
            S("m60e3_top_cover", TOP_COVER_SEAT),
            S("m60e3_barrel", BARREL_SEAT),
            S("m60e3_bolt", BOLT_CHANNEL),
            S("m60e3_charging_handle", CHARGING_HANDLE_SEAT),
            S("m60e3_trigger_group", TRIGGER_SEAT),
            S("m60e3_handguard", HANDGUARD_SEAT),
            S("m60e3_buffer", BUFFER_SEAT),
            S("m60e3_stock", STOCK_SEAT),
            S("m60e3_magwell", MAGWELL_SEAT),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        sight="IronRear",
    ),

    # ---- hinged top feed cover
    dict(
        defName="HDG_M60E3_TopCover",
        slot="top_cover",
        required=True,
        massKg=0.45,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 feed cover",
        description="Hinged stamped-steel top cover housing the belt-feed cam, feed pawls, and spring-loaded latch.",
        layers=[
            L("g_m60e3_top_cover", "top_cover"),
        ],
        parents=[P("m60e3_top_cover", TOP_COVER_SEAT, True)],
    ),

    # ---- 22-inch quick-change barrel + tall front sight
    dict(
        defName="HDG_M60E3_Barrel",
        slot="barrel",
        required=True,
        massKg=2.15,
        barrelLengthInches=22.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 22-inch barrel",
        description="Chrome-lined 22-inch quick-change 7.62x51mm machine gun barrel with locking socket, gas cylinder bracket, and tall hooded front sight blade.",
        layers=[
            L("g_m60e3_barrel", "barrel"),
        ],
        parents=[P("m60e3_barrel", BARREL_SEAT, True)],
        sockets=[
            S("m60e3_gas_system", GAS_PORT),
            S("m60e3_muzzle", MUZZLE_THREAD),
        ],
        muzzle=MUZZLE_THREAD,
        sight="IronFront",
        internalStats=dict(mechanicalPrecision=1.0),
    ),

    # ---- slotted flash suppressor
    dict(
        defName="HDG_M60E3_Muzzle",
        slot="muzzle",
        required=False,
        massKg=0.15,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 flash suppressor",
        description="Six-slot open-cage flash suppressor threaded onto the M60E3 muzzle to cut nighttime muzzle signature.",
        layers=[
            L("g_m60e3_muzzle", "muzzle"),
        ],
        parents=[P("m60e3_muzzle", MUZZLE_THREAD, True)],
        muzzle=MUZZLE_TIP,
        muzzleDevice=dict(flashSuppression=0.6, coneSpread=7, blastGainDb=-0.5),
    ),

    # ---- under-barrel gas cylinder and piston
    dict(
        defName="HDG_M60E3_GasSystem",
        slot="gas_system",
        required=True,
        massKg=0.45,
        gasSystem=True,
        gasDrive=1.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 gas cylinder",
        description="Self-regulating white-expansion gas cylinder and hollow tappet piston slung beneath the barrel to drive the operating rod.",
        layers=[
            L("g_m60e3_gas_system", "gas_system"),
        ],
        parents=[P("m60e3_gas_system", GAS_PORT, True)],
    ),

    # ---- open-bolt rotating bolt & operating rod assembly
    dict(
        defName="HDG_M60E3_Bolt",
        slot="bolt",
        required=True,
        massKg=0.62,
        openBolt=True,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 bolt and operating rod",
        description="Two-lug rotating bolt, cam actuator, firing pin, and full-length operating rod firing from an open bolt for sustained automatic fire.",
        layers=[
            L("g_m60e3_bolt", "bolt", "BoltCarrier"),
        ],
        parents=[P("m60e3_bolt", BOLT_CHANNEL, True)],
    ),

    # ---- right-side non-reciprocating charging handle
    dict(
        defName="HDG_M60E3_ChargingHandle",
        slot="charging_handle",
        required=True,
        massKg=0.10,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 cocking handle",
        description="Right-side folding cocking handle running in a stamped channel along the receiver to draw the bolt and operating rod to the rear.",
        layers=[
            L("g_m60e3_charging_handle", "charging_handle", "ChargingHandle"),
        ],
        parents=[P("m60e3_charging_handle", CHARGING_HANDLE_SEAT, True)],
    ),

    # ---- trigger housing + pistol grip + live rotating trigger
    dict(
        defName="HDG_M60E3_TriggerGroup",
        slot="trigger_group",
        required=True,
        massKg=0.48,
        burst=0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 trigger group",
        description="Detachable pistol-grip trigger housing with full-auto sear, ambidextrous safety lever, and curved trigger.",
        layers=[
            L("g_m60e3_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
            L("g_m60e3_trigger_group", "trigger_group"),
        ],
        parents=[P("m60e3_trigger_group", TRIGGER_SEAT, True)],
        firingHand=FIRING_HAND,
    ),

    # ---- ribbed polymer forearm
    dict(
        defName="HDG_M60E3_Handguard",
        slot="handguard",
        required=False,
        massKg=0.38,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 handguard",
        description="Vented ribbed polymer forearm shielding the support hand from barrel heat and carrying the forward vertical grip mount.",
        layers=[
            L("g_m60e3_handguard", "handguard"),
        ],
        parents=[P("m60e3_handguard", HANDGUARD_SEAT, True)],
        sockets=[
            S("m60e3_foregrip", FOREGRIP_SEAT),
        ],
        internalStats=dict(aimStability=1.0),
    ),

    # ---- M60E3 vertical foregrip (grafted from legacy m60e3.svg)
    dict(
        defName="HDG_M60E3_Foregrip",
        slot="underbarrel",
        required=False,
        massKg=0.22,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 vertical foregrip",
        description="Angled forward pistol grip clamped beneath the M60E3 forearm for offhand control and rapid point fire.",
        layers=[
            L("g_m60e3_foregrip", "foregrip"),
        ],
        parents=[P("m60e3_foregrip", FOREGRIP_SEAT, True)],
        internalStats=dict(aimStability=2.0, aimSpeed=2.0),
    ),

    # ---- drive spring, guide rod, and hydraulic buffer
    dict(
        defName="HDG_M60E3_Buffer",
        slot="buffer",
        required=True,
        massKg=0.25,
        bufferMass=1.0,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 drive spring and buffer",
        description="Full-length operating-rod drive spring, guide rod, and rear recoil buffer seated inside the receiver and buttstock.",
        layers=[
            L("g_m60e3_buffer", "buffer"),
        ],
        parents=[P("m60e3_buffer", BUFFER_SEAT, True)],
    ),

    # ---- fixed polymer buttstock with hinged shoulder rest
    dict(
        defName="HDG_M60E3_Stock",
        slot="stock",
        required=False,
        massKg=0.50,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="M60E3 buttstock",
        description="Fixed molded polymer buttstock housing the rear of the buffer tube, fitted with a steel buttplate and hinged folding shoulder rest.",
        layers=[
            L("g_m60e3_stock", "stock"),
        ],
        parents=[P("m60e3_stock", STOCK_SEAT, True)],
        stock=dict(
            adjustable=False,
            retractedSupport=0.9,
            extendedSupport=0.9,
            retractedLengthMeters=0.30,
            extendedLengthMeters=0.30,
        ),
        internalStats=dict(aimStability=1.0),
    ),

    # ---- 100-round green cloth belt pouch (grafted from legacy m60e3.svg)
    dict(
        defName="HDG_M60E3_Magazine_100",
        slot="magazine",
        required=False,
        massKg=0.60,
        capacity=100,
        requiredResearch=["HelodLowAutomaticRifle"],
        label="100-round M60E3 belt pouch",
        description="Olive-drab cloth belt pouch hung on the left side of the receiver, feeding a hundred linked 7.62x51mm cartridges.",
        layers=[
            L("g_m60e3_magazine", "magazine"),
        ],
        parents=[P("m60e3_magwell", MAGWELL_SEAT, True)],
        magazineRound=MAGAZINE_ROUND,
        # The two rounds of the belt in sight between the pouch and the feed tray, each with its link, over the pouch and under the gun.
        extraXml=["<magazineStack><singleStack>true</singleStack><roundSize>28,166</roundSize><roundRotation>90</roundRotation>"
                  "<roundSourceRect>115,46,26,143</roundSourceRect><layer>1.2</layer>"
                  "<linkTexPath>Weapons/ModularGraph/M60E3/HDG_M60E3_Link</linkTexPath><linkSize>36,29</linkSize><linkOffset>-32,0</linkOffset>"
                  "<rounds><li>990,315,0</li><li>990,345,0</li></rounds></magazineStack>"],
    ),
]
PARTS = fold(PARTS, "HDG_M60E3_", {
    "Receiver": (["TopCover", "Barrel", "Muzzle", "GasSystem", "Bolt", "ChargingHandle", "TriggerGroup", "Handguard", "Foregrip", "Buffer", "Stock"], dict(
        muzzle=MUZZLE_TIP, label="M60E3 machine gun",
        description="The complete M60E3 with a lightened barrel, a pistol grip under the handguard for firing from the hip or shoulder, and a stock in line with the bore. It fires from an open bolt.")),
})


def compose_icon(manifest_parts: dict, canvas_px: list) -> None:
    """Render the factory assembled M60E3 onto a 1024x1024 item icon canvas at 0.4 scale."""
    cw, ch = canvas_px
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    items = []
    for part in PARTS:
        for lay in part["layers"]:
            items.append((LAYER[lay["role"]], manifest_parts[lay["key"]]))
    items.sort(key=lambda t: t[0])
    for _, mp in items:
        im = Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA")
        img.alpha_composite(im, (int(round(mp["x"])), int(round(mp["y"]))))
    bbox = img.getbbox()
    if bbox:
        gun = img.crop(bbox)
        size_cells = max(1.0, (max(gun.width, gun.height) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
        scale = 0.4 / size_cells
        gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
        icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
        icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
        out_png = os.path.join(TEX_DIR, "HDG_M60E3_Assembled.png")
        icon.save(out_png, optimize=True)
        print(f"wrote {out_png} (1024x1024, scale={scale:.4f}, body={gun.width}x{gun.height})")


def main() -> None:
    with open(MANIFEST, encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(
        PARTS,
        man["parts"],
        out=OUT,
        tex=TEX,
        family=FAMILY,
        layer_order=LAYER,
        generator="ArtSource/M60E3Vector/build_defs.py",
    )
    compose_icon(man["parts"], man["canvas_px"])
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used |= {"HDG_M60E3_Assembled.png", "HDG_M60E3_Link.png"}
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular M60E3 parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
