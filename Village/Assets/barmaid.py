# The barmaid of the tavern: a wine red dress laced at the neck, rolled up sleeves, a linen apron with a belt around it, on which a pouch, a key and
# a towel hang, a head scarf, and a jug under her right arm. A first draft, made by code. Used by makehuman.py, like baker.py.
import math
import bpy, bmesh
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree
from agnes import Front, Neckline, joined, loop, shell, skirt, tube, wrinkle
from baker import Head, finish_body, grid, new_thing, paint, ring, surface, turn_outside
from baxmann import pouch
from elsbeth import apron, find_waist, press
from farmwife import Around, hair, hair_below, scarf
from innkeeper import circle

ROLLED = 0.045          # the sleeves end so far below the elbow
JUG = [(0, -0.125), (0.050, -0.125), (0.057, -0.118), (0.070, -0.095), (0.084, -0.060), (0.091, -0.022), (0.089, 0.012), (0.078, 0.045), (0.060, 0.072), (0.048, 0.089), (0.045, 0.104),
       (0.050, 0.120), (0.052, 0.125), (0.048, 0.128), (0.041, 0.118), (0.038, 0.100), (0.040, 0.085), (0.020, 0.080), (0, 0.080)]       # radius and height


class RoundNeck:
    """A round opening around the neck, seen from above and a little from the front, and a slit below it"""
    def __init__(self, neck, smaller, slit, narrow):
        self.neck, self.size, self.slit, self.narrow = neck, (0.078 - smaller, 0.080 - smaller), slit, narrow
        self.forward = Vector((0, -math.cos(0.6), -math.sin(0.6)))
        self.back, self.up = neck + Vector((0, 0.06, 0.004 + smaller * 0.9)), Vector((0, -0.67, 0.74))          # so high the cloth goes at the back

    def is_open(self, p, larger=0.0):
        d = p - self.neck
        if (p - self.back).dot(self.up) < -larger: return False
        if (d.x / (self.size[0] + larger)) ** 2 + ((d.dot(self.forward) - 0.012) / (self.size[1] + larger)) ** 2 < 1: return True
        return p.y < self.neck.y and abs(p.x) < (p.z - self.slit) * self.narrow + larger and self.slit - larger < p.z < self.neck.z

    def cut(self, thing):
        """Clean edges: the mesh is cut along the line, then the faces inside are taken away"""
        shape = bmesh.new()
        shape.from_mesh(thing.data)
        def bisect(place, normal, near):
            faces = [f for f in shape.faces if near(f.calc_center_median())]
            bmesh.ops.bisect_plane(shape, geom=faces + list({e for f in faces for e in f.edges}) + list({v for f in faces for v in f.verts}), plane_co=place, plane_no=normal)
        count, side = 30, Vector((1, 0, 0))
        for a in np.linspace(0, 2 * math.pi, count, endpoint=False):
            place = self.neck + side * self.size[0] * math.cos(a) + self.forward * (self.size[1] * math.sin(a) + 0.012)
            normal = (side * math.cos(a) / self.size[0] + self.forward * math.sin(a) / self.size[1]).normalized()
            along = normal.cross(side.cross(self.forward)).normalized()
            bisect(place, normal, lambda p: abs((p - place).dot(along)) < 0.022 and abs((p - place).dot(normal)) < 0.03)
        bisect(self.back, self.up, lambda p: p.y > self.neck.y - 0.02 and abs((p - self.back).dot(self.up)) < 0.03 and abs(p.x) < 0.10)
        for sign in (1, -1):
            bisect(Vector((0, 0, self.slit)), Vector((1, 0, -sign * self.narrow)), lambda p: p.y < self.neck.y and abs(p.x) < 0.04 and self.slit - 0.01 < p.z < self.neck.z)
        bmesh.ops.delete(shape, geom=[f for f in shape.faces if self.is_open(f.calc_center_median()) or f.calc_center_median().z > self.neck.z + 0.035], context="FACES")
        seen, largest = set(), []           # a piece below the chin is no part of the dress
        for start in shape.verts:
            if start in seen: continue
            piece, open_ends = [], [start]
            seen.add(start)
            while open_ends:
                v = open_ends.pop()
                piece.append(v)
                for other in (e.other_vert(v) for e in v.link_edges):
                    if other not in seen:
                        seen.add(other)
                        open_ends.append(other)
            largest = max(largest, piece, key=len)
        keep = set(largest)
        bmesh.ops.delete(shape, geom=[v for v in shape.verts if v not in keep], context="VERTS")
        shape.to_mesh(thing.data)
        shape.free()


