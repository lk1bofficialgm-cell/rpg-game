"""Items and pickups.  Run: python blender/assets/items.py [asset ...]   (no names = all)"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lib  # noqa: E402
import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402

TEX = 512


# ------------------------------------------------------------------ local helpers
def streaky(name, c1, c2, c3=None, scale=(9, 9, 1.5), rough=0.45):
    """Colour streaks running along Z (apple skin, crust). Baked on export."""
    m, nt, b = lib._mat(name)
    n, L = nt.nodes, nt.links
    tc = n.new("ShaderNodeTexCoord")
    mp = n.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = scale
    L.new(tc.outputs["Object"], mp.inputs["Vector"])
    noise = n.new("ShaderNodeTexNoise")
    noise.inputs["Scale"].default_value = 2.0
    noise.inputs["Detail"].default_value = 6.0
    L.new(mp.outputs["Vector"], noise.inputs["Vector"])
    stops = [(0.3, c1), (0.7, c2)] if c3 is None else [(0.3, c1), (0.55, c2), (0.75, c3)]
    ramp = lib._ramp(nt, stops)
    L.new(noise.outputs["Fac"], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = rough
    fine = n.new("ShaderNodeTexNoise")
    fine.inputs["Scale"].default_value = 80.0
    L.new(tc.outputs["Object"], fine.inputs["Vector"])
    L.new(lib._bump(nt, fine.outputs["Fac"], 0.08, 0.004).outputs["Normal"], b.inputs["Normal"])
    m["bake"] = True
    return m


def pages_mat(name="Pages", color=(0.86, 0.78, 0.6)):
    """Stacked paper edges: fine bands along Z. Baked on export."""
    m, nt, b = lib._mat(name)
    n, L = nt.nodes, nt.links
    tc = n.new("ShaderNodeTexCoord")
    wave = n.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "Z"
    wave.inputs["Scale"].default_value = 60.0
    wave.inputs["Distortion"].default_value = 1.5
    L.new(tc.outputs["Object"], wave.inputs["Vector"])
    dark = tuple(c * 0.75 for c in color)
    ramp = lib._ramp(nt, [(0.2, dark), (0.8, color)])
    L.new(wave.outputs["Fac"], ramp.inputs["Fac"])
    L.new(ramp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.9
    L.new(lib._bump(nt, wave.outputs["Fac"], 0.2, 0.003).outputs["Normal"], b.inputs["Normal"])
    m["bake"] = True
    return m


def transform_all(objs, M):
    bpy.context.view_layer.update()  # matrix_world is stale right after setting loc/rot
    for o in objs:
        o.matrix_world = M @ o.matrix_world


def ground(objs):
    """Lift objects so the lowest point sits on Z=0 and centre them on X/Y."""
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    pts = []
    for o in objs:
        ev = o.evaluated_get(dg)
        pts += [ev.matrix_world @ Vector(c) for c in ev.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    off = Vector((-(lo.x + hi.x) / 2, -(lo.y + hi.y) / 2, -lo.z))
    transform_all(objs, Matrix.Translation(off))


def revolve(profile, steps=40, wobble=None, name="Rev", mat=None, subsurf=1, smooth=True):
    """Like lathe, but the radius can vary with angle: wobble(angle, z) -> multiplier.
    Profile goes from bottom (r may be 0) to top (r may be 0)."""
    bm = bmesh.new()
    rings = []
    for (r, z) in profile:
        if r <= 1e-6:
            rings.append([bm.verts.new((0, 0, z))])
            continue
        ring = []
        for k in range(steps):
            a = 2 * math.pi * k / steps
            rr = r * (wobble(a, z) if wobble else 1.0)
            ring.append(bm.verts.new((rr * math.cos(a), rr * math.sin(a), z)))
        rings.append(ring)
    for A, B in zip(rings, rings[1:]):
        if len(A) == 1 and len(B) == 1:
            continue
        for k in range(steps):
            j = (k + 1) % steps
            if len(A) == 1:
                bm.faces.new((A[0], B[k], B[j]))
            elif len(B) == 1:
                bm.faces.new((A[k], A[j], B[0]))
            else:
                bm.faces.new((A[k], A[j], B[j], B[k]))
    if len(rings[0]) > 1:
        bm.faces.new(list(reversed(rings[0])))
    if len(rings[-1]) > 1:
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = lib._from_bm(name, bm)
    lib.finish(o, mat, smooth=smooth)
    if subsurf:
        s = o.modifiers.new("Sub", "SUBSURF")
        s.levels = s.render_levels = subsurf
    return o


def gem_mesh(mat, size=1.0, seg=10, name="Gem"):
    """Brilliant-cut gem: table, crown, girdle band and pointed pavilion; flat shaded.
    Built with the girdle at z=0 (pavilion below)."""
    bm = bmesh.new()
    r = 0.07 * size
    off = math.pi / seg
    table = [bm.verts.new((0.55 * r * math.cos(2 * math.pi * k / seg + off),
                           0.55 * r * math.sin(2 * math.pi * k / seg + off), 0.042 * size))
             for k in range(seg)]
    crown = [bm.verts.new((0.85 * r * math.cos(2 * math.pi * k / seg),
                           0.85 * r * math.sin(2 * math.pi * k / seg), 0.026 * size))
             for k in range(seg)]
    g_top = [bm.verts.new((r * math.cos(2 * math.pi * k / seg + off),
                           r * math.sin(2 * math.pi * k / seg + off), 0.008 * size)) for k in range(seg)]
    g_bot = [bm.verts.new((r * math.cos(2 * math.pi * k / seg + off),
                           r * math.sin(2 * math.pi * k / seg + off), -0.004 * size)) for k in range(seg)]
    tip = bm.verts.new((0, 0, -0.085 * size))
    bm.faces.new(table)
    for k in range(seg):
        j = (k + 1) % seg
        bm.faces.new((table[k], crown[j], table[j]))           # star facets
        bm.faces.new((crown[k], table[k], g_top[k]))
        bm.faces.new((g_top[k], table[k], crown[j]))
        bm.faces.new((g_top[k], crown[j], g_top[j]))
        bm.faces.new((g_bot[k], g_bot[j], g_top[j], g_top[k]))  # girdle band
        bm.faces.new((g_bot[j], g_bot[k], tip))                 # pavilion
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = lib._from_bm(name, bm)
    return lib.finish(o, mat, smooth=False)


def coin_objs(mat, loc=(0, 0, 0), rot=(0, 0, 0), r=0.1, t=0.018, emblem=True, steps=40):
    """Gold coin built flat (axis Z) at the origin, then placed: raised rim, dished face, star emblem."""
    h = t / 2
    prof = [(0, h * 0.55), (r * 0.78, h * 0.55), (r * 0.82, h * 0.8), (r * 0.9, h * 1.05),
            (r, h * 0.9), (r * 1.01, 0), (r, -h * 0.9), (r * 0.9, -h * 1.05), (r * 0.82, -h * 0.8),
            (r * 0.78, -h * 0.55), (0, -h * 0.55)]
    objs = [lib.lathe(prof, mat=mat, steps=steps, subsurf=0, name="Coin")]
    if emblem:
        pts = []
        for k in range(10):
            a = math.pi / 2 + k * math.pi / 5
            rr = r * (0.5 if k % 2 == 0 else 0.22)
            pts.append((rr * math.cos(a), rr * math.sin(a)))
        for s in (1, -1):
            e = lib.extrude(pts, h * 0.9, loc=(0, 0, s * h * 0.8), mat=mat, bevel=0.002, segs=1,
                            plane="XY", name="Emblem")
            objs.append(e)
    M = Matrix.Translation(loc) @ lib.Euler(rot).to_matrix().to_4x4()
    transform_all(objs, M)
    return objs


def potion(name, liquid_color, seed):
    lib.reset(seed)
    glass = lib.glass("Glass", (0.85, 0.95, 1.0), alpha=0.14)
    liquid = lib.glow(name + "_Liquid", liquid_color, 0.35)
    cork = streaky("Cork", (0.32, 0.2, 0.1), (0.55, 0.38, 0.2), scale=(14, 14, 14), rough=0.85)
    twine = lib.cloth("Twine", (0.62, 0.48, 0.28), 0.3, 90)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    flask = [(0, 0.004), (0.05, 0.0), (0.1, 0.02), (0.135, 0.07), (0.145, 0.12), (0.13, 0.18),
             (0.09, 0.225), (0.045, 0.25), (0.036, 0.29), (0.036, 0.33), (0.048, 0.34),
             (0.05, 0.355), (0.04, 0.362)]
    objs = [lib.lathe(flask, mat=glass, steps=28, subsurf=1, name="Flask")]
    fill = [(0, 0.012), (0.045, 0.009), (0.09, 0.026), (0.124, 0.07), (0.133, 0.12),
            (0.125, 0.165), (0.11, 0.185), (0, 0.185)]
    objs.append(lib.lathe(fill, mat=liquid, steps=28, subsurf=1, name="Liquid"))
    # bubbles
    random.seed(seed)
    for _ in range(6):
        a = random.uniform(0, 6.28)
        rr = random.uniform(0.02, 0.09)
        objs.append(lib.sphere(random.uniform(0.006, 0.012),
                               (rr * math.cos(a), rr * math.sin(a), random.uniform(0.05, 0.17)),
                               lib.glow(name + "_Bubble", tuple(min(1, c * 1.2 + 0.15) for c in liquid_color), 1.0),
                               segs=8, rings=5))
    # cork with a slight mushroom top
    objs.append(lib.lathe([(0, 0.315), (0.031, 0.315), (0.034, 0.36), (0.045, 0.372),
                           (0.047, 0.395), (0.04, 0.405), (0, 0.407)], mat=cork, steps=24,
                          subsurf=1, name="Cork"))
    # twine wrapped around the neck, with a dangling tag
    objs.append(lib.torus(0.04, 0.0055, (0, 0, 0.3), twine, seg=32, mseg=8))
    objs.append(lib.torus(0.039, 0.0055, (0, 0, 0.312), twine, seg=32, mseg=8))
    objs.append(lib.tube([(0.035, -0.022, 0.302), (0.06, -0.05, 0.27), (0.07, -0.07, 0.22)],
                         0.004, twine, name="TwineEnd"))
    tag = lib.extrude([(-0.022, 0.0), (0.022, 0.0), (0.022, 0.05), (0, 0.062), (-0.022, 0.05)],
                      0.004, loc=(0.072, -0.074, 0.165), mat=gold, rot=(0.1, 0, math.radians(-40)),
                      bevel=0.0015, plane="XZ", name="Tag")
    objs.append(tag)
    # gold ring band on the shoulder
    objs.append(lib.torus(0.105, 0.006, (0, 0, 0.205), gold, seg=48, mseg=8))
    lib.set_rand(objs)
    lib.export(name, objs, tex=TEX)
    lib.thumbnail(name, view=(-0.5, -1.0, 0.35))


# ------------------------------------------------------------------ assets
def health_potion():
    potion("health_potion", (0.9, 0.04, 0.06), 11)


def mana_potion():
    potion("mana_potion", (0.08, 0.3, 1.0), 12)


def stamina_potion():
    potion("stamina_potion", (0.15, 0.85, 0.12), 13)


def gold_coin():
    lib.reset(21)
    gold = lib.metal("CoinGold", (1.0, 0.70, 0.30), 0.22)
    objs = coin_objs(gold, rot=(math.radians(90), 0, 0), r=0.12, t=0.022)
    ground(objs)
    lib.export("gold_coin", objs, tex=TEX)
    lib.thumbnail("gold_coin", view=(-0.35, -1.0, 0.25))


def coin_pouch():
    lib.reset(22)
    sack = lib.cloth("Sack", (0.42, 0.27, 0.14), 0.3, 70, 0.9)
    rope = lib.cloth("Rope", (0.7, 0.55, 0.32), 0.25, 120, 0.9)
    gold = lib.metal("CoinGold", (1.0, 0.70, 0.30), 0.22)
    random.seed(5)
    phase = [random.uniform(0, 6.28) for _ in range(3)]

    def wob(a, z):
        top = max(0.0, (z - 0.2) / 0.12)            # folds grow toward the neck and frill
        lump = 0.04 * math.sin(3 * a + phase[0]) + 0.03 * math.sin(5 * a + phase[1])
        folds = 0.16 * top * math.sin(9 * a + phase[2] + z * 8)
        return 1 + lump + folds

    prof = [(0, 0.0), (0.09, 0.004), (0.16, 0.035), (0.19, 0.09), (0.185, 0.15), (0.15, 0.2),
            (0.09, 0.245), (0.055, 0.27), (0.058, 0.29), (0.085, 0.315), (0.11, 0.335),
            (0.1, 0.345), (0.07, 0.335), (0.04, 0.315), (0, 0.31)]
    objs = [revolve(prof, steps=30, wobble=wob, name="Sack", mat=sack, subsurf=1)]
    # rope: two wraps around the neck + a bow knot and tails
    for z, rr in ((0.268, 0.062), (0.282, 0.06)):
        objs.append(lib.torus(rr, 0.009, (0, 0, z), rope, seg=36, mseg=8))
    objs.append(lib.tube([(0.02, -0.06, 0.275), (0.0, -0.1, 0.3), (-0.03, -0.085, 0.285),
                          (0.0, -0.066, 0.272)], 0.008, rope, name="Loop"))
    objs.append(lib.tube([(0.02, -0.06, 0.275), (0.06, -0.1, 0.3), (0.08, -0.08, 0.28),
                          (0.03, -0.064, 0.272)], 0.008, rope, name="Loop2"))
    objs.append(lib.tube([(0.01, -0.065, 0.27), (0.02, -0.12, 0.22), (0.04, -0.15, 0.16)],
                         0.007, rope, name="Tail"))
    objs.append(lib.tube([(0.01, -0.065, 0.27), (-0.03, -0.11, 0.21), (-0.02, -0.14, 0.15)],
                         0.007, rope, name="Tail2"))
    # coins spilling in front, plus a small stack
    spots = [(0.2, -0.12, 0.25), (0.08, -0.24, 0.1), (-0.12, -0.22, -0.2), (0.26, -0.02, 0.15)]
    for x, y, tilt in spots:
        objs += coin_objs(gold, (x, y, 0.009), (tilt, 0, random.uniform(0, 6)), r=0.045, t=0.01,
                          emblem=False, steps=20)
    for k in range(4):
        objs += coin_objs(gold, (-0.22 + random.uniform(-0.004, 0.004), -0.06, 0.005 + k * 0.0105),
                          (0, 0, random.uniform(0, 6)), r=0.045, t=0.01, emblem=(k == 3), steps=20)
    objs += coin_objs(gold, (0.13, -0.17, 0.05), (math.radians(75), 0, 0.4), r=0.045, t=0.01, steps=20)
    lib.set_rand(objs)
    lib.export("coin_pouch", objs, tex=TEX)
    lib.thumbnail("coin_pouch", view=(-0.5, -1.0, 0.6))


def _gem(name, color, seed):
    lib.reset(seed)
    mat = lib.simple(name + "_Mat", color, 0.0, 0.05, emit=0.2)
    g = gem_mesh(mat, size=2.2, seg=10)
    objs = [g]
    transform_all(objs, lib.Euler((math.radians(14), 0, 0.3)).to_matrix().to_4x4())
    ground(objs)
    lib.export(name, objs, tex=TEX)
    lib.thumbnail(name, view=(-0.5, -1.0, 0.45))


def gem_ruby():
    _gem("gem_ruby", (0.9, 0.02, 0.05), 31)


def gem_sapphire():
    _gem("gem_sapphire", (0.05, 0.2, 1.0), 32)


def gem_emerald():
    _gem("gem_emerald", (0.02, 0.8, 0.2), 33)


def dungeon_key():
    lib.reset(41)
    iron = lib.metal("Iron", (0.09, 0.085, 0.08), 0.4)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    gemm = lib.simple("Ruby", (0.9, 0.02, 0.05), 0.0, 0.05, emit=0.6)
    X90 = (math.radians(90), 0, 0)
    objs = []
    # bow: gold ring with four inner lobes and a ruby in the middle
    top = 0.36
    objs.append(lib.torus(0.07, 0.014, (0, 0, top), gold, rot=X90, seg=40, mseg=10))
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        objs.append(lib.torus(0.026, 0.007, (0.034 * math.cos(a), 0, top + 0.034 * math.sin(a)),
                              gold, rot=X90, seg=24, mseg=8))
    objs.append(lib.cyl(0.024, 0.02, (0, 0, top), gold, rot=X90, verts=24, bevel=0.003))
    for s in (1, -1):
        gm = gem_mesh(gemm, size=0.3, seg=8)
        gm.location = (0, s * 0.012, top)
        gm.rotation_euler = (s * math.radians(-90), 0, 0)
        objs.append(gm)
    objs.append(lib.sphere(0.016, (0, 0, top + 0.088), gold, segs=16, rings=8))
    # collar and shaft
    objs.append(lib.lathe([(0, 0.27), (0.016, 0.27), (0.026, 0.278), (0.03, 0.288),
                           (0.024, 0.296), (0.015, 0.3), (0.0, 0.3)], mat=gold, steps=24, subsurf=1))
    objs.append(lib.cyl(0.013, 0.22, (0, 0, 0.165), iron, verts=16))
    for z in (0.21, 0.12):
        objs.append(lib.torus(0.015, 0.005, (0, 0, z), gold, seg=24, mseg=8))
    objs.append(lib.sphere(0.017, (0, 0, 0.052), iron, segs=16, rings=8))
    # bit with teeth
    bit = [(0.0, 0.03), (0.075, 0.03), (0.075, 0.048), (0.06, 0.048), (0.06, 0.062), (0.075, 0.062),
           (0.075, 0.098), (0.05, 0.098), (0.05, 0.082), (0.035, 0.082), (0.035, 0.105), (0.0, 0.105)]
    objs.append(lib.extrude(bit, 0.016, mat=iron, bevel=0.002, plane="XZ", name="Bit"))
    objs.append(lib.cyl(0.013, 0.03, (0, 0, 0.02), iron, verts=16, bevel=0.003))
    lib.set_rand(objs)
    transform_all(objs, lib.Euler((0, 0, math.radians(-20))).to_matrix().to_4x4())
    ground(objs)
    lib.export("dungeon_key", objs, tex=TEX)
    lib.thumbnail("dungeon_key", view=(-0.3, -1.0, 0.3))


def scroll():
    lib.reset(51)
    paper = lib.cloth("Parchment", (0.86, 0.74, 0.52), 0.18, 40, 0.85)
    wood = lib.wood("Rod", axis="X", dark=(0.12, 0.05, 0.02), mid=(0.25, 0.12, 0.05),
                    light=(0.4, 0.2, 0.08))
    ribbon = lib.cloth("Ribbon", (0.62, 0.04, 0.05), 0.2, 120, 0.6)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    wax = lib.simple("Wax", (0.55, 0.03, 0.03), 0.0, 0.35)
    L, R = 0.34, 0.05
    Y90 = (0, math.radians(90), 0)
    objs = [lib.cyl(R, L, (0, 0, R), paper, rot=Y90, verts=40, bevel=0.004, name="Roll")]
    # rolled edge: spiral on each end face
    for s in (1, -1):
        pts = []
        for k in range(60):
            t = k / 59
            a = t * 2.6 * 2 * math.pi
            rr = 0.01 + t * (R - 0.012)
            pts.append((s * (L / 2 + 0.002), rr * math.cos(a), R + rr * math.sin(a)))
        objs.append(lib.tube(pts, 0.0028, paper, name="Spiral", smooth_path=False))
    # the loose outer flap lying on the ground
    flap = [(-L / 2 + 0.01, 0.0), (L / 2 - 0.01, 0.0), (L / 2 - 0.01, 0.006), (-L / 2 + 0.01, 0.006)]
    objs.append(lib.box((L - 0.02, 0.09, 0.004), (0, -0.075, 0.003), paper, bevel=0.0015,
                        rot=(math.radians(-4), 0, 0), name="Flap"))
    # wooden rod with turned knobs
    objs.append(lib.cyl(0.012, L + 0.06, (0, 0, R), wood, rot=Y90, verts=16))
    for s in (1, -1):
        knob = lib.lathe([(0, 0), (0.016, 0.0), (0.022, 0.01), (0.018, 0.022), (0.024, 0.034),
                          (0.0, 0.046)], mat=wood, steps=20, subsurf=1)
        knob.location = (s * (L / 2 + 0.025), 0, R)
        knob.rotation_euler = (0, s * math.radians(90), 0)
        objs.append(knob)
        objs.append(lib.torus(0.014, 0.004, (s * (L / 2 + 0.028), 0, R), gold, rot=Y90, seg=20, mseg=6))
    # ribbon band, bow and wax seal
    objs.append(lib.cyl(R + 0.004, 0.03, (0, 0, R), ribbon, rot=Y90, verts=40, caps=False))
    objs.append(lib.tube([(0, -R - 0.002, R + 0.005), (-0.05, -R - 0.03, R + 0.03),
                          (-0.06, -R - 0.01, R - 0.01), (0, -R - 0.004, R)], 0.007, ribbon, name="BowL"))
    objs.append(lib.tube([(0, -R - 0.002, R + 0.005), (0.05, -R - 0.03, R + 0.03),
                          (0.06, -R - 0.01, R - 0.01), (0, -R - 0.004, R)], 0.007, ribbon, name="BowR"))
    objs.append(lib.tube([(0, -R - 0.004, R - 0.005), (-0.025, -R - 0.03, 0.03),
                          (-0.04, -R - 0.06, 0.004)], 0.006, ribbon, name="TailL"))
    objs.append(lib.tube([(0, -R - 0.004, R - 0.005), (0.03, -R - 0.025, 0.028),
                          (0.05, -R - 0.05, 0.004)], 0.006, ribbon, name="TailR"))
    seal = lib.cyl(0.02, 0.008, (0, -R - 0.012, R), wax, rot=(math.radians(90), 0, 0), verts=20,
                   bevel=0.003)
    objs.append(seal)
    lib.set_rand(objs)
    ground(objs)
    lib.export("scroll", objs, tex=TEX)
    lib.thumbnail("scroll", view=(-0.45, -1.0, 0.6))


def spell_book():
    lib.reset(61)
    leather = lib.cloth("Leather", (0.22, 0.04, 0.035), 0.3, 45, 0.6)
    pages = pages_mat()
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    gemm = lib.simple("Sapphire", (0.03, 0.18, 0.9), 0.0, 0.05, emit=0.3)
    LEN, WID, TH, CT = 0.34, 0.25, 0.09, 0.014
    objs = []
    # covers
    for z in (CT / 2, TH - CT / 2):
        objs.append(lib.box((WID, LEN, CT), (0.01, 0, z), leather, bevel=0.004))
    # pages block, slightly inset and bowed
    objs.append(lib.box((WID - 0.02, LEN - 0.02, TH - 2 * CT), (0.01, 0, TH / 2), pages, bevel=0.004))
    # spine: half round on the -X side
    sp = lib.arc(0.0, TH / 2, math.pi / 2, 3 * math.pi / 2, -LEN / 2, LEN / 2, mat=leather,
                 steps=16, bevel=0.003, name="Spine")
    sp.location = (-WID / 2 + 0.01, 0, TH / 2)
    sp.rotation_euler = (0, 0, math.radians(-90))
    objs.append(sp)
    for y in (-0.11, -0.04, 0.04, 0.11):
        r = lib.arc(TH / 2 - 0.004, TH / 2 + 0.006, math.pi / 2, 3 * math.pi / 2, y - 0.008, y + 0.008,
                    mat=leather, steps=16, bevel=0.003, name="Band")
        r.location = (-WID / 2 + 0.01, 0, TH / 2)
        r.rotation_euler = (0, 0, math.radians(-90))
        objs.append(r)
    # gold corners on both covers (front corners only: +X side)
    corner = [(0.0, 0.0), (0.06, 0.0), (0.06, 0.012), (0.012, 0.012), (0.012, 0.06), (0.0, 0.06)]
    for zc, zs in ((TH + 0.001, 1), (-0.001, -1)):
        for sy in (1, -1):
            pts = [(WID / 2 + 0.013 - x, sy * (LEN / 2 + 0.003 - y)) for x, y in corner]
            if sy < 0:
                pts = list(reversed(pts))
            objs.append(lib.extrude(pts, 0.006, (0, 0, zc), gold, bevel=0.0015, plane="XY", name="Corner"))
            objs.append(lib.rivet((WID / 2 + 0.013 - 0.03, sy * (LEN / 2 + 0.003 - 0.006), zc + zs * 0.004),
                                  gold, 0.004, "Z"))
    # front medallion: gold ring, rays and a sapphire
    zt = TH + 0.002
    objs.append(lib.torus(0.05, 0.006, (0.02, 0, zt + 0.003), gold, seg=40, mseg=8))
    for k in range(8):
        a = k * math.pi / 4
        ray = lib.extrude([(0.0, -0.006), (0.032, 0.0), (0.0, 0.006)], 0.004,
                          (0.02 + 0.016 * math.cos(a), 0.016 * math.sin(a), zt + 0.002), gold,
                          rot=(0, 0, a), plane="XY", bevel=0.001, name="Ray")
        objs.append(ray)
    objs.append(lib.cyl(0.022, 0.008, (0.02, 0, zt + 0.004), gold, verts=24, bevel=0.002))
    g = gem_mesh(gemm, size=0.55, seg=10)
    g.location = (0.02, 0, zt + 0.012)
    g.scale = (1, 1, 0.6)
    objs.append(g)
    # clasp strap over the front edge
    objs.append(lib.box((0.05, 0.05, 0.006), (WID / 2 - 0.005, 0, TH + 0.003), leather, bevel=0.002))
    objs.append(lib.box((0.006, 0.05, TH + 0.012), (WID / 2 + 0.02, 0, TH / 2), leather, bevel=0.002))
    objs.append(lib.box((0.012, 0.03, 0.03), (WID / 2 + 0.026, 0, TH / 2), gold, bevel=0.003))
    lib.set_rand(objs)
    transform_all(objs, lib.Euler((0, 0, math.radians(15))).to_matrix().to_4x4())
    ground(objs)
    lib.export("spell_book", objs, tex=TEX)
    lib.thumbnail("spell_book", view=(-0.3, -1.0, 0.85))


def bread_loaf():
    lib.reset(71)
    crust = streaky("Crust", (0.2, 0.07, 0.02), (0.45, 0.2, 0.06), (0.66, 0.38, 0.12),
                    scale=(10, 3, 10), rough=0.7)
    crumb = lib.cloth("Crumb", (0.8, 0.6, 0.32), 0.15, 50, 0.9)
    flour = lib.simple("Flour", (0.95, 0.92, 0.86), 0.0, 0.95)

    def wob(a, z):
        return 1 + 0.02 * math.sin(4 * a + 1.0)

    prof = [(0, 0.0), (0.7, 0.0), (0.92, 0.08), (1.0, 0.25), (0.96, 0.5), (0.8, 0.75),
            (0.5, 0.93), (0.0, 1.0)]
    loaf = revolve(prof, steps=40, wobble=wob, name="Loaf", mat=crust, subsurf=1)
    loaf.scale = (0.27, 0.13, 0.13)
    objs = [loaf]
    # diagonal score cuts showing crumb
    for k, x in enumerate((-0.14, -0.05, 0.04, 0.13)):
        cut = lib.sphere(1.0, (x, 0, 0.118), crumb, segs=16, rings=8,
                         scale=(0.014, 0.075, 0.009), rot=(0, 0.12, math.radians(30)))
        objs.append(cut)
        lip = lib.sphere(1.0, (x - 0.014, -0.004, 0.121), crust, segs=16, rings=8,
                         scale=(0.012, 0.08, 0.011), rot=(0, 0.2, math.radians(30)))
        objs.append(lip)
    random.seed(4)
    for _ in range(18):
        x = random.uniform(-0.2, 0.2)
        y = random.uniform(-0.07, 0.07)
        objs.append(lib.ico(random.uniform(0.003, 0.006), (x, y, 0.128 - 0.6 * y * y - 0.3 * x * x),
                            flour, subdiv=1))
    lib.set_rand(objs)
    ground(objs)
    lib.export("bread_loaf", objs, tex=TEX)
    lib.thumbnail("bread_loaf", view=(-0.5, -1.0, 0.6))


def apple():
    lib.reset(81)
    skin = streaky("AppleSkin", (0.45, 0.02, 0.03), (0.8, 0.06, 0.05), (0.95, 0.6, 0.15),
                   scale=(9, 9, 1.2), rough=0.3)
    stem = lib.wood("Stem", axis="Z", dark=(0.08, 0.04, 0.015), mid=(0.15, 0.08, 0.03),
                    light=(0.25, 0.14, 0.06))
    leaf = lib.leaves("Leaf", (0.06, 0.3, 0.04), (0.25, 0.55, 0.08), 12)

    def wob(a, z):
        return 1 + 0.025 * math.sin(5 * a)

    prof = [(0, 0.012), (0.025, 0.006), (0.06, 0.0), (0.1, 0.025), (0.122, 0.07), (0.12, 0.12),
            (0.1, 0.165), (0.065, 0.19), (0.03, 0.182), (0.0, 0.165)]
    objs = [revolve(prof, steps=40, wobble=wob, name="Apple", mat=skin, subsurf=1)]
    objs.append(lib.tube([(0, 0, 0.165), (0.004, 0, 0.2), (0.014, 0.002, 0.235)], 0.006, stem,
                         taper=[1.0, 0.85, 0.7], name="Stem"))
    # leaf: flat outline with a slight bend, attached to the stem
    pts = []
    for k in range(13):
        t = k / 12
        pts.append((t * 0.1, 0.026 * math.sin(math.pi * t)))
    for k in range(11, 0, -1):
        t = k / 12
        pts.append((t * 0.1, -0.026 * math.sin(math.pi * t)))
    lf = lib.extrude(pts, 0.003, (0.012, 0.0, 0.215), leaf, plane="XY", bevel=0.001, name="Leaf")
    lf.rotation_euler = (math.radians(-25), math.radians(-25), math.radians(-30))
    bend = lf.modifiers.new("Bend", "SIMPLE_DEFORM")
    bend.deform_method = "BEND"
    bend.angle = math.radians(40)
    bend.deform_axis = "Y"
    objs.append(lf)
    lib.set_rand(objs)
    ground(objs)
    lib.export("apple", objs, tex=TEX)
    lib.thumbnail("apple", view=(-0.5, -1.0, 0.45))


ASSETS = {
    "health_potion": health_potion, "mana_potion": mana_potion, "stamina_potion": stamina_potion,
    "gold_coin": gold_coin, "coin_pouch": coin_pouch,
    "gem_ruby": gem_ruby, "gem_sapphire": gem_sapphire, "gem_emerald": gem_emerald,
    "dungeon_key": dungeon_key, "scroll": scroll, "spell_book": spell_book,
    "bread_loaf": bread_loaf, "apple": apple,
}

if __name__ == "__main__":
    names = [a for a in sys.argv[1:] if a in ASSETS] or list(ASSETS)
    for n in names:
        ASSETS[n]()
