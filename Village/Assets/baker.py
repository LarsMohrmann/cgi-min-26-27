# The clothes, the hair and the beard of the baker: a first draft, made by code. Everything can be replaced by hand in the .blend file.
# Used by makehuman.py. Blender: z is up, the person looks along -y. Meters.
import math, os
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree


def surface(*things, width=9.0):
    """What Blender shows of these meshes, for rays. width: without what is further to the side (the arms)"""
    vertices, faces = [], []
    graph = bpy.context.evaluated_depsgraph_get()
    for thing in things:
        mesh = thing.evaluated_get(graph).to_mesh()
        start = len(vertices)
        vertices += [thing.matrix_world @ v.co for v in mesh.vertices]
        faces += [[start + i for i in p.vertices] for p in mesh.polygons if abs((thing.matrix_world @ p.center).x) < width]
    return BVHTree.FromPolygons(vertices, faces)


def new_thing(name, vertices, faces, uvs, color, thickness=0.0, **properties):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in vertices], [], faces)
    layer = mesh.uv_layers.new(name="UVMap")
    for loop in mesh.loops: layer.data[loop.index].uv = uvs[loop.vertex_index]
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(thing)
    for face in mesh.polygons: face.use_smooth = True
    paint(thing, color)
    if thickness:
        solid = thing.modifiers.new("Thickness", "SOLIDIFY")
        solid.thickness, solid.offset = thickness, 1
    for key, value in properties.items(): thing[key] = value
    return thing