def laces(on_dress, neckline, top, color):
    """A cord goes crosswise over the slit"""
    rows = np.linspace(top - 0.014, neckline.slit + 0.010, 5)
    def hole(sign, z): return on_dress(sign * ((z - neckline.slit) * neckline.narrow + 0.008), z)
    pieces = []
    def lace(a, b, high):
        points = [a[0].lerp(b[0], t) + a[1].lerp(b[1], t).normalized() * (0.0020 + high * math.sin(math.pi * t)) for t in np.linspace(0, 1, 7)]
        pieces.append(tube(points, [0.0019] * 7, [0.0019] * 7, [a[1]] * 7, around=6))
    for upper, lower in zip(rows, rows[1:]):
        lace(hole(1, upper), hole(-1, lower), 0.0015)
        lace(hole(-1, upper), hole(1, lower), 0.0050)
    joined("lacing", pieces, color)


def jug(middle, clay, glaze):
    """Out of brown clay, with a glaze that has run down."""
    columns, vertices, uvs = 48, [], []
    for r, (wide, z) in enumerate(JUG):
        for c in range(columns):
            a = 2 * math.pi * c / columns
            vertices.append(middle + Vector((math.sin(a) * max(wide, 0.0005), -math.cos(a) * max(wide, 0.0005), z)))
            uvs.append((c / columns * 2, z * 3))
    thing = new_thing("jug", vertices, grid(len(JUG), columns, True), uvs, clay, bone="pelvis")
    turn_outside(thing, middle)
    outside, rows, vertices, uvs, columns = JUG[1:12], 16, [], [], 96
    for r in range(rows):
        for c in range(columns):
            a = 2 * math.pi * c / columns
            drip = max(0, noise.noise((math.cos(a) * 4, math.sin(a) * 4, 2)) + 0.05) * 0.10 + 0.006 * math.sin(a * 3)
            z = 0.118 + (0.030 - drip - 0.118) * r / (rows - 1)
            wide = np.interp(z, [p[1] for p in outside], [p[0] for p in outside]) + 0.0024 * min(1, (rows - 1 - r) / 1.5) - 0.0003
            vertices.append(middle + Vector((math.sin(a) * wide, -math.cos(a) * wide, z)))
            uvs.append((c / columns * 2, z * 3))
    turn_outside(new_thing("jug_glaze", vertices, grid(rows, columns, True), uvs, glaze, bone="pelvis"), middle)
    out = Vector((-0.75, -0.66, 0))
    points = [middle + out * far + Vector((0, 0, z)) for far, z in ((0.040, 0.100), (0.062, 0.112), (0.088, 0.108), (0.106, 0.086), (0.110, 0.058), (0.102, 0.030), (0.082, 0.010))]
    joined("jug_handle", [tube(points, [0.012, 0.011, 0.010, 0.010, 0.010, 0.011, 0.013], [0.0065] * 7, [out] * 2 + [Vector((out.x, out.y, 0.8))] + [out] * 4, around=10)], clay, bone="pelvis")


