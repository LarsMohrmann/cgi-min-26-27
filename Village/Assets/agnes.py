# The dress and the long hair of Agnes: a first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside


class Neckline:
    """A wide square neckline: bottom = its height in front, back = its height at the back"""
    def __init__(self, neck, bottom, back, wide):
        self.neck, self.bottom, self.back, self.wide = neck, bottom, back, wide

    def side(self, z):
        return self.wide + 0.022 * (z - self.bottom) / (self.neck.z - self.bottom)

    def is_open(self, p, larger=0.0):
        lowest = (self.bottom if p.y < self.neck.y else self.back) - larger
        return p.z > lowest and abs(p.x) < self.side(p.z) + larger


class Front:
    """The front of the upper body as cloth sees it: it goes straight from one side to the other and does not follow the body in between.
    Below the bust it falls more steeply than the body."""
    def __init__(self, skin, bottom, top, bust):
        self.xs, self.zs = np.linspace(-0.15, 0.15, 61), np.linspace(bottom, top, 60)
        self.y = np.zeros((60, 61))
        for r, z in enumerate(self.zs):
            for c, x in enumerate(self.xs):
                hit = skin.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[0]
                self.y[r, c] = min(hit.y, 0.05) if hit else 0.05
            self.y[r] = self.stretched(self.xs, self.y[r])
        below = self.zs < bust + 0.01
        for c in range(61): self.y[below, c] = 0.4 * self.y[below, c] + 0.6 * self.stretched(self.zs[below], self.y[below, c])
        for _ in range(4):
            p = np.pad(self.y, 1, mode="edge")
            self.y = (p[1:-1, 1:-1] * 2 + p[:-2, 1:-1] + p[2:, 1:-1] + p[1:-1, :-2] + p[1:-1, 2:]) / 6

    @staticmethod
    def stretched(places, values):
        """The convex line in front of these points"""
        line = []
        for p in zip(places, values):
            while len(line) > 1 and (line[-1][0] - line[-2][0]) * (p[1] - line[-2][1]) <= (line[-1][1] - line[-2][1]) * (p[0] - line[-2][0]): line.pop()
            line.append(p)
        return np.interp(places, *zip(*line))

    def at(self, x, z):
        r = np.clip((z - self.zs[0]) / (self.zs[1] - self.zs[0]), 0, 58.999)
        k = int(r)
        return np.interp(x, self.xs, self.y[k] * (1 - r + k) + self.y[k + 1] * (r - k))


