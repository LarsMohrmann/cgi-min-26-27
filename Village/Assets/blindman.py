# The man with the blindfold who sits on the stone in front of the gate: a robe, an orange cloak, a blindfold and sandals.
# A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import joined, tube
from baker import Head, finish_body, grid, hairs, new_thing, paint, ring, surface, turn_outside
from baxmann import garment, tails
from priest import cape, hood


def soft_sleeves(robe, bones):
    """Thin old cloth: a little wider than the arm, with small folds"""
    for v in robe.data.vertices:
        side = "l" if v.co.x > 0 else "r"
        shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
        if abs(v.co.x) < abs(shoulder.x) - 0.01: continue
        upper, lower = (elbow - shoulder), (hand - elbow)
        along = (v.co - elbow).dot((hand - shoulder).normalized())
        t = 0.5 + 0.5 * along / (upper.length if along < 0 else lower.length)
        axis = shoulder.lerp(elbow, max(0, t * 2)) if t < 0.5 else elbow.lerp(hand, min(1, t * 2 - 1))
        wide = np.interp(t, [0.05, 0.25, 0.60, 0.95], [0, 0.010, 0.016, 0.022])
        fold = 0.0035 * (math.sin(along * 120 + 4 * noise.noise(v.co * 10)) + noise.noise(v.co * 20)) * min(1, wide / 0.01)
        v.co += (v.co - axis).normalized() * (wide + fold)


def blindfold(head, skin, bones, color):
    """A strip of linen over the eyes and above the ears, with a knot at the back of the head"""
    eyes = np.array([v.co for v in bpy.data.objects["eyes"].data.vertices])
    ears = head.place(head.ears)
    eye = Vector((0, eyes[:, 1].min(), eyes[:, 2].mean() + 0.002))
    ear = Vector((0, ears[:, 1].mean(), ears[:, 2].max() + 0.012))
    back = (ear - eye).normalized()
    axis = Vector((1, 0, 0)).cross(back)
    if axis.z < 0: axis = -axis
    middle = eye + back * 0.095
    # several folds, one above the other
    profile = [(-0.027, 0.0005), (-0.026, 0.0035), (-0.018, 0.0050), (-0.010, 0.0034), (-0.002, 0.0054), (0.008, 0.0036), (0.016, 0.0052), (0.023, 0.0034), (0.024, 0.0005)]
    band = ring("blindfold", skin, middle, axis, profile, color, 80, reach=0.25, smooth=14, bone="head")
    outside = surface(band)
    at_back = outside.ray_cast(middle + back * 0.4, -back, 0.4)[0]
    pieces = []
    for sign in (1, -1):            # the knot and both ends
        loop = [at_back + Vector((sign * x, y, z)) for x, y, z in ((-0.006, 0.004, 0.004), (0.006, 0.012, 0.007), (0.017, 0.010, 0.002), (0.012, 0.006, -0.009), (-0.002, 0.009, -0.008))]
        pieces.append(tube(loop, [0.007, 0.010, 0.010, 0.010, 0.007], [0.006, 0.007, 0.007, 0.007, 0.006], [Vector((0, 1, 0))] * 5, around=8))
        points, p, direction = [], at_back + Vector((sign * 0.004, 0.012, -0.004)), Vector((sign * 0.7, 0.4, -0.5)).normalized()
        for i in range(12 if sign > 0 else 10):
            near, normal, _, _ = skin.find_nearest(p)
            if (p - near).dot(normal) < 0.010: p = near + normal * 0.010
            points.append(p.copy())
            direction = (direction * 0.6 + Vector((sign * 0.05, 0.02, -0.5))).normalized()
            p = p + direction * 0.012
        count = len(points)
        pieces.append(tube(points, [0.005 + 0.010 * min(1, i / 4) for i in range(count)], [0.0025] * count, [Vector((0, 1, 0.1))] * count, around=8))
    joined("blindfold_knot", pieces, color, bone="head")


