"""Write the MP5 clips (GraphAnims_MP5.xml): tactical and empty magazine changes, a chamber check and a rest.

Empty change, as the operator's manual teaches it: the left hand draws the cocking handle all the way back and turns it
up into the notch, changes the magazine, then slaps the handle down so the bolt runs home. The bolt does not stay back
by itself on an empty magazine, so it is closed when the clip starts. The handle stands on the left side of the gun.

The left hand's keys follow from the magazine's: it holds the magazine at GRAB while it is in the hand. The magazine
leaves along the slanted well before it turns; WELL is the way out for the whole depth of the well.

    python -I ArtSource/MP5Vector/build_anims.py
"""
import math
import os

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "Animations", "GraphAnims_MP5.xml")
TRAVEL = 187.6           # frame carrierTravel, canvas px
NOTCH = -6               # the handle's rise as it turns up into the notch
MAG_PIVOT = (1205, 430)  # feed lips
WELL = (34, 185, 7)      # x, y and turn of the magazine clear of the well: its curve swings it round as it leaves
GRAB = (1254, 680)       # where the left hand holds the magazine; low on the 30-round body, over the 15-round one's floor
SUPPORT = (1500, 432)    # left hand at rest under the handguard
GRIP = (818, 625)        # right hand on the grip
HANDLE = (1562, 296)     # cocking handle, forward
POUCH = (-520, 560)      # magazine offset at the shooter's side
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
        "    <defName>HDGA_MP5_%s</defName>" % name, "    <label>%s</label>" % label, "    <family>MP5</family>",
        "    <kind>%s</kind>" % kind, "    <variant>%s</variant>" % variant if variant else "",
        "    <length>%g</length>" % length, "    <weight>%g</weight>" % weight,
        "    <tracks>", *tracks, "    </tracks>",
        "    <events>\n%s\n    </events>" % ev if ev else "",
        "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>"] if x)


def magazine_change(out, away, fresh_from, seat, hand_before, hand_after, drop=False):
    """Magazine and left-hand tracks: the old magazine leaves the well from ``out``, is gone at ``away``; a fresh spare:magazine
    shows from fresh_from, enters the well along the curved path and seats at ``seat``. drop: old mag falls instead of going to pouch."""
    w = WELL
    old = [(0, 0, 0, 0, LIN), (out, 0, 0, 0, LIN), (out + 0.2, *w, E if not drop else LIN)]
    old.append((away, 70, 760, 24, STEP) if drop else (away, POUCH[0], POUCH[1], 26, STEP))
    f = fresh_from
    fresh = [(f, POUCH[0], POUCH[1], 22, OUT_), (seat - 0.52, w[0] - 14, w[1] + 90, 10, E), (seat - 0.3, *w, LIN),
             (seat - 0.1, 2, 14, 0.5, LIN), (seat, 0, 0, 0, LIN)]
    tracks = [track("slot:magazine", c, [(k[0], k[i], k[4]) for k in old] + [(seat, 0, LIN)], MAG_PIVOT if c == "rot" else None)
              for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    tracks.append(track("slot:magazine", "visible", [(0, 1, STEP), (away, 0, STEP), (seat, 1, STEP)]))
    tracks.append(track("spare:magazine", "visible", [(0, 0, STEP), (f, 1, STEP), (seat, 0, STEP)]))
    tracks += [track("spare:magazine", c, [(0, fresh[0][i], STEP)] + [(k[0], k[i], k[4]) for k in fresh], MAG_PIVOT if c == "rot" else None)
               for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    taken = [] if drop else [(k[0], grab(*k[1:4]), k[4]) for k in old[1:]]
    held = [(k[0], grab(*k[1:4]), k[4]) for k in fresh]
    tracks += points("hand:left", hand_before + taken + held + hand_after)
    return tracks


def tactical():
    out, away, fresh, seat, tug, end = 0.5, 1.15, 1.45, 2.3, 2.55, 3.1
    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.4, -7, E), (seat - 0.05, -7, OUT_), (seat + 0.05, -9.5, E), (seat + 0.18, -6.5, E), (end, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.4, -10, E), (seat - 0.05, -10, OUT_), (seat + 0.05, -20, E), (tug, -8, E), (end, 0, LIN)])]
    tr += magazine_change(out, away, fresh, seat, [(0, SUPPORT, E)], [(tug, grab(0, 0, 0), E), (end - 0.08, SUPPORT, LIN)])
    tr.append(track("hand:left", "visible", [(0, 1, STEP), (away, 0, STEP), (fresh, 1, STEP)]))
    tr += points("hand:right", [(0, GRIP, LIN)])
    return clip("ReloadTactical", "MP5 tactical magazine change", "Reload", end + 0.1, tr,
                [(out, "MagOut"), (seat, "MagIn"), (seat, "Refill")], "Tactical")


