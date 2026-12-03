"""Turn the rendered treasure chest scene into a game-ready GLB model.

Run blender/treasure_chest.py first (it saves blender/out/treasure_chest.blend), then:
    blender -b -P blender/export_chest_model.py
    python blender/export_chest_model.py        (needs `pip install bpy`)

Output: blender/out/treasure_chest.glb
  - nodes: TreasureChest > ChestBody, ChestLid (origin on the hinge), Treasure
  - animation "Open": lid swings open over 30 frames (24 fps)
  - wood grain baked to base color / roughness / normal textures (WebP)
"""
import math
import os
import random

import bpy  # noqa: must come before bmesh when run as a module
import bmesh
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out")
TEX = int(os.environ.get("TEX", "2048"))
random.seed(11)

bpy.ops.wm.open_mainfile(filepath=os.path.join(OUT, "treasure_chest.blend"))
scene = bpy.context.scene
W, D, H = 2.0, 1.3, 1.0
hx, hy = W / 2, D / 2
iy = hy - 0.08 - 0.02
HINGE = Vector((0, hy, H))


def remove(objs):
    for o in list(objs):
        bpy.data.objects.remove(o, do_unlink=True)


# ---------------------------------------------------------------- trim the scene
remove(o for o in scene.objects if o.type in {"LIGHT", "CAMERA"})
remove(o for o in scene.objects if o.name.startswith(("Plane", "CamTarget", "Goblet", "GobletProfile")))
remove(o for o in scene.objects if o.name.startswith("Gem") and o.location.z < 0.7)
coins = [o for o in scene.objects if o.name.startswith("Coin")]
keep = [c for c in coins if c.location.z > 0.7 and abs(c.location.y) < iy]
random.shuffle(keep)
keep = set(keep[:150])
remove(c for c in coins if c not in keep)

# low-poly coin and rivet meshes
bm = bmesh.new()
bmesh.ops.create_cone(bm, cap_ends=True, segments=12, radius1=0.055, radius2=0.055, depth=0.012)
lp_coin = bpy.data.meshes.new("CoinLow")
bm.to_mesh(lp_coin)
bm.free()
lp_coin.materials.append(bpy.data.materials["CoinGold"])
for c in keep:
    c.data = lp_coin
    c.modifiers.clear()

rivet_me = bpy.data.meshes["RivetMesh"]
bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=10, v_segments=5, radius=1.0)
bm.to_mesh(rivet_me)
bm.free()
for p in rivet_me.polygons:
    p.use_smooth = True

# ---------------------------------------------------------------- close the lid, bake modifiers
pivot = bpy.data.objects["LidPivot"]
pivot.rotation_euler.x = 0
bpy.context.view_layer.update()
lid_names = {o.name for o in pivot.children}

dg = bpy.context.evaluated_depsgraph_get()
meshes = [o for o in scene.objects if o.type == "MESH"]
for o in meshes:
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    mw = o.matrix_world.copy()
    o.modifiers.clear()
    o.parent = None
    o.data = me
    o.matrix_world = mw
    # per-plank random value, so the wood still varies after joining
    a = me.attributes.new("rand", "FLOAT", "POINT")
    r = random.random()
    a.data.foreach_set("value", [r] * len(me.vertices))
remove([pivot])


def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    j = bpy.context.view_layer.objects.active
    j.name = name
    j.data.name = name
    return j


treasure_objs = [o for o in scene.objects if o.type == "MESH" and
                 (o.name.startswith(("Coin", "Gem", "GoldHeap")))]
lid_objs = [o for o in scene.objects if o.name in lid_names]
body_objs = [o for o in scene.objects if o.type == "MESH" and o not in treasure_objs and o not in lid_objs]
treasure = join(treasure_objs, "Treasure")
lid = join(lid_objs, "ChestLid")
body = join(body_objs, "ChestBody")
for o in (treasure, lid, body):
    o.data.transform(o.matrix_world)
    o.matrix_world = Matrix.Identity(4)
lid.data.transform(Matrix.Translation(-HINGE))
lid.location = HINGE

# ---------------------------------------------------------------- UV the wood faces
wood = bpy.data.materials["Wood"]


def wood_index(o):
    return [m.name for m in o.data.materials].index("Wood")


bpy.ops.object.select_all(action="DESELECT")
for o in (body, lid):
    if not o.data.uv_layers:
        o.data.uv_layers.new(name="UVMap")
    o.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode="EDIT")
for o in (body, lid):
    bme = bmesh.from_edit_mesh(o.data)
    wi = wood_index(o)
    for f in bme.faces:
        f.select = f.material_index == wi
    bmesh.update_edit_mesh(o.data)
bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, scale_to_bounds=False)
bpy.ops.uv.pack_islands(margin=0.004, rotate=True)
bpy.ops.object.mode_set(mode="OBJECT")

