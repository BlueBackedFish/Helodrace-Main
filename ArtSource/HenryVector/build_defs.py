"""Parts Def, bolt run and Cycle clip of the Henry from its M1873-based drawing (make_henry.py).

    PYTHONUTF8=1 python3 -P ArtSource/HenryVector/build_defs.py
The ThingDef, the rest of the frame, the Reload clip and the translations are edited by hand and left alone.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.dont_write_bytecode = True
sys.path[:0] = [os.path.join(REPO, "ArtSource", "WinM1873Vector"), os.path.join(REPO, "ArtSource", "LegacyGraph")]
import build_defs as m1873  # noqa: E402  (this file runs as __main__)
import legacy_anim as la  # noqa: E402
import pose_view  # noqa: E402

OUT = os.path.join(REPO, "Defs", "WildWest", "ModularGraph")
CLIP = re.compile(r"  <(\S+GraphWeaponAnimDef)>\s*<defName>HDGA_\w+_Cycle</defName>.*?</\1>", re.S)


def cycle(spec, bore_y):
    """The M1873's lever clip on this gun's points: the same links, `scale` as large."""
    scale, contact = spec["travel_cm"] / 4.7, m1873.hammer_on_bolt
    m1873.hammer_on_bolt = lambda carrier, travel: contact(carrier, travel / scale)
    text = CLIP.search(m1873.anims(spec, bore_y)).group(0)
    m1873.hammer_on_bolt = contact
    return (text.replace("HDGA_WinM1873", "HDGA_Henry").replace("Frontier Arms M1873 lever", "Henry rifle lever")
            .replace("<family>WinM1873<", "<family>Henry<"))


def retouch(anim, frame, spec, bore_y):
    """The two shared files' texts with this gun's Cycle clip and bolt run."""
    anim = CLIP.sub(lambda m: cycle(spec, bore_y), anim, count=1)
    frame = re.sub(r"<!-- The (?:breech|bolt)'s run [^>]*-->", "<!-- The bolt's run (anim_spec.json travel_cm, %.2f cm). -->" % spec["travel_cm"], frame)
    frame = re.sub(r"<carrierTravel>[^<]*<", "<carrierTravel>%.1f<" % (spec["travel_cm"] * la.PX_PER_CM), frame)
    return anim, frame


def main():
    spec = la.Spec("Henry")
    bore_y = la.json.load(open(os.path.join(HERE, "dimensions.json"), encoding="utf-8"))["datums"]["BORE_Y"]
    files = [os.path.join(OUT, "Animations", "GraphAnims_Henry.xml"), os.path.join(OUT, "GraphWeapons_Henry.xml")]
    eol = ["\r\n" if b"\r\n" in open(p, "rb").read() else "\n" for p in files]
    texts = retouch(*[open(p, encoding="utf-8").read() for p in files], spec, bore_y)
    la.write_text = lambda *a: None             # only the parts Def of the shared step is wanted
    la.remove_patch_ops = lambda *a: None
    la.move_korean_thingdef = lambda *a: []
    pose_view.FAMILY = "Henry"
    la.write_icon = lambda *a: pose_view.icon()
    la.defs("Henry")
    for p, t, end in zip(files, texts, eol):
        with open(p, "w", encoding="utf-8", newline=end) as f:
            f.write(t)


if __name__ == "__main__":
    main()
