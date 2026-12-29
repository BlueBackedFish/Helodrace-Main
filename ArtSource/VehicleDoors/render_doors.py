"""blender -b --factory-startup -P render_doors.py -- vehicle out_dir     The hull of a vehicle with its doors shut and with each door open alone,
at twice the sprite size: out_dir/<hull>/<shut | door>_<view>.png, and <door>_leaf_<view>.png with the door and nothing else. It runs the vehicle's own sprite_render.py up to every hull picture, so the
camera, scale and hidden parts are the vehicle's; make_doors.py turns the pictures into door layers."""
import math, os, re, sys
import bpy
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(HERE); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from doors import VEHICLES
NAME, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; V = VEHICLES[NAME]; folder = os.path.join(ROOT, V['source']); OUT = os.path.abspath(OUT)


def shoot():
    s = bpy.context.scene; O = bpy.data.objects; hit = re.fullmatch(V['picture'], os.path.basename(s.render.filepath))
    if not hit or hit['hull'] not in V['hulls']: return
    where = os.path.join(OUT, V['hulls'][hit['hull']]); os.makedirs(where, exist_ok=True)
    room = V.get('room', 1); side, scale = s.render.resolution_x, s.camera.data.ortho_scale
    if room > 1: s.render.resolution_x = s.render.resolution_y = wide = round(side * room / 4) * 4; s.camera.data.ortho_scale = scale * wide / side
    for state in ('shut', *V['doors']):
        turned = []
        if state != 'shut':
            for node, axis, angle in V['doors'][state]:
                o = O[node]; moving = [c.name for c in o.children_recursive if c.type == 'MESH' and not c.hide_render]; assert moving, (NAME, node, 'has nothing to open')
                turned.append((o, o.rotation_mode, o.matrix_basis.copy())); o.rotation_mode = 'QUATERNION'
                o.rotation_quaternion = o.rotation_quaternion @ __import__('mathutils').Quaternion([a == axis for a in 'xyz'], math.radians(angle))
        bpy.context.view_layer.update(); s.render.filepath = os.path.join(where, f'{state}_{hit["view"]}.png'); bpy.ops.render.render(write_still=True)
        if state != 'shut' and state not in V.get('flat', ()):
            leaf = {c for o, *_ in turned for c in (o, *o.children_recursive)}; rest = [o for o in s.objects if o.type == 'MESH' and o not in leaf and not o.hide_render]
            for o in rest: o.hide_render = True
            s.render.filepath = os.path.join(where, f'{state}_leaf_{hit["view"]}.png'); bpy.ops.render.render(write_still=True)
            for o in rest: o.hide_render = False
        for o, mode, was in turned: o.rotation_mode = mode; o.matrix_basis = was
    s.render.resolution_x = s.render.resolution_y = side; s.camera.data.ortho_scale = scale


path = os.path.join(folder, 'sprite_render.py'); code = open(path, encoding='utf-8').read(); call = 'bpy.ops.render.render(write_still=True)'; assert call in code
sys.argv = [path, '--', *(a.format(folder=folder, out=os.path.join(OUT, 'unused')) for a in V['args'])]
exec(compile(code.replace(call, 'SHOOT()'), path, 'exec'), {'__file__': path, '__name__': 'sprite_render', 'SHOOT': shoot})
