# Heinrich, the farmer: a linen shirt with rolled up sleeves, over it a woollen tunic without sleeves, a leather belt, grey hair and a full beard.
# He leans on his hoe. A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import joined, loop, tube
from baker import Head, finish_body, hairs, paint, ring, surface
from baxmann import collar, garment, tails

ROLLED = -0.045         # the sleeves end above the elbow
HOE = Vector((0.135, -0.43, 0)), Vector((0.235, -0.285, 1.292))      # where it stands on the ground, and its top: below the left forearm, see ON_HOE in humans.py


def linen_sleeves(shirt, bones):
    """Wide linen: many folds, and it hangs over the rolled end"""
    for v in shirt.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_")]
        if abs(v.co.x) < abs(shoulder.x) - 0.01: continue
        way = elbow - shoulder
        t = (v.co - shoulder).dot(way) / way.length_squared         # 0 = shoulder, 1 = elbow
        wide = np.interp(t, [0.05, 0.25, 0.60, 0.80, 1.0], [0, 0.014, 0.026, 0.028, 0.020]) * min(1, max(0, abs(v.co.x) - abs(shoulder.x) - 0.010) / 0.050)        # narrow below the tunic
        around = (v.co - shoulder - way * t).normalized()
        wave = math.sin(t * 24 + 4 * noise.noise(around * 1.3) + 3 * noise.noise(v.co * 9)) + 1.3 * noise.noise(v.co * 15)
        v.co += around * (wide + 0.0050 * wave * min(1, wide / 0.02))


def end_sleeves(shirt, bones):
    """Cuts them off above the elbow, straight across the arm. The edge is hidden in the roll"""
    shape = bmesh.new()
    shape.from_mesh(shirt.data)
    for side, sign in (("l", 1), ("r", -1)):
        upper, elbow = bones["upperarm_" + side].head_local, bones["lowerarm_" + side].head_local
        faces = [f for f in shape.faces if f.calc_center_median().x * sign > abs(upper.x) + 0.05]
        geometry = list({v for f in faces for v in f.verts}) + list({e for f in faces for e in f.edges}) + faces
        way = (elbow - upper).normalized()
        bmesh.ops.bisect_plane(shape, geom=geometry, plane_co=elbow + way * (ROLLED + 0.005), plane_no=way, clear_outer=True)
    shape.to_mesh(shirt.data)
    shape.free()


def clean_edges(tunic, bones, waist, deep):
    shape = bmesh.new()         # the cuts leave tiny triangles, which would stick out of the thick cloth
    shape.from_mesh(tunic.data)
    bmesh.ops.remove_doubles(shape, verts=shape.verts[:], dist=0.004)
    deform = shape.verts.layers.deform.active
    arms = [tunic.vertex_groups["upperarm_" + side].index for side in "lr"]
    def on_arm(f): return sum(v[deform].get(arm, 0) for v in f.verts for arm in arms) / len(f.verts) > 0.40
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if f.calc_center_median().z < bones["upperarm_l"].head_local.z - 0.06 and on_arm(f)], context="FACES")       # nothing of it below the arm
    edge = [v for v in shape.verts if v.is_boundary and v.co.z > waist + 0.05]
    for _ in range(25):         # a hemmed edge, not a torn one
        places = [sum((e.other_vert(v).co for e in v.link_edges if e.is_boundary), Vector()) / max(1, sum(e.is_boundary for e in v.link_edges)) for v in edge]
        for v, p in zip(edge, places):
            if p.length > 0 and not (abs(v.co.x) < 0.012 and v.co.z < deep + 0.02): v.co = v.co.lerp(p, 0.5)
    bmesh.ops.smooth_vert(shape, verts=[v for v in shape.verts if not v.is_boundary and any(e.other_vert(v).is_boundary for e in v.link_edges)], factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    shape.to_mesh(tunic.data)
    shape.free()


def loose(tunic, waist, neck, shoulder, amount=1.0):
    """Heavy wool: hangs over the belt, folds run down from the chest, and it stands off at the shoulders"""
    normals = [v.normal.copy() for v in tunic.data.vertices]
    for v, normal in zip(tunic.data.vertices, normals):
        above = v.co.z - waist
        over = amount * 0.022 * math.sin(math.pi * min(1, max(0, above) / 0.17) ** 0.55)
        angle = math.atan2(v.co.x, -v.co.y)
        fold = 0.0045 * math.sin(angle * 11 + 3 * noise.noise(v.co * 4)) * min(1, max(0, above) / 0.03) * max(0, 1 - above / 0.28)
        v.co += Vector((normal.x, normal.y, 0)) * (over + fold) + normal * 0.0025 * noise.noise(v.co * 11)
        v.co.z -= 0.7 * over * max(0, 1 - above / 0.06)
        if v.co.z > neck.z - 0.22: v.co += normal * 0.014 * max(0, 1 - max(0, shoulder - abs(v.co.x)) / 0.05)


def without_hidden(shirt, neck, deep, shoulder):
    """Only what one can see: the sleeves, and what looks out of the tunic"""
    shape = bmesh.new()
    shape.from_mesh(shirt.data)
    def is_visible(p):
        if (p - neck - Vector((0, 0.012, 0.004))).dot(Vector((0, -0.50, 1)).normalized()) > -0.004: return False         # there is the collar
        if abs(p.x) > shoulder - 0.045: return True
        return p.z > neck.z - 0.05 or (p.y < neck.y and p.z > deep - 0.03 and abs(p.x) < 0.082 * (p.z - deep) / (neck.z - deep) + 0.035)
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if not is_visible(f.calc_center_median())], context="FACES")
    shape.to_mesh(shirt.data)
    shape.free()