def key(at, leather, iron):
    """One big key on a strap"""
    side, down, front = Vector((1, 0, 0)), Vector((0.03, 0, -1)).normalized(), Vector((0, -1, 0))
    joined("key_strap", [tube([at + Vector((x, 0, 0.040)), at + Vector((x * 0.7, -0.002, 0.010)), at + Vector((0, -0.003, -0.030)), at + Vector((0, -0.003, -0.042))], [0.0035] * 4, [0.0016] * 4, [front] * 4) for x in (-0.006, 0.006)], leather, bone="pelvis")
    bow = at + down * 0.058
    def along(ways, wides): return tube([bow + down * d for d in ways], wides, wides, [front] * len(ways), around=10)
    pieces = [circle(bow, side, -down, 0.0190, 0.0036, 25), along((0.018, 0.019, 0.125, 0.126), (0.001, 0.0046, 0.0046, 0.001)), along((0.024, 0.025, 0.030, 0.031), (0.003, 0.0075, 0.0075, 0.003))]
    for d, wide in ((0.117, 0.030), (0.099, 0.026)):
        pieces.append(tube([bow + down * d + side * x for x in (0, 0.001, wide - 0.001, wide)], [0.0005, 0.0060, 0.0060, 0.0005], [0.0004, 0.0024, 0.0024, 0.0004], [front] * 4, around=4))
    pieces.append(tube([bow + down * d + side * 0.009 for d in (0.094, 0.095, 0.121, 0.122)], [0.0005, 0.008, 0.008, 0.0005], [0.0004, 0.0024, 0.0024, 0.0004], [front] * 4, around=4))
    joined("key", pieces, iron, bone="pelvis")


def towel(cloth, x, waist, linen, red):
    """Hangs over the belt in folds, in two layers, with two red stripes at the end"""
    def place(layer, s, t):         # s: from side to side, t: 0 = above the belt, 1 = at the lower edge
        length = (0.385 - 0.085 * abs(s + 0.35)) if layer == 0 else (0.300 - 0.070 * abs(s - 0.45))
        z = waist + 0.034 - length * t
        half = (0.030 + 0.034 * min(1, t * 1.6) ** 0.8) * (1 if layer == 0 else 0.86)
        across = x + (0.010 if layer == 0 else -0.012) * t + s * half + 0.008 * math.sin(t * 4 + layer)
        hits = [cloth.ray_cast(Vector((across + d, -1, z + e)), Vector((0, 1, 0)))[0] for d in (-0.045, -0.015, 0, 0.015) for e in (-0.02, 0, 0.02)]
        ground = min(hit.y for hit in hits if hit)
        fold = math.sin(s * 5.5 + 1.2 * layer + 1.5 * t) * (0.007 + 0.005 * t) + 0.004 * noise.noise((s * 2, t * 4, layer))
        return Vector((across, ground - 0.016 - 0.016 * layer - fold, z))
    for name, color, parts, higher in (("towel", linen, [(0, 1)], 0), ("towel_stripes", red, [(0.72, 0.745), (0.79, 0.84)], 0.0044)):
        pieces = []
        for layer in (0, 1):
            for first, last in parts:
                rows, columns = 40 if first == 0 else 3, 33
                steps = [(s, first + (last - first) * r / (rows - 1)) for r in range(rows) for s in np.linspace(-1, 1, columns) * (1 if first == 0 else 0.995)]
                faces, vertices = grid(rows, columns, False), [place(layer, s, t) for s, t in steps]
                a, b, c = [vertices[i] for i in faces[0][:3]]
                if (b - a).cross(c - a).y > 0: faces = [f[::-1] for f in faces]
                pieces.append((vertices, faces, [(s * 0.3, t) for s, t in steps]))
        thing = joined(name, pieces, color, swing=1)
        normals = [v.normal.copy() for v in thing.data.vertices]
        for v, normal in zip(thing.data.vertices, normals): v.co += normal * higher
        if name == "towel":
            solid = thing.modifiers.new("Thickness", "SOLIDIFY")
            solid.thickness, solid.offset = 0.003, 1


