# The habit, the tonsure and the beard of the priest: a first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy
import numpy as np
from mathutils import Vector, noise
from baker import Head, beard, finish_body, grid, hairs, new_thing, paint, ring, shirt, surface, turn_outside


def robe(below, bones, waist, color):
    """From the chest to the feet. The rope holds it at the waist, below it becomes wide and gets folds"""
    top, bottom, rows, columns = bones["spine_03"].head_local.z + 0.16, 0.035, 70, 96
    y = bones["pelvis"].head_local.y
    distance = np.zeros((rows, columns))
    heights = np.linspace(top, bottom, rows)
    angles = np.linspace(0, 2 * math.pi, columns, endpoint=False)
    for r, z in enumerate(heights):
        middle = Vector((0, y, z))
        for c, angle in enumerate(angles):
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            hit = below.ray_cast(middle + out * 0.6, -out, 0.6)[0]
            distance[r, c] = (hit - middle).length if hit else 0
        for _ in range(12): distance[r] = np.maximum(distance[r], (np.roll(distance[r], 1) + np.roll(distance[r], -1)) / 2)
        if z < waist:
            down = (waist - z) / (waist - bottom)
            wide = 1 / np.sqrt((np.sin(angles) / 0.285) ** 2 + (np.cos(angles) / 0.265) ** 2)
            distance[r] = np.maximum(np.maximum(distance[r], distance[r - 1]), wide * (0.52 + 0.48 * down ** 0.75))
    vertices, uvs = [], []
    for r, z in enumerate(heights):
        for c, angle in enumerate(angles):
            from_waist = z - waist
            loose = 0.012 + (0.022 * math.sin(math.pi * min(1, from_waist / 0.14)) if from_waist > 0 else 0)     # hangs over the rope a little
            strength = 0.006 + (0.030 * min(1, -from_waist / 0.7) if from_waist < 0 else 0.004)
            wave = angle * 11 + 2.2 * noise.noise((math.sin(angle) * 1.5, math.cos(angle) * 1.5, z * 0.6))
            fold = strength * (1 + math.sin(wave) + 0.5 * noise.noise((math.sin(angle) * 5, math.cos(angle) * 5, z * 1.5)))
            hidden = 0.030 * max(0, 1 - r / 14)          # below the cape
            far = distance[r, c] + loose + fold - hidden
            vertices.append((math.sin(angle) * far, y - math.cos(angle) * far, z))
            uvs.append((c / columns * 4, z * 2))
    return turn_outside(new_thing("robe", vertices, grid(rows, columns, True), uvs, color, swing=1), Vector((0, y, 0.7)))


def sleeve(side, below, bones, color):
    """Wide like a bell; at the end the cloth goes back inside"""
    shoulder, elbow, hand = [bones[name + side].head_local for name in ("upperarm_", "lowerarm_", "hand_")]
    rows, columns = 26, 40
    vertices, uvs = [], []
    for r in range(rows):
        k = min(1, r / (rows - 5))
        inside = max(0, r - (rows - 5)) / 4
        t = 0.12 + 0.86 * k - 0.14 * inside
        place = shoulder.lerp(elbow, t * 2) if t < 0.5 else elbow.lerp(hand, t * 2 - 1)
        before, after = (elbow - shoulder).normalized(), (hand - elbow).normalized()
        axis = before.lerp(after, max(0, min(1, (t - 0.35) / 0.3))).normalized()
        out_side = axis.cross(Vector((0, 1, 0))).normalized()
        front = out_side.cross(axis)
        for c in range(columns):
            angle = 2 * math.pi * c / columns
            out = out_side * math.cos(angle) + front * math.sin(angle)
            hit = below.ray_cast(place + out * 0.12, -out, 0.12)[0]
            wide = 0.070 + 0.050 * k ** 1.5
            fold = 1 + 0.10 * k * math.sin(angle * 5 + 3 * noise.noise((k * 2, math.cos(angle), math.sin(angle)))) + 0.05 * noise.noise((k * 9, angle, 0))
            far = max((hit - place).length + 0.010 if hit and not inside else 0, wide * fold) - 0.010 * min(1, inside * 4)
            vertices.append(place + out * far)
            uvs.append((c / columns, t * 1.2))
    return turn_outside(new_thing("sleeve_" + side, vertices, grid(rows, columns, True), uvs, color), elbow)


