"""Write the M79's graph part Defs, frame, loading clip, Korean text and item icon from the extracted art's manifest.json.

Points are gun centimetres measured on the model, turned into canvas pixels by make_svg.py's X and Y.

Usage, after make_svg.py and svg_extract.py M79:
    python -P ArtSource/M79Vector/build_defs.py
"""
import json
import math
import os
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from make_svg import BORE_U, BREECH, FULCRUM, K, MUZZLE, OPEN_DEG, SIGHT_DEG, SIGHT_PIN, TRIGGER_PIN, X, Y  # noqa: E402

DEFS = os.path.join(REPO, "Defs", "ColdWar", "ModularGraph")
TEX = "Weapons/ModularGraph/M79/"
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "M79")
KOREAN = os.path.join(REPO, "Languages", "Korean (한국어)", "DefInjected")
NS = "Helodrace.ModernWar.ModularGraph."

# Draw order, bottom first. A grenade or case (ROUND_LAYER) lies over the lugs and inside the tube, so it shows only
# behind the opened breech.
LAYER = {"trigger": 1, "barrel_lugs": 2, "barrel": 3, "sight": 3.2, "sight_knob": 3.4, "body": 4, "latch": 5}
ROUND_LAYER = 2.5
LATCH_PUSH = 9          # px: the thumb piece swings toward the viewer and looks this much shorter

at = lambda f, u: (round(X(f), 1), round(Y(u), 1))
PIN = at(*FULCRUM)


def opened(f, u, share=1.0):
    """Gun point of a barrel-group point with the barrel swung open by ``share``."""
    a = math.radians(OPEN_DEG * share)
    x, y = f - FULCRUM[0], u - FULCRUM[1]
    return FULCRUM[0] + x * math.cos(a) + y * math.sin(a), FULCRUM[1] - x * math.sin(a) + y * math.cos(a)


MOUTH = opened(BREECH, BORE_U)

PARTS = [
    dict(
        defName="HDG_M79_Body", slot="receiver", actsAs=["bolt", "trigger_group", "stock", "pistol_grip"], required=True, massKg=1.75, burst=1,
        label="M79 receiver and stock",
        description="Steel receiver with a flat standing breech, set in a one-piece walnut stock with a thick rubber pad. The thumb latch on top holds the barrel shut; opening the barrel cocks the hammer inside.",
        ejectionPort=at(*MOUTH), chamberRound=at(BREECH + 2.3, BORE_U), firingHand=at(-10.6, 5.6),
        stock=dict(adjustable=False, retractedSupport=0.9, extendedSupport=0.9, retractedLengthMeters=0.3, extendedLengthMeters=0.3),
        internalStats=dict(aimStability=1),
        layers=[L("g_m79_trigger", "trigger", "Trigger", at(*TRIGGER_PIN)), L("g_m79_body", "body"), L("g_m79_latch", "latch", "ChargingHandle")],
        sockets=[S("m79_fulcrum", PIN)],
    ),
    dict(
        defName="HDG_M79_Barrel", slot="barrel", actsAs=["handguard"], required=True, massKg=1.18, barrelLengthInches=14, capacity=1,
        label="M79 barrel and fore-end",
        description="Short, wide aluminum barrel for 40×46mm grenades, joined to a walnut fore-end. Both tip down together on the fulcrum pin at the front of the receiver. A ladder leaf sight lies folded along the top of the barrel and is raised to aim.",
        muzzle=at(MUZZLE, BORE_U), sight="IronFront", ironPair=True,
        extraXml=["<supportHand>%g~%g</supportHand>" % (round(X(15)), round(X(26))), "<supportHandHeight>%g~%g</supportHandHeight>" % (round(Y(6.67)), round(Y(3.9))),
                  "<handSurface>Smooth</handSurface>"],
        layers=[L("g_m79_barrel_lugs", "barrel_lugs", "Lever", PIN, swing=OPEN_DEG), L("g_m79_sight", "sight", "FoldingSight", at(*SIGHT_PIN), swing=-SIGHT_DEG),
                L("g_m79_sight_knob", "sight_knob", "Lever", PIN, swing=OPEN_DEG), L("g_m79_barrel", "barrel", "Lever", PIN, swing=OPEN_DEG)],
        parents=[P("m79_fulcrum", PIN, True)],
    ),
]
KO_PARTS = {
    "HDG_M79_Body": ("M79 총몸과 개머리판", "약실 뒤를 평평하게 막는 강철 총몸을 두꺼운 고무판을 댄 일체형 호두나무 개머리판에 끼웠습니다. 위쪽의 엄지 걸쇠가 총열을 잠그며, 총열을 꺾으면 안쪽의 공이치기가 젖혀집니다."),
    "HDG_M79_Barrel": ("M79 총열과 앞총대", "40×46mm 유탄을 쏘는 짧고 굵은 알루미늄 총열에 호두나무 앞총대를 붙였습니다. 총몸 앞쪽의 축을 중심으로 둘이 함께 꺾입니다. 총열 위에 접어 둔 사다리형 가늠자는 조준할 때 세웁니다."),
}

