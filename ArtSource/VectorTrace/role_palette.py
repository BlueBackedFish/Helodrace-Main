"""Switch a vehicle's role materials ('<prefix> <role>', made by role_materials.py) to one palettes.json preset.

  blender <vehicle>/output/<name>.blend -b --python ArtSource/VectorTrace/role_palette.py -- <vehicle dir> [preset]
Saves the open file. Without a preset the vehicle's default (palettes.json `default`) is applied.
"""
from pathlib import Path
import json,sys

def load(vehicle):
    vehicle=Path(vehicle);cfg=json.loads((vehicle/'vt_vehicle.json').read_text(encoding='utf-8'))
    return cfg,json.loads((vehicle/'palettes.json').read_text(encoding='utf-8'))

def linear(c):
    c=c/255;return c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4

def set_palette(palettes,name,prefix):
    import bpy
    preset=palettes['presets'][name];changed=0;p=prefix+' '
    for mat in bpy.data.materials:
        if not mat.name.startswith(p) or mat.name[len(p):] not in preset:continue
        h=preset[mat.name[len(p):]];rgba=tuple(linear(int(h[i:i+2],16)) for i in (1,3,5))+(1.0,);mat.diffuse_color=rgba
        for node in mat.node_tree.nodes:
            if node.type=='EMISSION':node.inputs[0].default_value=rgba
        changed+=1
    bpy.context.scene['role_palette']=name
    return changed

if __name__=='__main__' and '--' in sys.argv:
    import bpy
    a=sys.argv[sys.argv.index('--')+1:];cfg,pal=load(a[0]);name=a[1] if len(a)>1 else pal['default']
    print('ROLE_PALETTE',name,set_palette(pal,name,cfg['prefix']),'materials')
    if bpy.data.filepath:bpy.ops.wm.save_mainfile()
