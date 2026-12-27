"""Draws the ground and inventory picture of the ACM target denial unit. Needs Inkscape.

Shape reference: the pocket signal jammer of Escape from Tarkov, a flat box with three stub antennas. Drawn anew in the
mod's flat style: one tone per part, nearer parts lighter, one black outline. The lime is that of the ACM control round.
"""
import pathlib, subprocess

here = pathlib.Path(__file__).resolve().parent
root = here.parents[1]
LIME = "#a6f01e"


def rect(x, y, w, h, fill, r=0):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{r}" fill="{fill}"/>'


def antenna(x):
    """Threaded base, lime ring, collar and a sleeve that narrows to a round tip."""
    return "".join([
        f'<path d="M{x-17} 178 L{x-13} 68 Q{x-13} 54 {x} 54 Q{x+13} 54 {x+13} 68 L{x+17} 178 Z" fill="#4a4d4b"/>',
        rect(x - 20, 172, 40, 14, "#5d615e", 3),
        rect(x - 15, 186, 30, 10, LIME),
        rect(x - 21, 196, 42, 24, "#737873", 3),
        *[rect(x - 21 + 6 + i * 9, 196, 3, 24, "#4a4d4b") for i in range(4)],
    ])


def silhouette():
    return "".join(f'<path d="M{x-21} 224 V194 L{x-20} 172 L{x-13} 68 Q{x-13} 54 {x} 54 Q{x+13} 54 {x+13} 68 L{x+20} 172 L{x+21} 194 V224 Z"/>'
                   for x in (182, 244, 306)) + '<path d="M150 216 H350 L366 228 V466 L350 478 H150 Q140 478 140 468 V226 Q140 216 150 216 Z"/>'


body = "".join([
    # Ribbed side, farther away than the front.
    '<path d="M344 216 H350 L366 228 V466 L350 478 H344 Z" fill="#262827"/>',
    *[rect(346, 240 + i * 22, 20, 9, "#363937") for i in range(10)],
    rect(140, 216, 208, 262, "#3f4341", 10),
    rect(154, 230, 180, 234, "#4e5350", 6),
    # Heat sink.
    *[rect(172, 330 + i * 19, 144, 9, "#2d302f", 3) for i in range(6)],
    # Name plate with the lamp and the rotary switch.
    rect(172, 250, 88, 52, "#2d302f", 4),
    '<text x="216" y="287" font-family="Arial" font-weight="bold" font-size="32" text-anchor="middle" fill="#c9cec9">ACM</text>',
    '<circle cx="298" cy="276" r="24" fill="#2d302f"/><circle cx="298" cy="276" r="17" fill="#737873"/>',
    rect(294, 257, 8, 21, LIME, 2),
    *[f'<circle cx="{x}" cy="{y}" r="5" fill="#737873"/>' for x in (164, 324) for y in (240, 454)],
])

svg = (f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">'
       f'<g fill="#000" stroke="#000" stroke-width="32" stroke-linejoin="round">{silhouette()}</g>'
       f'{"".join(antenna(x) for x in (182, 244, 306))}{body}</svg>')
source = here / "output/HD_ACM_TargetDenial.svg"
source.write_text(svg, encoding="utf-8")
subprocess.run(["inkscape", str(source), "-w", "256", "-h", "256", "-o",
                str(root / "Textures/Helod/Apparel/HD_ACM_TargetDenial/HD_ACM_TargetDenial.png")], check=True, capture_output=True)
