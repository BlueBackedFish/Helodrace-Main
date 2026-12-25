"""Write the M32A1's graph parts, frame, reload clip and item icon from ArtSource/FullTextures/Weapons/ModularGraph/M32/manifest.json.

Points are gun centimetres measured on the model, turned into canvas pixels by make_svg.py's X and Y. The weapon and its frame
(GraphWeapons_M32.xml) are written by hand.

Usage:
    python -P ArtSource/M32Vector/build_defs.py
"""
import json
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from make_svg import MUZZLE, TRIGGER_PIN, X, Y  # noqa: E402

DEFS = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")
TEX = "Weapons/ModularGraph/M32/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M32")
FAMILY = "M32"

# Draw order, bottom first. The loose grenade (10.5, GraphWeapons_M32.xml) slides in behind the cylinder.
LAYER = {"trigger": 8, "frame": 10, "cylinder_turn": 11, "cylinder": 12, "sight": 13, "guard": 14, "rear": 15}

at = lambda f, u: (round(X(f), 1), round(Y(u), 1))
CYLINDER_SEAT, REAR_SEAT, TRIGGER_SEAT, SIGHT_SEAT = at(-7.5, 11.73), at(-15.5, 20.48), at(*TRIGGER_PIN), at(-7.9, 22.3)
RESEARCH = ["HelodLowVelocityGrenades"]


def layer(name, role=None, motion=None, pivot=None):
    return L("g_m32_" + name, role or name, motion, pivot)


PARTS = [
    dict(
        defName="HDG_M32_Frame", slot="receiver", actsAs=["barrel", "handguard"], required=True, massKg=2.7, barrelLengthInches=8, requiredResearch=RESEARCH,
        label="M32A1 frame and barrel",
        description="Rifled 8-inch barrel in a forend with four accessory rails, front frame ring and vertical grip. A steel tube runs back over the cylinder and carries the rail and the rear half of the launcher.",
        layers=[layer("frame")],
        sockets=[S("m32_cylinder", CYLINDER_SEAT, 2), S("m32_rear", REAR_SEAT), S("m32_rail", SIGHT_SEAT),
                 # not on the rear frame: a clip that hides a part hides what hangs on it too
                 S("m32_trigger", TRIGGER_SEAT, 2)],
        ejectionPort=at(-17.5, 9.6), chamberRound=at(-15.0, 18.1), muzzle=at(MUZZLE, 15.98),
        extraXml=["<supportHand>%d~%d</supportHand>" % (at(8.4, 0)[0], at(12.6, 0)[0]),
                  "<supportHandHeight>%d~%d</supportHandHeight>" % (at(0, 11.0)[1], at(0, 5.5)[1]), "<handSurface>Smooth</handSurface>"],
    ),
    dict(
        defName="HDG_M32_Cylinder", slot="magazine", actsAs=["bolt"], required=True, massKg=1.75, capacity=6, blowback=True, requiredResearch=RESEARCH,
        label="M32A1 six-chamber cylinder",
        description="Fluted aluminum cylinder with six long chambers and a coil spring at its core. Gas from each shot frees the stop, and the spring turns the next chamber into line.",
        layers=[layer("cylinder")], parents=[P("m32_cylinder", CYLINDER_SEAT, True)],
    ),
    # The cylinder half a chamber further round, under the other one: a clip that hides the first shows this one.
    dict(
        defName="HDG_M32_CylinderTurned", slot="cylinder_turned", required=True, massKg=0, requiredResearch=RESEARCH,
        label="M32A1 cylinder between chambers",
        description="The cylinder seen while it turns from one chamber to the next.",
        layers=[layer("cylinder_turn")], parents=[P("m32_cylinder", CYLINDER_SEAT, True)],
    ),
    dict(
        defName="HDG_M32_Rear", slot="stock", actsAs=["pistol_grip"], required=True, massKg=1.95, requiredResearch=RESEARCH,
        label="M32A1 rear frame and stock",
        description="Recoil plate, trigger housing, pistol grip and a sliding stock on a jointed tube in one assembly. Unlatched, it swings sideways about the top tube and clears the back of the cylinder.",
        layers=[layer("rear", motion="BoltCarrier")], liftedLayers=[layer("rear_open", "rear", "BoltCarrier")],
        parents=[P("m32_rear", REAR_SEAT, True)],
        firingHand=at(-27.3, 7.3),
        stock=dict(adjustable=False, retractedSupport=0.8, extendedSupport=0.8, retractedLengthMeters=0.34, extendedLengthMeters=0.34),
    ),
    # Its lifted picture is the whole rear frame half way round; the clip shows it alone for a moment between shut and open.
    dict(
        defName="HDG_M32_TriggerGuard", slot="trigger_guard", required=True, massKg=0.05, requiredResearch=RESEARCH,
        label="M32A1 trigger guard",
        description="Bent steel strap between the pistol grip and the recoil plate.",
        layers=[layer("guard", motion="BoltCarrier")], liftedLayers=[layer("rear_half", "rear", "BoltCarrier")],
        parents=[P("m32_trigger", TRIGGER_SEAT, True)],
    ),
    dict(
        defName="HDG_M32_Trigger", slot="trigger_group", required=True, massKg=0.05, burst=1, requiredResearch=RESEARCH,
        label="M32A1 trigger",
        description="Double-action trigger. One long pull cocks and drops the firing pin, so a dud can simply be struck again.",
        layers=[layer("trigger", motion="Trigger", pivot=TRIGGER_SEAT)], parents=[P("m32_trigger", TRIGGER_SEAT, True)],
    ),
    dict(
        defName="HDG_M32_Sight", slot="optic", required=True, massKg=0.5, requiredResearch=RESEARCH,
        label="M32A1 grenade sight",
        description="Reflex sight on a range quadrant. The shooter tilts it to the distance and lays the lit dot on the target.",
        layers=[layer("sight")], parents=[P("m32_rail", SIGHT_SEAT, True)], sight="Reflex",
    ),
]

