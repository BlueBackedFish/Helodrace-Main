"""Switch the MQ-1 role/step materials to one palettes.json preset.

Inside Blender (saves the open file):
  blender ArtSource/MQ1Predator/output/mq1.blend -b --python ArtSource/MQ1Predator/apply_palette.py -- grey
Materials are named 'MQ1 <role>' by materials.py: paint_NN (VectorTrace TAN steps, the airframe scheme) and fixed roles
(glass, decal_grey, vent, grille, light_grey, grey_NN, propeller_N, hellfire_N).
"""
from pathlib import Path
import json,sys
ROOT=Path(__file__).resolve().parent
PALETTES=json.loads((ROOT/'palettes.json').read_text(encoding='utf-8'))

def srgb(hexc):return [int(hexc[i:i+2],16) for i in (1,3,5)]

def linear(c):
    c=c/255;return c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4

def set_palette(name):
    import bpy
    preset=PALETTES['presets'][name];changed=0
    for mat in bpy.data.materials:
        if not mat.name.startswith('MQ1 '):continue
        role=mat.name[4:]
        if role not in preset:continue
        rgba=tuple(linear(c) for c in srgb(preset[role]))+(1.0,);mat.diffuse_color=rgba
        for node in mat.node_tree.nodes:
            if node.type=='EMISSION':node.inputs[0].default_value=rgba
        changed+=1
    bpy.context.scene['mq1_palette']=name
    return changed

if __name__=='__main__' and '--' in sys.argv:
    import bpy
    name=(sys.argv[sys.argv.index('--')+1:] or [PALETTES['default']])[0]
    print('MQ1_PALETTE',name,set_palette(name),'materials')
    if bpy.data.filepath:bpy.ops.wm.save_mainfile()
