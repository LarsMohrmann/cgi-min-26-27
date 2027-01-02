# The boy who sits on the steps of the church and is bored: a patched green tunic with a rope around it, a wide linen shirt, brown trousers,
# blond hair that nobody combs, and a stick. A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import joined, tube
from baker import Head, finish_body, hairs, paint, ring, surface
from baxmann import collar, garment, tails
from elsbeth import smooth
from heinrich import clean_edges, locks, loose, skin_points, spread, stays_on_shoulder, without_hidden
from merchant import borders, moves_like


def baggy_sleeves(shirt, bones):
    """The shirt of an older brother: too wide, and it falls into folds above the wrist"""
    for v in shirt.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
        if abs(v.co.x) < abs(shoulder.x) - 0.005: continue
        upper, lower = elbow - shoulder, hand - elbow
        along = (v.co - elbow).dot((hand - shoulder).normalized())
        t = 0.5 + 0.5 * along / (upper.length if along < 0 else lower.length)           # 0 = shoulder, 0.5 = elbow, 1 = wrist
        axis = shoulder.lerp(elbow, max(0, t * 2)) if t < 0.5 else elbow.lerp(hand, min(1, t * 2 - 1))
        wide = np.interp(t, [0.05, 0.20, 0.50, 0.80, 0.90, 1.0], [0, 0.010, 0.020, 0.026, 0.021, 0.018]) * min(1, max(0, abs(v.co.x) - abs(shoulder.x) - 0.006) / 0.04)
        around = (v.co - axis).normalized()
        wave = math.sin(t * 34 + 4 * noise.noise(around * 1.4) + 3 * noise.noise(v.co * 10)) + 1.2 * noise.noise(v.co * 18)
        v.co += around * (wide + 0.0038 * wave * min(1, wide / 0.015))


def baggy_legs(trousers, bones):
    """Wide trousers, tied above the shoes: there the cloth hangs over the cord"""
    for v in trousers.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        knee, ankle = bones["calf_" + side].head_local, bones["foot_" + side].head_local
        t = (knee.z - v.co.z) / (knee.z - ankle.z)          # 0 = knee, 1 = ankle
        if t < -0.5: continue
        axis = knee.lerp(ankle, t)
        around = Vector((v.co.x - axis.x, v.co.y - axis.y, 0)).normalized()
        wide = np.interp(t, [-0.5, 0, 0.45, 0.72, 0.88, 0.96], [0, 0.007, 0.014, 0.020, 0.012, 0.001])
        wave = math.sin(t * 22 + 3 * noise.noise(around * 1.5) + 2 * noise.noise(v.co * 9))
        if around.y > 0: wide *= 1 - 0.9 * around.y           # behind, the cloth is pressed against the step
        v.co += around * (wide + 0.0045 * wave * min(1, wide / 0.01))


def patch(below, x, z, size, turn, random, higher=0.0):
    """A piece of other cloth in front, sewn on with big stitches. Returns the cloth and the threads"""
    c, s, count = math.cos(turn), math.sin(turn), 9
    def at(a, b, above):            # a and b: -1 to 1
        p = Vector((x + a * size[0] * c - b * size[1] * s, -1, z + a * size[0] * s + b * size[1] * c))
        place, normal, _, _ = below.ray_cast(p, Vector((0, 1, 0)))
        return place + normal * (above + higher), normal
    vertices, uvs, threads = [], [], []
    for i in range(count):
        for k in range(count):
            a, b = i / (count - 1) * 2 - 1, k / (count - 1) * 2 - 1
            torn = 1 + 0.05 * noise.noise((a * 3 + x * 50, b * 3, z * 50))
            vertices.append(at(a * torn, b * torn, 0.0015 if max(abs(a), abs(b)) == 1 else 0.0040)[0])
            uvs.append((a * size[0] * 3, b * size[1] * 3))
    faces = [(i * count + k, (i + 1) * count + k, (i + 1) * count + k + 1, i * count + k + 1) for i in range(count - 1) for k in range(count - 1)]
    p, q, r = [vertices[i] for i in faces[0][:3]]
    if (q - p).cross(r - p).y > 0: faces = [f[::-1] for f in faces]
    for edge in range(4):
        for t in np.linspace(-0.85, 0.85, 5):
            ends = []
            for far in (0.80, 1.16):
                a, b = ((t, far), (far, t), (t, -far), (-far, t))[edge]
                ends.append(at(a + random.uniform(-0.05, 0.05), b + random.uniform(-0.05, 0.05), 0.0035))
            middle = (ends[0][0] + ends[1][0]) / 2 + ends[0][1] * 0.0025
            threads.append(tube([ends[0][0], middle, ends[1][0]], [0.0011] * 3, [0.0011] * 3, [ends[0][1]] * 3, around=5))
    return (vertices, faces, uvs), threads


