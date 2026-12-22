"""M1874: the ThingDef and Korean ThingDef text, then legacy_anim.py defs, then the frame values it does not write.

    PYTHONUTF8=1 python -I -B ArtSource/M1874Vector/build_defs.py
"""
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
WEAPONS = os.path.join(REPO, "Defs", "WildWest", "ModularGraph", "GraphWeapons_M1874.xml")
KOREAN = os.path.join(REPO, "Languages", "Korean (한국어)", "DefInjected", "ThingDef", "GraphWeapons_M1874.xml")
NS = "Helodrace.ModernWar.ModularGraph."

THING = '''<?xml version="1.0" encoding="utf-8"?>
<!-- M1874: animation-only graph gun (Docs/ModularWeapon_WOG_Workflow.md), new to the mod and drawn from the World of Guns model. The frame gives the gunfire, rate and moving parts. -->
<Defs>
  <ThingDef ParentName="BaseMakeableGun">
    <defName>HD_Gun_M1874_Weapon</defName>
    <label>M1874 buffalo rifle</label>
    <description>A heavy single-shot rifle favored by professional buffalo hunters. A finger lever lowers a solid steel breechblock behind the chamber, and the massive octagonal barrel soaks up the recoil of its black-powder cartridges. Double set triggers give a light, clean release for deliberate shots across open prairie.</description>
    <weaponTags>
      <li>HD_WildWestSharpshooter</li>
    </weaponTags>
    <graphicData>
      <!-- The texPath image is the item icon; on the map the gun is drawn from its parts. -->
      <texPath>Weapons/ModularGraph/M1874/HDG_M1874_Assembled</texPath>
      <graphicClass>Helodrace.ModernWar.ModularGraph.Graphic_GraphModularWeapon</graphicClass>
      <drawSize>(1.35,1.35)</drawSize>
    </graphicData>
    <soundInteract>Interact_Rifle</soundInteract>
    <statBases>
      <WorkToMake>26000</WorkToMake>
      <Mass>5.0</Mass>
      <AccuracyTouch>0.42</AccuracyTouch>
      <AccuracyShort>0.66</AccuracyShort>
      <AccuracyMedium>0.84</AccuracyMedium>
      <AccuracyLong>0.84</AccuracyLong>
      <RangedWeapon_Cooldown>3.4</RangedWeapon_Cooldown>
    </statBases>
    <costList>
      <Steel>75</Steel>
      <HD_GeneralMachinePart>3</HD_GeneralMachinePart>
    </costList>
    <recipeMaker Inherit="False" IsNull="True" />
    <comps>
      <li Class="Helodrace.ModernWar.ModularGraph.CompProperties_GraphModularWeapon" />
      <!-- The mode comes from the gun's role (CompGraphModularWeapon), not a second verb. -->
      <li Class="Helodrace.CompProperties_SharpshooterWeapon" />
    </comps>
    <verbs>
      <li>
        <verbClass>Verb_Shoot</verbClass>
        <hasStandardCommand>true</hasStandardCommand>
        <defaultProjectile>HD_Bullet_4570_Proj</defaultProjectile>
        <warmupTime>2.0</warmupTime>
        <range>38.9</range>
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
      <li Class="Helodrace.FacilityRequirementExtension"><requirements><HD_Turning>1</HD_Turning></requirements></li>
      <!-- One round over the lowered breechblock after every shot, the hammer set by hand before and after. -->
      <li Class="Helodrace.PersonalMagazineExtension">
        <capacity>1</capacity>
        <reloadSeconds>3</reloadSeconds>
        <cycleSeconds>0.4</cycleSeconds>
        <altCycleSeconds>0.4</altCycleSeconds>
        <warmupFactor>1.1</warmupFactor>
      </li>
    </modExtensions>
  </ThingDef>

  <Helodrace.ModernWar.ModularGraph.GraphWeaponFrameDef>
    <label>M1874 buffalo rifle</label>
  </Helodrace.ModernWar.ModularGraph.GraphWeaponFrameDef>
</Defs>
'''

