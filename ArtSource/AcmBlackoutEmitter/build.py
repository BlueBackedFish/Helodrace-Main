"""Draws the ACM blackout emitter and makes its feed sound. Needs Inkscape, numpy and ffmpeg.

A smoke pot turned into a transmitter: a low drum on three feet, with a stub antenna. Same flat style, tones and lime
as the ACM target denial unit.
"""
import pathlib, subprocess
import numpy as np

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]
LIME = "#a6f01e"


def rect(x, y, w, h, fill, r=0):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}"/>'


DRUM = "M96 226 V398 Q96 448 256 448 Q416 448 416 398 V226 Z"
FEET = ["M104 384 L52 452 L64 474 H106 L138 424 Z", "M408 384 L460 452 L448 474 H406 L374 424 Z", "M226 430 H286 L296 490 H216 Z"]
MAST = "M239 214 L243 68 Q243 54 256 54 Q269 54 269 68 L273 214 Z"
outline = "".join(f'<path d="{d}"/>' for d in [DRUM, *FEET, MAST]) + '<ellipse cx="256" cy="226" rx="160" ry="56"/>'
drawing = "".join([
    *[f'<path d="{d}" fill="#363937"/>' for d in FEET[:2]],
    f'<path d="{DRUM}" fill="#3f4341"/>',
    # Vents around the drum, a lime band and the name plate.
    *[rect(x, y, 22, 62, "#262827", 5) for x, y in ((116, 300), (150, 311), (340, 311), (374, 300))],
    '<path d="M96 250 Q96 300 256 300 Q416 300 416 250 V268 Q416 318 256 318 Q96 318 96 268 Z" fill="%s"/>' % LIME,
    rect(192, 340, 128, 62, "#2d302f", 5),
    '<text x="256" y="385" font-family="Arial" font-weight="bold" font-size="42" text-anchor="middle" fill="#c9cec9">ACM</text>',
    f'<path d="{FEET[2]}" fill="#4a4d4b"/>',
    # Lid.
    '<ellipse cx="256" cy="226" rx="160" ry="56" fill="#5d615e"/><ellipse cx="256" cy="222" rx="122" ry="40" fill="#4e5350"/>',
    '<ellipse cx="256" cy="216" rx="46" ry="17" fill="#737873"/>',
    f'<path d="{MAST}" fill="#4a4d4b"/>', rect(238, 180, 36, 12, LIME), rect(235, 192, 42, 24, "#737873", 4),
    f'<circle cx="340" cy="222" r="11" fill="{LIME}"/>',
])
svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">'
       f'<g fill="#000" stroke="#000" stroke-width="30" stroke-linejoin="round">{outline}</g>{drawing}</svg>')
source = here / "output/HD_ACM_BlackoutEmitter.svg"
source.parent.mkdir(exist_ok=True)
source.write_text(svg, encoding="utf-8")
subprocess.run(["inkscape", str(source), "-w", "256", "-h", "256", "-o",
                str(root / "Textures/Buildings/Security/HD_ACM_BlackoutEmitter.png")], check=True, capture_output=True)

# The feed switching on: the click of a relay, the thump of the tube and its rising whine.
RATE = 44100
t = np.arange(int(RATE * 0.8)) / RATE
rng = np.random.default_rng(5)
click = rng.standard_normal(t.size) * np.exp(-t * 420)
thump = np.sin(2 * np.pi * 62 * t) * np.exp(-t * 13) * np.minimum(t / 0.004, 1)
whine = np.sin(2 * np.pi * np.cumsum(900 + 3800 * (1 - np.exp(-t * 9))) / RATE) * np.minimum(t / 0.12, 1) * np.exp(-t * 6)
sound = (0.35 * click + 0.8 * thump + 0.16 * whine) * np.minimum((t[-1] - t) / 0.05, 1)
sound *= 0.7 / np.abs(sound).max()
subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "f32le", "-ar", str(RATE), "-ac", "1", "-i", "-",
                "-b:a", "128k", str(root / "Sounds/Foundation/HD_ACM_FeedOn.mp3")], input=sound.astype("<f4").tobytes(), check=True)
