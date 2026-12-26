# Helpers for low-poly models: every face has one color out of a small palette image. All corners of a face
# point to the same spot of the image, so a whole landscape needs only one texture and one material.
# Coordinates are those of the engine (y up, meters); they are converted for Blender when the mesh is made.
import math
import os
import random

import bpy

PALETTE = {
    # track
    'asphalt': '#55585f', 'asphalt2': '#5c5f67', 'asphalt3': '#3a3d44', 'white': '#f2f0e8', 'red': '#d93a2f', 'black': '#26282d',
    # nature
    'grass1': '#6fb544', 'grass2': '#7dc04c', 'grass3': '#5fa63d', 'grass4': '#8ac653', 'meadow': '#a5cc5a',
    'sand': '#ead9a0', 'sand2': '#dcc98c', 'rock': '#9a948c', 'rock2': '#857f79', 'rock3': '#aea79d', 'snow': '#f4f7fa',
    'water': '#2f8fc4', 'water2': '#3a9bce', 'water3': '#2883b8', 'pine': '#2f7d4a', 'pine2': '#3a8d52', 'pine3': '#276b41',
    'leaf': '#5c9e36', 'leaf2': '#77b341', 'leaf3': '#d99a35', 'trunk': '#7a5638', 'palm': '#4fa64a',
    # buildings
    'wall': '#f3e8d2', 'wall2': '#f0d3a8', 'wall3': '#e8b9a0', 'roof': '#c8553d', 'roof2': '#a8432f', 'window': '#4a6a85',
    'concrete': '#bdbab2', 'metal': '#8d949c', 'metal2': '#5f666e', 'wood': '#a67c4e',
    # paint and light
    'blue': '#2b5fc0', 'yellow': '#f5c433', 'orange': '#ee7d2b', 'green': '#2f9e5b', 'purple': '#7d4bb0', 'teal': '#1fa3a0',
    'pink': '#e8779c', 'glass': '#22303d', 'lamp': '#ffd9a0', 'headlight': '#fff6dd', 'brakelight': '#ff3020',
    # city and canyon; new colors only at the end, because the finished models know the places of the others
    'pavement': '#a4a5a8', 'pavement2': '#999a9e', 'tower': '#6f8296', 'tower2': '#93a5b5', 'tower3': '#56657a', 'brick': '#a0604c',
    'windowlit': '#d9bd86', 'cyan': '#46cfe0', 'cliff': '#c4744a', 'cliff2': '#ab5e3b', 'cliff3': '#d88f60', 'cliff4': '#93492f',
    'dune': '#e2b684', 'dune2': '#d6a672', 'cactus': '#55904d',
}
assert len(PALETTE) <= 64
GRID, CELL = 8, 8       # 8 x 8 fields of 8 x 8 pixels


