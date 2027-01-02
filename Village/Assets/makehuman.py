# Creates people with MakeHuman (the free add-on MPFB for Blender). Every person becomes a .blend file, in which the clothes can be changed
# by hand; after that the file is exported for humans.py.
#   blender -b --python makehuman.py -- create ASSETS FOLDER [names]     ASSETS = where the CC0 asset packs of MakeHuman are unpacked
#   blender -b --python makehuman.py -- export FOLDER OUT [names]        (system assets, dress01, skirts01, shirts01, pants01)
# Rules for own clothes: do not move the body and the skeleton. Every visible mesh of the collection "Person" is exported. It needs uvs, but
# no bones: without vertex groups it moves like the body below it. Own property "bone" = moves only with this bone, "swing" = a skirt.
import glob, os, sys
import bpy
import numpy as np
from mathutils.kdtree import KDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

# From 0 to 1. gender: 1 = man; age: 0.5 = 25 years, 1 = 90 years
PEOPLE = {
    "farmer": (dict(gender=1.0, age=0.76, muscle=0.55, weight=0.58, height=0.5, proportions=0.5),
               ["clothes/toigo_wool_pants", "clothes/wdg_mycenaean_tunic", "clothes/shoes03", "hair/short02", "eyebrows/eyebrow001", "eyes/low-poly"]),
    "maid": (dict(gender=0.0, age=0.52, muscle=0.45, weight=0.52, height=0.45, proportions=0.5, cupsize=0.45, firmness=0.5),
             ["clothes/toigo_fisherman_sweater", "clothes/toigo_long_full_skirt", "clothes/shoes03", "hair/braid01", "eyebrows/eyebrow001", "eyes/low-poly"]),
    "baker": (dict(gender=1.0, age=0.84, muscle=0.62, weight=0.66, height=0.5, proportions=0.45),
              ["clothes/toigo_wool_pants", "clothes/toigo_fisherman_sweater", "clothes/shoes03", "eyebrows/eyebrow001", "eyes/low-poly"]),
    "priest": (dict(gender=1.0, age=0.82, muscle=0.45, weight=0.55, height=0.52, proportions=0.5),
               ["clothes/toigo_fisherman_sweater", "clothes/shoes03", "eyebrows/eyebrow001", "eyes/low-poly"]),
    "agnes": (dict(gender=0.0, age=0.54, muscle=0.48, weight=0.56, height=0.48, proportions=0.6, cupsize=0.64, firmness=0.65),
              ["clothes/shoes03", "eyebrows/eyebrow001", "eyelashes/eyelashes01", "eyes/low-poly"]),
    "baxmann": (dict(gender=1.0, age=0.82, muscle=0.60, weight=0.76, height=0.54, proportions=0.45),
                ["clothes/toigo_wool_pants", "clothes/shoes03", "eyebrows/eyebrow009", "eyes/low-poly"]),
    "blindman": (dict(gender=1.0, age=0.96, muscle=0.36, weight=0.36, height=0.50, proportions=0.5), ["eyebrows/eyebrow009", "eyes/low-poly"]),
    "guard": (dict(gender=1.0, age=0.68, muscle=0.42, weight=0.94, height=0.34, proportions=0.42),
              ["clothes/toigo_wool_pants", "clothes/shoes03", "eyebrows/eyebrow009", "eyes/low-poly"]),
    "merchant": (dict(gender=1.0, age=0.73, muscle=0.55, weight=0.54, height=0.48, proportions=0.55),
                 ["clothes/toigo_wool_pants", "clothes/shoes03", "eyebrows/eyebrow009", "eyes/low-poly"]),
    "elsbeth": (dict(gender=0.0, age=0.50, muscle=0.52, weight=0.48, height=0.54, proportions=0.65, cupsize=0.50, firmness=0.60),
                ["clothes/shoes03", "eyebrows/eyebrow001", "eyelashes/eyelashes01", "eyes/low-poly"]),
    "heinrich": (dict(gender=1.0, age=0.80, muscle=0.76, weight=0.82, height=0.52, proportions=0.42),
                 ["clothes/toigo_wool_pants", "clothes/shoes03", "eyebrows/eyebrow009", "eyes/low-poly"]),
    "farmwife": (dict(gender=0.0, age=0.77, muscle=0.64, weight=0.94, height=0.56, proportions=0.42, cupsize=0.62, firmness=0.45),
                 ["clothes/shoes03", "eyebrows/eyebrow001", "eyelashes/eyelashes01", "eyes/low-poly"]),
    "boy": (dict(gender=1.0, age=0.165, muscle=0.48, weight=0.50, height=0.50, proportions=0.5),
            ["clothes/toigo_wool_pants", "clothes/shoes03", "eyebrows/eyebrow001", "eyes/low-poly"]),
    "innkeeper": (dict(gender=1.0, age=0.74, muscle=0.58, weight=0.92, height=0.52, proportions=0.45),
                  ["clothes/toigo_wool_pants", "clothes/shoes03", "eyebrows/eyebrow009", "eyes/low-poly"]),
    "barmaid": (dict(gender=0.0, age=0.71, muscle=0.80, weight=0.90, height=0.60, proportions=0.42, cupsize=0.50, firmness=0.55),
                ["clothes/shoes03", "eyebrows/eyebrow001", "eyelashes/eyelashes01", "eyes/low-poly"])
}
# Changes of the face: folder/target of MPFB, from 0 to 1. "l-" also changes the right side
FACES = {
    "agnes": {"head/head-oval": 0.35, "head/head-round": 0.25, "cheek/l-cheek-volume-incr": 0.30, "cheek/l-cheek-bones-incr": 0.25,
              "chin/chin-width-decr": 0.15, "chin/chin-prominent-incr": 0.15, "nose/nose-scale-horiz-incr": 0.10, "nose/nose-point-width-incr": 0.20, "nose/nose-hump-incr": 0.12,
              "eyes/l-eye-scale-incr": 0.35, "eyes/l-eye-corner2-up": 0.20, "eyebrows/eyebrows-angle-up": 0.15,
              "mouth/mouth-lowerlip-volume-incr": 0.65, "mouth/mouth-upperlip-volume-incr": 0.60, "mouth/mouth-upperlip-height-incr": 0.25, "mouth/mouth-lowerlip-height-incr": 0.20, "mouth/mouth-scale-horiz-incr": 0.15,
              "mouth/mouth-angles-up": 0.35, "expression/units/caucasian/mouth-corner-puller": 0.45,
              "breast/breast-dist-decr": 0.50, "torso/measure-napetowaist-dist-incr": 0.45},
    "baxmann": {"head/head-square": 0.45, "head/head-rectangular": 0.25, "head/head-fat-incr": 0.25, "chin/chin-width-incr": 0.35, "chin/chin-jaw-drop-incr": 0.20,
                "cheek/l-cheek-bones-incr": 0.30, "cheek/l-cheek-trans-down": 0.20, "nose/nose-scale-horiz-incr": 0.35, "nose/nose-hump-incr": 0.45, "nose/nose-point-width-incr": 0.40,
                "nose/nose-scale-vert-incr": 0.20, "eyebrows/eyebrows-angle-down": 0.55, "eyebrows/eyebrows-trans-down": 0.50, "eyebrows/eyebrows-trans-forward": 0.30,
                "eyes/l-eye-height2-decr": 0.40, "eyes/l-eye-bag-incr": 0.50, "mouth/mouth-angles-down": 0.55, "mouth/mouth-upperlip-volume-decr": 0.30, "mouth/mouth-laugh-lines-in": 0.40,
                "neck/neck-double-incr": 0.25, "neck/neck-scale-horiz-incr": 0.35, "stomach/stomach-pregnant-incr": 0.55, "stomach/stomach-tone-decr": 0.40},
    "blindman": {"head/head-oval": 0.30, "head/head-fat-decr": 0.45, "head/head-scale-vert-incr": 0.20, "cheek/l-cheek-volume-decr": 0.35, "cheek/l-cheek-bones-incr": 0.45,
                 "nose/nose-hump-incr": 0.35, "nose/nose-scale-vert-incr": 0.25, "nose/nose-point-down": 0.25, "chin/chin-prominent-incr": 0.20, "chin/chin-width-decr": 0.15,
                 "mouth/mouth-upperlip-volume-decr": 0.45, "mouth/mouth-lowerlip-volume-decr": 0.35, "mouth/mouth-angles-down": 0.20, "mouth/mouth-laugh-lines-in": 0.20, "neck/neck-scale-horiz-decr": 0.20},
    # round and good-natured, and the eyes always fall shut
    "guard": {"head/head-round": 0.80, "head/head-fat-incr": 0.80, "head/head-scale-horiz-incr": 0.20, "cheek/l-cheek-volume-incr": 0.80, "cheek/l-cheek-trans-down": 0.35, "chin/chin-prominent-decr": 0.40,
              "nose/nose-scale-horiz-incr": 0.40, "nose/nose-point-width-incr": 0.65, "nose/nose-scale-vert-decr": 0.20,
              "expression/units/caucasian/eye-left-closure": 0.44, "expression/units/caucasian/eye-right-closure": 0.32, "eyes/l-eye-bag-incr": 0.55, "eyes/l-eye-corner1-down": 0.25,
              "expression/units/caucasian/eyebrows-left-up": 0.80, "expression/units/caucasian/eyebrows-right-up": 0.45, "eyebrows/eyebrows-angle-up": 0.90, "eyebrows/eyebrows-trans-up": 0.35,
              "mouth/mouth-lowerlip-volume-incr": 0.40, "mouth/mouth-angles-up": 0.25, "neck/neck-double-incr": 0.80, "neck/neck-scale-horiz-incr": 0.45,
              "stomach/stomach-pregnant-incr": 1.0, "stomach/stomach-tone-decr": 0.80, "torso/torso-scale-horiz-incr": 0.35, "torso/torso-scale-depth-incr": 0.35, "hip/hip-scale-horiz-decr": 0.45, "buttocks/buttocks-volume-decr": 0.80},
    # a smile that belongs to the trade
    "merchant": {"head/head-rectangular": 0.35, "head/head-oval": 0.20, "cheek/l-cheek-bones-incr": 0.35, "cheek/l-cheek-volume-incr": 0.25, "cheek/l-cheek-trans-up": 0.25, "chin/chin-prominent-incr": 0.20,
                 "nose/nose-scale-horiz-incr": 0.25, "nose/nose-point-width-incr": 0.45, "nose/nose-hump-incr": 0.20, "nose/nose-scale-vert-incr": 0.15,
                 "expression/units/caucasian/mouth-corner-puller": 0.75, "mouth/mouth-angles-up": 0.35, "mouth/mouth-scale-horiz-incr": 0.25, "mouth/mouth-laugh-lines-in": 0.50, "mouth/mouth-upperlip-volume-decr": 0.25,
                 "expression/units/caucasian/eye-left-slit": 0.30, "expression/units/caucasian/eye-right-slit": 0.30, "eyes/l-eye-bag-incr": 0.35,
                 "expression/units/caucasian/eyebrows-left-up": 0.45, "expression/units/caucasian/eyebrows-right-up": 0.20},
    # calm and serious, only a hint of a smile
    "elsbeth": {"head/head-oval": 0.55, "cheek/l-cheek-bones-incr": 0.35, "cheek/l-cheek-volume-decr": 0.10, "chin/chin-width-decr": 0.10, "chin/chin-prominent-incr": 0.10, "chin/chin-jaw-drop-incr": 0.10,
                "nose/nose-scale-horiz-decr": 0.20, "nose/nose-point-width-decr": 0.15, "nose/nose-scale-vert-incr": 0.10, "eyes/l-eye-scale-incr": 0.35, "eyes/l-eye-corner2-up": 0.25,
                "eyes/l-eye-trans-out": 0.75, "eyebrows/eyebrows-trans-up": 0.50, "mouth/mouth-lowerlip-volume-incr": 0.45, "mouth/mouth-upperlip-volume-incr": 0.35, "mouth/mouth-cupidsbow-incr": 0.25,
                "mouth/mouth-angles-up": 0.30, "expression/units/caucasian/mouth-corner-puller": 0.28, "neck/neck-scale-horiz-decr": 0.15, "torso/measure-napetowaist-dist-incr": 0.25},
    # broad and grim: the brows pulled down and together, the mouth pressed
    "heinrich": {"head/head-square": 0.45, "head/head-fat-incr": 0.30, "head/head-scale-horiz-incr": 0.20, "chin/chin-width-incr": 0.35, "cheek/l-cheek-bones-incr": 0.35, "cheek/l-cheek-volume-incr": 0.20, "cheek/l-cheek-trans-down": 0.25,
                 "nose/nose-scale-horiz-incr": 0.55, "nose/nose-point-width-incr": 0.65, "nose/nose-hump-incr": 0.25, "nose/nose-scale-vert-incr": 0.15, "nose/nose-base-down": 0.15,
                 "expression/units/caucasian/eyebrows-left-down": 0.70, "expression/units/caucasian/eyebrows-right-down": 0.50, "eyebrows/eyebrows-angle-down": 0.15, "eyebrows/eyebrows-trans-down": 0.45, "eyebrows/eyebrows-trans-forward": 0.45,
                 "expression/units/caucasian/eye-left-slit": 0.25, "expression/units/caucasian/eye-right-slit": 0.25, "eyes/l-eye-bag-incr": 0.60, "eyes/l-eye-corner2-down": 0.25,
                 "mouth/mouth-angles-down": 0.70, "expression/units/caucasian/mouth-depression": 0.30, "mouth/mouth-upperlip-volume-decr": 0.35, "mouth/mouth-laugh-lines-in": 0.55,
                 "neck/neck-scale-horiz-incr": 0.50, "neck/neck-double-incr": 0.20, "torso/torso-scale-horiz-incr": 0.20, "stomach/stomach-pregnant-incr": 0.35, "stomach/stomach-tone-decr": 0.30},
    # a full, good-natured face, but in a bad mood: the brows pulled down, the corners of the mouth too
    "farmwife": {"head/head-round": 0.35, "head/head-square": 0.15, "head/head-fat-incr": 0.35, "cheek/l-cheek-volume-incr": 0.40, "cheek/l-cheek-bones-incr": 0.35, "cheek/l-cheek-trans-down": 0.15, "chin/chin-width-incr": 0.15,
                 "nose/nose-scale-horiz-incr": 0.30, "nose/nose-point-width-incr": 0.45, "nose/nose-hump-incr": 0.10,
                 "expression/units/caucasian/eyebrows-left-down": 0.45, "expression/units/caucasian/eyebrows-right-down": 0.20, "eyebrows/eyebrows-angle-down": 0.05,
                 "expression/units/caucasian/eye-left-slit": 0.45, "expression/units/caucasian/eye-right-slit": 0.35, "eyes/l-eye-bag-incr": 0.45, "eyes/l-eye-scale-incr": 0.15,
                 "mouth/mouth-angles-down": 0.55, "expression/units/caucasian/mouth-depression": 0.35, "expression/units/caucasian/mouth-compression": 0.35, "mouth/mouth-laugh-lines-in": 0.45,
                 "neck/neck-double-incr": 0.30, "neck/neck-scale-horiz-incr": 0.25, "torso/torso-scale-horiz-incr": 0.30},
    # bored: the eyes half shut, the brows a little up in the middle
    "boy": {"cheek/l-cheek-volume-incr": 0.20, "nose/nose-point-up": 0.15, "expression/units/caucasian/eye-left-closure": 0.25, "expression/units/caucasian/eye-right-closure": 0.25,
            "eyebrows/eyebrows-angle-up": 0.20, "mouth/mouth-angles-down": 0.30, "mouth/mouth-lowerlip-volume-incr": 0.30},
    # round and friendly: he smiles, one corner of the mouth a little more
    "innkeeper": {"head/head-round": 0.55, "head/head-square": 0.25, "head/head-fat-incr": 0.60, "cheek/l-cheek-volume-incr": 0.65, "cheek/l-cheek-bones-incr": 0.25, "cheek/l-cheek-trans-up": 0.35, "chin/chin-width-incr": 0.25,
                  "nose/nose-scale-horiz-incr": 0.35, "nose/nose-point-width-incr": 0.60, "nose/nose-scale-vert-decr": 0.10,
                  "expression/units/caucasian/mouth-corner-puller": 1.0, "mouth/mouth-angles-up": 0.50, "mouth/mouth-scale-horiz-incr": 0.50, "mouth/mouth-laugh-lines-in": 0.45, "mouth/mouth-upperlip-volume-decr": 0.35,
                  "expression/units/caucasian/eye-left-slit": 0.20, "expression/units/caucasian/eye-right-slit": 0.20, "eyes/l-eye-bag-incr": 0.45, "eyes/l-eye-scale-incr": 0.15, "eyebrows/eyebrows-trans-up": 0.35, "expression/units/caucasian/eyebrows-left-up": 0.30,
                  "neck/neck-double-incr": 0.50, "neck/neck-scale-horiz-incr": 0.45, "stomach/stomach-pregnant-incr": 1.0, "stomach/stomach-tone-decr": 0.60, "torso/torso-scale-horiz-incr": 0.25},
    # nothing disturbs her: a strong chin, one brow a little higher, only a hint of a smile
    "barmaid": {"head/head-square": 0.45, "head/head-rectangular": 0.20, "cheek/l-cheek-bones-incr": 0.45, "cheek/l-cheek-trans-down": 0.20, "chin/chin-width-incr": 0.35, "chin/chin-jaw-drop-incr": 0.15, "chin/chin-prominent-incr": 0.15,
                "nose/nose-scale-horiz-incr": 0.20, "nose/nose-point-width-incr": 0.35, "nose/nose-hump-incr": 0.20, "nose/nose-scale-vert-incr": 0.10,
                "expression/units/caucasian/eyebrows-left-up": 0.40, "expression/units/caucasian/eyebrows-right-down": 0.15, "expression/units/caucasian/eye-left-slit": 0.25, "expression/units/caucasian/eye-right-slit": 0.40, "eyes/l-eye-bag-incr": 0.50, "eyes/l-eye-scale-incr": 0.10,
                "expression/units/caucasian/mouth-corner-puller": 0.22, "mouth/mouth-angles-up": 0.15, "mouth/mouth-laugh-lines-in": 0.50, "expression/units/caucasian/mouth-compression": 0.30,
                "neck/neck-scale-horiz-incr": 0.20, "torso/torso-scale-horiz-incr": 0.35, "stomach/stomach-pregnant-incr": 0.30, "stomach/stomach-tone-decr": 0.50}
}
SKINS = {"farmer": "middleage_caucasian_male", "maid": "young_caucasian_female", "baker": "old_caucasian_male", "priest": "old_caucasian_male", "agnes": "young_caucasian_female", "baxmann": "old_caucasian_male", "blindman": "old_caucasian_male", "guard": "middleage_caucasian_male", "merchant": "old_caucasian_male", "elsbeth": "young_caucasian_female", "heinrich": "old_caucasian_male", "farmwife": "old_caucasian_female", "boy": "young_caucasian_male", "innkeeper": "middleage_caucasian_male", "barmaid": "middleage_caucasian_female"}
KINDS = {"clothes": "Clothes", "hair": "Hair", "eyebrows": "Eyebrows", "eyelashes": "Eyelashes", "eyes": "Eyes"}


