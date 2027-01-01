# Elsbeth, the daughter of the baker: a laced dress out of dark red wool, a linen apron, and blond hair in a long braid.
# A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import Front, Neckline, joined, lacing, shell, skirt, tube, wrinkle
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside

ROLLED = 0.060          # the sleeves end so far below the elbow


def smooth(points, times):
    for _ in range(times): points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
    return points


def evenly(points, step):
    """Points on the same way, all with this distance"""
    places = np.array([p[:] for p in points])
    way = np.r_[0, np.cumsum(np.linalg.norm(np.diff(places, axis=0), axis=1))]
    at = np.linspace(0, way[-1], max(4, int(way[-1] / step)))
    return [Vector([np.interp(s, way, places[:, k]) for k in range(3)]) for s in at]


def raise_brows(brows, skin, up, outside, narrow):
    """Moves the eyebrows up on the skin, their outer ends by outside more. narrow: how high they are compared to before"""
    places = [v.co.copy() for v in brows.data.vertices]
    wide = max(abs(p.x) for p in places)
    line = np.polyfit([abs(p.x) for p in places], [p.z for p in places], 2)
    for v, p in zip(brows.data.vertices, places):
        near, normal, _, _ = skin.find_nearest(p)
        middle = np.polyval(line, abs(p.x))
        goal = Vector((p.x, p.y, middle + (p.z - middle) * narrow + up + outside * (abs(p.x) / wide) ** 2))
        place, out, _, _ = skin.find_nearest(goal)
        v.co = place + out * max(0.0006, (p - near).dot(normal))


def braid(points, normals, wide, turns, start=0.0):
    """Three strands that go over and under each other. wide: half of the width for every point, turns: length of a whole round in meters"""
    pieces, step = [], (points[1] - points[0]).length
    for strand in range(3):
        places, count = [], len(points)
        for i, p in enumerate(points):
            along = (points[min(i + 1, count - 1)] - points[max(i - 1, 0)]).normalized()
            side = along.cross(normals[i]).normalized()
            angle = 2 * math.pi * (i * step / turns + strand / 3)
            places.append(p + side * math.sin(angle) * wide[i] * 0.55 + normals[i] * math.sin(2 * angle) * wide[i] * 0.28)
        pieces.append(tube(places, [w * 0.52 for w in wide], [w * 0.40 for w in wide], normals, around=8, start=start + strand * 0.3))
    return pieces


