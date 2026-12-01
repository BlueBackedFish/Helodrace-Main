"""Where the rounds sit inside a curved box magazine, measured from the magazine's own image.

The 5.56 mm case tapers, so a stack of rounds fans out and the magazine curves forward with it.
Each round lies across the magazine with its case head against the back wall and its axis at right
angles to the magazine's centre line at that height: the lower rounds point their noses up, the way
the stack bends. Rounds are spaced evenly along the back wall from the round at the feed lips down
to the round resting on the follower of a full magazine.

All points are in the magazine image's own pixels (x right, y down). Angles are degrees clockwise on
screen, the convention of GraphPartLayer.rotation.

The PMAG's side window is a smoky polymer slot: ``punch_window`` makes it see-through so the rounds
drawn behind the magazine show through it.
"""

import math

import numpy as np

from PIL import Image

WINDOW_GREY = (66, 66, 66)
WINDOW_ALPHA = 150
# The slot on HDG_AR15_M16A4_Pmag30, image pixels: left, top, right, bottom.
PMAG_WINDOW_BOX = (30, 180, 110, 380)          # 59 %: stays inside the outline mask (>= 128), lets about 40 % of the brass through


def _edges(image):
    alpha = image.getchannel("A")
    width, height = image.size
    pixels = alpha.load()
    back, front = [], []
    for y in range(height):
        xs = [x for x in range(width) if pixels[x, y] > 128]
        back.append(xs[0] if xs else None)
        front.append(xs[-1] if xs else None)
    return back, front


def _smooth(values, lo, hi, outward):
    """A smooth wall through the edge rows lo..hi: a cubic fitted again and again with the rows that
    stick out (ribs, the catch ledge, toward ``outward``: -1 left, +1 right) left out, so the wall
    follows the plain body and not its bumps."""
    ys = np.array([y for y in range(lo, hi) if values[y] is not None], dtype=float)
    xs = np.array([values[int(y)] for y in ys], dtype=float)
    keep = np.ones(len(ys), dtype=bool)
    for _ in range(8):
        coefficients = np.polyfit(ys[keep], xs[keep], 3)
        residual = (xs - np.polyval(coefficients, ys)) * outward
        keep = (residual < 1.5) & (residual > -3.0)
    out = list(values)
    for y in range(lo, hi):
        out[y] = float(np.polyval(coefficients, y))
    return out


def stack_poses(image_path, top_round, round_size, capacity, body_top, body_bottom, follower_y):
    """Poses (centre x, centre y, rotation) of rounds 1..capacity, 1 being the round at the feed lips.

    top_round   -- top-left of the feed-lip round's image (the def's magazineRound, image pixels)
    round_size  -- (width, height) of a round image, case head on the left
    body_top, body_bottom -- rows where the magazine body's walls are plain (below the feed lips,
                             above the floor plate)
    follower_y  -- row of the case head centre of the last round of a full magazine
    """
    image = Image.open(image_path).convert("RGBA")
    back, front = _edges(image)
    back = _smooth(back, body_top, body_bottom, -1)
    front = _smooth(front, body_top, body_bottom, 1)
    head_x0 = top_round[0]
    inset = head_x0 - back[body_top]          # wall thickness: the case head sits this far inside

    def wall(y):
        y = min(max(y, body_top), body_bottom - 1)
        i = int(math.floor(y))
        f = y - i
        j = min(i + 1, body_bottom - 1)
        return back[i] + (back[j] - back[i]) * f + inset

    def slope(y):
        # Centre line of the body, its x change per row over +-14 rows.
        a = min(max(int(y) - 14, body_top), body_bottom - 1)
        b = min(max(int(y) + 14, body_top), body_bottom - 1)
        if b == a:
            return 0.0
        return ((back[b] + front[b]) - (back[a] + front[a])) * 0.5 / (b - a)

    # Arc along the back wall, sampled every tenth of a row.
    head_y0 = top_round[1] + round_size[1] / 2.0
    samples = []
    y, s = head_y0, 0.0
    prev = (wall(y), y)
    samples.append((s, prev[0], y))
    while y < follower_y:
        y += 0.1
        point = (wall(y), y)
        s += math.hypot(point[0] - prev[0], point[1] - prev[1])
        samples.append((s, point[0], y))
        prev = point
    total = samples[-1][0]
    pitch = total / (capacity - 1)

    poses = []
    half = round_size[0] / 2.0
    index = 0
    for k in range(capacity):
        target = k * pitch
        while index < len(samples) - 1 and samples[index + 1][0] < target:
            index += 1
        _, hx, hy = samples[min(index + 1, len(samples) - 1)] if k else samples[0]
        if k == 0:
            hx, hy = head_x0, head_y0
        # The stack only ever bends forward: no round points its nose down.
        angle = min(0.0, -math.degrees(math.atan(slope(hy)))) if k else 0.0
        rad = math.radians(angle)
        poses.append((hx + half * math.cos(rad), hy + half * math.sin(rad), angle))
    return poses, pitch


def punch_window(image_path, box):
    """Makes the window slot (its flat grey inside ``box``) see-through. Safe to run again."""
    image = Image.open(image_path).convert("RGBA")
    pixels = image.load()
    x0, y0, x1, y1 = box
    changed = 0
    for y in range(y0, y1):
        for x in range(x0, x1):
            r, g, b, a = pixels[x, y]
            if (r, g, b) == WINDOW_GREY and a >= WINDOW_ALPHA:
                pixels[x, y] = (r, g, b, WINDOW_ALPHA)
                changed += 1
    image.save(image_path, optimize=True)
    return changed
