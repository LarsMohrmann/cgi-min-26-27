# Builds the things that move beside the track; the game animates them (Scenery.cs):
#   blender --background --python-exit-code 1 --python Racing/Blender/props.py -- Racing/Assets
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Model

folder = os.path.abspath(sys.argv[sys.argv.index('--') + 1])


def save(model, name): model.export(os.path.join(folder, name + '.glb'))


# rotor of a wind turbine, turns around the x axis
m = Model()
m.ball((.3, 0, 0), .9, ['white', 'snow'])
for k in range(3):
    t = math.tau * k / 3
    def p(r, w, x): return (x, math.cos(t) * r - math.sin(t) * w, math.sin(t) * r + math.cos(t) * w)
    m.plate([p(.6, -.35, .3), p(4, -1, .15), p(17, -.15, .3), p(17, .15, .35), p(4, .35, .55), p(.6, .35, .5)], 'white')
    m.plate([p(15, -.33, .29), p(17, -.15, .31), p(17, .15, .36), p(15, .18, .37)], 'red')
save(m, 'rotor')

# Ferris wheel, turns around the z axis
m = Model()
R, n = 16, 14
for k in range(n):
    a, b = math.tau * k / n, math.tau * (k + 1) / n
    for z in (-1.3, 1.3):
        p, q = (math.cos(a) * R, math.sin(a) * R, z), (math.cos(b) * R, math.sin(b) * R, z)
        m.tube(p, q, .16, 'white', 4)
        m.tube((0, 0, z), p, .09, 'metal', 4)
        m.box((p[0], p[1] - .2, p[2] * 1.18), (.4, .4, .3), 'lamp', material='always', bottom=True)
    m.tube((math.cos(a) * R, math.sin(a) * R, -1.3), (math.cos(a) * R, math.sin(a) * R, 1.3), .08, 'metal', 4)
    m.ball((math.cos(a) * R, math.sin(a) * R, 0), 1.15, [['red', 'yellow', 'blue', 'orange', 'teal', 'pink', 'green'][k % 7]])
save(m, 'ferris')

# hot-air balloons
for index, colors in enumerate((('red', 'white'), ('yellow', 'blue'), ('purple', 'orange'))):
    m = Model()
    sides = 12
    profile = [(1.4, 0), (3.6, 3.2), (5.4, 6.4), (6, 9.5), (5.2, 12.6), (3, 15), (.01, 16)]
    for (r0, y0), (r1, y1) in zip(profile, profile[1:]):
        for k in range(sides):
            a, b = -math.tau * k / sides, -math.tau * (k + 1) / sides
            m.face([(math.cos(a) * r0, y0, math.sin(a) * r0), (math.cos(b) * r0, y0, math.sin(b) * r0),
                    (math.cos(b) * r1, y1, math.sin(b) * r1), (math.cos(a) * r1, y1, math.sin(a) * r1)], colors[k % 2])
    m.box((0, -4, 0), (1.9, 1.4, 1.9), 'wood', bottom=True, taper=1.1)
    m.box((0, -.9, 0), (.5, .6, .5), 'lamp', material='always', bottom=True)
    for x in (-.95, .95):
        for z in (-.95, .95):
            m.tube((x, -2.7, z), (x * 1.05, .3, z * 1.05), .04, 'trunk', 4)
    save(m, f'balloon{index}')

# seagull: body and one wing; the wing starts at the origin and points along +z
m = Model()
m.ball((0, 0, 0), .3, ['snow', 'white'], squash=.7)
m.cone((.28, -.1, 0), .12, .2, 'white', 5)
m.plate([(-.25, 0, -.06), (-.25, 0, .06), (-.7, .04, .16), (-.7, .04, -.16)], 'white')
m.plate([(.35, .02, -.05), (.35, .02, .05), (.56, -.02, 0)], 'orange')
save(m, 'gull')
m = Model()
m.plate([(.22, 0, 0), (-.18, 0, 0), (-.2, .1, .75), (.2, .1, .75)], 'white')
m.plate([(.2, .1, .75), (-.2, .1, .75), (-.25, .02, 1.45)], 'metal2')
save(m, 'gull_wing')

# train: three wagons along the x axis
m = Model()
for k in (-1, 0, 1):
    x = k * 14.4
    m.box((x, .3, 0), (13.8, 3.1, 2.9), 'white', 'metal', bottom=True, taper=.97)
    for z in (-1, 1):
        m.box((x, 1.7, z * 1.42), (12.6, 1.0, .1), 'windowlit', material='glow', bottom=True)
        m.box((x, .8, z * 1.46), (13.8, .4, .08), 'red', bottom=True)
for s in (-1, 1):
    m.box((s * 21.4, 1.3, 0), (.2, 1.4, 2.2), 'glass', material='shiny', bottom=True)
    m.box((s * 21.4, .6, 0), (.25, .3, 1.8), 'headlight', material='always', bottom=True)
save(m, 'train')

# clouds
for index in range(3):
    rng = random.Random(index + 3)
    m = Model()
    for k in range(6 + index * 2):
        x = rng.uniform(-22, 22)
        m.ball((x, rng.uniform(-1, 4), rng.uniform(-8, 8)), (1 - abs(x) / 40) * rng.uniform(8, 13), ['snow', 'white', 'snow'], rng, squash=.55)
    save(m, f'cloud{index}')
