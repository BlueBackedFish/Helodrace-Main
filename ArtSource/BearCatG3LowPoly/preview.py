"""blender -b --factory-startup -P preview.py -- model.glb out_prefix [studio] [open]     Four oblique views; open = doors, hatch and a spotlight turned."""
import bpy,sys,math,os
from mathutils import Matrix,Vector
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=a[0]); s=bpy.context.scene
bpy.data.objects['bearcat_g3'].scale=(1/.875,)*3
s.render.engine='BLENDER_WORKBENCH'; sh=s.display.shading; sh.light='FLAT'; sh.color_type='TEXTURE'; sh.show_backface_culling=True
if 'studio' in a: sh.light='STUDIO'; sh.show_cavity=True
s.view_settings.view_transform='Standard'; s.display.render_aa='8'; s.world=bpy.data.worlds.new('w'); s.world.color=(.72,.75,.70); 
c=bpy.data.objects.new('c',bpy.data.cameras.new('c')); s.collection.objects.link(c); s.camera=c; c.data.type='ORTHO'; c.data.clip_end=200
s.render.film_transparent=True; s.render.resolution_x=1200; s.render.resolution_y=800
if 'open' in a:
    for n,v in dict(door_front_l=60,door_front_r=-60,door_side_l=60,door_side_r=-60,door_back_l=-100,door_back_r=100,turret=40,spot_front_l=30).items(): o=bpy.data.objects[n]; o.rotation_mode='XYZ'; o.rotation_euler.z=math.radians(v)
    o=bpy.data.objects['hatch']; o.rotation_mode='XYZ'; o.rotation_euler.x=math.radians(100)
V={'p1':(1,1.2,.9),'p2':(-1,-1.2,.9),'p3':(-1,1.2,.5),'p4':(1,-1.2,.5)}
for n,d in V.items():
    back=Vector(d).normalized(); r=Vector((0,0,1)).cross(back).normalized(); u=back.cross(r)
    c.matrix_world=Matrix.Translation(Vector((0,-.2,1.3))+back*50)@Matrix((r,u,back)).transposed().to_4x4(); c.data.ortho_scale=7
    s.render.filepath=a[1]+'_'+n+'.png'; bpy.ops.render.render(write_still=True)
