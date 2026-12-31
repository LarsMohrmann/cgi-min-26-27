# Puts a person together out of the free packs of Quaternius (CC0, https://quaternius.com) and writes one .glb file:
# clothes, head and hands, hair, and the animations that are needed. All packs use the same skeleton, only with
# slightly different proportions.
#   python people.py FOLDER        FOLDER = where the packs are unpacked:
#   Universal Base Characters, Modular Character Outfits - Fantasy, Universal Animation Library (all "Standard")
import io, json, os, struct, sys
import numpy as np
from PIL import Image

TEXTURE_SIZE = 1024
# The bodies of the packs are those of heroes: less muscles, narrower shoulders. How thick the parts of the body are (1 = as in the pack);
# "shoulder" = how far the arms are from the middle
MAN = {"upperarm": 0.82, "lowerarm": 0.88, "hand": 0.94, "clavicle": 0.90, "spine_03": 0.88, "spine_02": 0.95, "neck": 0.84, "thigh": 0.90, "shoulder": 0.88, "Head": 0.97}
WOMAN = {"upperarm": 0.95, "spine_03": 0.94, "spine_02": 1.04, "thigh": 0.95, "calf": 0.95, "shoulder": 0.97, "Head": 0.95}
HANDS = ("lowerarm", "hand", "index", "middle", "pinky", "ring", "thumb")
SLEEVE = 0.47           # from here to the hand one sees the arm (meters from the middle, arms stretched out)
ANIMATIONS = ["Idle_Loop", "Idle_Talking_Loop", "Walk_Loop"]
# The animations were made for heroes: legs wide apart, fists, bent forward. Farmers stand more like in the rest pose. 1 = as in the pack
FINGERS = {"index": 0.45, "middle": 0.45, "ring": 0.45, "pinky": 0.45, "thumb": 0.6}
STANDING = {"spine": 0.2, "thigh": 0.35, "calf": 0.35, "foot": 0.35, **FINGERS}
RELAXED = {"Idle_Loop": STANDING, "Idle_Talking_Loop": STANDING, "Walk_Loop": {"spine": 0.3, **FINGERS}}

TYPES = {5121: "u1", 5123: "<u2", 5125: "<u4", 5126: "<f4"}
SIZES = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class Pack:
    """All files below a folder by their names; the old versions of the models are left out."""
    def __init__(self, folder):
        self.files, self.images = {}, []
        for path, _, names in os.walk(folder):
            if "Legacy" in path or "Modular Parts" in path or "Origin at 0" in path: continue
            for name in names:
                full = os.path.join(path, name).replace("\\", "/")
                if name.endswith(".png"): self.images.append(full)
                else: self.files[name] = full

    def image(self, name, tint=(1, 1, 1)):
        """name: with a part of the folder, because normal maps for Unreal are upside down"""
        pixels = Image.open(next(path for path in self.images if path.endswith(name))).convert("RGB")
        pixels = pixels.resize((min(pixels.width, TEXTURE_SIZE),) * 2, Image.LANCZOS)
        return Image.fromarray(np.uint8(np.clip(np.asarray(pixels) * np.array(tint), 0, 255)))


