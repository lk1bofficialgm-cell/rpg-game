"""Treasure chest scene, built from code in Blender.

Run with either:
    blender -b -P blender/treasure_chest.py
    python blender/treasure_chest.py        (needs `pip install bpy`)

Set QUICK=1 for a fast low-res test render.
Outputs go to blender/out/.
"""
import math
import os
import random

import bpy  # noqa: must come before bmesh when run as a module
import bmesh
from mathutils import Euler, Matrix, Vector

QUICK = os.environ.get("QUICK") == "1"
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
os.makedirs(OUT, exist_ok=True)
random.seed(7)

# ---------------------------------------------------------------- reset
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
col = scene.collection


# ---------------------------------------------------------------- materials
def principled(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    return m, nt, bsdf


def mat_wood():
    m, nt, bsdf = principled("Wood")
    n = nt.nodes
    L = nt.links
    tc = n.new("ShaderNodeTexCoord")
    mapping = n.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (1.0, 6.0, 6.0)
    L.new(tc.outputs["Object"], mapping.inputs["Vector"])
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 3.0
    noise.inputs["Detail"].default_value = 6.0
    L.new(mapping.outputs["Vector"], noise.inputs["Vector"])
    wave = n.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "Z"
    wave.inputs["Scale"].default_value = 2.5
    wave.inputs["Distortion"].default_value = 6.0
    wave.inputs["Detail"].default_value = 3.0
    L.new(mapping.outputs["Vector"], wave.inputs["Vector"])
    # per-plank variation
    info = n.new("ShaderNodeObjectInfo")
    mix = n.new("ShaderNodeMath")
    mix.operation = "MULTIPLY_ADD"
    mix.inputs[1].default_value = 0.6
    L.new(wave.outputs["Fac"], mix.inputs[0])
    L.new(info.outputs["Random"], mix.inputs[2])
    mix2 = n.new("ShaderNodeMath")
    mix2.operation = "MULTIPLY"
    mix2.inputs[1].default_value = 0.75
    L.new(mix.outputs[0], mix2.inputs[0])
    ramp = n.new("ShaderNodeValToRGB")
    els = ramp.color_ramp.elements
    els[0].position = 0.0
    els[0].color = (0.07, 0.028, 0.010, 1)
    els[1].position = 1.0
    els[1].color = (0.36, 0.16, 0.05, 1)
    mid = els.new(0.5)
    mid.color = (0.18, 0.08, 0.03, 1)
    L.new(mix2.outputs[0], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    rr = n.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value = 0.45
    rr.inputs["To Max"].default_value = 0.75
    L.new(noise.outputs["Fac"], rr.inputs["Value"])
    L.new(rr.outputs["Result"], bsdf.inputs["Roughness"])
    bump = n.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.25
    bump.inputs["Distance"].default_value = 0.01
    L.new(wave.outputs["Fac"], bump.inputs["Height"])
    L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def mat_metal(name, color, rough, rough_var=0.15, scale=8.0):
    m, nt, bsdf = principled(name)
    n = nt.nodes
    L = nt.links
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Metallic"].default_value = 1.0
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = scale
    noise.inputs["Detail"].default_value = 8.0
    rr = n.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value = rough - rough_var
    rr.inputs["To Max"].default_value = rough + rough_var
    L.new(noise.outputs["Fac"], rr.inputs["Value"])
    L.new(rr.outputs["Result"], bsdf.inputs["Roughness"])
    bump = n.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = 0.08
    L.new(noise.outputs["Fac"], bump.inputs["Height"])
    L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return m


def mat_gem(name, color):
    m, nt, bsdf = principled(name)
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = 0.0
    bsdf.inputs["Transmission Weight"].default_value = 1.0
    bsdf.inputs["IOR"].default_value = 2.2
    bsdf.inputs["Emission Color"].default_value = (*color, 1)
    bsdf.inputs["Emission Strength"].default_value = 0.35
    return m


def mat_floor():
    m, nt, bsdf = principled("Floor")
    n = nt.nodes
    L = nt.links
    tc = n.new("ShaderNodeTexCoord")
    brick = n.new("ShaderNodeTexBrick")
    brick.inputs["Scale"].default_value = 1.5
    brick.inputs["Mortar Size"].default_value = 0.015
    brick.inputs["Brick Width"].default_value = 1.0
    brick.inputs["Row Height"].default_value = 0.7
    brick.inputs["Color1"].default_value = (0.05, 0.048, 0.047, 1)
    brick.inputs["Color2"].default_value = (0.028, 0.027, 0.027, 1)
    brick.inputs["Mortar"].default_value = (0.015, 0.014, 0.013, 1)
    L.new(tc.outputs["Object"], brick.inputs["Vector"])
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 6.0
    noise.inputs["Detail"].default_value = 10.0
    L.new(tc.outputs["Object"], noise.inputs["Vector"])
    mixc = n.new("ShaderNodeMix")
    mixc.data_type = "RGBA"
    mixc.blend_type = "MULTIPLY"
    mixc.inputs["Factor"].default_value = 0.6
    L.new(brick.outputs["Color"], mixc.inputs["A"])
    L.new(noise.outputs["Color"], mixc.inputs["B"])
    L.new(mixc.outputs["Result"], bsdf.inputs["Base Color"])
    rr = n.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value = 0.55
    rr.inputs["To Max"].default_value = 0.9
    L.new(noise.outputs["Fac"], rr.inputs["Value"])
    L.new(rr.outputs["Result"], bsdf.inputs["Roughness"])
    h = n.new("ShaderNodeMath")
    h.operation = "MULTIPLY_ADD"
    h.inputs[2].default_value = 0.0
    h.inputs[1].default_value = 0.3
    L.new(noise.outputs["Fac"], h.inputs[0])
    h2 = n.new("ShaderNodeMath")
    h2.operation = "ADD"
    L.new(brick.outputs["Fac"], h2.inputs[0])
    L.new(h.outputs[0], h2.inputs[1])
    bump = n.new("ShaderNodeBump")
    bump.invert = True
    bump.inputs["Strength"].default_value = 0.6
    L.new(h2.outputs[0], bump.inputs["Height"])
    L.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    return m


WOOD = mat_wood()
IRON = mat_metal("Iron", (0.05, 0.048, 0.046), 0.45)
GOLD = mat_metal("Gold", (1.0, 0.66, 0.26), 0.22, 0.08, 20.0)
COIN_GOLD = mat_metal("CoinGold", (1.0, 0.70, 0.30), 0.18, 0.06, 40.0)
DARK = principled("Keyhole")[0]
DARK.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.0, 0.0, 0.0, 1)
GEMS = [
    mat_gem("Ruby", (0.9, 0.02, 0.05)),
    mat_gem("Sapphire", (0.05, 0.2, 1.0)),
    mat_gem("Emerald", (0.02, 0.8, 0.2)),
    mat_gem("Amethyst", (0.6, 0.1, 1.0)),
]


# ---------------------------------------------------------------- helpers
def link(obj):
    col.objects.link(obj)
    return obj


def finish(obj, mat, bevel=0.012, segs=3, smooth=True):
    obj.data.materials.append(mat)
    if smooth:
        for p in obj.data.polygons:
            p.use_smooth = True
    if bevel:
        b = obj.modifiers.new("Bevel", "BEVEL")
        b.width = bevel
        b.segments = segs
        b.limit_method = "ANGLE"
        b.angle_limit = math.radians(40)
        b.harden_normals = True
    return obj


def box(name, size, loc, mat, rot=(0, 0, 0), bevel=0.012, jitter=0.0):
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bm.to_mesh(me)
    bm.free()
    obj = link(bpy.data.objects.new(name, me))
    obj.location = loc
    r = [a + random.uniform(-jitter, jitter) for a in rot]
    obj.rotation_euler = Euler(r)
    return finish(obj, mat, bevel)


def arc(name, r_in, r_out, a0, a1, x0, x1, mat, center=(0, 0, 0), steps=24, bevel=0.01):
    """Curved strip around the X axis: used for the lid planks and bands."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    rings = []
    for k in range(steps + 1):
        a = a0 + (a1 - a0) * k / steps
        c, s = math.cos(a), math.sin(a)
        ring = [
            bm.verts.new((x0, r_in * c, r_in * s)),
            bm.verts.new((x0, r_out * c, r_out * s)),
            bm.verts.new((x1, r_out * c, r_out * s)),
            bm.verts.new((x1, r_in * c, r_in * s)),
        ]
        rings.append(ring)
    for k in range(steps):
        A, B = rings[k], rings[k + 1]
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((A[i], A[j], B[j], B[i]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    obj = link(bpy.data.objects.new(name, me))
    obj.location = center
    return finish(obj, mat, bevel)


def rivet(loc, normal_axis, mat=GOLD, r=0.02):
    me = bpy.data.meshes.get("RivetMesh")
    if me is None:
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=8, radius=1.0)
        me = bpy.data.meshes.new("RivetMesh")
        bm.to_mesh(me)
        bm.free()
        for p in me.polygons:
            p.use_smooth = True
        me.materials.append(mat)
    obj = link(bpy.data.objects.new("Rivet", me))
    obj.location = loc
    s = [r, r, r]
    s["xyz".index(normal_axis)] = r * 0.45
    obj.scale = s
    return obj


# ---------------------------------------------------------------- chest body
W, D, H = 2.0, 1.3, 1.0  # width (x), depth (y), body height (z)
T = 0.08  # plank thickness
hx, hy = W / 2, D / 2

box("Bottom", (W, D, 0.08), (0, 0, 0.04), WOOD)
rows = 3
row_h = (H - 0.06) / rows
for i in range(rows):
    z = 0.06 + row_h * i + row_h / 2
    for sy in (-1, 1):
        box(f"Plank_FB_{i}_{sy}", (W - 0.02, T, row_h - 0.012),
            (0, sy * (hy - T / 2), z), WOOD, jitter=0.006)
    for sx in (-1, 1):
        box(f"Plank_S_{i}_{sx}", (T, D - 2 * T - 0.004, row_h - 0.012),
            (sx * (hx - T / 2 - 0.01), 0, z), WOOD, jitter=0.006)

# iron straps on front/back
for sy in (-1, 1):
    for sx in (-0.55, 0.55):
        box("Strap", (0.15, 0.02, H - 0.04), (sx, sy * (hy + 0.01), H / 2), IRON, bevel=0.006)
        for z in (0.22, 0.45, 0.68):
            rivet((sx - 0.04, sy * (hy + 0.022), z), "y")
            rivet((sx + 0.04, sy * (hy + 0.022), z), "y")

# rims top and bottom
for z, h in ((H - 0.05, 0.1), (0.07, 0.12)):
    for sy in (-1, 1):
        box("Rim", (W + 0.05, 0.025, h), (0, sy * (hy + 0.0125), z), IRON, bevel=0.006)
    for sx in (-1, 1):
        box("Rim", (0.025, D + 0.05, h), (sx * (hx + 0.0125), 0, z), IRON, bevel=0.006)

# gold corner brackets
for sx in (-1, 1):
    for sy in (-1, 1):
        box("Corner", (0.18, 0.03, H + 0.01), (sx * (hx - 0.07), sy * (hy + 0.03), H / 2), GOLD, bevel=0.008)
        box("Corner", (0.03, 0.18, H + 0.01), (sx * (hx + 0.03), sy * (hy - 0.07), H / 2), GOLD, bevel=0.008)
        for z in (0.12, H / 2, H - 0.12):
            rivet((sx * (hx - 0.05), sy * (hy + 0.047), z), "y", IRON, 0.018)
            rivet((sx * (hx + 0.047), sy * (hy - 0.05), z), "x", IRON, 0.018)
        # little feet
        box("Foot", (0.2, 0.2, 0.05), (sx * (hx - 0.08), sy * (hy - 0.08), -0.0), GOLD, bevel=0.015)

# lock plate with keyhole
box("LockPlate", (0.3, 0.035, 0.34), (0, -(hy + 0.04), H - 0.2), GOLD, bevel=0.025)
bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=0.035, depth=0.02,
                                    location=(0, -(hy + 0.055), H - 0.17),
                                    rotation=(math.radians(90), 0, 0))
kh = bpy.context.active_object
kh.data.materials.append(DARK)
box("KeySlot", (0.03, 0.02, 0.08), (0, -(hy + 0.055), H - 0.22), DARK, bevel=0.0)
for x in (-0.11, 0.11):
    for z in (H - 0.07, H - 0.33):
        rivet((x, -(hy + 0.06), z), "y", IRON, 0.016)

# ---------------------------------------------------------------- lid
lid_parts = []
R = hy
n_planks = 5
gap = 0.012
for i in range(n_planks):
    a0 = math.pi * i / n_planks + gap / 2
    a1 = math.pi * (i + 1) / n_planks - gap / 2
    p = arc(f"LidPlank{i}", R - T, R, a0, a1, -hx + 0.01, hx - 0.01, WOOD, center=(0, 0, H), steps=8)
    p.rotation_euler.x = random.uniform(-0.004, 0.004)
    lid_parts.append(p)
for sx in (-1, 1):
    lid_parts.append(arc("LidCap", 0.0005, R - 0.01, 0, math.pi,
                         sx * hx - 0.07 * (sx > 0), sx * hx + 0.07 * (sx < 0) - 0.0,
                         WOOD, center=(0, 0, H), steps=24))
    # gold edge bands on the lid ends
    lid_parts.append(arc("LidEdge", R - 0.02, R + 0.03, -0.0, math.pi,
                         *((hx - 0.04, hx + 0.02) if sx > 0 else (-hx - 0.02, -hx + 0.04)),
                         GOLD, center=(0, 0, H), steps=48, bevel=0.008))
for sx in (-0.55, 0.55):
    lid_parts.append(arc("LidStrap", R, R + 0.02, 0, math.pi, sx - 0.075, sx + 0.075,
                         IRON, center=(0, 0, H), steps=48, bevel=0.006))
    for k in range(1, 6):
        a = math.pi * k / 6
        for dx in (-0.04, 0.04):
            r = rivet((sx + dx, (R + 0.022) * math.cos(a), H + (R + 0.022) * math.sin(a)), "y")
            r.rotation_euler.x = a - math.pi / 2
            lid_parts.append(r)
# hasp on the front of the lid
hasp = box("Hasp", (0.16, 0.03, 0.22), (0, -(R + 0.02), H + 0.05), GOLD, bevel=0.02)
lid_parts.append(hasp)

pivot = link(bpy.data.objects.new("LidPivot", None))
pivot.location = (0, hy, H)
bpy.context.view_layer.update()
inv = pivot.matrix_world.inverted()
for p in lid_parts:
    p.parent = pivot
    p.matrix_parent_inverse = inv
pivot.rotation_euler.x = math.radians(-102)

# ---------------------------------------------------------------- gold inside
ix, iy = hx - T - 0.02, hy - T - 0.02


def heap(x, y):
    return 0.80 + 0.36 * math.exp(-(x * x / 0.55 + (y + 0.05) ** 2 / 0.22))


me = bpy.data.meshes.new("GoldHeap")
bm = bmesh.new()
nx, ny = 40, 26
grid = []
for j in range(ny + 1):
    row = []
    for i in range(nx + 1):
        x = -ix + 2 * ix * i / nx
        y = -iy + 2 * iy * j / ny
        row.append(bm.verts.new((x, y, heap(x, y))))
    grid.append(row)
for j in range(ny):
    for i in range(nx):
        bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
bm.to_mesh(me)
bm.free()
heap_obj = link(bpy.data.objects.new("GoldHeap", me))
finish(heap_obj, GOLD, bevel=0)

# shared coin mesh
bm = bmesh.new()
bmesh.ops.create_cone(bm, cap_ends=True, segments=32, radius1=0.055, radius2=0.055, depth=0.012)
coin_me = bpy.data.meshes.new("Coin")
bm.to_mesh(coin_me)
bm.free()
coin_me.materials.append(COIN_GOLD)
for p in coin_me.polygons:
    p.use_smooth = True
coin_tpl = bpy.data.objects.new("CoinTpl", coin_me)
bv = coin_tpl.modifiers.new("Bevel", "BEVEL")
bv.width = 0.003
bv.segments = 2
bv.harden_normals = True


def coin(loc, rot):
    o = link(bpy.data.objects.new("Coin", coin_me))
    o.location = loc
    o.rotation_euler = rot
    m = o.modifiers.new("Bevel", "BEVEL")
    m.width = 0.003
    m.segments = 2
    m.harden_normals = True
    return o


def surface_rot(x, y, tilt):
    e = 0.01
    dzdx = (heap(x + e, y) - heap(x - e, y)) / (2 * e)
    dzdy = (heap(x, y + e) - heap(x, y - e)) / (2 * e)
    n = Vector((-dzdx, -dzdy, 1)).normalized()
    q = Vector((0, 0, 1)).rotation_difference(n)
    e2 = Euler((random.uniform(-tilt, tilt), random.uniform(-tilt, tilt), random.uniform(0, 6.28)))
    return (q.to_matrix() @ e2.to_matrix()).to_euler()


n_coins = 160 if QUICK else 650
for _ in range(n_coins):
    x = random.uniform(-ix + 0.05, ix - 0.05)
    y = random.uniform(-iy + 0.05, iy - 0.05)
    coin((x, y, heap(x, y) + random.uniform(0.0, 0.02)), surface_rot(x, y, 0.6))

# coins spilling over the front edge and on the floor
for _ in range(10):
    x = random.uniform(-0.8, 0.8)
    coin((x, -hy + random.uniform(-0.02, 0.03), H + 0.012),
         Euler((random.uniform(-0.5, 0.5), random.uniform(-0.3, 0.3), random.uniform(0, 6.28))))
for _ in range(45):
    a = random.uniform(math.radians(200), math.radians(340))
    d = random.uniform(0.75, 1.8)
    x, y = d * math.cos(a) * 1.2, d * math.sin(a) * 0.9 - 0.1
    if abs(x) < hx + 0.05 and abs(y) < hy + 0.05:
        continue
    coin((x, y, 0.006 + random.uniform(0, 0.004)),
         Euler((random.uniform(-0.08, 0.08), random.uniform(-0.08, 0.08), random.uniform(0, 6.28))))
# a couple of leaning coins and stacks
for x, y, n in ((-1.35, -1.0, 9), (-0.95, -1.3, 5), (0.55, -1.25, 7)):
    for k in range(n):
        coin((x + random.uniform(-0.006, 0.006), y + random.uniform(-0.006, 0.006), 0.006 + k * 0.0125),
             Euler((0, 0, random.uniform(0, 6.28))))
coin((-0.4, -1.15, 0.05), Euler((math.radians(80), 0, math.radians(20))))

# ---------------------------------------------------------------- gems
def gem(loc, mat, size=1.0, rot=None):
    bm = bmesh.new()
    seg = 8
    r = 0.07 * size
    top = [bm.verts.new((0.62 * r * math.cos(2 * math.pi * k / seg + math.pi / seg),
                         0.62 * r * math.sin(2 * math.pi * k / seg + math.pi / seg), 0.035 * size))
           for k in range(seg)]
    girdle = [bm.verts.new((r * math.cos(2 * math.pi * k / seg), r * math.sin(2 * math.pi * k / seg), 0))
              for k in range(seg)]
    tip = bm.verts.new((0, 0, -0.075 * size))
    bm.faces.new(top)
    for k in range(seg):
        j = (k + 1) % seg
        bm.faces.new((girdle[k], girdle[j], top[k]))
        bm.faces.new((top[k], girdle[j], top[j]))
        bm.faces.new((girdle[j], girdle[k], tip))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Gem")
    bm.to_mesh(me)
    bm.free()
    me.materials.append(mat)
    o = link(bpy.data.objects.new("Gem", me))
    o.location = loc
    o.rotation_euler = rot or Euler((random.uniform(-0.6, 0.6), random.uniform(-0.6, 0.6), random.uniform(0, 6)))
    return o


for (x, y), m, s in (((-0.25, -0.15), GEMS[0], 1.3), ((0.3, 0.0), GEMS[1], 1.1),
                     ((0.05, 0.2), GEMS[2], 1.0), ((-0.6, 0.15), GEMS[3], 0.9),
                     ((0.65, -0.25), GEMS[0], 0.8), ((-0.05, -0.32), GEMS[1], 0.8)):
    gem((x, y, heap(x, y) + 0.05 * s), m, s)
gem((-1.1, -1.05, 0.06), GEMS[2], 1.0, Euler((math.radians(70), 0, 0.5)))
gem((0.95, -1.45, 0.06), GEMS[3], 0.9, Euler((math.radians(-65), 0.3, 1.2)))

# ---------------------------------------------------------------- goblet
profile = [(0.0, 0.0), (0.13, 0.0), (0.14, 0.012), (0.12, 0.03), (0.05, 0.06), (0.028, 0.09),
           (0.025, 0.15), (0.045, 0.17), (0.028, 0.19), (0.04, 0.22), (0.10, 0.26),
           (0.13, 0.33), (0.14, 0.42), (0.13, 0.42), (0.12, 0.34), (0.095, 0.275), (0.0, 0.25)]
me = bpy.data.meshes.new("GobletProfile")
me.from_pydata([(r, 0, z) for r, z in profile], [(i, i + 1) for i in range(len(profile) - 1)], [])
goblet = link(bpy.data.objects.new("Goblet", me))
sc = goblet.modifiers.new("Screw", "SCREW")
sc.steps = 64
sc.render_steps = 64
sc.use_merge_vertices = True
sc.use_smooth_shade = True
sub = goblet.modifiers.new("Sub", "SUBSURF")
sub.levels = 2
sub.render_levels = 2
goblet.data.materials.append(GOLD)
goblet.location = (1.5, -0.75, 0)
goblet.scale = (1.1, 1.1, 1.1)
gem((1.5 - 0.135 * 1.1, -0.75, 0.37), GEMS[0], 0.35, Euler((0, math.radians(90), 0)))
gem((1.5, -0.75 - 0.135 * 1.1, 0.37), GEMS[1], 0.35, Euler((math.radians(-90), 0, 0)))

# ---------------------------------------------------------------- floor + world
bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, -0.025))
floor = bpy.context.active_object
floor.data.materials.append(mat_floor())

world = bpy.data.worlds.new("World")
scene.world = world
world.use_nodes = True
bg = world.node_tree.nodes["Background"]
bg.inputs["Color"].default_value = (0.008, 0.01, 0.018, 1)
bg.inputs["Strength"].default_value = 1.0

# ---------------------------------------------------------------- lights
def area(name, loc, power, color, size, target=(0, 0, 0.6)):
    ld = bpy.data.lights.new(name, "AREA")
    ld.energy = power
    ld.color = color
    ld.size = size
    o = link(bpy.data.objects.new(name, ld))
    o.location = loc
    d = Vector(target) - Vector(loc)
    o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    return o


area("Key", (-3.6, -3.2, 4.6), 450, (1.0, 0.86, 0.72), 2.5)
area("Rim", (3.2, 3.6, 3.2), 1100, (0.55, 0.7, 1.0), 2.0, (0, 0, 0.9))
area("Fill", (2.5, -4.5, 1.5), 60, (0.8, 0.85, 1.0), 4.0)
glow = bpy.data.lights.new("Glow", "POINT")
glow.energy = 18
glow.color = (1.0, 0.65, 0.25)
glow.shadow_soft_size = 0.4
g = link(bpy.data.objects.new("Glow", glow))
g.location = (0, -0.3, 1.9)

# ---------------------------------------------------------------- camera
target = link(bpy.data.objects.new("CamTarget", None))
target.location = (0.1, 0.0, 0.8)
cam_d = bpy.data.cameras.new("Camera")
cam_d.lens = 40
cam_d.dof.use_dof = True
cam_d.dof.focus_object = target
cam_d.dof.aperture_fstop = 5.6
cam = link(bpy.data.objects.new("Camera", cam_d))
cam.location = (-2.6, -5.0, 2.55)
tr = cam.constraints.new("TRACK_TO")
tr.target = target
tr.track_axis = "TRACK_NEGATIVE_Z"
tr.up_axis = "UP_Y"
scene.camera = cam

# ---------------------------------------------------------------- render
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 24 if QUICK else 160
scene.cycles.use_adaptive_sampling = True
scene.cycles.adaptive_threshold = 0.02
scene.cycles.use_denoising = True
scene.cycles.caustics_reflective = False
scene.cycles.caustics_refractive = False
scene.render.resolution_x = 800 if QUICK else 1600
scene.render.resolution_y = 600 if QUICK else 1200
scene.render.film_transparent = False
scene.view_settings.look = "AgX - Medium High Contrast"
scene.render.filepath = os.path.join(OUT, "treasure_chest_quick.png" if QUICK else "treasure_chest.png")

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "treasure_chest.blend"))
bpy.ops.render.render(write_still=True)
print("Saved", scene.render.filepath)
