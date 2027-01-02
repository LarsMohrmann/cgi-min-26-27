# The wife of the farmer: a green woollen dress with rolled up sleeves, a dirty apron, a brown shawl with a fringe and a linen scarf around the head.
# A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from agnes import Front, Neckline, joined, lacing, shell, skirt, tube, wrinkle
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside
from elsbeth import apron, find_waist, press, smooth
from merchant import moves_like

ROLLED = 0.070          # the sleeves end so far below the elbow


class Draped:
    """Cloth that lies on the shoulders and falls from there: the place for every direction (0 = in front) and every distance from the neck"""
    def __init__(self, below, middle, length):
        self.columns, self.step = 120, 0.0125
        self.rows = int(length / self.step) + 2
        self.places = np.zeros((self.rows, self.columns, 3))
        for c in range(self.columns):
            angle = 2 * math.pi * c / self.columns
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            far, height = 1 / math.sqrt((out.x / 0.088) ** 2 + (out.y / 0.082) ** 2), middle.z
            for r in range(self.rows):
                self.places[r, c] = (middle.x + out.x * far, middle.y + out.y * far, height)
                ahead = middle + out * (far + self.step)
                ground = below.ray_cast(Vector((ahead.x, ahead.y, 2)), Vector((0, 0, -1)))[0]
                fall = min(self.step * 0.985, max(0.1 * self.step, height - (ground.z + 0.012))) if ground else self.step * 0.985
                far += math.sqrt(self.step ** 2 - fall ** 2)
                height -= fall
        for _ in range(5):
            around = (np.roll(self.places, 1, axis=1) + np.roll(self.places, -1, axis=1)) / 2
            self.places[1:] = self.places[1:] * 0.4 + around[1:] * 0.6
            self.places[1:-1] = self.places[1:-1] * 0.5 + (self.places[:-2] + self.places[2:]) * 0.25

    def at(self, angle, distance):
        c, r = angle / (2 * math.pi) * self.columns % self.columns, min(distance / self.step, self.rows - 1.001)
        i, k = int(c), int(r)
        a, b = self.places[k:k + 2, i], self.places[k:k + 2, (i + 1) % self.columns]
        row = a * (1 - c + i) + b * (c - i)
        return Vector(row[0] * (1 - r + k) + row[1] * (r - k))


def shawl(below, middle, body, bones, color):
    """A big woollen cloth around the shoulders. Its ends cross in front of the chest and go below the arms"""
    draped, rows, columns = Draped(below, middle, 0.50), 40, 150
    def place(u, t, further=0.0):           # u: -1 = the end on the right side of the chest, 0 = at the back, 1 = the left end. t: 0 = at the neck
        side, near_end = (1 if u > 0 else -1), abs(u) ** 5
        from_front = 1.02 * (1 - t) ** 1.15 - 0.34 * t            # where the edge is: it goes to the middle and beyond
        angle = side * (math.pi - (math.pi - from_front) * abs(u))
        length = np.interp(abs(u), [0, 0.25, 0.50, 0.75, 1], [0.44, 0.40, 0.335, 0.33, 0.35])
        length *= 1 + 0.05 * noise.noise((u * 3, 1, 0))
        p = draped.at(angle, length * t + further)
        out = Vector((math.sin(angle), -math.cos(angle), 0))
        wave = math.sin(angle * 7 + t * 5 * side + 3 * noise.noise((u * 2.2, t * 1.3, 3)))
        fold = 0.007 + 0.0100 * (1 + wave) * min(1, 0.25 + t) + 0.009 * noise.noise((u * 6, t * 3, 7)) + 0.012 * math.exp(-(t / 0.07) ** 2)
        over = 0.013 * near_end * min(1, t * 2) if side < 0 else 0          # the right end lies above the left one
        return p + out * (fold + over) + Vector((0, 0, 0.006 + 0.008 * max(0, 1 - t / 0.35))), out
    vertices, uvs = [], []
    for r in range(rows):
        for c in range(columns):
            u = c / (columns - 1) * 2 - 1
            vertices.append(place(u, r / (rows - 1))[0])
            uvs.append((c / columns * 4, r / rows))
    thing = turn_outside(new_thing("shawl", vertices, grid(rows, columns, False), uvs, color), middle - Vector((0, 0, 0.3)))          # humans.py gives it a second side
    # it moves like the body below it, but softly: between the back and a lifted arm is no crack
    tree = KDTree(len(body.data.vertices))
    for v in body.data.vertices: tree.insert(v.co, v.index)
    tree.balance()
    names = [bone.name for bone in bones]
    numbers = {g.index: names.index(g.name) for g in body.vertex_groups if g.name in names}
    weights = np.zeros((rows * columns, len(names)))
    for i, p in enumerate(vertices):
        for g in body.data.vertices[tree.find(p)[1]].groups:
            if g.group in numbers: weights[i, numbers[g.group]] = g.weight
    weights = weights.reshape(rows, columns, -1)
    for _ in range(22):
        p = np.pad(weights, ((1, 1), (1, 1), (0, 0)), mode="edge")
        weights = (p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:]) / 4
    for k, name in enumerate(names):
        if weights[..., k].max() < 0.01: continue
        group = thing.vertex_groups.new(name=name)
        for i, weight in enumerate(weights[..., k].reshape(-1)): group.add([i], weight, "REPLACE")
    random, threads = np.random.default_rng(3), []
    for u in np.linspace(-0.995, 0.995, 230):
        start, out = place(u, 0.99)
        length, aside = random.uniform(0.016, 0.036), Vector((-out.y, out.x, 0)) * random.normal(0, 0.006)
        points = [start + out * 0.003 + Vector((0, 0, -length * s)) + aside * s + out * 0.003 * math.sin(s * 5) for s in np.linspace(-0.2, 1, 5)]
        threads.append(tube(points, [0.0030, 0.0028, 0.0026, 0.0022, 0.0006], [0.0024, 0.0022, 0.0020, 0.0016, 0.0005], [out] * 5, around=4, start=random.random()))
    moves_like(joined("fringe", threads, color), thing)


