"""Scratch-built MMIST CQ-10B SnowGoose ("Bravo", autogyro-rotor variant) 3D model.

No public 3D model or three-view drawing exists for this airframe, so every solid is authored here from
the published length (2.9 m) and photo proportions; see ART_BRIEF.md for the reference list and the
values that are estimates.

    blender -b --python-exit-code 1 --python ArtSource/CQ10BSnowGoose/build_model.py

Canonical space: forward -Y, up +Z, left +X, metres, ground at z = 0 (same as the other scratch models).
Writes model/cq10b_source.blend, model/cq10b_source.glb and model/views/*.png (Workbench shape check).
Rotor and propeller are separate objects whose origins are their spin hubs.

Objects follow the VectorTrace split so paint.ps1 paints them like the MQ-1 / RQ-11: Fuselage and RotorMast are
airframe paint (height TAN); Fittings, Sensor, LandingGear, PropGuard, Propeller and Rotor are equipment whose
base colours are kept far apart so the job's object_colours ladders can tell the materials apart.
"""
from pathlib import Path
import math
import bpy
import bmesh
from mathutils import Vector, Matrix

ROOT = Path(__file__).resolve().parent
OUT = ROOT/"model"

# --- key dimensions (metres) -------------------------------------------------------------------
NOSE_Y, TAIL_Y = -1.30, 1.20          # fuselage shell 2.5 m; nose to rudder trailing edge 2.92 m (published 2.9 m)
BOX_Y = 0.72                           # constant-section cargo box spans -BOX_Y..BOX_Y
HALF_W = 0.39                          # fuselage half width
BELLY_Z, ROOF_Z = 0.62, 1.42           # skid gear holds the belly ~0.6 m off the ground
MAST_Y = 0.02
HUB_Z = 2.40
ROTOR_R = 3.80                         # estimate: 7.6 m three-blade rotor
PROP_Y, PROP_Z, PROP_R = 1.34, 1.05, 0.58
GUARD_R = 0.66
SKID_X, SKID_R = 0.80, 0.032

# --- materials ---------------------------------------------------------------------------------
# Linear base colours. The VectorTrace ladders read their sRGB luminance (x255):
# paint ~207, metal ~218, dark ~80, glass ~49, prop ~89, tip ~140.
PALETTE = {
    "paint": (0.62, 0.64, 0.65), "metal": (0.70, 0.71, 0.72), "dark": (0.08, 0.08, 0.09),
    "glass": (0.03, 0.04, 0.05), "prop": (0.10, 0.10, 0.10), "tip": (0.55, 0.20, 0.03),
}


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = (*PALETTE[name], 1.0)
        m.use_nodes = True
        b = m.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = (*PALETTE[name], 1.0)
        b.inputs["Roughness"].default_value = 0.2 if name == "glass" else 0.6
    return m


