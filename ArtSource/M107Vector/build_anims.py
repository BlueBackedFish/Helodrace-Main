"""Write the M107 clips (GraphAnims_M107.xml): tactical and empty magazine changes, a chamber check and a rest.

The left hand's keys follow from the magazine's: it holds the magazine at GRAB while it is in the hand, so
hand and magazine cannot drift apart. The magazine's front edge hooks in first and turns about MAG_PIVOT; the
right hand works the charging handle, which sits on the right side of the bolt carrier.

    python -I ArtSource/M107Vector/build_anims.py
"""
import math
import os

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "Animations", "GraphAnims_M107.xml")
TRAVEL = 457             # frame carrierTravel, canvas px
MAG_PIVOT = (1478, 452)  # front top corner of the magazine
GRAB = (1290, 640)       # where the left hand holds the magazine: low on the 10-round wall, the floor of the 5-round one
SUPPORT = (1505, 535)    # left hand at rest, front of the magazine well
GRIP = (855, 624)        # right hand on the pistol grip
HANDLE = (1500, 380)     # right hand on the charging handle, bolt closed
POUCH = (-560, 640)      # magazine offset at the shooter's side
E, IN, OUT_, STEP, LIN = "EaseInOut", "EaseIn", "EaseOut", "Step", ""


def grab(x, y, rot):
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
        "    <defName>HDGA_M107_%s</defName>" % name, "    <label>%s</label>" % label, "    <family>M107</family>",
        "    <kind>%s</kind>" % kind, "    <variant>%s</variant>" % variant if variant else "",
        "    <length>%g</length>" % length, "    <weight>%g</weight>" % weight,
        "    <tracks>", *tracks, "    </tracks>",
        "    <events>\n%s\n    </events>" % ev if ev else "",
        "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>"] if x)


def magazine_change(old, fresh_from, seat, hand_before, hand_after):
    """Magazine and left-hand tracks. old: keys (t, x, y, rot, ease) of the magazine taken out; its last key hides
    it. A fresh spare:magazine shows from fresh_from, hooks in at MAG_PIVOT and swings up to the catch at seat."""
    f = fresh_from
    fresh = [(f, POUCH[0], POUCH[1], -34, OUT_), (f + 0.45, -90, 330, -26, E), (seat - 0.5, 6, 120, -22, E),
             (seat - 0.24, 0, 14, -20, IN), (seat, 0, 0, 0, LIN)]
    gone = old[-1][0]
    tracks = [track("slot:magazine", c, [(k[0], k[i], k[4]) for k in old] + [(seat, 0, LIN)], MAG_PIVOT if c == "rot" else None)
              for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    tracks.append(track("slot:magazine", "visible", [(0, 1, STEP), (gone, 0, STEP), (seat, 1, STEP)]))
    tracks.append(track("spare:magazine", "visible", [(0, 0, STEP), (f, 1, STEP), (seat, 0, STEP)]))
    tracks += [track("spare:magazine", c, [(0, fresh[0][i], STEP)] + [(k[0], k[i], k[4]) for k in fresh], MAG_PIVOT if c == "rot" else None)
               for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    held = [(k[0], grab(*k[1:4]), k[4]) for k in fresh]
    tracks += points("hand:left", hand_before + held + hand_after)
    return tracks


def tactical():
    old = [(0, 0, 0, 0, LIN), (0.62, 0, 0, 0, IN), (0.8, 0, 14, -20, E), (1.02, 10, 150, -26, E), (1.5, POUCH[0], POUCH[1], -40, STEP)]
    carried = [(0, SUPPORT, E)] + [(k[0], grab(*k[1:4]), k[4]) for k in old[1:]]
    seat = 3.05
    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.45, -5, E), (seat - 0.05, -5, OUT_), (seat + 0.06, -7, E), (seat + 0.22, -4.5, E), (3.9, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.45, -10, E), (seat - 0.05, -10, OUT_), (seat + 0.06, -20, E), (seat + 0.22, -10, E), (3.9, 0, LIN)])]
    tr += magazine_change(old, 1.95, seat, carried, [(seat + 0.2, grab(0, 0, 0), E), (3.85, SUPPORT, LIN)])
    tr.append(track("hand:left", "visible", [(0, 1, STEP), (1.5, 0, STEP), (1.95, 1, STEP)]))
    tr += points("hand:right", [(0, GRIP, LIN)])
    return clip("ReloadTactical", "M107 tactical magazine change", "Reload", 4.0, tr,
                [(0.62, "MagOut"), (seat, "MagIn"), (seat, "Refill")], "Tactical")


