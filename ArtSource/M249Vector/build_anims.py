"""Write the M249 clips (GraphAnims_M249.xml): a box change with rounds left, a full loading of an empty gun, and a rest.

Order of work as the operator's manual gives it: the bolt is drawn back and the handle pushed forward again, the cover is
raised, the box hung, the belt laid on the tray and the cover pressed shut. The right hand leaves the grip for the handle and
the cover, the left hand works the box and the belt. Hand keys follow from the part they hold, so they cannot drift apart.

    python -B -P ArtSource/M249Vector/build_anims.py
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from build_defs import FIRING_HAND as GRIP, HINGE, TRAVEL  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "Animations", "GraphAnims_M249.xml")
OPEN = 85                # degrees the cover stands up from the tray (clockwise on screen: its rear end rises)
LATCH = (800, 200)       # right hand on the latches at the cover's rear end
HANDLE = (1345, 262)     # right hand on the charging handle, forward
SUPPORT = (1600, 430)    # left hand under the handguard
BOX = (1283, 600)        # left hand on the box
BELT = (1283, 205)       # left hand on the belt's first rounds
AWAY = (-340, 560)       # the box at the shooter's side
E, IN, OUT_, STEP, LIN = "EaseInOut", "EaseIn", "EaseOut", "Step", ""


def cover_point(deg):
    """The latch end of the cover, turned by deg about the hinge."""
    a = math.radians(deg)
    dx, dy = LATCH[0] - HINGE[0], LATCH[1] - HINGE[1]
    return (HINGE[0] + dx * math.cos(a) - dy * math.sin(a), HINGE[1] + dx * math.sin(a) + dy * math.cos(a))


def track(target, channel, keys, pivot=None):
    ks = "".join("<li>%g %g%s</li>" % (round(t, 3), round(v, 2), " " + e if e else "") for t, v, e in keys)
    pv = "<pivot>%g,%g</pivot>" % pivot if pivot else ""
    return "      <li>\n        <target>%s</target><channel>%s</channel>%s\n        <keys>%s</keys>\n      </li>" % (target, channel, pv, ks)


def points(target, keys):
    """keys (t, (x, y), ease)"""
    return [track(target, c, [(t, p[i], e) for t, p, e in keys]) for i, c in enumerate("xy")]


def clip(name, label, kind, length, tracks, events=(), variant=None, weight=1.0):
    ev = "\n".join("      <li><t>%g</t><name>%s</name></li>" % (round(t, 3), n) for t, n in events)
    return "\n".join(x for x in [
        "  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>",
        "    <defName>HDGA_M249_%s</defName>" % name, "    <label>%s</label>" % label, "    <family>M249</family>",
        "    <kind>%s</kind>" % kind, "    <variant>%s</variant>" % variant if variant else "",
        "    <length>%g</length>" % length, "    <weight>%g</weight>" % weight,
        "    <tracks>", *tracks, "    </tracks>",
        "    <events>\n%s\n    </events>" % ev if ev else "",
        "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>"] if x)


def arc(t0, t1, a, b, n=5):
    """The hand on the cover's end while it swings from a to b degrees between t0 and t1, eased as the cover is."""
    ease = lambda x: x * x * (3 - 2 * x)
    return [(t0 + (t1 - t0) * k / n, cover_point(a + (b - a) * ease(k / n)), LIN) for k in range(n + 1)]


