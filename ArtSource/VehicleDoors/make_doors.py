"""python make_doors.py render_dir [--mod-root <Helodrace-LobosArsenal>] [--sheet preview.png] [vehicle ...]     Outlines and shrinks the pictures of
render_doors.py and keeps, for every door, what its opening changes on the hull picture: Textures/Vehicles/<vehicle>/Doors/<hull>_<door>_<view>.png,
drawn over the hull at the same scale and around the same middle, and
<hull>_<door>_leaf_<view>.png, the door itself, which the game draws over the people behind it. A layer can only add: a few pixels of the outline along a shut door stay.
It stops if the shut hull is not the picture the game has."""
import argparse, os, sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
import numpy as np
from PIL import Image
HERE = Path(__file__).resolve().parent; sys.dont_write_bytecode = True; sys.path[:0] = [str(HERE), str(HERE.parent / 'HMMWVLowPoly')]
from doors import VEHICLES
from sprite_compose import grow, shrink
DIRS = ('north', 'east', 'south', 'west')


def lanczos(a):
    a = a.astype(np.float32); n = (a.shape[1] // 2, a.shape[0] // 2); a[..., :3] *= a[..., 3:] / 255
    a = np.stack([np.array(Image.fromarray(a[..., i]).resize(n, Image.LANCZOS)) for i in range(4)], -1); al = np.clip(a[..., 3:], 0, 255)
    a[..., :3] = np.where(al > .5, a[..., :3] * 255 / np.maximum(al, .5), 0); a[..., 3:] = al; return np.clip(a + .5, 0, 255).astype(np.uint8)


def finish(path, V, room=1):
    line, size = V['line'], round(V['size'] * room / 2) * 2
    im = Image.open(path).convert('RGBA'); c = im.width // 2; q = (c - size) // 2; m = 2 * line + 8; box = im.getbbox()      # only the part that is drawn, on even pixels
    x0, y0, x1, y1 = ((box[0] - m) // 2 * 2, (box[1] - m) // 2 * 2, (box[2] + m + 1) // 2 * 2, (box[3] + m + 1) // 2 * 2); assert min(x0, y0) >= 2 * q and max(x1, y1) <= 2 * (q + size), (path, 'does not fit the canvas', box)
    im = im.crop((x0, y0, x1, y1)); z = np.zeros((im.height, im.width, 4), np.uint8); z[..., 3] = grow(np.array(im)[..., 3] > 127, 2 * line) * 255
    under = Image.fromarray(z, 'RGBA'); under.alpha_composite(im); out = np.zeros((c, c, 4), np.uint8); out[y0 // 2:y1 // 2, x0 // 2:x1 // 2] = (shrink if V.get('soft', True) else lanczos)(np.array(under)); return out[q:q + size, q:q + size]


def leaf_mask(src, door, view, V):
    """The door as far as the hull does not hide it, with its outline, at the size of the layers."""
    alone = Image.open(src / f'{door}_leaf_{view}.png').convert('RGBA'); c = alone.width // 2; size = round(V['size'] * V.get('room', 1) / 2) * 2; m = 2 * V['line'] + 8
    x0, y0, x1, y1 = (int(v) for v in np.clip(np.array(alone.getbbox()) + (-m, -m, m, m), 0, 2 * c) // 2 * 2)                                             # only the part with the door in it
    whole, alone = (np.array(im.crop((x0, y0, x1, y1))).astype(np.int16) for im in (Image.open(src / f'{door}_{view}.png').convert('RGBA'), alone))
    seen = (alone[..., 3] > 127) & (np.abs(whole - alone).max(-1) < 4); seen = ~grow(~grow(seen, 2), 2); seen &= grow(seen & ~grow(~seen, 3), 6)          # no pinholes, no specks of the same colour
    seen = grow(seen, 2 * V['line'] + 1); half = np.zeros((c, c), bool); half[y0 // 2:y1 // 2, x0 // 2:x1 // 2] = seen.reshape((y1 - y0) // 2, 2, -1, 2).any((1, 3)); q = (c - size) // 2; return half[q:q + size, q:q + size]


def hull(args):
    name, picture, src, root = args; V = VEHICLES[name]; out = root / name / 'Doors'; out.mkdir(parents=True, exist_ok=True); note = []
    for view in DIRS:
        shut = finish(src / name / picture / f'shut_{view}.png', V, V.get('room', 1)); game = np.array(Image.open(root / name / f'{picture}_{view}.png').convert('RGBA')); q = (len(shut) - len(game)) // 2
        off = np.abs(shut[q:q + len(game), q:q + len(game)].astype(int) * (game[..., 3:] > 0) - game).max(-1); assert (off > 8).sum() < 40, (name, picture, view, 'is not the hull of the game', (off > 8).sum())
        for door in V['doors']:
            wide = finish(src / name / picture / f'{door}_{view}.png', V, V.get('room', 1)); diff = np.abs(wide.astype(int) - shut).max(-1) > 2
            stays = (diff & (wide[..., 3] < shut[..., 3].astype(int) - 40)).sum(); layer = np.where(diff[..., None], wide, 0).astype(np.uint8)
            if stays > 250: note.append(f'{name} {picture} {door} {view}: {stays} px of the shut door stay')
            if door not in V.get('flat', ()):
                leaf = leaf_mask(src / name / picture, door, view, V) & diff; Image.fromarray(np.where(leaf[..., None], layer, 0).astype(np.uint8), 'RGBA').save(out / f'{picture}_{door}_leaf_{view}.png', optimize=True)
                if leaf.sum() < 150: note.append(f'{name} {picture} {door} {view}: only {leaf.sum()} px of the door show')
                layer[leaf] = 0
            Image.fromarray(layer, 'RGBA').save(out / f'{picture}_{door}_{view}.png', optimize=True)
    return note


def main():
    p = argparse.ArgumentParser(); p.add_argument('renders', type=Path); p.add_argument('--mod-root', type=Path, default=HERE.parents[2] / 'Helodrace-LobosArsenal'); p.add_argument('--sheet', type=Path); p.add_argument('only', nargs='*')
    a = p.parse_args(); root = a.mod_root / 'Textures' / 'Vehicles'; todo = [(n, h, a.renders, root) for n, v in VEHICLES.items() for h in v['hulls'].values() if not a.only or n in a.only]
    with ProcessPoolExecutor(5) as ex:
        for note in ex.map(hull, todo): print('\n'.join(note), end='\n' if note else '')
    if a.sheet:
        rows = [(n, h) for n, h, *_ in todo]; T = 440; sheet = Image.new('RGBA', (4 * T, len(rows) * T), (110, 95, 75, 255))
        for y, (n, h) in enumerate(rows):
            for x, view in enumerate(DIRS):
                im = Image.open(root / n / f'{h}_{view}.png').convert('RGBA')
                for door in VEHICLES[n]['doors']:
                    for file in sorted((root / n / 'Doors').glob(f'{h}_{door}*_{view}.png')):
                        layer = Image.open(file); q = (layer.width - im.width) // 2
                        if q: im = im.crop((-q, -q, im.width + q, im.height + q))
                        im.alpha_composite(layer)
                im.thumbnail((T, T)); sheet.alpha_composite(im, (x * T, y * T))
        sheet.convert('RGB').save(a.sheet)


if __name__ == '__main__': main()
