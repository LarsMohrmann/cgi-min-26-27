# Makes figures for the village out of the people that makehuman.py created: gives them medieval colors, a belt or an apron, and the
# animations of Quaternius. Everything is CC0.
#   python humans.py PACKS PEOPLE ASSETS [names]     PACKS = see people.py, PEOPLE = output of makehuman.py, ASSETS = the asset packs of MakeHuman
import glob, os, sys
import numpy as np
from PIL import Image, ImageFilter
from people import ANIMATIONS, FINGERS, RELAXED, Model, Pack, Writer, lowest_foot, mix, tuck_in
from sitting import drape, hang, lie_on, smooth_normals


def unit(v):
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


def rotation_between(a, b):
    """The shortest rotation from direction a to direction b, as a matrix for row vectors"""
    a, b = unit(a), unit(b)
    x, y, z = np.cross(a, b)
    skew = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return (np.eye(3) + skew + skew @ skew / (1 + a @ b)).T


def quaternion(m):
    """of a rotation matrix for row vectors"""
    m = m.T
    q = np.array([[1 + m[0, 0] - m[1, 1] - m[2, 2], m[0, 1] + m[1, 0], m[0, 2] + m[2, 0], m[2, 1] - m[1, 2]],
                  [m[0, 1] + m[1, 0], 1 - m[0, 0] + m[1, 1] - m[2, 2], m[1, 2] + m[2, 1], m[0, 2] - m[2, 0]],
                  [m[0, 2] + m[2, 0], m[1, 2] + m[2, 1], 1 - m[0, 0] - m[1, 1] + m[2, 2], m[1, 0] - m[0, 1]],
                  [m[2, 1] - m[1, 2], m[0, 2] - m[2, 0], m[1, 0] - m[0, 1], 1 + m[0, 0] + m[1, 1] + m[2, 2]]])
    return unit(q[np.argmax(np.diag(q))])


class Bones:
    """The skeleton of a person. The animations were made for another one, which stretches the arms out to the sides, while the people of
    MakeHuman let them hang a little. So every bone gets the direction that it has there, turned by the difference of the two poses:
    then the animations fit without any change."""
    def __init__(self, person, other):
        place = np.linalg.inv(other.inverse)
        theirs = dict(zip(other.names, place[:, 3, :3]))
        ours = {{"head": "Head", "Root": "root"}.get(n, n): p for n, p in zip(person["bones"], person["heads"])}
        ends = dict(zip(person["bones"], person["tails"]))
        ours["root"] = np.zeros(3)
        self.names = [name for name in other.names if name in ours]
        joints = other.json["skins"][0]["joints"]
        parents = {other.names[joints.index(c)]: bone["name"] for bone in other.bones for c in bone.get("children", [])}
        self.parents = [self.names.index(parents[name]) if name in parents else -1 for name in self.names]

        differences = {}
        for name in self.names:
            start, side = name.rsplit("_", 1)[0], name[-1]
            if start in ("upperarm", "lowerarm", "thigh", "calf"):
                end = {"upperarm": "lowerarm_", "lowerarm": "hand_", "thigh": "calf_", "calf": "foot_"}[start] + side
                differences[name] = rotation_between(theirs[end] - theirs[name], ours[end] - ours[name])
            elif start in ("foot", "ball"):         # flat on the ground, only turned to the side
                a, b = [(p["ball_" + side] - p["foot_" + side]) * (1, 0, 1) for p in (theirs, ours)]
                differences[name] = rotation_between(a, b)
            elif start == "hand":
                frames = []
                for p in (theirs, ours):
                    along = unit(p["middle_01_" + side] - p[name])
                    up = unit(np.cross(along, p["index_01_" + side] - p["pinky_01_" + side]))
                    frames.append(np.array([along, up, np.cross(along, up)]))
                differences[name] = frames[0].T @ frames[1]
            elif start[:-3] in ("index", "middle", "ring", "pinky", "thumb"):
                number = int(start[-1]) + 1
                a = theirs[f"{start[:-1]}{number}{'_leaf' if number == 4 else ''}_{side}"] - theirs[name]
                b = (ends[name] if number == 4 else ours[f"{start[:-1]}{number}_{side}"]) - ours[name]
                differences[name] = differences["hand_" + side] @ rotation_between(a @ differences["hand_" + side], b)
            else: differences[name] = np.eye(3)

        self.places = np.zeros((len(self.names), 4, 4))
        for i, name in enumerate(self.names):
            self.places[i, :3, :3] = unit(place[other.names.index(name)][:3, :3]) @ differences[name]
            self.places[i, 3] = (*ours[name], 1)
        self.locals = [p if parent < 0 else p @ np.linalg.inv(self.places[parent]) for p, parent in zip(self.places, self.parents)]
        self.order = [self.names.index({"head": "Head", "Root": "root"}.get(n, n)) for n in person["bones"]]


def tilt(bones, name, degrees):
    """The rotation that bends a bone to the left side, seen from its parent"""
    c, s = np.cos(np.radians(degrees)), np.sin(np.radians(degrees))
    parent = bones.places[bones.parents[bones.names.index(name)], :3, :3]
    return quaternion(parent @ np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]]) @ parent.T)


def multiply(a, b):
    """Quaternions: first b, then a"""
    return np.concatenate([a[3] * b[..., :3] + b[..., 3:] * a[:3] + np.cross(a[:3], b[..., :3]), a[3] * b[..., 3:] - (a[:3] * b[..., :3]).sum(-1, keepdims=True)], axis=-1)


def bend(bones, name, degrees):
    """The rotation that bends a bone forward (or backward: negative), seen from its parent"""
    c, s = np.cos(np.radians(degrees)), np.sin(np.radians(degrees))
    parent = bones.places[bones.parents[bones.names.index(name)], :3, :3]
    return quaternion(parent @ np.array([[1, 0, 0], [0, c, s], [0, -s, c]]) @ parent.T)


def matrix(q):
    """The opposite of quaternion()"""
    x, y, z, w = q
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w)], [2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w)],
                     [2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y)]])


def cut(mesh, direction, value):
    """Cuts a mesh (dict of arrays) at a plane and keeps what is further in this direction"""
    columns = [key for key in mesh if key != "triangles"]
    corners = {key: list(mesh[key]) for key in columns}
    distance = mesh["positions"] @ np.array(direction) - value
    triangles, between = [], {}
    def middle(a, b):
        if (min(a, b), max(a, b)) not in between:
            t = distance[a] / (distance[a] - distance[b])
            for key in columns: corners[key].append(mesh[key][a] * (1 - t) + mesh[key][b] * t)
            between[min(a, b), max(a, b)] = len(corners["positions"]) - 1
        return between[min(a, b), max(a, b)]
    for triangle in mesh["triangles"]:
        shape = []
        for a, b in zip(triangle, np.roll(triangle, -1)):
            if distance[a] >= 0: shape.append(a)
            if (distance[a] >= 0) != (distance[b] >= 0): shape.append(middle(a, b))
        triangles += [(shape[0], shape[i], shape[i + 1]) for i in range(1, len(shape) - 1)]
    used, triangles = np.unique(np.array(triangles), return_inverse=True)
    return {**{key: np.array(value)[used] for key, value in corners.items()}, "triangles": triangles.reshape(-1, 3)}


def layer(mesh, thickness, left=None, right=None, bottom=None, top=None, front=None):
    """A piece of the clothes, a little further outside: belt, apron"""
    if left is not None: mesh = cut(mesh, (1, 0, 0), left)
    if right is not None: mesh = cut(mesh, (-1, 0, 0), -right)
    if bottom is not None: mesh = cut(mesh, (0, 1, 0), bottom)
    if top is not None: mesh = cut(mesh, (0, -1, 0), -top)
    if front is not None: mesh = cut(mesh, (0, 0, 1), front)
    return {**mesh, "positions": mesh["positions"] + unit(mesh["normals"]) * thickness}


def both(a, b):
    """Two meshes become one"""
    return {key: np.concatenate([a[key], b[key] + (len(a["positions"]) if key == "triangles" else 0)]) for key in a}


def kerchief(skin):
    """A cloth around the head: the upper and back part of the head, on a smooth egg so that the ears disappear below it"""
    head = cut(skin, (0, 1, 0), skin["positions"][:, 1].max() - 0.20)
    top, front, back = head["positions"][:, 1].max(), head["positions"][:, 2].max(), head["positions"][:, 2].min()
    middle = np.array([0, top - 0.092, (front + back) / 2 - 0.008])
    # the edge goes from the hair above the forehead to the neck behind the ears
    forehead, neck = np.array([0, top - 0.050, front - 0.030]), np.array([0, top - 0.200, back + 0.075])
    direction = unit(np.cross((1, 0, 0), forehead - neck))
    direction *= np.sign(direction[1])
    head = cut(head, direction, direction @ forehead)
    outside = unit(head["positions"] - middle)
    size = np.array([0.089, 0.104, 0.108])
    egg = middle + outside / np.linalg.norm(outside / size, axis=1, keepdims=True)
    # not what is inside of the head: mouth, eye sockets
    is_outside = np.linalg.norm(head["positions"] - middle, axis=1) > 0.72 * np.linalg.norm(egg - middle, axis=1)
    head["triangles"] = head["triangles"][is_outside[head["triangles"]].all(axis=1)]
    return {**head, "positions": egg, "normals": unit((egg - middle) / size ** 2)}


def swing(skirt, bones, names):
    """A skirt hangs from the hips and swings softly with both legs, it does not stick to them"""
    x, y = skirt["positions"][:, 0], skirt["positions"][:, 1]
    hip, knee = bones["thigh_l"][1], bones["calf_l"][1]
    left = np.clip(x / 0.36 + 0.5, 0, 1)
    left = left * left * (3 - 2 * left)
    legs = np.clip((hip + 0.02 - y) / 0.30, 0, 1) * 0.95
    # the lower legs push the back of the skirt out, not the front
    is_back = np.clip(0.5 - (skirt["positions"][:, 2] - bones["calf_l"][2]) / 0.16, 0, 1)
    below = np.clip((knee + 0.08 - y) / 0.25, 0, 1) * (0.25 + 0.75 * is_back)
    old, weights = skirt["weights"], np.zeros_like(skirt["weights"])
    weights[:, names.index("pelvis")] = 1 - legs
    for side, share in (("l", left), ("r", 1 - left)):
        weights[:, names.index("thigh_" + side)] = legs * share * (1 - below)
        weights[:, names.index("calf_" + side)] = legs * share * below
    is_below = np.clip((hip + 0.10 - y) / 0.10, 0, 1)[:, None]          # above the hips it moves like the body
    return {**skirt, "weights": old * (1 - is_below) + weights * is_below}


def carry(thing, cloth, draped):
    """What is fixed on a piece of cloth goes with it: patches, threads, the end of a rope"""
    neighbour = np.zeros(len(draped), int)
    neighbour[cloth["triangles"].reshape(-1)] = np.roll(cloth["triangles"], 1, axis=1).reshape(-1)
    def frames(points):
        normal = smooth_normals(points, cloth["triangles"], cloth["positions"])
        side = unit(np.cross(normal, points[neighbour] - points))
        return np.stack([normal, side, np.cross(normal, side)], axis=1)
    before, after = frames(cloth["positions"]), frames(draped)
    distance = np.linalg.norm(thing["positions"][:, None] - cloth["positions"][None], axis=2)
    near = np.argsort(distance, axis=1)[:, :6]
    share = 1 / (np.take_along_axis(distance, near, axis=1) + 0.003) ** 2
    share /= share.sum(axis=1, keepdims=True)
    way = np.einsum("vnk,vnjk->vnj", thing["positions"][:, None] - cloth["positions"][near], before[near])
    places = ((draped[near] + np.einsum("vnj,vnjk->vnk", way, after[near])) * share[..., None]).sum(axis=1)
    return places, smooth_normals(places, thing["triangles"], thing["positions"])