def create(name, assets, folder):
    from bl_ext.blender_org.mpfb.services.humanservice import HumanService
    from bl_ext.blender_org.mpfb.services.targetservice import TargetService
    from bl_ext.blender_org.mpfb.services.locationservice import LocationService
    targets = LocationService.get_mpfb_data("targets")
    body, things = PEOPLE[name]
    details = TargetService.get_default_macro_info_dict()
    details.update(body)
    details["race"] = dict(asian=0.0, african=0.0, caucasian=1.0)
    human = HumanService.create_human(macro_detail_dict=details, feet_on_ground=True)
    for target, amount in FACES.get(name, {}).items():
        for one in {target, target.replace("/l-", "/r-")}: TargetService.load_target(human, os.path.join(targets, one + ".target.gz"), weight=amount)
    rig = HumanService.add_builtin_rig(human, "game_engine")
    human.name, rig.name = "skin", "Skeleton"
    HumanService.set_character_skin(glob.glob(os.path.join(assets, "skins", SKINS[name], "*.mhmat"))[0], human, skin_type="MAKESKIN")
    parts = {"skin": human}
    for thing in things:
        kind, asset = thing.split("/")
        parts[asset] = HumanService.add_mhclo_asset(glob.glob(os.path.join(assets, kind, asset, "*.mhclo"))[0], human, asset_type=KINDS[kind], subdiv_levels=0)
        parts[asset].name = asset
    if os.path.exists(os.path.join(os.path.dirname(os.path.abspath(__file__)), name + ".py")): __import__(name).dress(parts, rig, assets)      # baker.py, priest.py, agnes.py, baxmann.py, blindman.py, guard.py, merchant.py, elsbeth.py, heinrich.py, farmwife.py, boy.py, innkeeper.py, barmaid.py
    person = bpy.data.collections.new("Person")
    bpy.context.scene.collection.children.link(person)
    for thing in [t for t in bpy.data.objects if t.type == "MESH"]:
        for old in list(thing.users_collection): old.objects.unlink(thing)
        person.objects.link(thing)
    bpy.ops.file.pack_all()
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(os.path.join(folder, name + ".blend")), compress=True)


