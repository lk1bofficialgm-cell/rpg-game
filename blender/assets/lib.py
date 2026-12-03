"""Shared toolkit for building RPG assets in Blender from code.

Each asset script does:
    import lib
    lib.reset()
    ... build objects with the helpers below ...
    lib.export("name", objs)          # bakes procedural textures, writes out/assets/name.glb
    lib.thumbnail("name")             # re-imports the GLB and renders out/assets/thumbs/name.png

Conventions: 1 unit = 1 metre, Z up in Blender (Y up in the GLB), the asset stands on Z=0,
centred on X/Y, and its front faces -Y in Blender (+Z in the GLB).
"""
import math
import os
import random
import tempfile

import bpy  # noqa: must come before bmesh when run as a module
import bmesh
from mathutils import Euler, Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "out", "assets")
THUMBS = os.path.join(OUT, "thumbs")
os.makedirs(THUMBS, exist_ok=True)
QUICK = os.environ.get("QUICK") == "1"


def reset(seed=1):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    random.seed(seed)


def col():
    return bpy.context.scene.collection


# =================================================================== materials
def _mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    return m, nt, nt.nodes["Principled BSDF"]


def simple(name, color, metal=0.0, rough=0.5, emit=0.0, alpha=1.0):
    """Plain material that exports to glTF as-is."""
    m, nt, b = _mat(name)
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*color, 1)
        b.inputs["Emission Strength"].default_value = emit
    if alpha < 1:
        b.inputs["Alpha"].default_value = alpha
        try:
            m.surface_render_method = "BLENDED"
        except Exception:
            m.blend_method = "BLEND"
    return m


def metal(name, color, rough=0.3):
    return simple(name, color, 1.0, rough)


GOLD_C = (1.0, 0.66, 0.26)
IRON_C = (0.05, 0.048, 0.046)
STEEL_C = (0.62, 0.63, 0.66)
BRONZE_C = (0.75, 0.42, 0.18)


def _ramp(nt, colors):
    r = nt.nodes.new("ShaderNodeValToRGB")
    els = r.color_ramp.elements
    els[0].position, els[0].color = colors[0][0], (*colors[0][1], 1)
    els[1].position, els[1].color = colors[-1][0], (*colors[-1][1], 1)
    for pos, c in colors[1:-1]:
        e = els.new(pos)
        e.color = (*c, 1)
    return r


def _bump(nt, height_socket, strength, distance=0.01, invert=False):
    b = nt.nodes.new("ShaderNodeBump")
    b.inputs["Strength"].default_value = strength
    b.inputs["Distance"].default_value = distance
    b.invert = invert
    nt.links.new(height_socket, b.inputs["Height"])
    return b


def _rand_attr(nt):
    a = nt.nodes.new("ShaderNodeAttribute")
    a.attribute_name = "rand"
    return a


def wood(name="Wood", axis="X", dark=(0.07, 0.028, 0.010), mid=(0.18, 0.08, 0.03),
         light=(0.36, 0.16, 0.05), grain=6.0, rough=(0.45, 0.75)):
    """Procedural wood, baked on export. `axis` is the world axis the grain runs along.
    Each separate object gets its own tone (via the 'rand' attribute set on export / by set_rand)."""
    m, nt, b = _mat(name)
    n, L = nt.nodes, nt.links
    tc = n.new("ShaderNodeTexCoord")
    mp = n.new("ShaderNodeMapping")
    s = [grain, grain, grain]
    s["XYZ".index(axis)] = 1.0
    mp.inputs["Scale"].default_value = s
    L.new(tc.outputs["Object"], mp.inputs["Vector"])
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 3.0
    noise.inputs["Detail"].default_value = 6.0
    L.new(mp.outputs["Vector"], noise.inputs["Vector"])
    wave = n.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "Z" if axis != "Z" else "X"
    wave.inputs["Scale"].default_value = 2.5
    wave.inputs["Distortion"].default_value = 6.0
    wave.inputs["Detail"].default_value = 3.0
    L.new(mp.outputs["Vector"], wave.inputs["Vector"])
    ma = n.new("ShaderNodeMath")
    ma.operation = "MULTIPLY_ADD"
    ma.inputs[1].default_value = 0.6
    L.new(wave.outputs["Fac"], ma.inputs[0])
    L.new(_rand_attr(nt).outputs["Fac"], ma.inputs[2])
    mu = n.new("ShaderNodeMath")
    mu.operation = "MULTIPLY"
    mu.inputs[1].default_value = 0.75
    L.new(ma.outputs[0], mu.inputs[0])
    ramp = _ramp(nt, [(0, dark), (0.5, mid), (1, light)])
    L.new(mu.outputs[0], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], b.inputs["Base Color"])
    rr = n.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value, rr.inputs["To Max"].default_value = rough
    L.new(noise.outputs["Fac"], rr.inputs["Value"])
    L.new(rr.outputs["Result"], b.inputs["Roughness"])
    L.new(_bump(nt, wave.outputs["Fac"], 0.25).outputs["Normal"], b.inputs["Normal"])
    m["bake"] = True
    return m


