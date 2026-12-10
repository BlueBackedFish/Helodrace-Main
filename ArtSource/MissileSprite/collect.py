"""Copy every missile's renders into one folder under .texture (user request 2026-11-19).

  python ArtSource/MissileSprite/collect.py
Writes .texture/MissileSprites/:
  HD_<prefix>_proj.png             default-palette projectile sprite, motor burning (what the game would use)
  HD_<prefix>_proj_off.png         the same, motor off (no flame; not written for submunitions, sprite.flame false)
  presets/HD_<prefix>_proj_<p>[_off].png every palette preset, burning and off
  preview/<prefix>_iso_<p>.png     1024 isometric model renders
  sheet.png                        all default sprites side by side (2x)
  README.txt                       list with source folders, defaults and lengths
The folder is rebuilt each run (only files this script writes are removed).
"""
from pathlib import Path
import json,shutil
from PIL import Image
HERE=Path(__file__).resolve().parent;ART=HERE.parent;REPO=ART.parent;DST=REPO.parent/'.texture'/'MissileSprites'
MISSILES=['AGM114Hellfire','AIM9X','AIM120C','FIM92Stinger','FGM148Javelin','MGM140A','MGM140B','MGM168','M31A1GMLRS','XM135','M74APAM','M85DPICM']
for sub in ('','presets','preview'):(DST/sub).mkdir(parents=True,exist_ok=True)
for f in list(DST.glob('*.png'))+list((DST/'presets').glob('*.png'))+list((DST/'preview').glob('*.png')):f.unlink()
lines=['Missile projectile sprites (512x512 unless noted, nose up, nose y 16 / tail y 286, 3 px outline, shared Maverick flame, 4x anti-aliased)',
       'Made by Helodrace-Main/ArtSource/MissileSprite (build.py + sprite.py); regenerate there, then run collect.py again.','']
tiles=[]
for d in MISSILES:
    st=json.loads((ART/d/'style.json').read_text(encoding='utf-8'));v=json.loads((ART/d/'output/model_validation.json').read_text());px=st['prefix'];out=ART/d/'output'
    fl=st['sprite'].get('flame',True);offs=('','_off') if fl else ('',)  # submunitions (flame false): one sprite, no motor
    for k in offs:shutil.copy2(out/f'HD_{px}_proj_{st["default_palette"]}{k}.png',DST/f'HD_{px}_proj{k}.png')
    for p in st['palettes']:
        for k in offs:shutil.copy2(out/f'HD_{px}_proj_{p}{k}.png',DST/'presets'/f'HD_{px}_proj_{p}{k}.png')
        shutil.copy2(out/f'iso_{p}.png',DST/'preview'/f'{px}_iso_{p}.png')
    names=' / '.join(f'HD_{px}_proj{k}.png' for k in offs)+('' if fl else f'  ({st["sprite"]["canvas"]} px canvas, no flame)')
    lines.append(f'{names}  {d}  default {st["default_palette"]}  presets {", ".join(st["palettes"])}  length {v["length_m"]} m')
    for k in ('','_off'):
        im=Image.open(DST/f'HD_{px}_proj{k if fl else ""}.png').convert('RGBA')
        if im.size[0]!=512:c=Image.new('RGBA',(512,512));c.paste(im,((512-im.size[0])//2,40));im=c  # small canvas, centred for the sheet
        im=im.crop((176,0,336,512));bg=Image.new('RGBA',im.size,(200,200,200,255));bg.alpha_composite(im);tiles.append(bg.convert('RGB').resize((320,1024),Image.NEAREST))
W=Image.new('RGB',(len(MISSILES)*330,2*1034),(90,90,90))
for i,t in enumerate(tiles):W.paste(t,((i//2)*330+5,(i%2)*1034+5))  # top row burning, bottom row motor off
W.save(DST/'sheet.png');(DST/'README.txt').write_text('\n'.join(lines)+'\n',encoding='utf-8')
print('COLLECTED',DST,len(MISSILES),'missiles')