def engine(v):
    """Blender: z is up; engine: y is up. Both look towards the viewer."""
    v = np.asarray(v)
    return np.stack([v[..., 0], v[..., 2], -v[..., 1]], axis=-1)


def mesh_of(thing, bones):
    """What Blender shows, as triangles: positions, normals, uvs, bones and their weights"""
    shown = thing.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = shown.to_mesh()
    mesh.calc_loop_triangles()
    place = np.array(thing.matrix_world)
    positions = np.array([v.co for v in mesh.vertices]) @ place[:3, :3].T + place[:3, 3]
    groups = [bones.index(g.name) if g.name in bones else -1 for g in thing.vertex_groups]
    weights = np.zeros((len(positions), len(bones)), "f4")
    for v in mesh.vertices:
        for g in v.groups:
            if g.group < len(groups) and groups[g.group] >= 0: weights[v.index, groups[g.group]] += g.weight
    if "bone" in thing: weights[:] = np.eye(len(bones))[bones.index(thing["bone"])]
    corners = np.array([t.loops for t in mesh.loop_triangles]).reshape(-1)
    vertex = np.array([loop.vertex_index for loop in mesh.loops])[corners]
    normals = np.array([v.normal for v in mesh.vertices])[vertex]       # smooth
    uvs = np.array([uv.uv for uv in mesh.uv_layers.active.data])[corners]
    # corners that are the same become one vertex
    rows, index = np.unique(np.c_[vertex, uvs.round(5)], axis=0, return_inverse=True)
    first = np.zeros(len(rows), int)
    first[index.reshape(-1)] = np.arange(len(corners))
    return dict(positions=engine(positions[vertex[first]]), normals=engine(normals[first]), uvs=uvs[first], weights=weights[vertex[first]], triangles=index.reshape(-1, 3))


