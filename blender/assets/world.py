"""Dungeon pieces and nature.  Run: python blender/assets/world.py [asset ...]   (no names = all)

Dungeon pieces snap to a 2 m grid: walls are 2 m wide x 3 m tall x 0.5 m deep,
floor tiles 2 x 2 m, stairs rise 1 m over 2 m.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lib  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Vector, noise  # noqa: E402


# =================================================================== local helpers
def tint(mat, amount=0.25):
    """Multiply a material's base colour by a per-object random value (rand attribute)."""
    nt = mat.node_tree
    b = nt.nodes["Principled BSDF"]
    links = b.inputs["Base Color"].links
    if not links:
        return mat
    src = links[0].from_socket
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "rand"
    mr = nt.nodes.new("ShaderNodeMapRange")
    mr.inputs["To Min"].default_value = 1 - amount
    mr.inputs["To Max"].default_value = 1 + amount
    nt.links.new(attr.outputs["Fac"], mr.inputs["Value"])
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 1.0
    nt.links.new(src, mix.inputs["A"])
    nt.links.new(mr.outputs["Result"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], b.inputs["Base Color"])
    return mat


def dungeon_stone(name="DungeonStone"):
    return tint(lib.stone(name, c1=(0.15, 0.135, 0.115), c2=(0.06, 0.055, 0.05), scale=3.0, bump=0.6), 0.22)


def mortar():
    return lib.simple("Mortar", (0.05, 0.047, 0.044), 0.0, 0.95)


def block(size, loc, mat, jit=0.018, bevel=0.035, rot_jit=0.012, name="Block"):
    """Bevelled stone block with slightly irregular corners."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    for v in bm.verts:
        v.co += Vector([random.uniform(-jit, jit) for _ in range(3)])
    o = lib._from_bm(name, bm)
    lib.place(o, loc, [random.uniform(-rot_jit, rot_jit) for _ in range(3)])
    return lib.finish(o, mat, bevel, segs=2, angle=30)


def row_widths(total, wmin, wmax, gap):
    """Split `total` into random widths (each >= wmin) separated by gaps."""
    out, x = [], 0.0
    while total - x > 1e-6:
        w = random.uniform(wmin, wmax)
        if total - x - w < wmin:
            w = total - x
        out.append((x, x + w))
        x += w
    return [(a + gap / 2, b - gap / 2) for a, b in out]


def wedge(r_in, r_out, a0, a1, cz, depth, y, mat, steps=4, name="Voussoir"):
    """Arch stone in the X/Z plane around (0, cz), thickness along Y."""
    pts = [(r_in * math.cos(a0 + (a1 - a0) * k / steps), cz + r_in * math.sin(a0 + (a1 - a0) * k / steps))
           for k in range(steps + 1)]
    pts += [(r_out * math.cos(a1 - (a1 - a0) * k / steps), cz + r_out * math.sin(a1 - (a1 - a0) * k / steps))
            for k in range(steps + 1)]
    return lib.extrude(pts, depth, (0, y, 0), mat, bevel=0.025, name=name)


def sharp_edges(obj, angle=40):
    """Mark edges sharper than `angle` so smooth shading keeps crisp facets."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for e in bm.edges:
        if e.is_manifold and e.calc_face_angle(0) > math.radians(angle):
            e.smooth = False
    bm.to_mesh(obj.data)
    bm.free()


