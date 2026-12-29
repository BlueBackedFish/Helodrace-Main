"""Write the Hi-Power clips (GraphAnims_HiPower.xml): tactical and empty magazine changes.

The magazine slides along the raked grip until its lips are clear (WELL). The magazine safety rubs on it, so an empty one
does not fall free: the left hand draws it out in both clips. The slide stays back after the last round; the right thumb
presses the slide stop on the far side, shown as a small shift of the right hand. The times are estimates.

    python -I ArtSource/HiPowerVector/build_anims.py
"""
import math
import os

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
OUT = os.path.join(REPO, "Defs", "ColdWar", "ModularGraph", "Animations", "GraphAnims_HiPower.xml")
MAG_PIVOT = (228, 160)   # feed lips
WELL = (-56, 250)        # the magazine's way until its lips are clear of the grip (slope 1.36 : 6.04 on the model)
GRAB = (186, 396)        # the held point: the floor plate
SUPPORT = (222, 274)     # left hand at rest over the shooting hand
GRIP = (196, 246)
STOP = (205, 236)        # right hand while its thumb presses the slide stop
POUCH = (-280, 200)      # magazine offset at the shooter's side
HOLD = 0.85              # GraphWeaponAnimator.HoldOpenTravel
E, IN, OUT_, STEP, LIN = "EaseInOut", "EaseIn", "EaseOut", "Step", ""


def grab(x, y, rot=0):
    """The held point of a magazine moved by (x, y) and turned by rot degrees about MAG_PIVOT."""
    a = math.radians(rot)
    dx, dy = GRAB[0] - MAG_PIVOT[0], GRAB[1] - MAG_PIVOT[1]
    return MAG_PIVOT[0] + dx * math.cos(a) - dy * math.sin(a) + x, MAG_PIVOT[1] + dx * math.sin(a) + dy * math.cos(a) + y


def track(target, channel, keys, pivot=None):
    ks = "".join("<li>%g %g%s</li>" % (t, round(v, 2), " " + e if e else "") for t, v, e in keys)
    pv = "<pivot>%d,%d</pivot>" % pivot if pivot else ""
    return "      <li><target>%s</target><channel>%s</channel>%s\n        <keys>%s</keys></li>" % (target, channel, pv, ks)


def points(target, keys):
    return [track(target, c, [(t, p[i], e) for t, p, e in keys]) for i, c in enumerate("xy")]


def magazine_change(out, away, fresh_from, seat, end):
    # Old magazine slides Linear along exact Hi-Power grip axis (WELL), then tucks to body pouch
    old = [(0, 0, 0, 0, LIN), (out, 0, 0, 0, LIN), (out + 0.24, *WELL, 0, E), (away, *POUCH, 22, STEP)]
    # Fresh magazine drawn from body pouch via spare:magazine -> aligned at WELL -> Linear up into grip
    fresh = [(fresh_from, *POUCH, 24, OUT_), (seat - 0.26, *WELL, 0, LIN), (seat, 0, 0, 0, LIN)]
    tracks = [track("slot:magazine", c, [(k[0], k[i], k[4]) for k in old] + [(seat, 0, LIN)], MAG_PIVOT if c == "rot" else None)
              for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    tracks.append(track("slot:magazine", "visible", [(0, 1, STEP), (away, 0, STEP), (seat, 1, STEP)]))
    tracks.append(track("spare:magazine", "visible", [(0, 0, STEP), (fresh_from, 1, STEP), (seat, 0, STEP)]))
    tracks += [track("spare:magazine", c, [(0, fresh[0][i], STEP)] + [(k[0], k[i], k[4]) for k in fresh], MAG_PIVOT if c == "rot" else None)
               for i, c in ((1, "x"), (2, "y"), (3, "rot"))]
    hand = [(0, SUPPORT, E)] + [(k[0], grab(*k[1:4]), k[4]) for k in old[1:]] + [(k[0], grab(*k[1:4]), k[4]) for k in fresh]
    tracks += points("hand:left", hand + [(seat + 0.12, grab(0, 0), E), (end - 0.05, SUPPORT, LIN)])
    tracks.append(track("hand:left", "visible", [(0, 1, STEP), (away, 0, STEP), (fresh_from, 1, STEP)]))
    return tracks


def tilt(ready, seat, last, end):
    """The gun tips up for the change and takes the slap of the seated magazine."""
    return [track("weapon", "rot", [(0, 0, OUT_), (ready, -8, E), (seat - 0.04, -8, OUT_), (seat + 0.05, -10.5, E), (seat + 0.18, -7.5, E), *last("rot"), (end, 0, LIN)]),
            track("weapon", "y", [(0, 0, OUT_), (ready, -10, E), (seat - 0.04, -10, OUT_), (seat + 0.05, -20, E), (seat + 0.18, -9, E), *last("y"), (end, 0, LIN)])]


def clip(name, label, variant, length, tracks, events):
    return "\n".join([
        "  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>",
        "    <defName>HDGA_HiPower_%s</defName>" % name, "    <label>%s</label>" % label, "    <family>HiPower</family>",
        "    <kind>Reload</kind>", "    <variant>%s</variant>" % variant, "    <length>%g</length>" % length, "    <weight>1</weight>",
        "    <tracks>", *tracks, "    </tracks>",
        "    <events>", *("      <li><t>%g</t><name>%s</name></li>" % e for e in events), "    </events>",
        "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>"])


def tactical():
    out, seat, end = 0.4, 1.65, 2.3
    tracks = tilt(0.26, seat, lambda c: [], end) + magazine_change(out, 0.86, 1.04, seat, end) + points("hand:right", [(0, GRIP, LIN)])
    return clip("ReloadTactical", "Hi-Power magazine change", "Tactical", end + 0.1, tracks, [(out, "MagOut"), (seat, "MagIn"), (seat, "Refill")])


def empty():
    out, seat, press, end = 0.34, 1.52, 1.92, 2.4
    snap = {"rot": [(press, -5, OUT_), (press + 0.08, -2, E)], "y": [(press, -7, E)]}
    tracks = tilt(0.22, seat, snap.get, end) + magazine_change(out, 0.76, 0.92, seat, end)
    tracks += points("hand:right", [(0, GRIP, LIN), (press - 0.14, GRIP, E), (press, STOP, LIN), (press + 0.08, STOP, E), (press + 0.25, GRIP, LIN)])
    tracks.append(track("pose", "carrier", [(0, HOLD, LIN), (press, HOLD, IN), (press + 0.08, 0.06, LIN), (press + 0.11, 0, LIN)]))
    return clip("ReloadEmpty", "Hi-Power empty magazine change", "Empty", end + 0.1, tracks,
                [(out, "MagOut"), (seat, "MagIn"), (seat, "Refill"), (press, "BoltRelease"), (press + 0.11, "RoundChambered")])


def main():
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/HiPowerVector/build_anims.py. Edit the script, not this file. -->\n<Defs>\n'
                + tactical() + "\n\n" + empty() + "\n</Defs>\n")
    print("wrote", OUT)


if __name__ == "__main__":
    main()