def paint(thing, color):
    material = bpy.data.materials.new(thing.name)
    material.use_nodes = True
    surface_node = next(n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    surface_node.inputs["Base Color"].default_value = (*color, 1)
    surface_node.inputs["Roughness"].default_value = 0.9
    material.diffuse_color = (*color, 1)
    thing.data.materials.clear()
    thing.data.materials.append(material)


def turn_outside(thing, middle):
    """The engine only draws the front of a face"""
    if sum((face.center - middle).dot(face.normal) * face.area for face in thing.data.polygons) < 0: thing.data.flip_normals()
    return thing


def grid(rows, columns, closed):
    """Faces between rows of vertices"""
    faces = []
    for r in range(rows - 1):
        for c in range(columns if closed else columns - 1):
            a, b = r * columns + c, r * columns + (c + 1) % columns
            faces.append((a, b, b + columns, a + columns))
    return faces


def ring(name, below, middle, axis, profile, color, columns=48, reach=0.5, smooth=4, **properties):
    """A closed band around an arm, the waist or the head. profile: (place along the axis, distance to what is below)"""
    axis = axis.normalized()
    side = axis.cross(Vector((0, 1, 0))).normalized()
    front = side.cross(axis)
    vertices, uvs = [], []
    for r, (along, distance) in enumerate(profile):
        start = middle + axis * along
        ways = [side * math.cos(2 * math.pi * c / columns) + front * math.sin(2 * math.pi * c / columns) for c in range(columns)]
        hits = [below.ray_cast(start + out * reach, -out, reach)[0] for out in ways]
        radius = np.array([(hit - start).length if hit else 0.05 for hit in hits])
        for _ in range(smooth): radius = np.maximum(radius, (np.roll(radius, 1) + np.roll(radius, -1)) / 2)      # bridges small dents
        for c, out in enumerate(ways):
            vertices.append(start + out * (radius[c] + distance))
            uvs.append((c / columns * 2, r * 0.1))
    return turn_outside(new_thing(name, vertices, grid(len(profile), columns, True), uvs, color, **properties), middle)


def shirt(thing, body, bones, bottom, color=(0.36, 0.31, 0.23)):
    """A wide linen shirt: open at the neck, sleeves rolled up, and folds from a short cloth simulation"""
    thing.name = "shirt"
    paint(thing, color)
    neck = bones["neck_01"].head_local
    loose = bmesh.new()
    loose.from_mesh(thing.data)
    bmesh.ops.subdivide_edges(loose, edges=loose.edges[:], cuts=1, use_grid_fill=True, smooth=0.5)
    loose.normal_update()
    for v in loose.verts: v.co += v.normal * 0.012
    loose.to_mesh(thing.data)
    loose.free()
    for modifier in list(thing.modifiers): thing.modifiers.remove(modifier)
    pins = thing.vertex_groups.new(name="pins")
    for v in thing.data.vertices:
        p = v.co
        at_neck = max(0, 1 - (p - neck).length / 0.16)
        at_waist = max(0, 1 - abs(p.z - bones["spine_01"].head_local.z) / 0.04)
        at_cuff = max(max(0, 1 - abs((p - bones["lowerarm_" + s].head_local).dot((bones["hand_" + s].head_local - bones["lowerarm_" + s].head_local).normalized()) - 0.07) / 0.03) if (p.x > 0) == (s == "l") and abs(p.x) > 0.25 else 0 for s in "lr")
        pins.add([v.index], min(1, 2 * max(at_neck, at_waist, at_cuff)), "REPLACE")
    collision = body.modifiers.new("Collision", "COLLISION")
    body.collision.thickness_outer = 0.004
    cloth = thing.modifiers.new("Cloth", "CLOTH")
    settings = cloth.settings
    settings.vertex_group_mass, settings.quality, settings.mass = "pins", 6, 0.25
    settings.shrink_min = -0.10         # more cloth than necessary: it has to fold
    settings.bending_stiffness = 0.3
    cloth.collision_settings.distance_min = 0.004
    cloth.point_cache.frame_end = 30
    for frame in range(1, 31): bpy.context.scene.frame_set(frame)
    done = bpy.data.meshes.new_from_object(thing.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    thing.modifiers.clear()
    old, thing.data = thing.data, done
    body.modifiers.remove(collision)
    bpy.context.scene.frame_set(1)

    # cut off what is too much: clean edges
    cut = bmesh.new()
    cut.from_mesh(thing.data)
    for side in "lr":
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        direction = (hand - elbow).normalized()
        arm = [f for f in cut.faces if abs(f.calc_center_median().x) > 0.27 and (f.calc_center_median().x > 0) == (elbow.x > 0)]
        geometry = list({v for f in arm for v in f.verts}) + list({e for f in arm for e in f.edges}) + arm
        bmesh.ops.bisect_plane(cut, geom=geometry, plane_co=elbow + direction * 0.07, plane_no=direction, clear_outer=True)
    everything = lambda: cut.verts[:] + cut.edges[:] + cut.faces[:]
    bmesh.ops.bisect_plane(cut, geom=everything(), plane_co=neck + Vector((0, 0.03, 0.022)), plane_no=Vector((0, -0.75, 1)).normalized(), clear_outer=True)     # deeper in front
    bmesh.ops.bisect_plane(cut, geom=everything(), plane_co=Vector((0, 0, bottom)), plane_no=Vector((0, 0, -1)), clear_outer=True)       # tucked into the trousers
    cut.to_mesh(thing.data)
    cut.free()
    for face in thing.data.polygons: face.use_smooth = True


def apron(below, bones, color):
    """Leather, one piece: a bib on the chest, below the waist around the hips. It hangs, so it does not go in again below the belly."""
    waist, top, bottom = bones["spine_01"].head_local.z + 0.03, bones["spine_03"].head_local.z + 0.17, bones["calf_l"].head_local.z - 0.04
    rows, columns = 60, 41
    axis = Vector((0, bones["pelvis"].head_local.y, 0))
    distance = np.zeros((rows, columns))
    heights = np.linspace(top, bottom, rows)
    angles = np.zeros((rows, columns))
    for r, z in enumerate(heights):
        if z > waist: half = 0.50 + 0.62 * ((top - z) / (top - waist)) ** 2.5
        else: half = 1.12 + 0.13 * min(1, (waist - z) / 0.15)
        for c in range(columns):
            angle = angles[r, c] = half * (c / (columns - 1) * 2 - 1)
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            start = Vector((axis.x, axis.y, z)) + out * 0.7
            hit = below.ray_cast(start, -out, 0.7)[0]
            distance[r, c] = (hit - Vector((axis.x, axis.y, z))).length if hit else 0
        if z < waist and r: distance[r] = np.maximum(distance[r], distance[r - 1] * 0.9985)
    for _ in range(4):          # leather is stiff
        padded = np.pad(distance, 1, mode="edge")
        smooth = (padded[:-2, 1:-1] + padded[2:, 1:-1] + padded[1:-1, :-2] + padded[1:-1, 2:]) / 4
        distance = np.maximum(distance, smooth)
    vertices, uvs = [], []
    for r, z in enumerate(heights):
        for c in range(columns):
            angle = angles[r, c]
            down = max(0, waist - z)
            fold = 0.022 * min(1, down / 0.35) * math.sin(angle * 7 + 0.8 + noise.noise((angle * 2, z * 3, 0)))
            far = distance[r, c] + 0.012 + fold + 0.006 * noise.noise((angle * 4, z * 9, 3))
            vertices.append((axis.x + math.sin(angle) * far, axis.y - math.cos(angle) * far, z))
            uvs.append((angle * 0.3 + 0.5, z))
    return new_thing("apron", vertices, [f[::-1] for f in grid(rows, columns, False)], uvs, color, thickness=0.004, swing=1)


def strap(name, below, corners, width, color):
    """A band that lies on the clothes along a way"""
    points = []
    for a, b in zip(corners, corners[1:]): points += [a.lerp(b, t / 12) for t in range(12)]
    points.append(corners[-1])
    placed = []
    for p in points:
        place, normal, _, _ = below.find_nearest(p)
        placed.append((place, normal))
    for _ in range(8): placed = [placed[0]] + [(placed[i - 1][0] * 0.25 + placed[i][0] * 0.5 + placed[i + 1][0] * 0.25, (placed[i - 1][1] + placed[i][1] + placed[i + 1][1]).normalized()) for i in range(1, len(placed) - 1)] + [placed[-1]]
    vertices, uvs = [], []
    for i, (place, normal) in enumerate(placed):
        along = placed[min(i + 1, len(placed) - 1)][0] - placed[max(i - 1, 0)][0]
        side = along.cross(normal).normalized() * width / 2
        vertices += [place + normal * 0.012 - side, place + normal * 0.012 + side]
        uvs += [(0, i * 0.03), (0.05, i * 0.03)]
    return new_thing(name, vertices, grid(len(placed), 2, False), uvs, color, thickness=0.004)


def hairs(name, body, where, thickness, color, drop=None):
    """Hair as a solid shape: the skin at this place, moved outwards. where: function of a vertex, positive = here is hair.
    thickness and drop: functions of the place"""
    shape = bmesh.new()
    shape.from_mesh(body.data)
    field = shape.verts.layers.float.new("where")
    for v in shape.verts: v[field] = where(v.co, v.index)
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if not any(v[field] > 0 for v in f.verts)], context="FACES")
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not v.link_faces], context="VERTS")
    for _ in range(2): bmesh.ops.subdivide_edges(shape, edges=shape.edges[:], cuts=1, use_grid_fill=True, smooth=1.0)
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if sum(v[field] for v in f.verts) < 0], context="FACES")
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not v.link_faces], context="VERTS")
    shape.normal_update()
    edge = [v.co.copy() for v in shape.verts if v.is_boundary]
    tree = KDTree(len(edge))
    for i, p in enumerate(edge): tree.insert(p, i)
    tree.balance()
    moves = []
    for v in shape.verts:
        to_edge = tree.find(v.co)[2]
        amount = min(1, to_edge / 0.022)
        amount = amount * (2 - amount)
        angle = math.atan2(v.co.x, -(v.co.y + 0.02))
        # locks: grooves that run down, not quite straight
        lock = math.sin(angle * 26 + 2.5 * noise.noise(v.co * 14) + 5 * noise.noise(v.co * 5)) * 0.0035 + math.sin(angle * 61 + 4 * noise.noise(v.co * 25)) * 0.0013
        far = thickness(v.co)
        move = v.normal * ((far + lock * (far / 0.02)) * amount + 0.001)
        if drop: move += drop(v.co, lock) * amount
        moves.append(move)
    for v, move in zip(shape.verts, moves): v.co += move
    vertices = [v.co.copy() for v in shape.verts]
    shape.verts.index_update()
    faces = [[v.index for v in f.verts] for f in shape.faces]
    uvs = [(math.atan2(v.x, -(v.y + 0.02)) * 0.8, v.z * 1.2) for v in vertices]
    shape.free()
    thing = new_thing(name, vertices, faces, uvs, color, bone="head")
    thing.modifiers.new("Fewer triangles", "DECIMATE").ratio = 0.4
    return thing


