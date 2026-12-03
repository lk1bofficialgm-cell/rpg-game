# Export Embervale's characters and props for the Unity project (unity/Embervale).
# Run: /home/user/.bpyenv/bin/python blender/unity_export.py [knight|monsters|props|trees|all]
#
# - knight: the 10 hand-made clips (Idle, Walk, Run, Roll, Combo, Charge, Block, Spin, Kneel, WarCry)
# - monsters: the rigged monsters had no motion, so this authors Idle, Walk, Attack, Hit and Death for each
# - props: the Blender prop pack, as FBX
# - trees: procedural dead oaks and dark pines
import bpy, bmesh, math, os, sys, random
from mathutils import Matrix, Vector, Quaternion, Euler

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'unity', 'Embervale', 'Assets', 'Embervale', 'Resources', 'Models')
KNIGHT_SRC = os.environ.get('KNIGHT_SRC', '')  # uncompressed knight GLB (the web copy is meshopt-packed)
FPS = 24


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS


def drop_junk():
    for o in list(bpy.data.objects):
        if o.type == 'MESH' and o.name.lower().startswith('icosphere'):
            bpy.data.objects.remove(o, do_unlink=True)


def export_fbx(path, anim=True):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=False, object_types={'ARMATURE', 'MESH'},
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        use_mesh_modifiers=True, mesh_smooth_type='FACE', add_leaf_bones=False,
        primary_bone_axis='Y', secondary_bone_axis='X',
        bake_anim=anim, bake_anim_use_all_actions=anim, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        path_mode='COPY', embed_textures=True)
    print('wrote', path, os.path.getsize(path) // 1024, 'KB')


# ---------------------------------------------------------------- knight
def knight():
    reset()
    bpy.ops.import_scene.gltf(filepath=KNIGHT_SRC)
    drop_junk()
    arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
    if arm.animation_data:
        arm.animation_data.action = None
        for t in list(arm.animation_data.nla_tracks):
            arm.animation_data.nla_tracks.remove(t)
    export_fbx(os.path.join(OUT, 'Knight.fbx'))


# ---------------------------------------------------------------- monsters
# World axes in Blender after the glTF import: +X is the creature's left, -Y its front, +Z up.
def rx(d): return Matrix.Rotation(math.radians(d), 3, 'X')
def ry(d): return Matrix.Rotation(math.radians(d), 3, 'Y')
def rz(d): return Matrix.Rotation(math.radians(d), 3, 'Z')
I3 = Matrix.Identity(3)


class Rig:
    def __init__(self, arm):
        self.arm = arm
        self.A = arm.matrix_world.to_3x3().normalized()
        self.Ainv = self.A.inverted()
        self.Wfull_inv = arm.matrix_world.inverted().to_3x3()  # includes the 0.01 scale
        self.names = {b.name for b in arm.pose.bones}

    def rot(self, bone, R):
        pb = self.arm.pose.bones[bone]
        M = pb.bone.matrix_local.to_3x3().normalized()
        q = (M.inverted() @ self.Ainv @ R @ self.A @ M).to_quaternion()
        pb.rotation_mode = 'QUATERNION'
        pb.rotation_quaternion = q

    def move(self, bone, world_delta):
        pb = self.arm.pose.bones[bone]
        M = pb.bone.matrix_local.to_3x3().normalized()
        pb.location = M.inverted() @ (self.Wfull_inv @ Vector(world_delta))

    def clear(self):
        for pb in self.arm.pose.bones:
            pb.rotation_mode = 'QUATERNION'
            pb.rotation_quaternion = Quaternion()
            pb.location = Vector()

    def key(self, frame):
        for pb in self.arm.pose.bones:
            pb.keyframe_insert('rotation_quaternion', frame=frame)
            pb.keyframe_insert('location', frame=frame)


def ease(t): return t * t * (3 - 2 * t)


def seg(t, a, b):
    """0 before a, 1 after b, smooth between"""
    if t <= a: return 0.0
    if t >= b: return 1.0
    return ease((t - a) / (b - a))


def pose(rig, p):
    """p: dict of pose values in degrees; the base stance is arms down, slight crouch"""
    g = p.get
    hunch = g('hunch', 8)
    rig.clear()
    rig.rot('Spine', rx(hunch * 0.5 + g('lean', 0)) @ rz(g('twist', 0)))
    rig.rot('Spine01', rx(hunch * 0.3 + g('lean', 0) * 0.5) @ rz(g('twist', 0) * 0.6))
    rig.rot('Spine02', rx(g('breath', 0)))
    rig.rot('neck', rx(g('nod', 0) - hunch * 0.3))
    rig.rot('Head', rx(g('head', 0)) @ rz(g('look', 0)))
    # arms: down by ~68 deg from the T-pose, swing forward/back with 'swingL/R', raise with 'raiseL/R'
    rig.rot('LeftShoulder', ry(g('shrugL', 0)))
    rig.rot('RightShoulder', ry(-g('shrugR', 0)))
    rig.rot('LeftArm', rx(-g('swingL', 0)) @ ry(68 - g('raiseL', 0)) @ rz(-g('outL', 0)))
    rig.rot('RightArm', rx(-g('swingR', 0)) @ ry(-68 + g('raiseR', 0)) @ rz(g('outR', 0)))
    rig.rot('LeftForeArm', rz(-(22 + g('elbowL', 0))))
    rig.rot('RightForeArm', rz(22 + g('elbowR', 0)))
    rig.rot('LeftHand', rx(g('wristL', 0)))
    rig.rot('RightHand', rx(g('wristR', 0)))
    # legs: 'legL' > 0 swings the leg forward; 'kneeL' bends the knee
    rig.rot('LeftUpLeg', rx(-g('legL', 0) - 6) @ ry(g('spreadL', 0)))
    rig.rot('RightUpLeg', rx(-g('legR', 0) - 6) @ ry(-g('spreadR', 0)))
    rig.rot('LeftLeg', rx(g('kneeL', 0) + 10))
    rig.rot('RightLeg', rx(g('kneeR', 0) + 10))
    rig.rot('LeftFoot', rx(-g('kneeL', 0) * 0.4 + g('footL', 0)))
    rig.rot('RightFoot', rx(-g('kneeR', 0) * 0.4 + g('footR', 0)))
    if 'hipsRot' in p: rig.rot('Hips', p['hipsRot'])
    rig.move('Hips', (0, g('hipsY', 0), g('hipsZ', -0.03)))


def make_action(rig, name, frames, fn, step=2):
    act = bpy.data.actions.new(name)
    rig.arm.animation_data.action = act
    for f in list(range(0, frames, step)) + [frames]:
        pose(rig, fn(f / frames))
        rig.key(f)
    act.use_fake_user = True
    return act


def monster_actions(rig, style):
    wild = style.get('wild', 1.0)
    hunch = style.get('hunch', 8)

    def idle(t):
        s = math.sin(t * 2 * math.pi)
        return dict(hunch=hunch, breath=2.5 * s, nod=1.5 * s, swingL=3 * s, swingR=-3 * s, elbowL=4 + 4 * s, elbowR=4 - 4 * s,
                    hipsZ=-0.03 - 0.008 * (1 - s), look=4 * math.sin(t * 2 * math.pi + 1))

    def walk(t):
        s = math.sin(t * 2 * math.pi); c = math.cos(t * 2 * math.pi)
        return dict(hunch=hunch + 4, legL=26 * s, legR=-26 * s, kneeL=max(0, -c) * 40 + 6, kneeR=max(0, c) * 40 + 6,
                    footL=8 * s, footR=-8 * s, swingL=-22 * s * wild, swingR=22 * s * wild, elbowL=12, elbowR=12,
                    twist=6 * s, hipsZ=-0.04 - 0.03 * abs(c), breath=2)

    def attack(t):
        up = seg(t, 0.0, 0.42) * (1 - seg(t, 0.46, 0.56))        # wind-up: the telegraph
        hit = seg(t, 0.46, 0.56) * (1 - seg(t, 0.72, 1.0))       # the blow
        return dict(hunch=hunch, lean=-14 * up + 26 * hit, twist=-28 * up + 22 * hit,
                    raiseR=150 * up + 40 * hit, swingR=40 * up + 70 * hit, elbowR=40 * up + 5 * hit, wristR=-30 * up + 30 * hit,
                    raiseL=30 * up, swingL=-20 * up + 30 * hit, elbowL=30, shrugR=12 * up,
                    legL=18 * hit, kneeL=20 * hit + 6, legR=-12 * hit, kneeR=10, head=-10 * up + 12 * hit,
                    hipsZ=-0.03 - 0.06 * hit, hipsY=-0.10 * hit)

    def hit(t):
        k = math.sin(min(1, t * 1.4) * math.pi)
        return dict(hunch=hunch, lean=-18 * k, head=-22 * k, raiseL=25 * k, raiseR=25 * k, swingL=-20 * k, swingR=-20 * k,
                    elbowL=35 * k, elbowR=35 * k, legL=-8 * k, kneeR=15 * k, hipsY=0.06 * k)

    def death(t):
        a = seg(t, 0.0, 0.25); b = seg(t, 0.2, 0.75)
        return dict(hunch=hunch, lean=-10 * a, head=-30 * a + 10 * b, raiseL=40 * a, raiseR=40 * a, swingL=-30 * a, swingR=-30 * a,
                    elbowL=30, elbowR=30, kneeL=60 * b, kneeR=45 * b, legL=30 * b, legR=20 * b,
                    hipsRot=rx(-82 * b) @ rz(12 * b), hipsZ=-0.03 - style['hipH'] * 0.82 * b, hipsY=0.25 * b)

    make_action(rig, 'Idle', 48, idle)
    make_action(rig, 'Walk', 24, walk, step=1)
    make_action(rig, 'Attack', 30, attack, step=1)
    make_action(rig, 'Hit', 9, hit, step=1)
    make_action(rig, 'Death', 34, death, step=1)
    if not style.get('boss'): return

    # the Warden's extra moves
    def slam(t):  # both fists overhead, then down into the ground (hit at 0.58)
        up = seg(t, 0.0, 0.45) * (1 - seg(t, 0.5, 0.6))
        dn = seg(t, 0.5, 0.6) * (1 - seg(t, 0.8, 1.0))
        return dict(hunch=hunch, lean=-16 * up + 38 * dn, raiseL=150 * up + 60 * dn, raiseR=150 * up + 60 * dn,
                    swingL=30 * up + 75 * dn, swingR=30 * up + 75 * dn, elbowL=50 * up, elbowR=50 * up, head=-15 * up + 20 * dn,
                    kneeL=10 + 35 * dn, kneeR=10 + 35 * dn, legL=8 * dn, legR=8 * dn, hipsZ=-0.03 - 0.18 * dn, hipsY=-0.15 * dn)

    def sweep(t):  # wide backhand from behind to the front (hit at 0.55)
        back = seg(t, 0.0, 0.42) * (1 - seg(t, 0.47, 0.6))
        fwd = seg(t, 0.47, 0.6) * (1 - seg(t, 0.78, 1.0))
        return dict(hunch=hunch, twist=-42 * back + 48 * fwd, raiseR=62 * (back + fwd), outR=-55 * back + 85 * fwd,
                    elbowR=25 * back, raiseL=25 * back, swingL=-25 * fwd, lean=6 * fwd,
                    legL=15 * fwd, kneeL=18 * fwd + 6, legR=-10 * fwd, hipsY=-0.08 * fwd)

    def roar(t):
        k = seg(t, 0.0, 0.25) * (1 - seg(t, 0.8, 1.0))
        shake = math.sin(t * 60) * 2 * k
        return dict(hunch=hunch, lean=-18 * k, head=-28 * k + shake, nod=-10 * k, raiseL=70 * k, raiseR=70 * k,
                    outL=-25 * k, outR=-25 * k, elbowL=30 * k, elbowR=30 * k, spreadL=8 * k, spreadR=8 * k, breath=6 * k)

    make_action(rig, 'Slam', 36, slam, step=1)
    make_action(rig, 'Sweep', 30, sweep, step=1)
    make_action(rig, 'Roar', 48, roar, step=1)


MONSTERS = {
    # name: style
    'skeleton': dict(hunch=10, wild=1.0),
    'ghoul': dict(hunch=22, wild=1.3),
    'orc': dict(hunch=12, wild=0.9),
    'cultist': dict(hunch=6, wild=0.7),
    'imp': dict(hunch=16, wild=1.4),
    'boss': dict(hunch=14, wild=0.8, boss=True),
}


def monsters(only=None):
    for name, style in MONSTERS.items():
        if only and name != only: continue
        reset()
        bpy.ops.import_scene.gltf(filepath=os.path.join(ROOT, 'public', 'models', 'ai', f'{name}.glb'))
        drop_junk()
        for a in list(bpy.data.actions): bpy.data.actions.remove(a)
        arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
        if not arm.animation_data: arm.animation_data_create()
        for t in list(arm.animation_data.nla_tracks): arm.animation_data.nla_tracks.remove(t)
        rig = Rig(arm)
        style = dict(style)
        style['hipH'] = (arm.matrix_world @ arm.data.bones['Hips'].head_local).z
        monster_actions(rig, style)
        arm.animation_data.action = bpy.data.actions['Idle']
        export_fbx(os.path.join(OUT, f'{name.capitalize()}.fbx'))


# ---------------------------------------------------------------- props
PROPS = ['anvil', 'banner_tattered', 'barrel', 'bench', 'bone_pile', 'broken_cart', 'campfire', 'candle_cluster', 'coin_pouch',
         'crate', 'dungeon_door', 'grave_marker', 'iron_brazier', 'lantern', 'rock', 'rock_small', 'ruined_arch', 'signpost',
         'stone_pillar', 'table', 'treasure_chest', 'weapon_rack', 'sword', 'health_potion']


def props():
    src = os.path.join(ROOT, 'public', 'models', 'blender')
    for name in PROPS:
        p = os.path.join(src, f'{name}.glb')
        if not os.path.exists(p):
            print('missing', name); continue
        reset()
        bpy.ops.import_scene.gltf(filepath=p)
        has_anim = len(bpy.data.actions) > 0
        export_fbx(os.path.join(OUT, 'Props', f'{name}.fbx'), anim=has_anim)


# ---------------------------------------------------------------- trees
def tube(bm, a, b, ra, rb, sides, uv_v0):
    """a tapered tube from a to b, with UVs that wrap the bark"""
    d = (b - a); L = d.length; d.normalize()
    up = Vector((0, 0, 1)) if abs(d.z) < 0.95 else Vector((1, 0, 0))
    x = d.cross(up).normalized(); y = d.cross(x).normalized()
    uvl = bm.loops.layers.uv.verify()
    ring_a, ring_b = [], []
    for i in range(sides):
        t = i / sides * 2 * math.pi
        o = x * math.cos(t) + y * math.sin(t)
        ring_a.append(bm.verts.new(a + o * ra)); ring_b.append(bm.verts.new(b + o * rb))
    for i in range(sides):
        j = (i + 1) % sides
        f = bm.faces.new((ring_a[i], ring_a[j], ring_b[j], ring_b[i]))
        u0, u1 = i / sides, (i + 1) / sides
        v0, v1 = uv_v0, uv_v0 + L / (2 * math.pi * max(ra, 0.05)) * 0.5
        for loop, uv in zip(f.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
            loop[uvl].uv = uv


def dead_oak(seed):
    rnd = random.Random(seed)
    bm = bmesh.new()

    def branch(p, d, r, length, depth):
        segs = 4 if depth == 0 else 3
        for s in range(segs):
            q = p + d * (length / segs)
            d = (d + Vector((rnd.uniform(-.35, .35), rnd.uniform(-.35, .35), rnd.uniform(-.1, .25)))).normalized()
            r2 = r * (0.78 if s < segs - 1 else 0.7)
            tube(bm, p, q, r, r2, 7 if depth == 0 else 5, 0)
            p, r = q, r2
        if depth < 3:
            for _ in range(rnd.randint(2, 3)):
                nd = (d + Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.2, 0.6)))).normalized()
                branch(p, nd, r * 0.72, length * rnd.uniform(0.55, 0.75), depth + 1)

    h = rnd.uniform(3.2, 4.6)
    branch(Vector((0, 0, -0.3)), Vector((rnd.uniform(-.1, .1), rnd.uniform(-.1, .1), 1)).normalized(), rnd.uniform(0.32, 0.42), h, 0)
    # roots
    for i in range(5):
        t = i / 5 * 2 * math.pi + rnd.random()
        tube(bm, Vector((0, 0, 0.5)), Vector((math.cos(t) * 1.1, math.sin(t) * 1.1, -0.25)), 0.22, 0.05, 5, 0)
    return bm