def reload(name, label, variant, empty):
    s = 1.35 if empty else 0.0          # the empty gun is cocked first
    lift, up = s + 0.5, s + 0.95        # cover off its latch, cover standing
    out, gone = s + 1.35, s + 1.85      # box off its catch, box out of sight
    fresh, seat = s + 2.4, s + 3.35     # fresh box in the hand, box on its catch
    take, laid = s + 3.7, s + 4.4       # belt end taken from the box, belt on the tray
    down, shut = s + 4.95, s + 5.35     # cover swung down, cover latched
    end = s + 6.2

    right = [(0, GRIP, E)]
    if empty:
        back = (HANDLE[0] - TRAVEL, HANDLE[1])
        right += [(0.4, HANDLE, E), (0.8, back, E), (0.92, back, E), (1.2, HANDLE, E)]
    right += arc(lift, up, 0, OPEN) + [(up + 0.15, cover_point(OPEN), E), (up + 0.75, GRIP, E), (laid - 0.4, GRIP, E)]
    right[-4] = (up, cover_point(OPEN), E)
    right += arc(down - 0.0, shut, OPEN, 0) + [(shut + 0.2, LATCH, E), (end - 0.1, GRIP, LIN)]

    old_box = [(0, (0, 0), LIN), (out, (0, 0), LIN), (out + 0.2, (0, 110), E), (gone, AWAY, STEP)]
    new_box = [(fresh, AWAY, OUT_), (seat - 0.4, (0, 150), E), (seat - 0.1, (0, 22), LIN), (seat, (0, 0), LIN)]
    held = [(t, (BOX[0] + p[0], BOX[1] + p[1]), e) for t, p, e in old_box[1:] + new_box]
    # an empty gun has only the last link on its tray: it is swept off as the box comes away
    belt = [(0, (0, 0), LIN), (take, (0, 150), OUT_), (laid - 0.3, (0, -46), E), (laid, (0, 0), LIN)]
    left = [(0, SUPPORT, E)] + held + [(seat + 0.08, BOX, E), (take, (BELT[0], BELT[1] + 150), OUT_), (laid - 0.3, (BELT[0], BELT[1] - 46), E),
                                       (laid, BELT, E), (laid + 0.15, BELT, E), (laid + 0.6, SUPPORT, LIN)]

    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.35, -4, E)] + ([(0.8, -5.5, E), (1.2, -3.5, E)] if empty else [])
                + [(seat - 0.05, -4, OUT_), (seat + 0.07, -5.5, E), (seat + 0.25, -4, E), (shut - 0.02, -4, OUT_), (shut + 0.08, -2, E), (shut + 0.24, -3.4, E), (end, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.35, -8, E), (seat - 0.05, -8, OUT_), (seat + 0.07, -18, E), (seat + 0.25, -8, E),
                                (shut - 0.02, -8, OUT_), (shut + 0.08, 4, E), (shut + 0.24, -6, E), (end, 0, LIN)])]
    if empty:
        tr.append(track("weapon", "x", [(0, 0, LIN), (0.4, 0, E), (0.8, -20, E), (0.92, -20, E), (1.2, 10, E), (1.4, 0, LIN)]))
    tr.append(track("slot:top_cover", "rot", [(0, 0, LIN), (lift, 0, E), (up, OPEN, E), (down, OPEN, E), (shut, 0, LIN)], HINGE))
    tr += points("slot:magazine", old_box + [(seat, (0, 0), LIN)])
    tr.append(track("slot:magazine", "visible", [(0, 1, STEP), (gone, 0, STEP), (seat, 1, STEP)]))
    tr.append(track("spare:magazine", "visible", [(0, 0, STEP), (fresh, 1, STEP), (seat, 0, STEP)]))
    tr += points("spare:magazine", [(0, AWAY, STEP)] + new_box)
    tr += [track("slot:belt", "y", [(t, p[1], e) for t, p, e in belt]),
           track("slot:belt", "visible", [(0, 1, STEP), (out if empty else gone, 0, STEP), (take, 1, STEP)])]
    tr += points("hand:left", left) + [track("hand:left", "visible", [(0, 1, STEP), (gone, 0, STEP), (fresh, 1, STEP)])]
    tr += points("hand:right", right)
    if empty:
        tr += [track("pose", "handle", [(0, 0, LIN), (0.4, 0, E), (0.8, 1, E), (0.92, 1, E), (1.2, 0, LIN)]),
               track("pose", "carrier", [(0, 0, LIN), (0.4, 0, E), (0.8, 1, LIN), (end, 1, LIN)])]
    else:                               # the bolt stays on the sear, whatever the round count says meanwhile
        tr.append(track("pose", "carrier", [(0, 1, LIN), (end, 1, LIN)]))
    events = ([(0.8, "BoltRelease")] if empty else []) + [(out, "MagOut"), (seat, "MagIn"), (laid, "Refill")]
    return clip(name, label, "Reload", round(end, 2), tr, events, variant)


def rest():
    tr = [track("weapon", "rot", [(0, 0, E), (0.8, 8, E), (2.6, 9, E), (3.5, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.8, 24, E), (2.6, 26, E), (3.5, 0, LIN)])]
    return clip("LowRest", "M249 lowered rest", "Idle", 3.6, tr + points("hand:left", [(0, SUPPORT, LIN)]) + points("hand:right", [(0, GRIP, LIN)]), weight=0.8)


def main():
    clips = [reload("ReloadTactical", "M249 belt box change", "Tactical", False), reload("ReloadEmpty", "M249 loading from empty", "Empty", True), rest()]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/M249Vector/build_anims.py. Edit the script, not this file. -->\n<Defs>\n'
                + "\n\n".join(clips) + "\n</Defs>\n")
    print("wrote", OUT)


if __name__ == "__main__":
    main()
