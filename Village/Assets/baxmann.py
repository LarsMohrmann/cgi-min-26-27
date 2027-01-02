# The clothes, the hair and the beard of Baxmann, the merchant at the mill: a first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import joined, loop, tube
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside


def garment(name, body, skin, head, bones, bottom, distance, color, openings, sleeves, thickness=0.004, free=0.040):
    """The skin moved outwards and pulled tight like cloth. It keeps the bones of the skin, so it moves like the body.
    openings: (height, half width) of the open front, from the bottom to the top.
    free: how much of the lower arm the sleeves leave free"""
    neck = bones["neck_01"].head_local
    shape = bmesh.new()
    shape.from_mesh(body.data)
    shoulder = abs(bones["upperarm_l"].head_local.x)
    def belongs(v):
        if v.index not in head.inside or v.co.z < bottom - 0.05 or v.co.z > neck.z + 0.07: return False
        side = "l" if v.co.x > 0 else "r"
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        if abs(v.co.x) < shoulder + 0.06: return True
        return sleeves and (v.co - elbow).dot((hand - elbow).normalized()) < (hand - elbow).length - free + 0.028
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not belongs(v)], context="VERTS")
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not v.link_faces], context="VERTS")
    bmesh.ops.subdivide_edges(shape, edges=shape.edges[:], cuts=1, use_grid_fill=True, smooth=1.0)
    shape.normal_update()
    for v in shape.verts: v.co += v.normal * distance
    for _ in range(50):
        places = [v.co.copy() if v.is_boundary else sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) for v in shape.verts]
        for v, p in zip(shape.verts, places):
            near, normal, _, _ = skin.find_nearest(p)
            inside = distance - (p - near).dot(normal)
            v.co = p + normal * inside if inside > 0 else p

    def cut(place, normal, faces, clear):
        geometry = list({v for f in faces for v in f.verts}) + list({e for f in faces for e in f.edges}) + faces
        bmesh.ops.bisect_plane(shape, geom=geometry, plane_co=place, plane_no=normal, clear_outer=clear)
    front = lambda: [f for f in shape.faces if f.calc_center_median().y < neck.y - 0.01 and abs(f.calc_center_median().x) < 0.16]
    for sign in (1, -1):
        for (low, a), (high, b) in zip(openings, openings[1:]):
            way = Vector((sign * (b - a), 0, high - low))
            cut(Vector((sign * a, 0, low)), way.cross(Vector((0, 1, 0))).normalized(), front(), False)
    heights, halves = zip(*openings)
    def is_open(p): return p.y < neck.y - 0.01 and p.z > heights[0] and abs(p.x) < np.interp(p.z, heights, halves)
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if is_open(f.calc_center_median())], context="FACES")
    cut(neck + Vector((0, 0.010, 0.022)), Vector((0, -0.50, 1)).normalized(), shape.faces[:], True)
    for side, sign in (("l", 1), ("r", -1)):
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        direction = (hand - elbow).normalized()
        if sleeves: cut(hand - direction * free, direction, [f for f in shape.faces if f.calc_center_median().x * sign > 0.27], True)
        else: cut(Vector((sign * (shoulder + 0.014), 0, neck.z - 0.06)), Vector((sign, 0, 0.22)).normalized(), [f for f in shape.faces if f.calc_center_median().x * sign > 0.1], True)
    cut(Vector((0, 0, bottom)), Vector((0, 0, -1)), shape.faces[:], True)
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not v.link_faces], context="VERTS")
    uvs = shape.loops.layers.uv.active
    for face in shape.faces:
        for corner in face.loops: corner[uvs].uv *= 4
    mesh = bpy.data.meshes.new(name)
    shape.to_mesh(mesh)
    shape.free()
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(thing)
    for group in body.vertex_groups: thing.vertex_groups.new(name=group.name)
    for face in mesh.polygons: face.use_smooth = True
    paint(thing, color)
    if thickness == 0: return thing
    solid = thing.modifiers.new("Thickness", "SOLIDIFY")
    solid.thickness, solid.offset = thickness, 1
    return thing


