# The innkeeper: a rust red doublet over a big belly, a long green gown without sleeves, wide linen cuffs, a goatee, and the keys of the rooms.
# A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from agnes import joined, loop, tube
from baker import Head, finish_body, hairs, paint, ring, surface
from baxmann import collar, garment, tails
from heinrich import clean_edges, locks, skin_points, spread, stays_on_shoulder
from merchant import band, borders, loose_sleeves, moves_like

ROLLED = 0.085          # the sleeves end so far below the elbow
KEY_RING = 0.043        # radius


def falling(gown, inside, y, top, bottom, wide, color):
    """The lower part of the gown: it hangs down from the chest. At the top it has exactly the shape of the upper part"""
    edge = min((v.co for v in gown.data.vertices if v.co.x > 0 and v.co.y < y and v.co.z < top + 0.003), key=lambda p: p.x)
    half_open = math.atan2(edge.x, y - edge.y)
    skirt = tails("gown_skirt", inside, y, top, bottom, half_open, wide, 13, 0.010, color)
    columns, fading = 132, 16
    outside, angles = surface(gown, width=0.28), np.linspace(half_open, 2 * math.pi - half_open, columns)
    ways, middle = [Vector((math.sin(a), -math.cos(a), 0)) for a in angles], Vector((0, y, top + 0.005))
    hits = [outside.ray_cast(middle + way * 0.6, -way, 0.6)[0] for way in ways]
    known = [c for c in range(columns) if hits[c]]
    above = np.interp(range(columns), known, [(hits[c] - middle).length - 0.0045 for c in known])         # both have the same thickness
    for c, way in enumerate(ways):
        for r in range(fading):
            p = skirt.data.vertices[r * columns + c].co
            own, share = (p - Vector((0, y, p.z))).length, (1 - math.cos(math.pi * r / fading)) / 2
            hit = inside.ray_cast(Vector((0, y, p.z)) + way * 0.6, -way, 0.6)[0]
            far = max(above[c] * (1 - share) + (own if r else above[c]) * share, (hit - Vector((0, y, p.z))).length + 0.010 if hit and r else 0)
            skirt.data.vertices[r * columns + c].co = Vector((0, y, p.z)) + way * far
    return skirt


def circle(middle, side, up, size, thick, count=29):
    points = [middle + side * math.sin(a) * size + up * math.cos(a) * size for a in np.linspace(0, 2 * math.pi, count)]
    return tube(points, [thick] * count, [thick] * count, [side.cross(up)] * count, around=8)


