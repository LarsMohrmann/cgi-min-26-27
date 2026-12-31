# The guard at the jetty: a quilted gambeson over a big belly, a blue woollen coat, a kettle hat and a spear. He says that he never sleeps.
# A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import joined, loop, tube
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside
from baxmann import clasps, collar, garment, tails, wavy_hair


def coat_sleeves(coat, bones):
    """Wool that lies on the arm, only a little wider at the end, where the shirt looks out"""
    for v in coat.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
        if abs(v.co.x) < abs(shoulder.x) - 0.01: continue
        upper, lower = (elbow - shoulder), (hand - elbow)
        along = (v.co - elbow).dot((hand - shoulder).normalized())
        t = 0.5 + 0.5 * along / (upper.length if along < 0 else lower.length)
        axis = shoulder.lerp(elbow, max(0, t * 2)) if t < 0.5 else elbow.lerp(hand, min(1, t * 2 - 1))
        wide = np.interp(t, [0.09, 0.20, 0.45, 0.70, 0.92], [0, 0.001, 0.003, 0.010, 0.019])
        wave = math.sin(along * 80 + 3.5 * noise.noise(v.co * 9)) + 1.1 * noise.noise(v.co * 16)
        v.co += (v.co - axis).normalized() * (wide + 0.0026 * wave * np.interp(t, [0.09, 0.2], [0, 1]) * np.interp(t, [0.8, 0.92], [1, 0.25]))


def quilt(thing, y, channels=30):
    """The seams of the quilt come with the picture (humans.py): one picture per channel, all around the body"""
    layer = thing.data.uv_layers.active.data
    for face in thing.data.polygons:
        angles = [math.atan2(p.x, -(p.y - y)) for p in (thing.data.vertices[i].co for i in face.vertices)]
        if max(angles) - min(angles) > math.pi: angles = [a + 2 * math.pi if a < 0 else a for a in angles]      # at the back
        for corner, angle, i in zip(face.loop_indices, angles, face.vertices):
            layer[corner].uv = (angle / (2 * math.pi) * channels, thing.data.vertices[i].co.z / 0.09)


def edging(name, cloth, places, color):
    """A leather band along the open edges of the coat. places: for every edge the points (x, z), seen from the front"""
    pieces = []
    for way in places:
        points, normals = [], []
        for x, z in way:
            place, normal, _, _ = cloth.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))
            if place is None or place.y > 0: continue
            points.append(place + normal * 0.001)
            normals.append(normal)
        for _ in range(4): points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
        pieces.append(tube(points, [0.0065] * len(points), [0.0040] * len(points), normals, around=8))
    joined(name, pieces, color)


def kettle_hat(head, color, rivet_color):
    """An iron hat: a dome with a ridge from the front to the back, and a brim that slopes down. It sits a little crooked"""
    scalp = np.array([p for i, p in zip(head.scalp, head.place(head.scalp)) if i not in head.ears])
    above = scalp[scalp[:, 2] > head.top - 0.10]
    low, high = above.min(axis=0), above.max(axis=0)
    size = Vector((high[0] + 0.017, (high[1] - low[1]) / 2 + 0.018, 0.100))
    middle = Vector((0, (high[1] + low[1]) / 2, head.top - 0.060))
    place = Matrix.Translation(middle) @ Matrix.Rotation(math.radians(4), 4, "Y") @ Matrix.Rotation(math.radians(-14), 4, "X")
    # (distance from the axis, 1 = the dome; meters further out; height)
    dome = [(math.cos(a) ** 0.72 if a < 1.57 else 0.0, 0, math.sin(a) * size.z) for a in np.linspace(math.pi / 2, 0.10, 16)]
    profile = dome + [(1, 0.001, 0), (1, 0.010, -0.007), (1, 0.030, -0.018), (1, 0.052, -0.030), (1, 0.056, -0.033), (1, 0.055, -0.036), (1, 0.030, -0.024), (1, 0.004, -0.010), (0.97, 0, 0.004), (0.90, 0, 0.040)]
    columns, vertices, uvs = 72, [], []
    for r, (wide, further, height) in enumerate(profile):
        for c in range(columns):
            angle = 2 * math.pi * c / columns
            x, y = math.sin(angle), -math.cos(angle)
            p = Vector((x * (size.x * wide + further), y * (size.y * wide + further), height))
            if r < len(dome):
                ridge = math.exp(-(p.x / 0.010) ** 2) * 0.007
                p += Vector((0, y * ridge * wide, ridge * height / size.z))
                p *= 1 + 0.012 * noise.noise(p * 22)          # old dents
            vertices.append(place @ p)
            uvs.append((c / columns * 3, r * 0.06))
    turn_outside(new_thing("helmet", vertices, grid(len(profile), columns, True), uvs, color, bone="head"), middle + Vector((0, 0, 0.03)))
    rivets = []
    for c in range(14):
        angle = 2 * math.pi * (c + 0.5) / 14
        out = Vector((math.sin(angle), -math.cos(angle), 0))
        start = Vector((out.x * size.x, out.y * size.y, 0.014)) * 0.995
        points = [place @ (start + out * d) for d in (-0.002, 0.002, 0.0042, 0.0050)]
        rivets.append(tube(points, [0.0055, 0.0055, 0.0038, 0.0004], [0.0055, 0.0055, 0.0038, 0.0004], [Vector((0, 0, 1))] * 4, around=8))
    joined("rivets", rivets, rivet_color, bone="head")
    return place, size