def cap_edge(angle):
    """Height of the lower edge of the cap: higher at the forehead (angle 0)"""
    return 0.022 - 0.041 * (1 - math.cos(angle)) / 2


def cap(middle, size, color):
    """A linen cap: a rolled edge, above it soft cloth that falls a little to the back"""
    columns, vertices, uvs = 56, [], []
    rows = 22
    for r in range(rows):
        t = r / (rows - 1)
        for c in range(columns):
            angle = 2 * math.pi * c / columns
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            edge = cap_edge(angle)
            if t < 0.18:        # the roll
                k = t / 0.18
                height, wide = edge + 0.030 * k, 1.06 + 0.075 * math.sin(math.pi * k)
                around = math.sqrt(max(0.05, 1 - min(0.95, max(0, height / size.z)) ** 2))
            else:
                k = (t - 0.18) / 0.82
                height = edge + 0.030 + (size.z * 1.13 - edge - 0.030) * math.sin(k * math.pi / 2)
                around = max(0, math.cos(k * math.pi / 2)) ** 0.62
                wide = 1.07 + 0.05 * math.sin(math.pi * k)
            fold = 1 + (0.030 * noise.noise((out.x * 2.6, out.y * 2.6, k * 2.2)) + 0.020 * noise.noise((out.x * 6, out.y * 6, k * 3 + 9))) * (1 if t >= 0.18 else 0.3) * min(1, 4 * (1 - t))
            place = Vector((out.x * size.x * around * wide * fold, out.y * size.y * around * wide * fold, height * (1 + 0.5 * (fold - 1))))
            if t >= 0.18: place += Vector((0.006 * k, 0.018 * k * k, -0.012 * k * max(0, out.y)))
            vertices.append(middle + place)
            uvs.append((c / columns * 2, t))
    return turn_outside(new_thing("cap", vertices, grid(rows, columns, True), uvs, color, bone="head"), middle)