def stone(name="Stone", c1=(0.16, 0.155, 0.15), c2=(0.07, 0.068, 0.066), scale=4.0,
          rough=(0.7, 0.95), bump=0.5, moss=None):
    """Procedural rock/stone, baked on export. Optional moss colour on upward faces."""
    m, nt, b = _mat(name)
    n, L = nt.nodes, nt.links
    tc = n.new("ShaderNodeTexCoord")
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = scale
    noise.inputs["Detail"].default_value = 12.0
    noise.inputs["Roughness"].default_value = 0.6
    L.new(tc.outputs["Object"], noise.inputs["Vector"])
    vor = n.new("ShaderNodeTexVoronoi")
    vor.feature = "DISTANCE_TO_EDGE"
    vor.inputs["Scale"].default_value = scale * 0.8
    L.new(tc.outputs["Object"], vor.inputs["Vector"])
    ramp = _ramp(nt, [(0.3, c2), (0.7, c1)])
    L.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    color_out = ramp.outputs["Color"]
    if moss:
        geo = n.new("ShaderNodeNewGeometry")
        sep = n.new("ShaderNodeSeparateXYZ")
        L.new(geo.outputs["Normal"], sep.inputs["Vector"])
        mr = n.new("ShaderNodeMapRange")
        mr.inputs["From Min"].default_value = 0.55
        mr.inputs["From Max"].default_value = 0.85
        L.new(sep.outputs["Z"], mr.inputs["Value"])
        mm = n.new("ShaderNodeMath")
        mm.operation = "MULTIPLY"
        L.new(mr.outputs["Result"], mm.inputs[0])
        L.new(noise.outputs["Fac"], mm.inputs[1])
        mm2 = n.new("ShaderNodeMath")
        mm2.operation = "GREATER_THAN"
        mm2.inputs[1].default_value = 0.3
        L.new(mm.outputs[0], mm2.inputs[0])
        mix = n.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        L.new(mm2.outputs[0], mix.inputs["Factor"])
        L.new(color_out, mix.inputs["A"])
        mix.inputs["B"].default_value = (*moss, 1)
        color_out = mix.outputs["Result"]
    L.new(color_out, b.inputs["Base Color"])
    rr = n.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value, rr.inputs["To Max"].default_value = rough
    L.new(noise.outputs["Fac"], rr.inputs["Value"])
    L.new(rr.outputs["Result"], b.inputs["Roughness"])
    h = n.new("ShaderNodeMath")
    h.operation = "ADD"
    L.new(noise.outputs["Fac"], h.inputs[0])
    L.new(vor.outputs["Distance"], h.inputs[1])
    L.new(_bump(nt, h.outputs[0], bump).outputs["Normal"], b.inputs["Normal"])
    m["bake"] = True
    return m