# The M203's grenade pictures (graph scale, lying tip forward): projectile, picture, length in canvas px.
ROUNDS = [("HD_40mmM381HE_Proj", "M381HE", 233), ("HD_40mmM441HE_Proj", "M441", 234), ("HD_40mmXM1060_Proj", "XM1060", 319), ("HD_40mmM433HEDP_Proj", "M433HEDP", 234),
          ("HD_40mmM576Pellet_Proj", "M576MP", 159), ("HD_40mmM651CS_Proj", "M651CS", 274), ("HD_40mmSponge_Proj", "Sponge", 231)]
LONGEST = max(r[2] for r in ROUNDS) / K / 2


def frame_xml():
    rounds = "\n".join("      <li><projectile>%s</projectile><texPath>Weapons/ModularGraph/AR15/HDG_AR15_Grenade_%s</texPath><size>%d,103</size><rotation>0</rotation></li>" % r
                       for r in ROUNDS)
    # M406-class grenade: 0.17 kg at 75 m/s from the 14-inch barrel
    joules, velocity = 0.5 * 0.17 * 75 ** 2, 75 / (14 / 20) ** 0.18
    return f'''<?xml version="1.0" encoding="utf-8"?>
<!-- M79: animation-only graph gun drawn from the World of Guns model. Generated by ArtSource/M79Vector/build_defs.py. Edit the script, not this file. -->
<Defs>
  <Helodrace.ModernWar.ModularGraph.GraphWeaponFrameDef>
    <defName>HDG_Frame_M79</defName>
    <label>M79 grenade launcher</label>
    <weapon>HD_Gun_M79_Weapon</weapon>
    <family>M79</family>
    <!-- Animation-only gun: the body and the tipping barrel group, nothing to swap at the bench. -->
    <moddable>false</moddable>
    <roundsPerMinute>60</roundsPerMinute>
    <internalStats>
      <recoilImpulse>5</recoilImpulse>
      <muzzleRise>4.5</muzzleRise>
      <aimSpeed>65</aimSpeed>
      <aimStability>60</aimStability>
      <mechanicalPrecision>45</mechanicalPrecision>
      <momentOfInertia>0.04</momentOfInertia>
      <identificationDistanceMeters>200</identificationDistanceMeters>
      <receiverLengthMeters>0.15</receiverLengthMeters>
      <naturalSupport>0.15</naturalSupport>
      <massPositionMeters>0</massPositionMeters>
    </internalStats>
    <!-- Nothing slides with a shot. The loading clip's handle channel moves only the latch, forward (negative travel). -->
    <carrierTravel>-{LATCH_PUSH}</carrierTravel>
    <automaticBurstShots>1</automaticBurstShots>
    <casingTexPath>Weapons/ColdWar/Projectiles/40mmLow/HD_40MMLow_cartridge</casingTexPath>
    <casingRotation>90</casingRotation>
    <casingSize>{CASE_SIZE[0]},{CASE_SIZE[1]}</casingSize>
    <casingSourceRect>{CASE_RECT[0]},{CASE_RECT[1]},{CASE_RECT[2]},{CASE_RECT[3]}</casingSourceRect>
    <ejectionStyle>TopUp</ejectionStyle>
    <ejectOnReloadOnly>true</ejectOnReloadOnly>
    <!-- Inside the tube (3), over the lugs behind it (2). -->
    <chamberLayer>{ROUND_LAYER}</chamberLayer>
    <loadRoundLayer>{ROUND_LAYER}</loadRoundLayer>
    <loadRounds>
{rounds}
    </loadRounds>
    <!-- 40×46mm low velocity: 0.17 kg at 75 m/s from 14 inches, carried back to a 20-inch barrel. -->
    <cartridge>
      <boreMm>40</boreMm>
      <energy>{joules / 1806:.2f}</energy>
      <velocityMs>{velocity:.0f}</velocityMs>
      <bulletLengthMm>55</bulletLengthMm>
    </cartridge>
    <defaultParts>
      <li>HDG_M79_Body</li>
      <li>HDG_M79_Barrel</li>
    </defaultParts>
  </Helodrace.ModernWar.ModularGraph.GraphWeaponFrameDef>
</Defs>
'''