class Model:
    """Reads a .gltf or .glb file."""
    def __init__(self, path):
        data = open(path, "rb").read()
        if data[:4] == b"glTF":
            size = struct.unpack("<I", data[12:16])[0]
            self.json, self.bytes = json.loads(data[20:20 + size]), data[20 + size + 8:]
        else:
            self.json = json.loads(data)
            self.bytes = open(os.path.join(os.path.dirname(path), self.json["buffers"][0]["uri"]), "rb").read()
        skin = self.json["skins"][0]
        self.bones = [self.json["nodes"][j] for j in skin["joints"]]
        self.names = [bone["name"] for bone in self.bones]
        self.inverse = self.read(skin["inverseBindMatrices"]).reshape(-1, 4, 4)     # row vectors

    def read(self, index):
        accessor = self.json["accessors"][index]
        view = self.json["bufferViews"][accessor["bufferView"]]
        kind, size, count = TYPES[accessor["componentType"]], SIZES[accessor["type"]], accessor["count"]
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        return np.frombuffer(self.bytes, kind, count * size, start).reshape(count, size)

    def parts(self):
        """name of the material, positions, normals, uvs, joints, weights, triangles"""
        for mesh in self.json["meshes"]:
            for p in mesh["primitives"]:
                a = p["attributes"]
                weights = self.read(a["WEIGHTS_0"]).astype("f4")
                yield (self.json["materials"][p["material"]]["name"], self.read(a["POSITION"]), self.read(a["NORMAL"]), self.read(a["TEXCOORD_0"]),
                       self.read(a["JOINTS_0"]), weights / weights.sum(axis=1, keepdims=True), self.read(p["indices"]).reshape(-1, 3))


def keep(triangles, positions, joints, weights, names, wanted):
    """Only the triangles that follow the wanted bones, and what one sees in the collar: the rest is hidden below the clothes."""
    allowed = np.array([any(name.startswith(w) for w in wanted) for name in names])
    is_visible = (allowed[joints] * weights).sum(axis=1) > 0.3
    neck = positions[is_visible & (np.abs(positions[:, 0]) < 0.1), 1].min()
    is_visible &= (np.abs(positions[:, 0]) < 0.2) | (np.abs(positions[:, 0]) > SLEEVE)
    is_visible |= (positions[:, 1] > neck - 0.09) & (np.abs(positions[:, 0]) < 0.075)
    return triangles[is_visible[triangles].any(axis=1)]


def mix(a, b, amount):
    """between two rotations (quaternions)"""
    b = np.where((a * b).sum(-1, keepdims=True) < 0, -b, b)
    result = a + (b - a) * amount
    return result / np.linalg.norm(result, axis=-1, keepdims=True)


def turn(q, v):
    return v + 2 * np.cross(q[..., :3], np.cross(q[..., :3], v) + q[..., 3:] * v)


def multiply(a, b):
    return np.concatenate([a[..., 3:] * b[..., :3] + b[..., 3:] * a[..., :3] + np.cross(a[..., :3], b[..., :3]), a[..., 3:] * b[..., 3:] - (a[..., :3] * b[..., :3]).sum(-1, keepdims=True)], axis=-1)


def reshape(clothes, body):
    """Changes the skeleton; returns for every bone the matrix that moves the vertices there from the old shape to the new one"""
    def part_of(name): return next((value for start, value in body.items() if name.startswith(start)), 1)
    old, new = np.linalg.inv(clothes.inverse), np.zeros_like(clothes.inverse)
    joints = clothes.json["skins"][0]["joints"]
    parents = {joints.index(c): i for i, bone in enumerate(clothes.bones) for c in bone.get("children", [])}
    def place(i):
        if new[i].any(): return new[i]
        if i not in parents:
            new[i] = old[i]
            return new[i]
        local = old[i] @ np.linalg.inv(old[parents[i]])
        if clothes.names[i].startswith(("clavicle", "upperarm")): local[3, :3] *= body.get("shoulder", 1)
        clothes.bones[i]["translation"] = local[3, :3].tolist()
        new[i] = local @ place(parents[i])
        return new[i]
    changes = []
    for i, name in enumerate(clothes.names):
        thick = part_of(name)
        # bones lie along their y axis; a head becomes smaller as a whole
        size = np.diag([thick, thick if name == "Head" else 1, thick, 1])
        changes.append(clothes.inverse[i] @ size @ place(i))
    clothes.inverse = np.linalg.inv(new)
    clothes.inverse[:, :, 3] = (0, 0, 0, 1)     # exactly, glTF insists on it
    return np.array(changes)


