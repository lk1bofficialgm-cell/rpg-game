"""Village props.  Run: python blender/assets/props.py [asset ...]   (no names = all)"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lib  # noqa: E402
import bmesh  # noqa: E402
import bpy  # noqa: E402
import random  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402


def bulge_stave(a0, a1, h, r_mid, r_end, t, mat, steps=12, name="Stave"):
    """One curved barrel stave: radius goes r_end -> r_mid -> r_end from bottom to top."""
    bm = bmesh.new()
    rings = []
    for k in range(steps + 1):
        z = h * k / steps
        u = 2 * z / h - 1
        r = r_end + (r_mid - r_end) * (1 - u * u)
        ring = []
        for a, rr in ((a0, r - t), (a0, r), (a1, r), (a1, r - t)):
            ring.append(bm.verts.new((rr * math.cos(a), rr * math.sin(a), z)))
        rings.append(ring)
    for k in range(steps):
        A, B = rings[k], rings[k + 1]
        for i in range(4):
            j = (i + 1) % 4
            bm.faces.new((A[i], A[j], B[j], B[i]))
    bm.faces.new(rings[0])
    bm.faces.new(list(reversed(rings[-1])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = lib._from_bm(name, bm)
    return lib.finish(o, mat, bevel=0.006)


def barrel():
    lib.reset(2)
    staves_wood = lib.wood("BarrelWood", axis="Z")
    lid_wood = lib.wood("BarrelLid", axis="X")
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    H, RM, RE, T, N = 1.0, 0.36, 0.30, 0.035, 18
    objs = []
    gap = 0.012
    for k in range(N):
        a0 = 2 * math.pi * k / N + gap / 2 / RM
        a1 = 2 * math.pi * (k + 1) / N - gap / 2 / RM
        objs.append(bulge_stave(a0, a1, H, RM, RE, T, staves_wood))
    # inner fill so you can't see through the gaps
    objs.append(lib.lathe([(0, 0.02), (RE - T + 0.004, 0.02), (RM - T + 0.004, H / 2),
                           (RE - T + 0.004, H - 0.08), (0, H - 0.08)],
                          mat=lib.simple("Dark", (0.02, 0.01, 0.005)), subsurf=0))
    # lid boards, recessed a little
    for i, x in enumerate((-0.17, -0.06, 0.05, 0.16)):
        w = 0.105
        half = math.sqrt(max(0.0, (RE - T) ** 2 - (abs(x) + w / 2) ** 2)) + 0.02
        objs.append(lib.box((w - 0.006, 2 * half, 0.03), (x + 0.0, 0, H - 0.04), lid_wood,
                            bevel=0.005))
    # iron hoops
    for z in (0.08, 0.3, 0.7, 0.92):
        u = 2 * z / H - 1
        r = RE + (RM - RE) * (1 - u * u) + 0.002
        objs.append(lib.lathe([(r - 0.004, z - 0.03), (r + 0.012, z - 0.03), (r + 0.014, z),
                               (r + 0.012, z + 0.03), (r - 0.004, z + 0.03)], mat=iron, steps=48,
                              subsurf=0))
        for k in range(6):
            a = 2 * math.pi * k / 6 + 0.3
            objs.append(lib.rivet((math.cos(a) * (r + 0.014), math.sin(a) * (r + 0.014), z), iron,
                                  0.008, "X"))
            objs[-1].rotation_euler.z = a
    lib.export("barrel", objs, tex=1024)
    lib.thumbnail("barrel")


# ------------------------------------------------------------------ shared bits
def wood_flat(name, **kw):
    """Wood whose grain lines show on horizontal (top) faces, running along X."""
    m = lib.wood(name, axis="X", **kw)
    for n in m.node_tree.nodes:
        if n.type == "TEX_WAVE":
            n.bands_direction = "Y"
    return m


def jit(a=0.012):
    return (random.uniform(-a, a), random.uniform(-a, a), random.uniform(-a, a))


def dir_rot(d):
    return tuple(Vector(d).normalized().to_track_quat("Z", "Y").to_euler())


def flame(loc, h, mat, rot=(0, 0, 0), width=1.0):
    prof = [(0, 0), (0.2, 0.08), (0.27, 0.25), (0.22, 0.45), (0.12, 0.7), (0.04, 0.9), (0, 1.0)]
    o = lib.lathe([(r * h * width, z * h) for r, z in prof], loc=loc, mat=mat, rot=rot, steps=16, subsurf=1)
    o.scale = (1.0, 0.65, 1.0)  # flattened tongue reads more like a flame than a cone
    o.rotation_euler.z += random.uniform(0, math.pi)
    return o


def export_all(name, tex=1024, **kw):
    objs = [o for o in bpy.context.scene.objects if o.type in {"MESH", "CURVE"}]
    lib.export(name, objs, tex=tex, **kw)
    lib.thumbnail(name)


LIGHT_WOOD = dict(dark=(0.12, 0.06, 0.025), mid=(0.28, 0.16, 0.07), light=(0.46, 0.29, 0.13))


# ------------------------------------------------------------------ crate
def crate():
    lib.reset(3)
    wood = lib.wood("CrateWood", axis="X", **LIGHT_WOOD)
    woodv = lib.wood("CrateFrame", axis="Z", **LIGHT_WOOD)
    wtop = wood_flat("CrateTop", **LIGHT_WOOD)
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    S, T, F, FT = 0.8, 0.035, 0.09, 0.03
    h = S / 2
    ph = (S - 0.01) / 4
    for i in range(4):
        z = 0.005 + ph * i + ph / 2
        for sy in (-1, 1):
            lib.box((S, T, ph - 0.012), (0, sy * (h - T / 2), z), wood, rot=jit(0.004), bevel=0.006)
        for sx in (-1, 1):
            lib.box((T, S - 2 * T, ph - 0.012), (sx * (h - T / 2), 0, z), wood, rot=jit(0.004), bevel=0.006)
    w = S / 4
    for i in range(4):
        lib.box((S, w - 0.012, T), (0, -h + w / 2 + i * w, S - T / 2), wtop, rot=jit(0.004), bevel=0.006)
    lib.box((S - 0.02, S - 0.02, 0.03), (0, 0, 0.015), wood, bevel=0.004)
    L = (S - 2 * F) * math.sqrt(2) - 0.02
    for sy in (-1, 1):
        y = sy * (h + FT / 2)
        for z in (F / 2, S - F / 2):
            lib.box((S, FT, F), (0, y, z), wood, rot=jit(0.006), bevel=0.008)
        for sx in (-1, 1):
            lib.box((F, FT, S - 2 * F), (sx * (h - F / 2), y, h), woodv, rot=jit(0.006), bevel=0.008)
        lib.box((L, FT * 0.8, F * 0.9), (0, sy * (h + FT * 0.4), h), wood, rot=(0, math.radians(45 * sy), 0),
                bevel=0.008)
    for sx in (-1, 1):
        x = sx * (h + FT / 2)
        for z in (F / 2, S - F / 2):
            lib.box((FT, S + 2 * FT, F), (x, 0, z), wood, rot=jit(0.006), bevel=0.008)
        for sy in (-1, 1):
            lib.box((FT, F, S - 2 * F), (x, sy * (h - F / 2), h), woodv, rot=jit(0.006), bevel=0.008)
        lib.box((FT * 0.8, L, F * 0.9), (sx * (h + FT * 0.4), 0, h), wood, rot=(math.radians(45 * sx), 0, 0),
                bevel=0.008)
    # iron corner brackets with rivets
    P, E = 0.13, h + FT
    for sx in (-1, 1):
        for sy in (-1, 1):
            for z in (P / 2 - 0.005, S - P / 2 + 0.005):
                lib.box((P, 0.012, P), (sx * (E - P / 2 + 0.006), sy * (E + 0.006), z), iron, bevel=0.004)
                lib.box((0.012, P, P), (sx * (E + 0.006), sy * (E - P / 2 + 0.006), z), iron, bevel=0.004)
                lib.rivet((sx * (E - P / 2 - 0.02), sy * (E + 0.013), z), iron, 0.01, "Y")
                lib.rivet((sx * (E + 0.013), sy * (E - P / 2 - 0.02), z), iron, 0.01, "X")
            lib.box((P, P, 0.012), (sx * (E - P / 2 + 0.006), sy * (E - P / 2 + 0.006), S + 0.006), iron,
                    bevel=0.004)
    export_all("crate", 1024)


# ------------------------------------------------------------------ wall torch
def wall_torch():
    lib.reset(4)
    iron = lib.metal("Iron", lib.IRON_C, 0.45)
    handle = lib.wood("TorchWood", axis="Z")
    wrap = lib.cloth("TorchCloth", color=(0.045, 0.028, 0.016), var=0.35)
    char = lib.simple("Char", (0.03, 0.02, 0.015), rough=0.9)
    f_out = lib.glow("FlameOuter", (1.0, 0.38, 0.02), 1.2)
    f_in = lib.glow("FlameInner", (1.0, 0.68, 0.14), 1.8)
    pts = [(-0.06, 0), (0.06, 0), (0.075, 0.03), (0.075, 0.19), (0.06, 0.22), (-0.06, 0.22), (-0.075, 0.19),
           (-0.075, 0.03)]
    lib.extrude(pts, 0.016, (0, -0.008, 0), iron, bevel=0.004)
    for x, z in ((-0.045, 0.03), (0.045, 0.03), (-0.045, 0.19), (0.045, 0.19)):
        lib.rivet((x, -0.018, z), iron, 0.009, "Y")
    ring_c = Vector((0, -0.17, 0.15))
    lib.torus(0.036, 0.008, tuple(ring_c), iron, seg=24, mseg=8)
    lib.tube([(0, -0.016, 0.05), (0, -0.09, 0.07), (0, -0.14, 0.12), (0, -0.17 + 0.036, 0.15)], 0.009, iron)
    lib.tube([(0, -0.016, 0.17), (0, -0.08, 0.165), (0, -0.17 + 0.036, 0.152)], 0.007, iron)
    tilt = 0.28
    d = Vector((0, -math.sin(tilt), math.cos(tilt)))
    c = ring_c + d * 0.04
    lib.cyl(0.024, 0.42, tuple(c), handle, rot=(tilt, 0, 0), verts=12, r2=0.03, bevel=0.004)
    top = ring_c + d * 0.25
    for k, (off, rr) in enumerate(((-0.06, 0.036), (-0.03, 0.04), (0.0, 0.042), (0.03, 0.04))):
        lib.torus(rr, 0.012, tuple(top + d * off), wrap, rot=(tilt, 0, k * 0.4), seg=20, mseg=8)
    lib.cyl(0.04, 0.08, tuple(top - d * 0.015), wrap, rot=(tilt, 0, 0), verts=14, bevel=0.006)
    lib.cyl(0.035, 0.03, tuple(top + d * 0.035), char, rot=(tilt, 0, 0), verts=14, r2=0.022, bevel=0.006)
    base = top + d * 0.04
    flame(tuple(base), 0.24, f_out, rot=(0.05, 0, 0))
    flame(tuple(base + Vector((0.02, 0.0, 0.0))), 0.17, f_out, rot=(0.1, 0.25, 0))
    flame(tuple(base + Vector((-0.02, 0.01, 0.0))), 0.15, f_out, rot=(-0.05, -0.3, 0))
    flame(tuple(base + Vector((0, -0.005, 0.01))), 0.15, f_in, width=0.8)
    export_all("wall_torch", 512)


# ------------------------------------------------------------------ campfire
def campfire():
    lib.reset(5)
    rock = lib.stone("FireStone", c1=(0.065, 0.062, 0.058), c2=(0.022, 0.021, 0.02), scale=12, bump=0.4)
    bark = lib.cloth("Bark", color=(0.07, 0.042, 0.025), var=0.5, scale=25, rough=0.9)
    cut = lib.simple("LogEnd", (0.45, 0.3, 0.15), rough=0.8)
    burnt = lib.simple("Burnt", (0.025, 0.02, 0.018), rough=0.95)
    ash = lib.stone("Ash", c1=(0.16, 0.15, 0.14), c2=(0.05, 0.045, 0.04), scale=14, bump=0.2)
    f_out = lib.glow("FlameOuter", (1.0, 0.38, 0.02), 1.3)
    f_in = lib.glow("FlameInner", (1.0, 0.68, 0.14), 2.0)
    ember = lib.glow("Ember", (1.0, 0.22, 0.01), 2.0)
    lib.cyl(0.34, 0.025, (0, 0, 0.0125), ash, verts=28, bevel=0.008)
    n = 11
    for i in range(n):
        a = 2 * math.pi * i / n + random.uniform(-0.08, 0.08)
        r = 0.44 + random.uniform(-0.02, 0.02)
        s = random.uniform(0.85, 1.15)
        lib.ico(0.1 * s, (r * math.cos(a), r * math.sin(a), 0.055 * s), rock, subdiv=2, jitter=0.25,
                scale=(1.25, 0.95, 0.75), rot=(0, 0, a + random.uniform(-0.3, 0.3)))
    # two crossed logs on the ground
    for a in (0.5, 0.5 + math.pi / 2):
        d = Vector((math.cos(a), math.sin(a), 0))
        lib.cyl(0.05, 0.74, (0, 0, 0.06), bark, rot=dir_rot(d), verts=12, bevel=0.01)
        for sgn in (-1, 1):
            lib.cyl(0.044, 0.008, tuple(Vector((0, 0, 0.06)) + d * sgn * 0.371), cut, rot=dir_rot(d), verts=12)
    # teepee of logs
    top = Vector((0.02, 0.0, 0.46))
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.3
        b = Vector((0.27 * math.cos(a), 0.27 * math.sin(a), 0.05))
        d = top - b
        L = d.length + 0.05
        mid = b + d.normalized() * (L / 2 - 0.025)
        lib.cyl(0.036, L, tuple(mid), bark if i % 2 else burnt, rot=dir_rot(d), verts=10, bevel=0.008)
    flame((0, 0, 0.06), 0.52, f_out, rot=(0.03, -0.04, 0))
    for i in range(4):
        a = 2 * math.pi * i / 4 + 0.8
        flame((0.09 * math.cos(a), 0.09 * math.sin(a), 0.06), random.uniform(0.25, 0.36), f_out,
              rot=(-0.3 * math.sin(a), 0.3 * math.cos(a), 0))
    flame((0, -0.02, 0.07), 0.34, f_in, width=0.85)
    for i in range(16):
        a = random.uniform(0, 2 * math.pi)
        r = random.uniform(0.05, 0.3)
        lib.ico(random.uniform(0.012, 0.022), (r * math.cos(a), r * math.sin(a), 0.03), ember, subdiv=1,
                jitter=0.3)
    export_all("campfire", 1024)


# ------------------------------------------------------------------ signpost
def signpost():
    lib.reset(6)
    woodv = lib.wood("PostWood", axis="Z")
    wood = lib.wood("SignWood", axis="X", **LIGHT_WOOD)
    cap = lib.simple("CapWood", (0.12, 0.06, 0.03), rough=0.7)
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    paint = lib.simple("Paint", (0.05, 0.035, 0.025), rough=0.8)
    rock = lib.stone("Rock", c1=(0.065, 0.062, 0.058), c2=(0.022, 0.021, 0.02), scale=10)
    lib.box((0.11, 0.11, 1.75), (0, 0, 0.875), woodv, bevel=0.014)
    lib.cyl(0.095, 0.09, (0, 0, 1.795), cap, rot=(0, 0, math.pi / 4), verts=4, r2=0.0, bevel=0.006)
    right = [(-0.1, -0.075), (0.44, -0.075), (0.55, 0), (0.44, 0.075), (-0.1, 0.075)]
    left = [(-u, v) for u, v in reversed(right)]
    for pts, z, yaw, tilt in ((right, 1.48, -0.25, 0.05), (left, 1.22, 0.2, -0.06)):
        R = Matrix.Rotation(yaw, 3, "Z")
        y0 = -(0.055 + 0.0175)
        lib.extrude(pts, 0.035, tuple(R @ Vector((0, y0, z))), wood, rot=(0, tilt, yaw), bevel=0.008)
        sgn = 1 if pts is right else -1
        # painted stripe "lettering"
        for k, (u0, w) in enumerate(((0.05, 0.12), (0.2, 0.08), (0.31, 0.06))):
            uc = sgn * (u0 + w / 2)
            off = Matrix.Rotation(tilt, 3, "Y") @ Vector((uc, 0, 0.0))
            lib.box((w, 0.004, 0.022), tuple(R @ (Vector((0, y0 - 0.0175, z)) + off)), paint,
                    rot=(0, tilt, yaw), bevel=0.0)
        for dz in (-0.035, 0.035):
            lib.rivet(tuple(R @ Vector((0, y0 - 0.019, z + dz))), iron, 0.009, "Y")
    for i in range(4):
        a = i * 1.7 + 0.4
        s = random.uniform(0.7, 1.1)
        lib.ico(0.09 * s, (0.13 * math.cos(a), 0.13 * math.sin(a), 0.03 * s), rock, subdiv=2, jitter=0.25,
                scale=(1.3, 1.0, 0.7), rot=(0, 0, a))
    export_all("signpost", 1024)


# ------------------------------------------------------------------ lantern
def lantern():
    lib.reset(7)
    iron = lib.metal("Iron", lib.IRON_C, 0.4)
    brass = lib.metal("Brass", lib.BRONZE_C, 0.3)
    glass = lib.glass("Glass", (1.0, 0.85, 0.6), alpha=0.25)
    wax = lib.simple("Wax", (0.9, 0.84, 0.7), rough=0.5)
    f_out = lib.glow("Flame", (1.0, 0.45, 0.05), 1.5)
    f_in = lib.glow("FlameCore", (1.0, 0.75, 0.25), 2.0)
    lib.box((0.21, 0.21, 0.025), (0, 0, 0.0125), brass, bevel=0.005)
    lib.box((0.19, 0.19, 0.012), (0, 0, 0.031), iron, bevel=0.003)
    for sx in (-1, 1):
        for sy in (-1, 1):
            lib.box((0.018, 0.018, 0.22), (sx * 0.09, sy * 0.09, 0.145), iron, bevel=0.003)
            lib.sphere(0.014, (sx * 0.095, sy * 0.095, 0.006), brass, segs=10, rings=5)
    lib.box((0.21, 0.21, 0.02), (0, 0, 0.265), brass, bevel=0.005)
    for s in (-1, 1):
        lib.box((0.164, 0.004, 0.212), (0, s * 0.088, 0.145), glass, bevel=0.0)
        lib.box((0.004, 0.164, 0.212), (s * 0.088, 0, 0.145), glass, bevel=0.0)
        for z in (0.1, 0.19):
            lib.box((0.17, 0.008, 0.008), (0, s * 0.093, z), iron, bevel=0.002)
            lib.box((0.008, 0.17, 0.008), (s * 0.093, 0, z), iron, bevel=0.002)
    lib.cyl(0.165, 0.1, (0, 0, 0.325), iron, rot=(0, 0, math.pi / 4), verts=4, r2=0.045, bevel=0.005)
    lib.cyl(0.035, 0.035, (0, 0, 0.39), brass, verts=16, bevel=0.005)
    lib.torus(0.045, 0.009, (0, 0, 0.45), iron, rot=(math.pi / 2, 0, 0), seg=24, mseg=8)
    lib.cyl(0.028, 0.09, (0, 0, 0.083), wax, verts=16, bevel=0.004)
    lib.cyl(0.002, 0.014, (0, 0, 0.134), lib.simple("Wick", (0.02, 0.02, 0.02)), verts=6)
    flame((0, 0, 0.128), 0.07, f_out)
    flame((0, 0, 0.13), 0.045, f_in, width=0.8)
    export_all("lantern", 512)


# ------------------------------------------------------------------ table and bench
def table():
    lib.reset(8)
    top = wood_flat("TableTop")
    wood = lib.wood("TableWood", axis="X")
    woodv = lib.wood("TableLeg", axis="Z")
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    N, D, LEN = 5, 0.8, 1.6
    w = D / N
    for i in range(N):
        y = -D / 2 + w / 2 + i * w
        lib.box((LEN + random.uniform(-0.02, 0.02), w - 0.01, 0.06), (random.uniform(-0.01, 0.01), y,
                0.75 + random.uniform(-0.003, 0.003)), top, rot=jit(0.004), bevel=0.012)
        for x in (-0.62, 0.62):
            lib.rivet((x, y, 0.781), iron, 0.009, "Z")
    for sx in (-1, 1):
        lib.box((0.09, D - 0.06, 0.05), (sx * 0.62, 0, 0.695), wood, bevel=0.01)
        for sy in (-1, 1):
            lib.box((0.09, 0.09, 0.67), (sx * 0.62, sy * 0.28, 0.335), woodv, rot=jit(0.006), bevel=0.012)
        lib.box((0.06, 0.5, 0.07), (sx * 0.62, 0, 0.15), wood, bevel=0.01)
        lib.box((0.07, 0.03, 0.12), (sx * 0.62, -0.28 - 0.06, 0.6), wood, bevel=0.008)
    lib.box((1.24, 0.06, 0.07), (0, 0, 0.15), wood, bevel=0.01)
    for sy in (-1, 1):
        lib.box((1.15, 0.035, 0.09), (0, sy * 0.28, 0.625), wood, bevel=0.008)
    export_all("table", 1024)


def bench():
    lib.reset(9)
    top = wood_flat("BenchTop")
    wood = lib.wood("BenchWood", axis="X")
    woodv = lib.wood("BenchLeg", axis="Z")
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    for i, y in enumerate((-0.075, 0.075)):
        lib.box((1.2, 0.145, 0.05), (0, y, 0.425 + random.uniform(-0.003, 0.003)), top, rot=jit(0.004),
                bevel=0.01)
        for x in (-0.45, 0.45):
            lib.rivet((x, y, 0.451), iron, 0.008, "Z")
    leg = [(-0.14, 0), (-0.06, 0), (0, 0.07), (0.06, 0), (0.14, 0), (0.12, 0.4), (-0.12, 0.4)]
    for sx in (-1, 1):
        lib.extrude(leg, 0.06, (sx * 0.45, 0, 0), woodv, rot=(0, 0, math.pi / 2), bevel=0.01)
        lib.rivet((sx * 0.483, 0, 0.3), iron, 0.009, "X")
    lib.box((0.98, 0.05, 0.07), (0, 0, 0.22), wood, bevel=0.01)
    export_all("bench", 1024)


# ------------------------------------------------------------------ well
def well():
    lib.reset(10)
    stone = lib.stone("WellStone", c1=(0.08, 0.077, 0.072), c2=(0.028, 0.027, 0.025), scale=6)
    capstone = lib.stone("CapStone", c1=(0.1, 0.097, 0.092), c2=(0.035, 0.034, 0.032), scale=7)
    wood = lib.wood("WellWood", axis="X")
    woodv = lib.wood("WellPost", axis="Z")
    rope = lib.cloth("Rope", color=(0.42, 0.31, 0.17), var=0.3, scale=90)
    iron = lib.metal("Iron", lib.IRON_C, 0.45)
    water = lib.simple("Water", (0.008, 0.025, 0.035), rough=0.05)
    dark = lib.simple("WellDark", (0.01, 0.01, 0.012), rough=0.9)
    R, T, H, NB = 0.75, 0.2, 0.2, 12
    for c in range(3):
        off = (math.pi / NB) * (c % 2)
        for k in range(NB):
            a0 = 2 * math.pi * k / NB + off + 0.012
            a1 = 2 * math.pi * (k + 1) / NB + off - 0.012
            o = bulge_stave(a0, a1, H - 0.016, R + random.uniform(-0.01, 0.01), R, T, stone, steps=1,
                            name="Block")
            o.modifiers["Bevel"].width = 0.025
            o.location.z = c * H + 0.005
            o.rotation_euler.z = random.uniform(-0.01, 0.01)
    for k in range(NB):
        a0 = 2 * math.pi * k / NB + 0.01
        a1 = 2 * math.pi * (k + 1) / NB - 0.01
        o = bulge_stave(a0, a1, 0.09, R + 0.05, R + 0.05, T + 0.1, capstone, steps=1, name="Cap")
        o.modifiers["Bevel"].width = 0.02
        o.location.z = 3 * H
    lib.cyl(R - T + 0.01, 0.5, (0, 0, 0.3), dark, verts=24, caps=False)
    lib.cyl(R - T + 0.01, 0.02, (0, 0, 0.42), water, verts=24)
    # posts, beam, trusses
    for sx in (-1, 1):
        lib.box((0.12, 0.12, 1.9), (sx * 0.72, 0, 1.0), woodv, rot=jit(0.004), bevel=0.014)
        lib.box((0.08, 0.08, 0.3), (sx * 0.72, 0, 2.08), woodv, bevel=0.01)
    lib.box((1.72, 0.12, 0.12), (0, 0, 1.92), wood, bevel=0.014)
    lib.box((1.95, 0.1, 0.1), (0, 0, 2.24), wood, bevel=0.012)
    a = math.atan2(0.45, 0.75)
    for s in (-1, 1):
        for sx in (-1, 1):
            lib.box((0.08, 0.86, 0.08), (sx * 0.72, s * 0.38, 2.24 - 0.38 * math.tan(a) - 0.07), wood,
                    rot=(-s * a, 0, 0), bevel=0.01)
        for i in range(5):
            d = 0.1 + i * 0.185
            lib.box((1.95 + random.uniform(-0.04, 0.04), 0.19, 0.035),
                    (random.uniform(-0.02, 0.02), s * d * math.cos(a), 2.3 - d * math.sin(a) + 0.01 * (i % 2)),
                    wood, rot=(-s * a + random.uniform(-0.02, 0.02), random.uniform(-0.01, 0.01), 0),
                    bevel=0.008)
    # crank with rope drum
    lib.cyl(0.05, 1.62, (0, 0, 1.35), wood, rot=(0, math.pi / 2, 0), verts=16, bevel=0.008)
    lib.cyl(0.066, 0.32, (0, 0, 1.35), rope, rot=(0, math.pi / 2, 0), verts=20)
    for i in range(12):
        x = -0.15 + i * 0.0273
        lib.torus(0.068, 0.013, (x, 0, 1.35), rope, rot=(0, math.pi / 2, 0), seg=20, mseg=6)
    lib.tube([(0.8, 0, 1.35), (0.86, 0, 1.35)], 0.022, iron, smooth_path=False)
    lib.tube([(0.86, 0, 1.35), (0.86, 0, 1.13)], 0.016, iron, smooth_path=False)
    lib.cyl(0.024, 0.15, (0.93, 0, 1.13), woodv, rot=(0, math.pi / 2, 0), verts=12, bevel=0.006)
    # bucket hanging on the rope
    bx, by, bz = 0.0, -0.068, 0.8
    bwood = lib.wood("BucketWood", axis="Z", **LIGHT_WOOD)
    for k in range(12):
        a0 = 2 * math.pi * k / 12 + 0.015
        a1 = 2 * math.pi * (k + 1) / 12 - 0.015
        o = bulge_stave(a0, a1, 0.2, 0.135, 0.115, 0.016, bwood, steps=4)
        o.location = (bx, by, bz)
    lib.cyl(0.11, 0.015, (bx, by, bz + 0.03), bwood, verts=16)
    for z in (0.03, 0.17):
        u = 2 * z / 0.2 - 1
        r = 0.115 + 0.02 * (1 - u * u)
        lib.lathe([(r - 0.002, bz + z - 0.012), (r + 0.006, bz + z - 0.012), (r + 0.006, bz + z + 0.012),
                   (r - 0.002, bz + z + 0.012)], mat=iron, steps=32, subsurf=0)
    lib.tube([(bx - 0.122, by, bz + 0.17), (bx - 0.09, by, bz + 0.27), (bx, by, bz + 0.31),
              (bx + 0.09, by, bz + 0.27), (bx + 0.122, by, bz + 0.17)], 0.006, iron)
    lib.tube([(bx, by, bz + 0.31), (bx, by, 1.35)], 0.011, rope, smooth_path=False)
    export_all("well", 1024)


# ------------------------------------------------------------------ fence
def fence_section():
    lib.reset(11)
    wood = lib.wood("FenceRail", axis="X", **LIGHT_WOOD)
    woodv = lib.wood("FencePost", axis="Z")
    iron = lib.metal("Iron", lib.IRON_C, 0.5)
    for x in (-0.95, 0.0, 0.95):
        h = 1.0 + random.uniform(-0.03, 0.03)
        lib.box((0.1, 0.1, h), (x, 0, h / 2), woodv, rot=(0, random.uniform(-0.02, 0.02), 0), bevel=0.012)
        lib.cyl(0.075, 0.1, (x, 0, h + 0.05), woodv, rot=(0, 0, math.pi / 4), verts=4, r2=0.0, bevel=0.006)
    for z in (0.32, 0.74):
        for bay in (-0.475, 0.475):
            zz = z + random.uniform(-0.02, 0.02)
            lib.box((0.93 + random.uniform(-0.01, 0.0), 0.035, 0.12), (bay, -0.0675, zz), wood,
                    rot=(0, random.uniform(-0.02, 0.02), 0), bevel=0.01)
            for end in (-0.5, 0.5):
                lib.rivet((bay + end * 0.84, -0.087, zz + 0.03), iron, 0.008, "Y")
                lib.rivet((bay + end * 0.84, -0.087, zz - 0.03), iron, 0.008, "Y")
    export_all("fence_section", 1024)


ASSETS = {"barrel": barrel, "crate": crate, "wall_torch": wall_torch, "campfire": campfire,
          "signpost": signpost, "lantern": lantern, "table": table, "bench": bench, "well": well,
          "fence_section": fence_section}

if __name__ == "__main__":
    names = [a for a in sys.argv[1:] if a in ASSETS] or list(ASSETS)
    for n in names:
        ASSETS[n]()
