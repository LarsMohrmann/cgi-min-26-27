# The cloth merchant at the market: an ochre doublet with rolled up sleeves, over it a sleeveless gown with a red border, and a soft red cap.
# A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from agnes import joined, loop, tube
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside
from baxmann import collar, garment, tails

ROLLED = 0.075          # the sleeves end so far below the elbow


def loose_sleeves(doublet, bones):
    """Soft wool: wide at the upper arm, with folds across, above the rolled end a little wider"""
    for v in doublet.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
        if abs(v.co.x) < abs(shoulder.x) - 0.01: continue
        along = (v.co - elbow).dot((hand - shoulder).normalized())
        t = 1 + along / (elbow - shoulder).length          # 0 = shoulder, 1 = elbow
        axis = shoulder.lerp(elbow, max(0, t)) if t < 1 else elbow.lerp(hand, min(1, along / (hand - elbow).length))
        wide = np.interp(t, [0.15, 0.30, 0.65, 1.0, 1.3], [0, 0.007, 0.016, 0.018, 0.016])
        wave = math.sin(along * 85 + 3.5 * noise.noise(v.co * 9)) + 1.2 * noise.noise(v.co * 16)
        v.co += (v.co - axis).normalized() * (wide + 0.0042 * wave * min(1, wide / 0.016))