def lowest_foot(rotations, hips):
    """Height of the lower ankle above the ground, for every key of an animation"""
    heights = []
    for side in "lr":
        position, rotation = hips, rotations["pelvis"][0]
        for bone in ("thigh_", "calf_", "foot_"):
            turned, offset = rotations[bone + side]
            position, rotation = position + turn(rotation, offset), multiply(rotation, turned)
        heights.append(position[:, 2])          # the hips are measured in coordinates in which z is up
    return np.min(heights, axis=0)


def tuck_in(positions, normals, cloth):
    """Below the clothes the body is a little thinner, otherwise the skin looks out of the cloth when it bends."""
    distance = np.concatenate([np.sqrt(((part[:, None] - cloth[None]) ** 2).sum(axis=2).min(axis=1)) for part in np.array_split(positions, 40)])
    return positions - normals * 0.02 * np.clip((0.05 - distance) / 0.02, 0, 1)[:, None]


class Writer:
    def __init__(self):
        self.bytes = b""
        self.json = {"asset": {"version": "2.0", "generator": "people.py", "copyright": "CC0, models and animations by Quaternius"},
                     "bufferViews": [], "accessors": [], "images": [], "textures": [], "materials": [], "nodes": [], "animations": []}

    def add(self, name, value):
        self.json[name].append(value)
        return len(self.json[name]) - 1

    def view(self, data):
        self.bytes += b"\0" * (-len(self.bytes) % 4)
        view = {"buffer": 0, "byteOffset": len(self.bytes), "byteLength": len(data)}
        self.bytes += data
        return self.add("bufferViews", view)

    def data(self, array, kind, dtype):
        array = np.ascontiguousarray(array, dtype)
        accessor = {"bufferView": self.view(array.tobytes()), "componentType": {v: k for k, v in TYPES.items()}[dtype], "count": len(array), "type": kind}
        if kind in ("VEC3", "SCALAR"): accessor["min"], accessor["max"] = np.atleast_1d(array.min(0)).tolist(), np.atleast_1d(array.max(0)).tolist()
        return self.add("accessors", accessor)

    def texture(self, image):
        stream = io.BytesIO()
        image.save(stream, "JPEG", quality=90)
        return {"index": self.add("textures", {"source": self.add("images", {"mimeType": "image/jpeg", "bufferView": self.view(stream.getvalue())})})}

    def save(self, path):
        self.json["buffers"] = [{"byteLength": len(self.bytes)}]
        text = json.dumps({k: v for k, v in self.json.items() if v}).encode()
        text += b" " * (-len(text) % 4)
        self.bytes += b"\0" * (-len(self.bytes) % 4)
        with open(path, "wb") as f:
            f.write(b"glTF" + struct.pack("<II", 2, 28 + len(text) + len(self.bytes)))
            f.write(struct.pack("<I", len(text)) + b"JSON" + text + struct.pack("<I", len(self.bytes)) + b"BIN\0" + self.bytes)


