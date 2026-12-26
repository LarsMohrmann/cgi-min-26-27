# Builds the cars and their wheel:
#   blender --background --python-exit-code 1 --python Racing/Blender/car.py -- Racing/Assets
# The car looks along +x, y is up, the origin is on the ground in the middle.
import json
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import PALETTE, Model, uv

folder = os.path.abspath(sys.argv[sys.argv.index('--') + 1])


# The body from front to back: x, then (height, half width) of the lower edge, the widest line and the upper edge
BODY = [(2.18, (.30, .58), (.38, .66), (.45, .56)), (2.02, (.21, .80), (.42, .88), (.56, .74)), (1.32, (.19, .84), (.54, .94), (.70, .78)),
        (.72, (.19, .84), (.50, .88), (.77, .74)), (-.55, (.19, .84), (.52, .88), (.83, .74)), (-1.3, (.19, .86), (.66, .95), (.91, .80)),
        (-1.9, (.27, .84), (.60, .94), (.91, .78)), (-2.1, (.38, .78), (.62, .87), (.85, .73))]
WHEELS = (1.3, -1.3)


def car(color, stripe, number):
    m = Model()

    def ring(x, *points): return [(x, y, w) for y, w in points] + [(x, y, -w) for y, w in points[::-1]]
    rings = [ring(*section) for section in BODY]
    for a, b in zip(rings, rings[1:]):
        for k, side_color in enumerate((color, color, color, color, color, 'black')):
            j = (k + 1) % 6
            m.face([a[k], a[j], b[j], b[k]], side_color, 'shiny')
    m.face(rings[0][::-1], 'black')
    m.face(rings[-1], 'black')

    # two stripes along the body, on the hood and on the tail
    for a, b in zip(BODY, BODY[1:]):
        if a[0] <= .72 and b[0] >= -1.3:
            continue
        for z in (-.2, .2):
            m.face([(a[0], a[3][0] + .006, z + .1), (a[0], a[3][0] + .006, z - .1), (b[0], b[3][0] + .006, z - .1), (b[0], b[3][0] + .006, z + .1)], stripe, 'shiny')

    # wheel arches: a dark disc and a rounded flare around it
    for x in WHEELS:
        for s in (-1, 1):
            steps = [math.pi * (i / 8 * 1.16 - .08) for i in range(9)]
            arc = [(x + math.cos(t) * .43, max(.19, .34 + math.sin(t) * .43)) for t in steps]
            m.plate([(px, py, s * .955) for px, py in arc], 'black')
            for t, u in zip(steps, steps[1:]):
                p = [(x + math.cos(t) * r, .34 + math.sin(t) * r) for r in (.43, .53)]
                q = [(x + math.cos(u) * r, .34 + math.sin(u) * r) for r in (.43, .53)]
                m.plate([(*p[0], s * 1.07), (*q[0], s * 1.07), (*q[1], s * .95), (*p[1], s * .95)], color, 'shiny')
                m.plate([(*p[0], s * 1.07), (*q[0], s * 1.07), (*q[0], s * .9), (*p[0], s * .9)], 'black')

    # cockpit: dark tub, windshield, roof on thin pillars; open at the sides and at the back
    m.box((-.35, .74, 0), (2.1, .1, 1.36), 'black')
    m.plate([(.88, .77, .62), (.88, .77, -.62), (.16, 1.19, -.5), (.16, 1.19, .5)], 'glass', 'shiny')
    top = [(.2, 1.19, .52), (.2, 1.19, -.52), (-.78, 1.21, -.52), (-.78, 1.21, .52)]
    m.prism(top, [(x - .02, y + .05, z * .9) for x, y, z in top], color, material='shiny', bottom=True)
    for s in (-1, 1):
        m.tube((.88, .77, s * .64), (.16, 1.2, s * .51), .028, color)
        m.tube((-.3, .8, s * .68), (-.34, 1.2, s * .51), .03, color)
        m.plate([(-.74, 1.21, s * .5), (-1.5, .9, s * .66), (-1.2, .87, s * .7), (-.6, 1.17, s * .52)], color, 'shiny')
        m.face([(.16, 1.245, s * .2 + .1), (.16, 1.245, s * .2 - .1), (-.78, 1.265, s * .2 - .1), (-.78, 1.265, s * .2 + .1)], stripe, 'shiny')
    m.tube((-.62, .82, -.45), (-.66, 1.19, .45), .02, 'metal')         # roll cage
    m.tube((-.62, .82, .45), (-.66, 1.19, -.45), .02, 'metal')

    # driver
    m.box((-.42, .8, -.27), (.14, .36, .42), 'metal2')
    m.box((-.24, .8, -.27), (.26, .24, .4), stripe, taper=.8)
    m.ball((-.2, 1.055, -.27), .145, ['white'], squash=1.05)
    m.box((-.09, 1.02, -.27), (.06, .07, .2), 'black')
    m.box((-.2, 1.12, -.27), (.24, .035, .07), color)
    m.tube((.1, .9, -.27), (.16, .95, -.27), .12, 'black', 8)

    # front: lip, grille, lights, tow hook
    m.box((2.1, .15, 0), (.34, .05, 1.66), 'black', bottom=True)
    for z in (-.6, .6):
        m.box((2.0, .2, z * 1.42), (.3, .16, .03), 'black')
    m.box((2.14, .24, 0), (.08, .1, .9), 'black', bottom=True)
    for s in (-1, 1):
        m.box((2.0, .40, s * .62), (.24, .13, .34), 'black', bottom=True)
        for k in (.54, .70):
            m.box((2.1, .425, s * k), (.06, .08, .12), 'headlight', material='glow', bottom=True)
    m.box((2.2, .27, .42), (.08, .05, .05), 'red', bottom=True)
    # hood: air vents
    for s in (-1, 1):
        for k in range(3):
            m.box((1.28 - k * .16, .69 + k * .018, s * .5), (.08, .03, .26), 'black')
    # sides: skirts, air intakes, mirrors, exhaust
    for s in (-1, 1):
        m.box((0, .14, s * .9), (1.7, .07, .14), 'black', bottom=True)
        m.box((-.72, .46, s * .885), (.34, .2, .07), 'black', taper=.8)
        m.tube((.62, .84, s * .72), (.56, .93, s * .9), .018, 'black')
        m.box((.54, .9, s * .96), (.1, .11, .19), color, bottom=True)
        m.box((.485, .915, s * .96), (.012, .08, .15), 'window')
    # back: diffuser, exhausts, lights, wing
    for k in range(-3, 4):
        m.box((-2.0, .25, k * .19), (.3, .13, .025), 'metal2', bottom=True)
    m.box((-1.98, .23, 0), (.36, .025, 1.3), 'black', bottom=True)
    for z in (-.2, .2):
        m.tube((-1.95, .36, z), (-2.2, .36, z), .065, 'metal', 8, end_color='black')
    m.box((-2.09, .6, 0), (.05, .17, 1.5), 'black', bottom=True)
    for s in (-1, 1):
        m.box((-2.115, .63, s * .52), (.05, .11, .4), 'brakelight', material='brake', bottom=True)
        m.tube((-1.78, .88, s * .42), (-1.88, 1.2, s * .42), .03, 'black')
        m.box((-1.9, 1.1, s * .86), (.5, .26, .035), color, bottom=True)
    m.box((-1.9, 1.2, 0), (.4, .045, 1.7), stripe, bottom=True)
    m.box((-2.09, 1.23, 0), (.03, .07, 1.7), stripe, bottom=True)
    m.box((-2.115, 1.245, 0), (.02, .035, .34), 'brakelight', material='brake', bottom=True)
    m.tube((-1.2, .9, .5), (-1.32, 1.42, .5), .009, 'black', 4)       # antenna

    # start numbers on the doors and the hood
    m.number(number, (.12, .56, .905), (1, 0, 0), (0, 1, 0), .26, 'black', 'white')
    m.number(number, (.12, .56, -.905), (-1, 0, 0), (0, 1, 0), .26, 'black', 'white')
    m.number(number, (1.55, .695, 0), (0, 0, -1), (-.985, .17, 0), .34, 'black', 'white')
    return m


