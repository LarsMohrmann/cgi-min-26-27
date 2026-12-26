# The landscape of the track "City": skyscrapers on both sides of the road, parks, an elevated railway and a harbor.
# w = everything that track.py has defined (w.model, w.rng, w.ground, w.side, ...)
import math

from landscape_coast import boat, water     # the same sea and the same boats; water is called by track.py
from lowpoly import add

CELL_SIZE = 15.0
AREA = -780, 780, -720, 330
BLEND = 30, 90
BORDER = 'pavement', 'pavement2'
VERGE_COLOR, FLAT = 'pavement', 5       # sidewalk behind the walls
WALLS = True
ROCK, ROCK_TOP = ['concrete', 'pavement2', 'concrete'], ['grass1', 'grass2', 'grass3']     # an underpass below a park
QUAY = 222                              # here the city ends and the sea begins
TRAIN_HEIGHT = 17.0

CRANE_COLORS = ['orange', 'blue']
FACADES = ['tower', 'tower2', 'tower3', 'wall', 'wall2', 'brick', 'concrete', 'wall3']


def is_open(x, y, z): return False
def cut(x, z, y): return y


def in_city(x, z): return -540 < x < 490 and -500 < z < QUAY


def height(w, x, z):
    hills = w.blend(max(abs(x + 25) - 520, -z - 480), 0, 260)
    wild = 5 + hills * (45 + w.noise(x, z, 110) * 45)
    return wild - (wild + 9) * w.blend(z, QUAY - 4, QUAY + 14)


def is_park(w, x, z): return w.noise(x, z, 85) > 0.38


def colors(w, x, y, z, flatness):
    if y < 1.5: return ['concrete', 'pavement2']
    if y > 80 or flatness < 0.7: return ['rock', 'rock3']
    if not in_city(x, z) or is_park(w, x, z): return ['grass1', 'grass2', 'grass3', 'meadow']
    return ['pavement', 'pavement2', 'pavement']