def finish_body(body):
    """The shape keys of MakeHuman are not needed any more"""
    body.shape_key_add(name="all", from_mix=True)
    final = [v.co.copy() for v in body.data.shape_keys.key_blocks["all"].data]
    body.shape_key_clear()
    for v, p in zip(body.data.vertices, final): v.co = p


class Head:
    """Where the parts of the head are: the vertex groups of MakeHuman know it"""
    def __init__(self, body):
        self.body = body
        self.inside, self.lips, self.ears, self.scalp = [self.group(name) for name in ("body", "lips", "ears", "scalp")]
        mouth, ear = self.place(self.lips), self.place(self.ears)
        self.top = self.place(self.scalp)[:, 2].max()
        self.mouth_top, self.mouth_bottom, self.mouth_front = mouth[:, 2].max(), mouth[:, 2].min(), mouth[:, 1].min()
        self.ear_front, self.ear_bottom, self.ear_middle = ear[:, 1].min(), ear[:, 2].min(), ear[:, 2].mean()

    def group(self, name):
        index = self.body.vertex_groups[name].index
        return {v.index for v in self.body.data.vertices if any(g.group == index and g.weight > 0.3 for g in v.groups)}

    def place(self, indices):
        return np.array([self.body.data.vertices[i].co for i in indices])


