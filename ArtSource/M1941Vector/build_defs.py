"""After legacy_anim.py art: the clip pictures, the weapon Def, the parts and frame, the two reload clips and the Korean
text of the M1941.   python -P ArtSource/M1941Vector/build_defs.py"""
import os
import re
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))
import legacy_anim as la  # noqa: E402
from publish_textures import full_path, game_rect  # noqa: E402

OUT = os.path.join(REPO, "Defs", "GreatWar", "ModularGraph")
WEAPON = os.path.join(OUT, "GraphWeapons_M1941.xml")
TEX = "Weapons/ModularGraph/M1941/"
BALL = "Weapons/GreatWar/Ammo/3006/HD_3006_"
ROUNDS = ["M2Ball", "M2AP", "M1Tracer", "M1Ball"]
STEP = 10          # canvas px between the rounds of a clip: seen from the side they lie almost behind each other
CLIP = ("#4f5154", "#717377")   # the clip's two flat tones

THING = """  <ThingDef ParentName="BaseMakeableGun">
    <defName>HD_Gun_M1941_Weapon</defName>
    <label>M1941 rifle</label>
    <description>A semi-automatic rifle that works by the recoil of its own barrel, issued in small numbers to Marine raiders and parachutists. Its ten-round rotary magazine is filled from the clips of the M1903 through a port on the right side, even while the bolt is closed on a loaded chamber.</description>
    <weaponTags>
      <li>HD_GreatWarMarineRifle</li>
    </weaponTags>
    <graphicData>
      <!-- The texPath image is the item icon; on the map the gun is drawn from its parts. -->
      <texPath>Weapons/ModularGraph/M1941/HDG_M1941_Assembled</texPath>
      <graphicClass>Helodrace.ModernWar.ModularGraph.Graphic_GraphModularWeapon</graphicClass>
      <drawSize>(1.25,1.25)</drawSize>
    </graphicData>
    <soundInteract>Interact_Rifle</soundInteract>
    <statBases>
      <WorkToMake>48000</WorkToMake>
      <Mass>4.31</Mass>
      <AccuracyTouch>0.55</AccuracyTouch>
      <AccuracyShort>0.72</AccuracyShort>
      <AccuracyMedium>0.84</AccuracyMedium>
      <AccuracyLong>0.75</AccuracyLong>
      <RangedWeapon_Cooldown>1.45</RangedWeapon_Cooldown>
    </statBases>
    <costList>
      <Steel>90</Steel>
      <HD_GeneralMachinePart>8</HD_GeneralMachinePart>
    </costList>
    <recipeMaker Inherit="False" IsNull="True" />
    <comps>
      <li Class="Helodrace.ModernWar.ModularGraph.CompProperties_GraphModularWeapon" />
      <li Class="Helodrace.CompProperties_SharpshooterWeapon">
        <altVerbIndex>1</altVerbIndex>
        <altCooldownMultiplier>1.0</altCooldownMultiplier>
        <altModeLabelKey>HD_SharpshooterMode_DoubleTap</altModeLabelKey>
        <modeDescriptionKey>HD_SharpshooterMode_DoubleTap_Desc</modeDescriptionKey>
      </li>
    </comps>
    <verbs>
      <li>
        <verbClass>Verb_Shoot</verbClass>
        <hasStandardCommand>true</hasStandardCommand>
        <defaultProjectile>HD_Bullet_3006M2Ball_Proj</defaultProjectile>
        <warmupTime>1.05</warmupTime>
        <range>34.9</range>
        <burstShotCount>1</burstShotCount>
        <muzzleFlashScale>0</muzzleFlashScale>
      </li>
      <li>
        <verbClass>Verb_Shoot</verbClass>
        <hasStandardCommand>false</hasStandardCommand>
        <defaultProjectile>HD_Bullet_3006M2Ball_Proj</defaultProjectile>
        <warmupTime>0.5</warmupTime>
        <range>18.9</range>
        <burstShotCount>2</burstShotCount>
        <ticksBetweenBurstShots>18</ticksBetweenBurstShots>
        <muzzleFlashScale>0</muzzleFlashScale>
      </li>
    </verbs>
    <tools>
      <li>
        <label>stock</label>
        <capacities>
          <li>Blunt</li>
        </capacities>
        <power>9</power>
        <cooldownTime>2</cooldownTime>
      </li>
    </tools>
    <modExtensions>
      <li Class="Helodrace.FacilityRequirementExtension"><requirements><HD_Turning>2</HD_Turning><HD_Milling>1</HD_Milling></requirements></li>
      <!-- Two five-round clips, one after the other: slower than the M1's single eight-round clip. -->
      <li Class="Helodrace.PersonalMagazineExtension"><capacity>10</capacity><reloadSeconds>3.2</reloadSeconds><cycleSeconds>0.3</cycleSeconds><altCycleSeconds>0.2</altCycleSeconds><warmupFactor>1.4</warmupFactor></li>
    </modExtensions>
  </ThingDef>
"""