def building(w, x, y, z, width, depth, height, turn, detailed):
    """A house with flat roof. The front (+z before turning) looks to the street. detailed: single windows,
    otherwise only bands of windows, because it is far away."""
    rng, model = w.rng, w.model
    c, s = math.cos(turn), math.sin(turn)
    def place(a, b, e): return (x + a * c + e * s, y + b, z - a * s + e * c)

    color = rng.choice(FACADES[:3] if height > 45 else FACADES)
    glass = rng.choice(['window', 'window', 'glass', 'tower3' if color != 'tower3' else 'window'])
    parts = [(0, height, width, depth)]                         # from, to, width, depth
    if height > 42:                                             # tall houses get narrower
        step = height * rng.uniform(0.55, 0.75)
        parts = [(0, step, width, depth), (step, height, width * 0.72, depth * 0.72)]
    for low, high, wide, deep in parts:
        model.box(place(0, low - (6 if low == 0 else 0), 0), (wide, high - low + (6 if low == 0 else 0), deep), color, 'pavement2', turn=turn)
        first = low + (4.4 if low == 0 else 1)
        floor = 3.6 if detailed else 7.2
        for level in range(int((high - first - 0.6) / floor)):
            h0 = first + level * floor
            h1 = h0 + floor * (0.6 if detailed else 0.5)
            for wall in range(4):
                if detailed and wall == 2:                      # nobody sees the back
                    continue
                along, out = (wide, deep / 2) if wall % 2 == 0 else (deep, wide / 2)
                out += 0.04
                def corner(a, h):
                    return place(*[(a, h, out), (out, h, -a), (-a, h, -out), (-out, h, a)][wall])
                columns = max(1, int(along / 4)) if detailed else 1
                gap = 0.7 if detailed else 0.9
                for k in range(columns):
                    a0, a1 = -along / 2 + along * k / columns + gap, -along / 2 + along * (k + 1) / columns - gap
                    lit = rng.random() < (0.3 if detailed else 0.22)
                    model.face([corner(a0, h0), corner(a1, h0), corner(a1, h1), corner(a0, h1)],
                               'windowlit' if lit else glass, 'windows' if lit else 'shiny')
    top, wide, deep = parts[-1][1], parts[-1][2], parts[-1][3]
    if detailed:                                                # shops with awnings
        front = depth / 2
        shop = rng.choice(['red', 'teal', 'yellow', 'blue', 'orange', 'pink', 'green'])
        model.face([place(-width / 2 + .6, 0.2, front + .05), place(width / 2 - .6, 0.2, front + .05), place(width / 2 - .6, 3.1, front + .05), place(-width / 2 + .6, 3.1, front + .05)], 'windowlit', 'windows')
        model.plate([place(-width / 2 + .3, 3.0, front + 1.7), place(width / 2 - .3, 3.0, front + 1.7), place(width / 2 - .3, 3.9, front), place(-width / 2 + .3, 3.9, front)], shop)
    # things on the roof
    kind = rng.random()
    if kind < 0.35:
        model.box(place(rng.uniform(-.2, .2) * wide, top, rng.uniform(-.2, .2) * deep), (wide * .3, 2.4, deep * .3), 'metal', turn=turn)
    elif kind < 0.5:
        q = place(wide * .2, top, 0)
        model.cone(add(q, (0, 1.6, 0)), 1.8, 3, 'wood', 7, top=1.8, bottom=True)
        model.cone(add(q, (0, 4.6, 0)), 2, 1.3, 'brick', 7)
        for a, b in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
            model.box(add(q, (a, 0, b)), (.25, 1.7, .25), 'metal2')
    elif height > 45:
        model.cone(place(0, top, 0), 0.5, 13, 'metal', 5, top=0.12)
        model.box(place(0, top + 13, 0), (.7, .7, .7), 'red', material='glow', bottom=True)
    if detailed and rng.random() < 0.4:                         # neon sign at the front, across the street
        neon = rng.choice(['pink', 'cyan', 'yellow', 'red', 'orange', 'green'])
        a = rng.choice((-1, 1)) * (width / 2 - 1.2)
        high = min(9, height - 7)
        model.box(place(a, 5, depth / 2 + 1.1), (.35, high, 1.9), 'black', turn=turn, bottom=True)
        for k in range(int(high // 1.8)):
            for face in (-1, 1):
                model.box(place(a + face * .2, 5.5 + k * 1.8, depth / 2 + 1.1), (.08, 1.1, 1.2), neon, turn=turn, material='glow', bottom=True)
    if height > 24 and detailed and rng.random() < 0.3:         # billboard on the roof
        a, b = rng.choice([('blue', 'yellow'), ('red', 'white'), ('teal', 'white'), ('purple', 'cyan'), ('black', 'pink')])
        model.box(place(0, top + 1.2, deep / 2 - .6), (wide * .8, 5, .4), a, turn=turn, bottom=True)
        for k in (-1, 0, 1):
            e, m = deep / 2 - .36, k * wide * .22
            model.face([place(m + math.cos(math.tau * j / 8) * 1.5, top + 3.7 + math.sin(math.tau * j / 8) * 1.5, e) for j in range(8)], b, 'glow')


def build(w):
    rng, model, N = w.rng, w.model, w.N

    # ---- elevated railway straight through the city, above the race track
    (x0, z0), (x1, z1) = w.track['train']
    length = math.hypot(x1 - x0, z1 - z0)
    dx, dz = (x1 - x0) / length, (z1 - z0) / length
    turn = -math.atan2(dz, dx)
    pieces = int(length // 12)
    for k in range(pieces):
        a = (k + .5) * 12
        x, z = x0 + dx * a, z0 + dz * a
        w.occupied.append((x, z, 7))
        model.box((x, TRAIN_HEIGHT - 1.4, z), (12, 1.1, 5), 'tower2', 'pavement2', turn=turn, bottom=True)
        for s in (-1, 1):
            model.box((x - dz * s * 2.4, TRAIN_HEIGHT - 0.3, z + dx * s * 2.4), (12, 0.9, .2), 'teal', turn=turn, bottom=True)
        y, distance = w.ground(x, z)
        if distance > 17 and k % 2 == 0:
            model.box((x, y - 2, z), (1.6, TRAIN_HEIGHT - y + 0.8, 2.6), 'concrete', turn=turn)
    for x, z in ((x0, z0), (x1, z1)):                           # stations at both ends, here the train waits unseen
        model.box((x, -2, z), (64, TRAIN_HEIGHT + 9, 16), 'brick', 'pavement2', turn=turn)
        for k in range(9):
            for s in (-1, 1):
                a, b = (k - 4) * 6.4, 8.06 * s
                model.box((x + dx * a - dz * b, 8, z + dz * a + dx * b), (3, 12, .2), 'windowlit', turn=turn, material='windows')
        w.occupied.append((x, z, 36))

    # ---- harbor: Ferris wheel, containers, cranes, boats
    ferris = None
    for _ in range(3000):
        x, z = rng.uniform(300, 380), rng.uniform(120, 200)
        y, distance = w.ground(x, z)
        if distance > 40 and w.is_free(x, z, 18):
            for s in (-1, 1):
                for a in (-7, 7):
                    model.tube((x + a, y - 1, z + s * 3.2), (x, y + 19, z + s * 1.6), 0.35, 'metal')
            model.tube((x, y + 19, z - 2.4), (x, y + 19, z + 2.4), 0.5, 'metal2', 8)
            ferris = [round(v, 2) for v in (x, y + 19, z)]
            break
    for row in range(26):
        x = -330 + row * 7.5
        z = QUAY - 11
        y, distance = w.ground(x, z)
        if distance < 24 or not w.is_free(x, z, 3.5):
            continue
        for level in range(rng.randrange(1, 4)):
            model.box((x, y + 0.4 + level * 2.6, z), (6.4, 2.6, 2.5), rng.choice(['red', 'blue', 'orange', 'teal', 'green', 'yellow', 'brick']), turn=rng.uniform(-.03, .03))
    for k, x in enumerate((-290, -215, -150)):
        color = CRANE_COLORS[k % 2]
        for a in (-5, 5):
            for b in (-4, 4):
                model.box((x + a, -8, QUAY + 14 + b), (.9, 30, .9), color)
        model.box((x, 21, QUAY + 14), (11.5, 1.6, 9.5), color, bottom=True)
        model.box((x, 22.6, QUAY + 26), (2, 1.6, 52), color, bottom=True)
        model.tube((x, 36, QUAY + 14), (x, 24, QUAY + 48), .25, color, 4)
        model.box((x, 22.6, QUAY + 14), (1.6, 14, 1.6), color)
        model.box((x, 18.5, QUAY + 34), (3, 2.4, 3), 'white', bottom=True)
    for x, z, color in ((60, 290, 'red'), (170, 340, 'white'), (-80, 380, 'yellow'), (300, 310, 'teal'), (-30, 460, 'orange')):
        boat(w, x, z, color)

    # ---- houses along the track: their fronts look to the road
    count = 0
    for s in (-1, 1):
        i = 0
        while i < N:
            width, depth = rng.uniform(15, 25), rng.uniform(13, 19)
            x, _, z = w.side(i, s * (w.limit[i] + 8.5 + depth / 2))
            turn = w.turn_of(i) + (math.pi if s > 0 else 0)
            c, q = math.cos(turn), math.sin(turn)
            edge = [(x + a * c + e * q, z - a * q + e * c) for a in (-width / 2, 0, width / 2) for e in (-depth / 2, depth / 2)]
            is_far = all(w.nearest(*p)[0] > w.limit[w.nearest(*p)[1]] + 6 for p in edge)
            if not is_far or z > QUAY - 14 or i in w.tunnel or not w.is_free(x, z, width * 0.52):
                i += 3
                continue
            center = max(0, 1 - math.hypot(x - 60, z + 150) / 330)           # the skyscrapers are in the north
            y, _ = w.ground(x, z)
            building(w, x, max(y, w.line[i][1] - 0.3), z, width, depth, rng.uniform(13, 27) + center * rng.uniform(5, 55), turn, True)
            count += 1
            i += int((width + 3) / 2)

    # ---- all other blocks on a grid, simpler because they are further away
    for a in range(-15, 15):
        for b in range(-14, 6):
            x, z = a * 34 - 8, b * 34 + 6
            if not in_city(x, z + 14) or is_park(w, x, z):
                continue
            y, distance = w.ground(x, z)
            if distance < 42 or not w.is_free(x, z, 15):
                continue
            center = max(0, 1 - math.hypot(x - 60, z + 150) / 380)
            building(w, x, y, z, rng.uniform(17, 24), rng.uniform(17, 24), rng.uniform(12, 32) + center * rng.uniform(5, 85), rng.choice((0, math.pi / 2)), False)
            count += 1

    # ---- trees along the sidewalks and in the parks
    trees = 0
    for i in range(0, N, 7):
        for s in (-1, 1):
            x, y, z = w.side(i, s * (w.limit[i] + 3.2))
            if i in w.tunnel or z > QUAY - 6 or any(math.hypot(x - a, z - b) < r + 0.3 for a, b, r in w.occupied if r > 20 or r == 9) or i % 21 == 14:
                continue
            w.tree(x, y, z, rng.uniform(.55, .7), 'leaf')
            trees += 1
    for _ in range(5000):
        if trees > 750:
            break
        x, z = rng.uniform(-700, 650), rng.uniform(-650, QUAY - 12)
        if in_city(x, z) and not is_park(w, x, z):
            continue
        y, distance = w.ground(x, z)
        if distance > 29 and y > 2 and w.is_free(x, z, 3.2):
            w.tree(x, y, z, rng.uniform(.8, 1.4), 'pine' if y > 25 else 'leaf')
            trees += 1
    print(f'{count} houses, {trees} trees')
    return {'ferris': ferris, 'train': [[x0, TRAIN_HEIGHT, z0], [x1, TRAIN_HEIGHT, z1]]}
