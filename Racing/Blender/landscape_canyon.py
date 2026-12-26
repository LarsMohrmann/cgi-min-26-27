# The landscape of the track "Canyon": red table mountains, a deep river valley with two bridges, stone arches.
# w = everything that track.py has defined (w.model, w.rng, w.ground, w.side, ...)
import math

from lowpoly import add

CELL_SIZE = 13.0
AREA = -780, 780, -760, 620
BLEND = 27, 56
BORDER = 'dune', 'dune2'
VERGE_COLOR, FLAT = 'dune2', 0
WALLS = False
ROCK, ROCK_TOP = ['cliff', 'cliff2', 'cliff4'], ['dune', 'cliff3', 'dune2']
STRATA = ['cliff', 'cliff2', 'cliff3', 'cliff', 'cliff4', 'cliff3', 'cliff2']       # layers of the rock, from below
BED, WATER = 0.0, 5.0                   # height of the river


def river(x): return -198 + 14 * math.sin(x / 65)       # z of the river
def is_open(x, y, z): return abs(z - river(x)) < 50     # here the road is a bridge


def cut(x, z, y):
    """Cuts the valley of the river into the landscape"""
    t = max(0.0, min(1.0, (abs(z - river(x)) - 20) / 27))
    return min(y, BED + (max(y, BED) - BED) * t * t * (3 - 2 * t))


def height(w, x, z):
    n = w.noise(x, z, 115) + 0.45 * w.noise(x, z, 44)
    # two steps: flat below, a cliff, flat, a cliff, flat - table mountains
    wild = 17 - z * 0.05 + w.noise(x, z, 60) * 2.5 + 24 * w.blend(n, 0.02, 0.16) + 26 * w.blend(n, 0.42, 0.56)
    far = w.blend(math.hypot(x + 30, z + 50), 430, 600)
    return wild + far * (26 + 60 * w.blend(w.noise(x, z, 140), -0.1, 0.12))


def colors(w, x, y, z, flatness):
    if flatness > 0.86: return ['dune', 'dune2', 'dune', 'cliff3']
    return [STRATA[int(y / 6.5) % len(STRATA)]]


def water(w):
    step = 26
    for x in range(-780, 780, step):
        for k in range(-2, 2):
            a, b = river(x) + k * 17, river(x + step) + k * 17
            w.model.face([(x, WATER, a), (x, WATER, a + 17), (x + step, WATER, b + 17), (x + step, WATER, b)], w.rng.choice(['water', 'water2', 'water3']), 'water')


def arch(w, at):
    """A natural arch of rock over the road"""
    rng = w.rng
    i = w.index_at(at)
    reach = w.limit[i] + 2.5
    rows = []
    for k in (-3, -1, 1, 3):
        thin = 1 if abs(k) == 1 else 0.72
        inner, outer = [], []
        for n in range(9):
            a = math.pi * n / 8
            r = reach + (6 + 4 * abs(math.cos(a))) * thin
            p, q = w.side(i + k, -math.cos(a) * reach, math.sin(a) * 12.5 - 1.5), w.side(i + k, -math.cos(a) * r, math.sin(a) * (12.5 + 6.5 * thin) - 1.5)
            if n in (0, 8):
                p, q = add(p, (0, -7, 0)), add(q, (0, -7, 0))
            inner.append(p)
            outer.append(add(q, tuple(rng.uniform(-1.1, 1.1) for _ in range(3))))
        rows.append((inner, outer))
    for (a, oa), (b, ob) in zip(rows, rows[1:]):
        for n in range(8):
            w.model.face([a[n], b[n], b[n + 1], a[n + 1]], 'cliff4')
            color = STRATA[min(n, 7 - n) + 1]
            w.model.face([oa[n], ob[n + 1], ob[n]], color)
            w.model.face([oa[n], oa[n + 1], ob[n + 1]], color)
    for (a, o), flip in ((rows[0], -1), (rows[-1], 1)):
        for n in range(8):
            w.model.face([a[n], o[n], o[n + 1], a[n + 1]][::flip], STRATA[min(n, 7 - n) + 2])


def pillar(w, x, y, z, size):
    """A tower of rock, made by wind and weather: layers of different width, often with a wide hat"""
    rng = w.rng
    r, h = size * rng.uniform(1.3, 1.9), y - 2
    layers = rng.randrange(4, 7)
    for k in range(layers):
        thick = size * rng.uniform(1.2, 2.2)
        below = r
        r = size * (rng.uniform(0.75, 1.25) if k < layers - 1 else rng.uniform(1.2, 1.7))
        w.model.cone((x, h, z), below, thick, STRATA[k % 7], 7, top=r, turn=k * 0.4, top_color='cliff3', bottom=k > 0)
        h += thick
        r *= rng.uniform(0.8, 1.0)


def cactus(w, x, y, z, size):
    model, rng = w.model, w.rng
    model.cone((x, y - .5, z), .42 * size, 4.6 * size, 'cactus', 6, top=.32 * size)
    a = rng.uniform(0, 6)
    for s in (-1, 1):
        h, high = rng.uniform(1.3, 2.3) * size, rng.uniform(1.1, 1.8) * size
        dx, dz = math.cos(a) * s * 1.15 * size, math.sin(a) * s * 1.15 * size
        model.tube((x, y + h, z), (x + dx, y + h, z + dz), .22 * size, 'cactus', 5)
        model.cone((x + dx, y + h - .2 * size, z + dz), .25 * size, high, 'cactus', 5, top=.2 * size, bottom=True)


