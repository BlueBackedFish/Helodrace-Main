"""VectorTrace painted.blend -> output/mq1.blend with role-named, switchable materials.

  blender -b .temp/VectorTrace/mq1/paint/painted.blend --python-exit-code 1 --python ArtSource/MQ1Predator/materials.py

paint_model.py names materials by colour ('PAINT #827262'). The shared colour scheme is not decided yet (2026-11-18),
so each colour becomes a role material 'MQ1 <role>':
  paint_01..paint_19  the 19 VectorTrace TAN fills (rules.DEFAULTS tan_palette, darkest -> brightest); only the ones used
  glass, decal_grey, decal_light, light_grey, vent, grille, slat, grey_<n>   fixed VectorTrace greys
  <object>_<n>        object_colours ladder colours of jobs/mq1.json (sensor, propeller, gear, hellfire)
palettes.json gets the 'tan' preset (exactly what VectorTrace painted) and generated 'grey' (same luminance, no hue) and
'debug' presets; apply_palette.py switches between them. The texture-only source objects are removed; the painted
copies are renamed 'MQ1 <part>' and the propeller / sensor turret get pivot empties.
"""
from pathlib import Path
import bpy,json,sys,colorsys,math
import numpy as np
from mathutils import Vector
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1];VT=ROOT.parent/'VectorTrace'
sys.path.insert(0,str(VT));import rules
sys.path.insert(0,str(ROOT));import apply_palette
job=json.loads((VT/'jobs/mq1.json').read_text(encoding='utf-8'));P={**rules.DEFAULTS,**job['paint']}

tan=sorted(P['tan_palette'],key=rules.hex_lum);roles={}
for i,h in enumerate(tan):roles.setdefault(h,f'paint_{i+1:02d}')
for key,name in (('glass','glass'),('grey','decal_grey'),('grey_decal_light','decal_light'),('grey_light','light_grey'),('vent','vent'),('grille','grille'),('slat','slat')):
    roles.setdefault(P[key],name)
for obj,rule in P['object_colours'].items():  # before the grey ladder: the pylon grey gets its own role name
    short=obj.replace('Weapon ','').replace(' ','_').lower().replace('_left','').replace('_right','')
    lad=sorted(rule['ladder'])
    for i,(_,h) in enumerate(lad):roles.setdefault(h,short if len(lad)==1 else f'{short}_{i+1}')
for i,h in enumerate(P['grey_palette']):roles.setdefault(h,f'grey_{i+1:02d}')

# drop the textured source objects, keep the painted copies
for o in list(bpy.data.objects):
    if o.type=='MESH' and not o.name.startswith('PAINT_'):bpy.data.objects.remove(o)
for o in list(bpy.data.objects):
    if o.type=='MESH':o.name='MQ1 '+o.name[len('PAINT_'):];o.data.name=o.name;o.hide_render=False;o.hide_viewport=False;o.is_holdout=False
used={}
for m in list(bpy.data.materials):
    if not m.name.startswith('PAINT #'):continue
    h=m.name[6:].lower();role=roles.get(h,'fixed_'+h[1:]);m.name='MQ1 '+role;m['vectortrace_hex']=h;used[role]=h
for m in [m for m in bpy.data.materials if m.users==0]:bpy.data.materials.remove(m)
for img in [i for i in bpy.data.images if i.users==0]:bpy.data.images.remove(img)

def to_hex(rgb):return '#%02x%02x%02x'%tuple(int(round(max(0,min(255,c)))) for c in rgb)
def rgb(h):return [int(h[i:i+2],16) for i in (1,3,5)]
tan_preset={r:h for r,h in sorted(used.items())}
grey_preset={r:(to_hex([rules.hex_lum(h)]*3) if r.startswith('paint_') else h) for r,h in tan_preset.items()}
debug={};paint_roles=sorted(r for r in used if r.startswith('paint_'))
for k,r in enumerate(sorted(used)):
    if r in paint_roles:t=paint_roles.index(r)/max(1,len(paint_roles)-1);c=colorsys.hsv_to_rgb(0.75*t,0.75,0.95)
    else:c=colorsys.hsv_to_rgb((k*0.618)%1,0.35,0.55)
    debug[r]=to_hex([x*255 for x in c])