# ---------------------------------------------------------------- clip
E, O, I, STEP = " EaseInOut", " EaseOut", " EaseIn", " Step"
LOOP, LOOP_END, LENGTH = 1.25, 2.42, 3.67           # 75 ticks open, 70 a round, 75 shut (CompProperties_M79Launcher)
FOREGRIP = at(10.4, 8.0)
GRIP, GRIP_HALF, GRIP_OPEN = at(-27.3, 7.3), at(-27.3, 11.2), at(-27.3, 20.4)
CHAMBER = 9.6                                       # height of the near lower chamber
POUCH, BEHIND, HOME = at(-26.0, -3.0), at(-22.5, CHAMBER), at(-8.4, CHAMBER)
PALM = 5.0                                          # cm the hand sits behind the grenade's middle


def track(target, channel, *keys):
    items = "".join("<li>%g %g%s</li>" % (round(k[0], 3), k[1], k[2] if len(k) > 2 else "") for k in keys)
    return "      <li><target>%s</target><channel>%s</channel><keys>%s</keys></li>" % (target, channel, items)


def path(target, *keys):
    """keys: time, point, easing."""
    return [track(target, c, *[(k[0], round(k[1][i], 1)) + tuple(k[2:]) for k in keys]) for i, c in enumerate("xy")]