def empty():
    reach, back, lock = 0.32, 0.62, 0.74      # hand on the handle, fully drawn, turned up into the notch
    out, away, fresh, seat, tug = 1.12, 1.6, 1.8, 2.62, 2.84
    raised, slap = 3.2, 3.32
    end = 4.0
    rear = (HANDLE[0] - TRAVEL, HANDLE[1])
    tr = [track("weapon", "rot", [(0, 0, OUT_), (reach, -6, E), (back, -9, E), (lock, -7, E), (seat - 0.05, -7, OUT_), (seat + 0.05, -9.5, E),
                                  (tug, -6.5, E), (slap, -6, OUT_), (slap + 0.07, -2.5, E), (end - 0.1, 0, LIN)]),
          track("weapon", "x", [(0, 0, LIN), (reach, 0, E), (back, -16, E), (lock + 0.08, 0, LIN), (slap, 0, OUT_), (slap + 0.08, 12, E), (slap + 0.3, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (reach, -10, E), (seat - 0.05, -10, OUT_), (seat + 0.05, -20, E), (tug, -8, LIN), (slap, -8, OUT_),
                                (slap + 0.06, 4, E), (end - 0.1, 0, LIN)])]
    before = [(0, SUPPORT, E), (reach, HANDLE, E), (back, rear, E), (lock, (rear[0], rear[1] - 12), E),
              (out - 0.06, grab(0, 0, 0), LIN), (out + 0.14, grab(WELL[0], WELL[1] * 0.75, WELL[2]), E), (away, (760, 900), STEP)]
    after = [(tug, grab(0, 0, 0), E), (raised, (rear[0] + 12, rear[1] - 120), IN), (slap, (rear[0] + 4, rear[1] - 8), OUT_),
             (slap + 0.12, (rear[0] + 40, rear[1] + 70), E), (end - 0.1, SUPPORT, LIN)]
    tr += magazine_change(out, away, fresh, seat, before, after, drop=True)
    tr.append(track("hand:left", "visible", [(0, 1, STEP), (away, 0, STEP), (fresh, 1, STEP)]))
    tr += points("hand:right", [(0, GRIP, LIN)])
    # the handle draws the bolt with it; it stays in the notch until it is struck, then both run forward
    tr.append(track("pose", "handle", [(0, 0, LIN), (reach, 0, E), (back, 1, LIN), (slap, 1, IN), (slap + 0.09, 0.06, LIN), (slap + 0.12, 0, LIN)]))
    tr.append(track("slot:charging_handle", "y", [(0, 0, LIN), (back, 0, E), (lock, NOTCH, LIN), (slap - 0.02, NOTCH, LIN), (slap, 0, LIN)]))
    return clip("ReloadEmpty", "MP5 empty magazine change", "Reload", end, tr,
                [(out, "MagOut"), (out, "MagDrop"), (seat, "MagIn"), (seat, "Refill"), (slap, "BoltRelease"), (slap + 0.12, "RoundChambered")], "Empty")


def chamber_check():
    part = 0.42
    drawn = (HANDLE[0] - part * TRAVEL, HANDLE[1])
    tr = [track("weapon", "rot", [(0, 0, E), (0.5, -6, E), (1.7, -6, E), (2.5, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.5, -10, E), (1.7, -10, E), (2.5, 0, LIN)])]
    tr += points("hand:right", [(0, GRIP, LIN)])
    tr += points("hand:left", [(0, SUPPORT, E), (0.55, HANDLE, E), (0.9, drawn, LIN), (1.5, drawn, E), (1.72, HANDLE, E), (2.4, SUPPORT, LIN)])
    tr.append(track("pose", "handle", [(0, 0, LIN), (0.55, 0, E), (0.9, part, LIN), (1.5, part, E), (1.72, 0, LIN)]))
    return clip("ChamberCheck", "MP5 chamber check", "Idle", 2.6, tr)


def rest():
    tr = [track("weapon", "rot", [(0, 0, E), (0.7, 14, E), (2.4, 15, E), (3.1, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.7, 24, E), (2.4, 26, E), (3.1, 0, LIN)])]
    tr += points("hand:left", [(0, SUPPORT, LIN)]) + points("hand:right", [(0, GRIP, LIN)])
    return clip("LowRest", "MP5 lowered rest", "Idle", 3.2, tr, weight=0.8)


def main():
    text = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/MP5Vector/build_anims.py. Edit the script, not this file. -->\n<Defs>\n'
            + "\n\n".join([tactical(), empty(), chamber_check(), rest()]) + "\n</Defs>\n")
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", OUT)


if __name__ == "__main__":
    main()