class Around:
    """Places on the head, seen from its middle"""
    def __init__(self, head, skin):
        scalp = np.array([p for i, p in zip(head.scalp, head.place(head.scalp)) if i not in head.ears])
        self.skin, self.front, self.back = skin, scalp[:, 1].min(), scalp[:, 1].max()
        self.edge = scalp[scalp[:, 1].argmin(), 2]
        self.middle = Vector((0, (self.front + self.back) / 2, head.ear_middle + 0.045))

    def at(self, direction, high):
        direction = direction.normalized()
        place = self.skin.ray_cast(self.middle + direction * 0.3, -direction, 0.3)[0]
        return place + direction * high


def scarf(around, neck, color):
    """A linen cloth: from behind the forehead over the head, gathered and tied in the neck; its ends hang down"""
    rows, columns = 34, 72
    gathered = Vector((-0.16, 0.93, -0.50)).normalized()
    far, ways = np.zeros((rows, columns)), {}
    for c in range(columns):
        a = np.interp(c, [0, columns - 1], [-1.95, 1.95])            # from below one ear over the head to the other one
        start = Vector((math.sin(a), -0.66 + 0.92 * (abs(a) / 1.95) ** 1.5, math.cos(a))).normalized()
        for r in range(rows):
            t = r / (rows - 1)
            ways[r, c] = way = start.slerp(gathered, 0.985 * t) if start.dot(gathered) > -0.98 else start.lerp(gathered, t).normalized()
            far[r, c] = (around.at(way, 0) - around.middle).length
    for _ in range(12):             # cloth does not follow every dent
        p = np.pad(far, 1, mode="edge")
        far = np.maximum(far, (p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:]) / 4)
    vertices, uvs = [], []
    for r in range(rows):
        t = r / (rows - 1)
        for c in range(columns):
            k = c / (columns - 1)
            fold = math.sin(k * 46 + 3 * noise.noise((k * 4, t * 2, 0))) * (0.0020 + 0.0085 * t ** 1.3) * min(1, 12 * (1 - t)) + (0.002 + 0.008 * t) * noise.noise((k * 6, t * 3, 5))
            full = 0.017 + 0.020 * math.sin(math.pi * min(1, t * 1.05)) ** 2 - 0.001 * math.exp(-(t / 0.05) ** 2)         # room for the hair
            vertices.append(around.middle + ways[r, c] * (far[r, c] + full + fold))
            uvs.append((k * 2, t))
    turn_outside(new_thing("scarf", vertices, grid(rows, columns, False), uvs, color, thickness=0.003, bone="head"), around.middle)
    at = around.at(gathered, 0.030)
    out, pieces = Vector((-0.1, 1, -0.1)).normalized(), []
    pieces.append(tube([at + Vector((x, 0.004, z)) for x, z in ((-0.024, 0.010), (-0.014, 0.006), (0, 0), (0.014, -0.005), (0.024, -0.008))], [0.008, 0.017, 0.021, 0.017, 0.008], [0.007, 0.014, 0.017, 0.014, 0.007], [out] * 5, around=12))
    for sign, length, wide in ((-1, 0.150, 0.034), (1, 0.115, 0.028)):
        layers, across = 16, 15
        for face in (1, -1):        # seen from both sides
            v, u = [], []
            for i in range(layers):
                s = i / (layers - 1)
                for k in range(across):
                    x = k / (across - 1) * 2 - 1
                    half = wide * min(1, 0.35 + 1.6 * s) * (1 + 0.25 * s)
                    p = at + Vector((sign * (0.008 + 0.030 * s ** 0.8) + x * half, 0.010 + 0.014 * math.sin(s * 2.4) + 0.007 * math.sin(x * 6 + sign + s * 2), -0.006 - length * s * (1 - 0.18 * x * sign)))
                    v.append(p + Vector((0, 0.0012 * face, 0)))
                    u.append((x * 0.2, s * 0.4))
            faces = grid(layers, across, False)
            a, b, c = [v[j] for j in faces[0][:3]]
            if (b - a).cross(c - a).y * face < 0: faces = [f[::-1] for f in faces]
            pieces.append((v, faces, u))
    joined("scarf_ends", pieces, color, bone="head")