class Part:
    """Collects bmesh geometry for one object; each add() call can use its own material."""

    def __init__(self, name, origin=(0, 0, 0)):
        self.name, self.origin, self.bm, self.mats = name, Vector(origin), bmesh.new(), []

    def _mat(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def add(self, verts, faces, mat="paint", smooth=False):
        vs = [self.bm.verts.new(Vector(v) - self.origin) for v in verts]
        i = self._mat(mat)
        for f in faces:
            face = self.bm.faces.new([vs[k] for k in f])
            face.material_index, face.smooth = i, smooth

    def build(self, sharp_deg=35):
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for m in self.mats:
            me.materials.append(material(m))
        me.set_sharp_from_angle(angle=math.radians(sharp_deg))
        ob = bpy.data.objects.new(self.name, me)
        ob.location = self.origin
        bpy.context.scene.collection.objects.link(ob)
        return ob


# --- primitives --------------------------------------------------------------------------------
def frame(axis):
    a = Vector(axis).normalized()
    t = Vector((1, 0, 0)) if abs(a.x) < 0.9 else Vector((0, 1, 0))
    u = a.cross(t).normalized()
    return u, a.cross(u)


def loft(part, rings, mat="paint", smooth=True, cap0=True, cap1=True):
    n = len(rings[0])
    verts = [v for r in rings for v in r]
    faces = [(i*n + j, i*n + (j+1) % n, (i+1)*n + (j+1) % n, (i+1)*n + j)
             for i in range(len(rings)-1) for j in range(n)]
    if cap0:
        faces.append(tuple(reversed(range(n))))
    if cap1:
        faces.append(tuple((len(rings)-1)*n + j for j in range(n)))
    part.add(verts, faces, mat, smooth)


def tube(part, a, b, r, seg=10, mat="metal"):
    a, b = Vector(a), Vector(b)
    u, v = frame(b - a)
    ring = [u*math.cos(2*math.pi*k/seg)*r + v*math.sin(2*math.pi*k/seg)*r for k in range(seg)]
    loft(part, [[a + p for p in ring], [b + p for p in ring]], mat, smooth=True)


def polyline_tube(part, pts, r, seg=10, mat="metal"):
    """Bent tube through pts; the cross-section frame is parallel-transported so it does not twist."""
    pts = [Vector(p) for p in pts]
    rings, u = [], None
    for i, p in enumerate(pts):
        d = (pts[min(i+1, len(pts)-1)] - pts[max(i-1, 0)]).normalized()
        u = frame(d)[0] if u is None else (u - d*u.dot(d)).normalized()
        v = d.cross(u)
        rings.append([p + u*math.cos(2*math.pi*k/seg)*r + v*math.sin(2*math.pi*k/seg)*r for k in range(seg)])
    loft(part, rings, mat, smooth=True)


def box(part, lo, hi, mat="paint"):
    (x0, y0, z0), (x1, y1, z1) = lo, hi
    v = [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)]
    part.add(v, [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat)


def sphere(part, c, r, seg=16, rings=8, mat="metal", scale=(1, 1, 1)):
    c = Vector(c)
    rs = []
    for i in range(1, rings):
        t = math.pi*i/rings
        rs.append([c + Vector((math.sin(t)*math.cos(2*math.pi*k/seg)*r*scale[0],
                               math.sin(t)*math.sin(2*math.pi*k/seg)*r*scale[1], math.cos(t)*r*scale[2]))
                   for k in range(seg)])
    n = seg
    verts = [c + Vector((0, 0, r*scale[2]))] + [v for ring in rs for v in ring] + [c - Vector((0, 0, r*scale[2]))]
    faces = [(0, 1 + (k+1) % n, 1 + k) for k in range(n)]
    for i in range(rings - 2):
        faces += [(1 + i*n + k, 1 + i*n + (k+1) % n, 1 + (i+1)*n + (k+1) % n, 1 + (i+1)*n + k) for k in range(n)]
    last = len(verts) - 1
    b = 1 + (rings-2)*n
    faces += [(last, b + k, b + (k+1) % n) for k in range(n)]
    part.add(verts, faces, mat, smooth=True)


def torus(part, c, axis, R, r, seg=48, sides=8, mat="metal"):
    c = Vector(c)
    u, v = frame(axis)
    a = Vector(axis).normalized()
    rings = []
    for i in range(seg):
        t = 2*math.pi*i/seg
        radial = u*math.cos(t) + v*math.sin(t)
        rings.append([c + radial*(R + r*math.cos(2*math.pi*k/sides)) + a*r*math.sin(2*math.pi*k/sides)
                      for k in range(sides)])
    verts = [p for ring in rings for p in ring]
    faces = [(i*sides + k, i*sides + (k+1) % sides, ((i+1) % seg)*sides + (k+1) % sides, ((i+1) % seg)*sides + k)
             for i in range(seg) for k in range(sides)]
    part.add(verts, faces, mat, smooth=True)


def rounded_rect(y, hw, z0, z1, r, n=5):
    """Cross-section at station y: rounded rectangle in X/Z, counter-clockwise seen from -Y."""
    r = min(r, hw - 1e-3, (z1 - z0)/2 - 1e-3)
    pts = []
    for cx, cz, a0 in ((hw - r, z0 + r, -90), (hw - r, z1 - r, 0), (-hw + r, z1 - r, 90), (-hw + r, z0 + r, 180)):
        for k in range(n + 1):
            a = math.radians(a0 + 90*k/n)
            pts.append(Vector((cx + r*math.cos(a), y, cz + r*math.sin(a))))
    return pts


def blade(part, root, tip, chord, thick, pitch_deg, up=(0, 0, 1), mat="rotor", taper=1.0):
    """Flat, slightly lens-shaped blade from root to tip; chord direction lies in the plane normal to `up`."""
    root, tip = Vector(root), Vector(tip)
    span = (tip - root).normalized()
    up = Vector(up).normalized()
    c = span.cross(up).normalized()
    p = math.radians(pitch_deg)
    cdir = c*math.cos(p) + up*math.sin(p)
    tdir = up*math.cos(p) - c*math.sin(p)
    rings = []
    for s, ch in ((root, chord), (tip, chord*taper)):
        prof = [(-0.5, 0), (-0.2, 0.5), (0.25, 0.4), (0.5, 0), (0.25, -0.25), (-0.2, -0.3)]
        rings.append([s + cdir*ch*x + tdir*thick*z for x, z in prof])
    loft(part, rings, mat, smooth=False)


# --- airframe ----------------------------------------------------------------------------------
def fuselage():
    body, fit, sensor = Part("Fuselage"), Part("Fittings"), Part("Sensor")
    # (y, half width, belly z, roof z, corner radius) — B-model nose is a flat sensor face, tail tapers to the engine
    stations = [
        (NOSE_Y, 0.25, 0.86, 1.22, 0.10), (NOSE_Y + 0.05, 0.31, 0.76, 1.30, 0.15),
        (NOSE_Y + 0.17, 0.36, 0.68, 1.37, 0.18), (NOSE_Y + 0.38, 0.385, 0.635, 1.41, 0.17),
        (-BOX_Y, HALF_W, BELLY_Z, ROOF_Z, 0.12), (BOX_Y, HALF_W, BELLY_Z, ROOF_Z, 0.12),
        (0.88, 0.375, 0.65, 1.40, 0.17), (1.02, 0.33, 0.72, 1.35, 0.19),
        (1.12, 0.25, 0.82, 1.27, 0.16), (TAIL_Y, 0.15, 0.92, 1.18, 0.10),
    ]
    loft(body, [rounded_rect(*s) for s in stations], "paint")

    # Six cargo / fuel bins: three hinged doors per side, proud of the box sides, with a darker frame.
    bay_y = [(-0.70, -0.25), (-0.22, 0.22), (0.25, 0.70)]
    for sx in (1, -1):
        def side(part, y0, y1, z0, z1, d0, d1, mat):  # box on this side, d = depth out from the skin
            xa, xb = sx*(HALF_W + d0), sx*(HALF_W + d1)
            box(part, (min(xa, xb), y0, z0), (max(xa, xb), y1, z1), mat)
        for y0, y1 in bay_y:
            side(body, y0, y1, 0.70, 1.34, -0.002, 0.012, "paint")             # door
            side(fit, y0 + 0.15, y0 + 0.30, 1.19, 1.235, 0.012, 0.028, "dark")  # latch handle
        for z in (0.685, 1.345):  # bin frame rails along the top and bottom of the bay row
            side(fit, -0.72, 0.72, z - 0.014, z + 0.014, -0.002, 0.020, "metal")
    # roof: rails and two access hatches either side of the mast
    for sx in (1, -1):
        box(fit, (sx*0.30 - 0.018, -0.72, ROOF_Z - 0.01), (sx*0.30 + 0.018, 0.72, ROOF_Z + 0.03), "metal")
    box(body, (-0.22, -0.66, ROOF_Z - 0.01), (0.22, -0.20, ROOF_Z + 0.02), "paint")
    box(body, (-0.22, 0.26, ROOF_Z - 0.01), (0.22, 0.66, ROOF_Z + 0.02), "paint")

    # B-model nose: sensor window and two small lights
    box(sensor, (-0.15, NOSE_Y - 0.012, 0.98), (0.15, NOSE_Y + 0.012, 1.13), "glass")
    for sx in (1, -1):
        sphere(sensor, (sx*0.20, NOSE_Y + 0.06, 0.86), 0.03, 10, 5, "glass")
    # engine cooling inlets on the tail cone and the exhaust stub under the prop
    for sx in (1, -1):
        box(fit, (sx*0.335 - 0.015, 0.90, 1.06), (sx*0.335 + 0.015, 1.02, 1.24), "dark")
    tube(fit, (0.12, 0.98, 0.80), (0.14, 1.20, 0.76), 0.035, 10, "dark")
    rudder(body)
    return body, fit, sensor


def mast(fit):
    m = Part("RotorMast")
    # streamlined pylon from the roof to the head, with a rear brace like the photos show
    rings = []
    for z, s in ((ROOF_Z, 1.25), (ROOF_Z + 0.10, 1.0), (HUB_Z - 0.17, 0.85)):
        rings.append([Vector((0.075*s*math.cos(a), MAST_Y + 0.11*s*math.sin(a) + 0.02, z))
                      for a in (2*math.pi*k/16 for k in range(16))])
    loft(m, rings, "paint")
    tube(fit, (0, MAST_Y + 0.05, HUB_Z - 0.40), (0, 0.70, ROOF_Z + 0.02), 0.024, 8, "metal")
    for sx in (1, -1):
        tube(fit, (sx*0.03, MAST_Y, HUB_Z - 0.75), (sx*0.26, -0.40, ROOF_Z + 0.02), 0.02, 8, "metal")
    # rotor bearing housing (the round "ball" on top of the mast)
    sphere(m, (0, MAST_Y, HUB_Z - 0.10), 0.12, 16, 8, "paint", scale=(1, 1, 0.85))
    return m.build()


def rotor():
    r = Part("Rotor", origin=(0, MAST_Y, HUB_Z))
    hub = Vector((0, MAST_Y, HUB_Z))
    cone = math.radians(2.0)
    # three-blade head: flat hub cap with one grip arm per blade
    sphere(r, hub + Vector((0, 0, 0.03)), 0.10, 18, 6, "metal", scale=(1, 1, 0.45))
    for k in range(3):
        a = math.radians(90 + 120*k)
        d = Vector((math.cos(a), math.sin(a), 0))
        tube(r, hub, hub + d*0.30, 0.032, 10, "metal")
        root = hub + d*0.28
        tip = root + (d*math.cos(cone) + Vector((0, 0, math.sin(cone))))*(ROTOR_R - 0.28)
        band = tip - (tip - root).normalized()*0.30
        blade(r, root, band, 0.19, 0.03, 2.0, mat="prop")
        blade(r, band, tip, 0.19, 0.03, 2.0, mat="tip")  # tip marking band
    return r.build(sharp_deg=30)


def rudder(part):
    """Short rudder fin on the hinge post behind the prop (airframe paint, so it goes in the fuselage)."""
    post_y = PROP_Y + 0.08
    fin = [(0.0, post_y, PROP_Z - 0.36), (0.0, post_y, PROP_Z + 0.36),
           (0.0, post_y + 0.24, PROP_Z + 0.30), (0.0, post_y + 0.24, PROP_Z - 0.30)]
    th = 0.015
    v = [Vector(p) + Vector((th, 0, 0)) for p in fin] + [Vector(p) - Vector((th, 0, 0)) for p in fin]
    part.add(v, [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)], "paint")


