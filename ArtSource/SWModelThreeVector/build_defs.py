"""Write the modular W&M Model 3 (S&W Schofield) graph part Defs from
ArtSource/FullTextures/Weapons/ModularGraph/SWModelThree/manifest.json.

Usage:
    python -I ArtSource/SWModelThreeVector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402

OUT = os.path.join(REPO, "Defs", "WildWest", "ModularGraph", "GraphParts_SWModelThree.xml")
TEX = "Weapons/ModularGraph/SWModelThree/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "SWModelThree")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
FAMILY = "SWModelThree"

# Draw order on the 977x516 WOG SW Model 3 canvas (higher layers cover lower ones).
LAYER = {
    "trigger": 1,
    "mainspring": 2,
    "hammer": 3,
    "barrel": 4,
    "cylinder": 5,
    "frame": 6,
    "latch": 7,
    "grips": 8,
    "speedloader": 9,
}

# Socket points on the shared 977x516 canvas (pixels, measured from WOG sw_schofield at 32.0 cm).
BARREL_HINGE = (474.0, 221.0)     # joint_pivot (top-break barrel hinge!)
MUZZLE = (876.4, 144)
LATCH_SEAT = (321.9, 138.4)       # barrel_catch
CYLINDER_SEAT = (395, 184)
HAMMER_SEAT = (303.8, 216.3)      # hammer_stud
TRIGGER_SEAT = (303.6, 246.3)     # trigger_pin
MAINSPRING_SEAT = (215, 325)
GRIPS_SEAT = (167.4, 327.1)

EJECTION_PORT = (340, 144)
CHAMBER_ROUND = (395, 144)
HAMMER_PIVOT = (303.8, 216.3)
TRIGGER_PIVOT = (303.6, 246.3)
FIRING_HAND = (195, 305)


PARTS = [
    # ---- top-break frame + sideplate + trigger guard + joint pivot (root)
    dict(
        defName="HDG_SWModelThree_Frame",
        slot="receiver",
        required=True,
        massKg=0.42,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 frame",
        description="Forged steel top-break revolver frame with removable sideplate, front barrel hinge pivot, extractor pawl, and curved trigger guard.",
        layers=[
            L("g_swmodelthree_frame", "frame"),
        ],
        sockets=[
            S("swmodel3_barrel", BARREL_HINGE),
            S("swmodel3_latch", LATCH_SEAT),
            S("swmodel3_hammer", HAMMER_SEAT),
            S("swmodel3_trigger", TRIGGER_SEAT),
            S("swmodel3_mainspring", MAINSPRING_SEAT),
            S("swmodel3_grips", GRIPS_SEAT),
            S("swmodel3_speedloader", CYLINDER_SEAT),
        ],
        ejectionPort=EJECTION_PORT,
        chamberRound=CHAMBER_ROUND,
        firingHand=FIRING_HAND,
        sight="IronRear",
    ),

    # ---- frame-mounted Schofield top-break barrel latch
    dict(
        defName="HDG_SWModelThree_Latch",
        slot="barrel_latch",
        required=True,
        massKg=0.04,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 barrel latch",
        description="Frame-mounted thumb-operated top-break barrel latch with integrated rear sight notch, allowing one-handed opening on horseback.",
        layers=[
            L("g_swmodelthree_latch", "latch"),
        ],
        parents=[P("swmodel3_latch", LATCH_SEAT, True)],
    ),

    # ---- 7-inch top-break ribbed barrel + half-moon front sight (pivots open on reload!)
    dict(
        defName="HDG_SWModelThree_Barrel",
        slot="barrel",
        required=True,
        massKg=0.38,
        barrelLengthInches=7.0,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 7-inch barrel",
        description="Hinged 7-inch ribbed top-break barrel with pinned half-moon front sight, cylinder arbor, and automatic star-extractor cam.",
        layers=[
            L("g_swmodelthree_barrel", "barrel", "Lever", BARREL_HINGE, swing=62),
        ],
        parents=[P("swmodel3_barrel", BARREL_HINGE, True)],
        sockets=[
            S("swmodel3_cylinder", CYLINDER_SEAT),
        ],
        muzzle=MUZZLE,
        sight="IronFront",
        internalStats=dict(mechanicalPrecision=1.0),
    ),

    # ---- 6-round fluted cylinder + automatic star extractor (pivots open with barrel!)
    dict(
        defName="HDG_SWModelThree_Cylinder",
        slot="magazine",
        actsAs=["bolt"],
        required=True,
        massKg=0.24,
        capacity=6,
        blowback=True,
        requiredResearch=["Gunsmithing"],
        label="6-round W&M Model 3 cylinder",
        description="Fluted six-chamber .44 Vesenican steel cylinder fitted with a spring-return star extractor that ejects all six spent cases simultaneously when broken open.",
        layers=[
            L("g_swmodelthree_cylinder", "cylinder", "Lever", BARREL_HINGE, swing=62),
        ],
        parents=[P("swmodel3_cylinder", CYLINDER_SEAT, True)],
    ),

    # ---- single-action hammer + stirrup + hand
    dict(
        defName="HDG_SWModelThree_Hammer",
        slot="hammer",
        required=True,
        massKg=0.06,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 hammer",
        description="Exposed single-action revolver hammer with stirrup link and spring-loaded cylinder hand.",
        layers=[
            L("g_swmodelthree_hammer", "hammer", "Hammer", HAMMER_PIVOT, swing=55),
        ],
        parents=[P("swmodel3_hammer", HAMMER_SEAT, True)],
    ),

    # ---- single-action curved trigger + trigger spring
    dict(
        defName="HDG_SWModelThree_Trigger",
        slot="trigger_group",
        required=True,
        massKg=0.03,
        burst=1,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 trigger",
        description="Curved single-action trigger and return spring pivoting inside the Model 3 trigger guard.",
        layers=[
            L("g_swmodelthree_trigger", "trigger", "Trigger", TRIGGER_PIVOT),
        ],
        parents=[P("swmodel3_trigger", TRIGGER_SEAT, True)],
    ),

    # ---- leaf mainspring + strain screw
    dict(
        defName="HDG_SWModelThree_Mainspring",
        slot="hammer_spring",
        required=True,
        massKg=0.03,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 mainspring",
        description="Curved leaf mainspring and front-strap tension strain screw seated inside the grip frame.",
        layers=[
            L("g_swmodelthree_mainspring", "mainspring"),
        ],
        parents=[P("swmodel3_mainspring", MAINSPRING_SEAT, True)],
    ),

    # ---- walnut grips
    dict(
        defName="HDG_SWModelThree_Grips_Walnut",
        slot="pistol_grip",
        required=False,
        massKg=0.10,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 walnut grips",
        description="Smooth two-piece walnut revolver grips pinned and screwed to the curved Model 3 grip frame.",
        layers=[
            L("g_swmodelthree_grips", "grips"),
        ],
        parents=[P("swmodel3_grips", GRIPS_SEAT, True)],
        internalStats=dict(aimStability=1.0),
    ),

    # ---- optional 6-round speedloader kit (carried in shooter's rig, hidden on assembled gun)
    dict(
        defName="HDG_SWModelThree_Speedloader",
        slot="speedloader",
        required=False,
        massKg=0.06,
        speedloader=True,
        reloadTimeFactor=0.42,
        hideOnWeapon=True,
        requiredResearch=["Gunsmithing"],
        label="W&M Model 3 .44 speedloader",
        description="Machined 6-round .44 Vesenican revolver speedloader with a knurled release knob. Drops all six cartridges into the opened top-break cylinder in a single motion, drastically cutting reload time.",
        layers=[
            L("g_swmodelthree_speedloader", "speedloader"),
        ],
        parents=[P("swmodel3_speedloader", CYLINDER_SEAT, True)],
    ),
]


def compose_icon(manifest_parts: dict, canvas_px: list) -> None:
    """Compose the 1024x1024 item icon HDG_SWModelThree_Assembled.png matching GraphWeaponImage scale."""
    cw, ch = canvas_px
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    items = []
    for part in PARTS:
        if part.get("hideOnWeapon"):
            continue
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
        out_png = os.path.join(TEX_DIR, "HDG_SWModelThree_Assembled.png")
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
        generator="ArtSource/SWModelThreeVector/build_defs.py",
    )
    compose_icon(man["parts"], man["canvas_px"])
    used = {man["parts"][lay["key"]]["file"] for p in PARTS for lay in p["layers"]}
    used.add("HDG_SWModelThree_Assembled.png")
    for fname in os.listdir(TEX_DIR):
        if fname.endswith(".png") and fname not in used:
            os.remove(os.path.join(TEX_DIR, fname))
    print(f"Wrote {len(PARTS)} modular SWModelThree parts to {OUT} and composed icon.")


if __name__ == "__main__":
    main()
