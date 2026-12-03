"""Grim set for Embervale: the Hollow, shrines, graveyards and boss gates.
Same pipeline as the rest of the pack (lib.py): procedural materials baked to textures, game-ready .glb.
Run: python blender/assets/grim.py [asset ...]   (no names = all)"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lib  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
from props import dir_rot, flame, export_all  # noqa: E402

# a cold grey stone with old moss, and a darker one for carved blocks
OLD_STONE = dict(c1=(0.15, 0.145, 0.14), c2=(0.055, 0.052, 0.05), scale=5.0, bump=0.6, moss=(0.06, 0.09, 0.035))
BLOCK = dict(c1=(0.2, 0.19, 0.18), c2=(0.08, 0.075, 0.07), scale=7.0, bump=0.5)
DARK_WOOD = dict(dark=(0.035, 0.02, 0.012), mid=(0.09, 0.055, 0.03), light=(0.17, 0.1, 0.05))
RUST_C = (0.16, 0.07, 0.035)


def rust_iron(name="RustIron"):
    return lib.metal(name, (0.11, 0.085, 0.07), 0.62)


# ------------------------------------------------------------------ grave marker
def grave_marker():
    lib.reset(21)
    st = lib.stone("Grave", **OLD_STONE)
    dirt = lib.stone("Dirt", c1=(0.09, 0.065, 0.045), c2=(0.035, 0.025, 0.018), scale=9, bump=0.4)
    # a slab with a rounded top and a chipped corner
    pts = [(-0.3, 0.0), (0.3, 0.0), (0.3, 0.5), (0.24, 0.56), (0.3, 0.62), (0.3, 0.78)]
    for i in range(1, 12):
        a = math.pi * i / 12
        pts.append((0.3 * math.cos(a), 0.78 + 0.22 * math.sin(a)))
    pts.append((-0.3, 0.78))
    lib.extrude(pts, 0.12, (0, 0, -0.05), st, rot=(0.12, 0.08, 0.05), bevel=0.02)
    # a carved cross on the face
    lib.box((0.05, 0.02, 0.34), (0.0, -0.07, 0.62), lib.simple("Carve", (0.02, 0.02, 0.02), rough=1), rot=(0.12, 0.08, 0.05))
    lib.box((0.2, 0.02, 0.05), (0.0, -0.075, 0.7), lib.simple("Carve2", (0.02, 0.02, 0.02), rough=1), rot=(0.12, 0.08, 0.05))
    # the grave mound in front
    lib.ico(0.42, (0, -0.55, -0.02), dirt, subdiv=2, jitter=0.12, scale=(0.9, 1.6, 0.28))
    for i in range(5):
        a = random.uniform(0, 6.28)
        lib.ico(random.uniform(0.04, 0.08), (0.35 * math.cos(a), -0.55 + 0.6 * math.sin(a), 0.03), st, subdiv=1, jitter=0.3)
    export_all("grave_marker", 1024)


# ------------------------------------------------------------------ bone pile
def bone(a, b, mat, r=0.022):
    a, b = Vector(a), Vector(b)
    d = b - a
    lib.cyl(r, d.length, tuple((a + b) / 2), mat, rot=dir_rot(d), verts=10)
    for p in (a, b):
        for s in (-1, 1):
            side = d.cross(Vector((0, 0, 1))).normalized() * r * 0.8 * s
            lib.sphere(r * 1.35, tuple(p + side), mat, segs=10, rings=6)


def skull(loc, rot, bonem, dark):
    x, y, z = loc
    lib.sphere(0.12, (x, y, z + 0.11), bonem, scale=(0.9, 1.08, 0.92), rot=rot)
    lib.box((0.13, 0.08, 0.06), (x, y - 0.07, z + 0.03), bonem, rot=rot, bevel=0.02)
    for s in (-1, 1):
        lib.sphere(0.03, (x + s * 0.045, y - 0.105, z + 0.12), dark, rot=rot)
    lib.cyl(0.012, 0.03, (x, y - 0.118, z + 0.075), dark, rot=(math.pi / 2, 0, 0), verts=3)


def bone_pile():
    lib.reset(22)
    bonem = lib.stone("Bone", c1=(0.62, 0.57, 0.46), c2=(0.36, 0.31, 0.23), scale=14, bump=0.25)
    dark = lib.simple("Socket", (0.015, 0.012, 0.01), rough=1)
    dirt = lib.stone("Dirt", c1=(0.08, 0.06, 0.045), c2=(0.03, 0.022, 0.016), scale=9, bump=0.3)
    lib.cyl(0.55, 0.03, (0, 0, 0.0), dirt, verts=24, r2=0.5)
    for i in range(9):
        a = random.uniform(0, 6.28)
        r = random.uniform(0.05, 0.4)
        c = Vector((r * math.cos(a), r * math.sin(a), 0.04 + random.uniform(0, 0.08)))
        d = Vector((math.cos(a * 3), math.sin(a * 3), random.uniform(-0.15, 0.25))).normalized() * random.uniform(0.18, 0.32)
        bone(tuple(c - d), tuple(c + d), bonem, random.uniform(0.016, 0.024))
    skull((0.05, -0.12, 0.06), (0.15, 0, 0.3), bonem, dark)
    skull((-0.3, 0.18, 0.02), (0.6, 0.3, 2.0), bonem, dark)
    # a rib cage, half buried
    for k in range(4):
        lib.arc(0.13 - k * 0.012, 0.15 - k * 0.012, 0.15, 2.9, 0.22 + k * 0.06, 0.235 + k * 0.06, (-0.05, 0.2, 0.02), bonem, steps=12, bevel=0.004)
    export_all("bone_pile", 1024)


# ------------------------------------------------------------------ weapon rack
def blade(loc, length, steel, grip, guard):
    x, y, z = loc
    lib.extrude([(-0.03, 0), (0.03, 0), (0.026, length - 0.12), (0, length), (-0.026, length - 0.12)], 0.012, (x, y, z), steel, bevel=0.003)
    lib.box((0.17, 0.04, 0.03), (x, y, z - 0.01), guard, bevel=0.006)
    lib.cyl(0.018, 0.18, (x, y, z - 0.11), grip, verts=10)
    lib.sphere(0.03, (x, y, z - 0.21), guard)


def weapon_rack():
    lib.reset(23)
    w = lib.wood("RackWood", axis="Z", **DARK_WOOD)
    wx = lib.wood("RackRail", axis="X", **DARK_WOOD)
    steel = lib.metal("Steel", (0.42, 0.42, 0.44), 0.35)
    iron = rust_iron()
    grip = lib.cloth("Grip", color=(0.12, 0.05, 0.03), var=0.3, scale=80)
    for x in (-0.6, 0.6):
        lib.box((0.09, 0.09, 1.3), (x, 0, 0.65), w, bevel=0.01)
        lib.box((0.09, 0.5, 0.08), (x, 0, 0.04), w, bevel=0.01)
    for z, y in ((1.1, 0.03), (0.35, 0.03)):
        lib.box((1.3, 0.07, 0.07), (0, y, z), wx, bevel=0.01)
    for i, x in enumerate((-0.38, -0.12, 0.14)):
        blade((x, 0.1, 0.42), 0.95 - i * 0.08, steel, grip, iron)
    # an axe leaning on the side
    lib.cyl(0.022, 1.1, (0.45, 0.12, 0.55), wx, rot=(0, -0.12, 0), verts=10)
    lib.extrude([(0, 0), (0.18, -0.1), (0.22, 0.05), (0.18, 0.2), (0, 0.12)], 0.025, (0.5, 0.12, 0.95), steel, rot=(0, -0.12, 0), bevel=0.004)
    for x in (-0.6, 0.6):
        lib.rivet((x, -0.05, 1.1), iron, 0.014)
    export_all("weapon_rack", 1024)


# ------------------------------------------------------------------ anvil on a stump
def anvil():
    lib.reset(24)
    iron = lib.metal("Anvil", (0.07, 0.068, 0.066), 0.4)
    bark = lib.cloth("Bark", color=(0.06, 0.04, 0.025), var=0.5, scale=25, rough=0.9)
    cut = lib.wood("StumpTop", axis="Z", dark=(0.12, 0.07, 0.035), mid=(0.26, 0.16, 0.08), light=(0.38, 0.24, 0.12))
    lib.cyl(0.32, 0.55, (0, 0, 0.275), bark, verts=16, bevel=0.01)
    lib.cyl(0.3, 0.02, (0, 0, 0.555), cut, verts=16)
    prof = [(-0.36, 0.0), (0.24, 0.0), (0.34, 0.06), (0.36, 0.13), (0.1, 0.13), (-0.12, 0.13), (-0.3, 0.1), (-0.5, 0.11), (-0.36, 0.06)]
    lib.extrude(prof, 0.16, (0.0, 0, 0.66), iron, bevel=0.012)
    lib.box((0.22, 0.13, 0.12), (0.02, 0, 0.6), iron, bevel=0.01)
    lib.box((0.34, 0.24, 0.05), (0.02, 0, 0.56), iron, bevel=0.01)
    # a hammer resting on top
    wood = lib.wood("Haft", axis="X", **DARK_WOOD)
    lib.cyl(0.016, 0.36, (0.05, -0.02, 0.83), wood, rot=(0, math.pi / 2, 0.4), verts=10)
    lib.box((0.07, 0.07, 0.13), (-0.11, -0.09, 0.83), iron, rot=(0, 0, 0.4), bevel=0.01)
    export_all("anvil", 1024)


# ------------------------------------------------------------------ iron brazier
def iron_brazier():
    lib.reset(25)
    iron = rust_iron()
    coal = lib.stone("Coal", c1=(0.04, 0.035, 0.03), c2=(0.01, 0.01, 0.01), scale=16, bump=0.4)
    ember = lib.glow("Ember", (1.0, 0.25, 0.02), 2.4)
    f_out = lib.glow("FlameOuter", (1.0, 0.25, 0.0), 0.8)
    f_in = lib.glow("FlameInner", (1.0, 0.55, 0.05), 1.2)
    for i in range(3):
        a = 2 * math.pi * i / 3
        lib.tube([(0.36 * math.cos(a), 0.36 * math.sin(a), 0.0), (0.24 * math.cos(a), 0.24 * math.sin(a), 0.45), (0.3 * math.cos(a), 0.3 * math.sin(a), 0.9)], 0.025, iron)
        lib.sphere(0.04, (0.36 * math.cos(a), 0.36 * math.sin(a), 0.02), iron)
    lib.torus(0.25, 0.018, (0, 0, 0.45), iron)
    lib.lathe([(0, 0.8), (0.12, 0.8), (0.3, 0.88), (0.42, 1.04), (0.44, 1.08), (0.4, 1.06), (0.28, 0.92), (0.0, 0.86)], mat=iron, steps=24, subsurf=1)
    lib.torus(0.43, 0.022, (0, 0, 1.07), iron)
    for i in range(14):
        a, r = random.uniform(0, 6.28), random.uniform(0, 0.28)
        lib.ico(random.uniform(0.05, 0.08), (r * math.cos(a), r * math.sin(a), 0.98), coal if i % 3 else ember, subdiv=1, jitter=0.3)
    flame((0, 0, 1.0), 0.55, f_out)
    for i in range(3):
        a = 2 * math.pi * i / 3 + 0.4
        flame((0.12 * math.cos(a), 0.12 * math.sin(a), 1.0), random.uniform(0.3, 0.4), f_out, rot=(-0.25 * math.sin(a), 0.25 * math.cos(a), 0))
    flame((0, 0, 1.0), 0.36, f_in, width=0.8)
    export_all("iron_brazier", 1024)


# ------------------------------------------------------------------ tattered banner
def banner_tattered():
    lib.reset(26)
    w = lib.wood("Pole", axis="Z", **DARK_WOOD)
    iron = rust_iron()
    cloth = lib.cloth("Banner", color=(0.2, 0.025, 0.02), var=0.35, scale=50, rough=0.9)
    gold = lib.cloth("Thread", color=(0.42, 0.26, 0.08), var=0.2, scale=60, rough=0.7)
    lib.cyl(0.035, 2.6, (0, 0, 1.3), w, verts=12)
    lib.cyl(0.05, 0.12, (0, 0, 2.62), iron, verts=8, r2=0.0)
    lib.cyl(0.02, 0.8, (0.38, 0, 2.3), w, rot=(0, math.pi / 2, 0), verts=10)
    # cloth with a torn, ragged bottom edge
    top, bot = 2.28, 1.05
    pts = [(0.02, top)]
    xs = [0.74 - i * 0.06 for i in range(13)]
    pts.append((0.74, top))
    for i, x in enumerate(xs):
        pts.append((x, bot + (0.0 if i % 2 else random.uniform(0.08, 0.3)) + (0.12 if 4 < i < 8 else 0)))
    pts.append((0.02, bot + 0.2))
    lib.extrude(list(reversed(pts)), 0.012, (0, 0, 0), cloth, rot=(0, 0, 0), bevel=0.0)
    # a faded ember sigil
    lib.torus(0.13, 0.014, (0.39, -0.012, 1.85), gold, rot=(math.pi / 2, 0, 0))
    lib.cyl(0.05, 0.01, (0.39, -0.012, 1.85), gold, rot=(math.pi / 2, 0, 0), verts=6)
    lib.cyl(0.2, 0.05, (0, 0, 0.025), lib.stone("Base", **BLOCK), verts=8)
    export_all("banner_tattered", 1024)


# ------------------------------------------------------------------ broken cart
def wheel(loc, rot, w, iron):
    lib.torus(0.36, 0.035, loc, w, rot=rot)
    lib.torus(0.37, 0.018, loc, iron, rot=rot)
    lib.cyl(0.07, 0.12, loc, w, rot=rot, verts=12)
    for i in range(8):
        a = math.pi * i / 4
        if i == 3:
            continue  # a broken spoke
        d = Vector((math.cos(a), 0, math.sin(a)))
        lib.cyl(0.016, 0.3, (loc[0] + d.x * 0.18, loc[1], loc[2] + d.z * 0.18), w, rot=(0, math.atan2(d.x, d.z), 0), verts=6)


def broken_cart():
    lib.reset(27)
    w = lib.wood("CartWood", axis="X", **DARK_WOOD)
    iron = rust_iron()
    tilt = (0, 0.22, 0.05)
    lib.box((1.6, 0.9, 0.06), (0, 0, 0.5), w, rot=tilt, bevel=0.01)
    for y in (-0.45, 0.45):
        lib.box((1.6, 0.05, 0.3), (0, y, 0.66), w, rot=tilt, bevel=0.01)
    lib.box((0.05, 0.9, 0.3), (-0.8, 0, 0.82), w, rot=tilt, bevel=0.01)
    lib.cyl(0.03, 1.1, (1.2, 0.2, 0.3), w, rot=(0, 1.35, 0.1), verts=8)
    lib.cyl(0.03, 1.1, (1.2, -0.2, 0.3), w, rot=(0, 1.35, -0.1), verts=8)
    wheel((0.25, -0.52, 0.36), (math.pi / 2, 0, 0), w, iron)
    wheel((-0.4, 0.95, 0.04), (0, 0, 0.3), w, iron)  # the other one lies in the mud
    for i in range(3):
        lib.box((0.35, 0.3, 0.3), (-0.3 + i * 0.32, 0.1 * (i - 1), 0.78 + i * 0.06), lib.wood("Crate", axis="X", **DARK_WOOD), rot=(0.1, 0.2, i), bevel=0.01)
    export_all("broken_cart", 1024)


# ------------------------------------------------------------------ candle cluster
def candle_cluster():
    lib.reset(28)
    wax = lib.stone("Wax", c1=(0.62, 0.55, 0.42), c2=(0.45, 0.38, 0.27), scale=10, bump=0.1, rough=(0.4, 0.6))
    plate = rust_iron("Plate")
    f_in = lib.glow("Flame", (1.0, 0.6, 0.15), 2.5)
    lib.cyl(0.26, 0.025, (0, 0, 0.012), plate, verts=24, r2=0.28)
    for i, (r, a, h) in enumerate([(0, 0, 0.32), (0.13, 0.5, 0.22), (0.15, 2.2, 0.16), (0.12, 3.8, 0.27), (0.17, 5.2, 0.12), (0.07, 1.4, 0.1)]):
        x, y = r * math.cos(a), r * math.sin(a)
        cr = random.uniform(0.028, 0.04)
        lib.cyl(cr, h, (x, y, 0.025 + h / 2), wax, verts=14)
        for k in range(3):  # drips
            b = random.uniform(0, 6.28)
            lib.sphere(cr * 0.35, (x + cr * math.cos(b), y + cr * math.sin(b), 0.025 + h - random.uniform(0.02, h * 0.7)), wax, scale=(1, 1, 2.2))
        lib.cyl(0.004, 0.025, (x, y, 0.025 + h + 0.012), lib.simple("Wick", (0.02, 0.02, 0.02)), verts=6)
        flame((x, y, 0.025 + h + 0.02), 0.07, f_in, width=0.7)
    lib.ico(0.1, (0.05, 0.04, 0.03), wax, subdiv=2, jitter=0.2, scale=(1.6, 1.2, 0.25))  # a pool of melted wax
    export_all("candle_cluster", 512)


# ------------------------------------------------------------------ ruined arch (boss gates)
def ruined_arch():
    lib.reset(29)
    st = lib.stone("ArchStone", **BLOCK)
    old = lib.stone("OldStone", **OLD_STONE)
    for s in (-1, 1):
        z = 0.0
        for k in range(6):
            h = random.uniform(0.42, 0.55)
            lib.box((0.8 + random.uniform(-0.05, 0.05), 0.8, h), (s * 1.9 + random.uniform(-0.03, 0.03), 0, z + h / 2), st if k % 2 else old,
                    rot=(0, 0, random.uniform(-0.04, 0.04)), bevel=0.03)
            z += h + 0.01
        lib.box((1.0, 1.0, 0.3), (s * 1.9, 0, 0.15), old, bevel=0.03)
    # the arch: wedge blocks, with two missing at the top right (it is broken)
    n = 11
    for i in range(n):
        if i in (7, 8):
            continue
        a0, a1 = math.pi * i / n, math.pi * (i + 1) / n - 0.015
        lib.arc(1.55, 2.25, a0, a1, -0.38, 0.38, (0, 0, 3.0), st if i % 2 else old, steps=4, bevel=0.02)
    for x in (-0.2, 0.9):  # fallen pieces
        lib.box((0.6, 0.55, 0.4), (x + 0.6, -1.0 + x, 0.2), old, rot=(0.3, 0.2, x * 2), bevel=0.03)
    # (arc runs around X; rotate the arch so it spans X and faces -Y)
    for o in bpy.context.scene.objects:
        if o.name.startswith("Arc"):
            o.rotation_euler = (0, 0, math.pi / 2)
            o.location = (o.location.x, o.location.y, o.location.z)
    export_all("ruined_arch", 1024)


ASSETS = {"grave_marker": grave_marker, "bone_pile": bone_pile, "weapon_rack": weapon_rack, "anvil": anvil,
          "iron_brazier": iron_brazier, "banner_tattered": banner_tattered, "broken_cart": broken_cart,
          "candle_cluster": candle_cluster, "ruined_arch": ruined_arch}

if __name__ == "__main__":
    names = [a for a in sys.argv[1:] if a in ASSETS] or list(ASSETS)
    for n in names:
        ASSETS[n]()
