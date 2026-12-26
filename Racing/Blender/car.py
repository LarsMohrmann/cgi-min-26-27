# Builds the cars and their wheel:
#   blender --background --python-exit-code 1 --python Racing/Blender/car.py -- Racing/Assets
# The car looks along +x, y is up, the origin is on the ground in the middle.
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Model

folder = os.path.abspath(sys.argv[sys.argv.index('--') + 1])


def loft(model, sections, side, top, material='shiny'):
    """Connects cross-sections (x, half width below, half width above, y below, y above) from front to back"""
    rings = [[(x, y0, w0), (x, y1, w1), (x, y1, -w1), (x, y0, -w0)] for x, w0, w1, y0, y1 in sections]
    for a, b in zip(rings, rings[1:]):
        for k, color in enumerate((side, top, side, 'black')):
            j = (k + 1) % 4
            model.face([a[k], a[j], b[j], b[k]], color, material)
    model.face(rings[0][::-1], side, material)
    model.face(rings[-1], side, material)


def car(color, stripe):
    m = Model()
    # body: a flat wedge, wide at the back
    loft(m, [(2.12, .62, .60, .32, .46), (1.95, .84, .76, .26, .56), (.8, .88, .84, .22, .74),
             (-1.45, .90, .86, .22, .86), (-2.05, .84, .80, .34, .84)], color, color)
    # cabin: windows all around, roof in the color of the body
    loft(m, [(.85, .70, .69, .72, .75), (.0, .72, .56, .74, 1.19), (-.75, .72, .56, .80, 1.21), (-1.55, .66, .62, .84, .90)], 'glass', 'glass')
    loft(m, [(.0, .54, .53, 1.18, 1.215), (-.75, .54, .53, 1.20, 1.235)], color, color)
    # two stripes over the hood and the roof
    for z in (-.2, .2):
        for a, b in (((1.94, .568), (.86, .742)), ((0, 1.222), (-.75, 1.242))):
            m.face([(a[0], a[1], z + .09), (a[0], a[1], z - .09), (b[0], b[1], z - .09), (b[0], b[1], z + .09)], stripe, 'shiny')
    # black parts: front lip, skirts, wheel arches
    m.box((2.02, .17, 0), (.3, .1, 1.62), 'black', bottom=True)
    for z in (-.9, .9):
        m.box((-.05, .18, z * .99), (1.8, .1, .12), 'black', bottom=True)
        for x in (1.3, -1.3):
            m.box((x, .2, z * .985), (.88, .46, .05), 'black', taper=.7)
    # wing
    for z in (-.55, .55):
        m.box((-1.85, .8, z), (.22, .34, .05), 'black')
    m.box((-1.9, 1.13, 0), (.42, .05, 1.66), stripe, bottom=True)
    for z in (-.83, .83):
        m.box((-1.9, 1.03, z), (.46, .24, .04), color, bottom=True)
    # lights
    for z in (-.52, .52):
        m.box((2.0, .43, z), (.16, .1, .3), 'headlight', material='glow')
        m.box((-2.03, .62, z), (.08, .12, .36), 'brakelight', material='glow')
    return m


def wheel():
    m = Model()
    radius, width, sides = .34, .26, 12

    def ring(r, z): return [(math.cos(math.tau * i / sides) * r, math.sin(math.tau * i / sides) * r, z) for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        a, b = ring(radius, width / 2), ring(radius, -width / 2)
        m.face([a[j], a[i], b[i], b[j]], 'black')
        for z, flip in ((width / 2, 1), (-width / 2, -1)):
            outer, inner, center = ring(radius, z), ring(radius * .66, z), (0, 0, z - flip * .03)
            m.face([outer[i], outer[j], inner[j], inner[i]][::flip], 'black')
            # light and dark spokes, so that the turning can be seen
            m.face([inner[i], inner[j], center][::flip], 'white' if i % 3 == 0 else 'metal', 'shiny')
    return m


for name, color, stripe in (('red', 'red', 'white'), ('blue', 'blue', 'yellow'), ('yellow', 'yellow', 'black'), ('green', 'green', 'white'),
                            ('purple', 'purple', 'orange'), ('teal', 'teal', 'white')):
    car(color, stripe).export(os.path.join(folder, f'car_{name}.glb'))
wheel().export(os.path.join(folder, 'wheel.glb'))