def sandal(side, body, skin, bones, sole_color, leather):
    """A sole and three straps of leather"""
    ankle, ball = bones["foot_" + side].head_local, bones["ball_" + side].head_local
    foot = np.array([v.co for v in body.data.vertices if v.co.z < 0.035 and (v.co.x > 0) == (ankle.x > 0)])
    ground = foot[:, 2].min()
    along = Vector((ball.x - ankle.x, ball.y - ankle.y, 0)).normalized()
    across = Vector((-along.y, along.x, 0))
    middle = Vector((*foot[:, :2].mean(axis=0), 0))
    # the outline of the foot, a little larger
    ahead, aside = (foot - np.array(middle)) @ np.array(along), (foot - np.array(middle)) @ np.array(across)
    outline = []
    for angle in np.linspace(0, 2 * math.pi, 40, endpoint=False):
        way = np.array([math.cos(angle), math.sin(angle)])
        outline.append((ahead * way[0] + aside * way[1]).max())
    corners = []
    for k, angle in enumerate(np.linspace(0, 2 * math.pi, 40, endpoint=False)):      # where neighbouring tangents meet
        next_angle, a, b = angle + 2 * math.pi / 40, outline[k] + 0.006, outline[(k + 1) % 40] + 0.006
        corners.append(np.linalg.solve([[math.cos(angle), math.sin(angle)], [math.cos(next_angle), math.sin(next_angle)]], [a, b]))
    vertices, uvs = [], []
    for z, size in ((ground - 0.014, 0), (ground - 0.014, 0.985), (ground - 0.010, 1), (ground + 0.001, 1), (ground + 0.003, 0.985), (ground + 0.002, 0)):
        for c in corners:
            vertices.append(middle + along * c[0] * size + across * c[1] * size + Vector((0, 0, z)))
            uvs.append((c[0] * size * 3, c[1] * size * 3))
    turn_outside(new_thing("sole_" + side, vertices, grid(6, 40, True), uvs, sole_color, bone="foot_" + side), middle + Vector((0, 0, ground - 0.005)))
    straps = []
    def over(place, lean, wide):            # from one side of the sole over the foot to the other side
        points, normals = [], []
        way = (Vector((0, 0, 1)) + along * lean).normalized()
        for angle in np.linspace(-1.75, 1.75, 17):
            out = across * math.sin(angle) + way * math.cos(angle)
            hit, normal, _, _ = skin.ray_cast(place + out * 0.15, -out, 0.15)
            points.append((hit if hit else place + out * 0.04) + out * 0.003)
            normals.append(out)
        for _ in range(2): points = [points[0]] + [(a + b * 2 + c) / 4 for a, b, c in zip(points, points[1:], points[2:])] + [points[-1]]
        straps.append(tube(points, [wide] * 17, [0.0024] * 17, normals, around=8))
    base = Vector((0, 0, ground + 0.022))
    over(Vector((ball.x, ball.y, 0)) + along * 0.004 + base, 0, 0.011)
    over(Vector((ball.x, ball.y, 0)).lerp(Vector((ankle.x, ankle.y, 0)), 0.42) + base, -0.25, 0.010)
    over(Vector((ankle.x, ankle.y, 0)) + along * 0.022 + base + Vector((0, 0, 0.012)), -0.55, 0.009)
    joined("straps_" + side, straps, leather)
    ring("ankle_strap_" + side, skin, ankle + Vector((0, 0, 0.012)), Vector((0, 0, 1)), [(-0.009, 0.0005), (-0.008, 0.004), (0.008, 0.004), (0.009, 0.0005)], leather, 36, reach=0.09, smooth=10)


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    orange, linen, bandage = (0.38, 0.115, 0.022), (0.19, 0.145, 0.095), (0.50, 0.44, 0.32)
    leather, sole = (0.070, 0.032, 0.016), (0.11, 0.065, 0.035)
    paint(parts["eyebrow009"], (0.42, 0.40, 0.37))
    parts["eyebrow009"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, y = bones["neck_01"].head_local, bones["pelvis"].head_local.y
    waist = bones["spine_01"].head_local.z + 0.02
    print("HEAD waist", waist, "neck", neck)

    robe = garment("robe", body, skin, head, bones, waist - 0.015, 0.010, linen, [(neck.z - 0.055, 0.0), (neck.z, 0.045), (neck.z + 0.09, 0.055)], True, 0)
    soft_sleeves(robe, bones)
    long_robe = tails("skirt", surface(body, robe, width=0.20), y, waist, 0.25, 0, (0.27, 0.25, 0.21), 21, 0.004, linen)
    around = surface(robe, long_robe, width=0.21)
    belt = ring("belt", around, Vector((0, y, waist)), Vector((0, 0, 1)), [(0.010 * math.sin(a), 0.002 + 0.010 * (1 - math.cos(a))) for a in np.linspace(-0.2, 2 * math.pi - 0.2, 9)], leather, 72, smooth=20)
    cloth, place = surface(long_robe), surface(belt).ray_cast(Vector((0.02, -1, waist)), Vector((0, 1, 0)))[0]
    way = [cloth.ray_cast(Vector((0.02 + 0.006 * math.sin(k), -1, min(z, waist - 0.02))), Vector((0, 1, 0)))[0] + Vector((0, -0.010, 0)) for k, z in enumerate(np.linspace(waist, waist - 0.30, 22))]
    way[0], way[1] = place + Vector((0, -0.004, 0.004)), place + Vector((0, -0.006, -0.010))
    joined("belt_end", [tube(way, [0.0075] * 21 + [0.003], [0.0075] * 21 + [0.003], [Vector((0, -1, 0))] * 22, around=8)], leather, swing=1)

    cape(surface(body, robe), neck + Vector((0, 0.010, 0.022)), orange, "cloak", 37, 0.34, 0)
    hood(neck + Vector((0, 0.010, 0.038)), orange)
    chest = surface(body, robe)         # a cord holds the cloak together
    collar = [chest.ray_cast(Vector((x, -1, neck.z - 0.050 - 0.012 * math.cos(x * 22))), Vector((0, 1, 0)))[0] + Vector((0, -0.007, 0)) for x in np.linspace(-0.070, 0.070, 11)]
    joined("cloak_cord", [tube(collar, [0.005] * 11, [0.005] * 11, [Vector((0, -1, 0))] * 11, around=8)], leather, bone="spine_03")

    blindfold(head, skin, bones, bandage)
    for side in "lr": sandal(side, body, skin, bones, sole, leather)

    # he is bald. Who prefers a ring of short grey hair makes this visible (also for rendering: the camera in the outliner)
    front = head.place(head.scalp)[:, 1].min()
    def is_hair(p, index):
        if index not in head.scalp or index in head.ears: return -0.01
        return min(0.01, head.top - 0.062 - p.z, p.y - (front + 0.070))
    hairs("hair_ring", body, is_hair, lambda p: 0.005, (0.40, 0.38, 0.35))
    bpy.data.objects["hair_ring"].hide_render = bpy.data.objects["hair_ring"].hide_viewport = True
