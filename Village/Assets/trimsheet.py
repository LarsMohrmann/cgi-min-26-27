# Draws the trim sheet of the village: python trimsheet.py   (needs numpy and pillow)
#   trimsheet_color.png     color
#   trimsheet_surface.png   red, green = normal, blue = roughness
#   paving_color.png, paving_surface.png     the same for the stones of the market square, 4 x 4 meters that fit together on all sides;
#                           the alpha of the surface is a random number for every stone, 0 = gap
# A trim sheet holds all materials of a village in one image, as horizontal stripes. Here 1024 pixels are 4 meters.
# Every stripe continues at its left and right end and also from its upper to its lower edge, so it can cover large walls.
# The heights of the stripes have to be the same as in Trim.cs.
import os
import numpy as np
from PIL import Image

WIDTH = 1024
rng = np.random.default_rng(7)


def noise(height, cell_x, cell_y):
    """smooth random values 0..1 that continue at all edges; cells in pixels"""
    nx, ny = max(WIDTH // cell_x, 1), max(height // cell_y, 1)
    grid = rng.random((ny, nx))
    y, x = np.mgrid[0:height, 0:WIDTH]
    x, y = x * nx / WIDTH, y * ny / height
    ix, iy = x.astype(int), y.astype(int)
    fx, fy = x - ix, y - iy
    fx, fy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    a, b = grid[iy, ix], grid[iy, (ix + 1) % nx]
    c, d = grid[(iy + 1) % ny, ix], grid[(iy + 1) % ny, (ix + 1) % nx]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def layers(height, *cells):
    """large patches and smaller ones, each half as strong; -1..1"""
    parts = [noise(height, cx, cy) * 0.5 ** i for i, (cx, cy) in enumerate(cells)]
    return 2 * sum(parts) / sum(0.5 ** i for i in range(len(cells))) - 1


def colored(color, brightness):
    return np.array(color)[None, None, :] * brightness[..., None]


def blocks(height, rows, columns, gap, uneven, is_round=False):
    """stones or tiles in rows: distance to the edge in pixels, a random number and the position from top to bottom of each"""
    y, x = np.mgrid[0:height, 0:WIDTH].astype(float)
    row_height = height / rows
    row = (y // row_height).astype(int)
    inside_y = y - row * row_height
    edge, number = np.zeros((height, WIDTH)), np.zeros((height, WIDTH))
    for r in range(rows):
        size = WIDTH / columns
        borders = (np.arange(columns) + 0.5 * (r % 2) + uneven * rng.uniform(-0.5, 0.5, columns)) * size
        here = row == r
        # the border left of the pixel, across the end of the image
        px = x[here]
        all_borders = np.concatenate([borders - WIDTH, borders, borders + WIDTH])
        i = np.searchsorted(all_borders, px, side='right') - 1
        to_side = np.minimum(px - all_borders[i], all_borders[i + 1] - px)
        to_row = np.minimum(inside_y[here], row_height - inside_y[here])
        if is_round:        # like the top of a cobblestone
            a, b = np.clip(to_side / gap, 0, 1), np.clip(to_row / gap, 0, 1)
            edge[here] = gap * np.sqrt((1 - (1 - a) ** 2) * (1 - (1 - b) ** 2))
        else:
            edge[here] = np.minimum(to_side, to_row)
        number[here] = rng.random(columns)[i % columns]
    return np.clip(edge / gap, 0, 1), number, inside_y / row_height


# every stripe returns color, height of the surface (pixels) and roughness

def plaster(h):
    patches = layers(h, (256, 128), (64, 64), (16, 16))
    return colored((0.90, 0.86, 0.77), 0.93 + 0.09 * patches), 1.6 * layers(h, (32, 32), (8, 8)), np.full((h, WIDTH), 0.95)


def stone(h):
    edge, number, _ = blocks(h, 4, 9, 9, 0.5)
    face = 0.72 + 0.32 * number + 0.12 * layers(h, (32, 32), (8, 8))
    color = colored((0.60, 0.55, 0.50), face)
    color[..., 0] *= 1 + 0.10 * (np.modf(number * 7)[0] - 0.4)       # some are more red
    mortar = colored((0.50, 0.47, 0.42), 0.8 + 0.1 * layers(h, (16, 16)))
    edge = np.clip(edge * 1.5 + 0.25 * layers(h, (16, 16)), 0, 1)
    return mortar + (color - mortar) * edge[..., None], 9 * edge + 3 * layers(h, (32, 32), (8, 8)), 0.9 + 0 * edge


def tiles(h):
    # slabs of the red sandstone of the Weser hills; each lies on the next lower one
    edge, number, down = blocks(h, 3, 14, 3, 0.15)
    bright = (0.70 + 0.42 * number + 0.10 * layers(h, (64, 32), (16, 16))) * (0.72 + 0.28 * np.clip(down * 5, 0, 1))
    color = colored((0.56, 0.35, 0.28), bright)
    gray = colored((0.48, 0.45, 0.41), bright)
    color += (gray - color) * (np.modf(number * 5)[0] * 0.55)[..., None]
    return color * (0.55 + 0.45 * edge)[..., None], 7 * down + 3 * edge + layers(h, (16, 16)), 0.85 + 0 * edge


def thatch(h):
    straw = layers(h, (8, 128), (4, 64), (32, 32))
    _, _, down = blocks(h, 1, 8, 2, 0)
    color = colored((0.60, 0.50, 0.33), (0.80 + 0.28 * straw) * (0.75 + 0.25 * np.clip(down * 4, 0, 1)))
    return color, 4 * straw + 5 * down, np.full((h, WIDTH), 1.0)


def beam(h):
    grain = layers(h, (256, 4), (128, 2), (64, 8))
    return colored((0.27, 0.185, 0.125), 1 + 0.35 * grain), 3 * grain, np.full((h, WIDTH), 0.85)


def plank(h):
    # one board; every row of boards on a wall begins at another place of the stripe
    y = np.minimum(np.arange(h), np.arange(h)[::-1])[:, None] * np.ones(WIDTH)
    edge = np.clip(y / 4, 0, 1)
    grain = layers(h, (256, 8), (128, 4), (64, 2))
    return colored((0.45, 0.33, 0.22), (0.95 + 0.25 * grain) * (0.45 + 0.55 * edge)), 4 * edge + 2 * grain, np.full((h, WIDTH), 0.88)


def glass(h):
    # small panes in lead, standing on their corners
    y, x = np.mgrid[0:h, 0:WIDTH].astype(float)
    a, b = (x + y) / h * 2, (x - y) / h * 2
    lead = np.minimum(np.abs(a - np.round(a)), np.abs(b - np.round(b))) < 0.09
    number = np.modf(np.sin(np.floor(a) % 32 * 12.99 + np.floor(b) % 32 * 78.2) * 437.5)[0]
    color = colored((0.20, 0.27, 0.29), 1 + 0.35 * number)
    color[lead] = (0.11, 0.11, 0.11)
    return color, 2.0 * lead, np.where(lead, 0.7, 0.25)


def normals(up, tilt_right=0.0, tilt_top=0.0):
    """the slope of the surface: how the height changes to the right and to the top"""
    right = (np.roll(up, -1, 1) - np.roll(up, 1, 1)) / 2 + tilt_right
    top = (np.roll(up, 1, 0) - np.roll(up, -1, 0)) / 2 + tilt_top
    normal = np.stack([-right, -top, np.full_like(up, 2.5)], 2)
    return normal / np.linalg.norm(normal, axis=2, keepdims=True)


def save(name, image):
    folder = os.path.dirname(os.path.abspath(__file__))
    Image.fromarray((np.clip(image, 0, 1) * 255 + 0.5).astype(np.uint8)).save(os.path.join(folder, name + '.png'), optimize=True)


def surface(normal, rough):
    return np.stack([normal[..., 0] * 0.5 + 0.5, normal[..., 1] * 0.5 + 0.5, rough], 2)


colors, surfaces = [], []
for stripe, height in [(plaster, 256), (stone, 256), (tiles, 192), (thatch, 128), (beam, 64), (plank, 64), (glass, 64)]:
    color, up, rough = stripe(height)
    colors.append(color)
    surfaces.append(surface(normals(up), rough))
save('trimsheet_color', np.concatenate(colors))
save('trimsheet_surface', np.concatenate(surfaces))

# The market square: worn stones. Their tops are smooth and shine a little in the sun, every stone is tilted a little differently,
# the gaps are deep and dull.
edge, number, _ = blocks(WIDTH, 9, 9, 30, 0.45, is_round=True)
wear, fine = layers(WIDTH, (128, 128), (32, 32)), layers(WIDTH, (16, 16), (8, 8))
gap = np.clip((edge - 0.25) / 0.35, 0, 1)
color = colored((0.69, 0.60, 0.44), 0.78 + 0.26 * number + 0.05 * wear + 0.05 * fine)
sand = colored((0.44, 0.37, 0.27), 0.95 + 0.15 * fine)
tilt = [(np.modf(number * factor)[0] - 0.5) * 0.35 * gap for factor in (13, 29)]
save('paving_color', sand + (color - sand) * gap[..., None])
relief = surface(normals(15 * edge + 1.2 * wear + 0.6 * fine, *tilt), 0.95 - gap * (0.30 + 0.08 * wear))
save('paving_surface', np.concatenate([relief, ((0.15 + 0.85 * number) * gap)[..., None]], 2))
