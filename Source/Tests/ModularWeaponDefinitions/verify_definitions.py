"""Validate the presets, images and names of modular weapons' cartridges."""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[3]
COMP = 'Helodrace.ModernWar.CompProperties_ModularAmmunition'


def definitions():
    return [node for path in (ROOT / 'Defs').rglob('*.xml') for node in ET.parse(path).getroot()]


def validate_presets():
    """Every preset names a modular gun and parts that exist."""
    graph = 'Helodrace.ModernWar.ModularGraph.'
    nodes = definitions()
    guns = {n.findtext('weapon') for n in nodes if n.tag == graph + 'GraphWeaponFrameDef'}
    parts = {n.findtext('defName') for n in nodes if n.tag == graph + 'GraphWeaponPartDef'}
    presets = [n for n in nodes if n.tag == 'Helodrace.ModernWar.ModularWeaponPresetDef']
    names = [n.findtext('defName') for n in presets]
    assert presets and len(names) == len(set(names)), 'duplicate presets'
    count = 0
    for preset in presets:
        name = preset.findtext('defName')
        assert preset.findtext('weaponDef') in guns, (name, preset.findtext('weaponDef'))
        listed = [e.text or e.findtext('part') for e in preset.findall('graphParts/li')]
        assert listed, (name, 'no parts')
        for part in listed:
            assert part.strip() in parts, (name, part)
        count += len(listed)
    print('PASS: %d presets of %d modular guns name %d existing parts.' % (len(presets), len(guns - {None}), count))


def validate_ammunition_textures():
    """Check item icons, feed animations and cases against shipped assets."""
    prefix = 'Weapons/Modular/Ammunition/'
    available = {p.relative_to(ROOT / 'Textures').with_suffix('').as_posix()
                 for p in (ROOT / 'Textures' / prefix).rglob('*.png')}
    missing, references, used = [], 0, set()
    for folder in ('Defs', 'Patches'):
        for path in (ROOT / folder).rglob('*.xml'):
            for node in ET.parse(path).getroot().iter():
                texture = (node.text or '').strip()
                if node.tag not in ('texPath', 'feedingRoundTexPath', 'uiIconPath') or not texture.startswith(prefix):
                    continue
                references += 1
                used.add(texture)
                if texture not in available:
                    missing.append('%s: %s' % (path.relative_to(ROOT), texture))
    assert references > 0, 'No modular ammunition textures were checked.'
    assert not missing, 'Missing ammunition textures:\n' + '\n'.join(missing)
    print('PASS: %d ammunition texture references resolve to %d shipped icons, feeding rounds and casings.'
          % (references, len(used)))



def validate_ammunition_labels():
    """Keep English/Korean item names and installed-ammo readouts consistent."""
    expected = {
        'HD_Ammunition_556M193_Ammo': 'FMJ',
        'HD_Ammunition_556M855_Ammo': 'FMJ',
        'HD_Ammunition_556M995_Ammo': 'AP',
        'HD_Ammunition_556MK262_Ammo': 'MATCH',
        'HD_Ammunition_556MK318_Ammo': 'OTM',
        'HD_Ammunition_556M855A1_Ammo': 'EPR',
        'HD_Ammunition_300BLKTACTX': 'EXP',
        'HD_Ammunition_919M882_Ammo': 'FMJ',
        'HD_Ammunition_76251M80A1_Ammo': 'EPR',
        'HD_Ammunition_76251M198_Ammo': 'DUPLEX',
        'HD_Ammunition_76251M948_Ammo': 'SLAP',
        'HD_Ammunition_76251M993_Ammo': 'AP',
        'HD_Ammunition_76251M1158_Ammo': 'ADVAP',
        'HD_Ammunition_76251MK316_Ammo': 'MATCH',
        'HD_Ammunition_76251MK319_Ammo': 'OTM',
        'HD_ModularPart_Ammunition_762M80_Part': 'FMJ',
        'HD_ModularPart_Ammunition_45ACPM1911_Part': 'FMJ',
        'HD_ModularPart_Ammunition_919M882_P320_Part': 'FMJ',
    }
    translated = {}
    for path in (ROOT / 'Languages' / 'Korean (한국어)' / 'DefInjected' / 'ThingDef').glob('*.xml'):
        for entry in ET.parse(path).getroot():
            if entry.tag.endswith(('.label', '.comps.0.ammunitionType')):
                translated[entry.tag] = entry.text or ''

    found = set()
    for path in (ROOT / 'Defs').rglob('*.xml'):
        for node in ET.parse(path).getroot().findall('ThingDef'):
            comp = node.find("comps/li[@Class='%s']" % COMP)
            if comp is None or comp.find('ammunitionType') is None:
                continue
            name = node.findtext('defName')
            if name not in expected:
                continue  # newer rounds are named by load, without a class suffix
            suffix = ' (%s)' % expected[name]
            assert node.findtext('label', '').endswith(suffix), (name, 'English label')
            assert comp.findtext('ammunitionType', '').endswith(suffix), (name, 'English ammo readout')
            assert translated.get(name + '.label', '').endswith(suffix), (name, 'Korean label')
            assert translated.get(name + '.comps.0.ammunitionType', '').endswith(suffix), (name, 'Korean ammo readout')
            found.add(name)
    assert found == set(expected), ('missing ammunition labels', set(expected) - found)
    print('PASS: %d ammunition selections have matching class suffixes in English/Korean names and readouts.' % len(found))

if __name__ == '__main__':
    validate_presets()
    validate_ammunition_textures()
    validate_ammunition_labels()