def braided_hair(head, skin, below, neck, color, band_color):
    """Parted in the middle and combed back. A small braid goes around the head, and the long one falls over the right shoulder"""
    random = np.random.default_rng(11)
    scalp = np.array([p for i, p in zip(head.scalp, head.place(head.scalp)) if i not in head.ears])
    front, back, edge = scalp[:, 1].min(), scalp[:, 1].max(), scalp[scalp[:, 1].argmin(), 2]
    middle = Vector((0, (front + back) / 2, head.ear_middle + 0.045))
    def on_head(direction, high):
        """The place of the head in this direction"""
        direction = direction.normalized()
        place = skin.ray_cast(middle + direction * 0.3, -direction, 0.3)[0]
        return place + direction * high
    nape = Vector((-0.60, 0.64, -0.66))          # where the long braid begins
    locks = []
    for sign, end in ((1, Vector((0.02, 1.0, -0.42))), (-1, nape)):
        for k in range(64):
            t = k / 63                           # 0 = at the forehead, 1 = at the back of the head
            start = (Vector((0, front - 0.010 + (back - front) * 0.86 * t, edge + (head.top - edge) * min(1, 5 * t) ** 0.5)) - middle).normalized()
            over = Vector((sign * 1.0, -0.66 + 1.2 * t, 0.36 - 0.20 * t))
            lift = random.uniform(0.007, 0.012)
            points, normals = [], []
            for s in np.linspace(0, 1, 26):
                direction = (start * (1 - s) ** 2 + over * 2 * s * (1 - s) + end * s * s) + Vector((sign * 0.03, 0, 0))
                points.append(on_head(direction, lift + 0.004 * math.sin(s * 9 + k * 1.7) + 0.006 * math.sin(math.pi * s)))
                normals.append(direction.normalized())
            points = smooth(points, 3)
            shape = [min(1, 0.55 + 5 * s) * min(1, 0.45 + 3 * (1 - s)) for s in np.linspace(0, 1, 26)]
            locks.append(tube(points, [0.0090 * s for s in shape], [0.0045 * s for s in shape], normals, around=6, start=random.random()))
    joined("hair", locks, color, bone="head")
    around = []
    for sign in (1, -1):
        corners = [Vector((sign * 0.22, -0.80, 0.72)), Vector((sign * 0.80, -0.45, 0.50)), Vector((sign * 1.0, 0.15, 0.33)), Vector((sign * 0.70, 0.75, 0.10)), Vector((sign * 0.10 - 0.15, 1.0, -0.20))]
        points = [on_head(corners[min(3, int(t))].normalized().lerp(corners[min(3, int(t)) + 1].normalized(), t - min(3, int(t))), 0.023) for t in np.linspace(0, 4, 50)]
        points = evenly(smooth(points, 6), 0.006)
        normals = [(p - middle).normalized() for p in points]
        wide = [0.0175 * min(1, 0.20 + i / 16) for i in range(len(points))]
        around += braid(points, normals, wide, 0.058)
    joined("hair_around", around, color, bone="head")

    # the long braid: from the nape around the neck to the front
    begin = on_head(nape, 0.014)
    way = [begin, Vector((-0.085, neck.y + 0.045, neck.z + 0.045)), Vector((-0.098, neck.y - 0.010, neck.z + 0.010)), Vector((-0.100, neck.y - 0.075, neck.z - 0.050)),
           Vector((-0.088, neck.y - 0.14, neck.z - 0.13)), Vector((-0.078, neck.y - 0.17, neck.z - 0.22)), Vector((-0.072, neck.y - 0.17, neck.z - 0.315))]
    points = smooth(evenly(way, 0.006), 30)
    placed, normals = [], []
    for p in points:
        near, normal, _, _ = below.find_nearest(p)
        out = Vector((p.x * 0.6, p.y - neck.y - 0.02, 0)).normalized()
        if p.z < neck.z - 0.03:          # lies on the chest, in front of everything that is there
            hit = below.ray_cast(Vector((p.x, -1, p.z)), Vector((0, 1, 0)))[0]
            if hit and hit.y < neck.y: p = Vector((p.x, hit.y - 0.019, p.z))
        elif (p - near).dot(normal) < 0.022: p = near + normal * 0.022
        placed.append(p)
        normals.append(out)
    placed = smooth(placed, 14)
    count, long = len(placed), 0.060 / 0.006
    wide = [0.0270 * min(1, 0.70 + i / 30) * (1 - 0.32 * i / count) for i in range(count)]
    pieces = braid(placed, normals, wide, 0.085)
    end, down = placed[-1], (placed[-1] - placed[-4]).normalized()
    for k in range(16):                     # the loose end
        angle, far = random.uniform(0, 6.28), 0.011 * math.sqrt(random.random())
        aside = Vector((math.cos(angle), 0, 0)) * far + normals[-1] * math.sin(angle) * far * 0.6
        length = random.uniform(0.060, 0.095)
        lock = [end - down * 0.006 + aside * (0.6 + 1.0 * math.sin(math.pi * s * 0.75)) + down * length * s for s in np.linspace(0, 1, 9)]
        pieces.append(tube(lock, [0.0060 * (1 - 0.85 * s) for s in np.linspace(0, 1, 9)], [0.0045 * (1 - 0.85 * s) for s in np.linspace(0, 1, 9)], [normals[-1]] * 9, around=5, start=random.random()))
    long_braid = joined("braid", pieces, color)
    band = joined("braid_band", [tube([end + Vector((math.cos(a), 0, 0)) * 0.0165 + normals[-1] * math.sin(a) * 0.0135 + down * (-0.008 + 0.016 * i / 39) for i, a in enumerate(np.linspace(0, 6 * math.pi, 40))], [0.0026] * 40, [0.0026] * 40, [down] * 40, around=6)], band_color)
    for thing in (long_braid, band):           # below the shoulder it lies on the chest and does not turn with the head
        groups = {name: thing.vertex_groups.new(name=name) for name in ("head", "spine_03")}
        for v in thing.data.vertices:
            t = max(0, min(1, (v.co.z - (neck.z - 0.05)) / 0.13))
            groups["head"].add([v.index], t, "REPLACE")
            groups["spine_03"].add([v.index], 1 - t, "REPLACE")

    # thin strands that came loose at the temples
    strands = []
    for sign, x, y, length, size in ((-1, 0.046, 0.004, 0.21, 0.0024), (-1, 0.054, 0.012, 0.16, 0.0018), (1, 0.046, 0.004, 0.24, 0.0024), (1, 0.054, 0.014, 0.17, 0.0019), (1, 0.040, 0.000, 0.13, 0.0014)):
        begin = on_head(Vector((sign * x, front + y, head.top - 0.022)) - middle, 0.009)
        points, p = [], begin
        for i in range(28):
            s = i / 27
            p = begin + Vector((sign * (0.030 * math.sin(min(1, s * 2.2) * math.pi / 2) + 0.007 * math.sin(s * 8 + x * 90)), -0.010 * math.sin(s * math.pi) + 0.014 * s, -length * s))
            near, normal, _, _ = skin.find_nearest(p)
            if (p - near).dot(normal) < 0.006: p = near + normal * 0.006
            points.append(p)
        points = smooth(points, 4)
        strands.append(tube(points, [size * min(1, 0.3 + 3 * (1 - i / 27)) for i in range(28)], [size * 0.7 * min(1, 0.3 + 3 * (1 - i / 27)) for i in range(28)], [Vector((sign * 0.5, -0.8, 0))] * 28, around=5, start=random.random()))
    joined("strands", strands, color, bone="head")