def wide_sleeves(doublet, bones):
    """Heavy cloth: wide from the shoulder to the lower arm, narrow at the wrist, with folds across"""
    for v in doublet.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
        if abs(v.co.x) < abs(shoulder.x) - 0.01: continue
        upper, lower = (elbow - shoulder), (hand - elbow)
        along = (v.co - elbow).dot((hand - shoulder).normalized())
        t = 0.5 + 0.5 * along / (upper.length if along < 0 else lower.length)
        axis = shoulder.lerp(elbow, max(0, t * 2)) if t < 0.5 else elbow.lerp(hand, min(1, t * 2 - 1))
        out = (v.co - axis).normalized()
        wide = np.interp(t, [0.09, 0.16, 0.32, 0.50, 0.70, 0.84, 0.91, 0.94], [0, 0.010, 0.028, 0.030, 0.036, 0.034, 0.010, 0.003])
        wave = math.sin(along * 95 + 3.5 * noise.noise(v.co * 9)) + 1.2 * noise.noise(v.co * 17)
        fold = 0.0060 * wave * min(1, wide / 0.03) * (0.6 + 0.8 * math.exp(-(along / 0.09) ** 2))
        v.co += out * (wide + fold)


def tails(name, below, y, waist, bottom, half_open, wide, folds, distance, color):
    """What hangs below the belt: gathered, with folds. half_open: angle at both sides of the open front, 0 = closed.
    wide: to the sides, to the front, to the back"""
    rows, columns = 44, 132
    closed = half_open == 0
    angles = np.linspace(0, 2 * math.pi, columns, endpoint=False) if closed else np.linspace(half_open, 2 * math.pi - half_open, columns)
    vertices, uvs, last = [], [], np.zeros(columns)
    for r in range(rows):
        t = r / (rows - 1)
        z = waist + 0.002 - (waist + 0.002 - bottom) * t
        middle = Vector((0, y, z))
        far = np.zeros(columns)
        for c, angle in enumerate(angles):
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            hit = below.ray_cast(middle + out * 0.6, -out, 0.6)[0]
            if hit: far[c] = (hit - middle).length
        for _ in range(8): far = np.maximum(far, (np.r_[far[1:], far[0 if closed else -1]] + np.r_[far[-1 if closed else 0], far[:-1]]) / 2)
        oval = 1 / np.sqrt((np.sin(angles) / wide[0]) ** 2 + (np.cos(angles) / np.where(np.cos(angles) > 0, wide[1], wide[2])) ** 2)
        last = np.maximum(np.maximum(far, last * 0.999), oval * (0.62 + 0.38 * t ** 0.8) if r else 0)
        for c, angle in enumerate(angles):
            around = Vector((math.sin(angle), math.cos(angle), 0))
            wave = angle * folds + 1.6 * noise.noise(around * 2.5 + Vector((0, 0, z * 0.7)))
            fold = (0.002 + 0.015 * t ** 0.6) * (1 + math.sin(wave)) * (0.8 + 0.5 * noise.noise(around * 4 + Vector((0, 0, 5))))
            place = last[c] + distance + fold
            vertices.append((math.sin(angle) * place, y - math.cos(angle) * place, z))
            uvs.append((c / columns * 4, z * 2))
    return turn_outside(new_thing(name, vertices, grid(rows, columns, closed), uvs, color, thickness=0 if closed else 0.004, swing=1), Vector((0, y, 0.6)))


def collar(skin, neck, color, high=0.050):
    """The collar of the shirt stands up around the neck and is open in front"""
    axis = Vector((0, -0.50, 1)).normalized()
    side = Vector((1, 0, 0))
    front = side.cross(axis)            # to the front
    if front.y > 0: front = -front
    middle = neck + Vector((0, 0.012, 0.004))
    rows, columns = 7, 56
    angles = np.linspace(0.42, 2 * math.pi - 0.42, columns)
    vertices, uvs, far = [], [], np.zeros((rows, columns))
    for r in range(rows):
        for c, angle in enumerate(angles):
            start = middle + axis * (-0.014 + high * r / (rows - 1))
            out = side * math.sin(angle) + front * math.cos(angle)
            hit = skin.ray_cast(start + out * 0.16, -out, 0.16)[0]
            far[r, c] = (hit - start).length if hit else 0.06
        for _ in range(20): far[r] = np.maximum(far[r], (np.r_[far[r, 1:], far[r, -1]] + np.r_[far[r, 0], far[r, :-1]]) / 2)
    for r in range(rows):
        t = r / (rows - 1)
        for c, angle in enumerate(angles):
            out = side * math.sin(angle) + front * math.cos(angle)
            at_end = max(0, 1 - min(c, columns - 1 - c) / 9)
            height = -0.014 + high * t * (1 + 0.15 * at_end) + 0.002 * noise.noise((angle * 3, t, 0))
            wide = min(far[r, c], far[0, c]) + 0.007 + 0.010 * t ** 1.5 + 0.014 * at_end * t + 0.002 * math.sin(angle * 9)
            vertices.append(middle + axis * height + out * wide)
            uvs.append((c / columns * 2, t * 0.2))
    return turn_outside(new_thing("collar", vertices, grid(rows, columns, False), uvs, color, thickness=0.003), middle)


