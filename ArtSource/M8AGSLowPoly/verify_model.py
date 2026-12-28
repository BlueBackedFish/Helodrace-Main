"""blender -b --factory-startup -P verify_model.py [-- [--wrecks] [name ...]]     Reads each GLB back: the axes stand where parts.py puts them, the triangles are all there, and Blender's own picture of it
(four sides and from above, 117.6 px to the metre) shows the same colour at every pixel as the renderer the sprites are made with."""
import os, sys, tempfile
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
import parts as P, parts_damage as D, parts_wreck as W, raster as R
K, PX, N = .875, 1024 / (6.5 * 1.34), 1536; bad = 0; tmp = tempfile.mkdtemp()
for i, p in enumerate(P.PARTS + D.BROKEN): p['id'] = i
JOBS = [('m8_' + l, P.shown(l), None) for l in P.LEVELS] + [('m8_damage', D.BROKEN, None)] if '--wrecks' not in sys.argv else [(f'm8_{l}_{s}', *W.wreck(l, s)) for l in P.LEVELS for s in W.STATES]
JOBS = [j for j in JOBS if j[0] in sys.argv] or JOBS          # names after -- : only those files, so that several can run at once
for name, want, info in JOBS:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', name + '.glb')); bpy.context.view_layer.update(); O = bpy.data.objects; s = bpy.context.scene
    off = max((O[n + '_axis'].matrix_world.translation / K - Vector(p)).length for n, (p, _) in P.NODE.items()) if not info else (O['wreck_turret'].matrix_world.translation / K - Vector(info['pivot'])).length; mesh = [o for o in O if o.type == 'MESH']; tri = sum(len(q.vertices) - 2 for o in mesh for q in o.data.polygons); ought = sum(len(f) - 2 for p in want for f, _ in p['mesh'].F); ok = off < 1e-4 and tri == ought and {o.name for o in mesh} == {p['name'] for p in want}; bad += not ok
    print('ok ' if ok else 'BAD', name, len(mesh), 'parts,', tri, 'triangles of', ought, f', axes off by {off * 1000:.3f} mm')
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light, sh.color_type = 'FLAT', 'TEXTURE'; sh.show_shadows = sh.show_cavity = sh.show_object_outline = False; sh.show_backface_culling = True; s.display.render_aa = 'OFF'; s.render.film_transparent = True; s.view_settings.view_transform = 'Standard'; s.render.resolution_x = s.render.resolution_y = N; s.render.resolution_percentage = 100; s.render.image_settings.file_format = 'PNG'; s.render.image_settings.color_mode = 'RGBA'
    cam = O.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = N / PX * K; cam.data.clip_end = 100; b = R.bake(want)
    for view, v in [*((d, R.axes(a, 64)) for d, a in (('north', 180), ('east', 90), ('south', 0), ('west', 270))), ('above', np.eye(3))]:
        r, u, z = (np.array(q, float) for q in v); at = np.array((0, 1.4, 1.2)); cam.matrix_world = Matrix(np.vstack([np.column_stack([r, u, z, (at + z * 20) * K]), (0, 0, 0, 1)])); s.render.filepath = os.path.join(tmp, 'x.png'); bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(s.render.filepath, check_existing=False); a = np.empty(N * N * 4, np.float32); im.pixels.foreach_get(a); a = (a.reshape(N, N, 4)[::-1] * 255 + .5).astype(int); bpy.data.images.remove(im)
        q = R.draw(b, (r, u, z), at, PX, N, N); on = q.id >= 0; c = q.rgb.astype(int); near = np.zeros(on.shape, bool)       # a pixel counts as wrong only if none of its neighbours has the colour either: edges may fall half a pixel apart
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1): k = np.roll(c, (dy, dx), (0, 1)); o = np.roll(on, (dy, dx), (0, 1)); near |= np.where(o & (a[..., 3] > 127), np.abs(k - a[..., :3]).max(-1) <= 3, o == (a[..., 3] > 127))
        n = int((~near).sum()); who = np.bincount(q.id[~near & on], minlength=1); name_of = {p['id']: p['name'] for p in want}; share = n / on.sum(); bad += share > .001; print('ok ' if share <= .001 else 'BAD', name, view, n, 'of', int(on.sum()), 'pixels differ', '' if share <= .001 else [(name_of[i], int(who[i])) for i in np.argsort(-who)[:5] if who[i]])
print('PASS' if not bad else 'FAIL'); sys.stdout.flush(); os._exit(bool(bad))