KO_THING = """<?xml version="1.0" encoding="utf-8"?>
<LanguageData>
  <HD_Gun_M1941_Weapon.label>M1941 소총</HD_Gun_M1941_Weapon.label>
  <HD_Gun_M1941_Weapon.description>총열이 물러나는 반동으로 작동하는 반자동 소총입니다. 해병 기습대와 공수부대에 소량 지급되었습니다. 10발들이 회전식 탄창은 오른쪽 장전구에 M1903용 클립을 끼워 채우며, 약실에 탄이 든 채 노리쇠가 닫혀 있어도 장전할 수 있습니다.</HD_Gun_M1941_Weapon.description>
  <HD_Gun_M1941_Weapon.tools.0.label>개머리판</HD_Gun_M1941_Weapon.tools.0.label>
</LanguageData>
"""
KO_ANIM = """<?xml version="1.0" encoding="utf-8"?>
<LanguageData>
  <HDGA_M1941_ReloadTactical.label>M1941 소총 5발 클립 보충</HDGA_M1941_ReloadTactical.label>
  <HDGA_M1941_ReloadEmpty.label>M1941 소총 클립 두 개 장전</HDGA_M1941_ReloadEmpty.label>
</LanguageData>
"""


def clip_picture(kind):
    """Five rounds in their clip, tip up, each a little to the right of the one behind it. Returns the texture
    path, its size on the canvas and the box in the 256 px picture."""
    src = BALL + kind
    (w, h), (x, y, sw, sh) = la.load_round(src)
    art = Image.open(os.path.join(REPO, "Textures", src + ".png")).convert("RGBA").crop((x, y, x + sw, y + sh))
    art = art.resize((round(w), round(h)), Image.LANCZOS)
    pw, ph = art.width + 4 * STEP, art.height + 3
    im = Image.new("RGBA", (pw, ph), (0, 0, 0, 0))
    for i in range(5):
        im.alpha_composite(art, (i * STEP, 0))
    d = ImageDraw.Draw(im)
    d.rectangle([0, ph - 19, pw - 1, ph - 1], fill=CLIP[0])
    d.rectangle([0, ph - 13, pw - 1, ph - 6], fill=CLIP[1])
    full = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    ox, oy = (256 - pw) // 2, (256 - ph) // 2
    full.alpha_composite(im, (ox, oy))
    name = "HDG_M1941_Clip_" + kind
    full.save(full_path(TEX + name), optimize=True)
    return TEX + name, (pw, ph), (ox, oy, pw, ph)


def K(*pairs):
    return "".join("<li>%s</li>" % p for p in pairs)


def track(target, channel, keys):
    return "      <li>\n        <target>%s</target><channel>%s</channel>\n        <keys>%s</keys>\n      </li>\n" % (target, channel, K(*keys))


# canvas points
GRIP, FORE = (735, 239), (1690, 211)
PORT_X, SEAT_Y, IN_Y = 1339, 172, 262   # clip centre at the port's lips, and the rounds down in the magazine
OPEN = 56                                # the cover pushed in, behind the magazine housing
KNOB = (1430, 139)


def load_clip(t, hx, hy, rx, ry, rr, rv, cover, wy):
    """One clip from the pouch into the magazine; 1.12 s from ``t``. The rounds go down behind the magazine housing."""
    a = lambda s: "%g" % round(t + s, 3)
    hx += ["%s 1210 EaseOut" % a(0), "%s %d EaseInOut" % (a(.36), PORT_X - 30), "%s %d EaseInOut" % (a(.52), PORT_X - 30), "%s %d EaseOut" % (a(.86), PORT_X - 10), "%s %d EaseInOut" % (a(1.02), PORT_X - 20)]
    hy += ["%s 10 EaseOut" % a(0), "%s 106 EaseInOut" % a(.36), "%s 128 EaseIn" % a(.52), "%s 188 EaseOut" % a(.86), "%s 150 EaseInOut" % a(1.02)]
    rx += ["%s 1240 EaseOut" % a(0), "%s %d Step" % (a(.36), PORT_X)]
    ry += ["%s 40 EaseOut" % a(0), "%s 146 EaseInOut" % a(.36), "%s %d EaseIn" % (a(.52), SEAT_Y), "%s %d Step" % (a(.86), IN_Y)]
    rr += ["%s -14 EaseOut" % a(0), "%s 0 Step" % a(.36)]
    rv += ["%s 1 Step" % a(0), "%s 0 Step" % a(.86)]
    cover += ["%s 0 EaseInOut" % a(.36), "%s %d" % (a(.52), OPEN), "%s %d EaseIn" % (a(.92), OPEN), "%s 0" % a(1.0)]
    wy += ["%s -10 EaseInOut" % a(.52), "%s 2 EaseOut" % a(.84), "%s -10 EaseInOut" % a(1.04)]