def wheel():
    m = Model()
    sides = 18

    def ring(r, z): return [(math.cos(math.tau * i / sides) * r, math.sin(math.tau * i / sides) * r, z) for i in range(sides)]
    # tire from the inside over the tread to the outside: radius and position across
    profile = [(.235, -.125), (.315, -.135), (.34, -.095), (.34, .095), (.315, .135), (.235, .125)]
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        a, b = ring(r0, z0), ring(r1, z1)
        for i in range(sides):
            j = (i + 1) % sides
            m.face([a[i], a[j], b[j], b[i]], 'asphalt' if r0 == r1 and i % 3 == 0 else 'black')
    for s in (-1, 1):
        lip, inner, back = ring(.235, s * .125), ring(.205, s * .1), ring(.205, s * .03)
        for i in range(sides):
            j = (i + 1) % sides
            m.face([lip[i], lip[j], inner[j], inner[i]][::s], 'metal', 'shiny')
            m.face([inner[i], inner[j], back[j], back[i]][::s], 'metal2')
        m.face(back[::s], 'black')
        m.tube((0, 0, s * .03), (0, 0, s * .045), .15, 'concrete', 12, 'shiny')        # brake disc
        for k in range(5):                                                         # spokes
            t = math.tau * k / 5
            c, n = math.cos(t), math.sin(t)

            def p(r, w, z): return (c * r - n * w, n * r + c * w, z)
            m.plate([p(.03, -.035, s * .1), p(.21, -.025, s * .108), p(.21, .025, s * .108), p(.03, .035, s * .1)], 'white', 'shiny')
        m.tube((0, 0, s * .06), (0, 0, s * .118), .04, 'orange', 6)
    return m


for name, stripe, number in (('red', 'white', '7'), ('blue', 'yellow', '23'), ('yellow', 'black', '8'), ('green', 'white', '44'),
                             ('purple', 'orange', '15'), ('teal', 'white', '9')):
    car(name, stripe, number).export(os.path.join(folder, f'car_{name}.glb'))
wheel().export(os.path.join(folder, 'wheel.glb'))
# where the colors are in the palette image, for the particles of the game
with open(os.path.join(folder, 'palette.json'), 'w') as file:
    json.dump({name: uv(name) for name in PALETTE}, file)
