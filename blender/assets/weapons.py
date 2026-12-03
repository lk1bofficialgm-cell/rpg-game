"""Weapons.  Run: python blender/assets/weapons.py [asset ...]   (no names = all)

Convention: origin at the centre of the hand grip, blade/head pointing +Z,
flat side of blades facing -Y (the front). Shield: centre at origin, face toward -Y.
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lib  # noqa: E402
import bmesh  # noqa: E402

R90 = math.radians(90)


# ------------------------------------------------------------------ shared materials
def steel_mats():
    flat = lib.metal("SteelFlat", (0.40, 0.41, 0.44), 0.35)
    edge = lib.metal("SteelEdge", (0.64, 0.65, 0.68), 0.24)
    return flat, edge


def leather(name="Leather", color=(0.13, 0.06, 0.028)):
    return lib.cloth(name, color, var=0.3, scale=80, rough=0.7)


# ------------------------------------------------------------------ local helpers
def blade(stations, flat, edge, name="Blade"):
    """Blade along +Z with a sharpened edge bevel and an optional fuller groove.
    stations: list of (z, half_width, half_thickness, fuller_depth). Last one is the tip."""
    bm = bmesh.new()
    rings = []
    for z, w, t, d in stations:
        e = min(0.4 * w, 0.012)
        f = 0.3 * w
        d = min(d, t * 0.6)
        sec = [(-w, 0), (-w + e, -t), (-f, -t), (0, -t + d), (f, -t), (w - e, -t),
               (w, 0), (w - e, t), (f, t), (0, t - d), (-f, t), (-w + e, t)]
        rings.append([bm.verts.new((x, y, z)) for x, y in sec])
    n = 12
    edge_faces = {0, 5, 6, 11}
    for k in range(len(rings) - 1):
        A, B = rings[k], rings[k + 1]
        for i in range(n):
            j = (i + 1) % n
            f = bm.faces.new((A[i], A[j], B[j], B[i]))
            f.material_index = 1 if i in edge_faces else 0
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    o = lib._from_bm(name, bm)
    o.data.materials.append(flat)
    o.data.materials.append(edge)
    return o


def wrap(z0, z1, r, mat, loc=(0, 0, 0), bands=8, bump=1.12, name="Wrap"):
    """Leather-wrapped grip: ridged solid of revolution around Z."""
    prof = [(0, z0)]
    for i in range(bands * 2 + 1):
        z = z0 + (z1 - z0) * i / (bands * 2)
        prof.append((r if i % 2 == 0 else r * bump, z))
    prof.append((0, z1))
    return lib.lathe(prof, loc=loc, mat=mat, steps=16, subsurf=1, name=name)


def show(name, view=(-0.45, -1.0, 0.3)):
    lib.thumbnail(name, view=view)


# ------------------------------------------------------------------ sword
def sword():
    lib.reset(3)
    flat, edge = steel_mats()
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    lth = leather()
    ruby = lib.glow("Ruby", (0.9, 0.03, 0.06), 1.5)
    objs = [blade([(0.085, 0.042, 0.011, 0.0), (0.15, 0.042, 0.011, 0.006),
                   (0.55, 0.037, 0.010, 0.006), (0.70, 0.033, 0.009, 0.0),
                   (0.80, 0.020, 0.007, 0.0), (0.86, 0.002, 0.001, 0.0)], flat, edge)]
    # crossguard: curved bar with ball ends and a central block holding a gem
    guard = lib.tube([(-0.15, 0, 0.098), (-0.08, 0, 0.078), (0, 0, 0.072), (0.08, 0, 0.078),
                      (0.15, 0, 0.098)], 0.016, gold, taper=[0.7, 0.95, 1.25, 0.95, 0.7])
    objs.append(guard)
    for sx in (-1, 1):
        objs.append(lib.sphere(0.02, (sx * 0.155, 0, 0.1), gold, 16, 8))
    objs.append(lib.box((0.07, 0.045, 0.05), (0, 0, 0.072), gold, bevel=0.01, segs=3))
    for sy in (-1, 1):
        objs.append(lib.ico(0.014, (0, sy * 0.022, 0.072), ruby, subdiv=1, scale=(1, 0.55, 1.15),
                            smooth=False))
    # grip + pommel
    objs.append(wrap(-0.065, 0.05, 0.017, lth, bands=7))
    objs.append(lib.lathe([(0, 0.044), (0.022, 0.044), (0.024, 0.055), (0, 0.058)], mat=gold,
                          steps=20, subsurf=0))
    objs.append(lib.lathe([(0, -0.15), (0.016, -0.148), (0.031, -0.125), (0.029, -0.1),
                           (0.019, -0.078), (0.021, -0.066), (0, -0.064)], mat=gold, steps=24))
    for sy in (-1, 1):
        objs.append(lib.ico(0.009, (0, sy * 0.029, -0.112), ruby, subdiv=1, scale=(1, 0.5, 1),
                            smooth=False))
    lib.export("sword", objs, tex=512)
    show("sword", (-0.4, -1.0, 0.25))


# ------------------------------------------------------------------ dagger
def dagger():
    lib.reset(4)
    flat, edge = steel_mats()
    bronze = lib.metal("Bronze", lib.BRONZE_C, 0.3)
    lth = leather("Leather", (0.12, 0.06, 0.035))
    gem = lib.glow("Emerald", (0.03, 0.8, 0.25), 1.5)
    objs = [blade([(0.065, 0.026, 0.008, 0.0), (0.11, 0.032, 0.008, 0.004),
                   (0.22, 0.027, 0.007, 0.004), (0.28, 0.016, 0.006, 0.0),
                   (0.315, 0.002, 0.001, 0.0)], flat, edge)]
    objs.append(lib.tube([(-0.07, 0, 0.1), (-0.045, 0, 0.068), (0, 0, 0.058), (0.045, 0, 0.068),
                          (0.07, 0, 0.1)], 0.011, bronze, taper=[0.5, 0.9, 1.3, 0.9, 0.5]))
    for sx in (-1, 1):
        objs.append(lib.sphere(0.012, (sx * 0.071, 0, 0.103), bronze, 12, 6))
    objs.append(lib.box((0.045, 0.032, 0.03), (0, 0, 0.058), bronze, bevel=0.008, segs=3))
    objs.append(wrap(-0.05, 0.045, 0.014, lth, bands=6))
    objs.append(lib.lathe([(0, -0.092), (0.012, -0.09), (0.022, -0.075), (0.02, -0.06),
                           (0.013, -0.05), (0, -0.048)], mat=bronze, steps=20))
    for sy in (-1, 1):
        objs.append(lib.ico(0.008, (0, sy * 0.02, -0.072), gem, subdiv=1, scale=(1, 0.5, 1), smooth=False))
    lib.export("dagger", objs, tex=512)
    show("dagger", (-0.4, -1.0, 0.25))


# ------------------------------------------------------------------ shared haft
def haft(top, bottom, r, wood_mat, iron, lth, objs):
    objs.append(lib.cyl(r, top - bottom, (0, 0, (top + bottom) / 2), wood_mat, verts=16,
                        r2=r * 0.9, bevel=0.003))
    objs.append(wrap(-0.13, 0.13, r * 1.08, lth, bands=9))
    objs.append(lib.lathe([(0, bottom - 0.035), (r * 0.9, bottom - 0.032), (r * 1.35, bottom - 0.012),
                           (r * 1.2, bottom + 0.02), (0, bottom + 0.02)], mat=iron, steps=16))
    for z in (-0.14, 0.14):
        objs.append(lib.cyl(r * 1.25, 0.016, (0, 0, z), iron, verts=16, bevel=0.003))


# ------------------------------------------------------------------ battle axe
def battle_axe():
    lib.reset(5)
    flat, edge = steel_mats()
    iron = lib.metal("Iron", (0.09, 0.085, 0.08), 0.45)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    lth = leather()
    wd = lib.wood("Haft", axis="Z", dark=(0.05, 0.022, 0.01), mid=(0.13, 0.06, 0.025),
                  light=(0.24, 0.12, 0.05), grain=14)
    objs = []
    haft(0.66, -0.32, 0.021, wd, iron, lth, objs)
    hz = 0.53
    # socket
    objs.append(lib.cyl(0.036, 0.17, (0, 0, hz), iron, verts=8, bevel=0.006))
    for dz in (-0.092, 0.092):
        objs.append(lib.cyl(0.04, 0.018, (0, 0, hz + dz), gold, verts=8, bevel=0.004))
    # core plate (darker iron) flaring out to the bit
    core = [(0.02, -0.055), (0.07, -0.07), (0.13, -0.115), (0.165, -0.125),
            (0.165, 0.125), (0.13, 0.115), (0.07, 0.07), (0.02, 0.055)]
    objs.append(lib.extrude([(x, z + hz) for x, z in core], 0.034, mat=iron, bevel=0.006))
    # bright crescent bit
    outer = [(0.12 + 0.105 * math.cos(t), 0.19 * math.sin(t)) for t in
             [-1.25 + 2.5 * i / 14 for i in range(15)]]
    inner = [(0.115 + 0.04 * math.cos(t), 0.145 * math.sin(t)) for t in
             [1.25 - 2.5 * i / 10 for i in range(11)]]
    objs.append(lib.extrude([(x, z + hz) for x, z in outer + inner], 0.016, mat=edge, bevel=0.004))
    # back spike
    objs.append(lib.extrude([(-0.02, hz - 0.035), (-0.06, hz - 0.03), (-0.14, hz),
                             (-0.06, hz + 0.03), (-0.02, hz + 0.035)], 0.026, mat=iron, bevel=0.005))
    # top spike
    objs.append(lib.cyl(0.022, 0.07, (0, 0, hz + 0.12), iron, verts=8, r2=0.002))
    for sy in (-1, 1):
        for x, dz in ((0.06, -0.035), (0.06, 0.035), (0.12, 0.0)):
            objs.append(lib.rivet((x, sy * 0.018, hz + dz), gold, 0.008, "Y"))
    lib.export("battle_axe", objs, tex=512)
    show("battle_axe", (-0.35, -1.0, 0.3))


# ------------------------------------------------------------------ war hammer
def war_hammer():
    lib.reset(6)
    flat, edge = steel_mats()
    iron = lib.metal("Iron", (0.09, 0.085, 0.08), 0.45)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    lth = leather("Leather", (0.2, 0.045, 0.03))
    wd = lib.wood("Haft", axis="Z", dark=(0.04, 0.02, 0.01), mid=(0.1, 0.05, 0.022),
                  light=(0.2, 0.1, 0.045), grain=14)
    objs = []
    haft(0.6, -0.34, 0.022, wd, iron, lth, objs)
    hz = 0.56
    # langets running down the haft
    for sy in (-1, 1):
        objs.append(lib.box((0.02, 0.007, 0.24), (0, sy * 0.023, hz - 0.13), iron, bevel=0.003))
        for z in (hz - 0.08, hz - 0.17, hz - 0.23):
            objs.append(lib.rivet((0, sy * 0.027, z), gold, 0.006, "Y"))
    # head: octagonal block along X with bright striking faces
    objs.append(lib.cyl(0.058, 0.17, (0, 0, hz), iron, rot=(0, R90, 0), verts=8, bevel=0.008))
    for sx in (-1, 1):
        objs.append(lib.cyl(0.066, 0.05, (sx * 0.105, 0, hz), edge, rot=(0, R90, 0), verts=8, bevel=0.01))
        objs.append(lib.cyl(0.064, 0.014, (sx * 0.068, 0, hz), gold, rot=(0, R90, 0), verts=8, bevel=0.003))
        for dy in (-0.024, 0.024):
            for dz in (-0.024, 0.024):
                objs.append(lib.cyl(0.016, 0.022, (sx * 0.14, dy, hz + dz), edge,
                                    rot=(0, sx * R90, 0), verts=4, r2=0.003, smooth=False))
    objs.append(lib.cyl(0.03, 0.13, (0, 0, hz + 0.12), iron, verts=8, r2=0.002))
    objs.append(lib.cyl(0.035, 0.016, (0, 0, hz + 0.062), gold, verts=8, bevel=0.003))
    for sy in (-1, 1):
        objs.append(lib.rivet((0, sy * 0.057, hz), gold, 0.013, "Y"))
    lib.export("war_hammer", objs, tex=512)
    show("war_hammer", (-0.4, -1.0, 0.3))


# ------------------------------------------------------------------ bow
def bow():
    lib.reset(7)
    wd = lib.wood("BowWood", axis="Z", dark=(0.05, 0.022, 0.01), mid=(0.12, 0.055, 0.022),
                  light=(0.22, 0.11, 0.045), grain=14)
    lth = leather("Leather", (0.16, 0.05, 0.025))
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    string = lib.simple("String", (0.85, 0.8, 0.68), 0.0, 0.6)
    tips = [(0.05, 0, -0.66), (0.05, 0, 0.66)]
    limb = [tips[0], (-0.02, 0, -0.6), (-0.07, 0, -0.42), (-0.065, 0, -0.2), (-0.04, 0, 0),
            (-0.065, 0, 0.2), (-0.07, 0, 0.42), (-0.02, 0, 0.6), tips[1]]
    objs = [lib.tube(limb, 0.021, wd, taper=[0.4, 0.6, 0.85, 1.1, 1.4, 1.1, 0.85, 0.6, 0.4])]
    objs.append(wrap(-0.075, 0.075, 0.025, lth, loc=(-0.04, 0, 0), bands=8))
    for z in (-0.078, 0.078):
        objs.append(lib.cyl(0.027, 0.012, (-0.04, 0, z), gold, verts=16, bevel=0.003))
    for x, y, z in tips:
        objs.append(lib.ico(0.012, (x, y, z), gold, subdiv=1))
    # string slightly behind the tips
    objs.append(lib.tube([(0.045, 0, -0.655), (0.045, 0, 0.655)], 0.0028, string, smooth_path=False))
    # arrow rest
    objs.append(lib.box((0.02, 0.012, 0.012), (-0.015, -0.0, 0.085), gold, bevel=0.003))
    lib.export("bow", objs, tex=512)
    show("bow", (-0.25, -1.0, 0.15))


# ------------------------------------------------------------------ arrow
def arrow():
    lib.reset(8)
    flat, edge = steel_mats()
    iron = lib.metal("Iron", (0.09, 0.085, 0.08), 0.45)
    wd = lib.wood("Shaft", axis="Z", dark=(0.12, 0.06, 0.025), mid=(0.22, 0.12, 0.05),
                  light=(0.34, 0.2, 0.09), grain=20)
    feather = lib.cloth("Feather", (0.65, 0.07, 0.05), var=0.2, scale=200, rough=0.8)
    thread = lib.simple("Thread", (0.1, 0.06, 0.04), 0.0, 0.7)
    objs = [lib.cyl(0.006, 0.72, (0, 0, -0.06), wd, verts=10)]
    objs.append(blade([(0.29, 0.006, 0.004, 0), (0.305, 0.019, 0.004, 0),
                       (0.37, 0.0015, 0.001, 0)], flat, edge, name="Head"))
    objs.append(lib.cyl(0.0085, 0.03, (0, 0, 0.28), iron, verts=10, r2=0.007))
    for k in range(3):
        v = lib.extrude([(0.006, -0.405), (0.006, -0.29), (0.02, -0.31), (0.03, -0.37), (0.03, -0.405)],
                        0.0025, mat=feather, bevel=0.0)
        v.rotation_euler.z = 2 * math.pi * k / 3 + R90
        objs.append(v)
    for z in (-0.285, -0.41):
        objs.append(lib.cyl(0.0072, 0.012, (0, 0, z), thread, verts=10))
    objs.append(lib.cyl(0.0075, 0.02, (0, 0, -0.425), iron, verts=10, bevel=0.002))
    lib.export("arrow", objs, tex=512)
    show("arrow", (-0.5, -1.0, 0.35))


# ------------------------------------------------------------------ magic staff
def magic_staff():
    lib.reset(9)
    wd = lib.wood("StaffWood", axis="Z", dark=(0.025, 0.012, 0.007), mid=(0.06, 0.03, 0.016),
                  light=(0.12, 0.065, 0.035), grain=8)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    lth = leather("Leather", (0.12, 0.05, 0.08))
    crystal = lib.glow("Crystal", (0.02, 0.35, 1.0), 0.7)
    rnd = random.Random(4)
    pts, tap = [], []
    n = 10
    for i in range(n + 1):
        z = -0.95 + 1.7 * i / n
        wob = 0.0 if i in (0, n) else 0.012
        pts.append((rnd.uniform(-wob, wob), rnd.uniform(-wob, wob), z))
        tap.append(0.8 + 0.5 * i / n)
    objs = [lib.tube(pts, 0.019, wd, taper=tap)]
    # knots
    for z in (-0.55, -0.3, 0.32, 0.52):
        objs.append(lib.ico(0.024, (rnd.uniform(-0.008, 0.008), rnd.uniform(-0.008, 0.008), z), wd,
                            subdiv=2, scale=(1, 1, 1.5), jitter=0.12))
    objs.append(wrap(-0.11, 0.11, 0.023, lth, bands=9))
    for z in (-0.115, 0.115):
        objs.append(lib.cyl(0.026, 0.014, (0, 0, z), gold, verts=16, bevel=0.003))
    objs.append(lib.lathe([(0, -0.99), (0.012, -0.985), (0.024, -0.95), (0.022, -0.93), (0, -0.93)],
                          mat=gold, steps=16))
    # head: gold collar + three prongs cradling the crystal
    top = 0.75
    objs.append(lib.lathe([(0, top - 0.04), (0.028, top - 0.04), (0.034, top - 0.02), (0.03, top),
                           (0.036, top + 0.015), (0.03, top + 0.03), (0, top + 0.03)], mat=gold, steps=24))
    for k in range(3):
        a = 2 * math.pi * k / 3
        c, s = math.cos(a), math.sin(a)
        prong = [(c * r, s * r, z) for r, z in ((0.022, top + 0.02), (0.06, top + 0.07),
                                               (0.075, top + 0.13), (0.045, top + 0.2), (0.025, top + 0.23))]
        objs.append(lib.tube(prong, 0.009, gold, taper=[1.2, 1.0, 0.9, 0.7, 0.35]))
        objs.append(lib.sphere(0.011, prong[2], gold, 10, 5))
    objs.append(lib.ico(0.058, (0, 0, top + 0.125), crystal, subdiv=0, scale=(0.95, 0.95, 1.7),
                        smooth=False))
    for k in range(3):
        a = 2 * math.pi * k / 3 + 1.0
        objs.append(lib.ico(0.012, (0.04 * math.cos(a), 0.04 * math.sin(a), top + 0.05), crystal,
                            subdiv=0, scale=(1, 1, 1.6), smooth=False))
    lib.export("magic_staff", objs, tex=512)
    show("magic_staff", (-0.45, -1.0, 0.3))


# ------------------------------------------------------------------ round shield
def round_shield():
    lib.reset(10)
    wd = lib.wood("ShieldWood", axis="Z", dark=(0.08, 0.035, 0.015), mid=(0.2, 0.09, 0.035),
                  light=(0.38, 0.18, 0.07))
    batten = lib.wood("Batten", axis="X")
    iron = lib.metal("Iron", (0.09, 0.085, 0.08), 0.45)
    steel = lib.metal("Steel", lib.STEEL_C, 0.3)
    gold = lib.metal("Gold", lib.GOLD_C, 0.25)
    lth = leather()
    paint = lib.cloth("Paint", (0.22, 0.015, 0.012), var=0.25, scale=30, rough=0.75)
    R, T = 0.38, 0.03
    objs = []
    n, g = 6, 0.004
    xs = [-R + 2 * R * i / n for i in range(n + 1)]
    for i in range(n):
        x0, x1 = xs[i] + g, xs[i + 1] - g
        samp = [x0 + (x1 - x0) * k / 6 for k in range(7)]
        h = lambda x: math.sqrt(max(1e-6, R * R - min(abs(x), R - 1e-4) ** 2))
        outline = [(x, -h(x)) for x in samp] + [(x, h(x)) for x in reversed(samp)]
        p = lib.extrude(outline, T, mat=wd, bevel=0.004)
        objs.append(p)
    # painted band across the front (a simple heraldic stripe)
    band = [(x, z) for x, z in [(-R, -0.06), (R, -0.06), (R, 0.06), (-R, 0.06)]]
    clipped = []
    for k in range(13):
        x = -0.36 + 0.72 * k / 12
        clipped.append((x, -0.05))
    for k in range(13):
        x = 0.36 - 0.72 * k / 12
        clipped.append((x, 0.05))
    objs.append(lib.extrude(clipped, 0.002, loc=(0, -T / 2 - 0.001, 0), mat=paint, bevel=0.0))
    del band
    # back battens and handle
    for z in (-0.16, 0.16):
        w = 2 * math.sqrt(R * R - z * z) - 0.08
        objs.append(lib.box((w, 0.022, 0.06), (0, T / 2 + 0.011, z), batten, bevel=0.005))
    objs.append(lib.tube([(-0.07, T / 2 + 0.005, 0), (-0.05, T / 2 + 0.045, 0), (0.05, T / 2 + 0.045, 0),
                          (0.07, T / 2 + 0.005, 0)], 0.012, lth))
    # rim (iron channel round the edge)
    objs.append(lib.lathe([(R - 0.022, -0.026), (R + 0.008, -0.027), (R + 0.02, 0),
                           (R + 0.008, 0.027), (R - 0.022, 0.026)], mat=iron, rot=(R90, 0, 0),
                          steps=64, subsurf=0))
    # boss
    objs.append(lib.lathe([(0, 0.085), (0.035, 0.08), (0.065, 0.062), (0.082, 0.035), (0.09, 0.022),
                           (0.11, 0.018), (0.112, 0.004), (0, 0.004)], mat=steel,
                          loc=(0, -T / 2, 0), rot=(R90, 0, 0), steps=32))
    for k in range(8):
        a = 2 * math.pi * k / 8 + math.pi / 8
        objs.append(lib.rivet((0.098 * math.cos(a), -T / 2 - 0.02, 0.098 * math.sin(a)), gold, 0.008, "Y"))
    for k in range(18):
        a = 2 * math.pi * k / 18
        objs.append(lib.rivet((0.335 * math.cos(a), -T / 2 - 0.001, 0.335 * math.sin(a)), iron, 0.011, "Y"))
    lib.export("round_shield", objs, tex=1024)
    show("round_shield", (-0.45, -1.0, 0.3))


ASSETS = {"sword": sword, "dagger": dagger, "battle_axe": battle_axe, "war_hammer": war_hammer,
          "bow": bow, "arrow": arrow, "magic_staff": magic_staff, "round_shield": round_shield}

if __name__ == "__main__":
    names = [a for a in sys.argv[1:] if a in ASSETS] or list(ASSETS)
    for n in names:
        ASSETS[n]()