def build(w):
    rng, model, N = w.rng, w.model, w.N
    for at in w.track['arches']:
        arch(w, at)
        x, _, z = w.side(w.index_at(at), 0)
        w.occupied.append((x, z, 30))

    # ---- the bridges over the river: red steel, the pillars stand in the valley
    for i in sorted(w.viaduct):
        reach = w.limit[i] + 1
        nxt = (i + 1) % N
        model.face([w.side(i, -reach, -2.2), w.side(nxt, -w.limit[nxt] - 1, -2.2), w.side(nxt, w.limit[nxt] + 1, -2.2), w.side(i, reach, -2.2)], 'metal2')
        if i % 4 == 0:
            for s in (-1, 1):
                a, b = w.side(i, s * (reach - .3), 0), w.side(i + 4, s * (w.limit[(i + 4) % N] + .7), 0)
                up = (0, 4.6, 0)
                model.tube(a, add(a, up), .16, 'red', 5)
                model.tube(add(a, up), add(b, up), .16, 'red', 5)
                model.tube(*((a, add(b, up)) if i % 8 else (add(a, up), b)), .11, 'red', 4)
        if i % 14 == 0:
            for s in (-1, 1):
                x, y, z = w.side(i, s * (reach - 3), -2.2)
                foot = w.ground(x, z)[0] - 2
                if y - foot > 6:
                    model.box((x, foot, z), (3.4, y - foot, 3.4), 'cliff3', turn=w.turn_of(i), taper=.75)
            x, y, z = w.side(i, 0, -3.8)
            model.box((x, y, z), (2, 1.6, 2 * reach), 'concrete', turn=w.turn_of(i), bottom=True)

    # ---- a small town at the start straight, with a water tower
    houses = 0
    for _ in range(900):
        if houses == 16:
            break
        x, z = rng.uniform(-260, 230), rng.uniform(215, 290)
        y, distance = w.ground(x, z)
        if distance < 33 or not w.is_free(x, z, 8):
            continue
        width, deep, high = rng.uniform(8, 12), rng.uniform(7, 10), rng.uniform(4.5, 7.5)
        color = rng.choice(['wood', 'wall2', 'wall', 'brick', 'wall3'])
        model.box((x, y - 5, z), (width, high + 5, deep), color, 'wood')
        model.box((x, y, z - deep / 2 - .1), (width + .6, high + 1.6, .3), color)            # the front is higher than the house
        model.box((x, y + 2.9, z - deep / 2 - 1.3), (width, .2, 2.6), 'roof2', bottom=True)
        for k in (-1, 1):
            model.box((x + k * (width / 2 - .3), y - 3, z - deep / 2 - 2.4), (.2, 6, .2), 'trunk')
            model.box((x + k * width * .27, y + .9, z - deep / 2 - .3), (1.4, 1.4, .1), 'windowlit', material='glow')
        model.box((x, y, z - deep / 2 - .3), (1.3, 2.3, .1), 'trunk')
        houses += 1
    for x, z in ((120, 232), (-200, 226)):
        y, _ = w.ground(x, z)
        for a in (-2, 2):
            for b in (-2, 2):
                model.tube((x + a * 1.2, y - 1, z + b * 1.2), (x + a, y + 9, z + b), .2, 'trunk', 4)
        model.cone((x, y + 9, z), 3.6, 5, 'wood', 9, top=3.6, bottom=True)
        model.cone((x, y + 14, z), 4, 2.4, 'roof2', 9, bottom=True)
        w.occupied.append((x, z, 5))

    # ---- towers of rock, cactuses, boulders, dry bushes
    def scatter(count, near, far, radius, make):
        done = 0
        for _ in range(count * 6):
            if done == count:
                break
            x, _, z = w.side(rng.randrange(N), rng.choice((-1, 1)) * rng.uniform(near, far))
            y, distance = w.ground(x, z)
            slope = max(abs(w.ground(x + 4, z)[0] - y), abs(w.ground(x, z + 4)[0] - y))
            if distance > near - 1 and y > WATER + 1 and slope < 2.4 and w.is_free(x, z, radius):
                make(x, y, z)
                done += 1
        return done

    pillars = scatter(110, 32, 130, 6, lambda x, y, z: pillar(w, x, y, z, rng.uniform(1.3, 3.4)))
    cactuses = scatter(330, 27, 90, 2, lambda x, y, z: cactus(w, x, y, z, rng.uniform(.8, 1.5)))
    scatter(260, 27, 90, 2.5, lambda x, y, z: model.ball((x, y, z), rng.uniform(.7, 3), ['cliff', 'cliff2', 'cliff3'], rng, squash=.7))
    scatter(300, 26, 80, 1.2, lambda x, y, z: model.ball((x, y + .3, z), rng.uniform(.5, .9), ['leaf3', 'meadow', 'dune2'], rng, squash=.7))
    print(f'{houses} houses, {pillars} towers of rock, {cactuses} cactuses')
    return {}