def boulder(r, loc, mat, subdiv=3, scale=(1, 1, 0.75), cuts=4, rough=0.28, name="Rock"):
    """Chunky stylised rock: noisy icosphere with a few flat planar cuts and a flat base."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    off = Vector([random.uniform(0, 100) for _ in range(3)])
    for v in bm.verts:
        n = v.co.normalized()
        d = noise.fractal(v.co * 1.3 + off, 0.6, 2.0, 4)
        v.co = n * (1 + rough * d)
    for _ in range(cuts):
        nrm = Vector((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-0.2, 1))).normalized()
        res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
                                     plane_co=nrm * random.uniform(0.72, 0.88), plane_no=nrm,
                                     clear_outer=True)
        edges = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        if edges:
            bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
    res = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
                                 plane_co=(0, 0, -0.45), plane_no=(0, 0, -1), clear_outer=True)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bmesh.ops.scale(bm, vec=Vector(scale) * r, verts=bm.verts)
    zmin = min(v.co.z for v in bm.verts)
    bmesh.ops.translate(bm, vec=(0, 0, -zmin), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = lib._from_bm(name, bm)
    lib.place(o, loc, (0, 0, random.uniform(0, 6.28)))
    lib.finish(o, mat)
    sharp_edges(o, 35)
    return o


def blob(r, loc, mat, subdiv=2, jitter=0.18, scale=(1, 1, 0.85), name="Blob"):
    """Lumpy foliage clump."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    off = Vector([random.uniform(0, 100) for _ in range(3)])
    for v in bm.verts:
        n = v.co.normalized()
        v.co = n * (1 + jitter * noise.noise(v.co * 2.2 + off) + random.uniform(-0.04, 0.04))
    bmesh.ops.scale(bm, vec=Vector(scale) * r, verts=bm.verts)
    o = lib._from_bm(name, bm)
    lib.place(o, loc, (0, 0, random.uniform(0, 6.28)))
    return lib.finish(o, mat)


def bark():
    return lib.wood("Bark", axis="Z", dark=(0.025, 0.017, 0.012), mid=(0.06, 0.04, 0.026),
                    light=(0.12, 0.08, 0.05), grain=16, rough=(0.75, 0.95))


# =================================================================== dungeon
def stone_wall():
    lib.reset(21)
    st = dungeon_stone()
    objs = [lib.box((1.97, 0.38, 2.96), (0, 0, 1.49), mortar(), bevel=0)]
    rows = 7
    h = 3.0 / rows
    for r in range(rows):
        z0 = r * h
        for a, b in row_widths(2.0, 0.34, 0.66, 0.03):
            d = random.uniform(0.46, 0.5)
            objs.append(block((b - a, d, h - 0.03), (-1 + (a + b) / 2, random.uniform(-0.01, 0.01), z0 + h / 2),
                              st))
    lib.export("stone_wall", objs, tex=1024)
    lib.thumbnail("stone_wall")


def floor_tile():
    lib.reset(22)
    st = dungeon_stone("FloorStone")
    objs = [lib.box((1.99, 1.99, 0.06), (0, 0, 0.03), mortar(), bevel=0)]
    for a, b in row_widths(2.0, 0.3, 0.5, 0.025):
        for c, d in row_widths(2.0, 0.28, 0.6, 0.025):
            th = random.uniform(0.085, 0.1)
            objs.append(block((d - c, b - a, th), (-1 + (c + d) / 2, -1 + (a + b) / 2, 0.02 + th / 2), st,
                              jit=0.012, bevel=0.025, rot_jit=0.006))
    lib.export("floor_tile", objs, tex=1024)
    lib.thumbnail("floor_tile", view=(-0.6, -1.0, 1.1))


def stone_pillar():
    lib.reset(23)
    st = dungeon_stone("PillarStone")
    objs = [block((0.92, 0.92, 0.2), (0, 0, 0.1), st, jit=0.01),
            block((0.78, 0.78, 0.14), (0, 0, 0.27), st, jit=0.008),
            lib.lathe([(0.0, 0.34), (0.36, 0.34), (0.38, 0.37), (0.34, 0.41), (0.31, 0.44), (0.0, 0.44)],
                      mat=st, steps=24, subsurf=0)]
    z = 0.44
    drums = 5
    dh = (2.62 - z) / drums
    for i in range(drums):
        o = lib.cyl(0.28 + random.uniform(-0.006, 0.006), dh - 0.02, (0, 0, z + dh / 2), st, verts=16,
                    bevel=0.03, rot=(random.uniform(-0.01, 0.01), random.uniform(-0.01, 0.01), random.uniform(0, 1)))
        objs.append(o)
        z += dh
    objs.append(lib.lathe([(0.0, 2.62), (0.30, 2.62), (0.32, 2.66), (0.42, 2.76), (0.43, 2.8), (0.0, 2.8)],
                          mat=st, steps=24, subsurf=0))
    objs.append(block((0.9, 0.9, 0.2), (0, 0, 2.9), st, jit=0.01))
    lib.export("stone_pillar", objs, tex=1024)
    lib.thumbnail("stone_pillar")


