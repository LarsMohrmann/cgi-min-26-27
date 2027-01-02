# Lets a long skirt fall over the legs of somebody who sits down: a small simulation of cloth (position based dynamics).
# The skirt is a net of points. In every step the points fall a little, then the threads between them get their length back, and
# whatever is inside of a leg, the seat or the ground is pushed out again. Meters, y is up, the person looks along +z.
import numpy as np

STEPS, ROUNDS = 260, 24
SEAT, SEAT_FRONT = 0.50, 0.20       # height of the bench; how far it reaches in front of the hips
GROUND = 0.03
# The legs are capsules: from one bone to the next, with the radius at both ends
LEGS = [("thigh_{}", "calf_{}", 0.088, 0.066), ("calf_{}", "foot_{}", 0.064, 0.05), ("foot_{}", "ball_{}", 0.055, 0.05)]


def weld(positions):
    """Points at the same place are one point"""
    _, first, number = np.unique(np.round(positions, 5), axis=0, return_index=True, return_inverse=True)
    return first, number.reshape(-1)


def push_out(points, a, b, radius_a, radius_b):
    """out of a capsule"""
    way = b - a
    t = np.clip((points - a) @ way / (way @ way), 0, 1)[:, None]
    outside = points - (a + way * t)
    distance = np.linalg.norm(outside, axis=1, keepdims=True) + 1e-9
    return points + outside / distance * np.maximum(radius_a + (radius_b - radius_a) * t - distance, 0)


def drape(rest, triangles, fixed, body, seat_front=SEAT_FRONT, thick=1):
    """rest: the skirt while she stands. fixed: which points hang at the belt. body(t): where these points are, and all bones by their names;
    t = 0: stands, 1: sits. thick: of the legs, with wide trousers more than 1. Returns the skirt while she sits"""
    first, number = weld(rest)
    start, faces = rest[first], number[triangles]
    edges = np.unique(np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=1), axis=0)
    edges = edges[edges[:, 0] != edges[:, 1]]
    a, b = edges.T
    length = np.linalg.norm(start[a] - start[b], axis=1)
    share = np.bincount(np.r_[a, b], minlength=len(start))[:, None]
    hangs = fixed[first]
    # no point gets further away from the belt than the cloth is long
    belt = np.flatnonzero(hangs)
    distance = np.linalg.norm(start[:, None] - start[None, belt], axis=2)
    nearest, reach = belt[distance.argmin(axis=1)], distance.min(axis=1) * 1.03
    now, before = start.copy(), start.copy()
    for step in range(STEPS):
        t = min(step / (STEPS * 0.55), 1)
        t = t * t * (3 - 2 * t)
        places, bones = body(t)
        target = places[first]
        now, before = now + (now - before) * 0.94 + np.array([0, -0.0011, 0]), now
        front = seat_front - 1.0 * (1 - t)      # the bench comes from behind
        for _ in range(ROUNDS):
            way = now[b] - now[a]
            size = np.linalg.norm(way, axis=1)
            move = way * ((size - length) / (size + 1e-9) * 0.5)[:, None]
            move[size < length] *= 0.35         # cloth folds more easily than it stretches
            total = np.stack([np.bincount(a, move[:, k], len(now)) - np.bincount(b, move[:, k], len(now)) for k in range(3)], axis=1)
            now = now + total / share * 1.6
            way = now - now[nearest]
            size = np.linalg.norm(way, axis=1)
            now = now - way * (np.maximum(size - reach, 0) / (size + 1e-9))[:, None]
            for side in "lr":
                for start_bone, end_bone, radius_a, radius_b in LEGS:
                    now = push_out(now, bones[start_bone.format(side)], bones[end_bone.format(side)], radius_a * thick, radius_b * thick)
            now = push_out(now, bones["thigh_l"], bones["thigh_r"], 0.105, 0.105)
            now = push_out(now, bones["thigh_l"] * 0.75 + bones["thigh_r"] * 0.25 + (0, 0.05, -0.02), bones["thigh_l"] * 0.25 + bones["thigh_r"] * 0.75 + (0, 0.05, -0.02), 0.105, 0.105)
            # the bench: a point in it goes to its top or to its front, whatever is closer
            above, ahead = SEAT + 0.006 - now[:, 1], front - now[:, 2]
            inside = (above > 0) & (ahead > 0)
            up = inside & (above < ahead)
            now[up, 1] += above[up]
            now[inside & ~up, 2] += ahead[inside & ~up]
            now[:, 1] = np.maximum(now[:, 1], GROUND)
            now[hangs] = target[hangs]
        # cloth does not slide well
        before = before + (now - before) * 0.15
    return now[number]


def smooth_normals(positions, triangles, old):
    """old: only to know which side is outside"""
    first, number = weld(old)
    faces = number[triangles]
    a, b, c = (positions[triangles[:, k]] for k in range(3))
    normal = np.cross(b - a, c - a)
    total = np.stack([np.bincount(faces.reshape(-1), np.repeat(normal[:, k], 3), len(first)) for k in range(3)], axis=1)
    return (total / (np.linalg.norm(total, axis=1, keepdims=True) + 1e-12))[number]