def pine(seed):
    rnd = random.Random(seed)
    bm = bmesh.new()
    h = rnd.uniform(7, 10)
    tube(bm, Vector((0, 0, -0.3)), Vector((0, 0, h)), 0.28, 0.04, 7, 0)
    uvl = bm.loops.layers.uv.verify()
    tiers = rnd.randint(6, 8)
    for i in range(tiers):
        z0 = 1.6 + i * (h - 2.2) / tiers
        rad = (1 - i / tiers) * rnd.uniform(2.1, 2.6) + 0.35
        sides = 9
        ring = []
        for k in range(sides):
            t = k / sides * 2 * math.pi + rnd.uniform(-.15, .15)
            rr = rad * rnd.uniform(0.8, 1.15)
            ring.append(bm.verts.new(Vector((math.cos(t) * rr, math.sin(t) * rr, z0 + rnd.uniform(-.25, .1)))))
        tip = bm.verts.new(Vector((0, 0, z0 + (h - 2.2) / tiers * 2.1)))
        for k in range(sides):
            f = bm.faces.new((ring[k], ring[(k + 1) % sides], tip))
            for loop, uv in zip(f.loops, ((0.75, 0.0), (0.98, 0.0), (0.87, 1.0))):  # needles sit at the right edge of the atlas
                loop[uvl].uv = uv
        bot = bm.verts.new(Vector((0, 0, z0 + 0.25)))
        for k in range(sides):
            f = bm.faces.new((ring[(k + 1) % sides], ring[k], bot))
            for loop, uv in zip(f.loops, ((0.75, 0.0), (0.98, 0.0), (0.87, 0.3))):
                loop[uvl].uv = uv
    return bm


