"""Write the 3D cargo models' sprite registration into the game definitions.

Reads registration.json from build.py (draw size, ground draw offset and the sling attachment points
projected through each 64-degree camera) and updates the ParachuteLoadArt extensions:
  Main  Defs/Airdrop/ParachuteCargo.xml        HD_ParachuteCargo        (HD_CargoBundle sprites)
  Lobos Defs/Vehicles/HeavyAirdrop.xml          HDA_HELLVADSCargoPlatform (+ graphicData drawSize/drawOffset)

    python ArtSource/ParachuteCargo/configure.py --lobos ../Helodrace-LobosArsenal
"""
from pathlib import Path
import argparse, json, re

HERE = Path(__file__).resolve().parent
MAIN = HERE.parent.parent
parser = argparse.ArgumentParser(); parser.add_argument('--lobos', type=Path, default=MAIN.parent / 'Helodrace-LobosArsenal')
lobos = parser.parse_args().lobos
if not lobos.is_absolute(): lobos = (MAIN / lobos).resolve()
reg = json.loads((HERE / 'registration.json').read_text())

def fields(stem, indent):
    r = reg[stem]; pad = ' ' * indent
    lines = [f'{pad}<drawSize>{r["draw_size"]:.4f}</drawSize>', f'{pad}<drawOffsetZ>{r["draw_offset_z"]:.5f}</drawOffsetZ>']
    for view in ['north', 'east', 'south', 'west']:
        lines.append(f'{pad}<anchors{view.capitalize()}>')
        lines += [f'{pad}  <li>({x:.5f},{z:.5f})</li>' for x, z in r['views'][view]['sling_anchors']]
        lines.append(f'{pad}</anchors{view.capitalize()}>')
    return '\n'.join(lines)

def update(path, def_name, stem, graphic=False):
    text = path.read_text(encoding='utf-8')
    start = text.index(f'<defName>{def_name}</defName>'); end = text.index('</ThingDef>', start)
    block = text[start:end]
    ext = re.search(r'(<li Class="Helodrace\.Airdrop\.ParachuteLoadArt">\s*\n)(.*?)(\n\s*</li>)', block, re.S)
    keep = [l for l in ext.group(2).split('\n') if re.search(r'<(texPath|overlayTexPath)>', l)]
    indent = len(keep[0]) - len(keep[0].lstrip())
    block = block[:ext.start(2)] + '\n'.join(keep) + '\n' + fields(stem, indent) + block[ext.end(2):]
    if graphic:
        r = reg[stem]
        block = re.sub(r'<drawSize>\([^)]*\)</drawSize>', f'<drawSize>({r["draw_size"]:.4f},{r["draw_size"]:.4f})</drawSize>', block, count=1)
        block = re.sub(r'\s*<drawOffset>[^<]*</drawOffset>', '', block, count=1)
        if abs(r['draw_offset_z']) > 1e-6:
            block = block.replace('</drawSize>', f'</drawSize>\n      <drawOffset>(0,0,{r["draw_offset_z"]:.5f})</drawOffset>', 1)
    path.write_text(text[:start] + block + text[end:], encoding='utf-8')

update(MAIN / 'Defs/Airdrop/ParachuteCargo.xml', 'HD_ParachuteCargo', 'HD_CargoBundle')
update(lobos / 'Defs/Vehicles/HeavyAirdrop.xml', 'HDA_HELLVADSCargoPlatform', 'HDA_HELLVADSCargoPlatform', graphic=True)
print('PARACHUTE_CARGO_CONFIGURE_PASS: bundle and platform registration written')