def frayed(cloth, where, random, length=(0.004, 0.011)):
    """Single threads that come out of the edges of worn cloth"""
    threads = []
    for points, inwards in borders(cloth):
        for p, inward in zip(points, inwards):
            if not where(p): continue
            for _ in range(2):
                way = (-inward + Vector(random.normal(0, 0.35, 3)) + Vector((0, 0, -0.3))).normalized() * random.uniform(*length)
                start = p + Vector(random.normal(0, 0.002, 3)) + inward * 0.002
                normal = way.cross(Vector((0.3, 0.2, 1))).normalized()
                threads.append(tube([start, start + way * 0.6, start + way + Vector((0, 0, -0.002))], [0.0011, 0.0009, 0.0004], [0.0011, 0.0009, 0.0004], [normal] * 3, around=4))
    return threads


def rope(below, waist, y, at, color):
    """Twice around the waist, knotted in front; both ends hang down and are frayed"""
    circle = [(0.0058 * math.sin(a), 0.0085 + 0.0058 * (1 - math.cos(a))) for a in np.linspace(-0.2, 2 * math.pi - 0.2, 10)]
    for k, height in enumerate((0.0055, -0.0055)):
        ring(f"rope_{k}", below, Vector((0, y, waist + height)), Vector((0, 0, 1)), circle, color, 80, smooth=14, bone="spine_01")
    forward, pieces = Vector((0, -1, 0)), []
    for way in ([(-0.014, 0.012, 0.006), (-0.004, 0.010, 0.013), (0.009, 0.002, 0.014), (0.010, -0.010, 0.010), (-0.002, -0.014, 0.008)],
                [(0.014, 0.010, 0.006), (0.006, 0.012, 0.011), (-0.008, 0.004, 0.015), (-0.012, -0.008, 0.011), (-0.002, -0.014, 0.007)]):
        points = smooth([at + Vector((x, -out, z)) for x, z, out in way], 1)
        pieces.append(tube(points, [0.0066] * 5, [0.0066] * 5, [forward] * 5, around=10))
    joined("knot", pieces, color, bone="spine_01")
    return at + Vector((0, -0.008, -0.010))


def rope_ends(start, cloth, color):
    pieces = []
    for side, length in ((-1, 0.115), (1, 0.185)):
        points = []
        for s in np.linspace(0, 1, 20):
            p = Vector((start.x + side * (0.003 + 0.013 * s ** 0.6) + 0.003 * math.sin(s * 8 + side), start.y, start.z - length * s))
            hit = cloth.ray_cast(Vector((p.x, -1, p.z)), Vector((0, 1, 0)))[0]
            p.y = min(hit.y - 0.0075, (points[-1].y + 0.003) if points else 9)
            if s < 0.1: p.y = min(p.y, start.y)
            points.append(p)
        points = smooth(points, 3)
        wide = [0.0056] * 17 + [0.0078, 0.0060, 0.0052]        # a knot at the end, below it a tassel
        pieces.append(tube(points, wide, wide, [Vector((0, -1, 0))] * 20, around=8))
        for k in range(9):
            a = k * 2.4
            way = Vector((0.0035 * math.cos(a), 0.0022 * math.sin(a) - 0.001, 0))
            pieces.append(tube([points[-1] + way * 0.6, points[-1] + way * 1.3 + Vector((0, 0, -0.012)), points[-1] + way * 1.7 + Vector((0, 0, -0.024))], [0.0016, 0.0014, 0.0005], [0.0016, 0.0014, 0.0005], [Vector((0, -1, 0))] * 3, around=4))
    joined("rope_ends", pieces, color, swing=1)


