# Paints simple skies as HDR panoramas (.hdr): they are drawn in the background and light the scene.
#   blender --background --python-exit-code 1 --python Racing/Blender/sky.py -- Racing/Assets
import os
import sys

import numpy as np

folder = sys.argv[sys.argv.index('--') + 1]
W, H = 1024, 512


def linear(color):
    return np.array([(int(color[i:i + 2], 16) / 255) ** 2.2 for i in (1, 3, 5)])


def write(name, zenith, middle, horizon, ground, brightness, sun, sun_color, glow, stars=0):
    v, u = np.mgrid[0:H, 0:W]
    elevation = np.pi / 2 - (v + 0.5) / H * np.pi
    azimuth = (u + 0.5) / W * 2 * np.pi - np.pi
    up = np.sin(elevation)
    direction = np.stack([np.cos(elevation) * np.sin(azimuth), up, -np.cos(elevation) * np.cos(azimuth)], -1)

    def mix(a, b, t): return a + (b - a) * np.clip(t, 0, 1)[..., None]
    sky = mix(linear(horizon), linear(middle), up / 0.28)
    sky = mix(sky, linear(zenith), (up - 0.2) / 0.8)
    sky = np.where((up < 0)[..., None], mix(linear(horizon), linear(ground), -up / 0.15), sky) * brightness

    s = np.array(sun) / np.linalg.norm(sun)
    cosine = np.clip(direction @ s, 0, 1)
    color = linear(sun_color)
    sky = sky + color * (cosine ** 6 * glow * 0.4 + cosine ** 60 * glow)[..., None]
    sky = sky + color * (np.clip((cosine - 0.9993) / 0.0003, 0, 1) * 30)[..., None]

    if stars:       # single pixels of different brightness, not directly above the horizon
        rng = np.random.default_rng(4)
        x, y = rng.integers(0, W, stars), rng.integers(0, int(H * 0.46), stars)
        # near the zenith the rows of the panorama are shorter: fewer stars there
        keep = rng.random(stars) < np.cos(elevation[y, x])
        sky[y[keep], x[keep]] += rng.uniform(0.08, 0.7, (keep.sum(), 1)) ** 2 * np.array([0.9, 0.95, 1.0])

    # RGBE: three mantissas and a common exponent per pixel
    peak = sky.max(-1)
    mantissa, exponent = np.frexp(peak)
    rgbe = np.zeros((H, W, 4), np.uint8)
    rgbe[..., :3] = np.clip(sky * (mantissa * 256 / np.maximum(peak, 1e-9))[..., None], 0, 255)
    rgbe[..., 3] = exponent + 128
    with open(os.path.join(folder, name), 'wb') as file:
        file.write(f'#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {H} +X {W}\n'.encode())
        file.write(rgbe.tobytes())


write('sky_day.hdr', '#1f6fd0', '#5fb2ee', '#cfeaf7', '#8fae7c', 1.0, (0.55, 0.62, 0.55), '#fff2d8', 0.35)
write('sky_dusk.hdr', '#1b2356', '#6a4a86', '#ff9a62', '#4a3b52', 0.42, (0.75, 0.16, 0.5), '#ffb36b', 0.9)
write('sky_night.hdr', '#0c1638', '#1a2a5c', '#3d4f86', '#141a2c', 0.16, (-0.5, 0.5, -0.6), '#c8d8ff', 0.05, stars=1000)