def cape(below, middle, color, name="cape", rows=22, half_open=0, thickness=0.006):
    """A round piece of cloth with a hole for the head, which lies on the shoulders and hangs down from there.
    half_open: angle at both sides of the open front, 0 = closed"""
    columns, step, closed = 88, 0.0143, half_open == 0
    angles = [2 * math.pi * c / columns if closed else half_open + 2 * (math.pi - half_open) * c / (columns - 1) for c in range(columns)]
    left, right = [np.arange(columns) + k for k in (-1, 1)]
    left, right = (left % columns, right % columns) if closed else (left.clip(0), right.clip(max=columns - 1))
    places = np.zeros((rows, columns, 3))
    for c, angle in enumerate(angles):
        out = Vector((math.sin(angle), -math.cos(angle), 0))
        far = 1 / math.sqrt((out.x / 0.085) ** 2 + (out.y / 0.080) ** 2)
        height = middle.z
        for r in range(rows):
            places[r, c] = (middle.x + out.x * far, middle.y + out.y * far, height)
            # one step further: down to what is below, but cloth does not fold up
            ground = below.ray_cast(Vector((middle.x + out.x * (far + step), middle.y + out.y * (far + step), 2)), Vector((0, 0, -1)))[0]
            fall = min(step * 0.97, max(0.1 * step, height - (ground.z + 0.020))) if ground else step * 0.97
            far += math.sqrt(step * step - fall * fall)
            height -= fall
    for _ in range(6):          # stiff cloth, no small dents
        around = (places[:, left] + places[:, right]) / 2
        places[1:, :, :] = places[1:, :, :] * 0.4 + around[1:] * 0.6
        places[1:-1] = places[1:-1] * 0.5 + (places[:-2] + places[2:]) * 0.25
    vertices, uvs = [], []
    for r in range(rows):
        t = r / (rows - 1)
        for c, angle in enumerate(angles):
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            fold = 0.010 + 0.012 * t ** 1.5 * (1 + math.sin(angle * 9 + 3 * noise.noise((out.x * 1.5, out.y * 1.5, 0)))) + 0.006 * noise.noise((out.x * 4, out.y * 4, t * 3))
            vertices.append(Vector(places[r, c]) + out * fold + Vector((0, 0, 0.008)))
            uvs.append((c / columns * 4, t * 0.6))
    return turn_outside(new_thing(name, vertices, grid(rows, columns, closed), uvs, color, thickness=thickness), middle - Vector((0, 0, 0.3)))


def hood(neck, color):
    """The hood lies in the neck: a thick roll of cloth around it, narrow in front"""
    rows, columns = 18, 64
    vertices, uvs = [], []
    for r in range(rows + 1):
        roll = 2 * math.pi * r / rows
        for c in range(columns):
            angle = 2 * math.pi * c / columns           # 0 = in front
            back = (1 - math.cos(angle)) / 2
            out = Vector((math.sin(angle), -math.cos(angle), 0))
            place = neck + Vector((out.x * (0.088 + 0.012 * back), out.y * (0.084 + 0.028 * back) - 0.004, -0.030 + 0.050 * back ** 0.8))
            wide, high = 0.020 + 0.026 * back, 0.026 + 0.040 * back
            fold = 1 + 0.28 * noise.noise((out.x * 2.5, out.y * 2.5, math.sin(roll) * 1.2)) + 0.12 * math.sin(roll * 3 + angle * 2) * back
            vertices.append(place + out * math.cos(roll) * wide * fold + Vector((0, 0, math.sin(roll) * high * fold)))
            uvs.append((c / columns * 2, r / rows * 0.6))
    thing = new_thing("hood", vertices, grid(rows + 1, columns, True), uvs, color, bone="spine_03")
    # outside is away from the middle of the roll
    face = thing.data.polygons[0]
    if face.normal.dot(Vector((0, -1, 0.1))) < 0: thing.data.flip_normals()
    return thing