def sit_down(parts, bones, tracks, seat_front, size=1, on_skirt=("belt_end",), thick=1):
    """The skirt falls over the legs, and the end of the belt lies on it. A cloak hangs from the shoulders. size: of a child, 1 = adult;
    on_skirt: if there is more than the end of a belt; thick: see drape"""
    standing, sitting = pose(bones), pose(bones, tracks)
    order = np.argsort(bones.order)         # from the bones of the skeleton to those of the weights
    def moved(points, weights, places):
        change = (np.linalg.inv(standing) @ places)[bones.order]
        return np.einsum("vj,vb,bjk->vk", np.c_[points, np.ones(len(points))], weights / weights.sum(axis=1, keepdims=True), change)[:, :3]
    def body(t):
        between = {key: (0, mix(quaternion(bones.locals[bones.names.index(key[0])][:3, :3]), value[1][:1], t)) if key[1] == "rotation"
                   else (0, bones.locals[bones.names.index(key[0])][3, :3] * (1 - t) + value[1][:1] * t) for key, value in tracks.items()}
        places = pose(bones, between)
        return moved(skirt["positions"], hips, places), {name: place[3, :3] for name, place in zip(bones.names, places)}
    skirt = parts["skirt"]
    hips = np.zeros_like(skirt["weights"])
    hips[:, order[bones.names.index("pelvis")]] = 1
    high = skirt["positions"][:, 1] > skirt["positions"][:, 1].max() - 0.05
    def enlarged(t):            # the cloth is calculated as for an adult on a bench
        places, joints = body(t)
        return places / size, {name: place / size for name, place in joints.items()}
    draped = drape(skirt["positions"] / size, skirt["triangles"], high, enlarged, seat_front, thick) * size
    normals = smooth_normals(draped, skirt["triangles"], skirt["positions"])
    # everything is stored as if she stood: back with the movement of the hips
    back = np.linalg.inv(sitting[bones.names.index("pelvis")]) @ standing[bones.names.index("pelvis")]
    for name in on_skirt:
        end = parts[name]
        if name == "belt_end":
            places = lie_on(end["positions"], skirt["positions"], draped)
            normal = smooth_normals(places, end["triangles"], end["positions"])
        else: places, normal = carry(end, skirt, draped)
        parts[name] = {**end, "positions": places @ back[:3, :3] + back[3, :3], "normals": normal @ back[:3, :3], "weights": np.repeat(hips[:1], len(places), axis=0)}
    if "cloak" in parts:
        cloak, robe = parts["cloak"], parts["robe"]
        below = moved(robe["positions"], robe["weights"], sitting)
        skin = parts["skin"]
        bare = moved(skin["positions"], skin["weights"], sitting)
        place = {name: matrix[3, :3] for name, matrix in zip(bones.names, sitting)}
        arms = []
        for side in "lr":
            hand = bare[skin["weights"][:, order[bones.names.index("hand_" + side)]] > 0.3]
            sign = np.sign(place["hand_" + side][0])
            arms.append((sign, place["lowerarm_" + side], place["hand_" + side], (hand[:, 0] * sign).max() + 0.025))
        body = np.concatenate([below, draped, bare])
        outside = np.concatenate([smooth_normals(below, robe["triangles"], robe["positions"]), normals, smooth_normals(bare, skin["triangles"], skin["positions"])])
        start = moved(cloak["positions"], cloak["weights"], sitting)
        neck = cloak["positions"][:, 1] > cloak["positions"][:, 1].max() - 0.03
        few = np.unique(np.round(body / 0.012), axis=0, return_index=True)[1]          # one point per 12 mm is enough
        hung = hang(cloak["positions"], cloak["triangles"], start, neck, body[few], outside[few], seat_front, arms)
        out = smooth_normals(hung, cloak["triangles"], cloak["positions"])
        # it moves like the cloth below it; what hangs freely moves like the back
        near = np.concatenate([((part[:, None] - below[None]) ** 2).sum(axis=2).argmin(axis=1) for part in np.array_split(hung, 24)])
        close = np.clip(1.5 - np.linalg.norm(hung - below[near], axis=1) / 0.06, 0, 1)[:, None]
        spine = np.zeros((1, cloak["weights"].shape[1]))
        spine[0, order[bones.names.index("spine_02")]] = 1
        weights = robe["weights"][near] * close + spine * (1 - close)
        change = np.einsum("vb,bjk->vjk", weights / weights.sum(axis=1, keepdims=True), (np.linalg.inv(standing) @ sitting)[bones.order])
        undo = np.linalg.inv(change)
        def stood(points): return np.einsum("vj,vjk->vk", np.c_[points, np.ones(len(points))], undo)[:, :3]
        def lining(value, inner): return np.concatenate([value, inner])
        flat = unit(np.einsum("vj,vjk->vk", out, undo[:, :3, :3]))
        # two sides: the engine only draws the front of a face
        parts["cloak"] = {"positions": lining(stood(hung), stood(hung - out * 0.004)), "normals": lining(flat, -flat), "uvs": lining(cloak["uvs"], cloak["uvs"]),
                          "weights": lining(weights, weights), "triangles": lining(cloak["triangles"], cloak["triangles"][:, ::-1] + len(hung))}
    parts["skirt"] = {**skirt, "positions": draped @ back[:3, :3] + back[3, :3], "normals": normals @ back[:3, :3], "weights": hips}


def two_sides(mesh, thickness=0.004):
    """The engine only draws the front of a face"""
    inner = {**mesh, "positions": mesh["positions"] - unit(mesh["normals"]) * thickness, "normals": -mesh["normals"], "triangles": mesh["triangles"][:, ::-1]}
    return both(mesh, inner)


def four_bones(mesh):
    """The engine knows four bones per point. The others fade out, so that neighbours with different bones do not jump apart"""
    weights = mesh["weights"] / mesh["weights"].sum(axis=1, keepdims=True)
    return {**mesh, "weights": np.maximum(weights - np.sort(weights, axis=1)[:, -5:-4], 0)}


def around_arms(mesh, edging, below, shirt, bones, tracks, gap=0.014):
    """In the pose of an animation a shawl goes around the chest and the upper arms, not through them. Everything is stored as if the person
    stood at rest. below: the dress, shirt: looks out of it at the neck, edging: moves with the edge of the shawl. Returns both"""
    change = (np.linalg.inv(pose(bones)) @ pose(bones, tracks))[bones.order]
    mesh, edging = four_bones(mesh), four_bones(edging)
    def matrices(part): return np.einsum("vb,bjk->vjk", part["weights"] / part["weights"].sum(axis=1, keepdims=True), change)
    def moved(part, turns): return np.einsum("vj,vjk->vk", np.c_[part["positions"], np.ones(len(turns))], turns)[:, :3]
    names = np.array(bones.names)[bones.order]
    own, body = matrices(mesh), moved(below, matrices(below))
    upper = below["weights"][:, [name.startswith(("lowerarm",) + HAND) for name in names]].sum(axis=1) < 0.4 * below["weights"].sum(axis=1)
    corners = below["triangles"][upper[below["triangles"]].all(axis=1)]
    body = np.concatenate([body[corners].mean(axis=1), *[body[corners[:, k]] * 0.7 + body[corners[:, k - 1]] * 0.3 for k in range(3)]])
    # how far the body reaches from its middle, for every direction and height
    middle, bottom, directions = pose(bones, tracks)[bones.names.index("spine_03"), 3, :3], body[:, 1].min(), 120
    def polar(points):
        x, z = points[:, 0] - middle[0], points[:, 2] - middle[2]
        return (np.arctan2(x, z) / (2 * np.pi) % 1) * directions, (points[:, 1] - bottom) / 0.01, np.hypot(x, z)
    angle, height, far = polar(body)
    reach = np.zeros((int(height.max()) + 3, directions))
    np.maximum.at(reach, (height.astype(int), angle.astype(int) % directions), far)
    for _ in range(3): reach = np.maximum(reach, np.maximum(np.roll(reach, 1, axis=1), np.roll(reach, -1, axis=1)) * 0.995)
    for _ in range(2): reach = (reach * 2 + np.roll(reach, 1, axis=1) + np.roll(reach, -1, axis=1)) / 4

    first, which = np.unique(mesh["positions"].round(4), axis=0, return_index=True, return_inverse=True)[1:]       # no cracks between equal places
    which, start = which.reshape(-1), moved(mesh, own)[first]
    edges = which[mesh["triangles"]][:, [[0, 1], [1, 2], [2, 0]]].reshape(-1, 2)
    angle, height, far = polar(start)
    row = height.astype(int)
    wanted = np.where((row >= 0) & (row < len(reach)), reach[row.clip(0, len(reach) - 1), angle.astype(int) % directions], 0) + gap
    need = np.maximum(wanted - far, 0) * np.clip((pose(bones, tracks)[bones.names.index("upperarm_l"), 3, 1] - start[:, 1]) / 0.06, 0, 1)            # on top of the shoulders it already lies well
    def spread(need):
        further = need
        for _ in range(40):                 # what is next to it goes with it
            total, count = np.zeros(len(need)), np.zeros(len(need))
            for a, b in ((0, 1), (1, 0)):
                np.add.at(total, edges[:, a], further[edges[:, b]])
                np.add.at(count, edges[:, a], 1)
            further = np.maximum(need * 0.9, total / np.maximum(count, 1))
        return further[:, None]
    change_of_place = unit((start - middle) * (1, 0, 1)) * spread(need)
    # on the shoulders it lies on top of the dress and the shirt
    points = [moved(part, matrices(part)) for part in (below, shirt)]
    outside = np.concatenate([smooth_normals(p, part["triangles"], part["positions"]) for p, part in zip(points, (below, shirt))])
    points, top = np.concatenate(points), pose(bones, tracks)[bones.names.index("upperarm_l"), 3, 1] - 0.03
    use = (points[:, 1] > top - 0.05) & (outside[:, 1] > 0)
    points, outside = points[use], outside[use]
    for _ in range(3):
        now = start + change_of_place
        near = np.concatenate([((part[:, None] - points[None]) ** 2).sum(axis=2).argmin(axis=1) for part in np.array_split(now, 60)])
        depth = np.clip(0.009 - ((now - points[near]) * outside[near]).sum(axis=1), 0, 0.03)
        depth *= (np.linalg.norm(now - points[near], axis=1) < 0.04) * np.clip((now[:, 1] - top) / 0.03, 0, 1)
        change_of_place = change_of_place + np.array([0, 1, 0]) * spread(depth)
    now = (start + change_of_place)[which]
    back = np.linalg.inv(own)
    def stored(points, turns): return np.einsum("vj,vjk->vk", np.c_[points, np.ones(len(points))], turns)[:, :3]
    normals = smooth_normals(now, mesh["triangles"], mesh["positions"])
    near = np.concatenate([((part[:, None] - mesh["positions"][None]) ** 2).sum(axis=2).argmin(axis=1) for part in np.array_split(edging["positions"], 60)])
    its = matrices(edging)
    return {**mesh, "positions": stored(now, back), "normals": unit(np.einsum("vj,vjk->vk", normals, back[:, :3, :3]))}, \
        {**edging, "positions": stored(moved(edging, its) + change_of_place[which][near], np.linalg.inv(its))}


def finer(mesh):
    """Every triangle becomes four"""
    a, b, c = mesh["triangles"].T
    columns = {key: np.concatenate([value, (value[a] + value[b]) / 2, (value[b] + value[c]) / 2, (value[c] + value[a]) / 2]) for key, value in mesh.items() if key != "triangles"}
    ab, bc, ca = [len(mesh["positions"]) + len(a) * i + np.arange(len(a)) for i in range(3)]
    return {**columns, "triangles": np.concatenate([np.c_[a, ab, ca], np.c_[ab, b, bc], np.c_[ca, bc, c], np.c_[ab, bc, ca]])}


def without_holes(mesh, image, limit=100):
    """The engine draws everything opaque: leave out the triangles where the picture is transparent"""
    alpha = np.asarray(image.convert("RGBA"))[..., 3]
    uv = mesh["uvs"][mesh["triangles"]].mean(axis=1) % 1
    is_visible = alpha[((1 - uv[:, 1]) * (alpha.shape[0] - 1)).astype(int), (uv[:, 0] * (alpha.shape[1] - 1)).astype(int)] > limit
    return {**mesh, "triangles": mesh["triangles"][is_visible]}


def picture(path, tint=(1, 1, 1), size=1024):
    """Transparent places get the average color, so that no black edges appear"""
    pixels = np.asarray(Image.open(path).convert("RGBA").resize((size, size), Image.LANCZOS)).astype(float)
    alpha = pixels[..., 3:] / 255
    average = (pixels[..., :3] * alpha).sum((0, 1)) / alpha.sum()
    return Image.fromarray(np.uint8(np.clip((pixels[..., :3] * alpha + average * (1 - alpha)) * np.array(tint), 0, 255)))


def hair(path, color):
    """Only light and dark of the picture count, without its strong shine"""
    pixels = np.asarray(picture(path).convert("L")).astype(float)
    light = 0.75 + 0.5 * np.clip((pixels - pixels.mean()) / (3 * pixels.std()), -1, 1)
    return Image.fromarray(np.uint8(np.clip(np.array(color) * light[..., None], 0, 255)))


def cloth(color, roughness=0.12, size=512):
    """Woven cloth with lighter and darker places"""
    random = np.random.default_rng(1)
    threads = random.normal(size=(size, size))
    stains = np.asarray(Image.fromarray(np.uint8(random.uniform(0, 255, (12, 12)))).resize((size, size), Image.BICUBIC)) / 255 - 0.5
    return Image.fromarray(np.uint8(np.clip(np.array(color) * (1 + threads * roughness * 0.35 + stains * roughness * 2)[..., None], 0, 255)))