def pouch(place, on_belt, leather, dark):
    """A leather bag for the money: full below, tied up at the top"""
    profile = [(0.000, 0.036), (-0.008, 0.032), (-0.018, 0.022), (-0.026, 0.017), (-0.034, 0.022), (-0.050, 0.036), (-0.072, 0.047), (-0.096, 0.053), (-0.116, 0.049), (-0.132, 0.036), (-0.140, 0.018), (-0.142, 0.001)]
    columns, vertices, uvs = 40, [], []
    for r, (z, wide) in enumerate(profile):
        pleat = max(0, 1 - abs(z + 0.026) / 0.06)
        for c in range(columns):
            angle = 2 * math.pi * c / columns
            far = wide * (1 + 0.20 * pleat * math.sin(angle * 9) + 0.05 * noise.noise((math.cos(angle) * 2, math.sin(angle) * 2, z * 30)))
            vertices.append(place + Vector((math.sin(angle) * far, -math.cos(angle) * far * 0.68, z)))
            uvs.append((c / columns, z * 4))
    turn_outside(new_thing("pouch", vertices, grid(len(profile), columns, True), uvs, leather, thickness=0.002, bone="pelvis"), place + Vector((0, 0, -0.08)))
    cords = []
    for z in (-0.023, -0.029):
        points = [place + Vector((math.sin(a) * 0.021, -math.cos(a) * 0.0155, z)) for a in np.linspace(0, 2 * math.pi, 17)]
        cords.append(tube(points, [0.0026] * 17, [0.0026] * 17, [Vector((0, 0, 1))] * 17))
    for x, long in ((0.016, 0.075), (0.026, 0.060)):
        points = [place + Vector((x * min(1, t * 3), -0.020 - 0.022 * math.sin(min(1, t * 1.4) * math.pi / 2), -0.026 - long * t)) for t in np.linspace(0, 1, 9)]
        cords.append(tube(points, [0.0022] * 7 + [0.005, 0.003], [0.0022] * 7 + [0.005, 0.003], [Vector((0, -1, 0))] * 9))
    for x in (-0.013, 0.013):         # hangs from the belt
        points = [(place + Vector((x, -0.004, -0.012))).lerp(on_belt + Vector((x, -0.003, 0.018)), t) for t in np.linspace(0, 1, 5)]
        cords.append(tube(points, [0.005] * 5, [0.002] * 5, [Vector((0, -1, 0))] * 5))
    joined("pouch_cord", cords, dark, bone="pelvis")


def clasps(on_dress, top, bottom, color, count=6):
    """The doublet is closed with leather clasps, on a seam in the middle"""
    pieces = []
    for z in np.linspace(top, bottom, count):
        places = [on_dress(x, z + 0.0015 * math.sin(x * 90)) for x in np.linspace(-0.026, 0.026, 9)]
        points = [p + n * 0.005 for p, n in places]
        shape = [0.0062, 0.0062, 0.0036, 0.0036, 0.0052, 0.0036, 0.0036, 0.0062, 0.0062]
        pieces.append(tube(points, shape, [s * 0.8 for s in shape], [n for _, n in places], around=8))
        for x in (-0.013, 0.013):
            place, normal = on_dress(x, z)
            pieces.append(loop(place + normal * 0.004, normal, (0.014, 0.0075), 0.0020, corners=10))
    heights = np.linspace(top + 0.012, bottom - 0.03, 24)
    places = [on_dress(0, z) for z in heights]
    pieces.append(tube([p + n * 0.0005 for p, n in places], [0.0022] * 24, [0.0016] * 24, [n for _, n in places]))
    joined("clasps", pieces, color)


