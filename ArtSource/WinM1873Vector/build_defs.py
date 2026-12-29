"""Defs, clips and translations of the M1873. New gun with no legacy Def, so legacy_anim.py's `defs` runs with its shared-file steps
switched off and this file's frame, clips and item picture.

    PYTHONUTF8=1 python3 -P ArtSource/WinM1873Vector/build_defs.py
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.dont_write_bytecode = True
sys.path[:0] = [HERE, os.path.join(REPO, "ArtSource", "LegacyGraph")]
import legacy_anim as la  # noqa: E402
import pose_view  # noqa: E402

FAM = "WinM1873"
NS = la.GRAPH_NS
HEAD = '<?xml version="1.0" encoding="utf-8"?>\n'

THING = """  <ThingDef ParentName="BaseMakeableGun">
    <defName>HD_Gun_WinM1873_Weapon</defName>
    <weaponTags>
      <li>HD_WildWestLeverActionRifle</li>
    </weaponTags>
    <label>Frontier Arms M1873</label>
    <description>A steel-framed lever-action rifle from Frontier Arms, loaded through a gate in the side of the receiver. It fires a centerfire .44 cartridge that many revolvers also took, so a rider could carry one kind of ammunition for both.</description>
    <graphicData>
      <!-- The texPath image is the item icon; on the map the gun is drawn from its parts. -->
      <texPath>Weapons/ModularGraph/WinM1873/HDG_WinM1873_Assembled</texPath>
      <graphicClass>Helodrace.ModernWar.ModularGraph.Graphic_GraphModularWeapon</graphicClass>
      <drawSize>(1.25,1.25)</drawSize>
    </graphicData>
    <soundInteract>Interact_Rifle</soundInteract>
    <statBases>
      <WorkToMake>27000</WorkToMake>
      <Mass>4.1</Mass>
      <AccuracyTouch>0.64</AccuracyTouch>
      <AccuracyShort>0.79</AccuracyShort>
      <AccuracyMedium>0.72</AccuracyMedium>
      <AccuracyLong>0.58</AccuracyLong>
      <RangedWeapon_Cooldown>1.9</RangedWeapon_Cooldown>
    </statBases>
    <costList>
      <Steel>65</Steel>
      <HD_GeneralMachinePart>4</HD_GeneralMachinePart>
    </costList>
    <recipeMaker Inherit="False" IsNull="True" />
    <comps>
      <li Class="Helodrace.ModernWar.ModularGraph.CompProperties_GraphModularWeapon" />
      <!-- Its own mode: worked fast from the hip, not the role's. -->
      <li Class="Helodrace.CompProperties_SharpshooterWeapon">
        <altVerbIndex>1</altVerbIndex>
        <altCooldownMultiplier>0.6</altCooldownMultiplier>
        <altModeFromHip>true</altModeFromHip>
        <altModeLabelKey>HD_SharpshooterMode_RapidFire</altModeLabelKey>
        <modeDescriptionKey>HD_SharpshooterMode_RapidFire_Desc</modeDescriptionKey>
      </li>
    </comps>
    <verbs>
      <li>
        <verbClass>Verb_Shoot</verbClass>
        <hasStandardCommand>true</hasStandardCommand>
        <defaultProjectile>HD_Bullet_4440_Proj</defaultProjectile>
        <warmupTime>1.1</warmupTime>
        <range>31.9</range>
        <burstShotCount>1</burstShotCount>
        <muzzleFlashScale>0</muzzleFlashScale>
      </li>
      <li>
        <verbClass>Verb_Shoot</verbClass>
        <hasStandardCommand>false</hasStandardCommand>
        <defaultProjectile>HD_Bullet_4440_Proj</defaultProjectile>
        <warmupTime>0.3</warmupTime>
        <range>13.9</range>
        <burstShotCount>1</burstShotCount>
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
      <!-- 15-round tube filled through the side gate, quicker than the Henry's front-loaded tube (10 s) -->
      <li Class="Helodrace.PersonalMagazineExtension"><capacity>15</capacity><reloadSeconds>8</reloadSeconds><loadOneAtATime>true</loadOneAtATime><cycleSeconds>0.6</cycleSeconds><altCycleSeconds>0.4</altCycleSeconds><warmupFactor>1.25</warmupFactor></li>
    </modExtensions>
  </ThingDef>"""

# 200 gr (12.96 g) at 1,245 ft/s (379.5 m/s) from 24 inches: 933 J
MASS_KG, SPEED, BARREL, REFERENCE_J = 0.01296, 379.5, 24.0, 1806.0


def frame(spec, label, bore_y, fire):
    stats = "\n".join("      <%s>%g</%s>" % (k, v, k) for k, v in la.FRAME_STATS["rifle"].items())
    x0, y0, x1, y1 = shell_box()
    k = la.PX_PER_CM / 10 / la.ROUND_PX_PER_MM
    lines = """  <{ns}GraphWeaponFrameDef>
    <defName>HDG_Frame_WinM1873</defName>
    <label>{label}</label>
    <weapon>HD_Gun_WinM1873_Weapon</weapon>
    <family>WinM1873</family>
    <!-- Animation-only gun: one body part plus the magazine tube, nothing to swap at the bench. -->
    <moddable>false</moddable>
    <roundsPerMinute>60</roundsPerMinute>
    <internalStats>
{stats}
      <massPositionMeters>0</massPositionMeters>
    </internalStats>
    <!-- The bolt's run (anim_spec.json travel_cm, {cm:.2f} cm). -->
    <carrierTravel>{px:.1f}</carrierTravel>
    <automaticBurstShots>1</automaticBurstShots>
    <casingTexPath>Weapons/Modular/Ammunition/Shell/HD_Shell_4440</casingTexPath>
    <casingRotation>90</casingRotation>
    <casingSize>{cw:.0f},{ch:.0f}</casingSize>
    <casingSourceRect>{x0},{y0},{w},{h}</casingSourceRect>
    <ejectionStyle>TopUp</ejectionStyle>
    <!-- Between the far receiver wall (3) and the near one (9): the chambered round never shows from the side. -->
    <chamberLayer>3.5</chamberLayer>
    <loadRoundLayer>9.5</loadRoundLayer>
{rounds}
    <!-- .44-40, 200-grain lead over 40 grains of black powder: 933 J, 379.5 m/s from 24 inches, carried back to a 20-inch barrel. -->
    <cartridge>
      <boreMm>10.9</boreMm>
      <energy>{energy:.2f}</energy>
      <velocityMs>{vel:.0f}</velocityMs>
      <bulletLengthMm>15.5</bulletLengthMm>
      <blackPowder>true</blackPowder>
    </cartridge>
    <defaultParts>
      <li>HDG_WinM1873_Body</li>
      <li>HDG_WinM1873_Magazine</li>
    </defaultParts>
  </{ns}GraphWeaponFrameDef>"""
    return lines.format(ns=NS, label=label, stats=stats, cm=spec["travel_cm"], px=spec["travel_cm"] * la.PX_PER_CM,
                        cw=(x1 - x0) * k, ch=(y1 - y0) * k, x0=x0, y0=y0, w=x1 - x0, h=y1 - y0,
                        rounds="\n".join(la.load_rounds_xml(spec)),
                        energy=0.5 * MASS_KG * SPEED ** 2 / REFERENCE_J, vel=SPEED / (BARREL / 20) ** 0.18)


def shell_box():
    from PIL import Image
    im = Image.open(os.path.join(REPO, "Textures", "Weapons", "Modular", "Ammunition", "Shell", "HD_Shell_4440.png")).convert("RGBA")
    return im.getchannel("A").point(lambda v: 255 if v > 16 else 0).getbbox()


def hammer_on_bolt(carrier, travel):
    """pose:hammer with the hammer's face resting on the firing pin's end (closed: 0.85 cm ahead of and 3.6 above the pin)."""
    x, y = 0.85 - carrier * travel, 3.6
    deg = math.degrees(math.atan2(-x, y) + math.asin(0.85 / math.hypot(x, y)))
    return round((1 - (deg + 42) / 90) * 38, 1)


def anims(spec, bore_y):
    pt = lambda n: spec.pt(n, bore_y)
    (sx, sy), (fx, fy), (ax, ay), (lx, ly) = pt("support_hand"), pt("firing_hand"), pt("action_hand"), pt("load")
    lever = spec["parts"]["lever"]
    pivot, swing = spec.kra_to_canvas(lever["pivot_kra"], bore_y), lever["swing"]
    T, R = la._track, lambda v: round(float(v), 1)
    ease = lambda u: u * u * (3 - 2 * u)
    opened, back, home = 0.40, 0.48, 0.76     # lever fully down, starts back, closed
    begin = 0.12

    def throw(t):
        return ease(min(max((t - begin) / (opened - begin), 0), 1)) if t <= back else 1 - ease(min((t - back) / (home - back), 1))

    ts = [begin + (opened - begin) * i / 8 for i in range(9)] + [back + (home - back) * i / 8 for i in range(9)]
    hand = [(t, la._rotate((ax, ay), pivot, throw(t) * swing)) for t in ts]
    K = lambda t: la.R3(t)
    travel = spec["travel_cm"]
    cyc = T("hand:right", "x", [(0, R(fx), "EaseInOut")] + [(K(t), R(p[0]), "") for t, p in hand] + [(0.8, R(ax), "EaseInOut"), (0.92, R(fx), "")])
    cyc += T("hand:right", "y", [(0, R(fy), "EaseInOut")] + [(K(t), R(p[1]), "") for t, p in hand] + [(0.8, R(ay), "EaseInOut"), (0.92, R(fy), "")])
    cyc += T("hand:left", "x", [(0, R(sx), "")]) + T("hand:left", "y", [(0, R(sy), "")])
    swingkeys = [(0, 0, "")] + [(K(t), la.R3(throw(t)), "") for t in ts]
    cyc += T("pose", "lever", swingkeys) + T("pose", "carrier", swingkeys)
    # fallen after the shot, pushed back past the cock by the firing pin's end, held at the cock (0) as the bolt goes home
    rest = min(ts[9:], key=lambda t: abs(hammer_on_bolt(throw(t), travel)))
    cyc += T("pose", "hammer", [(0, hammer_on_bolt(0, travel), "")] + [(K(t), hammer_on_bolt(throw(t), travel), "") for t in ts if t < rest]
             + [(K(rest), 0, "")])
    cyc += T("pose", "trigger", [(0, 10, "EaseOut"), (0.08, 0, "")])
    cyc += T("weapon", "rot", [(0, 0, "EaseInOut"), (opened, -4, "EaseInOut"), (back, -4, "EaseInOut"), (home, 1, "EaseOut"), (1, 0, "")])
    cyc += T("weapon", "y", [(0, 0, "EaseInOut"), (opened, -6, "EaseInOut"), (home, 2, "EaseOut"), (1, 0, "")])

    # Per-round loading through the side loading gate: 0..0.18 tilt, 0.18..0.88 one round (RoundIn at 0.68), 0.88..1.10 return
    seat = (lx + 14, ly)
    gate, low = (lx - 34, ly + 2), (lx - 70, ly + 74)
    hold = lambda p: (p[0] - 34, p[1] + 16)       # the hand behind the round it holds
    hx = [(0, R(fx), "EaseInOut"), (0.18, R(hold(low)[0]), "EaseOut"), (0.48, R(hold(gate)[0]), "EaseIn"),
          (0.68, R(hold(seat)[0]), "EaseInOut"), (0.88, R(hold(low)[0]), "EaseInOut"), (1.1, R(fx), "")]
    hy = [(0, R(fy), "EaseInOut"), (0.18, R(hold(low)[1]), "EaseOut"), (0.48, R(hold(gate)[1]), "EaseIn"),
          (0.68, R(hold(seat)[1]), "EaseInOut"), (0.88, R(hold(low)[1]), "EaseInOut"), (1.1, R(fy), "")]
    rx = [(0.18, R(low[0]), "EaseOut"), (0.48, R(gate[0]), "EaseIn"), (0.68, R(seat[0]), "Step")]
    ry = [(0.18, R(low[1]), "EaseOut"), (0.48, R(gate[1]), "EaseIn"), (0.68, R(seat[1]), "Step")]
    rr = [(0.18, -34, "EaseOut"), (0.48, -6, "EaseIn"), (0.68, 0, "Step")]
    rv = [(0, 0, "Step"), (0.18, 1, "Step"), (0.68, 0, "Step")]
    rel = T("hand:right", "x", hx) + T("hand:right", "y", hy) + T("hand:left", "x", [(0, R(sx), "")]) + T("hand:left", "y", [(0, R(sy), "")])
    rel += T("hand:round", "x", rx) + T("hand:round", "y", ry) + T("hand:round", "rot", rr) + T("hand:round", "visible", rv)
    rel += T("weapon", "rot", [(0, 0, "EaseOut"), (0.18, -8, "EaseInOut"), (0.52, -8, "EaseInOut"), (0.68, -9.8, "EaseInOut"), (0.78, -8, "EaseInOut"), (0.88, -8, "EaseInOut"), (1.1, 0, "")])
    rel += T("weapon", "y", [(0, 0, "EaseOut"), (0.18, -10, "EaseInOut"), (0.52, -10, "EaseInOut"), (0.68, -13, "EaseInOut"), (0.78, -10, "EaseInOut"), (0.88, -10, "EaseInOut"), (1.1, 0, "")])
    clip = ("  <{ns}GraphWeaponAnimDef>\n    <defName>HDGA_WinM1873_{kind}</defName>\n    <label>Frontier Arms M1873 {what}</label>\n"
            "    <family>WinM1873</family>\n    <kind>{kind}</kind>\n    <length>{length}</length>\n{extra}    <tracks>\n{tracks}    </tracks>\n{events}"
            "  </{ns}GraphWeaponAnimDef>\n")
    return (HEAD + "<!-- Generated by ArtSource/WinM1873Vector/build_defs.py: the lever worked after each shot, the firing pin's end "
            "pushing the hammer down (hammer 20.3 fallen, 0 cocked: its picture is drawn 42 degrees forward), and per-round loading "
            "through the side loading gate. -->\n<Defs>\n"
            + clip.format(ns=NS, kind="Cycle", what="lever worked", length=1, extra="", tracks=cyc,
                          events="    <events>\n      <li><t>%g</t><name>Eject</name></li>\n    </events>\n" % (opened - 0.02))
            + "\n" + clip.format(ns=NS, kind="Reload", what="loading", length=1.1,
                                 extra="    <perRound>true</perRound>\n    <loopStart>0.18</loopStart>\n    <loopEnd>0.88</loopEnd>\n",
                                 tracks=rel, events="    <events>\n      <li><t>0.68</t><name>RoundIn</name></li>\n    </events>\n")
            + "</Defs>\n")


def main():
    out = os.path.join(REPO, "Defs", "WildWest", "ModularGraph")
    spec = la.Spec(FAM)
    la.write_text(os.path.join(out, "GraphWeapons_WinM1873.xml"), HEAD +
                  "<!-- Frontier Arms M1873: animation-only graph gun (Docs/ModularWeapon_WOG_Workflow.md), new to the mod and drawn from the "
                  "World of Guns model. The frame gives the gunfire, rate and moving parts. -->\n<Defs>\n" + THING + "\n\n"
                  + frame(spec, "Frontier Arms M1873", 0, None) + "\n</Defs>\n")
    anim = os.path.join(out, "Animations", "GraphAnims_WinM1873.xml")
    if os.path.exists(anim):
        os.remove(anim)
    la.frame_xml = frame
    la.manual_anim_xml = anims
    la.remove_patch_ops = lambda *a: None
    la.move_korean_thingdef = lambda *a: []
    la.write_icon = lambda *a: pose_view.icon()
    la.defs(FAM)
    la.write_text(os.path.join(la.KOREAN, "ThingDef", "GraphWeapons_WinM1873.xml"), HEAD + """<LanguageData>
  <HD_Gun_WinM1873_Weapon.label>프론티어 암즈 M1873</HD_Gun_WinM1873_Weapon.label>
  <HD_Gun_WinM1873_Weapon.description>기관부 옆면의 장전구로 탄을 채우는 프론티어 암즈의 강철제 레버 액션 소총입니다. 여러 리볼버에도 쓰인 센터파이어식 .44구경 탄을 사용해, 말을 타는 사람은 한 가지 탄약만 챙기면 되었습니다.</HD_Gun_WinM1873_Weapon.description>
  <HD_Gun_WinM1873_Weapon.tools.0.label>개머리판</HD_Gun_WinM1873_Weapon.tools.0.label>
</LanguageData>
""")


if __name__ == "__main__":
    main()