def floury(color, size=512):
    """The cloth of somebody who works in a mill: here and there is flour on it"""
    random = np.random.default_rng(4)
    def spots(count):           # the picture repeats without an edge
        around = Image.fromarray(np.uint8(np.tile(random.uniform(0, 255, (count, count)), (3, 3)))).resize((3 * size, 3 * size), Image.BICUBIC)
        return np.asarray(around)[size:2 * size, size:2 * size] / 255.0
    amount = np.clip((spots(7) - 0.72) * 3, 0, 1) * np.clip((spots(60) - 0.35) * 1.6, 0, 1) * 0.45
    return Image.fromarray(np.uint8(np.asarray(cloth(color, size=size)) * (1 - amount[..., None]) + np.array((205, 196, 180)) * amount[..., None]))


def flour_in_front(color, size=1024):
    """A bodice, see uvs of Elsbeth: flour only in front, above the waist"""
    random = np.random.default_rng(6)
    y, x = np.mgrid[0:size, 0:size] / size
    fine = np.asarray(Image.fromarray(np.uint8(random.uniform(0, 255, (size // 3, size // 3)))).resize((size, size), Image.BICUBIC)) / 255.0
    wide = np.asarray(Image.fromarray(np.uint8(random.uniform(0, 255, (80, 80)))).resize((size, size), Image.BICUBIC)) / 255.0
    near = np.exp(-((x - 0.262) / 0.035) ** 2 - ((1 - y - 0.37) / 0.050) ** 2)
    amount = np.clip(near * 1.5 * np.clip(wide * 1.8 - 0.5, 0, 1) * np.clip(fine * 2.2 - 0.7, 0, 1), 0, 0.75)[..., None]
    return Image.fromarray(np.uint8(np.asarray(cloth(color, 0.10, size)) * (1 - amount) + np.array((214, 204, 190)) * amount))


def muted(image, color=(1.05, 1.0, 0.74), amount=0.6):
    """Less colorful: partly only light and dark, in this color"""
    pixels = np.asarray(image).astype(float)
    return Image.fromarray(np.uint8(np.clip(pixels * (1 - amount) + pixels.mean(axis=2, keepdims=True) * np.array(color) * amount, 0, 255)))


def freckled(image, person, count=150):
    """Freckles on the nose and the cheeks, measured from the eyes"""
    random, size = np.random.default_rng(3), image.size[0]
    places, uvs = person["skin/positions"], person["skin/uvs"]
    eyes = person["eyes/positions"]
    eye = eyes[eyes[:, 0] > 0].mean(axis=0)
    corners = person["skin/triangles"]
    middle = places[corners].mean(axis=1)
    amount = np.exp(-(middle[:, 0] / 0.040) ** 4 - ((middle[:, 1] - eye[1] + 0.024) / 0.013) ** 2) * (middle[:, 2] > eye[2] - 0.020)
    area = np.linalg.norm(np.cross(places[corners[:, 1]] - places[corners[:, 0]], places[corners[:, 2]] - places[corners[:, 0]]), axis=1)
    pixels = np.asarray(image).astype(float)
    y, x = np.mgrid[0:size, 0:size]
    for i in random.choice(len(corners), count, p=amount * area / (amount * area).sum()):
        u, v = random.dirichlet((1, 1, 1)) @ uvs[corners[i]]
        u, v, wide = u * size, (1 - v) * size, random.uniform(0.6, 1.2)
        part = np.s_[max(0, int(v) - 4):int(v) + 5, max(0, int(u) - 4):int(u) + 5]
        spot = np.exp(-((x[part] - u) ** 2 + (y[part] - v) ** 2) / wide ** 2)[..., None] * random.uniform(0.3, 0.8)
        pixels[part] *= 1 - spot * np.array((0.20, 0.34, 0.42))
    return Image.fromarray(np.uint8(np.clip(pixels, 0, 255)))


def bald(image):
    """The skins of MakeHuman have stubble on the head: paint over it with the color of the skin"""
    pixels = np.asarray(image).astype(float)
    size = len(pixels)
    y, x = np.mgrid[0:size, 0:size] / size
    face = np.clip(1.5 - np.hypot((x - 0.92) / 0.14, (y - 0.50) / 0.17), 0, 1)
    amount = (np.clip((x - 0.62) / 0.02, 0, 1) * np.clip((0.86 - y) / 0.02, 0, 1) * (1 - face))[..., None]
    skin = pixels[int(size * 0.15):int(size * 0.25), int(size * 0.25):int(size * 0.40)].mean(axis=(0, 1)) * 0.95       # like the chest
    light = pixels.mean(axis=2, keepdims=True)
    return Image.fromarray(np.uint8(np.clip(pixels * (1 - amount) + (skin + 0.12 * (light - light.mean())) * amount, 0, 255)))


def quilted(color, size=256):
    """One channel of a quilted gambeson: round in the middle, at both edges a seam, and across it another flat one"""
    y, x = np.mgrid[0:size, 0:size] / size
    side, across = np.abs(np.sin(np.pi * x)), np.abs(np.sin(np.pi * y))
    light = 0.70 + 0.34 * side ** 0.5 - 0.16 * np.exp(-(across / 0.05) ** 2)
    light -= 0.28 * np.exp(-(side / 0.05) ** 2) * (np.sin(2 * np.pi * y * 14) > -0.2)           # the thread
    return Image.fromarray(np.uint8(np.clip(np.asarray(cloth(color, 0.04, size)) * light[..., None], 0, 255)))


def painted(image, mesh, amounts, color):
    """Colors places of the skin. amounts: 0 to 1 for every point of the mesh"""
    size = image.size[0]
    y, x = np.mgrid[0:size, 0:size]
    amount, points = np.zeros((size, size)), np.flatnonzero(amounts > 0.02)
    reach = size // 64
    for i in points:
        u, v = mesh["uvs"][i, 0] * size, (1 - mesh["uvs"][i, 1]) * size
        part = np.s_[max(0, int(v) - 2 * reach):int(v) + 2 * reach, max(0, int(u) - 2 * reach):int(u) + 2 * reach]
        amount[part] = np.maximum(amount[part], amounts[i] * np.clip(1.6 - np.hypot(x[part] - u, y[part] - v) / reach, 0, 1))
    amount = np.asarray(Image.fromarray(np.uint8(amount * 255)).filter(ImageFilter.GaussianBlur(reach / 2))).astype(float)[..., None] / 255
    pixels = np.asarray(image).astype(float)
    return Image.fromarray(np.uint8(np.clip(pixels * (1 - amount) + pixels * np.array(color) * amount, 0, 255)))


def red_cheeks(look, person, red):
    """Who works outside gets a red nose and red cheeks. Measured from the tip of the nose"""
    places, eyes = person["skin/positions"], person["eyes/positions"]
    nose = places[(np.abs(places[:, 0]) < 0.01) & (np.abs(places[:, 1] - eyes[:, 1].mean() + 0.035) < 0.025)]
    tip = nose[nose[:, 2].argmax()]
    def spot(place, size): return np.clip(1.5 - np.linalg.norm((places - place) / size, axis=1), 0, 1)
    amount = np.maximum(0.7 * spot(tip, 0.022), np.maximum(spot(tip + (0.042, 0.004, -0.040), 0.024), spot(tip + (-0.042, 0.004, -0.040), 0.024)))
    return painted(look, {"uvs": person["skin/uvs"]}, amount * red, (1.08, 0.72, 0.68))


def dirty(color, size=1024, count=46, dirt=(96, 68, 42), seed=9):
    """An apron that has seen a stable: brown spots, most of them in front above the knees"""
    random = np.random.default_rng(seed)
    y, x = np.mgrid[0:size, 0:size] / size
    amount = np.zeros((size, size))
    for _ in range(count):
        u, v, wide = random.normal(0.75, 0.14) % 1, random.uniform(0, 1), random.uniform(0.008, 0.060)
        rough = np.asarray(Image.fromarray(np.uint8(random.uniform(0, 255, (48, 48)))).resize((size, size), Image.BICUBIC)) / 255.0
        amount = np.maximum(amount, np.clip(1.3 - np.hypot((x - u) / wide, (y - v) / wide / 0.7) - 0.9 * rough, 0, 1) * random.uniform(0.45, 0.85))
    return Image.fromarray(np.uint8(np.asarray(cloth(color, 0.07, size)) * (1 - amount[..., None]) + np.array(dirt) * amount[..., None]))


def weathered(look, person, red, stubble):
    """Red nose and cheeks, and a shadow where the beard was shaved. Everything is measured from the moustache, or from the beard below the lip"""
    places, face = person["skin/positions"], {"uvs": person["skin/uvs"]}
    if "moustache" in person["parts"]: lip, top = person["moustache/positions"].mean(axis=0), person["moustache/positions"][:, 1].max()
    else:
        beard = person["beard_below/positions"]
        lip = beard[beard[:, 1].argmax()] * (0, 1, 1) + (0, 0.028, 0.004)
        top = lip[1] + 0.008
    tip = places[(np.abs(places[:, 0]) < 0.01) & (places[:, 1] > top)]
    tip = tip[tip[:, 2].argmax()]
    def spot(place, size): return np.clip(1.5 - np.linalg.norm((places - place) / size, axis=1), 0, 1)
    redder = np.maximum(spot(tip, (0.022, 0.022, 0.03)), 0.7 * np.maximum(spot(tip + (0.045, -0.005, -0.045), 0.030), spot(tip + (-0.045, -0.005, -0.045), 0.030)))
    below = np.clip((lip[1] + 0.012 - np.abs(places[:, 0]) * 0.1 + np.clip(lip[2] - places[:, 2], 0, 1) * 0.35 - places[:, 1]) / 0.02, 0, 1) * np.clip((places[:, 1] - lip[1] + 0.075) / 0.02, 0, 1) * np.clip((places[:, 2] - lip[2] + 0.10) / 0.03, 0, 1) * (np.abs(places[:, 0]) < 0.12)
    return painted(painted(look, face, redder * red, (1.06, 0.70, 0.66)), face, below * stubble, (0.62, 0.60, 0.60))


def stitched(color, thread, size=512):
    """A woollen border (see tube in agnes.py: 0.1 of the picture goes across it) with a seam along both edges"""
    y, x = np.mgrid[0:size, 0:size] / size
    seam = (np.minimum(np.abs(x % 1 - 0.028), np.abs(x % 1 - 0.072)) < 0.004) & (y * 24 % 1 < 0.6)
    return Image.fromarray(np.uint8(np.where(seam[..., None], np.array(thread), np.asarray(cloth(color, 0.08, size)))))


def twisted(color, size=128):
    """A rope: slanted lines"""
    y, x = np.mgrid[0:size, 0:size] / size
    light = 0.72 + 0.28 * np.abs(np.sin(np.pi * (x * 4 + y * 2)))
    return Image.fromarray(np.uint8(np.array(color) * light[..., None]))


def visible_skin(skin, bones):
    """Below a long robe one only sees the head, the hands and the feet"""
    high = skin["positions"][:, 1] > bones["neck_01"][1] - 0.13
    arms = np.abs(skin["positions"][:, 0]) > bones["lowerarm_l"][0] - 0.03
    feet = skin["positions"][:, 1] < bones["calf_l"][1] - 0.25
    return {**skin, "triangles": skin["triangles"][((high & (np.abs(skin["positions"][:, 0]) < 0.12)) | arms | feet)[skin["triangles"]].all(axis=1)]}


HAND = ("hand", "index", "middle", "ring", "pinky", "thumb")


def on_hands(person, side=""):
    """How much every point of the skin belongs to the hands: 0 to 1"""
    return person["skin/weights"][:, [name.startswith(HAND) and name.endswith(side) for name in person["bones"]]].sum(axis=1)


def shorter_hands(person, length):
    """Everything beyond the wrist comes closer to it, also the bones of the fingers. length: 1 = as before"""
    person = dict(person)
    names = list(person["bones"])
    heads, tails, skin = person["heads"].copy(), person["tails"].copy(), person["skin/positions"].copy()
    for side in "lr":
        wrist = person["heads"][names.index("hand_" + side)]
        along = unit(person["tails"][names.index("middle_03_" + side)] - wrist)
        def shorter(points): return points - np.maximum((points - wrist) @ along, 0)[:, None] * along * (1 - length)
        bones = [i for i, name in enumerate(names) if name.startswith(HAND) and name.endswith(side)]
        heads[bones], tails[bones] = shorter(heads[bones]), shorter(tails[bones])
        is_hand = on_hands(person, side) > 0
        skin[is_hand] = shorter(skin[is_hand])
    return {**person, "heads": heads, "tails": tails, "skin/positions": skin}


def is_covered(places, normals, cloth):
    """Is cloth right above this place of the skin?"""
    nearest = np.concatenate([((part[:, None] - cloth[None]) ** 2).sum(axis=2).argmin(axis=1) for part in np.array_split(places, 60)])
    way = cloth[nearest] - places
    above = (way * normals).sum(axis=1)
    return (above > -0.004) & (np.linalg.norm(way - normals * above[:, None], axis=1) < 0.010)


def strands(color, size=512):
    """Hair: light and dark lines that run down"""
    random = np.random.default_rng(2)
    lines = np.asarray(Image.fromarray(np.uint8(random.uniform(0, 255, (8, size)))).resize((size, size), Image.BICUBIC)) / 255 - 0.5
    wide = np.asarray(Image.fromarray(np.uint8(random.uniform(0, 255, (5, 60)))).resize((size, size), Image.BICUBIC)) / 255 - 0.5
    return Image.fromarray(np.uint8(np.clip(np.array(color) * (1 + 0.25 * lines + 0.30 * wide)[..., None], 0, 255)))


# Who stands more upright than in the animation needs arms that hang further back
UPRIGHT = {"upperarm_l": 10, "upperarm_r": 10}
# The benches of the village are high: the knees are lower than the hips
SITTING = {"thigh_l": 15, "thigh_r": 15, "calf_l": -15, "calf_r": -15}
LONG_LEGS = {"thigh_l": 6, "thigh_r": 6, "calf_l": -6, "calf_r": -6}          # a man does not need that so much
# Where the wrists are: along the leg, above it, to the middle
LAP = {"l": (0.150, 0.135, 0.035), "r": (0.125, 0.105, 0.035)}
# to the side from the middle, forward and up from the hip joint
HIPS = (0.235, 0.020, 0.120)
SPEAR_HEIGHT = 1.08        # of the hand
RELAXED = {**RELAXED, "Sitting_Idle_Loop": {"spine": 0.5, **FINGERS}}


# Who leans on something: with which arm, where the wrist is, how high the elbow. The merchant on his heap of cloth, Elsbeth on the counter
ON_CLOTH, ON_COUNTER = ("l", (0.375, 1.255, 0.200), 1.285), ("r", (-0.262, 1.128, 0.190), 1.150)
ON_HOE = ("l", (0.165, 1.335, 0.300), 1.330)            # Heinrich on the top of his hoe, see heinrich.py
# Crossed arms: where each wrist is and how high the elbow. The right arm lies in front
CROSSED = {"l": ((0.030, 1.135, 0.235), 1.110), "r": ((-0.005, 1.175, 0.300), 1.120)}
# and how far the body bends to this side (degrees)
# The innkeeper: the wrist of the left hand on the counter, where the right hand holds the ring of the keys, and the direction of the ring through the fist
PALM, KEYS = (0.500, 1.128, 0.120), (np.array([-0.145, 1.245, 0.365]), unit(np.array([0.90, 0.0, -0.44])))
# The right arm of the barmaid around her jug: the wrist, seen from the middle of the jug, where the elbow points, the directions of the hand and of its back
JUG_ARM = np.array([[-0.128, -0.077, 0.023], [-0.87, -0.05, -0.50], [0.56, -0.57, 0.60], [-0.56, -0.12, 0.82]])
LEAN = {"spine_01": 2.5, "spine_02": 2.5, "spine_03": 2.0, "neck_01": -3, "Head": -2}


def movement(animation, bones, library, clothes, own_pose=None, hands=None):
    """The rotations of all bones and the places of the hips: (bone, kind): (times, values)"""
    their_rest = {b["name"]: (np.array(b.get("rotation", [0, 0, 0, 1])), np.array(b.get("translation", [0, 0, 0]))) for b in clothes.bones}
    library_rest = np.array(library.bones[library.names.index("pelvis")]["translation"])
    offsets = {name: local[3, :3] for name, local in zip(bones.names, bones.locals)}
    scale = np.linalg.norm(offsets["pelvis"]) / np.linalg.norm(library_rest)
    leg = [side + s for side in ("thigh_", "calf_", "foot_") for s in "lr"]
    tracks = {}
    for channel in animation["channels"]:
        name, kind = library.json["nodes"][channel["target"]["node"]]["name"], channel["target"]["path"]
        if name in bones.names and (kind == "rotation" or (kind == "translation" and name == "pelvis")):
            sampler = animation["samplers"][channel["sampler"]]
            tracks[name, kind] = (sampler["input"], library.read(sampler["output"]))
    time, hips = tracks["pelvis", "translation"]
    library_offsets = {b["name"]: np.array(b.get("translation", [0, 0, 0])) for b in library.bones}
    lifted = lowest_foot({n: (tracks[n, "rotation"][1], library_offsets[n]) for n in ["pelvis"] + leg}, hips) \
        - lowest_foot({n: (np.array(library.bones[library.names.index(n)].get("rotation", [0, 0, 0, 1]))[None], library_offsets[n]) for n in ["pelvis"] + leg}, library_rest[None])
    for start, amount in RELAXED.get(animation["name"], {}).items():
        for name, kind in [key for key in tracks if key[0].startswith(start) and key[1] == "rotation"]:
            tracks[name, kind] = (tracks[name, kind][0], mix(their_rest[name][0], tracks[name, kind][1], amount))
    for name, degrees in ((LONG_LEGS if hands == "table" else SITTING) if animation["name"].startswith("Sitting") else UPRIGHT).items():
        if (name, "rotation") in tracks: tracks[name, "rotation"] = (tracks[name, "rotation"][0], multiply(bend(bones, name, degrees), tracks[name, "rotation"][1]))
    # the feet are as high above the ground as in the animation
    hips = (hips - library_rest) * scale + offsets["pelvis"]
    ankle = min(bones.places[bones.names.index("foot_" + s)][3, 1] for s in "lr")
    now = lowest_foot({n: (tracks[n, "rotation"][1], offsets[n]) for n in ["pelvis"] + leg}, hips)
    tracks["pelvis", "translation"] = (time, hips + np.c_[now * 0, now * 0, ankle + lifted * scale - now])
    if animation["name"].startswith("Sitting"):
        tracks["pelvis", "translation"][1][:, 1] = 0        # the origin is the middle of the seat
        if own_pose is not None:
            take_pose(bones, tracks, own_pose)
            if hands == "hold": hold_hands(bones, tracks, "hold")
        else:
            for side in "lr" if hands != "step" else "": lay_hand(bones, tracks, side, "table" if hands == "table" else "lap")
            if hands == "step": sit_on_step(bones, tracks)
    elif hands in ("hips", "spear", "lean", "crossed", "keeper", "jug") and animation["name"] == "Idle_Loop":
        for name, degrees in (LEAN if hands == "lean" else {}).items(): tracks[name, "rotation"] = (tracks[name, "rotation"][0], multiply(tilt(bones, name, degrees if bones.lean[0] == "l" else -degrees), tracks[name, "rotation"][1]))
        hold_hands(bones, tracks, hands)
    return tracks


def twist(turn, axis):
    """How far a rotation turns around this axis: only this part of it, as a matrix"""
    x, y, z, w = quaternion(turn)
    around = np.array([x, y, z]) @ axis
    return matrix(unit(np.array([*(axis * around), w])))


def hold_hands(bones, tracks, where):
    """The body breathes and sways, but the hands stay at the same place of the hips or of the lap: so the arms are calculated for every moment"""
    keys = max((keys for keys, _ in tracks.values()), key=lambda k: len(bones.library.read(k)))
    times = bones.library.read(keys)[:, 0]
    def at(track, i):
        own = bones.library.read(track[0])[:, 0]
        k = min(max(np.searchsorted(own, times[i], "right") - 1, 0), len(own) - 1)
        after = min(k + 1, len(own) - 1)
        t = np.clip((times[i] - own[k]) / max(own[after] - own[k], 1e-6), 0, 1)
        return mix(track[1][k], track[1][after:after + 1], t) if track[1].shape[1] == 4 else track[1][k:k + 1] * (1 - t) + track[1][after:after + 1] * t
    start = pose(bones, tracks)
    moments = []
    for i in range(len(times)):
        moment = {key: (keys, at(track, i)) for key, track in tracks.items()}
        for name, kind in tracks:           # the fingers hold still
            if name.startswith(HAND): moment[name, kind] = (keys, tracks[name, kind][1][:1])
            if (where == "crossed" or (where == "keeper" and name.endswith("_l"))) and name.startswith(HAND[1:]) and kind == "rotation":         # almost straight
                moment[name, kind] = (keys, mix(quaternion(bones.locals[bones.names.index(name)][:3, :3]), tracks[name, kind][1][:1], 0.25))
        for side in "lr" if where != "jug" else "r":            # the left arm of the barmaid hangs down and moves with the animation
            if where == "keeper": own = "palm" if side == "l" else "keys"
            else: own = where if where in ("hold", "hips", "crossed", "jug") or (where, side) in (("spear", "r"), ("lean", bones.lean[0])) else "hips"
            lay_hand(bones, moment, side, own, start)
        if where in ("spear", "keeper"): close_hand(bones, moment, "r")
        moments.append(moment)
    for key in tracks:
        if not key[0].startswith(HAND + ("upperarm", "lowerarm")): continue
        values = np.concatenate([moment[key][1] for moment in moments])
        for i in range(1, len(values)):
            if values[i] @ values[i - 1] < 0: values[i] *= -1       # q and -q are the same rotation
        tracks[key] = (keys, values)


# The boy on the steps of the church. The ground is the step below his feet, he sits two steps higher at the edge (z = 0.03).
# Hips, ankles and how far the feet turn outwards, where the right hand holds the stick, and where its lower end stands
STEP_SEAT, STEP_HIPS, STEP_ANKLES, STEP_FEET = 0.36, (0, 0.440, -0.010), {"l": (0.120, 0.058, 0.400), "r": (-0.105, 0.058, 0.428)}, {"l": 14, "r": -8}
STICK = (-0.060, 0.425, 0.385), (-0.015, 0.004, 0.490)
STEP_BACK = {"pelvis": -4, "spine_01": 12, "spine_02": 13, "spine_03": 10, "neck_01": -8, "Head": -14}        # bent forward (degrees)


def turn_bone(bones, tracks, name, turn):
    """Turns a bone, and everything that hangs on it. turn: in the coordinates of the figure"""
    places, i, key = pose(bones, tracks), bones.names.index(name), (name, "rotation")
    goal, before = places[i, :3, :3] @ turn, matrix(tracks[key][1][0])
    tracks[key] = (tracks[key][0], multiply(quaternion(before.T @ goal @ places[bones.parents[i], :3, :3].T), tracks[key][1]))


def sit_on_step(bones, tracks):
    """Bored: bent forward, the left arm hangs over the knee, the right hand plays with a stick"""
    def at(name): return pose(bones, tracks)[bones.names.index(name), 3, :3]
    for key, (keys, values) in tracks.items():          # only the chest and the head move a little
        if not key[0].startswith(("spine", "neck", "Head")): tracks[key] = (keys, np.repeat(values[:1], len(values), axis=0))
    keys, values = tracks["pelvis", "translation"]
    root = pose(bones, tracks)[bones.parents[bones.names.index("pelvis")]]
    tracks["pelvis", "translation"] = (keys, np.repeat(((*STEP_HIPS, 1) @ np.linalg.inv(root))[None, :3], len(values), axis=0))
    for name, degrees in STEP_BACK.items(): turn_bone(bones, tracks, name, around((1, 0, 0), degrees))
    turn_bone(bones, tracks, "Head", around((0, 0, 1), 5))
    for side in "lr":
        sign, hip, ankle = (1 if side == "l" else -1), at("thigh_" + side), np.array(STEP_ANKLES[side])
        upper, lower, way = np.linalg.norm(at("calf_" + side) - hip), np.linalg.norm(at("foot_" + side) - at("calf_" + side)), ankle - hip
        distance = np.linalg.norm(way)
        along, out = (upper ** 2 - lower ** 2 + distance ** 2) / (2 * distance), np.array([sign * 0.25, 0.7, 0.7])
        out = unit(out - unit(way) * (out @ unit(way)))
        knee = hip + unit(way) * along + out * np.sqrt(max(upper ** 2 - along ** 2, 0))
        turn_bone(bones, tracks, "thigh_" + side, rotation_between(at("calf_" + side) - hip, knee - hip))
        turn_bone(bones, tracks, "calf_" + side, rotation_between(at("foot_" + side) - knee, ankle - knee))
        for name in ("foot_" + side, "ball_" + side):         # flat on the step
            i = bones.names.index(name)
            turn_bone(bones, tracks, name, pose(bones, tracks)[i, :3, :3].T @ bones.places[i, :3, :3] @ around((0, 1, 0), STEP_FEET[side]))
        print("  knee", side, knee.round(3), "shoulder", at("upperarm_" + side).round(3), "leg", (distance / (upper + lower)).round(2))
    bones.spear = np.array(STICK[0]), unit(np.array(STICK[0]) - STICK[1])
    lay_hand(bones, tracks, "l", "knee")
    lay_hand(bones, tracks, "r", "spear")
    close_hand(bones, tracks, "r")
    for key, (keys, values) in tracks.items():
        if len(values) == 1: tracks[key] = (keys, np.repeat(values, len(bones.library.read(keys)), axis=0))
    hold_hands(bones, tracks, "hold")


def into_hand(stick, bones, tracks):
    """The stick goes through the right hand and stands on the step"""
    points, hand = stick["positions"], bones.names.index("hand_r")
    low, high = [points[np.abs(points[:, 1] - h) < 0.03].mean(axis=0) for h in (points[:, 1].min() + 0.02, points[:, 1].max() - 0.02)]
    turn = rotation_between(high - low, bones.spear[1])
    now = (points - points[points[:, 1].argmin()]) @ turn + STICK[1]
    back = np.linalg.inv(pose(bones, tracks)[hand]) @ pose(bones)[hand]
    return {**stick, "positions": now @ back[:3, :3] + back[3, :3], "normals": stick["normals"] @ turn @ back[:3, :3]}


def keys_in_hand(parts, bones, tracks):
    """The ring goes through the fist, and the keys hang straight down"""
    (point, pole), hand = KEYS, bones.names.index("hand_r")
    middle, aside = parts["key_ring"]["positions"].mean(axis=0), unit(pole * (1, 0, 1))
    turn = rotation_between(np.array([1.0, 0, 0]), aside)
    back = np.linalg.inv(pose(bones, tracks)[hand]) @ pose(bones)[hand]
    for name in ("key_ring", "keys"):
        now = (parts[name]["positions"] - middle) @ turn + point + aside * 0.031 - (0, 0.030, 0)
        parts[name] = {**parts[name], "positions": now @ back[:3, :3] + back[3, :3], "normals": parts[name]["normals"] @ turn @ back[:3, :3]}


def around(axis, degrees):
    """The rotation around an axis, for row vectors"""
    x, y, z = unit(axis) * np.sin(np.radians(degrees) / 2)
    return matrix(np.array([x, y, z, np.cos(np.radians(degrees) / 2)]))


# How far the fingers bend around the spear, from the knuckles to the tips
GRIP = {"index": (62, 78, 45), "middle": (66, 80, 45), "ring": (70, 80, 45), "pinky": (74, 78, 45), "thumb": (22, 30, 40)}


def close_hand(bones, tracks, side):
    """The fingers of a stretched hand close around something in it"""
    def at(name): return bones.places[bones.names.index(name + side), 3, :3]
    fingers, inward = at("middle_01_") - at("hand_"), -1 if side == "l" else 1
    palm = -inward * np.cross(fingers, at("index_01_") - at("pinky_01_"))
    for finger, angles in GRIP.items():
        way = at(finger + "_02_") - at(finger + "_01_")
        for k, degrees in enumerate(angles):
            i = bones.names.index(f"{finger}_0{k + 1}_{side}")
            own = np.cross(way, palm) @ bones.places[i][:3, :3].T
            key = (bones.names[i], "rotation")
            tracks[key] = (tracks[key][0], quaternion(around(own, degrees) @ bones.locals[i][:3, :3])[None])


def lay_hand(bones, tracks, side, where, start=None):
    """lap: the left hand lies on the right one. table: its edge is 0.38 m in front of the seat. hips: who stands puts the hands on the belt;
    spear: only the right hand, the left one is at the hips. palm: the left hand lies flat on a counter; keys: the right one holds them up. knee: the forearm lies on the thigh, the hand hangs over the knee. lean: one forearm lies on something beside the body, the other hand is at the hips. crossed: in front of the chest. jug: the right arm is around a jug. hold: they stay where they were at the beginning, see hold_hands. start: the pose at the beginning"""
    inward = -1 if side == "l" else 1
    chain = [bones.names.index(name + side) for name in ("upperarm_", "lowerarm_", "hand_")]
    places = pose(bones, tracks)
    def at(name): return places[bones.names.index(name + side), 3, :3]
    leg = unit(at("calf_") - at("thigh_"))
    up = unit(np.array([0, 1, 0]) - leg * leg[1])
    ahead, height, middle = LAP[side]
    wrist = at("thigh_") + leg * ahead + up * height + (inward * middle, 0, 0)
    aside, flat = np.array([-inward * 0.6, 0, -0.8]), leg + (inward * 0.9, 0, 0)
    if where == "table":
        wrist, up = np.array([-inward * 0.13, 0.87, 0.47]), np.array([0, 1.0, 0])
        aside, flat = np.array([-inward * 0.6, -0.8, 0]), np.array([inward * 0.7, 0, 1.0])
    if start is not None:
        hips = bones.names.index("spine_03" if where == "crossed" else "pelvis")
        moved = np.linalg.inv(start[hips]) @ places[hips]          # of the hips since the beginning
        turned = moved[:3, :3]
    if where == "hold":
        first_shoulder, first_elbow, first_hand = start[chain, 3, :3]
        wrist, aside = first_hand @ turned + moved[3, :3], (first_elbow - (first_shoulder + first_hand) / 2) @ turned
    if where == "hips":
        out, ahead, height = bones.hips
        wrist, up = start[bones.names.index("thigh_" + side), 3, :3] * (0, 1, 1) + (-inward * out, height, ahead), np.array([-inward * 1.0, 0.25, 0])
        aside, flat = np.array([-inward * 1.0, 0, -0.45]), np.array([inward * 0.35, -0.45, 1.0])
        wrist, up, aside, flat = wrist @ turned + moved[3, :3], up @ turned, aside @ turned, flat @ turned
    if where == "spear":            # the right hand is around it, the thumb above; the spear itself does not move
        point, pole = bones.spear
        flat = np.array([inward * 0.75, 0, 0.65])
        flat = unit(flat - pole * (flat @ pole))
        palm = unit(np.cross(pole, flat))
        if palm[0] * inward < 0: palm = -palm
        wrist, up, aside = point - (flat * 0.080 + palm * 0.032) * bones.size, -palm, np.array([-inward * 0.6, -0.8, -0.3])
    if where == "palm":             # flat on the counter beside him
        wrist, aside, flat, up = np.array(PALM), np.array([-inward * 0.6, 0.1, -0.8]), np.array([-inward * 0.35, -0.04, 0.93]), np.array([0, 1.0, 0.04])
    if where == "keys":             # the fist is around the ring, the thumb to the middle
        point, pole = KEYS
        flat = np.array([inward * 0.50, 0.22, 0.84])
        flat = unit(flat - pole * (flat @ pole))
        up = np.cross(flat, pole) * np.sign(np.cross(flat, pole)[1])
        wrist, aside = point - flat * 0.080 + up * 0.030, np.array([-inward * 0.75, -0.65, -0.3])
    if where == "jug":              # the forearm goes around it, the hand holds it from below and in front; it hangs on the hips like the jug itself
        middle = (np.array([*bones.jug, 1]) @ np.linalg.inv(bones.places[hips]) @ start[hips])[:3]
        (wrist, aside, flat, up) = middle + JUG_ARM[0], *JUG_ARM[1:]
        wrist, aside, flat, up = wrist @ turned + moved[3, :3], aside @ turned, flat @ turned, up @ turned
    if where == "knee":
        wrist, up = at("calf_") + np.array([inward * 0.010, 0.098, -0.020]), np.array([-inward * 0.45, 0.80, 0.35])
        aside, flat = np.array([-inward * 0.9, -0.3, -0.5]), np.array([inward * 0.45, -0.55, 0.70])
    if where == "lean":
        wrist, flat, up = np.array(bones.lean[1]), np.array([inward * 0.45, -0.75, 0.55]), np.array([-inward * 0.10, 0.55, 0.80])       # the hand hangs down
    if where == "crossed":          # each hand lies on the other arm
        wrist, height_of_elbow = CROSSED[side]
        wrist, flat, up = np.array(wrist) @ turned + moved[3, :3], np.array([inward * 1.0, 0.18 if side == "r" else -0.05, -0.30]) @ turned, np.array([0, 0.25, 1.0]) @ turned
    # the elbow: from the lengths of both parts of the arm; it points back and to the side
    shoulder, elbow, hand = places[chain, 3, :3]
    upper, lower, way = np.linalg.norm(elbow - shoulder), np.linalg.norm(hand - elbow), wrist - shoulder
    distance = np.linalg.norm(way)
    along = (upper ** 2 - lower ** 2 + distance ** 2) / (2 * distance)
    if where in ("lean", "crossed"):             # of all possible places the one with this height that is further outside
        reach, a = np.sqrt(max(upper ** 2 - along ** 2, 0)), unit(np.cross(way, (0, 0, 1.0)))
        b = np.cross(unit(way), a)
        height = np.clip(((bones.lean[2] if where == "lean" else height_of_elbow) - shoulder[1] - unit(way)[1] * along) / (reach * np.hypot(a[1], b[1])), -1, 1)
        both_ways = [np.arctan2(b[1], a[1]) + sign * np.arccos(height) for sign in (1, -1)]
        aside = max((a * np.cos(angle) + b * np.sin(angle) for angle in both_ways), key=lambda v: -inward * v[0])
    aside = unit(aside - unit(way) * (aside @ unit(way)))
    new_elbow = shoulder + unit(way) * along + aside * np.sqrt(max(upper ** 2 - along ** 2, 0))
    fingers = at("middle_01_") - hand
    def frame(a, b): return np.array([unit(a), unit(np.cross(a, b)), np.cross(unit(a), unit(np.cross(a, b)))])
    old_hand = frame(fingers, inward * np.cross(fingers, at("index_01_") - at("pinky_01_")))
    turns = [rotation_between(elbow - shoulder, new_elbow - shoulder), rotation_between(hand - elbow, wrist - new_elbow),
             old_hand.T @ frame(flat, up)]
    goals = [places[i, :3, :3] @ turn for i, turn in zip(chain, turns)]
    if where == "hold": goals[2] = start[chain[2], :3, :3] @ turned
    # who turns the hand turns the whole forearm, and a part of the upper arm: otherwise the wrist is wrung out like a cloth
    for k, share in ((1, 1), (0, 0.5)) if where != "hold" else ():
        rest = bones.locals[chain[k + 1]]
        change = rest[:3, :3].T @ goals[k + 1] @ goals[k].T
        part = twist(change, unit(rest[3, :3]))
        goals[k] = matrix(mix(np.array([0, 0, 0, 1.0]), quaternion(part), share)) @ goals[k]
    parent = places[bones.parents[chain[0]], :3, :3]
    for i, now in zip(chain, goals):
        before, key = matrix(tracks[bones.names[i], "rotation"][1][0]), (bones.names[i], "rotation")
        tracks[key] = (tracks[key][0], multiply(quaternion(before.T @ now @ parent.T), tracks[key][1]))
        parent = now


def take_pose(bones, tracks, file):
    """The pose that somebody has set in Blender, see pose.py. The small movements of the animation stay"""
    changes = dict(zip(file["bones"], file["changes"]))
    goals = [place @ changes[name] for name, place in zip(bones.names, bones.places)]
    for i, name in enumerate(bones.names):
        if bones.parents[i] < 0 or (name, "rotation") not in tracks: continue
        parent = goals[bones.parents[i]][:3, :3]
        turn = quaternion(matrix(tracks[name, "rotation"][1][0]).T @ goals[i][:3, :3] @ parent.T)
        tracks[name, "rotation"] = (tracks[name, "rotation"][0], multiply(turn, tracks[name, "rotation"][1]))
    hips = bones.names.index("pelvis")
    time, places = tracks["pelvis", "translation"]
    tracks["pelvis", "translation"] = (time, places - places[0] + (goals[hips] @ np.linalg.inv(goals[bones.parents[hips]]))[3, :3])


def pose(bones, tracks=None):
    """Where the bones are at the beginning of an animation, or at rest: matrices for row vectors"""
    places = []
    for i, (name, parent) in enumerate(zip(bones.names, bones.parents)):
        local = bones.locals[i].copy()
        if tracks and (name, "rotation") in tracks: local[:3, :3] = matrix(tracks[name, "rotation"][1][0])
        if tracks and (name, "translation") in tracks: local[3, :3] = tracks[name, "translation"][1][0]
        places.append(local if parent < 0 else local @ places[parent])
    return np.array(places)


def create(path, person, library, clothes, surfaces, extras, animations=ANIMATIONS, own_pose=None, hands=None, seat_front=0.20, hips=HIPS, lean=ON_CLOTH, size=1, on_skirt=("belt_end",), thick=1):
    """surfaces: for every part the picture and the roughness; extras: further parts, made out of the meshes of the person.
    Who only sits gets a skirt that lies over the legs; own_pose: made with pose.py; hands: where they are, see lay_hand"""
    bones = Bones(person, clothes)
    bones.library, bones.hips, bones.lean, bones.size = library, hips, lean, size
    if "spear" in person["parts"]:          # where the hand holds it, and its direction
        wood = person["spear/positions"]
        low, high = [wood[np.abs(wood[:, 1] - height) < 0.08].mean(axis=0) for height in (0.6, 1.4)]
        bones.spear = low + (high - low) * (SPEAR_HEIGHT - low[1]) / (high[1] - low[1]), unit(high - low)
    if "jug" in person["parts"]: bones.jug = (person["jug/positions"].min(axis=0) + person["jug/positions"].max(axis=0)) / 2
    movements = {a["name"]: movement(a, bones, library, clothes, own_pose, hands) for a in library.json["animations"] if a["name"] in animations}
    parts = {name: {key: person[f"{name}/{key}"] for key in ("positions", "normals", "uvs", "weights", "triangles")} for name in person["parts"]}
    skin = parts["skin"]
    covers = np.concatenate([np.full((1, 3), 99.0)] + [parts[name]["positions"] for name in parts if name.startswith(("toigo", "wdg", "shirt", "trousers", "robe", "doublet", "gambeson", "tunic"))])
    for name in person["swing"]: parts[name] = swing(parts[name], dict(zip(person["bones"], person["heads"])), list(person["bones"]))
    amount = np.where(np.abs(skin["positions"][:, :1]) < 0.28, 1, 0.4)      # wrists are thin
    extras(parts, dict(zip(person["bones"], person["heads"])))
    parts["skin"] = {**parts["skin"], "positions": skin["positions"] + (tuck_in(skin["positions"], unit(skin["normals"]), covers) - skin["positions"]) * amount}
    for name in {"spear", "spear_head", "hoe", "hoe_blade"} & set(parts):       # they stand on the ground, although the animation turns the root
        root = bones.names.index("root")
        back = np.linalg.inv(pose(bones, movements["Idle_Loop"])[root]) @ pose(bones)[root]
        parts[name] = {**parts[name], "positions": parts[name]["positions"] @ back[:3, :3] + back[3, :3], "normals": parts[name]["normals"] @ back[:3, :3]}
    if hands == "crossed":
        parts["shawl"], parts["fringe"] = around_arms(parts["shawl"], parts["fringe"], parts["bodice"], parts["chemise"], bones, movements["Idle_Loop"])
        parts["shawl"] = two_sides(parts["shawl"])
    if hands == "keeper": keys_in_hand(parts, bones, movements["Idle_Loop"])
    if animations == ["Sitting_Idle_Loop"]: sit_down(parts, bones, movements[animations[0]], seat_front, size, on_skirt, thick)
    if hands == "step":
        sitting = movements["Sitting_Idle_Loop"]
        parts["skirt"], parts["stick"] = two_sides(parts["skirt"], 0.003), into_hand(parts["stick"], bones, sitting)
        keys, places = sitting["pelvis", "translation"]             # now the place where he sits becomes the origin
        sitting["pelvis", "translation"] = (keys, places - ((0, STEP_SEAT, 0) @ np.linalg.inv(pose(bones)[bones.parents[bones.names.index("pelvis")], :3, :3])))
    out = Writer()
    out.json["asset"].update(generator="humans.py", copyright="CC0, people by MakeHuman, animations by Quaternius")
    primitives = []
    for name, mesh in parts.items():
        used, triangles = np.unique(mesh["triangles"], return_inverse=True)
        joints = np.argsort(-mesh["weights"][used], axis=1)[:, :4]      # four bones at most
        weights = np.take_along_axis(mesh["weights"][used], joints, axis=1)
        uvs = mesh["uvs"][used] * (1, -1) + (0, 1)
        columns = (mesh["positions"][used], unit(mesh["normals"][used]), uvs, np.array(bones.order)[joints], weights / weights.sum(axis=1, keepdims=True))
        attributes = {key: out.data(column, kind, dtype) for key, column, kind, dtype in zip(("POSITION", "NORMAL", "TEXCOORD_0", "JOINTS_0", "WEIGHTS_0"),
            columns, ("VEC3", "VEC3", "VEC2", "VEC4", "VEC4"), ("<f4", "<f4", "<f4", "u1", "<f4"))}
        # without a picture: cloth in the color of the .blend file
        image, rough = surfaces[name] if name in surfaces else (cloth(255 * np.clip(person[f"{name}/color"], 0, 1) ** (1 / 2.2)), 0.95)
        material = out.add("materials", {"name": name, "pbrMetallicRoughness": {"baseColorTexture": out.texture(image), "metallicFactor": 0, "roughnessFactor": rough}})
        primitives.append({"attributes": attributes, "indices": out.data(triangles.reshape(-1), "SCALAR", "<u4"), "material": material})
        print(f"  {name}: {len(mesh['triangles'])} triangles")

    for i, name in enumerate(bones.names):
        node = {"name": name, "translation": bones.locals[i][3, :3].tolist(), "rotation": quaternion(bones.locals[i][:3, :3]).tolist()}
        children = [k for k, parent in enumerate(bones.parents) if parent == i]
        out.add("nodes", {**node, "children": children} if children else node)
    out.json["meshes"] = [{"primitives": primitives}]
    figure = out.add("nodes", {"name": "Person", "mesh": 0, "skin": 0})
    inverse = np.linalg.inv(bones.places)
    inverse[:, :, 3] = (0, 0, 0, 1)
    out.json["skins"] = [{"joints": list(range(len(bones.names))), "skeleton": 0, "inverseBindMatrices": out.data(inverse.reshape(-1, 16), "MAT4", "<f4")}]
    out.json["scenes"], out.json["scene"] = [{"nodes": [0, figure]}], 0

    for name, tracks in movements.items():
        channels, samplers, times = [], [], {}
        for (bone, kind), (keys, values) in tracks.items():
            if keys not in times: times[keys] = out.data(library.read(keys)[:, 0], "SCALAR", "<f4")
            time = times[keys]
            if (np.abs(values - values[0]) < 0.0001).all(): values, time = values[:1], out.data(np.zeros(1), "SCALAR", "<f4")      # does not move
            channels.append({"sampler": len(samplers), "target": {"node": bones.names.index(bone), "path": kind}})
            samplers.append({"input": time, "output": out.data(values, "VEC3" if kind == "translation" else "VEC4", "<f4")})
        out.add("animations", {"name": name, "channels": channels, "samplers": samplers})
    out.save(path)
    print(f"{path}: {os.path.getsize(path) / 1e6:.1f} MB")


if __name__ == "__main__":
    pack, people, assets = Pack(sys.argv[1]), sys.argv[2], sys.argv[3]
    names = sys.argv[4:] or ["farmer", "maid", "baker", "priest", "agnes", "baxmann", "blindman", "guard", "merchant", "elsbeth", "heinrich", "farmwife", "boy", "innkeeper", "barmaid"]
    here = os.path.dirname(os.path.abspath(__file__))
    library, clothes = Model(pack.files["UAL1_Standard.glb"]), Model(pack.files["Male_Peasant.gltf"])
    brows = Image.open(f"{assets}/eyebrows/eyebrow001/eyebrow001.png")
    leather = (cloth((92, 58, 34), 0.2), 0.6)

    def eyebrows(parts):
        parts["eyebrow001"] = without_holes(finer(finer(parts["eyebrow001"])), brows)

    def farmer(parts, bones):
        eyebrows(parts)
        parts["short02"] = without_holes(parts["short02"], Image.open(f"{assets}/hair/short02/short02_diffuse.png"))
        parts["belt"] = layer(parts["wdg_mycenaean_tunic"], 0.008, left=-0.25, right=0.25, bottom=1.0, top=1.045)
        # below the tunic the trousers are narrower, otherwise they look out of it
        trousers = cut(parts["toigo_wool_pants"], (0, -1, 0), -0.80)
        covered = np.clip((trousers["positions"][:, 1:2] - 0.50) / 0.08, 0, 1)
        parts["toigo_wool_pants"] = {**trousers, "positions": trousers["positions"] - unit(trousers["normals"]) * 0.035 * covered}
        sleeves = []
        for side, sign in (("l", 1), ("r", -1)):
            to_hand = unit(bones["hand_" + side] - bones["lowerarm_" + side])
            sleeves.append(layer(cut(cut(parts["skin"], (sign, 0, 0), 0.22), -to_hand, -to_hand @ bones["hand_" + side] + 0.01), 0.009))
        parts["shirt"] = both(*sleeves)
    # own poses, made with pose.py
    def own_pose(name): return np.load(f"{people}/{name}_pose.npz") if os.path.exists(f"{people}/{name}_pose.npz") else None
    grey = (strands((116, 110, 102)), 0.85)
    old_leather = (cloth((104, 66, 40), 0.35), 0.65)
    if "baker" in names: create(os.path.join(here, "baker.glb"), np.load(f"{people}/baker.npz"), library, clothes, {
        "skin": (picture(f"{assets}/skins/old_caucasian_male/old_lightskinned_male_diffuse.png", (0.80, 0.70, 0.63)), 0.6),
        "hair": grey, "beard": grey, "eyebrows": (cloth((120, 115, 108)), 0.85), "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.3),
        "apron": old_leather, "apron_band": old_leather, "strap_l": old_leather, "strap_r": old_leather, "shoes": leather},
        lambda parts, bones: parts.update(eyebrows=without_holes(finer(finer(parts["eyebrows"])), brows)))
    def priest(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(parts["eyebrows"])), brows)
        parts["skin"] = visible_skin(parts["skin"], bones)
    rope = (twisted((176, 166, 142)), 0.9)
    if "priest" in names: create(os.path.join(here, "priest.glb"), np.load(f"{people}/priest.npz"), library, clothes, {
        "skin": (bald(picture(f"{assets}/skins/old_caucasian_male/old_lightskinned_male_diffuse.png", (0.80, 0.70, 0.63))), 0.6),
        "hair": grey, "beard": grey, "eyebrows": (cloth((120, 115, 108)), 0.85), "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.3),
        "rope": rope, "rope_end": rope, "knot_0": rope, "knot_1": rope, "knot_2": rope, "shoes": leather}, priest)
    if "agnes" in names: person = shorter_hands(np.load(f"{people}/agnes.npz"), 0.85)
    def agnes(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(parts["eyebrows"])), brows, 60)
        parts["eyelashes"] = without_holes(finer(finer(parts["eyelashes"])), Image.open(f"{assets}/eyelashes/eyelashes01/eyelashes01.png"), 110)
        # below the dress is no skin: only at its edge, at the hands and at the feet
        places = parts["skin"]["positions"]
        is_hand = (np.abs(places[:, 0]) > np.abs(bones["hand_l"][0]) - 0.05) | (on_hands(person) > 0.5)
        is_top = (places[:, 1] > parts["chemise"]["positions"][:, 1].min()) & ~is_covered(places, unit(parts["skin"]["normals"]), parts["bodice"]["positions"])
        is_visible = is_hand | (is_top & (np.abs(places[:, 0]) < 0.17)) | (places[:, 1] < bones["calf_l"][1] - 0.25)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][is_visible[parts["skin"]["triangles"]].any(axis=1)]}
    def baxmann(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(finer(parts["eyebrows"]))), Image.open(f"{assets}/eyebrows/eyebrow009/eyebrow009.png"), 70)
        # the skin only at the head, in the opening of the shirt and at the hands
        places = parts["skin"]["positions"]
        is_hand = np.abs(places[:, 0]) > np.abs(bones["hand_l"][0]) - 0.05
        is_top = (places[:, 1] > parts["shirt"]["positions"][:, 1].min()) & (np.abs(places[:, 0]) < 0.10)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][(is_hand | is_top)[parts["skin"]["triangles"]].all(axis=1)]}
        parts["trousers"] = cut(parts["trousers"], (0, -1, 0), -0.75)
        parts["shoes"] = cut(parts["shoes"], (0, -1, 0), -0.14)        # the rest is below the trousers
    brown, belt, brass = (strands((50, 37, 29)), 0.7), (cloth((64, 44, 31), 0.12), 0.6), (cloth((150, 116, 62), 0.05), 0.4)
    dress = {
        "skin": (picture(f"{assets}/skins/young_caucasian_female/young_lightskinned_female_diffuse.png", (0.90, 0.78, 0.71)), 0.55),
        "hair": brown, "hair_below": brown, "eyebrows": (cloth((44, 29, 20)), 0.85), "eyelashes": (cloth((22, 15, 12)), 0.85),
        "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "bodice": (cloth((47, 57, 42), 0.07), 0.95), "skirt": (cloth((47, 57, 42), 0.07), 0.95),
        "chemise": (cloth((190, 178, 152)), 0.95), "cuff_l": (cloth((190, 178, 152)), 0.95), "cuff_r": (cloth((190, 178, 152)), 0.95),
        "belt": belt, "belt_end": belt, "buckle": brass, "eyelets": brass, "shoes": leather}
    if "agnes" in names:
        create(os.path.join(here, "agnes.glb"), person, library, clothes, dress, agnes)
        create(os.path.join(here, "agnes_sitting.glb"), person, library, clothes, dress, agnes, ["Sitting_Idle_Loop"], own_pose("agnes"))
    if "farmer" in names: create(os.path.join(here, "farmer2.glb"), np.load(f"{people}/farmer.npz"), library, clothes, {
        "skin": (picture(f"{assets}/skins/middleage_caucasian_male/middleage_lightskinned_male_diffuse.png", (0.78, 0.68, 0.61)), 0.6),
        "toigo_wool_pants": (cloth((66, 54, 43)), 0.95), "wdg_mycenaean_tunic": (cloth((92, 84, 62)), 0.95), "shirt": (cloth((158, 148, 126)), 0.95), "shoes03": leather, "belt": leather,
        "short02": (hair(f"{assets}/hair/short02/short02_diffuse.png", (74, 54, 38)), 0.8), "eyebrow001": (cloth((58, 40, 26)), 0.8),
        "low-poly": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.3)}, farmer, ANIMATIONS + ["Sitting_Idle_Loop"], hands="table")

    ochre, dark_wool, linen = (floury((120, 84, 42)), 0.95), (floury((50, 43, 42)), 0.95), (cloth((186, 172, 144)), 0.95)
    strap, grey_hair = (cloth((58, 38, 28), 0.15), 0.6), (strands((128, 120, 109)), 0.85)
    dark_hair = (strands((60, 51, 45)), 0.8)
    if "baxmann" in names: create(os.path.join(here, "baxmann.glb"), np.load(f"{people}/baxmann.npz"), library, clothes, {
        "skin": (picture(f"{assets}/skins/old_caucasian_male/old_lightskinned_male_diffuse.png", (0.80, 0.68, 0.60)), 0.6),
        "hair": dark_hair, "hair_below": dark_hair, "hair_grey": grey_hair, "beard": grey_hair, "moustache": (strands((74, 64, 57)), 0.85), "eyebrows": (cloth((46, 37, 32)), 0.85),
        "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "doublet": ochre, "doublet_skirt": ochre, "vest": dark_wool, "vest_skirt": dark_wool,
        "shirt": linen, "collar": linen, "cuff_l": linen, "cuff_r": linen, "belt": strap, "clasps": strap, "pouch_cord": strap, "pouch": (cloth((98, 56, 36), 0.25), 0.55), "buckle": brass, "shoes": leather}, baxmann, hands="hips")

    if "blindman" in names: old_man = shorter_hands(np.load(f"{people}/blindman.npz"), 0.85)
    def blindman(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(finer(parts["eyebrows"]))), Image.open(f"{assets}/eyebrows/eyebrow009/eyebrow009.png"), 70)
        del parts["eyes"]           # below the blindfold
        places = parts["skin"]["positions"]
        is_hand = (np.abs(places[:, 0]) > np.abs(bones["hand_l"][0]) - 0.07) | (on_hands(old_man) > 0.5)
        is_top = (places[:, 1] > bones["neck_01"][1] - 0.08) & (np.abs(places[:, 0]) < 0.12)
        is_visible = is_hand | is_top | (places[:, 1] < bones["calf_l"][1] - 0.30)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][is_visible[parts["skin"]["triangles"]].all(axis=1)]}
    orange, sand, bandage = (cloth((166, 90, 42), 0.09), 0.95), (cloth((118, 102, 80), 0.06), 0.95), (cloth((186, 174, 146), 0.07), 0.95)
    if "blindman" in names: create(os.path.join(here, "blindman_sitting.glb"), old_man, library, clothes, {
        "skin": (bald(picture(f"{assets}/skins/old_caucasian_male/old_lightskinned_male_diffuse.png", (0.84, 0.72, 0.64))), 0.55),
        "eyebrows": (cloth((150, 145, 136)), 0.85), "robe": sand, "skirt": sand, "cloak": orange, "hood": orange, "blindfold": bandage, "blindfold_knot": bandage,
        "belt": strap, "belt_end": strap, "cloak_cord": strap, "sole_l": leather, "sole_r": leather, "straps_l": strap, "straps_r": strap, "ankle_strap_l": strap, "ankle_strap_r": strap,
        "hair_ring": (strands((150, 144, 134)), 0.85)}, blindman, ["Sitting_Idle_Loop"], own_pose("blindman"), "hold", seat_front=0.30)

    def guard(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(finer(parts["eyebrows"]))), Image.open(f"{assets}/eyebrows/eyebrow009/eyebrow009.png"), 70)
        places = parts["skin"]["positions"]
        is_hand = np.abs(places[:, 0]) > np.abs(bones["hand_l"][0]) - 0.09
        is_top = (places[:, 1] > parts["shirt"]["positions"][:, 1].min()) & (np.abs(places[:, 0]) < 0.10)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][(is_hand | is_top)[parts["skin"]["triangles"]].all(axis=1)]}
        parts["trousers"] = cut(parts["trousers"], (0, -1, 0), -0.75)
        parts["shoes"] = cut(parts["shoes"], (0, -1, 0), -0.14)
    if "guard" in names:
        person = shorter_hands(np.load(f"{people}/guard.npz"), 0.90)
        look = weathered(picture(f"{assets}/skins/middleage_caucasian_male/middleage_lightskinned_male_diffuse.png", (0.88, 0.75, 0.67)), person, 0.55, 0.55)
        blue_wool, beige, dark_iron, brown_hair = (cloth((62, 66, 74), 0.05), 0.95), (quilted((146, 119, 88)), 0.95), (cloth((96, 92, 88), 0.16), 0.42), (strands((76, 58, 43)), 0.8)
        create(os.path.join(here, "guard.glb"), person, library, clothes, {
            "skin": (look, 0.55), "hair": brown_hair, "hair_grey": (strands((92, 74, 57)), 0.8), "hair_below": brown_hair, "moustache": (strands((66, 48, 35)), 0.85), "eyebrows": (cloth((58, 42, 31)), 0.85),
            "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "gambeson": beige, "gambeson_skirt": beige, "coat": blue_wool, "coat_skirt": blue_wool,
            "coat_edge": strap, "shirt": linen, "collar": linen, "cuff_l": linen, "cuff_r": linen, "belt": strap, "clasps": strap, "buckle": brass, "shoes": leather,
            "helmet": dark_iron, "rivets": dark_iron, "spear_head": dark_iron, "spear": (cloth((128, 84, 48), 0.2), 0.75)}, guard, ["Idle_Loop"], hands="spear", hips=(0.222, 0.080, 0.120))

    def merchant(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(finer(parts["eyebrows"]))), Image.open(f"{assets}/eyebrows/eyebrow009/eyebrow009.png"), 70)
        places = parts["skin"]["positions"]
        elbow, hand = bones["lowerarm_l"], bones["hand_l"]
        is_arm = np.abs(places[:, 0]) > elbow[0] + (hand - elbow)[0] * 0.25
        is_top = (places[:, 1] > parts["shirt"]["positions"][:, 1].min()) & (np.abs(places[:, 0]) < 0.10)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][(is_arm | is_top)[parts["skin"]["triangles"]].all(axis=1)]}
        parts["trousers"] = cut(parts["trousers"], (0, -1, 0), -0.95)
        parts["shoes"] = cut(parts["shoes"], (0, -1, 0), -0.14)
    if "merchant" in names:
        person = shorter_hands(np.load(f"{people}/merchant.npz"), 0.88)
        look = picture(f"{assets}/skins/old_caucasian_male/old_lightskinned_male_diffuse.png", (0.86, 0.72, 0.63))
        mustard, teal, border = (cloth((172, 122, 44), 0.08), 0.95), (cloth((36, 66, 70), 0.08), 0.95), (stitched((136, 48, 38), (200, 146, 78)), 0.9)
        red_wool, pouch, curls = (cloth((138, 42, 34), 0.10), 0.95), (cloth((86, 54, 37), 0.2), 0.55), (strands((98, 74, 52)), 0.85)
        create(os.path.join(here, "merchant.glb"), person, library, clothes, {
            "skin": (weathered(look, person, 0.35, 0.40), 0.55), "hair": curls, "hair_grey": (strands((146, 124, 96)), 0.85), "hair_below": curls, "moustache": (strands((112, 90, 68)), 0.85), "beard": (strands((150, 130, 104)), 0.85),
            "eyebrows": (cloth((70, 54, 42)), 0.85), "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "doublet": mustard, "doublet_skirt": mustard, "roll_l": mustard, "roll_r": mustard,
            "gown": teal, "gown_skirt": teal, "border": border, "border_skirt": border, "cap": red_wool, "shirt": linen, "collar": linen, "cuff_l": linen, "cuff_r": linen, "trousers": (cloth((62, 40, 52)), 0.95),
            "belt": strap, "belt_end": strap, "pouch": pouch, "pouch_flap": strap, "pouch_top": strap, "pouch_strap": strap, "pouch_stud": brass, "buckle": brass, "buttons": pouch, "shoes": leather},
            merchant, ["Idle_Loop"], hands="lean", hips=(0.222, 0.060, 0.125))

    def elsbeth(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(parts["eyebrows"])), brows, 35)
        parts["eyelashes"] = without_holes(finer(finer(parts["eyelashes"])), Image.open(f"{assets}/eyelashes/eyelashes01/eyelashes01.png"), 110)
        places, elbow, hand = parts["skin"]["positions"], bones["lowerarm_l"], bones["hand_l"]
        is_arm = np.abs(places[:, 0]) > elbow[0] + (hand - elbow)[0] * 0.15
        is_top = (places[:, 1] > parts["chemise"]["positions"][:, 1].min()) & ~is_covered(places, unit(parts["skin"]["normals"]), parts["bodice"]["positions"])
        is_visible = is_arm | (is_top & (np.abs(places[:, 0]) < 0.17)) | (places[:, 1] < bones["calf_l"][1] - 0.25)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][is_visible[parts["skin"]["triangles"]].any(axis=1)]}
        # the picture lies flat on the bodice: its left half in front, its right half at the back
        bodice = parts["bodice"]
        x, y = bodice["positions"][:, 0], bodice["positions"][:, 1]
        parts["bodice"] = {**bodice, "uvs": np.c_[(x + 0.5) / 2 + 0.5 * (bodice["normals"][:, 2] < 0), (y - 0.75)]}
    if "elsbeth" in names:
        person = shorter_hands(np.load(f"{people}/elsbeth.npz"), 0.88)
        look = picture(f"{assets}/skins/young_caucasian_female/young_lightskinned_female_diffuse.png", (0.93, 0.80, 0.70))
        wine, apron, cream = (98, 38, 42), (floury((166, 148, 120)), 0.95), (cloth((196, 182, 152), 0.07), 0.95)
        blond, cord = (strands((176, 132, 78)), 0.65), (cloth((92, 62, 42), 0.1), 0.8)
        create(os.path.join(here, "elsbeth.glb"), person, library, clothes, {
            "skin": (freckled(look, person), 0.55), "hair": blond, "hair_below": blond, "hair_around": (strands((188, 144, 88)), 0.65), "braid": (strands((188, 144, 88)), 0.65), "strands": blond, "braid_band": cord,
            "eyebrows": (cloth((124, 90, 58)), 0.85), "eyelashes": (cloth((34, 24, 18)), 0.85), "eyes": (muted(picture(f"{assets}/eyes/materials/green_eye.png", size=256)), 0.25),
            "bodice": (flour_in_front(wine), 0.95), "skirt": (cloth(wine, 0.08), 0.95), "chemise": cream, "cuff_l": cream, "cuff_r": cream, "lacing_gap": (cloth((52, 22, 24)), 0.95), "lacing": cord, "eyelets": brass,
            "apron": apron, "apron_band": apron, "knot": apron, "band_ends": apron, "shoes": leather}, elsbeth, ["Idle_Loop"], hands="lean", hips=(0.185, 0.050, 0.155), lean=ON_COUNTER)

    def heinrich(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(finer(parts["eyebrows"]))), Image.open(f"{assets}/eyebrows/eyebrow009/eyebrow009.png"), 30)
        places = parts["skin"]["positions"]
        is_arm = np.abs(places[:, 0]) > bones["lowerarm_l"][0] - 0.06
        is_top = (places[:, 1] > bones["neck_01"][1] - 0.20) & (np.abs(places[:, 0]) < 0.10) & (places[:, 2] > bones["neck_01"][2] - 0.10)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][(is_arm | is_top)[parts["skin"]["triangles"]].all(axis=1)]}
        parts["trousers"] = cut(parts["trousers"], (0, -1, 0), -0.80)
        parts["shoes"] = cut(parts["shoes"], (0, -1, 0), -0.14)
    if "heinrich" in names:
        person = shorter_hands(np.load(f"{people}/heinrich.npz"), 0.92)
        look = picture(f"{assets}/skins/old_caucasian_male/old_lightskinned_male_diffuse.png", (0.84, 0.68, 0.60))
        brown_wool, coarse, iron = (cloth((92, 68, 51), 0.10), 0.95), (cloth((168, 152, 122), 0.09), 0.95), (cloth((84, 76, 70), 0.25), 0.55)
        grizzled, silver, whiskers = (strands((102, 92, 78)), 0.9), (strands((150, 138, 118)), 0.85), (strands((116, 99, 80)), 0.85)
        create(os.path.join(here, "heinrich.glb"), person, library, clothes, {
            "skin": (weathered(look, person, 0.60, 0.0), 0.6), "hair_below": grizzled, "hair": grizzled, "hair_light": silver, "beard_below": grizzled, "beard": grizzled, "beard_light": silver, "moustache": whiskers, "whiskers": whiskers,
            "eyebrows": (cloth((96, 78, 60)), 0.85), "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "tunic": brown_wool, "tunic_skirt": brown_wool, "shirt": coarse, "shirt_skirt": coarse, "collar": coarse,
            "roll_l": coarse, "roll_r": coarse, "bow": (cloth((150, 132, 100)), 0.95), "belt": (cloth((88, 54, 36), 0.2), 0.75), "belt_end": (cloth((88, 54, 36), 0.2), 0.75), "buckle": iron, "shoes": leather,
            "hoe": (cloth((146, 106, 66), 0.2), 0.75), "hoe_blade": iron}, heinrich, ["Idle_Loop"], hands="lean", hips=(0.235, 0.060, 0.135), lean=ON_HOE)

    def farmwife(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(parts["eyebrows"])), brows, 30)
        del parts["eyelashes"]
        places, elbow, hand = parts["skin"]["positions"], bones["lowerarm_l"], bones["hand_l"]
        is_arm = np.abs(places[:, 0]) > elbow[0] + (hand - elbow)[0] * 0.10
        is_top = (places[:, 1] > parts["chemise"]["positions"][:, 1].min()) & ~is_covered(places, unit(parts["skin"]["normals"]), parts["bodice"]["positions"])
        is_visible = is_arm | (is_top & (np.abs(places[:, 0]) < 0.17)) | (places[:, 1] < bones["calf_l"][1] - 0.25)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][is_visible[parts["skin"]["triangles"]].any(axis=1)]}
    if "farmwife" in names:
        person = shorter_hands(np.load(f"{people}/farmwife.npz"), 0.90)
        look = picture(glob.glob(f"{assets}/skins/old_caucasian_female/*diffuse*.png")[0], (0.88, 0.76, 0.69))
        moss, shawl, scarf, coarse = (cloth((70, 74, 44), 0.10), 0.95), (cloth((74, 56, 48), 0.10), 0.95), (cloth((158, 142, 112), 0.08), 0.95), (cloth((146, 131, 102), 0.08), 0.95)
        dark_grey = (strands((98, 88, 76)), 0.85)
        create(os.path.join(here, "farmwife.glb"), person, library, clothes, {
            "skin": (red_cheeks(look, person, 0.45), 0.6), "hair": dark_grey, "hair_light": (strands((113, 102, 88)), 0.85), "hair_below": dark_grey, "strands": dark_grey, "eyebrows": (cloth((92, 80, 67)), 0.85),
            "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "bodice": moss, "skirt": moss, "roll_l": moss, "roll_r": moss, "chemise": coarse, "cuff_l": coarse, "cuff_r": coarse, "lacing_gap": (cloth((40, 42, 26)), 0.95),
            "lacing": coarse, "eyelets": coarse, "apron": (dirty((142, 126, 97)), 0.95), "apron_band": coarse, "shawl": shawl, "fringe": shawl, "scarf": scarf, "scarf_ends": scarf, "shoes": leather}, farmwife, ["Idle_Loop"], hands="crossed")

    def boy(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(parts["eyebrows"])), brows, 30)
        parts["shoes"] = cut(parts["shoes"], (0, -1, 0), -0.10)
        parts["trousers"] = cut(parts["trousers"], (0, -1, 0), -bones["calf_l"][1] - 0.060)          # further up the tunic lies over them
    if "boy" in names:
        person = np.load(f"{people}/boy.npz")
        look = picture(f"{assets}/skins/young_caucasian_male/young_lightskinned_male_diffuse.png", (0.97, 0.86, 0.79))
        moss, coarse, brown_wool, other = (cloth((72, 76, 40), 0.14), 0.95), (cloth((166, 146, 114), 0.12), 0.95), (cloth((88, 66, 48), 0.14), 0.95), (cloth((104, 84, 70), 0.14), 0.95)
        hemp, thread, straw = (twisted((168, 138, 96)), 0.9), (cloth((172, 144, 104)), 0.95), (strands((154, 121, 75)), 0.85)
        create(os.path.join(here, "boy_sitting.glb"), person, library, clothes, {
            "skin": (red_cheeks(freckled(look, person, 220), person, 0.20), 0.6), "hair_below": (strands((132, 101, 60)), 0.85), "hair": straw, "hair_light": (strands((166, 131, 82)), 0.85), "eyebrows": (cloth((142, 108, 66)), 0.85),
            "eyes": (picture(f"{assets}/eyes/materials/blue_eye.png", (0.80, 0.76, 0.70), size=256), 0.25), "tunic": moss, "skirt": moss, "fray": moss, "hem_fray": moss, "shirt": coarse, "collar": coarse, "cuff_fray": coarse, "trousers": brown_wool,
            "chest_patch": other, "skirt_patches": other, "knee_patch": other, "chest_patch_seams": thread, "skirt_patches_seams": thread, "knee_patch_seams": thread,
            "rope_0": hemp, "rope_1": hemp, "knot": hemp, "rope_ends": hemp, "cord_l": thread, "cord_r": thread, "bow_l": thread, "bow_r": thread, "shoes": leather, "stick": (cloth((150, 112, 72), 0.25), 0.8)},
            boy, ["Sitting_Idle_Loop"], hands="step", seat_front=0.042, size=0.72, on_skirt=("rope_ends", "skirt_patches", "skirt_patches_seams", "hem_fray"), thick=1.42)

    def innkeeper(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(finer(parts["eyebrows"]))), Image.open(f"{assets}/eyebrows/eyebrow009/eyebrow009.png"), 48)
        places = parts["skin"]["positions"]
        is_arm = np.abs(places[:, 0]) > bones["lowerarm_l"][0] + (bones["hand_l"] - bones["lowerarm_l"])[0] * 0.30
        is_top = (places[:, 1] > parts["shirt"]["positions"][:, 1].min()) & (np.abs(places[:, 0]) < 0.10)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][(is_arm | is_top)[parts["skin"]["triangles"]].all(axis=1)]}
        parts["trousers"] = cut(parts["trousers"], (0, -1, 0), -0.80)
        parts["shoes"] = cut(parts["shoes"], (0, -1, 0), -0.14)
        # the gown hangs from the chest: above the belt it moves like the upper part, and like the doublet below it
        cloth_above = np.concatenate([parts["gown"]["positions"], parts["doublet"]["positions"]]), np.concatenate([parts["gown"]["weights"], parts["doublet"]["weights"]])
        for name in ("gown_skirt", "border_skirt", "studs_skirt"):
            points = parts[name]["positions"]
            near = np.array([((cloth_above[0] - p) ** 2).sum(axis=1).argmin() for p in points])
            share = np.clip((points[:, 1:2] - bones["spine_01"][1] + 0.02) / 0.10, 0, 1)
            parts[name] = four_bones({**parts[name], "weights": parts[name]["weights"] * (1 - share) + cloth_above[1][near] * share})
    if "innkeeper" in names:
        person = shorter_hands(np.load(f"{people}/innkeeper.npz"), 0.90)
        look = picture(f"{assets}/skins/middleage_caucasian_male/middleage_lightskinned_male_diffuse.png", (0.95, 0.83, 0.75))
        rust, green, braid, cream = (cloth((132, 52, 36), 0.10), 0.95), (cloth((52, 60, 44), 0.10), 0.95), (cloth((106, 80, 50), 0.12), 0.9), (cloth((186, 170, 138), 0.08), 0.95)
        dark_hair, grey_hair, iron = (strands((74, 56, 42)), 0.8), (strands((122, 106, 88)), 0.85), (cloth((122, 112, 102), 0.18), 0.40)
        create(os.path.join(here, "innkeeper.glb"), person, library, clothes, {
            "skin": (weathered(look, person, 0.28, 0.35), 0.55), "hair": dark_hair, "hair_below": dark_hair, "hair_grey": grey_hair, "beard_below": dark_hair, "beard": dark_hair, "beard_grey": grey_hair, "eyebrows": (cloth((82, 62, 46)), 0.85),
            "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "doublet": rust, "doublet_skirt": rust, "gown": green, "gown_skirt": green, "border": braid, "border_skirt": braid, "shirt": cream, "collar": cream,
            "cuff_l": cream, "cuff_r": cream, "trousers": (cloth((56, 48, 42)), 0.95), "belt": strap, "belt_end": strap, "buckle": brass, "buttons": brass, "studs": brass, "studs_skirt": brass, "shoes": leather, "key_ring": iron, "keys": iron},
            innkeeper, ["Idle_Loop"], hands="keeper")

    def barmaid(parts, bones):
        parts["eyebrows"] = without_holes(finer(finer(parts["eyebrows"])), brows, 30)
        del parts["eyelashes"]
        places, elbow, hand = parts["skin"]["positions"], bones["lowerarm_l"], bones["hand_l"]
        is_arm = np.abs(places[:, 0]) > elbow[0] + (hand - elbow)[0] * 0.05
        is_top = (places[:, 1] > parts["chemise"]["positions"][:, 1].min()) & ~is_covered(places, unit(parts["skin"]["normals"]), parts["bodice"]["positions"])
        is_visible = is_arm | (is_top & (np.abs(places[:, 0]) < 0.12)) | (places[:, 1] < bones["calf_l"][1] - 0.25)
        parts["skin"] = {**parts["skin"], "triangles": parts["skin"]["triangles"][is_visible[parts["skin"]["triangles"]].any(axis=1)]}
    if "barmaid" in names:
        person = shorter_hands(np.load(f"{people}/barmaid.npz"), 0.90)
        look = picture(f"{assets}/skins/middleage_caucasian_female/middleage_lightskinned_female_diffuse.png", (0.90, 0.78, 0.70))
        wine, coarse, kerchief = (cloth((92, 40, 43), 0.12), 0.95), (cloth((160, 143, 112), 0.08), 0.95), (cloth((170, 156, 128), 0.08), 0.95)
        black, clay, iron = (strands((60, 48, 40)), 0.8), (cloth((140, 84, 52), 0.14), 0.6), (cloth((74, 64, 56), 0.2), 0.45)
        create(os.path.join(here, "barmaid.glb"), person, library, clothes, {
            "skin": (red_cheeks(look, person, 0.40), 0.6), "hair": black, "hair_light": (strands((96, 84, 74)), 0.85), "hair_below": black, "strands": black, "eyebrows": (cloth((66, 52, 42)), 0.85),
            "eyes": (picture(f"{assets}/eyes/materials/brown_eye.png", size=256), 0.25), "bodice": wine, "skirt": wine, "roll_l": wine, "roll_r": wine, "chemise": coarse, "cuff_l": coarse, "cuff_r": coarse, "lacing": strap,
            "apron": (dirty((158, 140, 108), count=11, dirt=(150, 104, 54), seed=4), 0.95), "apron_band": coarse, "belt": strap, "buckle": brass, "pouch": (cloth((70, 46, 34), 0.25), 0.55), "pouch_cord": strap, "key": iron, "key_strap": leather,
            "towel": coarse, "towel_stripes": (cloth((140, 74, 62), 0.10), 0.95), "scarf": kerchief, "scarf_ends": kerchief, "jug": clay, "jug_handle": clay, "jug_glaze": (cloth((96, 48, 30), 0.10), 0.25), "shoes": leather}, barmaid, ["Idle_Loop"], hands="jug")

    def maid(parts, bones):
        eyebrows(parts)
        parts["toigo_long_full_skirt"] = swing(parts["toigo_long_full_skirt"], bones, list(bones))
        parts["apron"] = layer(parts["toigo_long_full_skirt"], 0.012, left=-0.15, right=0.15, bottom=0.32, front=-0.02)
        parts["belt"] = layer(parts["toigo_long_full_skirt"], 0.014, bottom=0.90)
        parts["bodice"] = layer(parts["toigo_fisherman_sweater"], 0.007, left=-0.2, right=0.2, bottom=0.92, top=1.13)
        parts["toigo_fisherman_sweater"] = cut(parts["toigo_fisherman_sweater"], (0, 1, 0), 0.91)      # nothing of it below the skirt
        parts["kerchief"] = kerchief(parts["skin"])
        parts["braid01"] = cut(parts["braid01"], (0, -1, 0), -1.39)
    if "maid" in names: create(os.path.join(here, "maid2.glb"), np.load(f"{people}/maid.npz"), library, clothes, {
        "skin": (picture(f"{assets}/skins/young_caucasian_female/young_lightskinned_female_diffuse.png", (0.84, 0.75, 0.69)), 0.6),
        "toigo_fisherman_sweater": (cloth((150, 141, 122)), 0.95), "bodice": (cloth((56, 62, 48)), 0.95), "kerchief": (cloth((165, 156, 136)), 0.95), "toigo_long_full_skirt": (cloth((84, 46, 38)), 0.95), "shoes03": leather,
        "apron": (cloth((158, 150, 132)), 0.95), "belt": leather,
        "braid01": (hair(f"{assets}/hair/braid01/braid01_diffuse.png", (96, 66, 42)), 0.7), "eyebrow001": (cloth((70, 48, 30)), 0.8),
        "low-poly": (picture(f"{assets}/eyes/materials/grey_eye.png", (0.75, 0.68, 0.58), size=256), 0.3)}, maid)