def empty():
    # the bolt has closed on the empty chamber: the magazine drops, then the right hand draws the handle
    old = [(0, 0, 0, 0, LIN), (0.5, 0, 0, 0, IN), (0.64, 0, 16, -20, IN), (0.98, 26, 640, -34, STEP)]
    # the hand strikes the catch behind the magazine and is at the pouch while the magazine falls
    before = [(0, SUPPORT, E), (0.42, (1110, 590), E), (0.56, (1100, 620), E), (0.95, (760, 1080), STEP)]
    seat, pull, back = 2.55, 3.35, 3.72
    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.4, -5, E), (seat - 0.05, -5, OUT_), (seat + 0.06, -7, E), (seat + 0.22, -4, E), (pull, -3, E),
                                  (back, -4.5, IN), (back + 0.14, -1.5, OUT_), (4.75, 0, LIN)]),
          track("weapon", "x", [(0, 0, LIN), (pull, 0, E), (back, -22, IN), (back + 0.12, 14, OUT_), (back + 0.36, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.4, -10, E), (seat - 0.05, -10, OUT_), (seat + 0.06, -20, E), (seat + 0.22, -8, E), (4.75, 0, LIN)])]
    tr += magazine_change(old, 1.45, seat, before, [(seat + 0.2, grab(0, 0, 0), E), (3.2, SUPPORT, LIN)])
    tr.append(track("hand:left", "visible", [(0, 1, STEP), (0.95, 0, STEP), (1.45, 1, STEP)]))
    drawn = (HANDLE[0] - TRAVEL, HANDLE[1])
    tr += points("hand:right", [(0, GRIP, LIN), (seat + 0.2, GRIP, E), (pull, HANDLE, E), (back, drawn, E), (back + 0.2, (drawn[0] - 20, 420), E), (4.6, GRIP, LIN)])
    tr.append(track("pose", "carrier", [(0, 0, LIN), (pull, 0, E), (back, 1, IN), (back + 0.09, 0.08, LIN), (back + 0.13, 0, LIN)]))
    return clip("ReloadEmpty", "M107 empty magazine change", "Reload", 4.8, tr,
                [(0.5, "MagOut"), (0.5, "MagDrop"), (seat, "MagIn"), (seat, "Refill"), (back, "BoltRelease"), (back + 0.13, "RoundChambered")], "Empty")


def chamber_check():
    part = (HANDLE[0] - 0.3 * TRAVEL, HANDLE[1])
    tr = [track("weapon", "rot", [(0, 0, E), (0.5, -4, E), (1.7, -4, E), (2.7, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.5, -10, E), (1.7, -10, E), (2.7, 0, LIN)])]
    tr += points("hand:left", [(0, SUPPORT, LIN)])
    tr += points("hand:right", [(0, GRIP, E), (0.6, HANDLE, E), (0.95, part, E), (1.6, part, E), (1.85, HANDLE, E), (2.6, GRIP, LIN)])
    tr.append(track("pose", "carrier", [(0, 0, LIN), (0.6, 0, E), (0.95, 0.3, LIN), (1.6, 0.3, E), (1.85, 0, LIN)]))
    return clip("ChamberCheck", "M107 chamber check", "Idle", 2.8, tr)


def rest():
    tr = [track("weapon", "rot", [(0, 0, E), (0.8, 9, E), (2.4, 10, E), (3.3, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.8, 26, E), (2.4, 28, E), (3.3, 0, LIN)])]
    tr += points("hand:left", [(0, SUPPORT, LIN)]) + points("hand:right", [(0, GRIP, LIN)])
    return clip("LowRest", "M107 lowered rest", "Idle", 3.4, tr, weight=0.8)


def main():
    text = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/M107Vector/build_anims.py. Edit the script, not this file. -->\n<Defs>\n'
            + "\n\n".join([tactical(), empty(), chamber_check(), rest()]) + "\n</Defs>\n")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
