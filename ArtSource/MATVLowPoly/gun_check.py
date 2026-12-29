"""blender -b --factory-startup -P gun_check.py [-- picture_prefix]     Puts the Mk 19 and the M240B (roof_gun.py) on the pintle, raises them and turns the turret,
and lists every part of the vehicle that a gun part crosses. The gun stands on gpk_pintle, so that crossing is expected."""
import math, os, sys
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from roof_gun import GUNS, PIN, kit
OUT = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else None
tree = lambda o: BVHTree.FromPolygons([o.matrix_world @ v.co for v in o.data.vertices], [p.vertices[:] for p in o.data.polygons])
for name in GUNS:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', 'matv_ogpk_tan.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['matv'].scale = (1 / .875,) * 3; bpy.context.view_layer.update(); car = [o for o in O if o.type == 'MESH']; gun = kit(name); turret = O['turret']; keep = turret.matrix_world.copy(); level = Matrix.Translation(O['gun'].matrix_world.translation)

    def pose(turn, up):
        t = Matrix.Translation(keep.translation) @ Matrix.Rotation(math.radians(turn), 4, 'Z') @ Matrix.Translation(-keep.translation); turret.matrix_world = t @ keep; pin = PIN.get(name, Vector())
        for o, m in gun.items(): o.matrix_world = t @ level @ Matrix.Translation(pin) @ Matrix.Rotation(math.radians(up), 4, 'X') @ Matrix.Translation(-pin) @ m
        bpy.context.view_layer.update()

    bad = {}
    for turn, up in [(0, u) for u in (-10, -5, 0, 5, 10, 20, 30)] + [(k * 30, u) for k in range(1, 12) for u in (-10, 0, 20)]:
        pose(turn, up); T = [(o.name, tree(o)) for o in gun]
        for c in car:
            t = tree(c); h = [n for n, g in T if t.overlap(g)]
            if h: bad.setdefault(c.name, {})[turn, up] = h
    for c, q in bad.items(): print('CROSS', name, c, q)
    print('CHECKED', name, len(gun), 'gun parts, crossed besides the pintle:', sorted(c for c in bad if c != 'gpk_pintle'))
    if not OUT: continue
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'; s.render.resolution_x = 900; s.render.resolution_y = 700
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 300; cam.data.ortho_scale = 2.4; pose(0, 0)
    for n, d in (('front', (-.8, 1.5, .8)), ('back', (-1, -1.3, 1.3))):
        b = Vector(d).normalized(); r = Vector((0, 0, 1)).cross(b).normalized(); cam.matrix_world = Matrix.Translation(Vector((0, 0, 2.9)) + b * 50) @ Matrix((r, b.cross(r), b)).transposed().to_4x4()
        s.render.filepath = f'{OUT}_{name}_{n}.png'; bpy.ops.render.render(write_still=True)