def propulsion():
    g = Part("PropGuard")
    torus(g, (0, PROP_Y, PROP_Z), (0, 1, 0), GUARD_R, 0.022, 56, 8, "metal")
    # guard struts back from the tail cone sides and belly
    for ang in (35, 145, 270):
        a = math.radians(ang)
        tip = Vector((GUARD_R*math.cos(a), PROP_Y, PROP_Z + GUARD_R*math.sin(a)))
        base = Vector((0.27*math.cos(a), 0.95, PROP_Z + 0.24*math.sin(a)))
        tube(g, base, tip, 0.017, 8, "metal")
    # rudder: hinge post across the guard behind the prop, with a short fin around the thrust line
    post_y = PROP_Y + 0.08
    tube(g, (0, PROP_Y, PROP_Z + GUARD_R), (0, post_y, PROP_Z + GUARD_R - 0.03), 0.015, 8, "metal")
    tube(g, (0, PROP_Y, PROP_Z - GUARD_R), (0, post_y, PROP_Z - GUARD_R + 0.03), 0.015, 8, "metal")
    tube(g, (0, post_y, PROP_Z - GUARD_R + 0.03), (0, post_y, PROP_Z + GUARD_R - 0.03), 0.014, 8, "metal")
    guard = g.build()

    p = Part("Propeller", origin=(0, PROP_Y, PROP_Z))
    sphere(p, (0, PROP_Y + 0.02, PROP_Z), 0.075, 14, 7, "prop", scale=(1, 1.6, 1))
    tube(p, (0, TAIL_Y - 0.02, PROP_Z), (0, PROP_Y, PROP_Z), 0.04, 12, "dark")
    for k in range(3):  # three-blade pusher on the Rotax 914
        a = math.radians(90 + 120*k)
        d = Vector((math.cos(a), 0, math.sin(a)))
        root, tip = Vector((0, PROP_Y, PROP_Z)) + d*0.07, Vector((0, PROP_Y, PROP_Z)) + d*PROP_R
        blade(p, root, tip, 0.11, 0.022, 22, up=(0, 1, 0), mat="prop", taper=0.6)
    return guard, p.build(sharp_deg=30)


