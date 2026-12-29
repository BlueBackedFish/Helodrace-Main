"""blender -b --factory-startup -P sprite_render.py -- glb out_dir [view]     Flat renders for the sprites, straight from above (nose up)
and from both sides, twice the canvas. Per view: body, inner and outer (near wing stations, side views only), radar, and the pictures
the layers have to add up to (sum_body_inner, sum_airframe, sum_all). With view = parts: the rotor head and the gun from above."""
import math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import C, CENTRE_Y, CENTRE_Z, GUN_SPAN, HUB_SPAN, NEAR, PPM, VIEWS
import parts as P
args = sys.argv[sys.argv.index('--') + 1:]; GLB, OUT = map(os.path.abspath, args[:2]); WANT = args[2:] or [*VIEWS, 'parts']; os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['ah64e'].scale = (1 / .875,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = 'OFF'          # hard texels: the layers add up exactly, shrinking smooths them
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500


def ups(o):
    while o.parent: o = o.parent; yield o.name


meshes = [o for o in O if o.type == 'MESH']; under = {o: set(ups(o)) for o in meshes}
rotor = [o for o in meshes if 'main_rotor' in under[o]]; gun = [o for o in meshes if 'gun' in under[o]]
top_mast = [o for o in meshes if 'radar' in under[o] or o.name == 'mast_head']
# the game spins the rotors; wires thinner than a pixel only swell the outline
skip = [o for o in meshes if 'tail_rotor' in under[o] or o.name.startswith(('whip_antenna', 'air_data_probe'))] + [o for o in rotor if o.name != 'swashplate'] + top_mast
shown = [o for o in meshes if o not in skip]


def shot(name, on, right, up, at, metres, px):
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(Vector(at) + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    for o in meshes: o.hide_render = o not in on
    cam.data.ortho_scale = metres; s.render.resolution_x = s.render.resolution_y = px; s.render.filepath = os.path.join(OUT, name + '.png'); bpy.ops.render.render(write_still=True)


for view in WANT:
    if view == 'parts':
        shot('hub', [o for o in rotor if o.name != 'swashplate' and not o.name.startswith(('blade_1', 'blade_2', 'blade_3', 'blade_4'))] + [O['mast_head']], (1, 0, 0), (0, 1, 0), (0, 0, 0), HUB_SPAN, round(4 * HUB_SPAN * PPM))
        g = P.PIVOT['gun']; shot('gun', gun, (1, 0, 0), (0, 1, 0), g, GUN_SPAN, round(4 * GUN_SPAN * PPM)); continue
    right, up, side = VIEWS[view]; at, m, px = (0, CENTRE_Y, CENTRE_Z), C / PPM, 2 * C
    # straight from above the hub covers mast and swashplate, and the gun is a layer below the aircraft
    seen = [o for o in shown if side or not (o.name in ('mast', 'swashplate') or o in gun)]
    of = lambda st: [o for o in seen if side and o.name.endswith('_' + side) and (o.name.startswith(NEAR[st]) or under[o] & {f'{k}_{side}' for k in NEAR[st]})]
    inner, outer = of('inner'), of('outer'); body = [o for o in seen if o not in inner + outer]
    for n, on in (('body', body), ('inner', inner), ('outer', outer), ('radar', top_mast), ('sum_body_inner', body + inner), ('sum_airframe', seen), ('sum_all', seen + top_mast)):
        if on: shot(f'{view}_{n}', on, right, up, at, m, px)
