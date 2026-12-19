"""Draws the fire, frost and lightning textures of the creature effects into Assets/Textures, so those effects need no
third-party art.

    python -I Tools/generate_vfx_textures.py            (from StarLevelUnity)

The output is the same on every run. Needs numpy and Pillow.
"""
import os

import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets", "Textures")


def grid(w, h):
    """x to the right and y up, both -1..1 at the edges."""
    return np.meshgrid((np.arange(w) + 0.5) / w * 2 - 1, 1 - (np.arange(h) + 0.5) / h * 2)


def smoothstep(lo, hi, v):
    t = np.clip((v - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def noise(u, v, seed, octaves=4, wrap_u=0):
    """Fractal value noise around 0.5, sampled at (u, v) in cells. wrap_u repeats the first octave every wrap_u cells."""
    total, norm = 0.0, 0.0
    for o in range(octaves):
        size = wrap_u * 2 ** o if wrap_u else 64
        table = np.random.default_rng(seed * 101 + o).random((64, size))
        a, b = u * 2 ** o, v * 2 ** o
        i, j = np.floor(a).astype(int), np.floor(b).astype(int)
        fa, fb = a - i, b - j
        fa, fb = fa * fa * (3 - 2 * fa), fb * fb * (3 - 2 * fb)
        at = lambda di, dj: table[(j + dj) % 64, (i + di) % size]
        row0 = at(0, 0) * (1 - fa) + at(1, 0) * fa
        row1 = at(0, 1) * (1 - fa) + at(1, 1) * fa
        total = total + (row0 * (1 - fb) + row1 * fb) * 0.5 ** o
        norm += 0.5 ** o
    return total / norm


def ramp(t, stops):
    t = np.clip(t, 0, 1)
    xs = [s[0] for s in stops]
    return np.stack([np.interp(t, xs, [s[1][c] for s in stops]) for c in range(3)], -1)


def segment(x, y, ax, ay, bx, by):
    """Distance to a line segment, and how far along it the nearest point is."""
    dx, dy = bx - ax, by - ay
    t = np.clip(((x - ax) * dx + (y - ay) * dy) / max(dx * dx + dy * dy, 1e-9), 0, 1)
    return np.hypot(x - ax - t * dx, y - ay - t * dy), t


def save(name, rgb, alpha):
    data = np.dstack([np.clip(rgb, 0, 1), np.clip(alpha, 0, 1)])
    Image.fromarray((data * 255 + 0.5).astype(np.uint8)).save(os.path.join(OUT, name + ".png"))


def sheet(size, draw):
    """Four drawings in a 2x2 sheet."""
    cells = [draw(size, i) for i in range(4)]
    rows = [[np.concatenate([cells[r][k], cells[r + 1][k]], 1) for r in (0, 2)] for k in (0, 1)]
    return np.concatenate(rows[0], 0), np.concatenate(rows[1], 0)


def flame(size, i):
    """A tongue of fire: leaning strands, each a tapering lick, torn apart toward the tips."""
    x, y = grid(size, size)
    v = (y + 0.94) / 1.88
    rng = np.random.default_rng(40 + i)
    sway = (noise(x * 1.1 + 9, v * 2.1, 50 + i, 3) - 0.5) * 1.5 * np.clip(v, 0, 1) ** 1.3
    heat = np.zeros_like(x)
    for k in range(4):
        root = (k - 1.5) * 0.2 + rng.uniform(-0.05, 0.05)
        height = [0.62, 0.98, 0.84, 0.55][(k + i) % 4] * rng.uniform(0.9, 1.0)
        lean = rng.uniform(-0.28, 0.28)
        t = np.clip(v / height, 0, 1)
        width = 0.27 * np.sin(np.pi * np.clip(t * 0.8 + 0.2, 0, 1)) ** 0.9 * (1 - t) ** 0.35
        d = np.abs(x + sway - root - lean * t * t) / np.maximum(width, 1e-3)
        strand = np.clip(1 - d, 0, 1) ** 0.7 * (v < height) * (1 - 0.5 * t)
        heat += strand ** 2.2                                  # strands melt together low down and part higher up
    heat = heat ** (1 / 2.2)
    tear = noise(x * 2.6 + 3, v * 3.2 + 5, 60 + i, 4)
    heat = heat - np.clip(tear - 0.40, 0, 1) * (0.7 + 2.6 * np.clip(v, 0, 1))
    hem = 0.30 * (noise(x * 2.4 + 21, y * 0 + 4, 130 + i, 3) - 0.25) + 0.16 * x * x
    heat = heat * smoothstep(0, 0.30, v - hem)
    alpha = smoothstep(0.02, 0.34, heat)
    rgb = ramp(heat * 1.25, [(0, (0.62, 0.10, 0.02)), (0.3, (0.95, 0.28, 0.03)), (0.62, (1.0, 0.62, 0.14)),
                             (1.0, (1.0, 0.93, 0.62))])
    return rgb, alpha


def smoke(size, i):
    """A wisp of vapour: a few soft lobes with a curled, broken edge."""
    x, y = grid(size, size)
    rng = np.random.default_rng(70 + i)
    wx = (noise(x * 1.4 + 11, y * 1.4 + 7, 80 + i, 3) - 0.5) * 0.9
    wy = (noise(x * 1.4 + 31, y * 1.4 + 17, 90 + i, 3) - 0.5) * 0.9
    body = np.zeros_like(x)
    for _ in range(5):
        a, r = rng.uniform(0, 2 * np.pi), rng.uniform(0.05, 0.34)
        cx, cy, rad = np.cos(a) * r, np.sin(a) * r, rng.uniform(0.26, 0.44)
        body = np.maximum(body, np.exp(-((x + wx - cx) ** 2 + (y + wy - cy) ** 2) / (rad * rad)))
    grain = noise(x * 2.8 + 5, y * 2.8 + 3, 100 + i, 5)
    alpha = np.clip(body * (0.35 + 1.1 * grain) - 0.14, 0, 1) * smoothstep(1.0, 0.6, np.hypot(x, y))
    shade = 0.62 + 0.38 * smoothstep(0.25, 0.75, grain + 0.12 * y)
    return np.repeat(shade[..., None], 3, -1), alpha * 0.9


def snowflake(size, i):
    """A six-armed ice crystal; the four differ in how their arms branch."""
    x, y = grid(size, size)
    turn = np.pi / 3
    angle = np.mod(np.arctan2(y, x) + turn / 2, turn) - turn / 2
    r = np.hypot(x, y)
    px, py = r * np.cos(angle), np.abs(r * np.sin(angle))      # one arm along +x, mirrored about itself
    arm, branches, width, plate = [
        (0.86, [(0.30, 0.20), (0.46, 0.28), (0.63, 0.18)], 0.020, 0.00),
        (0.82, [(0.52, 0.30), (0.70, 0.13)], 0.026, 0.17),
        (0.84, [(0.22, 0.10), (0.38, 0.17), (0.54, 0.22), (0.70, 0.12)], 0.017, 0.10),
        (0.74, [(0.40, 0.34)], 0.030, 0.24),
    ][i]
    d, t = segment(px, py, 0, 0, arm, 0)
    near = d / (width * (1.25 - 0.6 * t))
    for start, length in branches:
        d, t = segment(px, py, start, 0, start + length * 0.5, length * 0.866)
        near = np.minimum(near, d / (width * (1.0 - 0.45 * t)))
    if plate:
        near = np.minimum(near, np.abs(px - plate) / (width * 0.7) + 9 * (py > plate * 0.5774))
    line = smoothstep(1.5, 0.6, near)
    glow = 0.30 * np.exp(-near / 5.0) + 0.22 * np.exp(-(r / 0.26) ** 2)
    alpha = np.clip(line + glow, 0, 1) * smoothstep(1.0, 0.82, r)
    return ramp(line + 0.4 * glow, [(0, (0.45, 0.72, 1.0)), (1, (1, 1, 1))]), alpha


def spark(size):
    """A hot grain, longer than it is wide so it reads as moving."""
    x, y = grid(size, size)
    r = np.hypot(x * 1.5, y)
    alpha = np.exp(-(r / 0.20) ** 2) + 0.35 * np.exp(-(r / 0.46) ** 2)
    rgb = 0.6 + 0.4 * np.exp(-(r / 0.22) ** 2)
    return np.repeat(rgb[..., None], 3, -1), alpha * smoothstep(1.0, 0.7, np.hypot(x, y))


def arc(w, h):
    """A length of lightning: a jagged channel with forks. Its ends meet, so a trail can repeat it without a seam."""
    rng = np.random.default_rng(7)
    aspect = w / h
    x, y = grid(w, h)
    x = x * aspect

    def jagged(a, b, depth, sway):
        if depth == 0:
            return [a, b]
        t = rng.uniform(0.38, 0.62)
        mid = (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t + rng.uniform(-sway, sway))
        return jagged(a, mid, depth - 1, sway * 0.56)[:-1] + jagged(mid, b, depth - 1, sway * 0.56)

    core = np.zeros_like(x)
    halo = np.zeros_like(x)

    def stroke(points, width, strength, taper):
        for k in range(len(points) - 1):
            at = k / (len(points) - 1)
            fade = strength * (1 - at * taper)
            for shift in (-2 * aspect, 0, 2 * aspect):
                (ax, ay), (bx, by) = points[k], points[k + 1]
                if max(ax, bx) + shift < -aspect - 1 or min(ax, bx) + shift > aspect + 1:
                    continue
                d, _ = segment(x, y, ax + shift, ay, bx + shift, by)
                thick = width * (1 - 0.6 * at * taper)
                np.maximum(core, fade * np.exp(-(d / thick) ** 2), out=core)
                np.maximum(halo, fade * np.exp(-d / (thick * 7.5)), out=halo)

    main = jagged((-aspect, 0.0), (aspect, 0.0), 6, 0.42)
    stroke(main, 0.050, 1.0, 0)
    for k, way in ((7, 1), (16, -1), (27, 1), (38, -1), (45, 1), (55, -1)):
        x0, y0 = main[k]
        end = (x0 + rng.uniform(0.55, 1.15), way * rng.uniform(0.62, 0.86))
        fork = jagged((x0, y0), end, 4, 0.16)
        stroke(fork, 0.026, 0.75, 0.9)
        sx, sy = fork[6]
        stroke(jagged((sx, sy), (sx + rng.uniform(0.2, 0.45), sy - way * rng.uniform(0.15, 0.35)), 3, 0.08), 0.018, 0.45, 0.9)

    flicker = 0.75 + 0.5 * (noise((x / aspect + 1) * 3, y * 0 + 2, 120, 2, wrap_u=6) - 0.5)
    alpha = np.clip(core + 0.6 * halo * flicker, 0, 1) * smoothstep(1.0, 0.8, np.abs(y))
    return np.repeat((0.5 + 0.5 * smoothstep(0.25, 0.8, core))[..., None], 3, -1), alpha


if __name__ == "__main__":
    save("creature_flames", *sheet(256, flame))
    save("creature_smoke", *sheet(256, smoke))
    save("creature_snowflakes", *sheet(256, snowflake))
    save("creature_spark", *spark(64))
    save("lightning_arc", *arc(512, 128))