# ---------------------------------------------------------------- bake wood
nt = wood.node_tree
for n in nt.nodes:
    if n.type == "OBJECT_INFO":
        attr = nt.nodes.new("ShaderNodeAttribute")
        attr.attribute_name = "rand"
        for l in list(n.outputs["Random"].links):
            nt.links.new(attr.outputs["Fac"], l.to_socket)


def new_img(name, non_color=False):
    img = bpy.data.images.new(name, TEX, TEX, alpha=False, float_buffer=False)
    if non_color:
        img.colorspace_settings.name = "Non-Color"
    return img


dups = []
for o in (body, lid):
    d = o.copy()
    d.data = o.data.copy()
    scene.collection.objects.link(d)
    bme = bmesh.new()
    bme.from_mesh(d.data)
    wi = wood_index(d)
    bmesh.ops.delete(bme, geom=[f for f in bme.faces if f.material_index != wi], context="FACES")
    bme.to_mesh(d.data)
    bme.free()
    dups.append(d)
bpy.ops.object.select_all(action="DESELECT")
for d in dups:
    d.select_set(True)
bpy.context.view_layer.objects.active = dups[0]

scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = 8
scene.render.bake.margin = 8
img_node = nt.nodes.new("ShaderNodeTexImage")
nt.nodes.active = img_node
baked = {}
for kind, non_color in (("DIFFUSE", False), ("ROUGHNESS", True), ("NORMAL", True)):
    img = new_img(f"wood_{kind.lower()}", non_color)
    img_node.image = img
    kw = {"pass_filter": {"COLOR"}} if kind == "DIFFUSE" else {}
    bpy.ops.object.bake(type=kind, use_clear=True, **kw)
    img.filepath_raw = os.path.join(OUT, f"wood_{kind.lower()}.png")
    img.file_format = "PNG"
    img.save()
    baked[kind] = img
    print("baked", kind)
remove(dups)

# ---------------------------------------------------------------- simple export materials
def simple(name, color, metal, rough, emit=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit:
        b.inputs["Emission Color"].default_value = (*color, 1)
        b.inputs["Emission Strength"].default_value = emit
    return m


wm = bpy.data.materials.new("Wood_Baked")
wm.use_nodes = True
wnt = wm.node_tree
b = wnt.nodes["Principled BSDF"]
t_col = wnt.nodes.new("ShaderNodeTexImage")
t_col.image = baked["DIFFUSE"]
t_rough = wnt.nodes.new("ShaderNodeTexImage")
t_rough.image = baked["ROUGHNESS"]
t_nrm = wnt.nodes.new("ShaderNodeTexImage")
t_nrm.image = baked["NORMAL"]
nmap = wnt.nodes.new("ShaderNodeNormalMap")
wnt.links.new(t_col.outputs["Color"], b.inputs["Base Color"])
wnt.links.new(t_rough.outputs["Color"], b.inputs["Roughness"])
wnt.links.new(t_nrm.outputs["Color"], nmap.inputs["Color"])
wnt.links.new(nmap.outputs["Normal"], b.inputs["Normal"])

swap = {
    "Wood": wm,
    "Iron": simple("Iron", (0.05, 0.048, 0.046), 1.0, 0.45),
    "Gold": simple("Gold", (1.0, 0.66, 0.26), 1.0, 0.25),
    "CoinGold": simple("CoinGold", (1.0, 0.70, 0.30), 1.0, 0.2),
    "Ruby": simple("Ruby", (0.9, 0.02, 0.05), 0.0, 0.05, 0.6),
    "Sapphire": simple("Sapphire", (0.05, 0.2, 1.0), 0.0, 0.05, 0.6),
    "Emerald": simple("Emerald", (0.02, 0.8, 0.2), 0.0, 0.05, 0.6),
    "Amethyst": simple("Amethyst", (0.6, 0.1, 1.0), 0.0, 0.05, 0.6),
}
for o in (body, lid, treasure):
    for i, m in enumerate(o.data.materials):
        if m and m.name in swap:
            o.data.materials[i] = swap[m.name]
    o.data.attributes.remove(o.data.attributes["rand"])

# ---------------------------------------------------------------- hierarchy + animation
root = bpy.data.objects.new("TreasureChest", None)
scene.collection.objects.link(root)
for o in (body, lid, treasure):
    o.parent = root

scene.render.fps = 24
lid.rotation_euler = (0, 0, 0)
lid.keyframe_insert("rotation_euler", index=0, frame=1)
lid.rotation_euler.x = math.radians(-102)
lid.keyframe_insert("rotation_euler", index=0, frame=30)
lid.animation_data.action.name = "Open"
lid.rotation_euler.x = 0
scene.frame_set(1)

tris = sum(len(p.vertices) - 2 for o in (body, lid, treasure) for p in o.data.polygons)
print("triangles:", tris)

bpy.ops.object.select_all(action="DESELECT")
for o in (root, body, lid, treasure):
    o.select_set(True)
glb = os.path.join(OUT, "treasure_chest.glb")
bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", use_selection=True,
                          export_image_format="WEBP", export_animations=True,
                          export_yup=True)
print("Saved", glb, os.path.getsize(glb) // 1024, "KB")