def apron(below, y, waist, color):
    """Linen that is tied around the waist: soft folds that hang in curves"""
    rows, columns, bottom, half = 60, 65, 0.17, 1.12
    vertices, uvs, last = [], [], np.zeros(columns)
    angles = np.linspace(-half, half, columns)
    for r in range(rows):
        t = r / (rows - 1)
        z = waist + 0.010 - (waist + 0.010 - bottom) * t
        middle, far = Vector((0, y, z)), np.zeros(columns)
        for c, angle in enumerate(angles):
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            hit = below.ray_cast(middle + out * 0.7, -out, 0.7)[0]
            if hit: far[c] = (hit - middle).length
        for _ in range(14): far = np.maximum(far, (np.r_[far[1:], far[-1]] + np.r_[far[0], far[:-1]]) / 2)
        last = np.maximum(far, last * 0.9985)
        for c, angle in enumerate(angles):
            u = angle / half
            curve = math.sin((t * 5.2 + 0.9 * u * u + 0.35 * noise.noise((u * 2, t * 3, 0))) * 2 * math.pi) * 0.0075 * math.exp(-((t - 0.34) / 0.25) ** 2) * (1 - u * u)
            gather = math.sin(angle * 17 + 2 * noise.noise((angle * 2, t * 2, 4))) * (0.0035 + 0.010 * t)
            place = last[c] + 0.0150 + max(-0.0055, curve) + max(-0.0055, gather)
            vertices.append((math.sin(angle) * place, y - math.cos(angle) * place, z - 0.020 * (1 - u * u) * t))
            uvs.append((c / columns * 1.5, z * 2))
    return turn_outside(new_thing("apron", vertices, grid(rows, columns, False), uvs, color, thickness=0.003, swing=1), Vector((0, y, 0.6)))