def hair(around, skin, color, light, thick=1.0):
    """Parted in the middle and combed back below the scarf; some strands came loose"""
    random, pieces = np.random.default_rng(14), {False: [], True: []}
    for sign in (1, -1):
        for k in range(64):
            t = k / 63              # 0 = at the forehead
            start = (Vector((0, around.front - 0.010 + 0.075 * t, around.edge - 0.005 + 0.055 * min(1, 3 * t) ** 0.5)) - around.middle).normalized()
            over = Vector((sign * 1.0, -0.74 + 0.75 * t, 0.35 - 0.05 * t))
            end = Vector((sign * 0.75, 0.75, -0.30))
            lift = random.uniform(0.004, 0.008)
            points, normals = [], []
            for s in np.linspace(0, 1, 22):
                way = start * (1 - s) ** 2 + over * 2 * s * (1 - s) + end * s * s + Vector((sign * 0.03, 0, 0))
                points.append(around.at(way, lift + 0.002 * math.sin(s * 9 + k * 1.7)))
                normals.append(way.normalized())
            shape = [min(1, 0.55 + 5 * s) * min(1, 0.45 + 3 * (1 - s)) for s in np.linspace(0, 1, 22)]
            pieces[k > 8 and random.random() < 0.30].append(tube(smooth(points, 3), [0.0054 * s for s in shape], [0.0038 * s for s in shape], normals, around=5, start=random.random()))
    joined("hair", pieces[False], color, bone="head")
    joined("hair_light", pieces[True], light, bone="head")
    loose = []
    for _ in range(18):
        sign = random.choice((-1, 1))
        begin = around.at(Vector((sign * random.uniform(0.62, 0.9), random.uniform(-0.72, -0.15), random.uniform(0.0, 0.5))), 0.010)
        points, length, turn = [], random.uniform(0.05, 0.13), random.uniform(0, 6.28)
        for s in np.linspace(0, 1, 16):
            p = begin + Vector((sign * 0.012 * math.sin(s * 3), 0.008 * math.sin(turn + s * 5) + 0.006 * s, -length * s))
            near, normal, _, _ = skin.find_nearest(p)
            if (p - near).dot(normal) < 0.006: p = near + normal * 0.006
            points.append(p)
        loose.append(tube(smooth(points, 3), [0.0016 * thick * (1 - 0.7 * s) for s in np.linspace(0, 1, 16)], [0.0012 * thick * (1 - 0.7 * s) for s in np.linspace(0, 1, 16)], [Vector((sign * 0.7, -0.7, 0))] * 16, around=4, start=random.random()))
    joined("strands", loose, color, bone="head")