def palette_image():
    image = bpy.data.images.new('palette', GRID * CELL, GRID * CELL)
    pixels = [0.0, 0.0, 0.0, 1.0] * (GRID * CELL) ** 2
    for index, color in enumerate(PALETTE.values()):
        rgb = [int(color[i:i + 2], 16) / 255 for i in (1, 3, 5)]
        for y in range(CELL):
            for x in range(CELL):
                i = ((index // GRID * CELL + y) * GRID * CELL + index % GRID * CELL + x) * 4
                pixels[i:i + 3] = rgb
    image.pixels = pixels
    image.pack()
    return image


def uv(color):
    index = list(PALETTE).index(color)
    return (index % GRID + 0.5) / GRID, (index // GRID + 0.5) / GRID


def add(a, b): return (a[0] + b[0], a[1] + b[1], a[2] + b[2])
def scale(a, s): return (a[0] * s, a[1] * s, a[2] * s)


class Model:
    """Collects faces: a list of corners (counter-clockwise seen from outside), a color and a material."""

    # name: (roughness, strength of the emitted light)
    MATERIALS = {'palette': (0.85, 0), 'shiny': (0.25, 0), 'water': (0.12, 0), 'glow': (0.6, 6), 'brake': (0.5, 5),
                 'windows': (0.4, 0.3),     # lit windows in the evening, weaker than lamps
                 'always': (0.6, 6)}      # like glow, but also shines during the day

    def __init__(self):
        self.vertices, self.faces = [], []

    def face(self, corners, color, material='palette'):
        first = len(self.vertices)
        self.vertices += corners
        self.faces.append((list(range(first, first + len(corners))), color, material))

    def prism(self, base, top, color, top_color=None, material='palette', bottom=False):
        """Connects two outlines with the same number of corners, both counter-clockwise seen from above."""
        n = len(base)
        for i in range(n):
            j = (i + 1) % n
            self.face([base[i], base[j], top[j], top[i]], color, material)
        self.face(top, top_color or color, material)
        if bottom:
            self.face(base[::-1], color, material)

    def box(self, center, size, color, top_color=None, turn=0.0, material='palette', bottom=False, taper=1.0):
        """center = middle of the bottom, turn = rotation around the y axis in radians"""
        def outline(y, k):
            c, s = math.cos(turn), math.sin(turn)
            corners = [(-1, 1), (1, 1), (1, -1), (-1, -1)]
            return [(center[0] + (x * c + z * s), center[1] + y, center[2] + (-x * s + z * c))
                    for x, z in ((a * size[0] / 2 * k, b * size[2] / 2 * k) for a, b in corners)]
        self.prism(outline(0, 1), outline(size[1], taper), color, top_color, material, bottom)

    def plate(self, corners, color, material='palette'):
        """A thin surface that can be seen from both sides"""
        self.face(corners, color, material)
        self.face(corners[::-1], color, material)

    def tube(self, a, b, radius, color, sides=6, material='palette', end_color=None):
        """A round bar between two points"""
        d = [b[k] - a[k] for k in range(3)]
        length = math.sqrt(sum(v * v for v in d))
        d = [v / length for v in d]
        helper = (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0)
        u = (d[1] * helper[2] - d[2] * helper[1], d[2] * helper[0] - d[0] * helper[2], d[0] * helper[1] - d[1] * helper[0])
        size = math.sqrt(sum(v * v for v in u))
        u = [v / size for v in u]
        w = (d[1] * u[2] - d[2] * u[1], d[2] * u[0] - d[0] * u[2], d[0] * u[1] - d[1] * u[0])

        def ring(p): return [tuple(p[k] + (u[k] * math.cos(math.tau * i / sides) + w[k] * math.sin(math.tau * i / sides)) * radius
                                   for k in range(3)) for i in range(sides)]
        start, end = ring(a), ring(b)
        for i in range(sides):
            j = (i + 1) % sides
            self.face([start[i], start[j], end[j], end[i]], color, material)
        self.face(start[::-1], end_color or color, material)
        self.face(end, end_color or color, material)

    def number(self, text, center, right, up, height, color, background=None):
        """Digits like on a digital clock, on a surface given by two directions"""
        SEGMENTS = {'0': 'abcdef', '1': 'bc', '2': 'abged', '3': 'abgcd', '4': 'fgbc', '5': 'afgcd', '6': 'afgedc', '7': 'abc', '8': 'abcdefg', '9': 'abcdfg'}
        LINES = {'a': (0, 1, 1, 1), 'b': (1, 1, 1, .5), 'c': (1, .5, 1, 0), 'd': (0, 0, 1, 0), 'e': (0, .5, 0, 0), 'f': (0, 1, 0, .5), 'g': (0, .5, 1, .5)}
        normal = (right[1] * up[2] - right[2] * up[1], right[2] * up[0] - right[0] * up[2], right[0] * up[1] - right[1] * up[0])

        def point(x, y, lift): return tuple(center[k] + right[k] * x + up[k] * y + normal[k] * lift for k in range(3))
        if background:
            r = height * 0.92
            self.plate([point(math.cos(math.tau * i / 10) * r, math.sin(math.tau * i / 10) * r, 0) for i in range(10)], background)
        w, thick = height * 0.5, height * 0.075
        total = len(text) * w + (len(text) - 1) * height * 0.25
        for k, digit in enumerate(text):
            x0 = -total / 2 + k * (w + height * 0.25)
            for segment in SEGMENTS[digit]:
                a, b, c, d = LINES[segment]
                xa, xb = x0 + min(a, c) * w - thick, x0 + max(a, c) * w + thick
                ya, yb = (min(b, d) - .5) * height - thick, (max(b, d) - .5) * height + thick
                self.plate([point(xa, ya, .006), point(xb, ya, .006), point(xb, yb, .006), point(xa, yb, .006)], color)

    def cone(self, center, radius, height, color, sides=6, top=0.0, turn=0.0, top_color=None, material='palette', bottom=False):
        """A cone or, with a top radius, a cylinder"""
        def ring(r, y):
            return [(center[0] + math.cos(turn - math.tau * i / sides) * r, center[1] + y,
                     center[2] + math.sin(turn - math.tau * i / sides) * r) for i in range(sides)]
        base = ring(radius, 0)
        if top > 0:
            self.prism(base, ring(top, height), color, top_color, material, bottom)
            return
        tip = add(center, (0, height, 0))
        for i in range(sides):
            self.face([base[i], base[(i + 1) % sides], tip], color, material)
        if bottom:
            self.face(base[::-1], color, material)

    def ball(self, center, radius, colors, rng=None, squash=1.0, material='palette'):
        """An icosahedron with slightly random corners"""
        t = (1 + math.sqrt(5)) / 2
        points = [(-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t), (0, -1, -t), (0, 1, -t),
                  (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1)]
        rng = rng or random.Random(1)
        points = [scale(p, radius / math.sqrt(1 + t * t) * rng.uniform(0.85, 1.15)) for p in points]
        points = [add(center, (p[0], p[1] * squash, p[2])) for p in points]
        for a, b, c in ((0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6),
                        (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1)):
            self.face([points[a], points[b], points[c]], rng.choice(colors), material)

    def export(self, path):
        """Writes everything as one .glb file"""
        bpy.ops.wm.read_factory_settings(use_empty=True)
        image = palette_image()
        names = [m for m in self.MATERIALS if any(f[2] == m for f in self.faces)]
        mesh = bpy.data.meshes.new('model')
        # engine (x, y, z) -> Blender (x, -z, y); the exporter turns it back
        mesh.from_pydata([(x, -z, y) for x, y, z in self.vertices], [], [f[0] for f in self.faces])
        for name in names:
            mesh.materials.append(material(name, image, *self.MATERIALS[name]))
        layer = mesh.uv_layers.new(name='UVMap')
        for polygon, (_, color, name) in zip(mesh.polygons, self.faces):
            polygon.material_index = names.index(name)
            for loop in polygon.loop_indices:
                layer.data[loop].uv = uv(color)
        obj = bpy.data.objects.new(os.path.basename(path).split('.')[0], mesh)
        bpy.context.scene.collection.objects.link(obj)
        bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', export_yup=True, export_animations=False)
        print(f'{os.path.basename(path)}: {sum(len(f[0]) - 2 for f in self.faces)} triangles')


def material(name, image, roughness, glow):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = True       # otherwise the exporter marks it as double-sided
    shader = m.node_tree.nodes['Principled BSDF']
    texture = m.node_tree.nodes.new('ShaderNodeTexImage')
    texture.image = image
    texture.interpolation = 'Closest'
    m.node_tree.links.new(texture.outputs['Color'], shader.inputs['Base Color'])
    shader.inputs['Roughness'].default_value = roughness
    if glow > 0:
        m.node_tree.links.new(texture.outputs['Color'], shader.inputs['Emission Color'])
        shader.inputs['Emission Strength'].default_value = glow
    return m