def dungeon_door():
    lib.reset(24)
    st = dungeon_stone("ArchStone")
    planks = lib.wood("DoorWood", axis="Z", dark=(0.05, 0.022, 0.009), mid=(0.14, 0.065, 0.025),
                      light=(0.28, 0.13, 0.045))
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    OW, SPRING, R_IN, R_OUT = 0.6, 1.9, 0.6, 0.88
    frame = []
    # mortar backing with an arched opening
    pts = [(-1, 0), (-OW, 0), (-OW, SPRING)]
    pts += [(R_IN * math.cos(math.pi - math.pi * k / 16), SPRING + R_IN * math.sin(math.pi - math.pi * k / 16))
            for k in range(1, 16)]
    pts += [(OW, SPRING), (OW, 0), (1, 0), (1, 3), (-1, 3)]
    frame.append(lib.extrude([(x * 0.985 if abs(x) == 1 else x, z if z < 3 else 2.98) for x, z in pts], 0.38,
                             mat=mortar(), name="Backing"))
    # jambs
    for sx in (-1, 1):
        z = 0.0
        for k, h in enumerate((0.5, 0.45, 0.5, 0.45)):
            w = 0.4 if k % 2 == 0 else 0.34
            x0 = OW + 0.015
            frame.append(block((w - 0.03, 0.5, h - 0.03), (sx * (x0 + (w - 0.03) / 2), 0, z + h / 2), st))
            z += h
        # blocks beside the arch
        for z0, z1 in ((SPRING, SPRING + 0.45), (SPRING + 0.45, 2.78)):
            ztop = z1 - SPRING
            xin = math.sqrt(max(0.0, R_OUT ** 2 - ztop ** 2)) if ztop < R_OUT else 0.0
            xin = max(xin, math.sqrt(max(0.0, R_OUT ** 2 - (z0 - SPRING) ** 2)) if z0 - SPRING < R_OUT else 0)
            xin = min(xin + 0.02, 0.97)
            if 1.0 - xin > 0.12:
                frame.append(block((0.985 - xin - 0.015, 0.5, z1 - z0 - 0.03),
                                   (sx * (xin + 0.985) / 2, 0, (z0 + z1) / 2), st))
    # voussoirs + keystone
    n = 9
    for k in range(n):
        a0 = math.pi * k / n + 0.012
        a1 = math.pi * (k + 1) / n - 0.012
        ro = R_OUT + (0.1 if k == n // 2 else 0.0)
        frame.append(wedge(R_IN, ro, a0, a1, SPRING, 0.5 if k != n // 2 else 0.54, 0, st))
    # top course
    for a, b in row_widths(2.0, 0.45, 0.75, 0.03):
        frame.append(block((b - a, 0.5, 0.2), (-1 + (a + b) / 2, 0, 2.89), st))
    # threshold
    frame.append(block((1.2, 0.5, 0.05), (0, 0, 0.025), st, jit=0.006, bevel=0.015))

    # door leaf: vertical planks with an arched top, recessed toward the back
    leaf = []
    LY, LT, R = 0.19, 0.07, 0.575
    edges = row_widths(1.13, 0.17, 0.21, 0.01)
    for a, b in edges:
        x0, x1 = a - 0.565, b - 0.565
        top = []
        for k in range(5):
            x = x1 + (x0 - x1) * k / 4
            top.append((x, SPRING + math.sqrt(max(0.0, R * R - x * x)) - 0.01))
        leaf.append(lib.extrude([(x0, 0.05), (x1, 0.05)] + top, LT, (0, LY, 0), planks, bevel=0.008))
    fy = LY - LT / 2 - 0.008
    for z in (0.45, 1.45):
        leaf.append(lib.box((1.1, 0.016, 0.1), (0, fy, z), iron, bevel=0.004))
        for x in (-0.48, -0.24, 0.0, 0.24, 0.48):
            leaf.append(lib.rivet((x, fy - 0.01, z), iron, 0.014))
    for z in (0.45, 1.45):  # hinge straps ending in a fleur on the hinge side
        leaf.append(lib.cyl(0.03, 0.12, (-0.565, LY, z), iron, verts=12))
    # ring handle
    leaf.append(lib.cyl(0.07, 0.02, (0.33, fy - 0.005, 1.0), iron, rot=(math.pi / 2, 0, 0), verts=20, bevel=0.005))
    leaf.append(lib.torus(0.07, 0.012, (0.33, fy - 0.03, 0.92), iron, rot=(math.pi / 2, 0, 0), seg=24, mseg=8))
    hinge = (-0.53, LY + LT / 2, 0.0)

    def anim(parts):
        d = parts["door_leaf"]
        d.rotation_euler = (0, 0, 0)
        d.keyframe_insert("rotation_euler", index=2, frame=1)
        d.rotation_euler.z = math.radians(95)
        d.keyframe_insert("rotation_euler", index=2, frame=30)
        d.animation_data.action.name = "Open"
        d.rotation_euler.z = 0

    lib.export("dungeon_door", parts={"door_frame": frame, "door_leaf": leaf}, pivots={"door_leaf": hinge},
               anim=anim, tex=1024)
    lib.thumbnail("dungeon_door", frame=9)


def stairs():
    lib.reset(25)
    st = dungeon_stone("StairStone")
    objs = []
    steps, rise, run = 4, 0.25, 0.5
    for i in range(steps):
        y0 = -1 + i * run
        for c in range(i + 1):
            z0 = c * rise
            top = c == i
            for a, b in row_widths(2.0, 0.45, 0.8, 0.03):
                dy = run - 0.03 + (0.04 if top else 0.0)
                objs.append(block((b - a, dy, rise - 0.03), (-1 + (a + b) / 2, y0 + run / 2 - (0.02 if top else 0),
                                                           z0 + rise / 2), st, jit=0.012))
    lib.export("stairs", objs, tex=1024)
    lib.thumbnail("stairs", view=(-0.9, -1.0, 0.7))


# =================================================================== nature
def mossy_stone(name="RockStone"):
    return lib.stone(name, c1=(0.17, 0.16, 0.145), c2=(0.065, 0.06, 0.055), scale=2.5, bump=0.5,
                     moss=(0.035, 0.075, 0.012))


def rock():
    lib.reset(31)
    m = mossy_stone()
    objs = [boulder(0.75, (0, 0, 0), m, subdiv=4, scale=(1.05, 0.9, 0.85), cuts=5)]
    lib.export("rock", objs, tex=1024)
    lib.thumbnail("rock")


def rock_small():
    lib.reset(32)
    m = mossy_stone()
    objs = [boulder(0.32, (0, 0, 0), m, scale=(1.1, 0.9, 0.8)),
            boulder(0.2, (0.38, -0.12, 0), m, scale=(1, 0.9, 0.7)),
            boulder(0.14, (-0.32, -0.2, 0), m, scale=(1, 1, 0.7))]
    lib.export("rock_small", objs, tex=512)
    lib.thumbnail("rock_small")


def tree():
    lib.reset(33)
    bk = bark()
    lv = tint(lib.leaves("TreeLeaves", c1=(0.015, 0.06, 0.01), c2=(0.07, 0.18, 0.025), scale=4), 0.18)
    objs = [lib.tube([(0, 0, -0.05), (0.06, 0.02, 1.0), (-0.04, 0.05, 2.0), (0.04, 0.0, 2.9)], 0.27, bk,
                     taper=[1.4, 0.95, 0.75, 0.45], name="Trunk")]
    for k in range(5):
        a = 2 * math.pi * k / 5 + random.uniform(-0.2, 0.2)
        objs.append(lib.tube([(0, 0, 0.45), (0.3 * math.cos(a), 0.3 * math.sin(a), 0.12),
                              (0.55 * math.cos(a), 0.55 * math.sin(a), -0.03)], 0.09, bk,
                             taper=[1.2, 0.8, 0.35], name="Root"))
    tips = []
    for k in range(4):
        a = 2 * math.pi * k / 4 + 0.6 + random.uniform(-0.3, 0.3)
        z0 = random.uniform(1.7, 2.3)
        r = random.uniform(0.85, 1.1)
        tip = (r * math.cos(a), r * math.sin(a), z0 + random.uniform(0.6, 0.9))
        objs.append(lib.tube([(0, 0, z0), (0.45 * math.cos(a), 0.45 * math.sin(a), z0 + 0.35), tip], 0.08, bk,
                             taper=[1.0, 0.7, 0.4], name="Branch"))
        tips.append(tip)
    tips.append((0.05, 0.0, 3.3))
    for t in tips:
        objs.append(blob(random.uniform(0.75, 0.9), t, lv))
    for _ in range(5):
        a = random.uniform(0, 6.28)
        objs.append(blob(random.uniform(0.55, 0.7), (0.6 * math.cos(a), 0.6 * math.sin(a), random.uniform(2.9, 3.6)),
                         lv))
    lib.export("tree", objs, tex=1024)
    lib.thumbnail("tree")


def pine_tier(r, h, z, mat, n=22, name="Tier"):
    """Star-edged cone tier for a pine tree."""
    bm = bmesh.new()
    rim, mid = [], []
    for k in range(n):
        a = 2 * math.pi * k / n + random.uniform(-0.03, 0.03)
        tip = k % 2 == 0
        rr = r * (1.0 if tip else 0.74) * random.uniform(0.92, 1.06)
        zz = z + (-0.1 if tip else 0.06) * r + random.uniform(-0.03, 0.03)
        rim.append(bm.verts.new((rr * math.cos(a), rr * math.sin(a), zz)))
        mid.append(bm.verts.new((0.5 * rr * math.cos(a), 0.5 * rr * math.sin(a), z + h * 0.5)))
    apex = bm.verts.new((0, 0, z + h))
    under = bm.verts.new((0, 0, z + 0.12 * h))
    for k in range(n):
        j = (k + 1) % n
        bm.faces.new((rim[k], rim[j], mid[j], mid[k]))
        bm.faces.new((mid[k], mid[j], apex))
        bm.faces.new((rim[j], rim[k], under))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = lib._from_bm(name, bm)
    lib.finish(o, mat)
    sharp_edges(o, 50)
    return o


def pine_tree():
    lib.reset(34)
    bk = bark()
    lv = tint(lib.leaves("PineNeedles", c1=(0.006, 0.035, 0.02), c2=(0.03, 0.10, 0.045), scale=5), 0.12)
    objs = [lib.cyl(0.14, 1.6, (0, 0, 0.8), bk, r2=0.08, verts=12, name="Trunk")]
    for k in range(5):
        a = 2 * math.pi * k / 5
        objs.append(lib.tube([(0, 0, 0.3), (0.3 * math.cos(a), 0.3 * math.sin(a), -0.02)], 0.06, bk,
                             taper=[1.0, 0.4], name="Root"))
    tiers = [(1.25, 1.3, 0.75), (1.05, 1.2, 1.45), (0.85, 1.1, 2.1), (0.62, 1.0, 2.7), (0.4, 0.9, 3.25)]
    for r, h, z in tiers:
        objs.append(pine_tier(r, h, z, lv))
    lib.export("pine_tree", objs, tex=1024)
    lib.thumbnail("pine_tree")


def bush():
    lib.reset(35)
    lv = tint(lib.leaves("BushLeaves", c1=(0.012, 0.055, 0.01), c2=(0.065, 0.17, 0.025), scale=7), 0.2)
    berry = lib.simple("Berry", (0.45, 0.01, 0.025), 0.0, 0.25)
    objs = []
    spots = [(0, 0, 0.42, 0.5), (0.38, 0.1, 0.32, 0.36), (-0.36, 0.08, 0.3, 0.38), (0.12, -0.3, 0.28, 0.33),
             (-0.12, 0.3, 0.33, 0.36), (0.05, 0.05, 0.65, 0.3)]
    for x, y, z, r in spots:
        objs.append(blob(r, (x, y, z), lv, scale=(1, 1, 0.8)))
    for _ in range(14):
        a = random.uniform(0, 6.28)
        e = random.uniform(0.1, 0.9)
        d = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
        p = Vector((0, 0, 0.32)) + Vector((d.x * 0.62, d.y * 0.55, d.z * 0.45))
        if p.y < 0.2 or random.random() < 0.6:
            objs.append(lib.sphere(0.035, p, berry, segs=10, rings=6))
    lib.export("bush", objs, tex=512)
    lib.thumbnail("bush")


def mushroom_cluster():
    lib.reset(36)
    stem_m = lib.simple("Stem", (0.6, 0.52, 0.4), 0.0, 0.7)
    cap_m = lib.simple("Cap", (0.42, 0.015, 0.008), 0.0, 0.35)
    gill = lib.simple("Gills", (0.62, 0.5, 0.38), 0.0, 0.8)
    spot = lib.simple("Spots", (0.8, 0.76, 0.66), 0.0, 0.6)
    moss = lib.leaves("Moss", c1=(0.015, 0.045, 0.008), c2=(0.05, 0.11, 0.02), scale=10)
    objs = []
    mound = blob(0.42, (0, 0, -0.06), moss, scale=(1.15, 1.0, 0.28))
    objs.append(mound)
    for (x, y, h, R) in ((0.0, 0.02, 0.36, 0.2), (0.22, -0.12, 0.22, 0.13), (-0.2, -0.1, 0.18, 0.11),
                         (0.1, 0.2, 0.15, 0.09), (-0.28, 0.12, 0.1, 0.07)):
        tilt = (random.uniform(-0.15, 0.15), random.uniform(-0.15, 0.15), 0)
        parts = []
        sr = R * 0.32
        parts.append(lib.lathe([(0, 0), (sr * 1.25, 0), (sr * 1.05, h * 0.3), (sr * 0.9, h * 0.75),
                                (sr * 0.95, h), (0, h)], mat=stem_m, steps=16, subsurf=1))
        ch = R * 0.85
        parts.append(lib.lathe([(0, h + ch), (R * 0.55, h + ch * 0.9), (R * 0.92, h + ch * 0.5),
                                (R, h + ch * 0.12), (R * 0.9, h - 0.005), (0.0, h + ch * 0.12)],
                               mat=cap_m, steps=24, subsurf=1))
        parts.append(lib.cyl(R * 0.88, 0.006, (0, 0, h + 0.004), gill, verts=24))
        for _ in range(int(R * 70)):
            a = random.uniform(0, 6.28)
            t = random.uniform(0.1, 0.8)
            prof = [(0, 1.0), (0.55, 0.9), (0.92, 0.5), (1.0, 0.12)]
            for (t0, z0), (t1, z1) in zip(prof, prof[1:]):
                if t0 <= t <= t1:
                    zr = h + ch * (z0 + (z1 - z0) * (t - t0) / (t1 - t0)) - R * 0.02
                    break
            nrm = Vector((math.cos(a) * t, math.sin(a) * t, 1 - t * 0.6)).normalized()
            s = lib.sphere(R * random.uniform(0.07, 0.11), (math.cos(a) * R * t * 0.98, math.sin(a) * R * t * 0.98, zr),
                           spot, segs=8, rings=4)
            s.scale = (1, 1, 0.35)
            s.rotation_euler = Vector((0, 0, 1)).rotation_difference(nrm).to_euler()
            parts.append(s)
        root = lib.link(__import__("bpy").data.objects.new("M", None))
        root.location = (x, y, 0.02)
        root.rotation_euler = tilt
        for p in parts:
            p.parent = root
        objs += parts
    lib.export("mushroom_cluster", objs, tex=512)
    lib.thumbnail("mushroom_cluster")


ASSETS = {
    "stone_wall": stone_wall,
    "floor_tile": floor_tile,
    "stone_pillar": stone_pillar,
    "dungeon_door": dungeon_door,
    "stairs": stairs,
    "rock": rock,
    "rock_small": rock_small,
    "tree": tree,
    "pine_tree": pine_tree,
    "bush": bush,
    "mushroom_cluster": mushroom_cluster,
}

if __name__ == "__main__":
    names = [a for a in sys.argv[1:] if a in ASSETS] or list(ASSETS)
    for n in names:
        ASSETS[n]()