def dress(parts, rig, assets):
    bones, body = rig.data.bones, parts["skin"]
    wine, linen, leather = (0.105, 0.018, 0.022), (0.46, 0.38, 0.26), (0.045, 0.024, 0.016)
    dark, grey, brass, iron = (0.030, 0.021, 0.016), (0.115, 0.095, 0.080), (0.22, 0.13, 0.045), (0.07, 0.055, 0.045)
    paint(parts["shoes03"], (0.06, 0.040, 0.026))
    parts["shoes03"].name = "shoes"
    paint(parts["eyebrow001"], dark)
    parts["eyebrow001"].name = "eyebrows"
    parts["eyelashes01"].name = "eyelashes"
    parts["low-poly"].name = "eyes"
    finish_body(body)
    head = Head(body)
    skin = BVHTree.FromPolygons([v.co.copy() for v in body.data.vertices], [list(p.vertices) for p in body.data.polygons if all(i in head.inside for i in p.vertices)])
    neck, y = bones["neck_01"].head_local.copy(), bones["pelvis"].head_local.y
    arm = (bones["hand_l"].head_local - bones["lowerarm_l"].head_local).length
    waist, waist_y, bust = find_waist(head, bones, 0.065)
    print("HEAD waist", waist, waist_y, "bust", bust, "neck", neck, "top", head.top, "shoulder", bones["upperarm_l"].head_local, "elbow", bones["lowerarm_l"].head_local, "arm", arm)

    # the dress with its round neckline, below it the edge of the chemise
    neckline = RoundNeck(neck, 0, 0, 0.12)
    def front_at(z): return skin.ray_cast(Vector((0, -1, z)), Vector((0, 1, 0)))[0]
    top = next(z for z in np.arange(neck.z + 0.02, neck.z - 0.15, -0.002) if not RoundNeck(neck, 0, 9, 0).is_open(front_at(z)))
    neckline.slit = top - 0.100
    whole, front = Neckline(neck, 9, 9, 0.08), Front(skin, waist - 0.05, neck.z - 0.02, bust)
    bodice = shell("bodice", body, skin, head, bones, waist, 0.010, whole, wine, front, free=arm - ROLLED)
    near = [v for v in bodice.data.vertices if v.normal.y < 0 and abs(v.co.x) < 0.17 and abs(v.co.z - bust) < 0.09]
    others = {v.index: [] for v in bodice.data.vertices}
    for a, b in [edge.vertices for edge in bodice.data.edges]:
        others[a].append(b)
        others[b].append(a)
    for _ in range(25):         # firm wool over the chest
        places = [sum((bodice.data.vertices[i].co for i in others[v.index]), Vector()) / len(others[v.index]) for v in near]
        for v, p in zip(near, places): v.co = v.co.lerp(p, 0.6 * min(1, (0.09 - abs(v.co.z - bust)) / 0.03, (0.17 - abs(v.co.x)) / 0.03))
    wrinkle(bodice, bones)
    neckline.cut(bodice)
    chemise = shell("chemise", body, skin, head, bones, waist, 0.0060, whole, linen, front, sleeves=False)
    RoundNeck(neck, 0.013, neckline.slit + 0.040, 0.06).cut(chemise)
    strip = bmesh.new()         # only what looks out of the dress, and a little below it
    strip.from_mesh(chemise.data)
    bmesh.ops.delete(strip, geom=[f for f in strip.faces if not neckline.is_open(f.calc_center_median(), 0.018)], context="FACES")
    strip.to_mesh(chemise.data)
    strip.free()
    for thing, thick in ((bodice, 0.003), (chemise, 0.003)):
        solid = thing.modifiers.new("Thickness", "SOLIDIFY")
        solid.thickness, solid.offset = thick, 1
    outside = surface(bodice)
    def on_dress(x, z): return outside.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))[:2]
    laces(on_dress, neckline, top, (0.06, 0.030, 0.018))

    long_skirt = skirt(surface(body, bodice, width=0.23), y, waist, wine, (0.345, 0.330), waist_y)
    cloth = apron(surface(bodice, long_skirt, width=0.5), y, waist, linen)
    band = ring("apron_band", surface(bodice, long_skirt, width=0.24), Vector((0, waist_y, waist)), Vector((0, 0, 1)), [(-0.030, -0.010), (-0.029, 0.006), (-0.012, 0.008), (0.012, 0.007), (0.026, 0.010), (0.038, 0.008), (0.042, 0.004), (0.041, -0.010)], linen, 96, smooth=30)
    for v in band.data.vertices: v.co.z += 0.004 * math.sin(math.atan2(v.co.x, -v.co.y) * 4 + 1) + 0.0020 * noise.noise(v.co * 40)
    press(band, (bodice, long_skirt, cloth), waist, waist_y)
    belt = ring("belt", surface(band), Vector((0, waist_y, waist)), Vector((0, 0, 1)), [(-0.016, -0.006), (-0.015, 0.004), (0.015, 0.004), (0.016, -0.006)], leather, 96, smooth=12)

    # what hangs on the belt
    on_belt, below = surface(belt), surface(belt, band, cloth, long_skirt, bodice)
    def at_belt(x): return on_belt.ray_cast(Vector((x, -1, waist)), Vector((0, 1, 0)))[0]
    def free(x, ways): return min(below.ray_cast(Vector((x + d, -1, waist - way)), Vector((0, 1, 0)))[0].y for way in ways for d in (-0.02, 0, 0.02))
    place = at_belt(0.034)
    pin = [place + Vector((x, -0.006, 0)) for x in np.linspace(-0.020, 0.022, 5)]
    joined("buckle", [loop(place + Vector((0, -0.003, 0)), Vector((0, -1, 0)), (0.028, 0.030), 0.0034, corners=12), tube(pin, [0.0022] * 5, [0.0022] * 5, [Vector((0, -1, 0))] * 5)], brass)
    pouch(Vector((-0.082, min(free(-0.082, (0.06, 0.10, 0.14)) - 0.036, at_belt(-0.082).y - 0.004), waist - 0.034)), at_belt(-0.082), leather, (0.030, 0.016, 0.010))
    key(Vector((-0.016, min(free(-0.016, (0.04, 0.08, 0.13, 0.18)) - 0.008, at_belt(-0.016).y - 0.002), waist - 0.026)), (0.090, 0.040, 0.020), iron)
    towel(below, 0.118, waist, linen, (0.30, 0.085, 0.065))

    for side in "lr":           # the sleeve, and the linen that is turned over it
        elbow, hand = bones["lowerarm_" + side].head_local, bones["hand_" + side].head_local
        ring("roll_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.058, 0.008), (ROLLED - 0.052, 0.022), (ROLLED - 0.036, 0.027), (ROLLED - 0.018, 0.024), (ROLLED - 0.012, 0.010)], wine, 40, reach=0.11)
        ring("cuff_" + side, skin, elbow, hand - elbow, [(ROLLED - 0.026, 0.010), (ROLLED - 0.022, 0.027), (ROLLED - 0.006, 0.032), (ROLLED + 0.008, 0.027), (ROLLED + 0.014, 0.029), (ROLLED + 0.028, 0.023), (ROLLED + 0.034, 0.013), (ROLLED + 0.030, 0.002)], linen, 44, reach=0.11)

    # the jug touches her belly; humans.py puts her arm around it
    jug(Vector((-0.195, waist_y - 0.146, waist + 0.040)), (0.24, 0.095, 0.040), (0.10, 0.032, 0.015))

    hair_below(head, body, dark)
    around = Around(head, skin)
    hair(around, skin, dark, grey, 1.7)
    scarf(around, neck, linen)
