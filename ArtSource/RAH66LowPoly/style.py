"""One flat tone per bend of the airframe, no panel lines. Paint is the cool grey of the mod's F-22 (Helodrace-LobosArsenal, Textures/Aircraft/Frames/F22): 5, 7 and 8 are its
three main tones, the rest carry the same line on into the dark. Dark tones and glass are the MH-60M's (../MH60MLowPoly/style.py)."""
SCALE = .875                     # units per metre, same as the other low-poly models


def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


PALETTE = {'paint': rgb('394146', '464e54', '505960', '5b656c', '667077', '7b868d', '899298', '979fa4', 'aeb5b9'), 'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '454545', '555555', '636363', '4a4a4a', '7e7e7e'), 'glass': rgb('33424a')}
TAG = {'glass': 'glass:0', 'wall': 'dark:2', 'hole': 'dark:1', 'exhaust': 'dark:2', 'intake': 'paint:0', 'bay': 'dark:3', 'bay_end': 'dark:2', 'inside': 'paint:2'}


def paint(part, tag):
    ramp, i = (TAG.get(tag) or tag or part['tone']).split(':'); return PALETTE[ramp][int(i)]