def knot(at, below, color):
    """The band of the apron is tied in front, and its ends hang down"""
    def strip(points, wide):
        count = len(points)
        return tube(points, wide, [0.0030] * count, [Vector((0.15, -1, 0.1)).normalized()] * count, around=8)
    pieces = [tube([at + Vector((x, -0.010, z)) for x, z in ((-0.018, 0.010), (-0.010, 0.006), (0.0, 0.0), (0.010, -0.006), (0.018, -0.010))], [0.008, 0.015, 0.018, 0.015, 0.008], [0.006, 0.011, 0.013, 0.011, 0.006], [Vector((0, -1, 0))] * 5, around=12)]
    joined("knot", pieces, color)
    ends = []
    for side, length, wide in ((-1, 0.125, 0.017), (1, 0.300, 0.019)):
        points = []
        for s in np.linspace(0, 1, 22):
            p = Vector((at.x + side * (0.006 + 0.030 * s ** 0.7) + 0.005 * math.sin(s * 7), at.y, at.z - 0.008 - length * s))
            hit = below.ray_cast(Vector((p.x, -1, p.z)), Vector((0, 1, 0)))[0]
            p.y = min((hit.y if hit else at.y) - 0.008, (points[-1].y + 0.004) if points else 9)
            if s < 0.1: p.y = min(p.y, at.y - 0.010)
            points.append(p)
        points = smooth(points, 5)
        ends.append(strip(points, [wide * min(1, 0.55 + 2.5 * s) for s in np.linspace(0, 1, 21)] + [wide * 0.9]))
    joined("band_ends", ends, color, swing=1)


def find_waist(head, bones, lower):
    """Where the body is narrowest, and so far below it: height of the waist, its middle from front to back, height of the bust"""
    points = head.place(head.inside)
    torso = points[np.abs(points[:, 0]) < 0.24]
    levels = np.arange(bones["pelvis"].head_local.z + 0.05, bones["spine_03"].head_local.z, 0.01)
    narrow = min(levels, key=lambda z: np.abs(torso[np.abs(torso[:, 2] - z) < 0.02, 0]).max())
    waist = narrow - lower
    belly = torso[(np.abs(torso[:, 2] - waist) < 0.015) & (np.abs(torso[:, 0]) < 0.05), 1]
    chest = torso[(torso[:, 2] > narrow + 0.08) & (torso[:, 2] < bones["neck_01"].head_local.z - 0.05)]
    return waist, (belly.min() + belly.max()) / 2, chest[chest[:, 1].argmin(), 2]