def clip_def(name, label, variant, length, tracks, events, note):
    ev = "".join("      <li><t>%g</t><name>%s</name></li>\n" % e for e in events)
    n = "Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef"
    return ("  <!-- %s -->\n  <%s>\n    <defName>%s</defName>\n    <label>%s</label>\n    <family>M1941</family>\n    <kind>Reload</kind>\n"
            "    <variant>%s</variant>\n    <length>%g</length>\n    <weight>1.0</weight>\n    <tracks>\n%s    </tracks>\n    <events>\n%s    </events>\n  </%s>\n"
            % (note, n, name, label, variant, length, tracks, ev, n))


def reload_clip(empty):
    hx, hy, hv = ["0 %d EaseInOut" % GRIP[0]], ["0 %d EaseInOut" % GRIP[1]], ["0 1 Step"]
    rx, ry, rr, rv = ["0 1240 Step"], ["0 40 Step"], ["0 -14 Step"], ["0 0 Step"]
    cover, wy, wr, wx = ["0 0"], ["0 0 EaseOut", "0.22 -10 EaseInOut"], ["0 0 EaseOut", "0.22 -8 EaseInOut"], ["0 0"]
    # hand from the grip down to the belt pouch and back up with a clip
    hx += ["0.24 880 Step"]
    hy += ["0.24 430 Step"]
    hv += ["0.24 0 Step", "0.42 1 Step"]
    load_clip(0.42, hx, hy, rx, ry, rr, rv, cover, wy)
    ev = [(1.28, "MagIn"), (1.28, "Refill")]
    carrier = []
    if empty:
        hx += ["1.66 880 Step"]
        hy += ["1.66 430 Step"]
        hv += ["1.66 0 Step", "1.84 1 Step"]
        load_clip(1.84, hx, hy, rx, ry, rr, rv, cover, wy)
        ev = [(2.7, "MagIn"), (2.7, "Refill"), (3.36, "BoltRelease"), (3.5, "RoundChambered")]
        back = lambda c: round(KNOB[0] - c * 343.9)
        # the knob drawn a little further back off the follower's stop and let go
        hx += ["3.14 %d EaseInOut" % back(.85), "3.3 %d EaseOut" % back(1), "3.46 %d EaseInOut" % (back(1) - 40), "3.95 %d" % GRIP[0]]
        hy += ["3.14 %d EaseInOut" % KNOB[1], "3.3 %d EaseOut" % KNOB[1], "3.46 %d EaseInOut" % (KNOB[1] + 10), "3.95 %d" % GRIP[1]]
        carrier = ["0 0.85", "3.14 0.85 EaseInOut", "3.3 1 Step", "3.34 1 EaseIn", "3.46 0.05", "3.5 0"]
        wr += ["2.9 -8 EaseInOut", "3.3 -5 EaseInOut", "3.48 1 EaseOut", "4 0"]
        wx += ["3.14 0 EaseInOut", "3.3 -14 EaseIn", "3.48 14 EaseOut", "3.75 0"]
        wy += ["3.3 -8 EaseInOut", "4 0"]
        length = 4.1
    else:
        hx += ["1.95 %d" % GRIP[0]]
        hy += ["1.95 %d" % GRIP[1]]
        wr += ["1.5 -8 EaseInOut", "2 0"]
        wy += ["2 0"]
        length = 2.1
    t = track("weapon", "rot", wr) + (track("weapon", "x", wx) if empty else "") + track("weapon", "y", wy)
    t += track("hand:right", "x", hx) + track("hand:right", "y", hy) + track("hand:right", "visible", hv)
    t += track("hand:left", "x", ["0 %d" % FORE[0]]) + track("hand:left", "y", ["0 %d" % FORE[1]])
    t += track("hand:round", "x", rx) + track("hand:round", "y", ry) + track("hand:round", "rot", rr) + track("hand:round", "visible", rv)
    t += track("slot:magazine", "y", cover)
    if empty:
        t += track("pose", "carrier", carrier)
        return clip_def("HDGA_M1941_ReloadEmpty", "M1941 rifle two-clip loading", "Empty", length, t, ev,
                        "Bolt held back by the follower: two five-round clips, then the knob drawn back and let go.")
    return clip_def("HDGA_M1941_ReloadTactical", "M1941 rifle clip top-up", "Tactical", length, t, ev,
                    "Bolt closed on a loaded chamber: one five-round clip pressed in through the port.")