def trees():
    for kind, fn, n in (('DeadOak', dead_oak, 4), ('Pine', pine, 3)):
        for i in range(n):
            reset()
            bm = fn(100 + i * 7)
            # bark sits in the left 70% of the atlas
            uvl = bm.loops.layers.uv.verify()
            if kind == 'DeadOak':
                for f in bm.faces:
                    for l in f.loops: l[uvl].uv = (l[uvl].uv[0] * 0.7, l[uvl].uv[1])
            else:
                for f in bm.faces:
                    for l in f.loops:
                        if l[uvl].uv[0] < 0.74: l[uvl].uv = (l[uvl].uv[0] * 0.7, l[uvl].uv[1])
            me = bpy.data.meshes.new(f'{kind}{i}')
            bm.normal_update(); bm.to_mesh(me); bm.free()
            for p in me.polygons: p.use_smooth = True
            ob = bpy.data.objects.new(f'{kind}{i}', me)
            bpy.context.scene.collection.objects.link(ob)
            mat = bpy.data.materials.new('TreeAtlas'); me.materials.append(mat)
            export_fbx(os.path.join(OUT, 'Trees', f'{kind}{i}.fbx'), anim=False)


if __name__ == '__main__':
    what = sys.argv[1] if len(sys.argv) > 1 else 'all'
    if what in ('knight', 'all'): knight()
    if what in ('monsters', 'all'): monsters(sys.argv[2] if len(sys.argv) > 2 else None)
    if what in ('props', 'all'): props()
    if what in ('trees', 'all'): trees()