def stays_on_shoulder(tunic, amount=0.30):
    """Who lifts an arm does not lift the whole tunic: it mostly moves with the chest"""
    groups = {g.index: g.name for g in tunic.vertex_groups}
    chest = tunic.vertex_groups["spine_03"]
    for v in tunic.data.vertices:
        arm = [(g.group, g.weight) for g in v.groups if groups[g.group].startswith("upperarm")]
        for group, weight in arm:
            tunic.vertex_groups[group].add([v.index], weight * amount, "REPLACE")
            chest.add([v.index], weight * (1 - amount), "ADD")


def slits(skirt, y, top, columns=132):
    """The skirt of the tunic is open at both sides"""
    shape = bmesh.new()
    shape.from_mesh(skirt.data)
    shape.verts.ensure_lookup_table()
    gone = []
    for f in shape.faces:
        numbers = {v.index % columns for v in f.verts}
        if f.calc_center_median().z < top and (numbers == {33, 34} or numbers == {98, 99}): gone.append(f)
    for v in shape.verts:
        open_here = max(0, top - v.co.z)
        for start, sign in ((33, -1), (34, 1), (98, -1), (99, 1)):
            far = (v.index % columns - start) * sign
            if 0 <= far < 8: v.co.y -= sign * (1 if v.co.x > 0 else -1) * -0.12 * open_here * (1 - far / 8)
    bmesh.ops.delete(shape, geom=gone, context="FACES")
    shape.to_mesh(skirt.data)
    shape.free()
    solid = skirt.modifiers.new("Thickness", "SOLIDIFY")
    solid.thickness, solid.offset = 0.005, 1


def locks(starts, skin, direction, length, lift, wide, random, step=0.008):
    """Short thick hair: every lock starts on the skin and goes its own way. direction, length, lift: functions of the start"""
    pieces = {False: [], True: []}
    for start in starts:
        p, far, high = Vector(start), length(start), lift(start)
        near, normal, _, _ = skin.find_nearest(p)
        way = (direction(start) + Vector(random.normal(0, 0.28, 3))).normalized()
        count = max(5, round(far / step))
        phase, speed = random.uniform(0, 6.28), random.uniform(0.3, 0.6)
        points, normals = [], []
        for i in range(count):
            s = i / (count - 1)
            near, normal, _, _ = skin.find_nearest(p)
            wanted = high * (0.35 + 0.65 * math.sin(min(1, s * 1.6) * math.pi / 2))
            p = p + normal * (wanted - (p - near).dot(normal))
            side = normal.cross(way).normalized()
            points.append(p + side * math.sin(phase + i * speed) * 0.0035 * s + normal * 0.005 * s ** 3)
            normals.append(normal.copy())
            way = (way - normal * way.dot(normal) + Vector((0, 0, -0.06))).normalized()
            p = p + way * step
        size = random.uniform(0.8, 1.25) * wide
        shape = [size * min(1, 0.5 + 3 * i / count) * min(1, 0.10 + 1.9 * (1 - i / (count - 1))) for i in range(count)]
        pieces[random.random() < 0.35].append(tube(points, shape, [0.42 * s for s in shape], normals, around=4, start=random.random()))
    return pieces


def spread(points, distance, random):
    """Some of these points, evenly spread"""
    chosen = []
    for p in points[random.permutation(len(points))]:
        if all(np.linalg.norm(p - q) > distance for q in chosen): chosen.append(p)
    return chosen