def lie_on(ribbon, skirt, draped):
    """The end of the belt hangs in front of the skirt: it follows the line in the middle of it"""
    middle = ribbon[:, 0].mean()
    heights = np.linspace(ribbon[:, 1].min() - 0.03, ribbon[:, 1].max(), 24)
    lines = []
    for places in (skirt, draped):
        near = [np.exp(-((skirt[:, 1] - h) / 0.018) ** 2 - ((skirt[:, 0] - middle) / 0.03) ** 2) * (skirt[:, 2] > 0) + 1e-12 for h in heights]
        lines.append(np.array([(places * w[:, None]).sum(axis=0) / w.sum() for w in near]))
    standing, sitting = lines
    along = np.gradient(sitting, axis=0)
    outside = np.stack([along[:, 0] * 0, along[:, 2], -along[:, 1]], axis=1)       # upwards on the lap, to the front below the knees
    outside *= np.sign(outside[len(outside) // 2, 1])
    outside /= np.linalg.norm(outside, axis=1, keepdims=True)
    def at(line): return np.stack([np.interp(ribbon[:, 1], heights, line[:, k]) for k in range(3)], axis=1)
    # the ribbon is flat: only its thickness counts
    row = np.round(ribbon[:, 1] / 0.02)
    back = np.array([ribbon[row == r, 2].min() for r in row])
    return at(sitting) + np.array([1.0, 0, 0]) * (ribbon[:, :1] - middle) + at(outside) * (ribbon[:, 2:] - back[:, None] + 0.006)


def bend_edges(faces):
    """Pairs of points on both sides of an edge: they keep the cloth from being folded too sharply"""
    sides = np.concatenate([faces[:, [0, 1, 2]], faces[:, [1, 2, 0]], faces[:, [2, 0, 1]]])
    sides[:, :2].sort(axis=1)
    sides = sides[np.lexsort((sides[:, 1], sides[:, 0]))]
    same = (sides[1:, :2] == sides[:-1, :2]).all(axis=1)
    return np.stack([sides[1:][same, 2], sides[:-1][same, 2]], axis=1)


def behind_the_arms(points, arms):
    """The cloak is open in front: from the elbow to the hand it stays at the outer side of the arm. arms: side (1 or -1), elbow, wrist, outer x of the hand"""
    points = points.copy()
    for side, elbow, wrist, outer in arms:
        ahead = np.clip((points[:, 2] - elbow[2]) / (wrist[2] - elbow[2]), 0, 1)
        low = np.clip((elbow[1] + 0.25 - points[:, 1]) / 0.20, 0, 1)
        mine = points[:, 0] * side > 0
        points[mine, 0] = side * np.maximum(points[mine, 0] * side, (outer * ahead * low)[mine])
    return points


def hang(rest, triangles, start, fixed, body, normals, seat_front, arms, steps=170):
    """A cloak falls over somebody who sits already. rest: its shape without any force, start: where the simulation begins, fixed: at the neck.
    body, normals: the points of everything below it, arms: see behind_the_arms"""
    first, number = weld(rest)
    faces = number[triangles]
    faces = faces[(faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 2] != faces[:, 0])]
    threads = np.unique(np.sort(np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]]), axis=1), axis=0)
    bends = bend_edges(faces)
    a, b = np.concatenate([threads, bends]).T
    stiff = np.r_[np.ones(len(threads)), np.full(len(bends), 0.12)]
    flat, now = rest[first], start[first].copy()
    length = np.linalg.norm(flat[a] - flat[b], axis=1)
    share = np.bincount(np.r_[a, b], minlength=len(flat))[:, None]
    hold, target, before = fixed[first], now.copy(), now.copy()
    for step in range(steps):
        now, before = now + (now - before) * 0.92 + np.array([0, -0.0010, 0]), now
        now = behind_the_arms(now, arms)
        if step % 3 == 0: nearest = np.concatenate([((part[:, None] - body[None]) ** 2).sum(axis=2).argmin(axis=1) for part in np.array_split(now, 24)])
        for _ in range(14):
            way = now[b] - now[a]
            size = np.linalg.norm(way, axis=1)
            move = way * ((size - length) / (size + 1e-9) * 0.5 * stiff)[:, None]
            move[size < length] *= 0.35
            now = now + np.stack([np.bincount(a, move[:, k], len(now)) - np.bincount(b, move[:, k], len(now)) for k in range(3)], axis=1) / share * 1.6
            above = ((now - body[nearest]) * normals[nearest]).sum(axis=1)
            now = now + normals[nearest] * np.clip(0.014 - above, 0, 0.03)[:, None]
            on_seat = (now[:, 2] < seat_front) & (now[:, 1] > SEAT - 0.12)
            now[on_seat, 1] = np.maximum(now[on_seat, 1], SEAT + 0.012)
            now[:, 1] = np.maximum(now[:, 1], GROUND)
            now[hold] = target[hold]
        before = before + (now - before) * 0.2
    return now[number]