def beard(body, head, neck, color, thick, chin, fall):
    """thick: on the cheeks; chin: so much more on the chin; fall: how far it hangs down there"""
    def is_beard(p, index):
        if index not in head.inside or index in head.lips or index in head.ears: return -0.01
        t = min(1, max(0, (p.y - head.mouth_front) / (head.ear_front - head.mouth_front)))
        upper = head.mouth_top + 0.012 + (head.ear_middle - head.mouth_top) * t ** 1.6          # from below the nose to the ears
        return min(upper - p.z, head.ear_front + 0.006 - p.y, p.z - (head.mouth_bottom - 0.080), 0.01)
    def thickness(p): return thick + chin * max(0, 1 - abs(p.x) / 0.06) * (1 if p.z < head.mouth_bottom else 0.35)
    def falls(p, lock):
        amount = max(0, min(1, (head.mouth_bottom - p.z) / 0.035)) * max(0, 1 - (p.x / 0.075) ** 2) * max(0, min(1, (0.02 - p.y) / 0.05))
        return Vector((0, -fall / 6, -fall - lock * 2)) * amount
    hairs("beard", body, is_beard, thickness, color, falls)


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    linen, leather = (0.36, 0.31, 0.23), (0.20, 0.09, 0.04)
    paint(parts["toigo_wool_pants"], (0.09, 0.065, 0.045))
    parts["toigo_wool_pants"].name = "trousers"
    paint(parts["shoes03"], (0.07, 0.04, 0.025))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow001"], (0.35, 0.33, 0.30))
    parts["eyebrow001"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    skin = surface(body)
    trousers_top = max((parts["toigo_wool_pants"].matrix_world @ v.co).z for v in parts["toigo_wool_pants"].data.vertices)
    shirt(parts["toigo_fisherman_sweater"], body, bones, trousers_top - 0.03)
    clothes = surface(body, parts["toigo_fisherman_sweater"], parts["toigo_wool_pants"], width=0.21)
    for side in "lr":
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("cuff_" + side, skin, elbow, hand - elbow, [(0.035, 0.010), (0.040, 0.021), (0.055, 0.025), (0.070, 0.022), (0.078, 0.018), (0.088, 0.024), (0.102, 0.020), (0.107, 0.010), (0.104, 0.002)], linen, reach=0.10)
    apron(clothes, bones, leather)
    waist = Vector((0, bones["pelvis"].head_local.y, bones["spine_01"].head_local.z + 0.03))
    ring("apron_band", surface(bpy.data.objects["apron"], parts["toigo_fisherman_sweater"], parts["toigo_wool_pants"], width=0.23), waist, Vector((0, 0, 1)), [(-0.018, 0.002), (-0.015, 0.007), (0.015, 0.007), (0.018, 0.002)], leather, 72)
    ring("collar", surface(body, parts["toigo_fisherman_sweater"]), bones["neck_01"].head_local + Vector((0, 0.012, 0.004)), Vector((0, -0.55, 1)),
        [(-0.022, 0.000), (-0.021, 0.012), (-0.006, 0.017), (0.012, 0.015), (0.020, 0.010), (0.019, 0.001)], linen, reach=0.16, smooth=30)
    neck, chest = bones["neck_01"].head_local, bones["spine_03"].head_local.z + 0.17
    for side, sign in (("l", 1), ("r", -1)):
        strap("strap_" + side, clothes, [Vector((sign * 0.083, -0.20, chest - 0.03)), Vector((sign * 0.085, -0.08, neck.z - 0.03)), Vector((sign * 0.088, neck.y + 0.01, neck.z + 0.02)),
            Vector((sign * 0.06, neck.y + 0.12, neck.z - 0.10)), Vector((-sign * 0.06, neck.y + 0.16, waist.z + 0.12)), Vector((-sign * 0.13, neck.y + 0.14, waist.z))], 0.032, leather)

    grey = (0.36, 0.34, 0.31)
    head = Head(body)
    beard(body, head, neck, grey, thick=0.013, chin=0.012, fall=0.036)
    top, scalp, ears = head.top, head.scalp, head.ears
    s = head.place(scalp)
    middle = Vector((0, (s[:, 1].min() + s[:, 1].max()) / 2, top - 0.078))
    def is_hair(p, index):
        if index not in scalp or index in ears: return -0.01
        angle = math.atan2(p.x, -(p.y - middle.y))
        return min(0.01, middle.z + cap_edge(angle) + 0.016 - p.z)         # the rest is below the cap
    def full(p): return 0.024
    def hair_falls(p, lock): return Vector((0, 0.004, -0.016 - lock * 2)) * max(0, min(1, (top - 0.08 - p.z) / 0.04))
    hairs("hair", body, is_hair, full, grey, hair_falls)
    cap(middle, Vector((s[:, 0].max() + 0.012, (s[:, 1].max() - s[:, 1].min()) / 2 + 0.014, 0.092)), (0.42, 0.38, 0.30))