def landing_gear():
    g = Part("LandingGear")
    for sx in (1, -1):
        x = sx*SKID_X
        # skid with upturned toe and short heel kick
        polyline_tube(g, [(x, 1.05, 0.06), (x, 0.95, SKID_R), (x, -0.85, SKID_R), (x, -1.02, 0.06), (x, -1.12, 0.14)],
                      SKID_R, 10, "metal")
        # two splayed legs per side, from the box corners to the skid
        for y_top, y_skid in ((-0.62, -0.70), (0.62, 0.70)):
            top = Vector((sx*(HALF_W - 0.05), y_top, BELLY_Z + 0.04))
            foot = Vector((x, y_skid, SKID_R))
            tube(g, top, foot, 0.03, 10, "metal")
            # shock strut fitting on the bin rail (red-capped dampers like the museum airframe)
            tube(g, top + Vector((sx*0.005, 0, 0.03)), top + Vector((sx*0.02, 0, 0.15)), 0.036, 10, "dark")
            sphere(g, top + Vector((sx*0.02, 0, 0.16)), 0.036, 10, 5, "dark")
        # diagonal brace between the two legs of a side
        tube(g, (sx*(HALF_W + 0.10), -0.66, 0.42), (sx*(HALF_W + 0.10), 0.66, 0.42), 0.018, 8, "metal")
    # cross tubes under the belly, tying the left and right gear together
    for y in (-0.62, 0.62):
        tube(g, (-(HALF_W - 0.05), y, BELLY_Z + 0.02), (HALF_W - 0.05, y, BELLY_Z + 0.02), 0.028, 10, "metal")
    return g.build()