def cloth(name="Cloth", color=(0.5, 0.08, 0.06), var=0.25, scale=60.0, rough=0.85):
    """Woven fabric / leather look: colour variation plus fine bump. Baked on export."""
    m, nt, b = _mat(name)
    n, L = nt.nodes, nt.links
    tc = n.new("ShaderNodeTexCoord")
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 5.0
    noise.inputs["Detail"].default_value = 8.0
    L.new(tc.outputs["Object"], noise.inputs["Vector"])
    fine = n.new("ShaderNodeTexNoise")
    fine.inputs["Scale"].default_value = scale
    fine.inputs["Detail"].default_value = 2.0
    L.new(tc.outputs["Object"], fine.inputs["Vector"])
    dark = tuple(c * (1 - var) for c in color)
    light = tuple(min(1, c * (1 + var)) for c in color)
    ramp = _ramp(nt, [(0.3, dark), (0.7, light)])
    L.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough
    L.new(_bump(nt, fine.outputs["Fac"], 0.3, 0.005).outputs["Normal"], b.inputs["Normal"])
    m["bake"] = True
    return m


def leaves(name="Leaves", c1=(0.05, 0.22, 0.04), c2=(0.18, 0.42, 0.06), scale=6.0):
    """Stylised foliage colour variation. Baked on export."""
    m, nt, b = _mat(name)
    n, L = nt.nodes, nt.links
    tc = n.new("ShaderNodeTexCoord")
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = scale
    noise.inputs["Detail"].default_value = 4.0
    L.new(tc.outputs["Object"], noise.inputs["Vector"])
    ramp = _ramp(nt, [(0.35, c1), (0.65, c2)])
    L.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.7
    vor = n.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = scale * 5
    L.new(tc.outputs["Object"], vor.inputs["Vector"])
    L.new(_bump(nt, vor.outputs["Distance"], 0.4, 0.02).outputs["Normal"], b.inputs["Normal"])
    m["bake"] = True
    return m


def glass(name="Glass", color=(0.75, 0.9, 1.0), alpha=0.3, rough=0.05):
    return simple(name, color, 0.0, rough, alpha=alpha)


def glow(name, color, strength=3.0):
    """Emissive material (flames, magic, potions)."""
    return simple(name, color, 0.0, 0.4, emit=strength)


# =================================================================== geometry
def link(obj):
    col().objects.link(obj)
    return obj


def finish(obj, mat, bevel=0.0, segs=2, smooth=True, angle=40):
    if mat is not None:
        obj.data.materials.append(mat)
    if smooth and obj.type == "MESH":
        for p in obj.data.polygons:
            p.use_smooth = True
    if bevel:
        bv = obj.modifiers.new("Bevel", "BEVEL")
        bv.width = bevel
        bv.segments = segs
        bv.limit_method = "ANGLE"
        bv.angle_limit = math.radians(angle)
        bv.harden_normals = True
    return obj