def follow(mesh, body):
    """Clothes without bones move like the nearest places of the body"""
    tree = KDTree(len(body["positions"]))
    for i, p in enumerate(body["positions"]): tree.insert(p, i)
    tree.balance()
    for k, p in enumerate(mesh["positions"]):
        near = tree.find_n(p, 8)
        mesh["weights"][k] = sum(body["weights"][i] / (distance + 0.005) for _, i, distance in near)
    mesh["weights"] /= mesh["weights"].sum(axis=1, keepdims=True)


def export(name, folder, out):
    bpy.ops.wm.open_mainfile(filepath=os.path.join(folder, name + ".blend"))
    rig = bpy.data.objects["Skeleton"]
    bones = [bone.name for bone in rig.data.bones]
    place = np.array(rig.matrix_world)
    things = {t.name: t for t in bpy.data.collections["Person"].objects if t.type == "MESH" and not t.hide_render}
    meshes = {part: mesh_of(thing, bones) for part, thing in things.items()}
    data = {"bones": np.array(bones), "parts": np.array(list(things)), "swing": np.array([part for part, thing in things.items() if "swing" in thing]),
            "heads": engine(np.array([b.head_local for b in rig.data.bones]) @ place[:3, :3].T + place[:3, 3]),
            "tails": engine(np.array([b.tail_local for b in rig.data.bones]) @ place[:3, :3].T + place[:3, 3])}
    for part, mesh in meshes.items():
        material = things[part].active_material
        data[f"{part}/color"] = np.array(material.diffuse_color)[:3] if material else np.ones(3)
        if (mesh["weights"].sum(1) < 0.01).any(): follow(mesh, meshes["skin"])
        print("PART", name, part, len(mesh["triangles"]), mesh["positions"].min(0).round(2), mesh["positions"].max(0).round(2))
        for key, value in mesh.items(): data[f"{part}/{key}"] = value
    np.savez_compressed(os.path.join(out, name + ".npz"), **data)


if __name__ == "__main__":
    mode, source, target, *names = sys.argv[sys.argv.index("--") + 1:]
    os.makedirs(target, exist_ok=True)
    for name in names or PEOPLE:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.preferences.addon_enable(module="bl_ext.blender_org.mpfb")
        if mode == "create": create(name, source, target)
        else: export(name, source, target)
