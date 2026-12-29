"""Write the M500's graph part Defs, its clips and its item icon from ArtSource/FullTextures/Weapons/ModularGraph/M500/manifest.json.

Points are gun centimetres measured on the model, turned into canvas pixels by make_svg.py's X and Y.

Usage:
    python -P ArtSource/M500Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from make_svg import CHOKE_SHIFT, MUZZLE_18, MUZZLE_20, PITCH, RAIL_TOP, SIGHT_SHIFT, TRAVEL, X, Y, slot_x  # noqa: E402

DEFS = os.path.join(REPO, "Defs", "ColdWar", "ModularGraph")
TEX = "Weapons/ModularGraph/M500/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M500")
FAMILY = "M500"

# Draw order, bottom first. The modding window draws a chambered round at 10.5 and the magazine's round at 4.9, both of
# which have to lie inside the gun; shared sights start at 19.
LAYER = {
    "receiver_inner": 1, "barrel_extension": 2, "bolt": 3, "choke": 10.8, "barrel": 11, "magazine": 11.5, "action_bars": 12, "forend": 13,
    "trigger": 14, "trigger_group": 15, "stock": 16, "receiver": 17, "top_rail": 18, "rear_sight": 18.5,
    "barrel_rib": 11.1, "barrel_field_tip": 11.05, "heat_shield": 11.2, "rail_clamp": 11.8, "shell_cuff": 16.5,
}

at = lambda f, u: (round(X(f), 1), round(Y(u), 1))
BARREL_SEAT, BOLT_SEAT, TRIGGER_SEAT, TANG = at(0.0, 15.85), at(-4.7, 15.6), at(-13.0, 11.6), at(-20.3, 13.5)
TUBE_SEAT, LONG_SEAT, FOREND_SEAT, RAIL_SEAT = at(0.0, 12.82), at(45.0, 12.82), at(20.0, 12.82), at(-6.6, 17.5)
muzzle = lambda f: at(f, 15.85)
MUZZLE_26 = MUZZLE_20 + 6 * 2.54
CLAMP_SEAT, SHIELD_SEAT, BUTT_SEAT = (2126, 370), (1600, 348), (336, 560)
CLAMP_SLOT = (round(2050 + 11.5 + 6.3 + 24.05 * 3, 1), 370)     # fourth of six slots (extra_art.py)
RAIL_Y = round(Y(RAIL_TOP) + 5, 1)
rail_point = lambda k: (slot_x(k), RAIL_Y)
rail = lambda name, k: S(name, rail_point(k), stepPixels=PITCH, minStep=-k, maxStep=11 - k, railTrack="m500_top", trackOriginStep=k)

ROUND = (54, 168)
corner = lambda p: (round(p[0] - ROUND[0] / 2, 1), round(p[1] - ROUND[1] / 2, 1))      # top-left of the upright image

BASIC = ["HelodLowAutomaticRifle"]
LATER = ["HelodMidAutomaticRifle"]


def layer(name, role=None, motion=None, pivot=None, **kw):
    return L("g_m500_" + name, role or name, motion, pivot, **kw)


def barrel(name, inches, end, mass, picture, label, description, pair=True, long=True, shield=True, extra=(), **stats):
    return dict(
        defName="HDG_M500_Barrel_" + name, slot="barrel", required=True, massKg=mass, barrelLengthInches=inches, requiredResearch=BASIC,
        label=label, description=description, layers=[layer("barrel_extension"), layer(picture, "barrel"), *extra],
        parents=[P("m500_barrel", BARREL_SEAT, True)],
        sockets=[S("m500_muzzle", muzzle(end))] + ([S("m500_long_barrel", LONG_SEAT)] if long else [])
                + [S("m500_barrel_clamp", CLAMP_SEAT)] + ([S("m500_heat_shield", SHIELD_SEAT)] if shield else []),
        muzzle=muzzle(end), sight="IronFront", ironPair=pair, internalStats=stats)


def magazine(shells, mass, description, links=()):
    return dict(
        defName="HDG_M500_Magazine_%d" % shells, slot="magazine", required=True, massKg=mass, capacity=shells, requiredResearch=BASIC,
        label="%d-shell M500 magazine tube" % shells, description=description, layers=[layer("magazine_%d" % shells, "magazine")],
        parents=[P("m500_magazine", TUBE_SEAT, True)] + list(links),
        # The shell shown in the tube stays under the forend at both ends of its stroke.
        magazineRound=corner(at(18.0, 12.82)))


HAND_ROOM = ["<supportHand>1620~1900</supportHand>", "<supportHandHeight>389~500</supportHandHeight>", "<handSurface>Smooth</handSurface>"]


def forend(name, picture, mass, label, description, **stats):
    return dict(
        defName="HDG_M500_Forend_" + name, slot="handguard", required=True, massKg=mass, requiredResearch=BASIC, label=label, description=description,
        layers=[layer(picture, "forend", "BoltCarrier")], parents=[P("m500_action_slide", FOREND_SEAT, True)], internalStats=stats, extraXml=HAND_ROOM)


FULL_STOCK = dict(adjustable=False, retractedSupport=0.95, extendedSupport=0.95, retractedLengthMeters=0.27, extendedLengthMeters=0.27)


def stock(name, picture, mass, hand, label, description, props=None, research=BASIC, **stats):
    part = dict(
        defName="HDG_M500_Stock_" + name, slot="stock", required=True, massKg=mass, requiredResearch=research, label=label, description=description,
        layers=[layer(picture, "stock")], parents=[P("m500_tang", TANG, True)], firingHand=hand, internalStats=stats)
    if props:
        part["stock"] = props
    if picture.startswith("stock"):
        part["sockets"] = [S("m500_butt", BUTT_SEAT)]
    return part


WRIST, GRIP = at(-23.3, 11.8), at(-20.0, 7.0)

PARTS = [
    dict(
        defName="HDG_M500_Receiver", slot="receiver", required=True, massKg=0.46, requiredResearch=BASIC,
        label="M500 receiver",
        description="Machined aluminum receiver. The bolt locks into the steel barrel, so the light alloy never has to hold back the shot. The safety sits on top of the tang, in reach of either thumb.",
        layers=[layer("receiver_inner"), layer("receiver")],
        sockets=[S("m500_barrel", BARREL_SEAT), S("m500_bolt", BOLT_SEAT), S("m500_trigger_group", TRIGGER_SEAT), S("m500_magazine", TUBE_SEAT),
                 S("m500_tang", TANG), S("m500_top_rail", RAIL_SEAT)],
        ejectionPort=at(-4.9, 15.63), chamberRound=corner(at(2.56, 15.85)),
    ),
    dict(
        defName="HDG_M500_Bolt", slot="bolt", required=True, massKg=0.46, requiredResearch=BASIC,
        label="M500 bolt and action slide",
        description="Steel bolt joined to the forend by two action bars, one along each side of the magazine tube. The pair pulls evenly and keeps the slide from binding when it is worked hard.",
        layers=[layer("bolt", motion="BoltCarrier"), layer("action_bars", motion="BoltCarrier")],
        parents=[P("m500_bolt", BOLT_SEAT, True)],
        sockets=[S("m500_action_slide", FOREND_SEAT)],
    ),
    dict(
        defName="HDG_M500_TriggerGroup", slot="trigger_group", required=True, massKg=0.16, burst=1, requiredResearch=BASIC,
        label="M500 trigger group",
        description="Trigger, hammer and guard in one polymer housing. A single pin holds it in the receiver.",
        layers=[layer("trigger", motion="Trigger", pivot=at(-15.14, 11.78)), layer("trigger_group")],
        parents=[P("m500_trigger_group", TRIGGER_SEAT, True)],
    ),
    barrel("20", 20, MUZZLE_20, 0.93, "barrel_20", "M500 20-inch barrel",
           "Cylinder-bore barrel in a gray phosphate finish, with a plain steel bead at the muzzle. It reaches past the long magazine tube.", mechanicalPrecision=1.0),
    barrel("18", 18.5, MUZZLE_18, 0.87, "barrel_18", "M500 18.5-inch barrel",
           "Short cylinder-bore barrel for police cars, ship passages and stairwells. The long magazine tube would stick out past its muzzle, so it goes with the five-shell tube.",
           long=False, aimSpeed=1.2, momentOfInertia=-0.003),
    barrel("20_Ghost", 20, MUZZLE_20, 0.98, "barrel_20_ghost", "M500 20-inch barrel with rifle front sight",
           "20-inch barrel with a tall guarded front blade for slug shooting. The blade lines up with a ring sight on the receiver.", pair=False, mechanicalPrecision=2.0),
    magazine(7, 0.34, "Long steel tube under the barrel, held by a screw that also fixes the barrel to the receiver.", [P("m500_long_barrel")]),
    magazine(5, 0.27, "Standard steel tube under the barrel. It ends well short of the muzzle and keeps the front of the shotgun light."),
    forend("Ribbed", "forend_ribbed", 0.17, "M500 ribbed polymer forend", "Black polymer forend with deep ribs that hold in a wet glove.", aimStability=1.0),
    forend("Wood", "forend_wood", 0.2, "M500 walnut forend", "Smooth walnut forend from the hunting model. It covers more of the slide than the polymer one.", aimStability=0.5),
    stock("Polymer", "stock_polymer", 0.72, WRIST, "M500 polymer stock",
          "Black polymer shoulder stock with a rubber pad. Salt water and tropical damp do not swell it.", FULL_STOCK, recoilImpulse=-0.8, muzzleRise=-0.6, aimStability=4.0),
    stock("Wood", "stock_wood", 0.86, WRIST, "M500 walnut stock",
          "Walnut shoulder stock from the hunting model, with a rubber pad. Many police departments bought their shotguns with this one.", FULL_STOCK,
          recoilImpulse=-1.0, muzzleRise=-0.7, aimStability=4.0, aimSpeed=-0.5),
    stock("PistolGripOnly", "grip", 0.2, GRIP, "M500 pistol grip",
          "Polymer pistol grip that bolts on in place of the stock. The shotgun fits behind a car seat or in a boarding kit, but the shooter's wrists take the whole kick.",
          recoilImpulse=1.2, muzzleRise=1.5, aimStability=-3.0, aimSpeed=3.0),
    stock("Tactical", "grip_tactical", 0.88, GRIP, "M500 pistol-grip stock",
          "Pistol grip and carbine-style shoulder stock on a short aluminum tube. The arm that works the forend can pull the butt firmly into the shoulder.", FULL_STOCK, LATER,
          recoilImpulse=-0.6, muzzleRise=-1.0, aimStability=4.5, aimSpeed=1.0),
    dict(
        defName="HDG_M500_Choke_Breaching", slot="muzzle", massKg=0.12, requiredResearch=LATER,
        label="M500 breaching muzzle",
        description="Steel standoff tube pressed against a door beside the lock or hinge. Holes in its side let the gas escape while the shot goes into the wood.",
        layers=[layer("choke")], parents=[P("m500_muzzle", muzzle(MUZZLE_20), True)], muzzle=muzzle(69.55 + CHOKE_SHIFT),
        muzzleDevice=dict(flashSuppression=0.1, coneSpread=6, blastGainDb=1, jets=[(90, 0.35), (-90, 0.35)]),
        internalStats=dict(aimSpeed=-0.6, lengthExtensionMeters=0.067),
    ),
    dict(
        defName="HDG_M500_TopRail", slot="top_rail", massKg=0.07, requiredResearch=LATER,
        label="M500 receiver rail",
        description="Twelve-slot accessory rail screwed into the sight holes drilled in the top of the receiver.",
        layers=[layer("top_rail")], parents=[P("m500_top_rail", RAIL_SEAT, True)],
        sockets=[rail("picatinny_receiver_front", 8), rail("picatinny_receiver_rear", 2)],
    ),
    dict(
        defName="HDG_M500_RearSight", slot="rear_sight", massKg=0.05, requiredResearch=LATER,
        label="M500 ring rear sight",
        description="Large-aperture rear sight clamped to the receiver rail, with screws for windage and elevation. The eye centers the front blade in the ring without hunting for it.",
        layers=[layer("rear_sight")],
        parents=[P("picatinny_receiver_rear", rail_point(2), True, screws=[rail_point(1)],
                   clamp=(round(X(3.28 + SIGHT_SHIFT[0]), 1), round(X(8.9 + SIGHT_SHIFT[0]), 1)))],
        sight="IronRear",
    ),
]
MODERN = ["HelodHighAutomaticRifle"]
PARTS += [
    barrel("26", 26, MUZZLE_26, 1.1, "barrel_20", "M500 26-inch field barrel",
           "Barrel of the hunting model, with a ventilated rib that keeps the shimmer of a hot barrel out of the shooter's eye. It follows a bird smoothly and is a nuisance in a doorway.",
           shield=False, extra=[layer("barrel_rib"), layer("barrel_field_tip", offsetAdjust=(380, 0))],
           mechanicalPrecision=3.0, aimSpeed=-2.5, aimStability=1.5, momentOfInertia=0.006, lengthExtensionMeters=0.15),
    dict(
        defName="HDG_M500_HeatShield", slot="heat_shield", massKg=0.13, requiredResearch=BASIC, label="M500 heat shield",
        description="Slotted steel cover clamped over the barrel, a common sight on police and prison shotguns. It keeps fingers off hot steel when the gun changes hands in a hurry.",
        layers=[layer("heat_shield")], parents=[P("m500_heat_shield", SHIELD_SEAT, True)], internalStats=dict(aimStability=0.8, aimSpeed=-0.3)),
    dict(
        defName="HDG_M500_RailClamp", slot="side_rail", massKg=0.09, requiredResearch=MODERN, label="M500 barrel clamp rail",
        description="Short MIL-STD-1913 rail held to the side of the barrel by two clamps, for a light. The forend slides behind it, so the beam does not jump with every stroke.",
        layers=[layer("rail_clamp")], parents=[P("m500_barrel_clamp", CLAMP_SEAT, True)],
        sockets=[S("picatinny_handguard_side", CLAMP_SLOT, stepPixels=24.05, minStep=-3, maxStep=2, railTrack="hg_side", trackOriginStep=3)],
        internalStats=dict(aimSpeed=-0.2, momentOfInertia=0.001)),
    dict(
        defName="HDG_M500_ShellSleeve", slot="shell_carrier", massKg=0.28, requiredResearch=BASIC, reloadTimeFactor=0.9, label="M500 butt shell sleeve",
        description="Elastic sleeve on the butt that holds five shells in a row, brass down. They ride with the gun, so whoever picks it up at night has something to load it with.",
        layers=[layer("shell_cuff")], parents=[P("m500_butt", BUTT_SEAT, True)], internalStats=dict(aimSpeed=-0.4)),
]
OPTIONAL = {"HDG_M500_Barrel_26", "HDG_M500_HeatShield", "HDG_M500_RailClamp", "HDG_M500_ShellSleeve",
            "HDG_M500_Barrel_18", "HDG_M500_Barrel_20_Ghost", "HDG_M500_Magazine_5", "HDG_M500_Forend_Wood", "HDG_M500_Stock_Wood",
            "HDG_M500_Stock_PistolGripOnly", "HDG_M500_Stock_Tactical", "HDG_M500_Choke_Breaching", "HDG_M500_TopRail", "HDG_M500_RearSight"}
DEFAULT = [p["defName"] for p in PARTS if p["defName"] not in OPTIONAL]


# ---------------------------------------------------------------- clips
E, O, I, STEP = " EaseInOut", " EaseOut", " EaseIn", " Step"
FOREND_HAND = (1680, 500)                           # where the game rests the support hand (rear end of the hand room + 60 px)
FOREND_BACK = (FOREND_HAND[0] - TRAVEL, FOREND_HAND[1])
POUCH, BELOW = at(-9.0, 1.0), at(-5.2, 8.6)         # shells at the belt; a shell lined up under the loading port
LIFTED, HOME = at(-4.7, 12.6), at(2.6, 12.82)       # pushed up past the elevator, then forward into the tube
PALM = 34                                           # px the palm sits below the shell


def track(target, channel, *keys):
    items = "".join("<li>%g %g%s</li>" % (round(k[0], 3), k[1], k[2] if len(k) > 2 else "") for k in keys)
    return "      <li><target>%s</target><channel>%s</channel><keys>%s</keys></li>" % (target, channel, items)


def path(target, *keys):
    """keys: time, point, easing."""
    return [track(target, c, *[(k[0], round(k[1][i], 1)) + tuple(k[2:]) for k in keys]) for i, c in enumerate("xy")]


def clip(name, label, kind, length, tracks, events=(), variant=None, parts=(), comment=None, per_round=False, loop_start=None, loop_end=None):
    out = ["  <!-- %s -->" % comment] if comment else []
    out += ["  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", "    <defName>HDGA_M500_%s</defName>" % name,
            "    <label>%s</label>" % label, "    <family>M500</family>"]
    if parts:
        out.append("    <requiredParts>" + "".join("<li>%s</li>" % p for p in parts) + "</requiredParts>")
    out.append("    <kind>%s</kind>" % kind)
    if variant:
        out.append("    <variant>%s</variant>" % variant)
    out.append("    <length>%g</length>" % round(length, 3))
    if per_round:
        out.append("    <perRound>true</perRound>")
    if loop_start is not None:
        out.append("    <loopStart>%g</loopStart>" % round(loop_start, 3))
    if loop_end is not None:
        out.append("    <loopEnd>%g</loopEnd>" % round(loop_end, 3))
    out += ["    <tracks>"] + tracks + ["    </tracks>"]
    if events:
        out += ["    <events>"] + ["      <li><t>%g</t><name>%s</name></li>" % (round(t, 3), n) for t, n in events] + ["    </events>"]
    return out + ["  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", ""]


def loading(empty):
    """Per-round shell loading: 0..0.20 tilt into loading pose, 0.20..0.90 one shell into tube (RoundIn at 0.72), 0.90..end return/pump."""
    palm = lambda p: (p[0] - 18, p[1] + PALM)
    left = [(0, FOREND_HAND, E), (.2, palm(POUCH), O), (.42, palm(BELOW), E), (.56, palm(LIFTED), I),
            (.72, palm(HOME), E), (.82, palm(BELOW), E), (.9, palm(POUCH), E)]
    shell = [(.2, POUCH, O), (.42, BELOW, E), (.56, LIFTED, I), (.72, HOME, STEP)]
    seen = [(0, 0, STEP), (.2, 1, STEP), (.72, 0, STEP)]
    rot = [(0, 0, O), (.2, -9, E), (.56, -9, E), (.72, -11, E), (.82, -9, E), (.9, -9, E)]
    lift = [(0, 0, O), (.2, -14, E), (.56, -14, E), (.72, -19, E), (.82, -14, E), (.9, -14, E)]
    tracks, events = [], [(.72, "RoundIn")]
    if empty:
        end = 1.75
        left += [(1.1, FOREND_HAND, E), (1.32, FOREND_BACK, E), (1.4, FOREND_BACK, E), (1.62, FOREND_HAND)]
        tracks.append(track("weapon", "x", (0, 0), (1.1, 0, E), (1.32, -10, E), (1.4, -10, I), (1.62, 8, O), (end, 0)))
        tracks.append(track("pose", "carrier", (0, 0), (1.1, 0, E), (1.32, 1), (1.4, 1, E), (1.62, 0)))
        rot += [(1.1, -5, E), (1.32, -6.5, E), (1.4, -6, E), (1.62, 1.2, O), (end, 0)]
        lift += [(1.1, -8, E), (1.32, -10, E), (1.62, 2, O), (end, 0)]
        events.append((1.62, "RoundChambered"))
    else:
        end = 1.12
        left.append((end, FOREND_HAND))
        rot.append((end, 0))
        lift.append((end, 0))
    return end, [track("weapon", "rot", *rot), track("weapon", "y", *lift)] + tracks[:1] + [
        *path("hand:left", *left), *path("hand:round", *shell), track("hand:round", "visible", *seen)
    ] + tracks[1:], events


def write_clips(path_out):
    lines = ['<?xml version="1.0" encoding="utf-8"?>',
             "<!-- Generated by ArtSource/M500Vector/build_defs.py. Edit the script, not this file.",
             "     M500 pump stroke and per-round shell loading (2620x860 canvas, bore y 370, carrierTravel %d). The support hand works the" % TRAVEL,
             "     forend and feeds the tube; the firing hand stays on whichever stock is fitted, so no clip moves it. -->", "<Defs>"]
    lines += clip("Cycle", "M500 pump", "Cycle", .8, [
        track("weapon", "rot", (0, 0, E), (.12, -1, E), (.32, -3.5, E), (.4, -3, E), (.62, 1, O), (.8, 0)),
        track("weapon", "x", (0, 0, E), (.32, -10, E), (.4, -10, I), (.62, 8, O), (.8, 0)),
        *path("hand:left", (0, FOREND_HAND), (.12, FOREND_HAND, E), (.32, FOREND_BACK), (.4, FOREND_BACK, E), (.62, FOREND_HAND)),
        track("pose", "carrier", (0, 0), (.12, 0, E), (.32, 1), (.4, 1, E), (.62, 0))], [(.3, "Eject")])
    for shells, need in ((7, ()), (5, ("HDG_M500_Magazine_5",))):
        tail = "" if shells == 7 else "_5"
        kind = "" if shells == 7 else "short tube "
        for variant, empty in (("Tactical", False), ("Empty", True)):
            length, tracks, events = loading(empty)
            lines += clip("Reload" + variant + tail, "M500 %s%s" % (kind, "empty reload" if empty else "loading"), "Reload", length, tracks, events, variant, need,
                          "Per-round loading (loop 0.20..0.90, RoundIn at 0.72)." + (" Ends with one pump stroke." if empty else ""),
                          per_round=True, loop_start=0.20, loop_end=0.90)
    lines += clip("CheckChamber", "M500 chamber check", "Idle", 2.4, [
        track("weapon", "rot", (0, 0, E), (.5, -8, E), (1.7, -8, E), (2.3, 0)),
        track("weapon", "y", (0, 0, E), (.5, -8, E), (1.7, -8, E), (2.3, 0)),
        *path("hand:left", (0, FOREND_HAND), (.6, FOREND_HAND, E), (.85, (FOREND_HAND[0] - 57, 500)), (1.3, (FOREND_HAND[0] - 57, 500), E), (1.5, FOREND_HAND)),
        track("pose", "carrier", (0, 0), (.6, 0, E), (.85, .3), (1.3, .3, E), (1.5, 0))])
    lines.append("</Defs>")
    os.makedirs(os.path.dirname(path_out), exist_ok=True)
    with open(path_out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def compose(manifest_parts, canvas_px):
    """The factory gun on the whole canvas."""
    img = Image.new("RGBA", tuple(canvas_px), (0, 0, 0, 0))
    layers = [lay for part in PARTS if part["defName"] in DEFAULT for lay in part["layers"]]
    for lay in sorted(layers, key=lambda lay: LAYER[lay["role"]]):
        mp = manifest_parts[lay["key"]]
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (int(round(mp["x"])), int(round(mp["y"]))))
    return img


def write_icon(img):
    """The 1024 px item icon at GraphWeaponImage's scale (0.4 px per canvas px)."""
    gun = img.crop(img.getbbox())
    cells = max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    scale = 0.4 / cells
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M500_Assembled.png"), optimize=True)


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=os.path.join(DEFS, "GraphParts_M500.xml"), tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M500Vector/build_defs.py")
    write_clips(os.path.join(DEFS, "Animations", "GraphAnims_M500.xml"))
    write_icon(compose(man["parts"], man["canvas_px"]))
    print("mass %.2f kg" % sum(p["massKg"] for p in PARTS if p["defName"] in DEFAULT))
    drawn = {lay["key"] for p in PARTS for lay in p["layers"]}
    assert drawn == set(man["parts"]), drawn ^ set(man["parts"])


if __name__ == "__main__":
    main()
