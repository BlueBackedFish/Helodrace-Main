"""Write the M7 clips (GraphAnims_M7.xml): tactical and empty magazine changes, a chamber check and a rest.

The magazine stands ahead of the trigger guard and comes straight down out of its well. After the last round the bolt stays back;
the support hand, on its way from the fresh magazine to the handguard, presses the catch on the left of the receiver. The times are
estimates.

    python -I ArtSource/M7Vector/build_anims.py
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from build_defs import TRAVEL  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "Animations", "GraphAnims_M7.xml")
MAG_PIVOT = (1220, 320)  # feed lips
WELL = (0, 215)          # the magazine's way until its lips are clear of the well
GRAB = (1220, 690)       # where the left hand holds the magazine
SUPPORT = (1808, 358)    # left hand at rest under the handguard
GRIP = (959, 473)        # right hand on the grip
CATCH = (1118, 350)      # left hand while its thumb presses the bolt catch
HANDLE = (806, 212)      # T-handle at the rear, forward
POUCH = (-560, 430)      # magazine offset at the shooter's side
HOLD = 0.85              # GraphWeaponAnimator.HoldOpenTravel
E, IN, OUT_, STEP, LIN = "EaseInOut", "EaseIn", "EaseOut", "Step", ""


def grab(x, y, rot=0):
    """The held point of a magazine moved by (x, y) and turned by rot degrees (clockwise on screen) about MAG_PIVOT."""
    a = math.radians(rot)
    dx, dy = GRAB[0] - MAG_PIVOT[0], GRAB[1] - MAG_PIVOT[1]
    return (MAG_PIVOT[0] + dx * math.cos(a) - dy * math.sin(a) + x, MAG_PIVOT[1] + dx * math.sin(a) + dy * math.cos(a) + y)


def track(target, channel, keys, pivot=None):
    ks = "".join("<li>%g %g%s</li>" % (t, round(v, 2), " " + e if e else "") for t, v, e in keys)
    pv = "<pivot>%d,%d</pivot>" % pivot if pivot else ""
    return "      <li>\n        <target>%s</target><channel>%s</channel>%s\n        <keys>%s</keys>\n      </li>" % (target, channel, pv, ks)


def points(target, keys):
    """keys (t, (x, y), ease)"""
    return [track(target, c, [(t, p[i], e) for t, p, e in keys]) for i, c in enumerate("xy")]


def clip(name, label, kind, length, tracks, events=(), variant=None, weight=1.0):
    ev = "\n".join("      <li><t>%g</t><name>%s</name></li>" % e for e in events)
    return "\n".join(x for x in [
        "  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>",
        "    <defName>HDGA_M7_%s</defName>" % name, "    <label>%s</label>" % label, "    <family>M7</family>",
        "    <kind>%s</kind>" % kind, "    <variant>%s</variant>" % variant if variant else "",
        "    <length>%g</length>" % length, "    <weight>%g</weight>" % weight,
        "    <tracks>", *tracks, "    </tracks>",
        "    <events>\n%s\n    </events>" % ev if ev else "",
        "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>"] if x)


def magazine_change(out, away, fresh_from, seat, after, drop=False):
    """Magazine and left-hand tracks. The old magazine leaves strictly Linear along the well from ``out`` and is gone at ``away``;
    a fresh spare:magazine draws from the pouch at fresh_from, aligns under the well and slides Linear home at ``seat``."""
    w, clear = WELL, out + (0.2 if drop else 0.3)
    old = [(0, 0, 0, 0, LIN), (out, 0, 0, 0, LIN), (clear, *w, 0, LIN if drop else E),
           (away, 40, 900, 12, STEP) if drop else (away, *POUCH, 20, STEP)]
    fresh = [(fresh_from, *POUCH, 24, OUT_), (seat - 0.40, w[0], w[1] + 14, 0, LIN), (seat - 0.10, 1, 22, 0, LIN), (seat, 0, 0, 0, LIN)]
    tracks = [track("slot:magazine", c, [(k[0], k[i], k[4]) for k in old] + [(seat, 0, LIN)], MAG_PIVOT if c == "rot" else None)
              for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    tracks.append(track("slot:magazine", "visible", [(0, 1, STEP), (away, 0, STEP), (seat, 1, STEP)]))
    tracks.append(track("spare:magazine", "visible", [(0, 0, STEP), (fresh_from, 1, STEP), (seat, 0, STEP)]))
    tracks += [track("spare:magazine", c, [(0, fresh[0][i], STEP)] + [(k[0], k[i], k[4]) for k in fresh], MAG_PIVOT if c == "rot" else None)
               for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    if drop:
        hand = [(0, SUPPORT, E), (away, grab(*POUCH, 20), STEP)]
    else:
        hand = [(0, SUPPORT, E)] + [(k[0], grab(*k[1:4]), k[4]) for k in old[1:]]
    tracks += points("hand:left", hand + [(k[0], grab(*k[1:4]), k[4]) for k in fresh] + after)
    tracks.append(track("hand:left", "visible", [(0, 1, STEP), (away, 0, STEP), (fresh_from, 1, STEP)]))
    return tracks


def tactical():
    out, away, fresh, seat, end = 0.45, 1.05, 1.3, 2.05, 2.7
    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.35, -8, E), (seat - 0.05, -8, OUT_), (seat + 0.05, -10.5, E), (seat + 0.2, -7, E), (end, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.35, -12, E), (seat - 0.05, -12, OUT_), (seat + 0.05, -24, E), (seat + 0.22, -10, E), (end, 0, LIN)])]
    tr += magazine_change(out, away, fresh, seat, [(seat + 0.15, grab(0, 0), E), (end - 0.08, SUPPORT, LIN)])
    tr += points("hand:right", [(0, GRIP, LIN)])
    return clip("ReloadTactical", "M7 tactical magazine change", "Reload", end + 0.1, tr,
                [(out, "MagOut"), (seat, "MagIn"), (seat, "Refill")], "Tactical")


def empty():
    out, away, fresh, seat, press, end = 0.32, 0.7, 0.95, 1.75, 2.12, 2.7
    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.28, -8, E), (seat - 0.05, -8, OUT_), (seat + 0.05, -10.5, E), (press, -6, OUT_), (press + 0.08, -3, E),
                                  (end, 0, LIN)]),
          track("weapon", "x", [(0, 0, LIN), (press, 0, OUT_), (press + 0.1, 9, E), (press + 0.3, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.28, -12, E), (seat - 0.05, -12, OUT_), (seat + 0.05, -24, E), (press, -9, E), (end, 0, LIN)])]
    tr += magazine_change(out, away, fresh, seat, [(seat + 0.1, grab(0, 0), E), (press, CATCH, LIN), (press + 0.1, CATCH, E), (end - 0.08, SUPPORT, LIN)], drop=True)
    tr += points("hand:right", [(0, GRIP, LIN)])
    tr.append(track("pose", "carrier", [(0, HOLD, LIN), (press, HOLD, IN), (press + 0.08, 0.07, LIN), (press + 0.11, 0, LIN)]))
    return clip("ReloadEmpty", "M7 empty magazine change", "Reload", end + 0.1, tr,
                [(out, "MagOut"), (out, "MagDrop"), (seat, "MagIn"), (seat, "Refill"), (press, "BoltRelease"), (press + 0.11, "RoundChambered")], "Empty")


def chamber_check():
    part = 0.45
    drawn = (HANDLE[0] - part * TRAVEL, HANDLE[1])
    tr = [track("weapon", "rot", [(0, 0, E), (0.5, -7, E), (1.75, -7, E), (2.5, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.5, -10, E), (1.75, -10, E), (2.5, 0, LIN)])]
    tr += points("hand:right", [(0, GRIP, LIN)])
    tr += points("hand:left", [(0, SUPPORT, E), (0.6, HANDLE, E), (0.95, drawn, LIN), (1.5, drawn, E), (1.72, HANDLE, E), (2.4, SUPPORT, LIN)])
    tr.append(track("pose", "handle", [(0, 0, LIN), (0.6, 0, E), (0.95, part, LIN), (1.5, part, E), (1.72, 0, LIN)]))
    return clip("ChamberCheck", "M7 chamber check", "Idle", 2.6, tr)


def rest():
    tr = [track("weapon", "rot", [(0, 0, E), (0.7, 16, E), (2.4, 17, E), (3.1, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.7, 26, E), (2.4, 28, E), (3.1, 0, LIN)])]
    tr += points("hand:left", [(0, SUPPORT, LIN)]) + points("hand:right", [(0, GRIP, LIN)])
    return clip("LowRest", "M7 lowered rest", "Idle", 3.2, tr, weight=0.8)


def main():
    text = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/M7Vector/build_anims.py. Edit the script, not this file. -->\n<Defs>\n'
            + "\n\n".join([tactical(), empty(), chamber_check(), rest()]) + "\n</Defs>\n")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
