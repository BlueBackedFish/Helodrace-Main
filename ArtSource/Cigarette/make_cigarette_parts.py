"""Cut the on-hand cigarette into parts that the game assembles at any length.

The old art was one 128px frame per (stick length, ash length) pair. The stick
itself is a filter cap, a uniform paper column, a burn line, a uniform ash
column and a rounded end, so the game now stretches the uniform columns instead.

Inputs (source/) are the frames exported from .texture/HD_Cigarette.kra:
  HD_Cigarette001.png      unlit stick
  HD_Cigarette011.png      lit stick, shortest ash
  HD_CigaretteFire02.png   ember glow over the burn line of 011

Every part keeps rows 50..65 of the 128px canvas, so the parts line up
vertically. The column ranges below must match CigaretteRenderer.cs.
It also assembles HD_CigaretteButt, the whole-frame graphic of the butt def.
"""
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
SOURCE = HERE / "source"
OUT = HERE.parents[1] / "Textures" / "Items" / "Cigarette" / "OnHand"

TOP, BOTTOM = 50, 66  # canvas rows, bottom exclusive

PARTS = {
    # name: (source frame, first column, end column exclusive)
    "HD_CigaretteFilter": ("HD_Cigarette011.png", 6, 38),
    "HD_CigarettePaper": ("HD_Cigarette011.png", 40, 41),
    "HD_CigaretteBurnLine": ("HD_Cigarette011.png", 112, 115),
    "HD_CigaretteAsh": ("HD_Cigarette011.png", 115, 116),
    "HD_CigaretteTipLit": ("HD_Cigarette011.png", 116, 122),
    "HD_CigaretteTipUnlit": ("HD_Cigarette001.png", 116, 122),
    "HD_CigaretteEmber": ("HD_CigaretteFire02.png", 112, 121),
}


BURN_UNIT = 61 / 12  # CigaretteRenderer.BurnUnitPixels
BUTT_BURNED, BUTT_ASH = 12.0, 1.0


def assemble_butt(parts: dict) -> Image.Image:
    """Same layout as CigaretteRenderer.Draw for a lit stick."""
    canvas = Image.new("RGBA", (128, 128))
    right = 122 - (BUTT_BURNED - BUTT_ASH) * BURN_UNIT
    ash = round(BUTT_ASH * BURN_UNIT)
    tip = round(right) - 6
    burn = tip - ash - 3
    canvas.alpha_composite(parts["HD_CigaretteFilter"], (6, TOP))
    canvas.alpha_composite(parts["HD_CigarettePaper"].resize((burn - 38, BOTTOM - TOP)), (38, TOP))
    canvas.alpha_composite(parts["HD_CigaretteBurnLine"], (burn, TOP))
    canvas.alpha_composite(parts["HD_CigaretteAsh"].resize((ash, BOTTOM - TOP)), (burn + 3, TOP))
    canvas.alpha_composite(parts["HD_CigaretteTipLit"], (tip, TOP))
    return canvas


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    parts = {}
    for name, (frame, left, right) in PARTS.items():
        image = Image.open(SOURCE / frame).convert("RGBA")
        parts[name] = image.crop((left, TOP, right, BOTTOM))
        parts[name].save(OUT / (name + ".png"))
        print(name, right - left, "x", BOTTOM - TOP)
    assemble_butt(parts).save(OUT / "HD_CigaretteButt.png")
    print("HD_CigaretteButt 128 x 128")


if __name__ == "__main__":
    main()
