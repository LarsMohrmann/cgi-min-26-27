# The landscape of the track "Coast": hills and mountains in the north, the sea in the south, a village, a lighthouse.
# w = everything that track.py has defined (w.model, w.rng, w.ground, w.side, ...)
import math

from lowpoly import add

CELL_SIZE = 15.0
AREA = -780, 780, -720, 330         # x and z from, to
BLEND = 27, 95                      # from this to this distance the height changes from the one of the road to the one of the landscape
BORDER = 'grass1', 'grass2'         # beside the road
VERGE_COLOR, FLAT = 'grass3', 0     # behind the guard rail; FLAT = meters until the ground goes down
WALLS = False                       # guard rail instead of concrete walls
ROCK, ROCK_TOP = ['rock', 'rock2', 'rock3'], ['grass1', 'grass3', 'rock']      # of the tunnel
SEA = 0.0


def is_open(x, y, z): return False      # no valley that needs a bridge
def cut(x, z, y): return y


def height(w, x, z):
    wild = 10 - z * 0.075 + w.noise(x, z, 120) * 14 + w.noise(x, z, 45) * 5
    wild += w.blend(-z, 300, 620) * (90 + w.noise(x, z, 90) * 60)               # mountains
    wild += w.blend(abs(x), 420, 700) * (30 + w.noise(x, z, 100) * 30) * w.blend(-z, -150, 100)
    wild = wild * (1 - w.blend(z, 190, 260)) - 9 * w.blend(z, 190, 260)         # sea
    return wild


def colors(w, x, y, z, flatness):
    if y < 2.2: return ['sand', 'sand2']
    if y > 105: return ['snow']
    if flatness < 0.72 or y > 80: return ['rock', 'rock2', 'rock3']
    return ['grass1', 'grass2', 'grass3', 'grass4', 'meadow'] if y < 45 else ['grass3', 'grass3', 'grass1', 'rock3']


def water(w):
    """The sea, in large flat pieces with slightly different blue"""
    step = 60
    for x in range(-1500, 1500, step):
        for z in range(150, 1700, step):
            w.model.face([(x, SEA, z), (x, SEA, z + step), (x + step, SEA, z + step)], w.rng.choice(['water', 'water2', 'water3']), 'water')
            w.model.face([(x, SEA, z), (x + step, SEA, z + step), (x + step, SEA, z)], w.rng.choice(['water', 'water2', 'water3']), 'water')


def boat(w, x, z, color):
    w.model.box((x, -0.3, z), (7, 1.4, 2.4), 'white', 'wood')
    w.model.box((x, 1.1, z), (0.15, 9, 0.15), 'wood')
    for face in (1, -1):
        sail = [(x - 0.3, 2, z), (x - 3.4, 2, z), (x - 0.3, 9.6, z)]
        jib = [(x + 0.3, 2, z), (x + 0.3, 8.6, z), (x + 3.2, 2, z)]
        w.model.face(sail[::face], color)
        w.model.face(jib[::face], 'white')