def create(pack, path, outfit, base, hairs, textures, visible, body_shape):
    """textures: for every material of the packs the images of color, normal and roughness"""
    clothes, body = Model(pack.files[outfit]), Model(pack.files[base])
    models = [(clothes, None), (body, visible)] + [(Model(pack.files[hair]), None) for hair in hairs]
    groups = {}
    for model, wanted in models:
        assert model.names == clothes.names
        # from the proportions of this model to those of the clothes
        if wanted: cloth = np.concatenate([part[0] for parts in groups.values() for part in parts])
        change = model.inverse @ np.linalg.inv(clothes.inverse)
        for material, positions, normals, uvs, joints, weights, triangles in model.parts():
            is_skin = wanted is not None and material != "MI_Eyes" and not material.startswith("MI_Hair")
            if is_skin: triangles = keep(triangles, positions, joints, weights, model.names, wanted)
            matrices = np.einsum("vi,vijk->vjk", weights, change[joints])
            positions = np.einsum("vj,vjk->vk", np.c_[positions, np.ones(len(positions))], matrices)[:, :3]
            normals = np.einsum("vj,vjk->vk", normals, matrices[:, :3, :3])
            normals /= np.linalg.norm(normals, axis=1, keepdims=True)
            if is_skin: positions = tuck_in(positions, normals, cloth)
            used, renumbered = np.unique(triangles, return_inverse=True)
            groups.setdefault(material, []).append((positions[used], normals[used], uvs[used], joints[used], weights[used], renumbered.reshape(-1, 3)))

    # all parts together, so they still fit to each other
    changes = reshape(clothes, body_shape)
    for parts in groups.values():
        for i, (positions, normals, uvs, joints, weights, triangles) in enumerate(parts):
            matrices = np.einsum("vi,vijk->vjk", weights, changes[joints])
            positions = np.einsum("vj,vjk->vk", np.c_[positions, np.ones(len(positions))], matrices)[:, :3]
            normals = np.einsum("vkj,vj->vk", np.linalg.inv(matrices[:, :3, :3]), normals)
            parts[i] = (positions, normals / np.linalg.norm(normals, axis=1, keepdims=True), uvs, joints, weights, triangles)

    out = Writer()
    primitives = []
    for material, parts in groups.items():
        starts = np.cumsum([0] + [len(p[0]) for p in parts])
        columns = [np.concatenate([p[i] for p in parts]) for i in range(5)]
        triangles = np.concatenate([p[5] + start for p, start in zip(parts, starts)])
        attributes = {name: out.data(column, kind, dtype) for name, column, kind, dtype in zip(
            ("POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0"), columns, ("VEC3", "VEC3", "VEC2", "VEC4", "VEC4"), ("<f4", "<f4", "<f4", "u1", "<f4"))}
        color, normal, rough = textures[material]
        surface = {"baseColorTexture": out.texture(color), "metallicFactor": 0}
        if isinstance(rough, float): surface["roughnessFactor"] = rough
        else: surface["metallicRoughnessTexture"] = out.texture(rough)
        number = out.add("materials", {"name": material[3:], "pbrMetallicRoughness": surface, "normalTexture": out.texture(normal)})
        primitives.append({"attributes": attributes, "indices": out.data(triangles.reshape(-1), "SCALAR", "<u4"), "material": number})
        print(f"  {material[3:]}: {len(triangles)} triangles")

    # the skeleton of the clothes; bone i is node i
    children = {i: [clothes.json["skins"][0]["joints"].index(c) for c in bone.get("children", [])] for i, bone in enumerate(clothes.bones)}
    for i, bone in enumerate(clothes.bones):
        node = {"name": bone["name"], "translation": bone.get("translation", [0, 0, 0]), "rotation": bone.get("rotation", [0, 0, 0, 1])}
        if children[i]: node["children"] = children[i]
        out.add("nodes", node)
    out.json["meshes"] = [{"primitives": primitives}]
    person = out.add("nodes", {"name": "Person", "mesh": 0, "skin": 0})
    out.json["skins"] = [{"joints": list(range(len(clothes.bones))), "skeleton": 0, "inverseBindMatrices": out.data(clothes.inverse.reshape(-1, 16), "MAT4", "<f4")}]
    out.json["scenes"], out.json["scene"] = [{"nodes": [0, person]}], 0

    # Only rotations: so everybody keeps their own proportions. The hips also move up and down.
    library = Model(pack.files["UAL1_Standard.glb"])
    hips = clothes.names.index("pelvis")
    scale = np.linalg.norm(clothes.bones[hips]["translation"]) / np.linalg.norm(library.bones[library.names.index("pelvis")]["translation"])
    for animation in library.json["animations"]:
        if animation["name"] not in ANIMATIONS: continue
        channels, samplers, times = [], [], {}
        tracks = {}
        for channel in animation["channels"]:
            name, kind = library.json["nodes"][channel["target"]["node"]]["name"], channel["target"]["path"]
            if kind != "rotation" and not (kind == "translation" and name == "pelvis"): continue
            sampler = animation["samplers"][channel["sampler"]]
            tracks[name, kind] = (sampler["input"], library.read(sampler["output"]) * (scale if kind == "translation" else 1))
        rest = {bone["name"]: (np.array(bone.get("rotation", [0, 0, 0, 1])), np.array(bone.get("translation", [0, 0, 0]))) for bone in clothes.bones}
        if animation["name"] in RELAXED:
            for start, amount in RELAXED[animation["name"]].items():
                for name, kind in [key for key in tracks if key[0].startswith(start) and key[1] == "rotation"]:
                    tracks[name, kind] = (tracks[name, kind][0], mix(rest[name][0], tracks[name, kind][1], amount))
        if "thigh" in RELAXED.get(animation["name"], {}):
            # legs that are more straight are longer: lift the hips until the feet are on the ground again
            time, position = tracks["pelvis", "translation"]
            now = lowest_foot({name: (tracks[name, "rotation"][1], offset) for name, (_, offset) in rest.items()}, position)
            before = lowest_foot({name: (rotation[None], offset) for name, (rotation, offset) in rest.items()}, rest["pelvis"][1][None])
            tracks["pelvis", "translation"] = (time, position + np.c_[now * 0, now * 0, before - now])
        for (name, kind), (keys, values) in tracks.items():
            if keys not in times: times[keys] = out.data(library.read(keys)[:, 0], "SCALAR", "<f4")
            time = times[keys]
            if (np.abs(values - values[0]) < 0.0001).all(): values, time = values[:1], out.data(np.zeros(1), "SCALAR", "<f4")      # does not move
            channels.append({"sampler": len(samplers), "target": {"node": clothes.names.index(name), "path": kind}})
            samplers.append({"input": time, "output": out.data(values, "VEC3" if kind == "translation" else "VEC4", "<f4")})
        out.add("animations", {"name": animation["name"], "channels": channels, "samplers": samplers})
    out.save(path)
    print(f"{path}: {os.path.getsize(path) / 1e6:.1f} MB")