def _from_bm(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    return link(bpy.data.objects.new(name, me))


def place(obj, loc=(0, 0, 0), rot=(0, 0, 0), scale=None):
    obj.location = loc
    obj.rotation_euler = Euler(rot)
    if scale is not None:
        obj.scale = scale if hasattr(scale, "__len__") else (scale,) * 3
    return obj


def box(size, loc=(0, 0, 0), mat=None, rot=(0, 0, 0), bevel=0.01, segs=2, name="Box"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    o = _from_bm(name, bm)
    place(o, loc, rot)
    return finish(o, mat, bevel, segs)


def cyl(r, depth, loc=(0, 0, 0), mat=None, rot=(0, 0, 0), verts=24, r2=None, bevel=0.0,
        caps=True, name="Cyl", smooth=True):
    """Cylinder (or cone/frustum with r2) along local Z, centred on loc."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, segments=verts, radius1=r,
                          radius2=r if r2 is None else r2, depth=depth)
    o = _from_bm(name, bm)
    place(o, loc, rot)
    return finish(o, mat, bevel, smooth=smooth, angle=50)


def sphere(r, loc=(0, 0, 0), mat=None, segs=24, rings=12, scale=None, rot=(0, 0, 0), name="Sphere"):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=r)
    o = _from_bm(name, bm)
    place(o, loc, rot, scale)
    return finish(o, mat)


def ico(r, loc=(0, 0, 0), mat=None, subdiv=2, scale=None, rot=(0, 0, 0), smooth=True,
        jitter=0.0, name="Ico"):
    """Icosphere; `jitter` pushes vertices randomly for rocks, bushes, tree crowns."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=r)
    if jitter:
        for v in bm.verts:
            v.co += v.co.normalized() * random.uniform(-jitter, jitter) * r
    o = _from_bm(name, bm)
    place(o, loc, rot, scale)
    return finish(o, mat, smooth=smooth)


def torus(major, minor, loc=(0, 0, 0), mat=None, rot=(0, 0, 0), seg=32, mseg=12, name="Torus"):
    bm = bmesh.new()
    for i in range(seg):
        a = 2 * math.pi * i / seg
        for j in range(mseg):
            b = 2 * math.pi * j / mseg
            rr = major + minor * math.cos(b)
            bm.verts.new((rr * math.cos(a), rr * math.sin(a), minor * math.sin(b)))
    bm.verts.ensure_lookup_table()
    V = bm.verts
    for i in range(seg):
        for j in range(mseg):
            i2, j2 = (i + 1) % seg, (j + 1) % mseg
            bm.faces.new((V[i * mseg + j], V[i2 * mseg + j], V[i2 * mseg + j2], V[i * mseg + j2]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = _from_bm(name, bm)
    place(o, loc, rot)
    return finish(o, mat)


def lathe(profile, loc=(0, 0, 0), mat=None, rot=(0, 0, 0), steps=32, subsurf=1, name="Lathe"):
    """Spin a list of (radius, z) points around Z. Start/end the profile at radius 0 to close it."""
    me = bpy.data.meshes.new(name)
    me.from_pydata([(r, 0, z) for r, z in profile],
                   [(i, i + 1) for i in range(len(profile) - 1)], [])
    o = link(bpy.data.objects.new(name, me))
    sc = o.modifiers.new("Screw", "SCREW")
    sc.steps = sc.render_steps = steps
    sc.use_merge_vertices = True
    sc.use_smooth_shade = True
    sc.use_normal_calculate = True
    if subsurf:
        sub = o.modifiers.new("Sub", "SUBSURF")
        sub.levels = sub.render_levels = subsurf
    if mat:
        o.data.materials.append(mat)
    return place(o, loc, rot)


def extrude(points, depth, loc=(0, 0, 0), mat=None, rot=(0, 0, 0), bevel=0.0, segs=2,
            name="Extrude", plane="XZ"):
    """Extrude a 2D outline (list of (u, v), counter-clockwise) by `depth`, centred.
    plane="XZ": outline in X/Z, thickness along Y (blades, axe heads, signs).
    plane="XY": outline in X/Y, thickness along Z (floor shapes, tabletops)."""
    bm = bmesh.new()
    if plane == "XZ":
        vs = [bm.verts.new((u, -depth / 2, v)) for u, v in points]
        vec = (0, depth, 0)
    else:
        vs = [bm.verts.new((u, v, -depth / 2)) for u, v in points]
        vec = (0, 0, depth)
    f = bm.faces.new(vs)
    r = bmesh.ops.extrude_face_region(bm, geom=[f])
    bmesh.ops.translate(bm, vec=vec, verts=[e for e in r["geom"] if isinstance(e, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = _from_bm(name, bm)
    place(o, loc, rot)
    return finish(o, mat, bevel, segs, angle=30)


def arc(r_in, r_out, a0, a1, x0, x1, loc=(0, 0, 0), mat=None, steps=24, bevel=0.01, name="Arc"):
    """Curved strip around the X axis (angles in the Y/Z plane, 0 = +Y, pi/2 = +Z)."""
    bm = bmesh.new()
    rings = []
    for k in range(steps + 1):
        a = a0 + (a1 - a0) * k / steps
        c, s = math.cos(a), math.sin(a)
        rings.append([bm.verts.new((x0, r_in * c, r_in * s)), bm.verts.new((x0, r_out * c, r_out * s)),
                      bm.verts.new((x1, r_out * c, r_out * s)), bm.verts.new((x1, r_in * c, r_in * s))])
    for k in range(steps):
        A, B = rings[k], rings[k + 1]
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((A[i], A[j], B[j], B[i]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = _from_bm(name, bm)
    place(o, loc)
    return finish(o, mat, bevel)


def tube(points, radius, mat=None, resolution=12, name="Tube", taper=None, smooth_path=True):
    """Round tube along a path of 3D points (ropes, bow limbs, handles, branches).
    `taper` = optional list of radius multipliers per point."""
    cu = bpy.data.curves.new(name, "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth = radius
    cu.bevel_resolution = max(2, resolution // 4)
    cu.use_fill_caps = True
    sp = cu.splines.new("BEZIER" if smooth_path else "POLY")
    if smooth_path:
        sp.bezier_points.add(len(points) - 1)
        for i, p in enumerate(points):
            bp = sp.bezier_points[i]
            bp.co = p
            bp.handle_left_type = bp.handle_right_type = "AUTO"
            if taper:
                bp.radius = taper[i]
    else:
        sp.points.add(len(points) - 1)
        for i, p in enumerate(points):
            sp.points[i].co = (*p, 1)
            if taper:
                sp.points[i].radius = taper[i]
    cu.resolution_u = 8
    o = link(bpy.data.objects.new(name, cu))
    if mat:
        o.data.materials.append(mat)
    return o


def rivet(loc, mat, r=0.015, axis="Y"):
    o = sphere(r, loc, mat, segs=10, rings=5)
    s = [1, 1, 1]
    s["XYZ".index(axis)] = 0.45
    o.scale = s
    return o


def set_rand(objs):
    """Give each object its own random tone value for procedural materials (wood planks etc)."""
    for o in objs:
        if o.type == "MESH":
            a = o.data.attributes.get("rand") or o.data.attributes.new("rand", "FLOAT", "POINT")
            r = random.random()
            a.data.foreach_set("value", [r] * len(o.data.vertices))


# =================================================================== export
def _realise(objs):
    """Apply modifiers / convert curves; returns new plain mesh objects in world space."""
    dg = bpy.context.evaluated_depsgraph_get()
    out = []
    for o in objs:
        if o.type not in {"MESH", "CURVE"}:
            continue
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
        if "rand" not in me.attributes:
            a = me.attributes.new("rand", "FLOAT", "POINT")
            a.data.foreach_set("value", [random.random()] * len(me.vertices))
        n = bpy.data.objects.new(o.name, me)
        n.matrix_world = o.matrix_world.copy()
        link(n)
        out.append(n)
    for o in objs:
        bpy.data.objects.remove(o, do_unlink=True)
    return out


def _join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    if len(objs) > 1:
        bpy.ops.object.join()
    j = bpy.context.view_layer.objects.active
    j.name = j.data.name = name
    j.data.transform(j.matrix_world)
    j.matrix_world = Matrix.Identity(4)
    return j


def _baked_material(src, tex, tmp):
    """UV and bake already done; build the glTF material from the baked images."""
    m, nt, b = _mat(src.name + "_baked")
    imgs = {}
    for kind in ("diffuse", "roughness", "normal"):
        n = nt.nodes.new("ShaderNodeTexImage")
        n.image = tex[kind]
        imgs[kind] = n
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(imgs["diffuse"].outputs["Color"], b.inputs["Base Color"])
    nt.links.new(imgs["roughness"].outputs["Color"], b.inputs["Roughness"])
    nt.links.new(imgs["normal"].outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    sb = src.node_tree.nodes["Principled BSDF"]
    b.inputs["Metallic"].default_value = sb.inputs["Metallic"].default_value
    return m


def _unwrap(parts, mats):
    """One shared UV atlas for every face that uses a baked material (no overlaps)."""
    names = {m.name for m in mats}
    holders = [p for p in parts if names & {m.name for m in p.data.materials if m}]
    bpy.ops.object.select_all(action="DESELECT")
    for p in holders:
        if not p.data.uv_layers:
            p.data.uv_layers.new(name="UVMap")
        p.select_set(True)
    bpy.context.view_layer.objects.active = holders[0]
    bpy.ops.object.mode_set(mode="EDIT")
    for p in holders:
        bm = bmesh.from_edit_mesh(p.data)
        idx = {i for i, m in enumerate(p.data.materials) if m and m.name in names}
        for f in bm.faces:
            f.select = f.material_index in idx
        bmesh.update_edit_mesh(p.data)
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
    bpy.ops.object.mode_set(mode="OBJECT")


def _bake(parts, mat, size, tmp):
    holders = [p for p in parts if mat.name in [m.name for m in p.data.materials if m]]
    if not holders:
        return None
    scene = bpy.context.scene
    dups = []
    for p in holders:
        d = p.copy()
        d.data = p.data.copy()
        link(d)
        bm = bmesh.new()
        bm.from_mesh(d.data)
        idx = [m.name if m else "" for m in d.data.materials].index(mat.name)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index != idx], context="FACES")
        bm.to_mesh(d.data)
        bm.free()
        dups.append(d)
    bpy.ops.object.select_all(action="DESELECT")
    for d in dups:
        d.select_set(True)
    bpy.context.view_layer.objects.active = dups[0]

    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    scene.render.bake.margin = 8
    nt = mat.node_tree
    node = nt.nodes.new("ShaderNodeTexImage")
    nt.nodes.active = node
    tex = {}
    for kind, btype in (("diffuse", "DIFFUSE"), ("roughness", "ROUGHNESS"), ("normal", "NORMAL")):
        img = bpy.data.images.new(f"{mat.name}_{kind}", size, size, alpha=False)
        if kind != "diffuse":
            img.colorspace_settings.name = "Non-Color"
        node.image = img
        kw = {"pass_filter": {"COLOR"}} if btype == "DIFFUSE" else {}
        bpy.ops.object.bake(type=btype, use_clear=True, **kw)
        img.filepath_raw = os.path.join(tmp, f"{mat.name}_{kind}.png")
        img.file_format = "PNG"
        img.save()
        disk = bpy.data.images.load(img.filepath_raw)
        disk.name = f"{mat.name}_{kind}_tex"
        if kind != "diffuse":
            disk.colorspace_settings.name = "Non-Color"
        tex[kind] = disk
    nt.nodes.remove(node)
    for d in dups:
        bpy.data.objects.remove(d, do_unlink=True)
    return tex


def export(name, objs=None, parts=None, pivots=None, anim=None, tex=1024):
    """Bake and export an asset to out/assets/<name>.glb.

    objs:   list of objects -> one mesh node called <name>.
    parts:  {part_name: [objects]} for assets with moving pieces (lid, door, wheel...).
    pivots: {part_name: (x, y, z)} origin of that part (hinge point), in world space.
    anim:   function(parts_dict) that keyframes the joined part objects and names the actions,
            e.g. lid.animation_data.action.name = "Open". Frame 1 must be the rest pose.
    tex:    baked texture size for procedural materials (512 small props, 1024 default).
    """
    if parts is None:
        parts = {name: objs}
    pivots = pivots or {}
    tmp = tempfile.mkdtemp(prefix=f"bake_{name}_")
    joined = {}
    for pname, plist in parts.items():
        real = _realise(plist)
        j = _join(real, pname)
        if pname in pivots:
            pv = Vector(pivots[pname])
            j.data.transform(Matrix.Translation(-pv))
            j.location = pv
        joined[pname] = j

    mats = {}
    for j in joined.values():
        for m in j.data.materials:
            if m and m.get("bake"):
                mats[m.name] = m
    if mats:
        _unwrap(list(joined.values()), list(mats.values()))
    bakes = {}
    for m in mats.values():
        bakes[m.name] = _bake(list(joined.values()), m, 512 if QUICK else tex, tmp)
    # swap only after every bake: Blender bakes into any active image node on the object
    for m in mats.values():
        t = bakes[m.name]
        if t:
            bm_ = _baked_material(m, t, tmp)
            for j in joined.values():
                for i, mm in enumerate(j.data.materials):
                    if mm and mm.name == m.name:
                        j.data.materials[i] = bm_

    for j in joined.values():
        if "rand" in j.data.attributes:
            j.data.attributes.remove(j.data.attributes["rand"])

    root = None
    if len(joined) > 1:
        root = link(bpy.data.objects.new(name, None))
        for j in joined.values():
            j.parent = root
    if anim:
        bpy.context.scene.render.fps = 24
        anim(joined)
        bpy.context.scene.frame_set(1)

    bpy.ops.object.select_all(action="DESELECT")
    for o in list(joined.values()) + ([root] if root else []):
        o.select_set(True)
    path = os.path.join(OUT, f"{name}.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", use_selection=True,
                              export_image_format=os.environ.get("IMGFMT", "WEBP"), export_animations=bool(anim),
                              export_yup=True)
    tris = sum(len(p.vertices) - 2 for j in joined.values() for p in j.data.polygons)
    print(f"[asset] {name}: {tris} tris, {os.path.getsize(path) // 1024} KB -> {path}")
    return path


# =================================================================== thumbnail
def thumbnail(name, frame=None, size=512, samples=None, view=(-0.6, -1.0, 0.55)):
    """Re-import the exported GLB in a clean scene and render a transparent PNG thumbnail.
    `frame`: animation frame to show (e.g. the open pose). `view`: direction from object to camera."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    s = bpy.context.scene
    bpy.ops.import_scene.gltf(filepath=os.path.join(OUT, f"{name}.glb"))
    if frame:
        s.frame_set(frame)
    bpy.context.view_layer.update()
    pts = []
    for o in s.objects:
        if o.type == "MESH":
            pts += [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    c = (lo + hi) / 2
    r = (hi - lo).length / 2

    w = bpy.data.worlds.new("W")
    s.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.20, 0.17, 0.14, 1)
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8

    def area(direction, e, color, sz):
        ld = bpy.data.lights.new("L", "AREA")
        ld.energy = e * r * r * 4
        ld.color = color
        ld.size = sz * r
        o = bpy.data.objects.new("L", ld)
        link(o)
        o.location = c + Vector(direction).normalized() * r * 4
        o.rotation_euler = (c - o.location).to_track_quat("-Z", "Y").to_euler()

    area((-1, -1, 1.4), 60, (1.0, 0.9, 0.78), 2.5)
    area((1.2, 1, 0.8), 50, (0.6, 0.72, 1.0), 2.0)
    area((1, -1.2, 0.2), 12, (1, 1, 1), 3.0)

    cd = bpy.data.cameras.new("C")
    cd.lens = 50
    cam = bpy.data.objects.new("C", cd)
    link(cam)
    d = Vector(view).normalized()
    fov = 2 * math.atan(18 / cd.lens)
    cam.location = c + d * (r / math.sin(fov / 2)) * 1.02
    cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
    cd.clip_start = r * 0.01
    cd.clip_end = r * 50
    s.camera = cam

    s.render.engine = "CYCLES"
    s.cycles.device = "CPU"
    s.cycles.samples = samples or (16 if QUICK else 48)
    s.cycles.use_denoising = True
    s.render.film_transparent = True
    s.render.resolution_x = s.render.resolution_y = size
    s.view_settings.look = "AgX - Medium High Contrast"
    s.render.filepath = os.path.join(THUMBS, f"{name}.png")
    bpy.ops.render.render(write_still=True)
    print(f"[thumb] {s.render.filepath}")
    return s.render.filepath