def skin_points(head, where, count, random):
    """Random places on the skin. where: function of a place and the nearest vertex, positive = here"""
    points = []
    for face in head.body.data.polygons:
        corners = [head.body.data.vertices[i].co for i in face.vertices]
        values = [where(p, i) for p, i in zip(corners, face.vertices)]
        if max(values) <= 0: continue
        for _ in range(count):
            share = random.dirichlet(np.ones(len(corners)))
            if share @ values > 0: points.append(sum((p * s for p, s in zip(corners, share)), Vector()))
    return np.array(points)


def bow(at, color):
    """The cord that closes the shirt: crossed once, and tied"""
    forward, cords = Vector((0, -1, 0)), []
    for sign in (1, -1):
        ear = [(0, 0), (0.008, 0.005), (0.018, 0.007), (0.023, 0.002), (0.017, -0.004), (0.007, -0.002), (0, 0)]
        end = [(0, 0), (0.004, -0.008), (0.006, -0.020), (0.010, -0.034), (0.009, -0.046)]
        knot = [(0.030, 0.007), (0.016, 0.003), (0, 0)]
        for way in (ear, end, knot):
            points = [at(sign * x, z) + forward * (0.003 + 0.002 * (i % 3)) for i, (x, z) in enumerate(way)]
            cords.append(tube(points, [0.0019] * len(points), [0.0019] * len(points), [forward] * len(points)))
    middle = at(0, 0) + forward * 0.004
    cords.append(tube([middle + Vector((x, 0, 0)) for x in (-0.005, -0.003, 0.003, 0.005)], [0.001, 0.004, 0.004, 0.001], [0.001, 0.004, 0.004, 0.001], [forward] * 4, around=8))
    joined("bow", cords, color)