if __name__ == "__main__":
    pack = Pack(sys.argv[1])
    here = os.path.dirname(os.path.abspath(__file__))
    eyes = (pack.image("T_Eye_Brown.png"), pack.image("Godot/T_Eye_Normal.png"), 0.35)
    hair = (pack.image("T_Hair_1_BaseColor.png", (0.50, 0.33, 0.20)), pack.image("Godot/T_Hair_1_Normal.png"), 0.8)
    create(pack, os.path.join(here, "farmer.glb"), "Male_Peasant.gltf", "Superhero_Male_FullBody.gltf", ["Hair_SimpleParted.gltf", "Hair_Beard.gltf"], {
        "MI_Peasant": (pack.image("T_Peasant_BaseColor.png"), pack.image("Textures/Peasant/T_Peasant_Normal.png"), pack.image("T_Peasant_ORM.png")),
        "MI_Superhero_Male": (pack.image("T_Superhero_Male_Ligh.png"), pack.image("Godot/T_Superhero_Male_Normal.png"), pack.image("T_Superhero_Male_Roughness.png")),
        "MI_Eyes": eyes,
        "MI_Hair_1": hair}, ("neck", "Head") + HANDS, MAN)

    # her clothes have hands
    hair = (pack.image("T_Hair_2_BaseColor.png", (0.62, 0.44, 0.26)), pack.image("Godot/T_Hair_2_Normal.png"), 0.8)
    create(pack, os.path.join(here, "maid.glb"), "Female_Peasant.gltf", "Superhero_Female_FullBody.gltf", ["Hair_Long.gltf"], {
        "MI_Peasant": (pack.image("T_Peasant_3_BaseColor.png"), pack.image("Textures/Peasant/T_Peasant_Normal.png"), pack.image("T_Peasant_ORM.png")),
        "MI_Superhero_Female": (pack.image("T_Superhero_Female_Light_BaseColor.png"), pack.image("Godot/T_Superhero_Female_Normal.png"), pack.image("T_Superhero_Female_Roughness.png")),
        "MI_Eyes": eyes, "MI_Hair_2": hair}, ("neck", "Head"), WOMAN)