def cord(name, points, thick, color, **properties):
    """A rope along a way"""
    around, vertices, uvs = 8, [], []
    for i, p in enumerate(points):
        along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        side = along.cross(Vector((0, -1, 0.01))).normalized()
        front = side.cross(along)
        for c in range(around):
            angle = 2 * math.pi * c / around
            width = thick if 0 < i < len(points) - 1 else thick * 0.2
            vertices.append(p + (side * math.cos(angle) + front * math.sin(angle)) * width)
            uvs.append((i * 0.12, c / around))
    thing = new_thing(name, vertices, grid(len(points), around, True), uvs, color, **properties)
    middle = len(points) // 2
    face = thing.data.polygons[middle * around]
    if face.normal.dot(face.center - points[middle]) < 0: thing.data.flip_normals()
    return thing


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    black, white = (0.040, 0.036, 0.030), (0.50, 0.45, 0.34)
    paint(parts["shoes03"], (0.07, 0.04, 0.025))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow001"], (0.35, 0.33, 0.30))
    parts["eyebrow001"].name = "eyebrows"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    under = parts["toigo_fisherman_sweater"]
    waist, neck = bones["spine_01"].head_local.z + 0.04, bones["neck_01"].head_local
    shirt(under, body, bones, waist - 0.03, black)
    long_robe = robe(surface(body, under, width=0.235), bones, waist, black)
    arms = surface(under)
    sleeves = [sleeve(side, arms, bones, black) for side in "lr"]
    cape(surface(under, long_robe, *sleeves), neck + Vector((0, 0.010, 0.020)), black)
    hood(neck + Vector((0, 0.008, 0.035)), black)

    under.hide_render = under.hide_viewport = True          # only necessary to give the other clothes their shape

    # the rope, with one end that hangs down
    outside = surface(long_robe)
    middle = Vector((0, bones["pelvis"].head_local.y, waist))
    ring("rope", outside, middle, Vector((0, 0, 1)), [(0.011 * math.sin(a), 0.002 + 0.011 * (1 - math.cos(a))) for a in np.linspace(-0.2, 2 * math.pi - 0.2, 9)], white, 72, smooth=20)
    def on_robe(x, z, distance=0.012):
        hit = outside.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[0]
        return hit + Vector((0, -distance, 0))
    heights = np.linspace(waist + 0.005, 0.42, 45)
    line = [on_robe(-0.035 + 0.010 * math.sin((waist - z) * 6), z, 0.016) for z in heights]
    for _ in range(12):         # hangs straight, not into the folds
        line = [line[0]] + [Vector((b.x, min(b.y, (a.y + c.y) / 2), b.z)) for a, b, c in zip(line, line[1:], line[2:])] + [line[-1]]
    cord("rope_end", line, 0.0085, white, swing=1)
    for i, at in enumerate((1, 24, 43)):
        knot = [line[at] + Vector((0, 0, h)) for h in np.linspace(0.022, -0.022, 7)]
        cord(f"knot_{i}", knot, 0.017, white, swing=1)

    head = Head(body)
    grey = (0.36, 0.34, 0.31)
    beard(body, head, neck, grey, thick=0.007, chin=0.006, fall=0.012)
    front = head.place(head.scalp)[:, 1].min()
    def is_hair(p, index):
        if index not in head.scalp or index in head.ears: return -0.01
        return min(0.01, head.top - 0.048 - p.z, p.y - (front + 0.055))           # a tonsure: only around the head
    def falls(p, lock): return Vector((0, 0.002, -0.010 - lock * 2)) * max(0, min(1, (head.top - 0.09 - p.z) / 0.03))
    hairs("hair", body, is_hair, lambda p: 0.017, grey, falls)