def spear(low, high, wood, iron):
    """It stands on the ground beside him. humans.py puts his right hand around it, wherever it is"""
    along = (high - low).normalized()
    side = along.cross(Vector((0, 1, 0))).normalized()
    front = side.cross(along)
    length = (high - low).length
    points, radius = [], []
    for t in np.linspace(0, 1, 40):
        points.append(low + along * length * t + side * 0.004 * noise.noise((t * 5, 0, 0)) + front * 0.004 * noise.noise((t * 5, 7, 0)))
        radius.append(0.0165 + 0.0012 * noise.noise((t * 14, 3, 0)))
    joined("spear", [tube(points, radius, radius, [front] * 40, around=12)], wood, bone="Root")
    def at(d): return points[-1] + along * d
    # the socket around the wood, then the blade: long and flat, with an edge in the middle
    socket = tube([at(d) for d in (-0.105, -0.100, -0.080, 0.0, 0.055)], [0.0195, 0.0215, 0.0200, 0.0170, 0.0110], [0.0195, 0.0215, 0.0200, 0.0170, 0.0110], [front] * 5, around=12)
    shape = [(0.045, 0.009, 0.009), (0.075, 0.017, 0.008), (0.110, 0.030, 0.0075), (0.140, 0.033, 0.0070), (0.200, 0.025, 0.0060), (0.270, 0.012, 0.0045), (0.315, 0.001, 0.001)]
    blade = tube([at(d) for d, _, _ in shape], [w for _, w, _ in shape], [t for _, _, t in shape], [front] * len(shape), around=4)
    joined("spear_head", [socket, blade], iron, bone="Root")


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    wool, quilted, linen = (0.030, 0.038, 0.052), (0.20, 0.135, 0.078), (0.52, 0.46, 0.34)
    leather, dark, brass = (0.075, 0.034, 0.018), (0.040, 0.022, 0.014), (0.22, 0.13, 0.045)
    hair_color = (0.060, 0.040, 0.026)
    paint(parts["toigo_wool_pants"], (0.045, 0.035, 0.030))
    parts["toigo_wool_pants"].name = "trousers"
    paint(parts["shoes03"], (0.05, 0.025, 0.014))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow009"], hair_color)
    parts["eyebrow009"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, y = bones["neck_01"].head_local, bones["pelvis"].head_local.y
    waist = bones["spine_01"].head_local.z + 0.010          # the belt sits below the belly
    collar_height, opening = neck.z + 0.09, neck.z - 0.130
    print("HEAD waist", waist, "neck", neck, "top", head.top)

    gambeson = garment("gambeson", body, skin, head, bones, waist - 0.015, 0.014, quilted, [(opening, 0.0), (neck.z, 0.070), (collar_height, 0.080)], False, 0)
    shirt = garment("shirt", body, skin, head, bones, opening - 0.05, 0.006, linen, [(opening - 0.012, 0.0), (neck.z, 0.045), (collar_height, 0.060)], False, 0.003)
    strip = bmesh.new()         # only what looks out of the gambeson, and a little below it
    strip.from_mesh(shirt.data)
    def is_visible(p): return p.y < neck.y and p.z > opening - 0.03 and abs(p.x) < 0.070 * (p.z - opening) / (neck.z - opening) + 0.025
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not is_visible(f.calc_center_median())], context="FACES")
    strip.to_mesh(shirt.data)
    strip.free()
    collar(skin, neck, linen)
    half_open = [(waist - 0.02, 0.105), (waist + 0.15, 0.100), (opening, 0.082), (neck.z, 0.092), (collar_height, 0.100)]
    coat = garment("coat", body, skin, head, bones, waist - 0.015, 0.021, wool, half_open, True, 0.004)
    coat_sleeves(coat, bones)
    chest = surface(gambeson, width=0.25)
    def on_dress(x, z):
        hit = chest.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))
        return hit[0], hit[1]
    clasps(on_dress, opening - 0.020, waist + 0.075, leather, count=4)

    inner = tails("gambeson_skirt", surface(body, parts["toigo_wool_pants"], gambeson, width=0.24), y, waist, 0.61, 0, (0.200, 0.225, 0.110), 7, 0.004, quilted)
    outer = tails("coat_skirt", surface(inner, coat, width=0.29), y, waist, 0.50, 0.40, (0.215, 0.235, 0.120), 13, 0.004, wool)
    quilt(gambeson, y)
    quilt(inner, y)
    around = surface(coat, gambeson, inner, outer, width=0.31)
    belt = ring("belt", around, Vector((0, y, waist)), Vector((0, 0, 1)), [(-0.022, 0.001), (-0.021, 0.008), (0.021, 0.008), (0.022, 0.001)], leather, 80, smooth=30)
    for c in range(80):                     # straight up and down, although the belly hangs over it
        rows = [belt.data.vertices[r * 80 + c] for r in range(4)]
        far = [math.hypot(v.co.x, v.co.y - y) for v in rows]
        for v, now, wanted in zip(rows, far, [max(far) - 0.012, max(far), max(far), max(far) - 0.012]):
            v.co.x, v.co.y = v.co.x * wanted / now, y + (v.co.y - y) * wanted / now
    on_belt = surface(belt)
    place = on_belt.ray_cast(Vector((0.004, -1, waist)), Vector((0, 1, 0)))[0]
    pin = [place + Vector((x, -0.007, 0)) for x in np.linspace(-0.028, 0.028, 5)]
    joined("buckle", [loop(place + Vector((0, -0.004, 0)), Vector((0, -1, 0)), (0.040, 0.040), 0.0042, corners=4),
                      tube(pin, [0.0028] * 5, [0.0028] * 5, [Vector((0, -1, 0))] * 5)], brass)
    sides = on_belt.ray_cast(Vector((1, y, waist)), Vector((-1, 0, 0)))[0]
    print("HEAD belt: half width", sides.x, "front", place.y)

    front = bmesh.new()         # nobody sees the rest of the gambeson, it would only look through the coat
    front.from_mesh(gambeson.data)
    bmesh.ops.delete(front, geom=[f for f in front.faces if abs(f.calc_center_median().x) > 0.15 or f.calc_center_median().y > neck.y + 0.03], context="FACES")
    front.to_mesh(gambeson.data)
    front.free()
    heights, halves = zip(*half_open)
    wool_only = surface(coat, outer, width=0.3)
    edges = []
    for sign in (1, -1):
        edges.append([(sign * (np.interp(z, heights, halves) + 0.004), z) for z in np.linspace(neck.z + 0.01, waist + 0.03, 40)])
    edging("coat_edge", wool_only, edges, dark)
    for side in "lr":
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("cuff_" + side, skin, hand, hand - elbow, [(-0.110, 0.006), (-0.070, 0.010), (-0.045, 0.013), (-0.020, 0.010), (0.000, 0.012), (-0.001, 0.007), (-0.030, 0.004)], linen, 36, reach=0.09)

    place, size = kettle_hat(head, (0.085, 0.080, 0.076), (0.13, 0.12, 0.11))
    def is_hair(p, index): return 0.01 if index in head.scalp and index not in head.ears else -0.01
    hairs("hair_below", body, is_hair, lambda p: 0.006, hair_color)
    wavy_hair(head, skin, neck, hair_color, hair_color, highest=head.top - 0.085)
    for thing in ("hair", "hair_grey", "hair_below"):        # it does not go through the hat, and below the back of the hat is none
        shape = bmesh.new()
        shape.from_mesh(bpy.data.objects[thing].data)
        hidden = []
        for v in shape.verts:
            p = place.inverted() @ v.co
            wide = math.hypot(p.x / size.x, p.y / size.y) / max(0.05, math.sqrt(max(0, 1 - (max(0, p.z) / size.z) ** 2)))
            if p.y > -0.02 and p.z > -0.012: hidden.append(v)
            elif p.z > 0 and wide > 0.90: v.co = place @ Vector((p.x * 0.90 / wide, p.y * 0.90 / wide, p.z))
            elif wide > 0.86: v.co = place @ Vector((p.x, p.y, min(p.z, -0.024 - 0.62 * max(0, wide - 1) * size.x)))       # below the brim
        bmesh.ops.delete(shape, geom=hidden, context="VERTS")
        shape.to_mesh(bpy.data.objects[thing].data)
        shape.free()

    def is_moustache(p, index):
        if index not in head.inside or index in head.lips or p.y > head.mouth_front + 0.055: return -0.01
        half = abs(p.x)
        upper = head.mouth_top + 0.017 - 0.36 * max(0, half - 0.010)
        lower = head.mouth_top - 0.003 - 0.45 * max(0, half - 0.018)
        return min(upper - p.z, p.z - lower, 0.041 - half, 0.01)
    hairs("moustache", body, is_moustache, lambda p: 0.0105, hair_color, lambda p, lock: Vector((0, -0.002, -0.005)))
    spear(Vector((-0.38, -0.26, 0.0)), Vector((-0.44, -0.20, 1.76)), (0.17, 0.085, 0.035), (0.11, 0.10, 0.095))