def press(band, things, waist, waist_y):
    """The band presses everything below it against the body"""
    firm = surface(band)
    for thing in things:
        for v in thing.data.vertices:
            if abs(v.co.z - waist) > 0.030 or abs(v.co.x) > 0.25: continue
            middle = Vector((0, waist_y, v.co.z))
            out = (v.co - middle).normalized()
            hit = firm.ray_cast(middle + out * 0.5, -out, 0.5)[0]
            if hit: v.co = middle + out * min((v.co - middle).length, (hit - middle).length - 0.007)


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    red, cream, linen = (0.085, 0.018, 0.022), (0.55, 0.48, 0.36), (0.42, 0.34, 0.235)
    blond, cord, brass = (0.42, 0.25, 0.095), (0.10, 0.050, 0.025), (0.16, 0.09, 0.04)
    paint(parts["shoes03"], (0.07, 0.04, 0.025))
    parts["shoes03"].name = "shoes"
    parts["eyebrow001"].name = "eyebrows"
    parts["eyelashes01"].name = "eyelashes"
    parts["low-poly"].name = "eyes"
    for node in parts["low-poly"].active_material.node_tree.nodes:
        if node.type == "TEX_IMAGE": node.image = bpy.data.images.load(f"{assets}/eyes/materials/green_eye.png")
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    raise_brows(parts["eyebrow001"], skin, 0.0050, 0.0005, 0.72)
    neck, y = bones["neck_01"].head_local, bones["pelvis"].head_local.y
    arm = (bones["hand_l"].head_local - bones["lowerarm_l"].head_local).length
    waist, waist_y, bust = find_waist(head, bones, 0.030)
    print("HEAD waist", waist, "bust", bust, "neck", neck, "top", head.top, "shoulder", bones["upperarm_l"].head_local, "arm", arm)
    line = Neckline(neck, bust + 0.080, neck.z - 0.055, 0.102)
    front = Front(skin, waist - 0.05, neck.z - 0.02, bust)
    bodice = shell("bodice", body, skin, head, bones, waist, 0.009, line, red, front, free=arm - ROLLED)
    wrinkle(bodice, bones)
    inner = Neckline(neck, line.bottom + 0.036, line.back + 0.012, line.wide - 0.016)
    chemise = shell("chemise", body, skin, head, bones, waist, 0.0045, inner, cream, front, sleeves=False)
    strip = bmesh.new()         # only what looks out of the dress, and a little below it
    strip.from_mesh(chemise.data)
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not line.is_open(f.calc_center_median(), 0.02)], context="FACES")
    for v in strip.verts:       # gathered
        if line.is_open(v.co, -0.003): v.co += v.normal * 0.0014 * (1 + math.sin((v.co.x + v.co.y * 0.5) * 210))
    slit = Vector((0, 0, line.bottom + 0.004))         # in the middle it is open a little
    for sign in (1, -1):
        near = [f for f in strip.faces if f.calc_center_median().y < neck.y and abs(f.calc_center_median().x) < 0.04]
        bmesh.ops.bisect_plane(strip, geom=near + list({e for f in near for e in f.edges}) + list({v for f in near for v in f.verts}), plane_co=slit, plane_no=Vector((1, 0, -sign * 0.42)))
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if f.calc_center_median().y < neck.y and abs(f.calc_center_median().x) < (f.calc_center_median().z - slit.z) * 0.42], context="FACES")
    strip.to_mesh(chemise.data)
    strip.free()
    for thing, thick in ((bodice, 0.003), (chemise, 0.002)):
        solid = thing.modifiers.new("Thickness", "SOLIDIFY")
        solid.thickness, solid.offset = thick, 1
    tight = surface(body, bodice, width=0.21)
    long_skirt = skirt(tight, y, waist, red, (0.325, 0.325), waist_y)
    outside = surface(bodice)
    def on_dress(x, z): return outside.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[:2]
    lacing(on_dress, line.bottom, waist + 0.040, (0.025, 0.008, 0.008), cord, brass)

    cloth = apron(surface(bodice, long_skirt, width=0.5), y, waist, linen)
    around = surface(bodice, long_skirt, width=0.22)
    band = ring("apron_band", around, Vector((0, waist_y, waist)), Vector((0, 0, 1)), [(-0.030, -0.010), (-0.029, 0.006), (-0.014, 0.012), (-0.004, 0.009), (0.008, 0.012), (0.022, 0.010), (0.028, 0.005), (0.028, -0.010)], linen, 96, smooth=30)
    for v in band.data.vertices: v.co.z += 0.004 * math.sin(math.atan2(v.co.x, -v.co.y) * 3 + 1) + 0.0015 * noise.noise(v.co * 40)
    press(band, (bodice, long_skirt, cloth), waist, waist_y)
    at = surface(band).ray_cast(Vector((0.085, -1, waist)), Vector((0, 1, 0)))[0]
    knot(at, surface(cloth, long_skirt), linen)
    for side in "lr":
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("cuff_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.040, 0.008), (ROLLED - 0.034, 0.025), (ROLLED - 0.016, 0.030), (ROLLED - 0.002, 0.026), (ROLLED + 0.006, 0.026), (ROLLED + 0.018, 0.020), (ROLLED + 0.024, 0.011), (ROLLED + 0.020, 0.002)], cream, 40, reach=0.09)

    scalp = head.place(head.scalp)
    edge = scalp[scalp[:, 1].argmin()]
    def is_hair(p, index):
        if index in head.ears or index not in head.inside: return -0.01
        return 0.01 if index in head.scalp else max(-0.01, min(0.01, p.z - (edge[2] - 0.014 + 0.016 * math.exp(-(p.x / 0.022) ** 2))))
    hairs("hair_below", body, is_hair, lambda p: 0.007, blond)
    braided_hair(head, skin, surface(bodice, body, chemise), neck, blond, cord)