def shell(name, body, skin, head, bones, waist, distance, neckline, color, front, sleeves=True, free=0.035):
    """Tight clothes: the skin moved outwards, then pulled tight like cloth, so that it does not go into every hollow.
    It keeps the bones of the skin, so it moves exactly like the body.
    free: how much of the lower arm the sleeves leave free"""
    shape = bmesh.new()
    shape.from_mesh(body.data)
    shape.verts.ensure_lookup_table()
    def belongs(v):
        if v.index not in head.inside or v.co.z < waist - 0.07 or v.co.z > neckline.neck.z + 0.05: return False
        side = "l" if v.co.x > 0 else "r"
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        if abs(v.co.x) < 0.24: return True
        return sleeves and (v.co - elbow).dot((hand - elbow).normalized()) < (hand - elbow).length - free + 0.023
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not belongs(v)], context="VERTS")
    bmesh.ops.delete(shape, geom=[v for v in shape.verts if not v.link_faces], context="VERTS")
    bmesh.ops.subdivide_edges(shape, edges=shape.edges[:], cuts=1, use_grid_fill=True, smooth=1.0)
    shape.normal_update()
    for v in shape.verts: v.co += v.normal * distance
    for _ in range(60):
        places = [v.co if v.is_boundary else sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) for v in shape.verts]
        for v, p in zip(shape.verts, [p.copy() for p in places]):
            near, normal, _, _ = skin.find_nearest(p)
            inside = distance - (p - near).dot(normal)
            v.co = p + normal * inside if inside > 0 else p

    shape.normal_update()
    for v in shape.verts:
        if v.normal.y < 0 and abs(v.co.x) < 0.15 and front.zs[0] < v.co.z < front.zs[-1]:
            amount = min(1, -3 * v.normal.y, (0.15 - abs(v.co.x)) / 0.03, (front.zs[-1] - v.co.z) / 0.03)
            v.co.y += (min(v.co.y, front.at(v.co.x, v.co.z) - distance) - v.co.y) * amount
    for _ in range(8):          # firm cloth: no small details of the body
        places = [v.co.copy() if v.is_boundary else v.co * 0.4 + 0.6 * sum((e.other_vert(v).co for e in v.link_edges), Vector()) / len(v.link_edges) for v in shape.verts]
        for v, p in zip(shape.verts, places): v.co = p
    shape.normal_update()
    for v in shape.verts: v.co += v.normal * 0.003

    # clean edges: cut along planes, then take away what is between them
    def cut(place, normal, faces, clear=False):
        geometry = list({v for f in faces for v in f.verts}) + list({e for f in faces for e in f.edges}) + faces
        bmesh.ops.bisect_plane(shape, geom=geometry, plane_co=place, plane_no=normal, clear_outer=clear)
    top = lambda: [f for f in shape.faces if f.calc_center_median().z > min(neckline.bottom, neckline.back) - 0.05 and abs(f.calc_center_median().x) < 0.19]
    for sign in (1, -1):
        a, b = Vector((sign * neckline.side(neckline.bottom), 0, neckline.bottom)), Vector((sign * neckline.side(neckline.neck.z), 0, neckline.neck.z))
        cut(a, (b - a).cross(Vector((0, 1, 0))).normalized(), top())
    cut(Vector((0, 0, neckline.bottom)), Vector((0, 0, 1)), [f for f in top() if f.calc_center_median().y < neckline.neck.y])
    cut(Vector((0, 0, neckline.back)), Vector((0, 0, 1)), [f for f in top() if f.calc_center_median().y >= neckline.neck.y])
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if neckline.is_open(f.calc_center_median())], context="FACES")
    if sleeves:
        for side in "lr":
            elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
            direction = (hand - elbow).normalized()
            cut(hand - direction * free, direction, [f for f in shape.faces if abs(f.calc_center_median().x) > 0.27 and (f.calc_center_median().x > 0) == (elbow.x > 0)], True)
    cut(Vector((0, 0, waist - 0.015)), Vector((0, 0, -1)), shape.faces[:], True)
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
    return thing


def wrinkle(dress, bones):
    """Folds across the sleeves, most of them at the elbow, and a few soft ones at the waist"""
    normals = [v.normal.copy() for v in dress.data.vertices]
    for v, normal in zip(dress.data.vertices, normals):
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
        if abs(v.co.x) > abs(shoulder.x) + 0.02:
            along = (v.co - elbow).dot((hand - shoulder).normalized())
            wave = math.sin(along * 170 + 5 * noise.noise(v.co * 9)) + noise.noise(v.co * 30)
            v.co += normal * (0.0045 + wave * 0.0035 * max(0.35, 1 - abs(along) / 0.13))
        else: v.co += normal * 0.0012 * noise.noise(Vector((v.co.x * 25, v.co.y * 25, v.co.z * 60)))


def close_sleeves(dress, skin, bones):
    """The sleeves become narrow at the wrists"""
    for v in dress.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        if abs(v.co.x) < abs(elbow.x): continue
        amount = max(0, min(1, 1 - ((hand - v.co).dot((hand - elbow).normalized()) - 0.035) / 0.09))
        near, normal, _, _ = skin.find_nearest(v.co)
        v.co = v.co.lerp(near + normal * 0.011, amount)


def skirt(below, y, waist, color, wide_below=(0.345, 0.325), waist_y=None):
    """Gathered at the waist: many folds that become wider towards the ground.
    waist_y: the middle of the waist, if the skirt is tight there. It is further in front than y, the middle of the hips"""
    rows, columns, bottom = 56, 144, 0.045
    vertices, uvs, last = [], [], np.zeros(columns)
    angles = np.linspace(0, 2 * math.pi, columns, endpoint=False)
    for r in range(rows):
        t = (r / (rows - 1)) ** 1.25
        z = waist + 0.012 - (waist + 0.012 - bottom) * t
        y_here, share = y, 0.36 + 0.64 * t ** 0.62
        if waist_y is not None:
            down = min(1, max(0, waist - z) / 0.25)
            y_here, share = waist_y + (y - waist_y) * down * down * (3 - 2 * down), 0.25 + 0.75 * t ** 0.75
        middle = Vector((0, y_here, z))
        distance = np.zeros(columns)
        for c, angle in enumerate(angles):
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            hit = below.ray_cast(middle + out * 0.6, -out, 0.6)[0]
            if hit: distance[c] = (hit - middle).length
        for _ in range(8): distance = np.maximum(distance, (np.roll(distance, 1) + np.roll(distance, -1)) / 2)
        wide = 1 / np.sqrt((np.sin(angles) / wide_below[0]) ** 2 + (np.cos(angles) / wide_below[1]) ** 2)
        last = np.maximum(np.maximum(distance, last), wide * share if r else 0)
        for c, angle in enumerate(angles):
            around = Vector((math.sin(angle), math.cos(angle), 0))
            wave = angle * 22 + 2.0 * noise.noise(around * 2.5 + Vector((0, 0, z * 0.7)))
            fold = (0.004 + 0.022 * t ** 0.6) * (1 + math.sin(wave)) * (0.75 + 0.5 * noise.noise(around * 4 + Vector((0, 0, 5))))
            far = last[c] + 0.004 + fold
            vertices.append((math.sin(angle) * far, y_here - math.cos(angle) * far, z))
            uvs.append((c / columns * 4, z * 2))
    return turn_outside(new_thing("skirt", vertices, grid(rows, columns, True), uvs, color, swing=1), Vector((0, y, 0.6)))