def hoe(low, high, wood, iron):
    """It stands on its handle, with the blade at the top"""
    along = (high - low).normalized()
    side = Vector((1, -0.25, 0))
    side = (side - along * side.dot(along)).normalized()           # to his left: there is the blade
    front = side.cross(along)
    length = (high - low).length
    ways = np.linspace(0, 1, 40)
    radius = [0.0165 + 0.0012 * noise.noise((t * 14, 3, 0)) + 0.004 * max(0, (t - 0.9) / 0.1) for t in ways]
    points = [low + along * length * t + side * 0.003 * noise.noise((t * 4, 0, 0)) + front * 0.003 * noise.noise((t * 5, 7, 0)) * (1 - t) for t in ways]
    end = [points[-1] + along * d for d in (0.004, 0.0055)]        # worn round at the end
    joined("hoe", [tube(points + end, radius + [0.014, 0.0005], radius + [0.014, 0.0005], [front] * 42, around=14)], wood, bone="Root")
    def at(x, z): return high + side * x + along * z
    socket = tube([at(0, z) for z in (-0.108, -0.107, -0.062, -0.061)], [0.0200, 0.0245, 0.0260, 0.0205], [0.0200, 0.0245, 0.0260, 0.0205], [front] * 4, around=14)
    neck = [(0.018, -0.082), (0.045, -0.078), (0.068, -0.086), (0.084, -0.104), (0.092, -0.128)]
    neck = tube([at(x, z) for x, z in neck], [0.013, 0.012, 0.011, 0.013, 0.020], [0.010, 0.008, 0.007, 0.006, 0.004], [front] * 5, around=8)
    # the blade becomes wider towards its edge
    down = Vector((0.46, 0, -0.89))
    direction, across = side * down.x + along * down.z, front
    flat = direction.cross(across)
    blade = [(0.00, 0.022, 0.0040), (0.02, 0.046, 0.0038), (0.06, 0.058, 0.0034), (0.11, 0.070, 0.0030), (0.150, 0.078, 0.0022), (0.158, 0.079, 0.0006)]
    start = at(0.090, -0.122)
    blade = tube([start + direction * d + flat * 0.10 * d * d for d, _, _ in blade], [w for _, w, _ in blade], [t for _, _, t in blade], [flat] * len(blade), around=8)
    joined("hoe_blade", [socket, neck, blade], iron, bone="Root")


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    wool, linen, leather = (0.050, 0.031, 0.022), (0.42, 0.35, 0.235), (0.085, 0.040, 0.022)
    brass, grey, light = (0.16, 0.12, 0.07), (0.20, 0.185, 0.165), (0.36, 0.34, 0.30)
    paint(parts["toigo_wool_pants"], (0.060, 0.048, 0.036))
    parts["toigo_wool_pants"].name = "trousers"
    paint(parts["shoes03"], (0.05, 0.025, 0.014))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow009"], (0.16, 0.135, 0.11))
    parts["eyebrow009"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck = bones["neck_01"].head_local
    waist = bones["spine_01"].head_local.z + 0.015
    shoulder = abs(bones["upperarm_l"].head_local.x) + 0.014
    sides = [skin.ray_cast(Vector((0, y, waist)), Vector((0, -y, 0)).normalized())[0].y for y in (-1, 1)]
    y = sum(sides) / 2          # the middle of the waist: it is further in front than the hips
    collar_height, opening, deep = neck.z + 0.09, neck.z - 0.165, neck.z - 0.225
    arm = (bones["hand_l"].head_local - bones["lowerarm_l"].head_local).length
    print("HEAD waist", waist, "depth", sides, "neck", neck, "top", head.top, "shoulder", bones["upperarm_l"].head_local, "elbow", bones["lowerarm_l"].head_local, "lower arm", arm)

    shirt = garment("shirt", body, skin, head, bones, waist - 0.015, 0.008, linen, [(opening, 0.0), (opening + 0.05, 0.020), (neck.z, 0.046), (collar_height, 0.060)], True, 0, free=arm - 0.02)
    end_sleeves(shirt, bones)
    linen_sleeves(shirt, bones)
    solid = shirt.modifiers.new("Thickness", "SOLIDIFY")
    solid.thickness, solid.offset = 0.003, 1
    collar(skin, neck, linen)
    tunic = garment("tunic", body, skin, head, bones, waist - 0.010, 0.020, wool, [(deep, 0.0), (neck.z, 0.082), (collar_height, 0.100)], False, 0)
    clean_edges(tunic, bones, waist, deep)
    loose(tunic, waist, neck, shoulder)
    stays_on_shoulder(tunic)
    solid = tunic.modifiers.new("Thickness", "SOLIDIFY")
    solid.thickness, solid.offset = 0.007, 1

    without_hidden(shirt, neck, deep, shoulder)
    on_shirt = surface(shirt, width=0.2)
    def at(x, z): return on_shirt.ray_cast(Vector((x + math.copysign(0.022, x or 1), -1, opening + 0.052 + z)), Vector((0, 1, 0)))[0] - Vector((math.copysign(0.022, x or 1), 0, 0))
    bow(at, (0.34, 0.27, 0.17))

    legs = surface(body, parts["toigo_wool_pants"], width=0.24)
    inner = tails("shirt_skirt", legs, y, waist, 0.495, 0, (0.235, 0.195, 0.165), 17, 0.004, linen)
    outer = tails("tunic_skirt", surface(inner, width=0.4), y, waist, 0.545, 0, (0.250, 0.210, 0.180), 11, 0.006, wool)
    slits(outer, y, 0.74)
    shape = bmesh.new()         # the rest of the shirt is hidden
    shape.from_mesh(inner.data)
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if f.calc_center_median().z > 0.80], context="FACES")
    shape.to_mesh(inner.data)
    shape.free()

    around = surface(body, outer, width=0.27)
    belt = ring("belt", around, Vector((0, y, waist)), Vector((0, 0, 1)), [(-0.025, -0.020), (-0.024, 0.008), (0.022, 0.008), (0.023, -0.020)], leather, 80, smooth=12)
    on_belt = surface(belt)
    def front_of(thing, x, z): return thing.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[0]
    place = front_of(on_belt, 0.055, waist)
    out = on_belt.ray_cast(Vector((0.055, -1, waist)), Vector((0, 1, 0)))[1]
    pin = [place + out * 0.007 + Vector((x, -out.x * 0 + x * 0.35, 0)) for x in np.linspace(-0.022, 0.022, 5)]
    joined("buckle", [loop(place + out * 0.005, out, (0.034, 0.036), 0.0038, corners=4), tube(pin, [0.0028] * 5, [0.0028] * 5, [out] * 5)], brass)
    cloth = surface(outer)
    def hanging(x, z): return Vector((x, min(front_of(cloth, x, z + d).y for d in (-0.02, 0, 0.02)) - 0.006, z))
    end = [front_of(on_belt, 0.080, waist) + Vector((0, -0.003, 0.004)), front_of(on_belt, 0.082, waist) + Vector((0, -0.011, -0.014))]
    end += [hanging(0.082 + 0.16 * d, waist - 0.030 - d) for d in np.linspace(0, 0.20, 11)]
    for i in range(2, len(end)): end[i].y = min(end[i].y, end[i - 1].y + 0.003)
    joined("belt_end", [tube(end, [0.017] * 12 + [0.015], [0.0027] * 13, [Vector((0, -1, 0))] * 13, around=8)], leather, swing=1)

    for side in "lr":           # the sleeves are rolled up twice
        upper, elbow = bones["upperarm_" + side].head_local, bones["lowerarm_" + side].head_local
        ring("roll_" + side, skin, elbow, elbow - upper, [(ROLLED - 0.030, 0.014), (ROLLED - 0.032, 0.034), (ROLLED - 0.016, 0.040), (ROLLED - 0.002, 0.037), (ROLLED + 0.004, 0.032), (ROLLED + 0.012, 0.036), (ROLLED + 0.026, 0.031), (ROLLED + 0.031, 0.020), (ROLLED + 0.026, 0.006)], linen, 44, reach=0.11)

    # hair: short, thick and never combed
    random = np.random.default_rng(12)
    scalp = [i for i in head.scalp if i not in head.ears]
    points = head.place(scalp)
    front, middle = points[:, 1].min(), (points[:, 1].min() + points[:, 1].max()) / 2
    def is_hair(p, index): return 0.01 if index in head.scalp and index not in head.ears else -0.01
    hairs("hair_below", body, is_hair, lambda p: 0.011, grey)
    def combed(p):
        x, y, z = p[0], p[1] - middle, p[2] - head.top + 0.09
        if p[1] < front + 0.035: return Vector((0.5 + x * 6, -0.55, -0.15))           # falls on the forehead
        if z > 0.045: return Vector((x * 9 + 0.35, -0.35 + y * 6, 0))
        return Vector((x * 2, 0.45 + y * 3, -0.75))
    starts = spread(skin_points(head, is_hair, 12, random), 0.0070, random)
    hair = locks(starts, skin, combed, lambda p: random.uniform(0.030, 0.050), lambda p: random.uniform(0.010, 0.019), 0.0066, random)
    joined("hair", hair[False], grey, bone="head")
    joined("hair_light", hair[True], light, bone="head")

    def is_beard(p, index):
        if index not in head.inside or index in head.lips or index in head.ears: return -0.01
        t = min(1, max(0, (p.y - head.mouth_front) / (head.ear_front - head.mouth_front)))
        upper = head.mouth_bottom + 0.010 + (head.ear_middle - head.mouth_bottom) * t ** 1.5
        if abs(p.x) < 0.030 and p.z > head.mouth_bottom - 0.002: return -0.01
        return min(upper - p.z, head.ear_front + 0.006 - p.y, p.z - (head.mouth_bottom - 0.066 + 0.020 * t), 0.01)
    def chin(p): return max(0, 1 - (p.x / 0.060) ** 2) * max(0, min(1, (head.mouth_bottom - p.z) / 0.03))
    hairs("beard_below", body, is_beard, lambda p: 0.007 + 0.006 * chin(p), grey)
    places = spread(skin_points(head, is_beard, 18, random), 0.0052, random)
    def falls(p): return Vector((p[0] * 5, 0.10 - 0.25 * chin(Vector(p)), -1))
    beard = locks(places, skin, falls, lambda p: random.uniform(0.020, 0.032) + 0.012 * chin(Vector(p)), lambda p: random.uniform(0.008, 0.012) + 0.009 * chin(Vector(p)), 0.0048, random, step=0.006)
    joined("beard", beard[False], grey, bone="head")
    joined("beard_light", beard[True], light, bone="head")
    def is_moustache(p, index):
        if index not in head.inside or index in head.lips or p.y > head.mouth_front + 0.055: return -0.01
        half = abs(p.x)
        upper = head.mouth_top + 0.016 - 0.34 * max(0, half - 0.010)
        lower = head.mouth_top - 0.002 if half < 0.022 else head.mouth_bottom - 0.014
        return min(upper - p.z, p.z - lower, 0.041 - half, 0.01)
    brown = (0.17, 0.135, 0.10)
    hairs("moustache", body, is_moustache, lambda p: 0.0050, brown)
    places = spread(skin_points(head, is_moustache, 40, random), 0.0044, random)
    whiskers = locks(places, skin, lambda p: Vector((math.copysign(0.45 + 9 * abs(p[0]), p[0]), 0, -0.9)), lambda p: random.uniform(0.014, 0.022), lambda p: random.uniform(0.007, 0.010), 0.0040, random, step=0.0045)
    joined("whiskers", whiskers[False] + whiskers[True], brown, bone="head")

    hoe(*HOE, (0.23, 0.135, 0.065), (0.085, 0.075, 0.068))