def shoe_cord(side, below, bones, color):
    """Ties the trousers and the shoe together, with a small bow in front"""
    ankle = bones["foot_" + side].head_local
    middle = ankle + Vector((0, 0, 0.012))
    circle = [(0.0026 * math.sin(a), 0.0015 + 0.0026 * (1 - math.cos(a))) for a in np.linspace(-0.2, 2 * math.pi - 0.2, 7)]
    ring("cord_" + side, below, middle, Vector((0, 0, 1)), circle, color, 40, reach=0.12, smooth=10, bone="foot_" + side)
    out = Vector((0.25 if side == "l" else -0.25, -1, 0)).normalized()
    at, aside, pieces = below.ray_cast(middle + out * 0.15, -out, 0.15)[0] + out * 0.006, out.cross(Vector((0, 0, 1))), []
    for sign in (1, -1):
        for way in ([(0, 0), (0.010, 0.006), (0.020, 0.003), (0.019, -0.006), (0.009, -0.005), (0, 0)], [(0, 0), (0.005, -0.008), (0.012, -0.016), (0.014, -0.026)]):
            points = []
            for i, (x, z) in enumerate(way):
                p = at + aside * sign * x + Vector((0, 0, z)) + out * 0.002 * (i % 2)
                near, normal, _, _ = below.find_nearest(p)
                if (p - near).dot(normal) < 0.004: p = near + normal * 0.004
                points.append(p)
            pieces.append(tube(points, [0.0019] * len(points), [0.0019] * len(points), [out] * len(points)))
    joined("bow_" + side, pieces, color, bone="foot_" + side)


def stick(top, direction, length, color):
    """A broken branch. humans.py puts it into his hand"""
    side, count, points, wide = direction.cross(Vector((1, 0, 0))).normalized(), 30, [], []
    for t in np.linspace(0, 1, count):
        points.append(top + direction * length * t + side * 0.004 * math.sin(t * 5) + Vector((1, 0, 0)) * 0.003 * noise.noise((t * 4, 0, 0)))
        wide.append(0.0105 - 0.0015 * t + 0.0012 * noise.noise((t * 13, 2, 0)) + 0.0022 * math.exp(-((t - 0.35) / 0.03) ** 2))
    joined("stick", [tube(points, [0.0005] + wide[1:-1] + [0.0075], [0.0005] + wide[1:-1] + [0.0060], [side] * count, around=10),
        tube([points[-1], points[-1] + direction * 0.010, points[-1] + direction * 0.024 + side * 0.003], [0.0075, 0.0055, 0.0006], [0.0060, 0.0040, 0.0005], [side] * 3, around=7)], color, bone="hand_r")


def only_visible(body, bones, head, neck, opening):
    """Below the clothes there is no body at all"""
    wrist = abs(bones["hand_l"].head_local.x) - 0.035
    shape = bmesh.new()
    shape.from_mesh(body.data)
    def is_visible(p): return abs(p.x) > wrist or (abs(p.x) < 0.095 and p.z > neck.z - 0.055) or (abs(p.x) < 0.075 and p.y < neck.y and p.z > opening - 0.05)
    bmesh.ops.delete(shape, geom=[f for f in shape.faces if not is_visible(f.calc_center_median())], context="FACES")
    shape.to_mesh(body.data)
    shape.free()