def tube(points, wide, thick, normals, around=6, start=0.0):
    """Vertices, faces and uvs of a band or a lock of hair along a way. wide and thick: one number per point"""
    vertices, uvs = [], []
    for i, p in enumerate(points):
        along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        side = along.cross(normals[i]).normalized()
        up = side.cross(along)
        for c in range(around):
            angle = 2 * math.pi * c / around
            vertices.append(p + side * math.cos(angle) * wide[i] + up * math.sin(angle) * thick[i])
            uvs.append((start + abs(c / around - 0.5) * 0.2, i * 0.04))
    faces = grid(len(points), around, True)
    a, b, c = [vertices[k] for k in faces[len(points) // 2 * around][:3]]
    if (b - a).cross(c - a).dot((a + c) / 2 - points[len(points) // 2]) < 0: faces = [f[::-1] for f in faces]
    return vertices, faces, uvs


def joined(name, pieces, color, **properties):
    """Many small shapes become one thing"""
    vertices, faces, uvs = [], [], []
    for v, f, u in pieces:
        faces += [[i + len(vertices) for i in face] for face in f]
        vertices += v
        uvs += u
    return new_thing(name, vertices, faces, uvs, color, **properties)


def loop(middle, normal, size, thick, corners=10):
    """A small ring that lies flat: eyelet, or with four corners a buckle"""
    side = normal.cross(Vector((0, 0, 1))).normalized()
    up = side.cross(normal)
    points = [middle + side * size[0] * math.cos(a) + up * size[1] * math.sin(a) for a in np.linspace(math.pi / 4, 2.25 * math.pi, corners + 1)]
    return tube(points, [thick] * len(points), [thick] * len(points), [normal] * len(points), around=5)


def lacing(on_dress, top, bottom, dark, cord_color, metal):
    """The bodice is laced in front: a dark gap, eyelets on both sides and a crossed cord"""
    heights = np.linspace(top - 0.004, bottom, 24)
    half = lambda z: 0.006 + 0.012 * (z - bottom) / (top - bottom)
    vertices, uvs = [], []
    for z in heights:
        for x in np.linspace(-1, 1, 5):
            place, normal = on_dress(x * half(z), z)
            vertices.append(place + normal * 0.0018)
            uvs.append((x * 0.05, z))
    gap = new_thing("lacing_gap", vertices, grid(len(heights), 5, False), uvs, dark)
    if gap.data.polygons[0].normal.y > 0: gap.data.flip_normals()
    rows = np.linspace(top - 0.016, bottom + 0.008, 8)
    hole = lambda sign, z: (sign * (half(z) + 0.009), z)
    eyelets, cords = [], []
    for z in rows:
        for sign in (1, -1):
            place, normal = on_dress(*hole(sign, z))
            eyelets.append(loop(place + normal * 0.002, normal, (0.0045, 0.0045), 0.0014))
    def lace(a, b, high):
        places = [on_dress(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t) for t in np.linspace(0, 1, 7)]
        points = [p + n * (0.0030 + high * math.sin(math.pi * i / 6)) for i, (p, n) in enumerate(places)]
        cords.append(tube(points, [0.0021] * 7, [0.0021] * 7, [n for _, n in places], around=5))
    for upper, lower in zip(rows, rows[1:]):
        lace(hole(1, upper), hole(-1, lower), 0.002)
        lace(hole(-1, upper), hole(1, lower), 0.006)
    lace(hole(-1, rows[0]), hole(1, rows[0]), 0.002)
    joined("eyelets", eyelets, metal)
    joined("lacing", cords, cord_color)


def long_hair(head, below, neck, color):
    """Locks that start at the parting, go around the head behind the face and fall over the shoulders"""
    random = np.random.default_rng(5)
    scalp = head.place(head.scalp)
    front, back = scalp[:, 1].min(), scalp[:, 1].max()
    chin = head.mouth_bottom - 0.045
    pieces = []
    for k in range(130):
        sign = 1 if k % 2 else -1
        t = (k // 2) / 64                                  # 0 = at the forehead, 1 = at the back of the head
        y = front - 0.020 + (back - front + 0.002) * t
        to_front = random.random() < (0.55 if sign > 0 else 0.25) * (1.2 - t)
        lift = random.uniform(0.008, 0.021)
        length = random.uniform(0.50, 0.66)
        start = below.ray_cast(Vector((sign * 0.001, y, head.top + 0.3)), Vector((0, 0, -1)))[0]
        p = start + Vector((0, 0, 0.008))
        direction = Vector((sign, 0.35 + 0.5 * t, 0.1)).normalized()
        points, normals, gone, step = [], [], 0, 0.020
        phase, wave = random.uniform(0, 6.28), random.uniform(0.75, 1.25)
        while gone < length:
            near, normal, _, distance = below.find_nearest(p)
            high = lift if p.z > chin else lift + 0.010           # the dress moves a little below the hair
            if (p - near).dot(normal) < high: p = near + normal * high
            # not into the face
            if p.z > chin:
                down = min(1, max(0, (head.top - 0.050 - p.z) / 0.080))
                p.y = max(p.y, front - 0.024 + (head.ear_front + 0.024 - front) * down)
            points.append(p.copy())
            normals.append(normal.copy() if p.z > chin or distance < 0.05 else Vector((p.x, p.y - neck.y, 0)).normalized())
            pull = Vector((0, 0, -0.42))
            if p.z > chin: pull += Vector((-p.x * 1.2 if p.z < head.ear_bottom else 0, 0.10, 0))
            else: pull += Vector((0, max(-0.35, min(0.35, 4 * ((neck.y - 0.10 if to_front else neck.y + 0.11) - p.y))), 0)) + Vector((-1.5 * sign * max(0, abs(p.x) - 0.125), 0, 0))
            direction = (direction * 0.62 + pull).normalized()
            p = p + direction * step
            gone += step
        for _ in range(8): points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
        count = len(points)
        for i in range(count):          # waves
            s = i / (count - 1)
            along = (points[min(i + 1, count - 1)] - points[max(i - 1, 0)]).normalized()
            side = along.cross(normals[i]).normalized()
            points[i] = points[i] + (side * math.sin(phase + i * 0.88 * wave) * 0.011 + normals[i] * math.cos(phase + i * 0.88 * wave) * 0.005) * min(1, max(0, s - 0.15) * 2.5)
        size = random.uniform(0.8, 1.2)
        shape = [min(1, 0.45 + 4 * i / count) * min(1, 0.12 + 2.6 * (1 - i / (count - 1))) * size for i in range(count)]
        pieces.append(tube(points, [0.0135 * s for s in shape], [0.0055 * s for s in shape], normals, around=5, start=random.random()))
    thing = joined("hair", pieces, color)
    groups = {name: thing.vertex_groups.new(name=name) for name in ("head", "spine_03")}
    for v in thing.data.vertices:           # the ends lie on the shoulders and do not turn with the head
        t = max(0, min(1, (v.co.z - (neck.z - 0.05)) / 0.13))
        groups["head"].add([v.index], t, "REPLACE")
        groups["spine_03"].add([v.index], 1 - t, "REPLACE")
    return thing


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    green, cream, leather = (0.030, 0.052, 0.026), (0.52, 0.45, 0.33), (0.060, 0.026, 0.014)
    brown, brass = (0.040, 0.020, 0.011), (0.22, 0.13, 0.045)
    paint(parts["shoes03"], (0.07, 0.04, 0.025))
    parts["shoes03"].name = "shoes"
    parts["eyebrow001"].name = "eyebrows"
    parts["eyelashes01"].name = "eyelashes"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, y = bones["neck_01"].head_local, bones["pelvis"].head_local.y

    # the waist is where the body is narrowest
    points = head.place(head.inside)
    torso = points[np.abs(points[:, 0]) < 0.24]
    levels = np.arange(bones["pelvis"].head_local.z + 0.05, bones["spine_03"].head_local.z, 0.01)
    narrow = min(levels, key=lambda z: np.abs(torso[np.abs(torso[:, 2] - z) < 0.02, 0]).max())
    waist = narrow - 0.035            # the belt lies a little lower
    chest = torso[(torso[:, 2] > narrow + 0.08) & (torso[:, 2] < neck.z - 0.05)]
    bust = chest[chest[:, 1].argmin(), 2]
    print("HEAD waist", waist, "bust", bust, "neck", neck.z)
    line = Neckline(neck, bust + 0.085, neck.z - 0.055, 0.098)
    front = Front(skin, waist - 0.05, neck.z - 0.02, bust)
    bodice = shell("bodice", body, skin, head, bones, waist, 0.009, line, green, front)
    close_sleeves(bodice, skin, bones)
    wrinkle(bodice, bones)
    inner = Neckline(neck, line.bottom + 0.013, line.back + 0.010, line.wide - 0.011)
    chemise = shell("chemise", body, skin, head, bones, waist, 0.0045, inner, cream, front, sleeves=False)
    strip = bmesh.new()         # only what looks out of the dress, and a little below it
    strip.from_mesh(chemise.data)
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not line.is_open(f.calc_center_median(), 0.02)], context="FACES")
    for v in strip.verts:
        if line.is_open(v.co, 0.004): v.co += v.normal * 0.0022 * (1 + math.sin((v.co.x + v.co.y) * 420))
    strip.to_mesh(chemise.data)
    strip.free()
    for thing, thick in ((bodice, 0.003), (chemise, 0.002)):
        solid = thing.modifiers.new("Thickness", "SOLIDIFY")
        solid.thickness, solid.offset = thick, 1

    tight = surface(body, bodice, width=0.21)
    long_skirt = skirt(tight, y, waist, green)
    for side in "lr":
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("cuff_" + side, skin, hand, hand - elbow, [(-0.050, 0.004), (-0.030, 0.007), (-0.020, 0.010), (-0.012, 0.009), (-0.013, 0.004), (-0.030, 0.002)], cream, 32, reach=0.07)

    outside = surface(bodice)
    def on_dress(x, z):
        hit = outside.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))
        return hit[0], hit[1]
    lacing(on_dress, line.bottom, waist + 0.045, (0.008, 0.010, 0.006), (0.10, 0.045, 0.02), brass)

    around = surface(bodice, long_skirt, width=0.22)
    belt = ring("belt", around, Vector((0, y, waist)), Vector((0, 0, 1)), [(-0.017, 0.001), (-0.016, 0.006), (0.016, 0.006), (0.017, 0.001)], leather, 72, smooth=30)
    front = surface(belt)
    place = front.ray_cast(Vector((0.012, -1, waist)), Vector((0, 1, 0)))[0]
    joined("buckle", [loop(place + Vector((0, -0.004, 0)), Vector((0, -1, 0)), (0.031, 0.031), 0.0030, corners=4)], brass)
    cloth = surface(long_skirt)
    way = []
    for z in np.linspace(waist + 0.012, waist - 0.42, 26):
        hit = cloth.ray_cast(Vector((0.030, -1, min(z, waist - 0.02))), Vector((0, 1, 0)))[0]
        way.append(Vector((0.030 + 0.012 * math.sin((waist - z) * 7), hit.y - 0.010, z)))
    way[0].y = way[1].y = way[2].y = place.y - 0.008
    for _ in range(10): way = way[:2] + [Vector((b.x, min(b.y, (a.y + c.y) / 2), b.z)) for a, b, c in zip(way[1:], way[2:], way[3:])] + [way[-1]]
    joined("belt_end", [tube(way, [0.015] * 25 + [0.004], [0.0028] * 26, [Vector((0, -1, 0))] * 26, around=8)], leather, swing=1)

    # hair: a cap of hair close to the head, and the long locks above it
    scalp = head.place(head.scalp)
    edge = scalp[scalp[:, 1].argmin()]
    def is_hair(p, index):
        if index in head.ears or index not in head.inside: return -0.01
        return 0.01 if index in head.scalp else max(-0.01, min(0.01, p.z - (edge[2] - 0.010)))         # and a little of the forehead
    hairs("hair_below", body, is_hair, lambda p: 0.010, brown)
    long_hair(head, surface(bodice, body), neck, brown)