# --- output ------------------------------------------------------------------------------------
def render_views(objs, base):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.display.shading.show_object_outline = True
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 1024
    cam_data = bpy.data.cameras.new("Cam")
    cam = bpy.data.objects.new("Cam", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    centre = Vector((0, 0.1, 1.2))
    views = {  # name: (direction to camera, ortho scale, unused)
        "iso_front": (Vector((-1.0, -1.3, 0.75)), 4.8, False), "iso_rear": (Vector((1.1, 1.3, 0.8)), 4.8, False),
        "side": (Vector((-1, 0, 0)), 4.2, True), "front": (Vector((0, -1, 0)), 4.2, True),
        "top": (Vector((0, 0, 1)), 8.2, True), "game_east54": (None, 4.8, False),
    }
    out = OUT/"views"
    out.mkdir(parents=True, exist_ok=True)
    for name, (d, scale, ortho) in views.items():
        if name == "game_east54":  # nose to screen-right (east), starboard toward the camera, 54° elevation
            el = math.radians(54)
            d = Vector((math.cos(el), 0, math.sin(el)))
            ob_rot = Matrix.Rotation(math.radians(90), 4, "Z")
        else:
            ob_rot = Matrix.Identity(4)
        for o in objs:
            o.matrix_world = ob_rot @ base[o.name]
        c = ob_rot @ centre
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = scale
        if name == "top":
            centre_top = c.copy()
            centre_top.z = 1.2
            cam.location = centre_top + Vector((0, 0, 10))
            cam.rotation_euler = (0, 0, 0)
        else:
            cam.location = c + d.normalized()*12
            cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(out/f"{name}.png")
        bpy.ops.render.render(write_still=True)
    for o in objs:
        o.matrix_world = base[o.name]


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body, fit, sensor = fuselage()
    mast_ob = mast(fit)
    objs = [body.build(), mast_ob, fit.build(), sensor.build(), rotor(), *propulsion(), landing_gear()]
    OUT.mkdir(parents=True, exist_ok=True)
    bpy.context.view_layer.update()
    stats = {o.name: len(o.data.polygons) for o in objs}
    print("faces", stats, "total", sum(stats.values()))
    pts = [o.matrix_world @ v.co for o in objs for v in o.data.vertices]
    for o in objs:
        zs = [(o.matrix_world @ v.co).z for v in o.data.vertices]
        print("zrange", o.name, round(min(zs), 3), round(max(zs), 3))
    print("bounds", [round(min(p[i] for p in pts), 3) for i in range(3)], [round(max(p[i] for p in pts), 3) for i in range(3)])
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/"cq10b_source.blend"))
    bpy.ops.export_scene.gltf(filepath=str(OUT/"cq10b_source.glb"), export_format="GLB", use_selection=False)
    render_views(objs, {o.name: o.matrix_world.copy() for o in objs})


main()