def reload_clip():
    half, full = .34, .42                           # the rear frame is half way round, then clear
    shut_half, shut = 2.86, 2.94
    palm = lambda p: (p[0] - PALM * 24.05, p[1])
    rear_of = lambda u: at(-16.5, u)
    a, b, c = LOOP + .5, LOOP + .82, LOOP + .9      # behind the chamber, home, let go
    wind = [(.86 + .06 * i, i % 2) for i in range(6)]
    tilt = -14                                      # muzzle up: the empties slide out backward
    tracks = [
        track("weapon", "rot", (0, 0, E), (.24, -5, E), (half, -8, E), (.56, tilt, E), (.8, tilt, E), (1.0, -8, E), (b - .06, -8, E), (b + .03, -9.5, E),
              (b + .16, -8, E), (LOOP_END, -8, E), (shut_half, -6, I), (shut, 3, O), (3.2, 0)),
        track("weapon", "y", (0, 0, E), (.24, -8, E), (.56, -20, E), (1.0, -12, E), (LOOP_END, -12, E), (shut_half, -8, I), (shut, 4, O), (3.2, 0)),
        track("pose", "lift", (0, 0, STEP), (half, 1, STEP), (shut, 0, STEP)),
        # shut: rear, guard and trigger; half way: the guard's lifted picture alone; open: the rear's lifted picture alone
        track("slot:stock", "visible", (0, 1, STEP), (half, 0, STEP), (full, 1, STEP), (shut_half, 0, STEP), (shut, 1, STEP)),
        track("slot:trigger_guard", "visible", (0, 1, STEP), (full, 0, STEP), (shut_half, 1, STEP)),
        track("slot:trigger_group", "visible", (0, 1, STEP), (half, 0, STEP), (shut, 1, STEP)),
        # winding the spring: the cylinder turns under the fingers
        track("slot:magazine", "visible", (0, 1, STEP), *[(t, v, STEP) for t, v in wind]),
        *path("hand:left", (0, FOREGRIP)),
        *path("hand:right", (0, GRIP), (.2, GRIP, I), (half, GRIP_HALF), (full, GRIP_OPEN, E), (.6, GRIP_OPEN, E), (.8, rear_of(14.5), E), (1.0, rear_of(6.5), E),
              (1.12, rear_of(6.5), E), (LOOP, palm(POUCH), O), (a, palm(BEHIND), I), (b, palm(HOME)), (c, palm(HOME), E),
              (LOOP_END, palm(POUCH), E), (2.72, GRIP_OPEN, I), (shut_half, GRIP_HALF), (shut, GRIP)),
        *path("hand:round", (LOOP, POUCH, O), (a, BEHIND, I), (b, HOME)),
        track("hand:round", "rot", (LOOP, -35, O), (a, 0)),
        track("hand:round", "visible", (0, 0, STEP), (LOOP + .02, 1, STEP), (b, 0, STEP)),
    ]
    events = [(round(.6 + .025 * i, 3), "Eject") for i in range(6)] + [(shut, "RoundChambered")]
    return tracks, events


def write_clips(path_out):
    tracks, events = reload_clip()
    lines = ['<?xml version="1.0" encoding="utf-8"?>',
             "<!-- Generated by ArtSource/M32Vector/build_defs.py. Edit the script, not this file.",
             "     The rear frame swings aside about the top tube, the empties slide out of the raised gun, the cylinder is wound by hand, one",
             "     grenade goes in per loop, and the frame swings shut. -->", "<Defs>",
             "  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", "    <defName>HDGA_M32_Reload</defName>", "    <label>M32A1 loading</label>",
             "    <family>M32</family>", "    <kind>Reload</kind>", "    <variant>Any</variant>", "    <length>%g</length>" % LENGTH,
             "    <perRound>true</perRound>", "    <loopStart>%g</loopStart>" % LOOP, "    <loopEnd>%g</loopEnd>" % LOOP_END, "    <tracks>"]
    lines += tracks + ["    </tracks>", "    <events>"] + ["      <li><t>%g</t><name>%s</name></li>" % e for e in events] + ["    </events>"]
    lines += ["  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>", "</Defs>"]
    with open(path_out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")


def write_icon(man):
    """The 1024 px item icon at GraphWeaponImage's scale (0.4 px per canvas px)."""
    img = Image.new("RGBA", tuple(man["canvas_px"]), (0, 0, 0, 0))
    for lay in sorted((lay for p in PARTS for lay in p["layers"]), key=lambda lay: LAYER[lay["role"]]):
        mp = man["parts"][lay["key"]]
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (mp["x"], mp["y"]))
    gun = img.crop(img.getbbox())
    scale = 0.4 / max(1.0, (max(gun.size) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M32_Assembled.png"), optimize=True)


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=os.path.join(DEFS, "GraphParts_M32.xml"), tex=TEX, family=FAMILY, layer_order=LAYER,
                    generator="ArtSource/M32Vector/build_defs.py")
    write_clips(os.path.join(DEFS, "Animations", "GraphAnims_M32.xml"))
    write_icon(man)
    print("mass %.2f kg" % sum(p["massKg"] for p in PARTS))
    drawn = {lay["key"] for p in PARTS for lay in p["layers"] + p.get("liftedLayers", [])}
    assert drawn == set(man["parts"]), drawn ^ set(man["parts"])


if __name__ == "__main__":
    main()