def main():
    if not os.path.exists(WEAPON):
        la.write_text(WEAPON, "<Defs>\n  <!--weapon-->\n\n  <%sGraphWeaponFrameDef><label>M1941 rifle</label></%sGraphWeaponFrameDef>\n</Defs>\n" % (la.GRAPH_NS, la.GRAPH_NS))
    clips = "".join(reload_clip(e) for e in (True, False)).replace("  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>\n  <!--", "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>\n\n  <!--")
    la.write_text(os.path.join(OUT, "Animations", "GraphAnims_M1941.xml"),
                  '<?xml version="1.0" encoding="utf-8"?>\n<!-- M1941 rifle clip loading through the right-side port (2974x532 canvas, bore y 128, carrierTravel 343.9). '
                  'slot:magazine is the port cover; hand:round draws the five-round clip. -->\n<Defs>\n' + clips + "</Defs>\n")
    la.defs("M1941")

    text = open(WEAPON, encoding="utf-8").read()
    a = text.index("  <%sGraphWeaponFrameDef>" % la.GRAPH_NS)
    frame = text[a:text.rindex("</Defs>")]
    layers = {n: i + 1 for i, n in enumerate(la.Spec("M1941").order())}
    loads = ["    <!-- A full five-round clip per kind of round, drawn over the receiver and behind the magazine housing. -->", "    <loadRounds>"]
    for kind in ROUNDS:
        tex, size, rect = clip_picture(kind)
        loads.append("      <li><projectile>HD_Bullet_3006%s_Proj</projectile><texPath>%s</texPath><size>%d,%d</size><sourceRect>%d,%d,%d,%d</sourceRect></li>"
                     % ((kind, tex) + size + game_rect(rect)))
    loads.append("    </loadRounds>")
    frame = re.sub(r"(    <casingSourceRect>[^\n]*\n)", lambda m: m.group(1)
                   + "    <!-- Between the far receiver wall and the bolt: seen only through the open port. -->\n    <chamberLayer>%g</chamberLayer>\n" % (layers["fixed_1"] + .5)
                   + "    <loadRoundLayer>%g</loadRoundLayer>\n" % (layers["fixed_4"] + .5) + "\n".join(loads) + "\n", frame, count=1)
    frame = frame.replace("<!-- Animation-only legacy gun: one", "<!-- Animation-only gun: one")
    frame = frame.replace("(anim_spec.json travel_cm", "(barrel and bolt recoil together at first in the real gun; the barrel is drawn fixed; anim_spec.json travel_cm")
    # 3600 J and 855 m/s from 24 inches; the frame holds energy / 1806 J and the speed carried back to a 20-inch barrel
    frame = re.sub(r"<energy>[^<]*</energy>", "<energy>%.2f</energy>" % (3600 / 1806), frame)
    frame = re.sub(r"<velocityMs>[^<]*</velocityMs>", "<velocityMs>%d</velocityMs>" % round(855 / (24 / 20) ** .18), frame)
    frame = frame.replace("ProceduralGunfire.xml). -->", "ProceduralGunfire.xml), carried back to a 20-inch barrel. -->")
    la.write_text(WEAPON, '<?xml version="1.0" encoding="utf-8"?>\n<!-- M1941 rifle: animation-only graph gun (Docs/ModularWeapon_WOG_Workflow.md), '
                  'new to the mod and drawn from the World of Guns model. -->\n<Defs>\n' + THING + "\n" + frame + "</Defs>\n")
    la.write_text(os.path.join(la.KOREAN, "ThingDef", "GraphWeapons_M1941.xml"), KO_THING)
    la.write_text(os.path.join(la.KOREAN, la.GRAPH_NS + "GraphWeaponAnimDef", "GraphAnims_M1941.xml"), KO_ANIM)


if __name__ == "__main__":
    main()