def wavy_hair(head, below, neck, dark, grey, highest=9.0):
    """Locks that are combed back from the forehead, go behind the ears and end above the collar. highest: above it is a hat"""
    random = np.random.default_rng(8)
    scalp = np.array([p for i, p in zip(head.scalp, head.place(head.scalp)) if i not in head.ears])
    front = scalp[:, 1].min()
    pieces = {False: [], True: []}
    starts = []
    for p in scalp[random.permutation(len(scalp))]:         # evenly spread
        if all(np.linalg.norm(p - q) > 0.0115 for q in starts): starts.append(p)
    for start in starts:
        p = Vector(start)
        if p.z < head.ear_bottom + 0.01 or p.z > highest: continue
        sign = 1 if p.x > 0 else -1
        high = (p.z - head.ear_middle) / (head.top - head.ear_middle)
        lift = random.uniform(0.006, 0.013) + 0.005 * max(0, high)
        length = random.uniform(0.11, 0.16) if high > 0.4 else random.uniform(0.09, 0.13)
        direction = Vector((sign * min(0.55, abs(p.x) * 9), 0.9, 0.30)).normalized()
        points, normals, step, count = [], [], 0.0125, 0
        phase, speed = random.uniform(0, 6.28), random.uniform(0.75, 1.1)
        while count * step < length and p.z > neck.z + 0.030:
            near, normal, _, _ = below.find_nearest(p)
            wanted = lift * min(1, 0.25 + count / 3)
            if (p - near).dot(normal) < wanted: p = near + normal * wanted
            if p.z < head.top - 0.065: p.y = max(p.y, head.ear_front + 0.012 if p.z < head.ear_middle + 0.035 else front + 0.030)
            points.append(p.copy())
            normals.append(normal.copy())
            down = -0.12 - 0.40 * min(1, count / 5)
            direction = (direction * 0.72 + Vector((-p.x * 0.8 if p.z < head.ear_bottom else sign * 0.06, 0.20 if p.y < 0.04 else -1.6 * max(0, p.y - neck.y - 0.055) if p.z < head.ear_middle + 0.03 else 0, down))).normalized()
            p = p + direction * step
            count += 1
        count = len(points)
        if count < 5: continue
        for _ in range(3): points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
        for i in range(count):
            along = (points[min(i + 1, count - 1)] - points[max(i - 1, 0)]).normalized()
            side = along.cross(normals[i]).normalized()
            s = i / (count - 1)
            points[i] = points[i] + (side * math.sin(phase + i * speed) * 0.0085 + normals[i] * (math.cos(phase + i * speed) * 0.004 + 0.006 * s ** 3)) * s
        size = random.uniform(0.85, 1.25)
        shape = [size * min(1, 0.35 + 3 * i / count) * min(1, 0.15 + 2.4 * (1 - i / (count - 1))) for i in range(count)]
        at_temple = abs(start[0]) > 0.055 and start[2] < head.top - 0.055
        is_grey = random.random() < (0.75 if at_temple else 0.12)
        pieces[is_grey].append(tube(points, [0.0135 * s for s in shape], [0.0042 * s for s in shape], normals, around=5, start=random.random()))
    joined("hair", pieces[False], dark, bone="head")
    joined("hair_grey", pieces[True], grey, bone="head")


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    ochre, vest_color, linen = (0.135, 0.072, 0.018), (0.028, 0.020, 0.019), (0.52, 0.46, 0.34)
    leather, dark, brass = (0.085, 0.032, 0.014), (0.035, 0.016, 0.010), (0.22, 0.13, 0.045)
    hair_dark, hair_grey = (0.045, 0.034, 0.028), (0.24, 0.215, 0.185)
    paint(parts["toigo_wool_pants"], (0.045, 0.035, 0.030))
    parts["toigo_wool_pants"].name = "trousers"
    paint(parts["shoes03"], (0.05, 0.025, 0.014))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow009"], hair_dark)
    parts["eyebrow009"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, y = bones["neck_01"].head_local, bones["pelvis"].head_local.y
    waist = bones["spine_01"].head_local.z + 0.025
    collar_height, opening = neck.z + 0.09, neck.z - 0.150           # the shirt is open down to here
    print("HEAD waist", waist, "neck", neck)

    doublet = garment("doublet", body, skin, head, bones, waist - 0.015, 0.013, ochre, [(opening, 0.0), (neck.z, 0.070), (collar_height, 0.080)], True, 0)
    wide_sleeves(doublet, bones)
    shirt = garment("shirt", body, skin, head, bones, opening - 0.05, 0.006, linen, [(opening - 0.012, 0.0), (neck.z, 0.045), (collar_height, 0.060)], False, 0.003)
    strip = bmesh.new()         # only what looks out of the doublet, and a little below it
    strip.from_mesh(shirt.data)
    def is_visible(p): return p.y < neck.y and p.z > opening - 0.03 and abs(p.x) < 0.070 * (p.z - opening) / (neck.z - opening) + 0.025
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not is_visible(f.calc_center_median())], context="FACES")
    strip.to_mesh(shirt.data)
    strip.free()
    collar(skin, neck, linen)
    vest = garment("vest", body, skin, head, bones, waist - 0.015, 0.027, vest_color, [(waist - 0.02, 0.052), (opening, 0.066), (neck.z, 0.092), (collar_height, 0.100)], False, 0.006)

    # the vest stands off a little at the shoulders
    edge = abs(bones["upperarm_l"].head_local.x) + 0.014
    normals = [v.normal.copy() for v in vest.data.vertices]
    for v, normal in zip(vest.data.vertices, normals):
        if v.co.z > neck.z - 0.20: v.co += normal * 0.012 * max(0, 1 - max(0, edge - abs(v.co.x)) / 0.05)
    chest = surface(doublet, width=0.2)
    def on_dress(x, z):
        hit = chest.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))
        return hit[0], hit[1]
    clasps(on_dress, opening - 0.012, waist + 0.055, dark)

    inner = tails("doublet_skirt", surface(body, parts["toigo_wool_pants"], doublet, width=0.21), y, waist, 0.34, 0, (0.250, 0.225, 0.110), 24, 0.004, ochre)
    outer = tails("vest_skirt", surface(inner, vest, width=0.26), y, waist, 0.29, 0.30, (0.270, 0.240, 0.120), 19, 0.008, vest_color)
    around = surface(vest, doublet, inner, outer, width=0.27)
    belt = ring("belt", around, Vector((0, y, waist)), Vector((0, 0, 1)), [(-0.023, 0.001), (-0.022, 0.012), (0.022, 0.012), (0.023, 0.001)], dark, 80, smooth=30)
    on_belt = surface(belt)
    place = on_belt.ray_cast(Vector((0.004, -1, waist)), Vector((0, 1, 0)))[0]
    pin = [place + Vector((x, -0.007, 0)) for x in np.linspace(-0.026, 0.026, 5)]
    joined("buckle", [loop(place + Vector((0, -0.004, 0)), Vector((0, -1, 0)), (0.036, 0.036), 0.0040, corners=4),
                      tube(pin, [0.0028] * 5, [0.0028] * 5, [Vector((0, -1, 0))] * 5)], brass)
    x = -0.105
    cloth = surface(outer, inner)
    y_front = min(cloth.ray_cast(Vector((x, -1, waist - d)), Vector((0, 1, 0)))[0].y for d in (0.06, 0.10, 0.14))
    at_belt = on_belt.ray_cast(Vector((x, -1, waist)), Vector((0, 1, 0)))[0]
    pouch(Vector((x, min(y_front - 0.030, at_belt.y - 0.004), waist - 0.034)), at_belt, leather, dark)

    for side in "lr":
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("cuff_" + side, skin, hand, hand - elbow, [(-0.060, 0.006), (-0.045, 0.016), (-0.030, 0.018), (-0.008, 0.015), (0.004, 0.016), (0.003, 0.009), (-0.020, 0.004)], linen, 36, reach=0.07)

    scalp = head.place(head.scalp)
    front = scalp[:, 1].min()
    def is_hair(p, index): return 0.01 if index in head.scalp and index not in head.ears else -0.01
    hairs("hair_below", body, is_hair, lambda p: 0.007, hair_dark)
    wavy_hair(head, skin, neck, hair_dark, hair_grey)

    # a short beard: grey at the chin and the cheeks, the moustache is still dark
    def is_beard(p, index):
        if index not in head.inside or index in head.lips or index in head.ears: return -0.01
        t = min(1, max(0, (p.y - head.mouth_front) / (head.ear_front - head.mouth_front)))
        upper = head.mouth_bottom + 0.004 + (head.ear_middle - head.mouth_bottom) * t ** 1.9
        if abs(p.x) < 0.045 and p.z > head.mouth_bottom: return -0.01
        return min(upper - p.z, head.ear_front + 0.004 - p.y, p.z - (head.mouth_bottom - 0.050 + 0.030 * t), 0.01)
    def thickness(p): return 0.0022 + 0.0065 * max(0, 1 - abs(p.x) / 0.05)
    def falls(p, lock): return Vector((0, -0.001, -0.006 - lock)) * max(0, 1 - abs(p.x) / 0.05) * max(0, min(1, (head.mouth_bottom - p.z) / 0.03))
    hairs("beard", body, is_beard, thickness, hair_grey, falls)
    def is_moustache(p, index):
        if index not in head.inside or index in head.lips or p.y > head.mouth_front + 0.055: return -0.01
        half = abs(p.x)
        upper = head.mouth_top + 0.013 - 0.30 * max(0, half - 0.012)
        lower = head.mouth_top - 0.003 if half < 0.024 else head.mouth_bottom - 0.002
        return min(upper - p.z, p.z - lower, 0.035 - half, 0.01)
    hairs("moustache", body, is_moustache, lambda p: 0.0050, (0.075, 0.062, 0.052), lambda p, lock: Vector((0, -0.001, -0.003)))