def keys(middle, iron):
    """A ring with the keys of three rooms. humans.py puts it into his right hand"""
    side, up = Vector((1, 0, 0)), Vector((0, 0, 1))
    joined("key_ring", [circle(middle, side, up, KEY_RING, 0.0024, 41)], iron, bone="hand_r")
    pieces = []
    for angle, turn, tilt, length in ((-0.50, 25, -0.05, 0.098), (0.0, -18, 0.02, 0.108), (0.50, 20, 0.07, 0.100)):
        at = middle + Vector((math.sin(angle), 0, -math.cos(angle))) * KEY_RING
        turn = math.radians(turn)
        flat, down = Vector((math.cos(turn), math.sin(turn), 0)), Vector((tilt, 0, -1)).normalized()
        front = flat.cross(down).normalized()
        bow = at + down * 0.0125
        pieces.append(circle(bow, flat, -down, 0.0145, 0.0027, 21))
        def along(ways, wides): return tube([bow + down * d for d in ways], wides, wides, [front] * len(ways), around=8)
        pieces.append(along((0.013, 0.014, length - 0.001, length), (0.001, 0.0036, 0.0036, 0.0006)))
        for d in (0.019, 0.026): pieces.append(along((d, d + 0.001, d + 0.003, d + 0.004), (0.003, 0.0055, 0.0055, 0.003)))
        for d, wide in ((length - 0.010, 0.022), (length - 0.022, 0.017)):           # the bit: two teeth
            points = [bow + down * d - flat * x for x in (0.0, 0.001, wide - 0.001, wide)]
            pieces.append(tube(points, [0.0005, 0.0045, 0.0045, 0.0005], [0.0004, 0.0020, 0.0020, 0.0004], [front] * 4, around=4))
        pieces.append(tube([bow + down * d - flat * 0.007 for d in (length - 0.026, length - 0.025, length - 0.007, length - 0.006)], [0.0005, 0.006, 0.006, 0.0005], [0.0004, 0.0020, 0.0020, 0.0004], [front] * 4, around=4))
    joined("keys", pieces, iron, bone="hand_r")


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    rust, green, trim, linen = (0.21, 0.040, 0.021), (0.026, 0.036, 0.022), (0.115, 0.070, 0.030), (0.50, 0.42, 0.29)
    leather, brass, iron = (0.050, 0.026, 0.015), (0.22, 0.13, 0.045), (0.16, 0.14, 0.125)
    dark, grey = (0.060, 0.042, 0.030), (0.185, 0.160, 0.130)
    paint(parts["toigo_wool_pants"], (0.035, 0.028, 0.024))
    parts["toigo_wool_pants"].name = "trousers"
    paint(parts["shoes03"], (0.05, 0.025, 0.014))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow009"], dark)
    parts["eyebrow009"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head, random = Head(body), np.random.default_rng(21)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, waist = bones["neck_01"].head_local, bones["spine_01"].head_local.z + 0.005
    sides = [skin.ray_cast(Vector((0, y, waist)), Vector((0, -y, 0)).normalized())[0].y for y in (-1, 1)]
    y = sum(sides) / 2          # the middle of the waist
    collar_height, opening = neck.z + 0.09, neck.z - 0.115
    chest = bones["upperarm_l"].head_local.z - 0.170           # below the arms: from here the gown hangs down
    arm = (bones["hand_l"].head_local - bones["lowerarm_l"].head_local).length
    print("HEAD waist", waist, "depth", sides, "chest", chest, "neck", neck, "top", head.top, "shoulder", bones["upperarm_l"].head_local, "elbow", bones["lowerarm_l"].head_local, "hand", bones["hand_l"].head_local)

    doublet = garment("doublet", body, skin, head, bones, waist - 0.015, 0.010, rust, [(opening, 0.0), (neck.z, 0.068), (collar_height, 0.082)], True, 0, free=arm - ROLLED)
    loose_sleeves(doublet, bones)
    shirt = garment("shirt", body, skin, head, bones, opening - 0.05, 0.005, linen, [(opening - 0.012, 0.0), (neck.z, 0.030), (collar_height, 0.045)], False, 0.003)
    strip = bmesh.new()         # only what looks out of the doublet, and a little below it
    strip.from_mesh(shirt.data)
    def is_visible(p): return p.y < neck.y and p.z > opening - 0.03 and abs(p.x) < 0.060 * (p.z - opening) / (neck.z - opening) + 0.025
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not is_visible(f.calc_center_median())], context="FACES")
    strip.to_mesh(shirt.data)
    strip.free()
    collar(skin, neck, linen, 0.056)
    half_open = [(chest - 0.05, 0.098), (opening, 0.094), (neck.z, 0.092), (collar_height, 0.100)]
    gown = garment("gown", body, skin, head, bones, chest, 0.022, green, half_open, False, 0.005)
    clean_edges(gown, bones, chest, chest)
    edge = abs(bones["upperarm_l"].head_local.x) + 0.014        # it stands off a little at the shoulders
    normals = [v.normal.copy() for v in gown.data.vertices]
    for v, normal in zip(gown.data.vertices, normals):
        v.co += normal * 0.018 * max(0, 1 - max(0, edge - abs(v.co.x)) / 0.05) * min(1, max(0, v.co.z - chest) / 0.06)
    stays_on_shoulder(gown)

    front = surface(doublet, width=0.2)
    def on_doublet(x, z): return front.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[:2]
    def button(place, normal, size): return tube([place + normal * d for d in (0.000, 0.004, 0.0075, 0.0085)], [size * k for k in (0.85, 1, 0.75, 0.05)], [size * k for k in (0.85, 1, 0.75, 0.05)], [Vector((0, 0, 1))] * 4, around=12)
    joined("buttons", [button(*on_doublet(0.006, z), 0.0085) for z in np.linspace(opening - 0.014, waist + 0.060, 8)], brass)
    seam = [on_doublet(-0.008, z) for z in np.linspace(opening - 0.004, waist + 0.025, 30)]
    joined("seam", [tube([p + n * 0.0004 for p, n in seam], [0.0024] * 30, [0.0016] * 30, [n for _, n in seam])], tuple(c * 0.5 for c in rust))

    inner = tails("doublet_skirt", surface(body, parts["toigo_wool_pants"], doublet, width=0.24), y, waist, 0.66, 0, (0.225, 0.205, 0.150), 8, 0.004, rust)
    torso = bmesh.new()         # without the arms, which are not where they hang later
    torso.from_mesh(doublet.data)
    arms = [doublet.vertex_groups[name + side].index for name in ("upperarm_", "lowerarm_") for side in "lr"]
    deform = torso.verts.layers.deform.active
    bmesh.ops.delete(torso, geom=[v for v in torso.verts if sum(v[deform].get(arm, 0) for arm in arms) > 0.25], context="VERTS")
    inside = bmesh.new()
    for thing in (inner, parts["toigo_wool_pants"]): inside.from_mesh(thing.data)
    vertices = [v.co.copy() for shape in (torso, inside) for v in shape.verts]
    for shape in (torso, inside): shape.verts.index_update()
    faces = [[v.index + start for v in f.verts] for shape, start in ((torso, 0), (inside, len(torso.verts))) for f in shape.faces]
    outer = falling(gown, BVHTree.FromPolygons(vertices, faces), y, chest, 0.36, (0.290, 0.245, 0.215), green)
    torso.free()
    inside.free()
    upper, edge = [], []
    for points, inwards in borders(gown):           # around the arms
        if min(p.z for p in points) > chest + 0.004 and (points[0] - points[-1]).length < 0.03 and len(points) > 12 and min(abs(p.x) for p in points) > 0.12:
            upper.append(band(points + points[:3], inwards + inwards[:3], gown, 0.0085, 0.0040))
        else: edge += [(p, way) for p, way in zip(points, inwards) if p.z > chest + 0.004 and abs(p.x) < 0.14]
    def order(item):            # up at his left side, around the neck, down at his right side
        p = item[0]
        if p.z < neck.z - 0.02 and p.y < neck.y: return (0, p.z) if p.x > 0 else (2, -p.z)
        return 1, math.atan2(-p.x, neck.y + 0.02 - p.y) % (2 * math.pi) * -1
    edge.sort(key=order)
    few = [edge[0]]
    for item in edge[1:]:
        if (item[0] - few[-1][0]).length > 0.010: few.append(item)
    for end, place in ((0, 0), (-1, len(few))): few.insert(place, (Vector((*few[end][0].xy, chest + 0.003)), few[end][1]))         # down to the lower part of the gown
    print("HEAD border", len(few), "longest step", max((a[0] - b[0]).length for a, b in zip(few, few[1:])))
    upper.append(band([p for p, _ in few], [way for _, way in few], gown, 0.0065, 0.0036))
    moves_like(joined("border", upper, trim), gown)
    rows, columns = 44, 132
    at = [v.co.copy() for v in outer.data.vertices]
    lower = [band([at[r * columns + first] for r in range(rows)], [(at[r * columns + second] - at[r * columns + first]).normalized() for r in range(rows)], outer, 0.0065, 0.0036) for first, second in ((0, 4), (columns - 1, columns - 5))]
    joined("border_skirt", lower, trim, swing=1)
    on_gown, studs, low_studs = surface(gown, outer), [], []
    for z in (chest + 0.10, chest - 0.02, waist - 0.11):           # at its right edge
        row = min(rows - 1, max(0, round((chest - z) / (chest - 0.36) * (rows - 1))))
        x = at[row * columns + columns - 1].x - 0.030
        place, normal = on_gown.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[:2]
        (studs if z > chest else low_studs).append(button(place, normal, 0.0095))
    moves_like(joined("studs", studs, brass), gown)
    joined("studs_skirt", low_studs, brass, swing=1)

    belt = ring("belt", surface(doublet, inner, width=0.25), Vector((0, y, waist)), Vector((0, 0, 1)), [(-0.022, -0.015), (-0.021, 0.006), (0.021, 0.006), (0.022, -0.015)], leather, 80, smooth=10)
    on_belt = surface(belt)
    place = on_belt.ray_cast(Vector((0.030, -1, waist)), Vector((0, 1, 0)))[0]
    pin = [place + Vector((x, -0.007, 0)) for x in np.linspace(-0.026, 0.026, 5)]
    joined("buckle", [loop(place + Vector((0, -0.004, 0)), Vector((0, -1, 0)), (0.036, 0.036), 0.0038, corners=4), tube(pin, [0.0026] * 5, [0.0026] * 5, [Vector((0, -1, 0))] * 5)], brass)
    cloth = surface(inner)
    def hanging(x, z): return Vector((x, min(cloth.ray_cast(Vector((x, -1, z + d)), Vector((0, 1, 0)))[0].y for d in (-0.02, 0, 0.02)) - 0.006, z))
    end = [on_belt.ray_cast(Vector((0.074, -1, waist)), Vector((0, 1, 0)))[0] + Vector((0, -0.003, 0.010))] + [hanging(0.074 + 0.005 * math.sin(d * 14), waist - 0.02 - d) for d in np.linspace(0, 0.17, 12)]
    for i in range(2, len(end)): end[i].y = min(end[i].y, end[i - 1].y + 0.002)
    joined("belt_end", [tube(end, [0.017] * 11 + [0.013, 0.003], [0.0025] * 13, [Vector((0, -1, 0))] * 13, around=8)], leather, swing=1)

    for side in "lr":           # the end of the sleeve, and the wide shirt turned over it
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        profile = [(-0.022, 0.012), (-0.024, 0.030), (-0.010, 0.036), (0.016, 0.037), (0.040, 0.034), (0.052, 0.028), (0.050, 0.019), (0.030, 0.008)]
        ring("cuff_" + side, skin, elbow, hand - elbow, [(ROLLED + a, d) for a, d in profile], linen, 44, reach=0.11)
        cuff = bpy.data.objects["cuff_" + side]
        for v in cuff.data.vertices:            # not as even as a pipe
            axis = elbow + (hand - elbow).normalized() * (v.co - elbow).dot((hand - elbow).normalized())
            angle = v.index % 44 / 44 * 2 * math.pi
            v.co += (v.co - axis).normalized() * (0.0025 * math.sin(angle * 5 + v.index // 44 * 0.7) + 0.002 * math.sin(angle * 9 + 2)) + (hand - elbow).normalized() * 0.006 * math.sin(angle * 2 + 1)

    def is_hair(p, index): return 0.01 if index in head.scalp and index not in head.ears else -0.01
    hairs("hair_below", body, is_hair, lambda p: 0.007, dark)
    # combed back with the fingers, over the ears, and it ends above the collar
    points = head.place([i for i in head.scalp if i not in head.ears])
    front, back = points[:, 1].min(), points[:, 1].max()
    def combed(p):
        x, side, deep = p[0], math.copysign(1, p[0]), (p[1] - front) / (back - front)
        if p[2] > head.top - 0.050: return Vector((x * 7 + 0.15, 0.9, 0.35 if deep < 0.25 else -0.1))
        return Vector((side * 0.15, 0.75 * (1 - deep), -0.75))
    def long(p): return max(0.022, min(0.085, (p[2] - head.ear_bottom + 0.012) * 1.1)) * random.uniform(0.80, 1.15)
    places = spread(skin_points(head, is_hair, 12, random), 0.0072, random)
    def at_temple(p): return p[2] < head.top - 0.065 and p[1] < (front + back) / 2 + 0.02
    def lift(p): return random.uniform(0.010, 0.018) + (0.008 if p[1] < front + 0.03 else 0)
    without_ears = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside and i not in head.ears for i in p.vertices)])
    above, temples = [locks([p for p in places if at_temple(p) == there], without_ears, combed, long, lift, 0.0072, random, step=0.0075) for there in (False, True)]
    joined("hair", above[False] + above[True][::2] + temples[False][::2], dark, bone="head")
    joined("hair_grey", above[True][1::2] + temples[True] + temples[False][1::2], grey, bone="head")

    # the goatee: only at the chin, with a small point below the lip
    def is_beard(p, index):
        if index not in head.inside or index in head.lips or p.y > head.mouth_front + 0.050: return -0.01
        low = head.mouth_bottom - p.z
        return min(low - 0.002, np.interp(low, [0, 0.008, 0.018, 0.034, 0.046], [0.006, 0.008, 0.023, 0.025, 0.018]) - abs(p.x), 0.046 - low, 0.01)
    def falls(p, lock): return Vector((0, -0.002, -0.003 - lock)) * max(0, 1 - abs(p.x) / 0.035) * max(0, min(1, (head.mouth_bottom - 0.015 - p.z) / 0.03))
    hairs("beard_below", body, is_beard, lambda p: 0.0045, dark, falls)
    places = spread(skin_points(head, is_beard, 40, random), 0.0040, random)
    beard = locks(places, skin, lambda p: Vector((p[0] * 3, -0.10, -1)), lambda p: random.uniform(0.010, 0.015), lambda p: random.uniform(0.005, 0.008), 0.0030, random, step=0.0045)
    joined("beard", beard[False] + beard[True][::2], dark, bone="head")
    joined("beard_grey", beard[True][1::2], grey, bone="head")

    hand = bones["hand_r"].head_local
    keys(hand.lerp(bones["middle_01_r"].head_local, 0.9) + Vector((0, -0.02, -0.07)), iron)
