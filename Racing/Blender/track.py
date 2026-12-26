# Builds a race track with its landscape from a *.track.json file:
#   blender --background --python-exit-code 1 --python Racing/Blender/track.py -- Racing/Assets/coast.track.json
# Result: coast.glb (everything that is drawn) and coast.points.json (the center line and the lamps, for the
# game). Both come from the same calculation, so the car drives exactly on the road that is drawn.
import json
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lowpoly import Model, add

SPACING = 2.0           # distance between two points of the center line in meters
KERB = 1.2              # width of the red and white stones in the curves
GRASS = 7.5             # width of the grass between the road and the guard rail
VERGE = 10.0            # behind the guard rail the grass strip goes on, down below the surface of the landscape
SEA = 0.0

path = sys.argv[sys.argv.index('--') + 1]
track = json.load(open(path))
rng = random.Random(track['seed'])
model = Model()


# ----- center line ----------------------------------------------------------------------------------------

def spline(p, t):
    """Catmull-Rom: a smooth closed curve through all points (x, height, z, width of the road)"""
    i = int(t)
    f = t - i
    a, b, c, d = (p[(i + k) % len(p)] for k in (-1, 0, 1, 2))
    return tuple(0.5 * (2 * b[k] + (c[k] - a[k]) * f + (2 * a[k] - 5 * b[k] + 4 * c[k] - d[k]) * f * f
                        + (3 * b[k] - a[k] - 3 * c[k] + d[k]) * f ** 3) for k in range(4))


def center_line(points):
    """Points on the curve with the same distance to each other"""
    fine = [spline(points, i / 200) for i in range(len(points) * 200)]
    fine.append(fine[0])
    lengths = [0.0]
    for a, b in zip(fine, fine[1:]):
        lengths.append(lengths[-1] + math.dist(a[:3], b[:3]))
    count = round(lengths[-1] / SPACING)
    result, k = [], 0
    for i in range(count):
        wanted = lengths[-1] * i / count
        while lengths[k + 1] < wanted:
            k += 1
        f = (wanted - lengths[k]) / (lengths[k + 1] - lengths[k])
        result.append(tuple(a + (b - a) * f for a, b in zip(fine[k], fine[k + 1])))
    return result, lengths[-1]


line, length = center_line(track['points'])
N = len(line)
half = [p[3] / 2 for p in line]             # half width of the road at every point
limit = [h + GRASS for h in half]           # here stands the guard rail
line = [p[:3] for p in line]


def direction(i, reach=2):
    a, b = line[(i - reach) % N], line[(i + reach) % N]
    d = math.hypot(b[0] - a[0], b[2] - a[2])
    return (b[0] - a[0]) / d, (b[2] - a[2]) / d


def smooth(values, reach):
    return [sum(values[(i + k) % N] for k in range(-reach, reach + 1)) / (2 * reach + 1) for i in range(N)]


curvature = []          # 1 / radius, positive = curve to the right
for i in range(N):
    a, b = direction(i - 3), direction(i + 3)
    curvature.append(math.asin(max(-1, min(1, a[0] * b[1] - a[1] * b[0]))) / (6 * SPACING))
curvature = smooth(curvature, 4)
# the road leans into the curve, at most about 6 degrees
bank = smooth([max(-0.1, min(0.1, c * 6)) for c in curvature], 12)
curve = [max(abs(curvature[(i + k) % N]) for k in range(-6, 7)) > 1 / 95 for i in range(N)]
# the tunnel: about 70 meters around the point that is given in the track file
tunnel_at = min(range(N), key=lambda i: math.dist((line[i][0], line[i][2]), track['tunnel']))
tunnel = {(tunnel_at + k) % N for k in range(-17, 18)}
print(f'{length:.0f} m, smallest radius {1 / max(map(abs, curvature)):.0f} m')


def side(i, offset, height=0.0):
    """A point beside the center line; offset is positive to the right in the direction of travel."""
    i %= N
    dx, dz = direction(i)
    x, y, z = line[i]
    return x - dz * offset, y - offset * bank[i] + height, z + dx * offset


# ----- road, kerbs, grass strips, barrier -----------------------------------------------------------------