# The coloured part of the case picture (it has a baked black border), drawn as wide as the grenades above.
CASE_RECT = (88, 87, 79, 92)
CASE_SIZE = (103, 120)


# ---------------------------------------------------------------- the loading clip, in shares of the reload
LATCHED, OPEN, CASE_OUT, POUCH, LINED_UP, PUSHED, SHUT = 0.13, 0.27, 0.40, 0.52, 0.66, 0.76, 0.93


def track(target, channel, *keys):
    items = "".join("<li>%g %g%s</li>" % (round(k[0], 3), round(k[1], 2), " " + k[2] if len(k) > 2 else "") for k in keys)
    return "      <li><target>%s</target><channel>%s</channel>\n        <keys>%s</keys></li>" % (target, channel, items)


def path(target, *keys):
    """keys: time, gun point, easing."""
    return [track(target, c, *[(k[0], at(*k[1])[i]) + tuple(k[2:]) for k in keys]) for i, c in enumerate("xy")]


def behind(cm):
    """A point on the opened bore's axis, ``cm`` behind the breech (negative: inside)."""
    return opened(BREECH - cm, BORE_U)


def clip_xml():
    E, O, I = "EaseInOut", "EaseOut", "EaseIn"
    wrist, thumb, fore, belt = (-10.6, 5.6), (-4.2, 10.9), (20, 3.4), (-10, 16.5)
    swing = lambda t0, t1, s0, s1: [(t0 + (t1 - t0) * i / 6, opened(*fore, s0 + (s1 - s0) * (i / 6) ** 2)) for i in range(7)]
    palm = lambda p: (p[0] - 1.6, p[1] - 1.6)
    left = [(0, fore)] + swing(LATCHED + .02, OPEN, 0, 1)
    left[-1] += (E,)
    left += [(CASE_OUT - .04, behind(.4), O), (CASE_OUT, behind(4), E), (POUCH, palm(belt), E), (LINED_UP, palm(behind(LONGEST + .6)), I),
             (PUSHED, behind(.3), E), (.83, opened(*fore), I)] + swing(.83, SHUT, 1, 0)[1:] + [(1, fore)]
    tracks = path("hand:right", (0, wrist, E), (.09, thumb), (.19, thumb, E), (.28, wrist)) + path("hand:left", *left)
    tracks += path("hand:round", (POUCH, belt, E), (LINED_UP, behind(LONGEST + .6), I), (PUSHED, behind(-LONGEST - .3)))
    tracks += [
        track("hand:round", "rot", (POUCH, 0, E), (LINED_UP, OPEN_DEG)),
        track("hand:round", "visible", (0, 0, "Step"), (POUCH, 1, "Step"), (PUSHED, 0, "Step")),
        track("pose", "handle", (0, 0), (.09, 0, O), (LATCHED, 1), (.19, 1, E), (.23, 0), (SHUT - .02, 0, O), (SHUT, .7, E), (.97, 0)),
        track("pose", "lever", (0, 0), (LATCHED + .02, 0, I), (OPEN, 1, O), (OPEN + .025, .95, I), (OPEN + .05, 1), (.83, 1, I), (SHUT, 0)),
        track("weapon", "rot", (0, 0, E), (.10, -5, E), (OPEN, -9, E), (LINED_UP, -9, E), (PUSHED, -7, E), (.83, -9, I), (SHUT, -2, O), (.96, 1.5, E), (1, 0)),
        track("weapon", "y", (0, 0, E), (.10, -8, E), (OPEN, -4, E), (.83, -8, I), (SHUT, 3, E), (1, 0)),
    ]
    events = [(CASE_OUT, "Eject"), (PUSHED, "RoundIn"), (SHUT, "RoundChambered")]
    return ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/M79Vector/build_defs.py. Edit the script, not this file.\n'
            '     The right thumb pushes the latch, the barrel and fore-end drop %d degrees about the fulcrum pin, the left hand draws the spent case,\n'
            '     slides a grenade down the bore and swings the barrel shut. Stretched over the launcher\'s reloadTicks. -->\n<Defs>\n'
            '  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>\n    <defName>HDGA_M79_Reload</defName>\n    <label>M79 loading</label>\n'
            '    <family>M79</family>\n    <kind>Reload</kind>\n    <length>1</length>\n    <tracks>\n%s\n    </tracks>\n    <events>\n%s\n    </events>\n'
            '  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>\n</Defs>\n'
            % (OPEN_DEG, "\n".join(tracks), "\n".join("      <li><t>%g</t><name>%s</name></li>" % e for e in events)))