def band(points, inwards, cloth, wide, thick):
    """A flat border that lies on the cloth along its edge. inwards: from the edge to the cloth"""
    cloth = BVHTree.FromPolygons([v.co.copy() for v in cloth.data.vertices], [list(p.vertices) for p in cloth.data.polygons])
    for _ in range(14): points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
    for _ in range(12): inwards = [inwards[0]] + [(a + b + c).normalized() for a, b, c in zip(inwards, inwards[1:], inwards[2:])] + [inwards[-1]]
    places, normals = [], []
    for p, way in zip(points, inwards):
        place, normal, _, _ = cloth.find_nearest(p + way * wide * 0.75)
        places.append(place)       # the cloth has a thickness
        normals.append(normal if not normals or normal.dot(normals[-1]) > 0 else -normal)
    for _ in range(4): normals = [normals[0]] + [(a + b + c).normalized() for a, b, c in zip(normals, normals[1:], normals[2:])] + [normals[-1]]
    for _ in range(3):          # on top of every little bump, but without a step
        tops = []
        for i, (p, n) in enumerate(zip(places, normals)):
            side = (places[min(i + 1, len(places) - 1)] - places[max(i - 1, 0)]).normalized().cross(n) * wide * 0.8
            hits = [cloth.ray_cast(p + side * s + n * 0.02, -n, 0.03)[0] for s in (-1, -0.5, 0, 0.5, 1)]
            tops.append(max([0] + [(hit - p).dot(n) for hit in hits if hit]))
        places = [p + n * top for p, n, top in zip(places, normals, tops)]
        places = [places[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(places, places[1:], places[2:])] + [places[-1]]
    return tube([p + n * 0.0060 for p, n in zip(places, normals)], [wide] * len(places), [thick] * len(places), normals, around=8)


def borders(thing):
    """The open edges of a piece of cloth: for each one the points and the directions to the cloth, all 12 mm"""
    shape = bmesh.new()
    shape.from_mesh(thing.data)
    edges, chains = {e for e in shape.edges if e.is_boundary}, []
    while edges:
        edge = edges.pop()
        points, inwards, v = [], [], edge.verts[0]
        while edge:
            middle = (edge.verts[0].co + edge.verts[1].co) / 2
            points.append(middle.copy())
            inwards.append((edge.link_faces[0].calc_center_median() - middle).normalized())
            v = edge.other_vert(v)
            edge = next((e for e in v.link_edges if e in edges), None)
            edges.discard(edge)
        few = [0]
        for i, p in enumerate(points):
            if (p - points[few[-1]]).length > 0.012: few.append(i)
        chains.append(([points[i] for i in few], [inwards[i] for i in few]))
    shape.free()
    return chains


def moves_like(thing, cloth):
    """Takes the bones of the nearest place of the cloth below it"""
    tree = KDTree(len(cloth.data.vertices))
    for v in cloth.data.vertices: tree.insert(v.co, v.index)
    tree.balance()
    for group in cloth.vertex_groups: thing.vertex_groups.new(name=group.name)
    for v in thing.data.vertices:
        for g in cloth.data.vertices[tree.find(v.co)[1]].groups: thing.vertex_groups[g.group].add([v.index], g.weight, "REPLACE")


def connected(pieces):
    """The cuts leave small gaps in an edge: pieces that end close to each other become one"""
    pieces = list(pieces)
    while True:
        near = [(a, b, i, k) for a in range(len(pieces)) for b in range(a) for i in (0, -1) for k in (0, -1) if (pieces[a][0][i] - pieces[b][0][k]).length < 0.05]
        if not near: return pieces
        a, b, i, k = near[0]
        one, other = pieces.pop(a), pieces.pop(b)
        if i == 0: one = one[0][::-1], one[1][::-1]
        if k == -1: other = other[0][::-1], other[1][::-1]
        pieces.append((one[0] + other[0], one[1] + other[1]))


def soft_cap(head, color):
    """A band around the head, above it a wide bag of wool that falls to his right side"""
    scalp = np.array([p for i, p in zip(head.scalp, head.place(head.scalp)) if i not in head.ears])
    above = scalp[scalp[:, 2] > head.top - 0.10]
    low, high = above.min(axis=0), above.max(axis=0)
    size = Vector((high[0] + 0.015, (high[1] - low[1]) / 2 + 0.016, 1))
    middle = Vector((0, (high[1] + low[1]) / 2 + 0.002, head.top - 0.052))
    place = Matrix.Translation(middle) @ Matrix.Rotation(math.radians(-9), 4, "Y") @ Matrix.Rotation(math.radians(-15), 4, "X")
    falls_to = Vector((-0.90, 0.42, 0)).normalized()
    # how far from the axis (1 = the band) and how high
    edge = [(0.97, 0.002), (0.99, -0.010), (1.05, -0.012), (1.08, -0.002), (1.07, 0.012), (1.02, 0.019)]
    bag = [(np.interp(k, [0, 0.12, 0.30, 0.45, 0.65, 0.85, 1], [1.02, 1.18, 1.32, 1.29, 0.98, 0.50, 0]), np.interp(k, [0, 0.12, 0.30, 0.45, 0.65, 0.85, 1], [0.021, 0.024, 0.040, 0.060, 0.074, 0.080, 0.081]), k) for k in np.linspace(0.05, 1, 22)]
    columns, vertices, uvs = 72, [], []
    for r, (wide, height, k) in enumerate([(w, h, 0) for w, h in edge] + bag):
        for c in range(columns):
            angle = 2 * math.pi * c / columns
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            down = max(0, out.dot(falls_to)) ** 1.4 * math.sin(math.pi * min(1, k) ** 0.75) if k else 0
            fold = (0.007 * noise.noise(out * 2.3 + Vector((0, 0, k * 2))) + 0.0035 * math.sin(angle * 11 + 4 * noise.noise(out * 2)) * (1 - k)) * min(1, 5 * k) * min(1, 4 * (1 - k))
            p = Vector((out.x * size.x * wide, out.y * size.y * wide, height)) + out * (0.050 * down + fold * 1.5) + Vector((0, 0, fold - 0.088 * down))
            vertices.append(place @ p)
            uvs.append((c / columns * 3, r * 0.06))
    turn_outside(new_thing("cap", vertices, grid(len(edge) + len(bag), columns, True), uvs, color, bone="head"), middle + Vector((0, 0, 0.03)))
    return place, size


def curls(head, skin, below, color, grey):
    """Short curls that hang down below the cap"""
    random = np.random.default_rng(5)
    scalp = np.array([p for i, p in zip(head.scalp, head.place(head.scalp)) if i not in head.ears])
    front, back, pieces, starts = scalp[:, 1].min(), scalp[:, 1].max(), {False: [], True: []}, []
    for p in scalp[random.permutation(len(scalp))]:
        if p[2] < below and p[1] > front + 0.035 and all(np.linalg.norm(p - q) > 0.0095 for q in starts): starts.append(p)
    for start in starts:
        middle, length = Vector(start), random.uniform(0.045, 0.075)
        phase, turn, size = random.uniform(0, 6.28), random.choice((-1, 1)) * random.uniform(0.80, 1.05), random.uniform(0.0065, 0.0105)
        points, normals, count = [], [], 15
        for i in range(count):
            s = i / (count - 1)
            near, normal, _, _ = skin.find_nearest(middle)
            far = 0.007 + 0.010 * min(1, 3 * s)
            if (middle - near).dot(normal) < far: middle = near + normal * far
            side = normal.cross(Vector((0, 0, 1))).normalized()
            angle = phase + turn * i
            points.append(middle + (side * math.cos(angle) + normal * math.sin(angle)) * size * min(1, 0.3 + 2 * s))
            normals.append((normal + side * 0.4 * math.cos(angle)).normalized())
            middle = middle + (Vector((0, 0.15 if start[1] < 0 else 0, -1)) + normal * 0.10).normalized() * length / count
        shape = [min(1, 0.5 + 3 * i / count) * min(1, 0.25 + 2.5 * (1 - i / (count - 1))) for i in range(count)]
        is_grey = random.random() < (0.65 if start[1] < (front + back) / 2 else 0.25)
        pieces[is_grey].append(tube(points, [0.0068 * s for s in shape], [0.0040 * s for s in shape], normals, around=5, start=random.random()))
    joined("hair", pieces[False], color, bone="head")
    joined("hair_grey", pieces[True], grey, bone="head")


def flap_pouch(place, on_belt, leather, dark, brass):
    """A leather bag with a flap, closed with a stud"""
    profile = [(0.000, 0.028), (-0.006, 0.036), (-0.030, 0.043), (-0.060, 0.051), (-0.090, 0.056), (-0.115, 0.053), (-0.135, 0.040), (-0.146, 0.020), (-0.148, 0.001)]
    columns = 40
    def at(z, wide, angle, further=0.0):
        bump = 1 + 0.06 * noise.noise((math.sin(angle) * 1.5, math.cos(angle) * 1.5, z * 25))
        return place + Vector((math.sin(angle) * (wide * bump + further), -math.cos(angle) * (wide * 0.52 * bump + further), z))
    vertices = [at(z, wide, 2 * math.pi * c / columns) for z, wide in profile for c in range(columns)]
    uvs = [(c / columns, z * 4) for z, _ in profile for c in range(columns)]
    turn_outside(new_thing("pouch", vertices, grid(len(profile), columns, True), uvs, leather, bone="pelvis"), place + Vector((0, 0, -0.08)))
    heights, wides = [-z for z, _ in profile], [w for _, w in profile]
    vertices, uvs, rows, across = [], [], 14, 25
    for r in range(rows):
        for c in range(across):
            angle = (c / (across - 1) * 2 - 1) * 1.45
            z = 0.004 - r / (rows - 1) * (0.030 + 0.062 * math.cos(angle / 1.45 * math.pi / 2) ** 0.6)
            vertices.append(at(z, np.interp(-z, heights, wides), angle, 0.0035))
            uvs.append((c / across, z * 4))
    turn_outside(new_thing("pouch_flap", vertices, grid(rows, across, False), uvs, dark, thickness=0.003, bone="pelvis"), place + Vector((0, 0.01, -0.05)))
    lid = [at(z, w, 2 * math.pi * c / columns, 0.001) for z, w in ((0.000, 0.028), (0.006, 0.020), (0.007, 0.001)) for c in range(columns)]
    turn_outside(new_thing("pouch_top", lid, grid(3, columns, True), [(0, 0)] * len(lid), dark, bone="pelvis"), place + Vector((0, 0, -0.05)))
    front = at(-0.076, np.interp(0.076, heights, wides), 0, 0.006)
    joined("pouch_stud", [tube([front + Vector((0, -d, 0)) for d in (-0.002, 0.002, 0.004, 0.005)], [0.007, 0.007, 0.0045, 0.0004], [0.007, 0.007, 0.0045, 0.0004], [Vector((0, 0, 1))] * 4, around=10)], brass, bone="pelvis")
    strap = [(place + Vector((0, -0.004, -0.004))).lerp(on_belt + Vector((0, -0.003, 0.018)), t) for t in np.linspace(0, 1, 5)]
    joined("pouch_strap", [tube(strap, [0.011] * 5, [0.0025] * 5, [Vector((0, -1, 0))] * 5, around=8)], dark, bone="pelvis")


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    ochre, teal, red, linen = (0.36, 0.20, 0.030), (0.016, 0.060, 0.066), (0.22, 0.035, 0.022), (0.52, 0.46, 0.34)
    leather, dark, brass = (0.085, 0.040, 0.022), (0.050, 0.024, 0.014), (0.22, 0.13, 0.045)
    hair_dark, hair_grey = (0.085, 0.062, 0.045), (0.20, 0.17, 0.135)
    paint(parts["toigo_wool_pants"], (0.050, 0.022, 0.036))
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
    waist = bones["spine_01"].head_local.z + 0.020
    collar_height, opening = neck.z + 0.09, neck.z - 0.120
    arm = (bones["hand_l"].head_local - bones["lowerarm_l"].head_local).length
    print("HEAD waist", waist, "neck", neck, "top", head.top, "lower arm", arm)

    doublet = garment("doublet", body, skin, head, bones, waist - 0.015, 0.010, ochre, [(opening, 0.0), (neck.z, 0.062), (collar_height, 0.075)], True, 0, free=arm - ROLLED)
    loose_sleeves(doublet, bones)
    shirt = garment("shirt", body, skin, head, bones, opening - 0.05, 0.005, linen, [(opening - 0.012, 0.0), (neck.z, 0.040), (collar_height, 0.055)], False, 0.003)
    strip = bmesh.new()         # only what looks out of the doublet, and a little below it
    strip.from_mesh(shirt.data)
    def is_visible(p): return p.y < neck.y and p.z > opening - 0.03 and abs(p.x) < 0.062 * (p.z - opening) / (neck.z - opening) + 0.025
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not is_visible(f.calc_center_median())], context="FACES")
    strip.to_mesh(shirt.data)
    strip.free()
    collar(skin, neck, linen)
    half_open = [(waist - 0.02, 0.080), (opening, 0.078), (neck.z, 0.088), (collar_height, 0.096)]
    gown = garment("gown", body, skin, head, bones, waist - 0.015, 0.022, teal, half_open, False, 0.005)
    shape = bmesh.new()         # the cuts leave tiny triangles, which would stick out of the thick cloth
    shape.from_mesh(gown.data)
    bmesh.ops.remove_doubles(shape, verts=shape.verts[:], dist=0.004)
    shape.to_mesh(gown.data)
    shape.free()
    edge = abs(bones["upperarm_l"].head_local.x) + 0.014        # it stands off a little at the shoulders
    normals = [v.normal.copy() for v in gown.data.vertices]
    for v, normal in zip(gown.data.vertices, normals):
        if v.co.z > neck.z - 0.22: v.co += normal * 0.016 * max(0, 1 - max(0, edge - abs(v.co.x)) / 0.05)

    chest = surface(doublet, width=0.2)
    def on_dress(x, z): return chest.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[:2]
    buttons = []
    for z in np.linspace(opening - 0.016, waist + 0.050, 9):
        place, normal = on_dress(0.004, z)
        shape = [0.0070, 0.0082, 0.0062, 0.0004]
        buttons.append(tube([place + normal * d for d in (0.000, 0.004, 0.0075, 0.0085)], shape, shape, [Vector((0, 0, 1))] * 4, around=10))
    joined("buttons", buttons, leather)
    seam = [on_dress(-0.006, z) for z in np.linspace(opening - 0.004, waist + 0.025, 30)]
    joined("seam", [tube([p + n * 0.0004 for p, n in seam], [0.0024] * 30, [0.0016] * 30, [n for _, n in seam])], tuple(c * 0.55 for c in ochre))

    inner = tails("doublet_skirt", surface(body, parts["toigo_wool_pants"], doublet, width=0.21), y, waist, 0.66, 0, (0.205, 0.185, 0.120), 9, 0.004, ochre)
    outer = tails("gown_skirt", surface(inner, gown, width=0.27), y, waist, 0.30, 0.46, (0.265, 0.235, 0.190), 14, 0.006, teal)
    upper, edges = [], []
    for points, inwards in borders(gown):           # around the arms, and along the front and the neck
        keep = [i for i, p in enumerate(points) if p.z > waist + 0.004]
        if len(keep) < 4: continue
        start = next((k + 1 for k in range(len(keep) - 1) if keep[k + 1] != keep[k] + 1), 0)       # begins behind the gap at the belt
        keep = keep[start:] + keep[:start]
        if len(keep) == len(points) > 12: upper.append(band(points + points[:3], inwards + inwards[:3], gown, 0.0125, 0.0045))     # closed: an arm
        else: edges.append(([points[i] for i in keep], [inwards[i] for i in keep]))
    for points, inwards in connected(edges):
        if len(points) > 12: upper.append(band(points, inwards, gown, 0.0125, 0.0045))
    moves_like(joined("border", upper, red), gown)
    lower, rows, columns = [], 44, 132
    at = [v.co.copy() for v in outer.data.vertices]
    for first, second in ((0, 4), (columns - 1, columns - 5)):
        lower.append(band([at[r * columns + first] for r in range(rows)], [(at[r * columns + second] - at[r * columns + first]).normalized() for r in range(rows)], outer, 0.0125, 0.0045))
    joined("border_skirt", lower, red, swing=1)

    around = surface(gown, doublet, inner, outer, width=0.27)
    belt = ring("belt", around, Vector((0, y, waist)), Vector((0, 0, 1)), [(-0.019, -0.025), (-0.018, 0.007), (0.018, 0.007), (0.019, -0.025)], dark, 80, smooth=8)
    on_belt = surface(belt)
    place = on_belt.ray_cast(Vector((0.030, -1, waist)), Vector((0, 1, 0)))[0]
    pin = [place + Vector((x, -0.007, 0)) for x in np.linspace(-0.025, 0.025, 5)]
    joined("buckle", [loop(place + Vector((0, -0.004, 0)), Vector((0, -1, 0)), (0.034, 0.032), 0.0038, corners=4),
                      tube(pin, [0.0026] * 5, [0.0026] * 5, [Vector((0, -1, 0))] * 5)], brass)
    skirts = surface(inner, outer)
    def hanging(x, z):
        hits = [skirts.ray_cast(Vector((x, -1, z + d)), Vector((0, 1, 0)))[0] for d in (-0.02, 0, 0.02)]
        return Vector((x, min(h.y for h in hits if h) - 0.006, z))
    end = [on_belt.ray_cast(Vector((0.070, -1, waist)), Vector((0, 1, 0)))[0] + Vector((0, -0.003, 0))] + [hanging(0.070 + 0.006 * math.sin(d * 14), waist - 0.02 - d) for d in np.linspace(0, 0.21, 12)]
    for i in range(2, len(end)): end[i].y = min(end[i].y, end[i - 1].y + 0.002)
    joined("belt_end", [tube(end, [0.016] * 11 + [0.012, 0.003], [0.0025] * 13, [Vector((0, -1, 0))] * 13, around=8)], dark, swing=1)
    x = -0.085
    y_front = min(hanging(x, waist - d).y for d in (0.06, 0.10, 0.14, 0.17))
    at_belt = on_belt.ray_cast(Vector((x, -1, waist)), Vector((0, 1, 0)))[0]
    flap_pouch(Vector((x, min(y_front - 0.026, at_belt.y - 0.004), waist - 0.040)), at_belt, leather, dark, brass)

    for side in "lr":           # the end of the sleeve and the one of the shirt, both rolled up
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("roll_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.035, 0.012), (ROLLED - 0.034, 0.029), (ROLLED - 0.018, 0.033), (ROLLED + 0.002, 0.030), (ROLLED + 0.010, 0.022), (ROLLED + 0.006, 0.008)], ochre, 40, reach=0.10)
        ring("cuff_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.005, 0.006), (ROLLED + 0.006, 0.024), (ROLLED + 0.018, 0.027), (ROLLED + 0.028, 0.021), (ROLLED + 0.036, 0.023), (ROLLED + 0.046, 0.017), (ROLLED + 0.049, 0.007), (ROLLED + 0.044, 0.002)], linen, 40, reach=0.10)

    place, size = soft_cap(head, red)
    front = head.place(head.scalp)[:, 1].min()
    def is_hair(p, index): return min(0.01, p.y - front - 0.040) if index in head.scalp and index not in head.ears else -0.01
    hairs("hair_below", body, is_hair, lambda p: 0.006, hair_dark)
    curls(head, skin, head.top - 0.050, hair_dark, hair_grey)
    for thing in ("hair", "hair_grey", "hair_below"):        # nothing of it goes through the cap
        for v in bpy.data.objects[thing].data.vertices:
            p = place.inverted() @ v.co
            wide = math.hypot(p.x / size.x, p.y / size.y)
            if p.z > -0.016:
                limit = 0.94 * math.sqrt(max(0.02, 1 - (max(0, p.z) / 0.066) ** 2))
                if wide > limit: p.x, p.y = p.x * limit / wide, p.y * limit / wide
                v.co = place @ Vector((p.x, p.y, min(p.z, 0.062)))

    # a moustache and a pointed beard at the chin
    def is_beard(p, index):
        if index not in head.inside or index in head.lips or p.y > head.mouth_front + 0.045: return -0.01
        low = head.mouth_bottom - p.z
        return min(low - 0.004, 0.010 + 0.7 * max(0, low - 0.010) - abs(p.x), 0.023 - abs(p.x), 0.056 - low, 0.01)
    def falls(p, lock): return Vector((0, -0.004, -0.020 - lock * 2)) * max(0, 1 - abs(p.x) / 0.026) * max(0, min(1, (head.mouth_bottom - 0.012 - p.z) / 0.03))
    hairs("beard", body, is_beard, lambda p: 0.0080, hair_grey, falls)
    def is_moustache(p, index):
        if index not in head.inside or index in head.lips or p.y > head.mouth_front + 0.055: return -0.01
        half = abs(p.x)
        upper = head.mouth_top + 0.011 - 0.22 * max(0, half - 0.012)
        lower = head.mouth_top - 0.002 + 0.10 * max(0, half - 0.018)
        return min(upper - p.z, p.z - lower, half - 0.0015, 0.034 - half, 0.01)
    hairs("moustache", body, is_moustache, lambda p: 0.0055, tuple((a + b) / 2 for a, b in zip(hair_dark, hair_grey)), lambda p, lock: Vector((0, -0.001, -0.002)))
