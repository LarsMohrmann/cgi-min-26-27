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


# The body from front to back: x, height of the lower edge, height of hood and tail, half width
BODY = [(2.18, .30, .45, .66), (2.02, .21, .56, .87), (1.7, .19, .64, .99), (1.3, .19, .70, 1.06), (.9, .19, .75, .98), (.5, .19, .79, .91),
        (-.55, .19, .83, .91), (-.9, .19, .86, .99), (-1.3, .19, .90, 1.07), (-1.7, .22, .91, 1.01), (-1.9, .27, .91, .95), (-2.1, .38, .85, .87)]
WHEELS = (1.3, -1.3)
AXLE, ARCH = .34, .41        # height of the axles, radius of the opening around a wheel
WELL = .56                  # the wheel wells reach this far into the car (half width)


def body_at(x):
    """Lower edge, hood height and half width between the lines of BODY"""
    for front, back in zip(BODY, BODY[1:]):
        if front[0] >= x >= back[0]:
            f = (front[0] - x) / (front[0] - back[0])
            return [a + (b - a) * f for a, b in zip(front[1:], back[1:])]


def body(m, color, stripe):
    """The body with openings for the wheels: around every wheel the side starts above a round arch, and the
    fender above it is curved, higher than the hood if necessary."""
    STEPS = 8
    stations = [(x, None) for x in (2.18, 2.02, .5, .1, -.3, -.6, -1.9, -2.1)]
    for wheel in WHEELS:
        stations += [(wheel + ARCH, None), (wheel - ARCH, None)]
        stations += [(wheel + ARCH * math.cos(math.pi * k / STEPS), AXLE + ARCH * math.sin(math.pi * k / STEPS)) for k in range(STEPS + 1)]
    # where the arch begins there are two lines at the same place: first the full side, then the open one
    def order(station):
        x, arch = station
        wheel = min(WHEELS, key=lambda w: abs(w - x))
        return (-round(x, 4), (arch is not None) == (x < wheel))
    stations.sort(key=order)

    lines = []
    for x, arch in stations:
        low, hood, width = body_at(x)
        wheel = min(WHEELS, key=lambda w: abs(w - x))
        near = max(0.0, 1 - ((x - wheel) / (ARCH * 1.35)) ** 2) ** .5       # the fender: 1 above the axle, 0 far away
        fender = max(hood, hood + (AXLE + ARCH + .1 - hood) * near)
        edge = low if arch is None else arch
        widest = max(.52 + (fender - .13 - .52) * near, edge + .03)
        inset = .05 * (1 - (edge - low) / (widest - low))       # the side leans inwards towards the ground
        lines.append((x, edge, [(edge, width - inset), (widest, width), (max(widest + .02, fender - .045), width - .07),
                                (fender, width - .2), (hood, .54)], arch is not None, low))
    rings = [[(x, y, z) for y, z in points] + [(x, y, -z) for y, z in points[::-1]] for x, _, points, _, _ in lines]
    for (a, la), (b, lb) in zip(zip(rings, lines), zip(rings[1:], lines[1:])):
        if a[0][0] - b[0][0] < 1e-4:
            continue
        for k in range(9):
            m.face([a[k], a[k + 1], b[k + 1], b[k]], color, 'shiny')
        x0, x1 = la[0], lb[0]
        inside = la[3] and lb[3]
        half = WELL if inside else .86
        m.face([(x0, la[4], -half), (x0, la[4], half), (x1, lb[4], half), (x1, lb[4], -half)][::-1], 'black')
        for z in (-.2, .2):                 # two stripes on hood and tail
            if x1 >= .5 or x0 <= -1.29:
                ya, yb = la[2][4][0] + .006, lb[2][4][0] + .006
                m.face([(x0, ya, z + .1), (x0, ya, z - .1), (x1, yb, z - .1), (x1, yb, z + .1)], stripe, 'shiny')
        if inside:                          # the wheel well: a dark round roof and the wall inside
            for s in (-1, 1):
                za, zb = s * (la[2][0][1] - .002), s * (lb[2][0][1] - .002)
                m.plate([(x0, la[1], za), (x1, lb[1], zb), (x1, lb[1], s * WELL), (x0, la[1], s * WELL)], 'black')
                m.plate([(x0, la[4], s * WELL), (x1, lb[4], s * WELL), (x1, lb[1], s * WELL), (x0, la[1], s * WELL)], 'black')
    for wheel in WHEELS:                    # front and back wall of the wheel wells, below the axle
        for x in (wheel + ARCH, wheel - ARCH):
            low, _, width = body_at(x)
            for s in (-1, 1):
                m.plate([(x, low, s * (width - .05)), (x, AXLE, s * (width - .035)), (x, AXLE, s * WELL), (x, low, s * WELL)], 'black')
    m.face(rings[0][::-1], 'black')
    m.face(rings[-1], 'black')


def car(color, stripe, number):
    m = Model()

    body(m, color, stripe)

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
            m.box((1.28 - k * .16, .69 + k * .018, s * .4), (.08, .03, .2), 'black')
    # sides: skirts, air intakes, mirrors, exhaust
    for s in (-1, 1):
        m.box((0, .14, s * .9), (1.66, .07, .14), 'black', bottom=True)
        m.box((-.68, .48, s * .925), (.3, .18, .07), 'black', taper=.8)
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
    m.number(number, (.05, .53, .918), (1, 0, 0), (0, 1, 0), .26, 'black', 'white')
    m.number(number, (.05, .53, -.918), (-1, 0, 0), (0, 1, 0), .26, 'black', 'white')
    m.number(number, (1.55, .683, 0), (0, 0, -1), (-.985, .17, 0), .34, 'black', 'white')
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