def write(path_out, text):
    os.makedirs(os.path.dirname(path_out), exist_ok=True)
    with open(path_out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def korean(def_type, name, entries):
    write(os.path.join(KOREAN, NS + def_type, name), '<?xml version="1.0" encoding="utf-8"?>\n<LanguageData>\n'
          + "".join("  <%s>%s</%s>\n" % (k, v, k) for k, v in entries) + "</LanguageData>\n")


def write_icon(man):
    """The 1024 px item icon at GraphWeaponImage's scale (0.4 px per canvas px)."""
    img = Image.new("RGBA", tuple(man["canvas_px"]), (0, 0, 0, 0))
    for lay in sorted((lay for p in PARTS for lay in p["layers"]), key=lambda lay: LAYER[lay["role"]]):
        mp = man["parts"][lay["key"]]
        img.alpha_composite(Image.open(os.path.join(TEX_DIR, mp["file"])).convert("RGBA"), (mp["x"], mp["y"]))
    gun = img.crop(img.getbbox())
    gun = gun.resize((round(gun.width * 0.4), round(gun.height * 0.4)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(TEX_DIR, "HDG_M79_Assembled.png"), optimize=True)


def main():
    with open(os.path.join(TEX_DIR, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    write_parts_xml(PARTS, man["parts"], out=os.path.join(DEFS, "GraphParts_M79.xml"), tex=TEX, family="M79", layer_order=LAYER,
                    generator="ArtSource/M79Vector/build_defs.py")
    write(os.path.join(DEFS, "GraphWeapons_M79.xml"), frame_xml())
    write(os.path.join(DEFS, "Animations", "GraphAnims_M79.xml"), clip_xml())
    korean("GraphWeaponPartDef", "GraphParts_M79.xml", [(d + s, t) for d, text in KO_PARTS.items() for s, t in zip((".label", ".description"), text)])
    korean("GraphWeaponFrameDef", "GraphWeapons_M79.xml", [("HDG_Frame_M79.label", "M79 유탄발사기")])
    korean("GraphWeaponAnimDef", "GraphAnims_M79.xml", [("HDGA_M79_Reload.label", "M79 유탄발사기 장전")])
    write_icon(man)
    assert {lay["key"] for p in PARTS for lay in p["layers"]} == set(man["parts"])


if __name__ == "__main__":
    main()