def dress(parts, rig, assets):
    bones, body, random = rig.data.bones, parts["skin"], np.random.default_rng(5)
    wool, linen, brown, leather = (0.062, 0.068, 0.022), (0.37, 0.29, 0.185), (0.085, 0.052, 0.030), (0.085, 0.052, 0.034)
    hemp, other, thread = (0.34, 0.235, 0.12), (0.115, 0.080, 0.058), (0.36, 0.25, 0.13)
    blond, light = (0.40, 0.255, 0.095), (0.56, 0.385, 0.165)
    for old, new, color in (("toigo_wool_pants", "trousers", brown), ("shoes03", "shoes", leather), ("eyebrow001", "eyebrows", (0.30, 0.19, 0.08))):
        paint(parts[old], color)
        parts[old].name = new
    parts["low-poly"].name = "eyes"
    trousers = parts["toigo_wool_pants"]
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, knee = bones["neck_01"].head_local, bones["calf_l"].head_local
    waist, shoulder = bones["spine_01"].head_local.z + 0.010, abs(bones["upperarm_l"].head_local.x) + 0.014
    sides = [skin.ray_cast(Vector((0, y, waist)), Vector((0, -y, 0)).normalized())[0].y for y in (-1, 1)]
    y = sum(sides) / 2
    opening, deep = neck.z - 0.085, neck.z - 0.115
    print("HEAD waist", waist, "depth", sides, "neck", neck, "top", head.top, "pelvis", bones["pelvis"].head_local, "hip", bones["thigh_l"].head_local, "knee", knee, "ankle", bones["foot_l"].head_local,
          "shoulder", bones["upperarm_l"].head_local, "elbow", bones["lowerarm_l"].head_local, "hand", bones["hand_l"].head_local)

    shirt = garment("shirt", body, skin, head, bones, waist - 0.015, 0.006, linen, [(opening, 0.0), (opening + 0.04, 0.010), (neck.z, 0.022), (neck.z + 0.09, 0.034)], True, 0, free=0.004)
    baggy_sleeves(shirt, bones)
    collar(skin, neck, linen, 0.036)
    bpy.data.objects["collar"]["bone"] = "spine_03"
    tunic = garment("tunic", body, skin, head, bones, waist - 0.010, 0.015, wool, [(deep, 0.0), (neck.z, 0.060), (neck.z + 0.09, 0.080)], False, 0)
    shape = bmesh.new()         # its neckline is lower than that of the shirt
    shape.from_mesh(tunic.data)
    bmesh.ops.bisect_plane(shape, geom=shape.verts[:] + shape.edges[:] + shape.faces[:], plane_co=neck + Vector((0, 0.010, 0.002)), plane_no=Vector((0, -0.50, 1)).normalized(), clear_outer=True)
    shape.to_mesh(tunic.data)
    shape.free()
    clean_edges(tunic, bones, waist, deep)
    loose(tunic, waist, neck, shoulder, 0.6)
    stays_on_shoulder(tunic)
    without_hidden(shirt, neck, deep, shoulder)
    threads = frayed(tunic, lambda p: p.z > waist + 0.03, random)
    moves_like(joined("fray", threads, wool), tunic)
    wrist = abs(bones["hand_l"].head_local.x) - 0.04
    moves_like(joined("cuff_fray", frayed(shirt, lambda p: abs(p.x) > wrist, random, (0.003, 0.008)), linen), shirt)
    for cloth, thickness in ((shirt, 0.0025), (tunic, 0.005)):
        solid = cloth.modifiers.new("Thickness", "SOLIDIFY")
        solid.thickness, solid.offset = thickness, 1

    baggy_legs(trousers, bones)
    skirt = tails("skirt", surface(body, trousers, width=0.19), y, waist, knee.z + 0.035, 0, (0.180, 0.160, 0.150), 9, 0.006, wool)
    columns = 132
    for v in skirt.data.vertices[-2 * columns:]:            # a hem that is torn in many places
        row = 1 if v.index >= len(skirt.data.vertices) - columns else 0.3
        v.co.z += row * (0.006 * noise.noise((v.index % columns * 0.9, 3, 0)) + 0.008 * noise.noise((v.index % columns * 0.17, 9, 0)))
    joined("hem_fray", frayed(skirt, lambda p: p.z < waist - 0.05, random, (0.005, 0.014)), wool, swing=1)

    around = surface(body, skirt, width=0.20)
    hit = around.ray_cast(Vector((0.048, -1, waist)), Vector((0, 1, 0)))[0]
    rope_ends(rope(around, waist, y, hit + Vector((0, -0.008, 0)), hemp), surface(skirt), hemp)

    def sewn(name, below, like, places):           # the skirt is bent over the legs, so there they need more distance
        pieces, seams = zip(*[patch(below, *place, random, 0 if like else 0.004) for place in places])
        for thing in (joined(name, pieces, other), joined(name + "_seams", sum(seams, []), thread)):
            if like: moves_like(thing, like)
            else: thing["swing"] = 1
    chest = neck.z - 0.135
    sewn("chest_patch", surface(tunic), tunic, [(0.070, chest, (0.022, 0.026), 0.06)])
    sewn("skirt_patches", surface(skirt), None, [(-0.080, knee.z + 0.110, (0.026, 0.030), 0.25), (0.120, knee.z + 0.080, (0.020, 0.026), -0.05)])
    sewn("knee_patch", surface(trousers), trousers, [(bones["calf_r"].head_local.x, knee.z - 0.012, (0.026, 0.024), 0.04)])
    for side in "lr": shoe_cord(side, surface(parts["shoes03"], trousers), bones, hemp)

    # hair like straw: it falls over the forehead and the ears, and some of it stands up
    points = head.place([i for i in head.scalp if i not in head.ears])
    front, back = points[:, 1].min(), points[:, 1].max()
    crown = Vector((0.004, front + 0.68 * (back - front), head.top))
    brows = np.array([v.co for v in parts["eyebrow001"].data.vertices])[:, 2].max()
    def is_hair(p, index): return 0.01 if index in head.scalp and index not in head.ears else -0.01
    hairs("hair_below", body, is_hair, lambda p: 0.010, blond)
    def combed(p):
        away = Vector((p[0] - crown.x, p[1] - crown.y, 0))
        if p[1] < front + 0.05 and abs(p[0]) < 0.06: return Vector((p[0] * 2 + 0.12, -0.9, -0.5))           # the fringe
        return away.normalized() + Vector((0, 0, -2.2 * max(0, head.top - 0.03 - p[2]) / 0.06))
    def far(p):
        t = min(1, max(0, (p[1] - front) / 0.07))
        end = (brows + 0.010) * (1 - t) + (head.ear_bottom - 0.004 - 0.016 * min(1, max(0, (p[1] - crown.y) / 0.04))) * t
        flat = math.hypot(p[0] - crown.x, p[1] - crown.y)
        return max(0.030, min(0.105, (p[2] - end) * 0.85 + max(0, 0.055 - flat) * 0.7)) * random.uniform(0.85, 1.15)
    starts = spread(skin_points(head, is_hair, 12, random), 0.0054, random)
    without_ears = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside and i not in head.ears for i in p.vertices)])
    hair = locks(starts, without_ears, combed, far, lambda p: random.uniform(0.009, 0.018), 0.0041, random, step=0.007)
    joined("hair", hair[False], blond, bone="head")
    joined("hair_light", hair[True], light, bone="head")

    hand = bones["hand_r"].head_local
    stick(hand.lerp(bones["middle_01_r"].head_local, 0.9) + Vector((0, -0.016, 0.045)), Vector((0.10, -0.12, -1)).normalized(), 0.43, (0.30, 0.185, 0.095))
    only_visible(body, bones, head, neck, opening)