def strip(i, a, b, color, ha=0.0, hb=0.0):
    """A piece of the ground from point i to the next one, between two lines a and b along the road. A line is
    (part of the half width of the road, additional meters): (1, 0) = right edge, (-1, -7.5) = left guard rail."""
    def corner(k, edge, height): return side(k, edge[0] * half[k % N] + edge[1], height)
    if a[0] * half[i] + a[1] > b[0] * half[i] + b[1]:       # from left to right
        a, b, ha, hb = b, a, hb, ha
    model.face([corner(i, a, ha), corner(i, b, hb), corner(i + 1, b, hb), corner(i + 1, a, ha)], color)


for i in range(N):
    band = i // 6 % 2                   # changing colors make the speed visible
    asphalt = 'asphalt2' if band else 'asphalt'
    grass = 'grass2' if band else 'grass1'
    if i in tunnel:
        asphalt = grass = 'asphalt3'
    if i < 2:                           # start line
        for k in range(12):
            strip(i, (-1 + k / 6, 0), (-1 + (k + 1) / 6, 0), 'white' if (k + i) % 2 else 'black')
    else:
        strip(i, (-1, 0.55), (1, -0.55), asphalt)
        for s in (-1, 1):
            strip(i, (s, -s * 0.55), (s, -s * 0.3), 'white')
            strip(i, (s, -s * 0.3), (s, 0), asphalt)
    for s in (-1, 1):
        inner = 0
        if curve[i]:
            color = 'red' if i // 1 % 2 else 'white'
            strip(i, (s, 0), (s, s * KERB), color, 0.0, 0.07)
            inner = KERB
        strip(i, (s, s * inner), (s, s * (GRASS + 1)), grass)
        strip(i, (s, s * (GRASS + 1)), (s, s * (GRASS + VERGE)), 'rock2' if i in tunnel else 'grass3', 0.0, -4.0)

        # guard rail along the whole track, white and red in the curves
        if i % 2 == 0:
            rail = ('red' if i // 2 % 2 else 'white') if curve[i] else 'metal'
            o, o2 = s * limit[i], s * limit[(i + 2) % N]
            lo, hi, lo2, hi2 = (side(i, o, 0.35), side(i, o, 0.85), side(i + 2, o2, 0.35), side(i + 2, o2, 0.85))
            front, back = [lo, lo2, hi2, hi], [lo2, lo, hi, hi2]
            model.face(front if s > 0 else back, rail)
            model.face(back if s > 0 else front, 'metal2')
            if i % 4 == 0:
                model.box(side(i, o + s * 0.12, -0.1), (0.15, 0.95, 0.15), 'metal2')


# ----- landscape ------------------------------------------------------------------------------------------

class Nearest:
    """Finds the closest point of the center line quickly, with a grid"""
    def __init__(self, size=40.0):
        self.size, self.cells = size, {}
        for i, p in enumerate(line):
            self.cells.setdefault((int(p[0] // size), int(p[2] // size)), []).append(i)

    def __call__(self, x, z, reach=3):
        cx, cz = int(x // self.size), int(z // self.size)
        best = (1e9, 0)
        for a in range(cx - reach, cx + reach + 1):
            for b in range(cz - reach, cz + reach + 1):
                for i in self.cells.get((a, b), ()):
                    best = min(best, (math.hypot(line[i][0] - x, line[i][2] - z), i))
        return best             # distance, index


nearest = Nearest()
lattice = {}


def noise(x, z, size):
    """Smooth random hills, -1 to 1"""
    x, z = x / size, z / size
    ix, iz = math.floor(x), math.floor(z)
    fx, fz = x - ix, z - iz
    fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz)

    def value(a, b):
        return lattice.setdefault((a, b, size), rng.uniform(-1, 1))
    top = value(ix, iz) * (1 - fx) + value(ix + 1, iz) * fx
    low = value(ix, iz + 1) * (1 - fx) + value(ix + 1, iz + 1) * fx
    return top * (1 - fz) + low * fz


def blend(x, a, b):
    t = max(0.0, min(1.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def ground(x, z):
    """Height of the landscape: hills, mountains in the north, the sea in the south"""
    wild = 10 - z * 0.075 + noise(x, z, 120) * 14 + noise(x, z, 45) * 5
    wild += blend(-z, 300, 620) * (90 + noise(x, z, 90) * 60)               # mountains
    wild += blend(abs(x), 420, 700) * (30 + noise(x, z, 100) * 30) * blend(-z, -150, 100)
    wild = wild * (1 - blend(z, 190, 260)) - 9 * blend(z, 190, 260)         # sea
    distance, i = nearest(x, z)
    # beside the road the landscape is a little lower than the grass strip, which covers it
    near = line[i][1] - 1.6 if distance < 1e8 else wild
    return near + (wild - near) * blend(distance, 27, 95), distance


CELL_SIZE = 15.0
X0, X1, Z0, Z1 = -780, 780, -720, 330
columns, rows = int((X1 - X0) / CELL_SIZE), int((Z1 - Z0) / CELL_SIZE)
corners = {}
for a in range(columns + 1):
    for b in range(rows + 1):
        x = X0 + a * CELL_SIZE + rng.uniform(-4, 4)
        z = Z0 + b * CELL_SIZE + rng.uniform(-4, 4)
        y, distance = ground(x, z)
        corners[a, b] = (x, y + (rng.uniform(-0.8, 0.8) if distance > 40 else 0), z)


def ground_color(p, q, r):
    y = (p[1] + q[1] + r[1]) / 3
    u, v = [q[k] - p[k] for k in range(3)], [r[k] - p[k] for k in range(3)]
    n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
    steep = abs(n[1]) / math.sqrt(sum(k * k for k in n))
    if y < 2.2: return rng.choice(['sand', 'sand2'])
    if y > 105: return 'snow'
    if steep < 0.72 or y > 80: return rng.choice(['rock', 'rock2', 'rock3'])
    return rng.choice(['grass1', 'grass2', 'grass3', 'grass4', 'meadow'] if y < 45 else ['grass3', 'grass3', 'grass1', 'rock3'])


for a in range(columns):
    for b in range(rows):
        p, q, r, s = corners[a, b], corners[a, b + 1], corners[a + 1, b + 1], corners[a + 1, b]
        for triangle in (((p, q, r), (p, r, s)) if (a + b) % 2 else ((p, q, s), (q, r, s))):
            if max(c[1] for c in triangle) > SEA - 4:
                model.face(list(triangle), ground_color(*triangle))

# the sea, in large flat pieces with slightly different blue
step = 60
for x in range(-1500, 1500, step):
    for z in range(150, 1700, step):
        model.face([(x, SEA, z), (x, SEA, z + step), (x + step, SEA, z + step)], rng.choice(['water', 'water2', 'water3']), 'water')
        model.face([(x, SEA, z), (x + step, SEA, z + step), (x + step, SEA, z)], rng.choice(['water', 'water2', 'water3']), 'water')


# ----- things beside the track ----------------------------------------------------------------------------

occupied = []


def is_free(x, z, radius):
    if any(math.hypot(x - a, z - b) < radius + r for a, b, r in occupied):
        return False
    occupied.append((x, z, radius))
    return True


def turn_of(i):
    """Rotation so that the x axis of an object points along the track"""
    dx, dz = direction(i)
    return -math.atan2(dz, dx)


def beside(i, offset, along=0.0):
    """A point beside the track on the surface of the landscape or the grass strip"""
    dx, dz = direction(i)
    x, y, z = side(i, offset)
    return x + dx * along, y, z + dz * along


# start arch
for s in (-1, 1):
    model.box(side(1, s * (half[1] + 2.2), -0.3), (1, 7.8, 1), 'metal2', turn=turn_of(1))
x, y, z = side(1, 0, 6.2)
model.box((x, y, z), (1.4, 1.7, 2 * half[1] + 5.4), 'blue', turn=turn_of(1), bottom=True)
for k in range(18):
    dx, dz = direction(1)
    for face in (-1, 1):
        p = side(1, (k - 8.5) * 1.0, 6.45)
        q = (p[0] + dx * 0.72 * face, p[1], p[2] + dz * 0.72 * face)
        model.box(q, (0.06, 1.2, 0.9), 'white' if k % 2 else 'yellow', turn=turn_of(1))

# grandstands on the side away from the sea
# The people are in two models of their own, which the game moves up and down in turns.
people = Model(), Model()
crowd = ['red', 'blue', 'yellow', 'white', 'orange', 'green', 'purple', 'teal', 'pink']
for stand in (-14, 8, 30):
    i = stand % N
    t = turn_of(i)
    for level in range(8):
        center = beside(i, -(limit[i] + 4 + level * 1.3))
        model.box(add(center, (0, -2, 0)), (34, 3.2 + level * 0.75, 1.3), 'concrete', turn=t)
        for seat in range(30):
            if rng.random() < 0.8:
                p = beside(i, -(limit[i] + 4 + level * 1.3), (seat - 14.5) * 1.1)
                fan = people[(seat + level) % 2]
                fan.box(add(p, (0, 1.15 + level * 0.75, 0)), (0.5, 0.6, 0.36), rng.choice(crowd), turn=t)
                fan.box(add(p, (0, 1.75 + level * 0.75, 0)), (0.24, 0.26, 0.24), rng.choice(['wall2', 'wall3', 'trunk']), rng.choice(['black', 'trunk', 'yellow', 'red']), turn=t)
    for k in (-16, -5.3, 5.3, 16):
        model.box(add(beside(i, -(limit[i] + 14.6), k), (0, -2, 0)), (0.4, 14.4, 0.4), 'metal2', turn=t)
    model.box(add(beside(i, -(limit[i] + 9.6)), (0, 12.2, 0)), (36, 0.35, 11.5), 'roof', 'white', turn=t, bottom=True)
    p = beside(i, -(limit[i] + 9))
    occupied.append((p[0], p[2], 21))

# signs with arrows on the outside of the sharp curves
i = 0
while i < N:
    if abs(curvature[i]) > 1 / 60:
        s = -1 if curvature[i] > 0 else 1           # outside of the curve
        p = side(i, s * (limit[i] + 1.6))
        dx, dz = direction(i)
        t = turn_of(i)
        for k in (-1.2, 1.2):
            model.box((p[0] + dx * k, p[1] - 1, p[2] + dz * k), (0.18, 2.4, 0.18), 'metal2', turn=t)
        model.box((p[0], p[1] + 1.3, p[2]), (3.4, 1.6, 0.15), 'red', turn=t, bottom=True)
        # the arrow: two slanted stripes on the side of the track, pointing in the direction of travel
        nx, nz = dz * s, -dx * s                    # towards the road
        for shift in (-0.9, 0.3):
            def corner(along, height):
                return (p[0] + dx * (shift + along) + nx * 0.1, p[1] + 2.1 + height, p[2] + dz * (shift + along) + nz * 0.1)
            upper = [corner(0, 0.6), corner(0.45, 0.6), corner(0.95, 0), corner(0.5, 0)]
            lower = [corner(0.5, 0), corner(0.95, 0), corner(0.45, -0.6), corner(0, -0.6)]
            for stripe in (upper, lower):
                model.face(stripe if s < 0 else stripe[::-1], 'white')
        i += 7
    else:
        i += 1

# street lamps, alternating left and right; the game puts a point light at every lamp
lamps = []
for k, i in enumerate(range(10, N, 21)):
    if any((i + d) % N in tunnel for d in range(-4, 5)):
        continue
    s = -1 if k % 2 else 1
    foot = side(i, s * (limit[i] + 1))
    dx, dz = direction(i)
    nx, nz = dz * s, -dx * s                        # towards the road
    model.cone(add(foot, (0, -0.5, 0)), 0.16, 8, 'metal2', 5, top=0.1)
    arm = [(foot[0] + nx * r, foot[1] + 7.4, foot[2] + nz * r) for r in (0, 6)]
    model.box(((arm[0][0] + arm[1][0]) / 2, arm[0][1], (arm[0][2] + arm[1][2]) / 2), (0.12, 0.12, 6), 'metal2', turn=turn_of(i), bottom=True)
    head = (arm[1][0], arm[1][1] - 0.12, arm[1][2])
    model.box(head, (0.8, 0.2, 1.1), 'metal2', turn=turn_of(i))
    model.box((head[0], head[1] - 0.1, head[2]), (0.65, 0.1, 0.95), 'lamp', turn=turn_of(i), material='glow', bottom=True)
    lamps.append([round(v, 2) for v in (head[0], head[1] - 0.5, head[2])])

# ----- tunnel through a rock --------------------------------------------------------------------------------
tunnel_lamps = []
shell = {}
for k in range(-17, 19):
    i = (tunnel_at + k) % N
    w = limit[i] + 0.8
    end = 1 - 0.35 * blend(abs(k), 12, 18)          # the rock gets lower towards the ends
    inner = [(-w, -0.6), (-w, 4.6), (-w * .68, 8), (0, 9.4), (w * .68, 8), (w, 4.6), (w, -0.6)]
    outer = [(-w - 13, -7), (-w - 7, 6.5 * end), (-w * .6, 15.5 * end), (0, 18 * end), (w * .6, 15.5 * end), (w + 7, 6.5 * end), (w + 13, -7)]
    shell[k] = ([side(i, *p) for p in inner],
                [add(side(i, *p), (rng.uniform(-1, 1), rng.uniform(-.8, .8) if 0 < n < 6 else 0, rng.uniform(-1, 1))) for n, p in enumerate(outer)])
for k in range(-17, 18):
    (a, oa), (b, ob) = shell[k], shell[k + 1]
    for n in range(6):
        model.face([a[n], b[n], b[n + 1], a[n + 1]], 'black' if n in (0, 5) else 'asphalt3')
        color = rng.choice(['rock', 'rock2', 'rock3']) if n in (0, 1, 4, 5) else rng.choice(['grass1', 'grass3', 'rock'])
        model.face([oa[n], ob[n + 1], ob[n]], color)
        model.face([oa[n], oa[n + 1], ob[n + 1]], color)
for k, flip in ((-17, -1), (18, 1)):                # the portals: concrete around the opening, then rock
    a, o = shell[k]
    rim = [tuple(p[c] + (q[c] - p[c]) * 0.16 for c in range(3)) for p, q in zip(a, o)]
    for n in range(6):
        model.face([a[n], rim[n], rim[n + 1], a[n + 1]][::flip], 'concrete')
        model.face([rim[n], o[n], o[n + 1], rim[n + 1]][::flip], 'rock2' if n % 2 else 'rock')
for k in range(-15, 17, 6):
    i = (tunnel_at + k) % N
    for s in (-1, 1):
        p = side(i, s * 4.4, 8.3)
        model.box(p, (2.2, 0.12, 0.5), 'headlight', turn=turn_of(i), material='always', bottom=True)
    tunnel_lamps.append([round(v, 2) for v in side(i, 0, 7.4)])


# ----- footbridge, pit building, advertising, stacks of tires ---------------------------------------------------
bridge = min(range(N), key=lambda i: math.dist((line[i][0], line[i][2]), track['bridge']))
t, reach = turn_of(bridge), limit[bridge] + 3
for s in (-1, 1):
    model.box(side(bridge, s * reach, -4), (3.6, 13.6, 3), 'wall', 'concrete', turn=t)
    model.box(side(bridge, s * reach, 9.6), (4.2, 0.4, 3.6), 'roof2', turn=t, bottom=True)
    for h in (1.5, 5):
        model.box(side(bridge, s * (reach - 1.52), h), (1.4, 1.8, 0.1), 'window', turn=t)
model.box(side(bridge, 0, 6.8), (3, 0.5, 2 * reach), 'concrete', turn=t, bottom=True)
dx, dz = direction(bridge)
for face in (-1, 1):
    p = side(bridge, 0, 7.3)
    model.box((p[0] + dx * 1.45 * face, p[1], p[2] + dz * 1.45 * face), (0.12, 1.5, 2 * reach - 3), 'orange', 'white', turn=t, bottom=True)
    for k in range(-5, 6):                      # white triangles
        o = side(bridge, k * 2.1, 7.45)
        q = [(o[0] + dx * 1.54 * face - dz * a, o[1] + h, o[2] + dz * 1.54 * face + dx * a) for a, h in ((-.7, 0), (.7, 0), (0, 1.15))]
        model.plate(q, 'white')

for part in range(9):                           # pit building on the side of the sea
    i = (-16 + part * 4) % N
    t = turn_of(i)
    def pit(across, height, along=0.0): return add(beside(i, limit[i] + across, along), (0, height, 0))
    model.box(pit(8, -4), (8.1, 8.2, 8), 'white', 'concrete', turn=t)
    model.box(pit(3.95, 0.05), (5.6, 3.2, 0.12), 'black', turn=t)
    model.box(pit(3.9, 3.3), (8.1, 0.7, 0.2), crowd[part], turn=t)
    model.box(pit(9, 4.2), (8.1, 2.7, 5), 'window', turn=t)
    model.box(pit(8.6, 6.9), (8.4, 0.35, 7.6), 'white', turn=t, bottom=True)
    pole = pit(5.4, 7.2)
    model.tube(pole, add(pole, (0, 3.4, 0)), 0.05, 'metal', 5)
    a = turn_of(i) + 0.5
    model.plate([add(pole, (0, 3.3, 0)), add(pole, (0, 2.2, 0)), add(pole, (1.9 * math.cos(a), 2.6, -1.9 * math.sin(a)))], crowd[(part + 3) % 9])
    occupied.append((pit(8, 0)[0], pit(8, 0)[2], 9))
i = 22
tower = beside(i, limit[i] + 8)
model.box(add(tower, (0, -4, 0)), (5, 16, 5), 'white', turn=turn_of(i))
model.box(add(tower, (0, 12, 0)), (7, 2.6, 7), 'window', turn=turn_of(i), bottom=True, taper=1.12)
model.box(add(tower, (0, 14.6, 0)), (8.4, 0.5, 8.4), 'red', turn=turn_of(i), bottom=True)

i = 40
while i < N - 30:                               # advertising boards at the guard rail
    if not curve[i] and i not in tunnel:
        s = rng.choice((-1, 1))
        a, b = rng.choice([('blue', 'white'), ('yellow', 'black'), ('white', 'red'), ('teal', 'white'), ('orange', 'black'), ('purple', 'yellow'), ('black', 'orange')])
        t, (dx, dz) = turn_of(i), direction(i)
        nx, nz = dz * s, -dx * s
        for board in range(rng.choice((1, 2, 3))):
            c = side(i + board * 3, s * (limit[(i + board * 3) % N] + 0.45), 0.95)
            model.box(c, (5.6, 1.15, 0.12), a, turn=t, bottom=True)
            motif = rng.randrange(3)
            for k in range(5):
                def q(along, h): return (c[0] + dx * ((k - 2) * 1.05 + along) + nx * .075, c[1] + h, c[2] + dz * ((k - 2) * 1.05 + along) + nz * .075)
                if motif == 0: shape = [q(-.4, .2), q(0, .2), q(.4, .95), q(0, .95)]
                elif motif == 1: shape = [q(-.36, .25), q(.36, .25), q(0, .92)]
                else: shape = [q(math.cos(math.tau * j / 8) * .36, .575 + math.sin(math.tau * j / 8) * .36) for j in range(8)]
                model.plate(shape, b)
        i += 24
    i += 6
for i in range(N):                              # tires on the outside of the sharp curves
    if abs(curvature[i]) > 1 / 55 and i not in tunnel:
        s = -1 if curvature[i] > 0 else 1
        for level in range(3):
            model.cone(side(i, s * (limit[i] - 0.55), level * 0.32), 0.5, 0.31, 'white' if (i // 2 + level) % 2 else 'red', 7, top=0.5, turn=i)

# things that move are models of their own; here only their fixed parts and their places
turbines = []
for _ in range(3000):
    if len(turbines) == 6: break
    x, z = rng.uniform(-260, 420), rng.uniform(-330, 60)
    y, distance = ground(x, z)
    if 55 < distance < 170 and 18 < y < 75 and is_free(x, z, 26):
        model.cone((x, y - 2, z), 1.5, 36, 'white', 8, top=0.7)
        model.box((x, y + 33.4, z), (4, 1.6, 1.6), 'snow', bottom=True)
        turbines.append([round(v, 2) for v in (x + 2.2, y + 34.2, z)])
ferris = None
for _ in range(3000):
    x, z = rng.uniform(-450, -360), rng.uniform(110, 215)
    y, distance = ground(x, z)
    if distance > 48 and y > 2.3 and is_free(x, z, 14):
        for s in (-1, 1):
            for a in (-7, 7):
                model.tube((x + a, y - 1, z + s * 3.2), (x, y + 19, z + s * 1.6), 0.35, 'metal')
        model.tube((x, y + 19, z - 2.4), (x, y + 19, z + 2.4), 0.5, 'metal2', 8)
        ferris = [round(v, 2) for v in (x, y + 19, z)]
        break


# a village by the sea
for _ in range(400):
    if len([1 for o in occupied if o[2] == 9]) >= 22:
        break
    x, z = rng.uniform(-470, -345), rng.uniform(40, 205)
    y, distance = ground(x, z)
    if distance < 34 or y < 2.4 or not is_free(x, z, 9):
        continue
    t, w, d, h = rng.uniform(-0.4, 0.4), rng.uniform(7, 11), rng.uniform(6, 9), rng.uniform(4, 8)
    wall = rng.choice(['wall', 'wall2', 'wall3', 'white'])
    model.box((x, y - 2, z), (w, h + 2, d), wall, turn=t)
    c, s = math.cos(t), math.sin(t)

    def place(a, b, e): return (x + a * c + e * s, y + b, z - a * s + e * c)
    e = [place(-w / 2 - .5, h, d / 2 + .5), place(w / 2 + .5, h, d / 2 + .5), place(w / 2 + .5, h, -d / 2 - .5), place(-w / 2 - .5, h, -d / 2 - .5)]
    ridge = [place(-w / 2 - .5, h + 2.6, 0), place(w / 2 + .5, h + 2.6, 0)]
    roof = rng.choice(['roof', 'roof2'])
    model.face([e[0], e[1], ridge[1], ridge[0]], roof)
    model.face([e[2], e[3], ridge[0], ridge[1]], roof)
    model.face([e[1], e[2], ridge[1]], wall)
    model.face([e[3], e[0], ridge[0]], wall)
    for floor in range(int(h // 3)):
        for k in (-1, 0, 1):
            for front in (-1, 1):
                q = place(k * w * 0.29, 1.1 + floor * 2.9, front * (d / 2 + 0.02))
                model.box(q, (1.1, 1.3, 0.12), 'window', turn=t)

# lighthouse on a rock in the sea
rock = (215, -2, 262)
model.ball(rock, 17, ['rock', 'rock2', 'rock3'], rng, squash=0.5)
for k in range(5):
    r = 4 - k * 0.45
    model.cone((rock[0], 4 + k * 5, rock[2]), r, 5, 'red' if k % 2 else 'white', 8, top=r - 0.45)
model.cone((rock[0], 29, rock[2]), 2.6, 0.5, 'metal2', 8, top=2.6, bottom=True)
model.cone((rock[0], 29.5, rock[2]), 1.4, 2.4, 'lamp', 8, top=1.4, material='glow')
model.cone((rock[0], 31.9, rock[2]), 2.1, 2, 'roof2', 8, bottom=True)

# sailing boats
for x, z, color in ((-150, 330, 'red'), (40, 390, 'yellow'), (330, 300, 'blue'), (-320, 420, 'white'), (120, 480, 'orange')):
    model.box((x, -0.3, z), (7, 1.4, 2.4), 'white', 'wood')
    model.box((x, 1.1, z), (0.15, 9, 0.15), 'wood')
    for face in (1, -1):
        sail = [(x - 0.3, 2, z), (x - 3.4, 2, z), (x - 0.3, 9.6, z)]
        jib = [(x + 0.3, 2, z), (x + 0.3, 8.6, z), (x + 3.2, 2, z)]
        model.face(sail[::face], color)
        model.face(jib[::face], 'white')


def tree(x, y, z, size, kind):
    if kind == 'pine':
        model.cone((x, y - 0.6, z), 0.3 * size, 2.2 * size, 'trunk', 5, top=0.2 * size)
        for level in range(3):
            model.cone((x, y + (1.3 + level * 1.7) * size, z), (2.3 - level * 0.6) * size, 2.7 * size,
                       rng.choice(['pine', 'pine2', 'pine3']), 6, turn=rng.random() * 6, bottom=level == 0)
    elif kind == 'leaf':
        model.cone((x, y - 0.6, z), 0.35 * size, 3 * size, 'trunk', 5, top=0.22 * size)
        colors = ['leaf3', 'orange'] if rng.random() < 0.08 else ['leaf', 'leaf2', 'leaf']
        model.ball((x, y + 3.9 * size, z), 2.3 * size, colors, rng)
    else:
        lean = rng.uniform(-0.8, 0.8)
        model.box((x, y - 0.6, z), (0.45, 3.6, 0.45), 'trunk')
        top = (x + lean, y + 6.4, z)
        base = [(x - .2, y + 3, z + .2), (x + .2, y + 3, z + .2), (x + .2, y + 3, z - .2), (x - .2, y + 3, z - .2)]
        model.prism(base, [add(p, (lean, 3.4, 0)) for p in base], 'trunk')
        for k in range(7):
            w = math.tau * k / 7 + lean
            cx, cz = math.cos(w), math.sin(w)
            middle, end = add(top, (cx * 1.7, 0.6, cz * 1.7)), add(top, (cx * 3.4, -1, cz * 3.4))
            left, right = add(middle, (-cz * 0.55, -0.1, cx * 0.55)), add(middle, (cz * 0.55, -0.1, -cx * 0.55))
            for triangle in ([top, left, right], [left, end, right]):
                model.face(triangle, 'palm')
                model.face(triangle[::-1], 'pine2')


count = 0
for _ in range(9000):
    if count >= 1300:
        break
    if rng.random() < 0.55:         # most trees near the track, where they are seen
        x, _, z = side(rng.randrange(N), rng.choice((-1, 1)) * rng.uniform(29, 90))
    else:
        x, z = rng.uniform(-600, 600), rng.uniform(-600, 215)
    y, distance = ground(x, z)
    if distance < 28 or y < 2.4 or y > 85 or noise(x, z, 70) < -0.35 or not is_free(x, z, 3.2):
        continue
    kind = 'palm' if y < 7 and z > 90 else 'pine' if rng.random() < blend(y, 8, 40) * 0.8 + 0.15 else 'leaf'
    tree(x, y, z, rng.uniform(0.8, 1.5), kind)
    count += 1
for _ in range(160):
    x, _, z = side(rng.randrange(N), rng.choice((-1, 1)) * rng.uniform(29, 80))
    y, distance = ground(x, z)
    if distance > 28 and y > -1 and is_free(x, z, 2.5):
        model.ball((x, y, z), rng.uniform(0.8, 2.6), ['rock', 'rock2', 'rock3'], rng, squash=0.7)

base = path.replace('.track.json', '')
model.export(os.path.abspath(base + '.glb'))
for k in (0, 1):
    people[k].export(os.path.abspath(f'{base}_crowd{k}.glb'))
with open(base + '.points.json', 'w') as file:
    json.dump({
        'comment': 'Generated by Racing/Blender/track.py, do not edit. points: x, y, z, bank (sideways slope), half width of the road.',
        'name': track['name'], 'length': round(length, 3), 'kerbWidth': KERB, 'grassWidth': GRASS,
        'points': [[round(v, 3) for v in (*line[i], bank[i], half[i])] for i in range(N)],
        'curveKerbs': [i for i in range(N) if curve[i]],
        'tunnel': sorted(tunnel), 'lamps': lamps, 'tunnelLamps': tunnel_lamps, 'turbines': turbines, 'ferris': ferris}, file)
print(f'{N} points, {len(lamps)} lamps, {count} trees')
