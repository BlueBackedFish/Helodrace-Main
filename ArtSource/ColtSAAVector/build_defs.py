"""Write the modular Ironfang SAA (Colt Single Action Army) graph part Defs from
ArtSource/FullTextures/Weapons/ModularGraph/ColtSAA/manifest.json.

Usage:
    python -I ArtSource/ColtSAAVector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "WildWest", "ModularGraph", "GraphParts_ColtSAA.xml")
TEX = "Weapons/ModularGraph/ColtSAA/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "ColtSAA")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "ColtSAA"

# Draw order on the 967x509 WOG Colt SAA canvas (higher layers cover lower ones).
LAYER = {
    "barrel": 1,
    "cylinder": 2,
    "ejector_rod": 3,
    "ejector": 4,
    "frame_inner": 5,
    "hammer": 6,
    "mainspring": 7,
    "trigger": 8,
    "frame": 9,
    "grips": 10,
}

# Socket points on the shared 967x509 canvas (pixels, measured from WOG colt_saa at 31.8 cm).
BARREL_SEAT = (426, 129)
MUZZLE = (866.1, 129)
EJECTOR_SEAT = (465, 158)
CYLINDER_SEAT = (372, 169)
HAMMER_SEAT = (285.3, 219.6)
TRIGGER_SEAT = (321.2, 238.3)
MAINSPRING_SEAT = (210, 320)
GRIPS_SEAT = (179.4, 322.3)

EJECTION_PORT = (315, 175)
CHAMBER_ROUND = (372, 129)
HAMMER_PIVOT = (285.3, 219.6)     # hammer_screw
TRIGGER_PIVOT = (321.2, 238.3)    # trigger_screw
FIRING_HAND = (215, 295)


PARTS = [
    # ---- solid steel frame + loading gate + trigger guard + backstrap (root)
    dict(
        defName="HDG_ColtSAA_Frame",
        slot="receiver",
        required=True,
        massKg=0.38,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA frame",
        description="Solid-frame forged steel revolver receiver with top-strap rear sight groove, right-side hinged loading gate, trigger guard, and grip backstrap.",
        layers=[
            L("g_coltsaa_frame_inner", "frame_inner"),
            L("g_coltsaa_frame", "frame"),
        ],
        sockets=[
            S("coltsaa_barrel", BARREL_SEAT),
            S("coltsaa_cylinder", CYLINDER_SEAT),
            S("coltsaa_hammer", HAMMER_SEAT),
            S("coltsaa_trigger", TRIGGER_SEAT),
            S("coltsaa_mainspring", MAINSPRING_SEAT),
            S("coltsaa_grips", GRIPS_SEAT),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        firingHand=FIRING_HAND,
        sight="IronRear",
    ),

    # ---- 7.5-inch Cavalry barrel + blade front sight
    dict(
        defName="HDG_ColtSAA_Barrel",
        slot="barrel",
        required=True,
        massKg=0.28,
        barrelLengthInches=7.5,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA 7.5-inch barrel",
        description="Blued 7.5-inch Cavalry-length .45 Colt revolver barrel with tall crescent blade front sight and underside ejector housing stud.",
        layers=[
            L("g_coltsaa_barrel", "barrel"),
        ],
        parents=[P("coltsaa_barrel", BARREL_SEAT, True)],
        sockets=[
            S("coltsaa_ejector", EJECTOR_SEAT),
        ],
        muzzle=MUZZLE,
        sight="IronFront",
        internalStats=dict(mechanicalPrecision=1.0),
    ),

    # ---- right-side ejector housing + spring-loaded ejector rod
    dict(
        defName="HDG_ColtSAA_Ejector",
        slot="underbarrel",
        required=False,
        massKg=0.07,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA ejector rod",
        description="Tubular steel ejector housing mounted along the right side of the barrel with a spring-return thumb rod for punching out spent brass one chamber at a time.",
        layers=[
            L("g_coltsaa_ejector_rod", "ejector_rod", "ChargingHandle"),
            L("g_coltsaa_ejector", "ejector"),
        ],
        parents=[P("coltsaa_ejector", EJECTOR_SEAT, True)],
    ),

    # ---- 6-round fluted cylinder + base pin
    dict(
        defName="HDG_ColtSAA_Cylinder",
        slot="magazine",
        actsAs=["bolt"],
        required=True,
        massKg=0.18,
        capacity=6,
        blowback=True,
        requiredResearch=["Gunsmithing"],
        label="6-round Ironfang SAA cylinder",
        description="Fluted six-chamber .45 Colt steel cylinder with center bushing and removable base pin.",
        layers=[
            L("g_coltsaa_cylinder", "cylinder"),
        ],
        parents=[P("coltsaa_cylinder", CYLINDER_SEAT, True)],
    ),

    # ---- exposed single-action hammer + firing pin + hand
    dict(
        defName="HDG_ColtSAA_Hammer",
        slot="hammer",
        required=True,
        massKg=0.05,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA hammer",
        description="Checkered spur single-action hammer with integral firing pin nose and cylinder-indexing hand.",
        layers=[
            L("g_coltsaa_hammer", "hammer", "Hammer", HAMMER_PIVOT, swing=55),
        ],
        parents=[P("coltsaa_hammer", HAMMER_SEAT, True)],
    ),

    # ---- single-action curved trigger
    dict(
        defName="HDG_ColtSAA_Trigger",
        slot="trigger_group",
        required=True,
        massKg=0.02,
        burst=1,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA trigger",
        description="Crisp single-action curved steel trigger pivoting inside the SAA trigger guard.",
        layers=[
            L("g_coltsaa_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
        ],
        parents=[P("coltsaa_trigger", TRIGGER_SEAT, True)],
    ),

    # ---- flat leaf mainspring inside grip frame
    dict(
        defName="HDG_ColtSAA_Mainspring",
        slot="hammer_spring",
        required=True,
        massKg=0.02,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA mainspring",
        description="Flat tempered-steel leaf mainspring anchored inside the grip frame to drive the single-action hammer.",
        layers=[
            L("g_coltsaa_mainspring", "mainspring"),
        ],
        parents=[P("coltsaa_mainspring", MAINSPRING_SEAT, True)],
    ),

    # ---- walnut plowhandle grips
    dict(
        defName="HDG_ColtSAA_Grips_Walnut",
        slot="pistol_grip",
        required=False,
        massKg=0.05,
        requiredResearch=["Gunsmithing"],
        label="Ironfang SAA walnut grips",
        description="Two-piece oil-finished walnut plowhandle grip panels secured through the grip frame by a single transverse screw.",
        layers=[
            L("g_coltsaa_grips", "grips"),
        ],
        parents=[P("coltsaa_grips", GRIPS_SEAT, True)],
        internalStats=dict(aimStability=1.0),
    ),
]


def compose_icon(manifest_parts: dict, canvas_px: list) -> None:
    """Compose the 1024x1024 item icon HDG_ColtSAA_Assembled.png matching GraphWeaponImage scale."""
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
        out_png = os.path.join(TEX_DIR, "HDG_ColtSAA_Assembled.png")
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
        generator="ArtSource/ColtSAAVector/build_defs.py",
    )
    compose_icon(man["parts"], man["canvas_px"])
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used.add("HDG_ColtSAA_Assembled.png")
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular ColtSAA parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