def hair_below(head, body, color):
    """Short hair close to the head, with a soft line at the forehead, without corners"""
    amount = np.array([0.01 if v.index in head.scalp and v.index not in head.ears else -0.01 for v in body.data.vertices])
    a, b = np.array([edge.vertices for edge in body.data.edges]).T
    for _ in range(3):
        total, count = amount * 2, np.full(len(amount), 2.0)
        for i, k in ((a, b), (b, a)):
            np.add.at(total, i, amount[k])
            np.add.at(count, i, 1)
        amount = total / count
    def is_hair(p, index): return -0.01 if index in head.ears or index not in head.inside else amount[index] + 0.002
    hairs("hair_below", body, is_hair, lambda p: 0.006, color)


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    green, linen, brown = (0.058, 0.066, 0.024), (0.40, 0.33, 0.20), (0.062, 0.036, 0.027)
    grey, light = (0.125, 0.105, 0.085), (0.27, 0.235, 0.18)
    paint(parts["shoes03"], (0.05, 0.030, 0.020))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow001"], (0.075, 0.055, 0.040))
    parts["eyebrow001"].name = "eyebrows"
    parts["eyelashes01"].name = "eyelashes"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, y = bones["neck_01"].head_local, bones["pelvis"].head_local.y
    arm = (bones["hand_l"].head_local - bones["lowerarm_l"].head_local).length
    waist, waist_y, bust = find_waist(head, bones, 0.020)
    print("HEAD waist", waist, waist_y, "bust", bust, "neck", neck, "top", head.top, "shoulder", bones["upperarm_l"].head_local, "elbow", bones["lowerarm_l"].head_local, "arm", arm)

    line = Neckline(neck, neck.z - 0.115, neck.z - 0.035, 0.080)
    front = Front(skin, waist - 0.05, neck.z - 0.02, bust)
    bodice = shell("bodice", body, skin, head, bones, waist, 0.010, line, green, front, free=arm - ROLLED)
    wrinkle(bodice, bones)
    chemise = shell("chemise", body, skin, head, bones, waist, 0.0055, Neckline(neck, line.bottom + 0.012, line.back + 0.010, line.wide - 0.011), linen, front, sleeves=False)
    strip = bmesh.new()         # only what looks out of the dress, and a little below it
    strip.from_mesh(chemise.data)
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not line.is_open(f.calc_center_median(), 0.02)], context="FACES")
    strip.to_mesh(chemise.data)
    strip.free()
    for thing, thick in ((bodice, 0.003), (chemise, 0.004)):
        solid = thing.modifiers.new("Thickness", "SOLIDIFY")
        solid.thickness, solid.offset = thick, 1
    long_skirt = skirt(surface(body, bodice, width=0.23), y, waist, green, (0.350, 0.335), waist_y)
    outside = surface(bodice)
    def on_dress(x, z): return outside.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[:2]
    lacing(on_dress, line.bottom - 0.010, line.bottom - 0.12, (0.020, 0.022, 0.010), linen, linen)
    for v in bpy.data.objects["lacing_gap"].data.vertices: v.co.z = min(v.co.z, line.bottom - 0.022)
    cloth = apron(surface(bodice, long_skirt, width=0.5), y, waist, linen)
    band = ring("apron_band", surface(bodice, long_skirt, width=0.24), Vector((0, waist_y, waist)), Vector((0, 0, 1)), [(-0.026, -0.010), (-0.025, 0.006), (-0.012, 0.010), (-0.003, 0.008), (0.008, 0.010), (0.020, 0.008), (0.024, 0.005), (0.024, -0.010)], linen, 96, smooth=30)
    for v in band.data.vertices: v.co.z += 0.003 * math.sin(math.atan2(v.co.x, -v.co.y) * 3 + 1) + 0.0015 * noise.noise(v.co * 40)
    press(band, (bodice, long_skirt, cloth), waist, waist_y)
    for side in "lr":           # the sleeve, and the lining that is turned over it
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("roll_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.055, 0.008), (ROLLED - 0.050, 0.022), (ROLLED - 0.034, 0.027), (ROLLED - 0.018, 0.024), (ROLLED - 0.012, 0.010)], green, 40, reach=0.11)
        ring("cuff_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.026, 0.010), (ROLLED - 0.022, 0.029), (ROLLED - 0.006, 0.034), (ROLLED + 0.008, 0.029), (ROLLED + 0.014, 0.031), (ROLLED + 0.028, 0.025), (ROLLED + 0.034, 0.014), (ROLLED + 0.030, 0.002)], linen, 44, reach=0.11)
    shawl(surface(body, bodice), neck + Vector((0, 0.008, 0.006)), body, bones, brown)

    around = Around(head, skin)
    hair_below(head, body, grey)
    hair(around, skin, grey, light)
    scarf(around, neck, linen)
