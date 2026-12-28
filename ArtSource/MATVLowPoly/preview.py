"""blender -b --factory-startup -P preview.py -- model.glb out_prefix [studio] [open]     Four oblique views; open = doors, hood, steering and turret turned."""
import bpy,sys,math,os
from mathutils import Matrix,Vector
a=sys.argv[sys.argv.index('--')+1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=a[0]); s=bpy.context.scene
bpy.data.objects['matv'].scale=(1/.875,)*3
s.render.engine='BLENDER_WORKBENCH'; sh=s.display.shading; sh.light='FLAT'; sh.color_type='TEXTURE'; sh.show_backface_culling=True
if 'studio' in a: sh.light='STUDIO'; sh.show_cavity=True
s.view_settings.view_transform='Standard'; s.display.render_aa='8'; s.world=bpy.data.worlds.new('w'); s.world.color=(.72,.75,.70); 
c=bpy.data.objects.new('c',bpy.data.cameras.new('c')); s.collection.objects.link(c); s.camera=c; c.data.type='ORTHO'; c.data.clip_end=200
s.render.film_transparent=True; s.render.resolution_x=1200; s.render.resolution_y=800
if 'open' in a:
    for n,ax,v in (('door_front_l','z',-60),('door_front_r','z',60),('door_back_l','z',60),('door_back_r','z',-60),('turret','z',35),('steer_l','z',25),('steer_r','z',25),('hood','x',-50)):
        o=bpy.data.objects[n]; o.rotation_mode='XYZ'; setattr(o.rotation_euler,ax,math.radians(v))
V={'p1':(1,1.2,.9),'p2':(-1,-1.2,.9),'p3':(-1,1.2,.5),'p4':(1,-1.2,.5)}
for n,d in V.items():
    back=Vector(d).normalized(); r=Vector((0,0,1)).cross(back).normalized(); u=back.cross(r)
    c.matrix_world=Matrix.Translation(Vector((0,0,1.95))+back*50)@Matrix((r,u,back)).transposed().to_4x4(); c.data.ortho_scale=9
    s.render.filepath=a[1]+'_'+n+'.png'; bpy.ops.render.render(write_still=True)