pal=dict(note="Role -> sRGB per preset for the 'MQ1 <role>' materials of output/mq1.blend. 'tan' is exactly what VectorTrace painted "
    "(jobs/mq1.json); 'grey' keeps each paint step's luminance without hue; 'debug' shows the paint steps as a hue ramp (dark red -> bright violet) "
    "and fixed roles muted. Only paint_* roles are the airframe scheme; the others are fixed equipment / decal colours. "
    "Switch: blender output/mq1.blend -b --python ArtSource/MQ1Predator/apply_palette.py -- <preset>",
    default='tan',presets=dict(tan=dict(basis='VectorTrace 3D route as painted (UH-60M TAN fills)',**tan_preset),
        grey=dict(basis='paint_* at the same luminance, neutral grey; fixed roles unchanged',**grey_preset),
        debug=dict(basis='assignment check only',**debug)))
(ROOT/'palettes.json').write_text(json.dumps(pal,indent=1)+'\n',encoding='utf-8')
apply_palette.PALETTES.update(pal)

# pivots: propeller spins about the fuselage axis (Y), sensor ball turns about its centre
pivots={}
for name,axis in (('MQ1 Propeller',(0,1,0)),('MQ1 Sensor turret',(0,0,1))):
    o=bpy.data.objects[name];B=np.array([v.co[:] for v in o.data.vertices]);c=(B.min(0)+B.max(0))/2
    e=bpy.data.objects.new('CTRL_'+name[4:].replace(' ','_').lower(),None);bpy.context.scene.collection.objects.link(e);e.location=Vector(c);e['rotation_axis']=str(axis)
    bpy.context.view_layer.update();o.parent=e;o.matrix_parent_inverse=e.matrix_world.inverted();pivots[name]=dict(point=c.round(4).tolist(),axis=list(axis))
for name in ('MQ1 Weapon hellfire_left','MQ1 Weapon hellfire_right'):bpy.data.objects[name]['detachable']=True

# review cameras: the job camera (54 deg, starboard, nose east) plus straight top-down and two isometric views
scene=bpy.context.scene;cam=job['camera']
def ortho(name,forward,up):
    d=bpy.data.cameras.new(name);d.type='ORTHO';d.ortho_scale=cam['ortho_scale'];d.clip_end=1000;o=bpy.data.objects.new(name,d);scene.collection.objects.link(o)
    f=Vector(forward).normalized();u=Vector(up);r=f.cross(u).normalized();u=r.cross(f).normalized()
    from mathutils import Matrix
    o.location=Vector(cam['centre'])-f*200;o.rotation_mode='QUATERNION';o.rotation_quaternion=Matrix((r,u,-f)).transposed().to_quaternion();return o
for o in [o for o in bpy.data.objects if o.type=='CAMERA']:bpy.data.objects.remove(o)
e=math.radians(cam['elevation_deg'])
ortho('MQ1 east54',(math.cos(e),0,-math.sin(e)),(0,0,1))
ortho('MQ1 top',(0,0,-1),(0,-1,0))
ortho('MQ1 iso_front',(0.55,0.65,-0.52),(0,0,1))
ortho('MQ1 iso_rear',(-0.55,-0.65,-0.42),(0,0,1))
scene.camera=bpy.data.objects['MQ1 east54']
apply_palette.set_palette('tan')
out=ROOT/'output';out.mkdir(exist_ok=True)
for f in out.glob('*'):f.unlink()
bpy.ops.wm.save_as_mainfile(filepath=str(out/'mq1.blend'),compress=True)
faces={o.name:len(o.data.polygons) for o in bpy.data.objects if o.type=='MESH'}
patches=json.loads((REPO/'.temp/VectorTrace/mq1/paint/patches.json').read_text())
report=dict(method='VectorTrace 3D route (paint_model.py), job ArtSource/VectorTrace/jobs/mq1.json',faces=faces,total_faces=sum(faces.values()),
    materials={r:h for r,h in sorted(used.items())},pivots=pivots,roof_m=patches['roof_m'],paint_albedo_lum=patches['paint_albedo_lum'],
    decal_cut_triangles=patches['decal_cut_triangles'],mirror=patches['mirror'],prepare=json.loads((REPO/'.temp/VectorTrace/mq1/prepare.json').read_text()),
    frame='VectorTrace / UH-60M: nose -Y, starboard -X, +Z up, z=0 at the lowest airframe vertex',lighting='Constant emission only',in_game_tested=False)
(out/'model_validation.json').write_text(json.dumps(report,indent=1)+'\n')
print('MQ1_MATERIALS',report['total_faces'],sorted(used))