def build(w):
    # things that move are models of their own; here only their fixed parts and their places
    turbines = []
    for _ in range(3000):
        if len(turbines) == 6: break
        x, z = w.rng.uniform(-260, 420), w.rng.uniform(-330, 60)
        y, distance = w.ground(x, z)
        if 55 < distance < 170 and 18 < y < 75 and w.is_free(x, z, 26):
            w.model.cone((x, y - 2, z), 1.5, 36, 'white', 8, top=0.7)
            w.model.box((x, y + 33.4, z), (4, 1.6, 1.6), 'snow', bottom=True)
            turbines.append([round(v, 2) for v in (x + 2.2, y + 34.2, z)])
    ferris = None
    for _ in range(3000):
        x, z = w.rng.uniform(-450, -360), w.rng.uniform(110, 215)
        y, distance = w.ground(x, z)
        if distance > 48 and y > 2.3 and w.is_free(x, z, 14):
            for s in (-1, 1):
                for a in (-7, 7):
                    w.model.tube((x + a, y - 1, z + s * 3.2), (x, y + 19, z + s * 1.6), 0.35, 'metal')
            w.model.tube((x, y + 19, z - 2.4), (x, y + 19, z + 2.4), 0.5, 'metal2', 8)
            ferris = [round(v, 2) for v in (x, y + 19, z)]
            break

    # a village by the sea
    for _ in range(400):
        if len([1 for o in w.occupied if o[2] == 9]) >= 22:
            break
        x, z = w.rng.uniform(-470, -345), w.rng.uniform(40, 205)
        y, distance = w.ground(x, z)
        if distance < 34 or y < 2.4 or not w.is_free(x, z, 9):
            continue
        t, wide, d, h = w.rng.uniform(-0.4, 0.4), w.rng.uniform(7, 11), w.rng.uniform(6, 9), w.rng.uniform(4, 8)
        wall = w.rng.choice(['wall', 'wall2', 'wall3', 'white'])
        w.model.box((x, y - 2, z), (wide, h + 2, d), wall, turn=t)
        c, s = math.cos(t), math.sin(t)

        def place(a, b, e): return (x + a * c + e * s, y + b, z - a * s + e * c)
        e = [place(-wide / 2 - .5, h, d / 2 + .5), place(wide / 2 + .5, h, d / 2 + .5), place(wide / 2 + .5, h, -d / 2 - .5), place(-wide / 2 - .5, h, -d / 2 - .5)]
        ridge = [place(-wide / 2 - .5, h + 2.6, 0), place(wide / 2 + .5, h + 2.6, 0)]
        roof = w.rng.choice(['roof', 'roof2'])
        w.model.face([e[0], e[1], ridge[1], ridge[0]], roof)
        w.model.face([e[2], e[3], ridge[0], ridge[1]], roof)
        w.model.face([e[1], e[2], ridge[1]], wall)
        w.model.face([e[3], e[0], ridge[0]], wall)
        for floor in range(int(h // 3)):
            for k in (-1, 0, 1):
                for front in (-1, 1):
                    q = place(k * wide * 0.29, 1.1 + floor * 2.9, front * (d / 2 + 0.02))
                    w.model.box(q, (1.1, 1.3, 0.12), 'window', turn=t)

    # lighthouse on a rock in the sea
    rock = (215, -2, 262)
    w.model.ball(rock, 17, ['rock', 'rock2', 'rock3'], w.rng, squash=0.5)
    for k in range(5):
        r = 4 - k * 0.45
        w.model.cone((rock[0], 4 + k * 5, rock[2]), r, 5, 'red' if k % 2 else 'white', 8, top=r - 0.45)
    w.model.cone((rock[0], 29, rock[2]), 2.6, 0.5, 'metal2', 8, top=2.6, bottom=True)
    w.model.cone((rock[0], 29.5, rock[2]), 1.4, 2.4, 'lamp', 8, top=1.4, material='glow')
    w.model.cone((rock[0], 31.9, rock[2]), 2.1, 2, 'roof2', 8, bottom=True)

    for x, z, color in ((-150, 330, 'red'), (40, 390, 'yellow'), (330, 300, 'blue'), (-320, 420, 'white'), (120, 480, 'orange')):
        boat(w, x, z, color)

    count = 0
    for _ in range(9000):
        if count >= 1300:
            break
        if w.rng.random() < 0.55:         # most trees near the track, where they are seen
            x, _, z = w.side(w.rng.randrange(w.N), w.rng.choice((-1, 1)) * w.rng.uniform(29, 90))
        else:
            x, z = w.rng.uniform(-600, 600), w.rng.uniform(-600, 215)
        y, distance = w.ground(x, z)
        if distance < 28 or y < 2.4 or y > 85 or w.noise(x, z, 70) < -0.35 or not w.is_free(x, z, 3.2):
            continue
        kind = 'palm' if y < 7 and z > 90 else 'pine' if w.rng.random() < w.blend(y, 8, 40) * 0.8 + 0.15 else 'leaf'
        w.tree(x, y, z, w.rng.uniform(0.8, 1.5), kind)
        count += 1
    for _ in range(160):
        x, _, z = w.side(w.rng.randrange(w.N), w.rng.choice((-1, 1)) * w.rng.uniform(29, 80))
        y, distance = w.ground(x, z)
        if distance > 28 and y > -1 and w.is_free(x, z, 2.5):
            w.model.ball((x, y, z), w.rng.uniform(0.8, 2.6), ['rock', 'rock2', 'rock3'], w.rng, squash=0.7)
    print(f'{count} trees')
    return {'turbines': turbines, 'ferris': ferris}