KO = '''<?xml version="1.0" encoding="utf-8"?>
<LanguageData>
  <HD_Gun_M1874_Weapon.label>M1874 버팔로 소총</HD_Gun_M1874_Weapon.label>
  <HD_Gun_M1874_Weapon.description>전문 버팔로 사냥꾼들이 즐겨 쓴 무거운 단발 소총입니다. 방아쇠울을 겸한 레버를 내리면 약실 뒤를 막은 강철 노리쇠 뭉치가 내려가고, 묵직한 팔각 총열이 흑색화약 탄의 반동을 받아 냅니다. 이중 방아쇠는 가볍고 깔끔하게 격발되어 탁 트인 초원 너머의 표적을 신중하게 노리기에 알맞습니다.</HD_Gun_M1874_Weapon.description>
  <HD_Gun_M1874_Weapon.tools.0.label>개머리판</HD_Gun_M1874_Weapon.tools.0.label>
</LanguageData>
'''


def write(path, text):
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def sub(text, pattern, new):
    out, n = re.subn(pattern, lambda m: new, text, flags=re.S)
    if n != 1:
        raise SystemExit("%d matches for %s" % (n, pattern))
    return out


def main():
    write(WEAPONS, THING)
    r = subprocess.run([sys.executable, "-I", "-B", os.path.join(REPO, "ArtSource", "LegacyGraph", "legacy_anim.py"), "defs", "M1874"],
                       cwd=REPO, env=dict(os.environ, PYTHONUTF8="1"))
    if r.returncode:
        raise SystemExit(r.returncode)
    with open(WEAPONS, encoding="utf-8") as f:
        text = f.read()
    # 2215 J and 411 m/s from the 32.6-inch barrel the cartridge is published for (Defs/ModernWar/ModularGraph/ProceduralGunfire.xml):
    # joules / 1806, and the velocity carried back to a 20-inch barrel with the barrel taken as 30 inches at most
    text = sub(text, r"<energy>[^<]*</energy>", "<energy>%.2f</energy>" % (2215 / 1806))
    text = sub(text, r"<velocityMs>[^<]*</velocityMs>", "<velocityMs>%.0f</velocityMs>" % (411 / (30 / 20) ** 0.18))
    text = sub(text, r"(?<=ProceduralGunfire\.xml\))\. -->\n    <cartridge>", ", carried back to a 20-inch barrel. -->\n    <cartridge>")
    text = sub(text, r"      <bulletLengthMm>28</bulletLengthMm>\n", "      <bulletLengthMm>28</bulletLengthMm>\n      <blackPowder>true</blackPowder>\n")
    text = sub(text, r"    <!-- Animation-only legacy gun:[^\n]*\n", "    <!-- Animation-only gun: one body part plus the falling breechblock, nothing to swap at the bench. -->\n")
    text = sub(text, r"    <!-- The [^\n]*travel_cm[^\n]*\n", "    <!-- Nothing slides: the breechblock is dropped by the loading clip. -->\n")
    # case 2.105 in long, drawn from HD_Shell_4570 (34 x 116 px of art)
    text = sub(text, r"    <!-- Loose rounds drawn", "    <casingTexPath>Weapons/Modular/Ammunition/Shell/HD_Shell_4570</casingTexPath>\n"
               "    <casingRotation>90</casingRotation>\n    <casingSize>38,129</casingSize>\n"
               "    <casingSourceRect>111,70,34,116</casingSourceRect>\n    <ejectionStyle>TopUp</ejectionStyle>\n"
               "    <!-- Between the far receiver wall (1) and the barrel (2): a round or case shows only over the lowered breechblock. -->\n"
               "    <chamberLayer>1.6</chamberLayer>\n    <loadRoundLayer>1.5</loadRoundLayer>\n    <!-- Loose rounds drawn")
    write(WEAPONS, text)
    write(KOREAN, KO)
    anim = os.path.join(REPO, "Languages", "Korean (한국어)", "DefInjected", NS + "GraphWeaponAnimDef", "GraphAnims_M1874.xml")
    print(open(anim, encoding="utf-8").read())


if __name__ == "__main__":
    main()
