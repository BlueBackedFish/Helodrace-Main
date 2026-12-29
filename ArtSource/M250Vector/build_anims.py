"""Write the M250 clips (GraphAnims_M250.xml): a pouch change with rounds left, the loading of an empty gun, and a rest.

The feed cover stays shut: the pouch goes on its latch and the end of its belt is pushed in from the left until it catches. An
empty gun is cocked first with the handle on the left, which goes forward again. The left hand does all of it. The times are
estimates.

    python3 -P ArtSource/M250Vector/build_anims.py
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from build_defs import GRIP_SEAT, TRAVEL, at  # noqa: E402

OUT = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "Animations", "GraphAnims_M250.xml")
GRIP = (GRIP_SEAT[0] + 82, GRIP_SEAT[1] + 38)       # right hand on the grip
SUPPORT = at(1480, 440)  # left hand under the forearm
HANDLE = at(940, 365)    # left hand on the charging handle, forward
HOLD = at(1094, 700)     # left hand on the pouch
TAB = at(1094, 262)      # left hand with the end of the belt at the feed tray
AWAY = (-420, 520)       # the pouch at the shooter's side
E, IN, OUT_, STEP, LIN = "EaseInOut", "EaseIn", "EaseOut", "Step", ""


def track(target, channel, keys):
    ks = "".join("<li>%g %g%s</li>" % (round(t, 3), round(v, 2), " " + e if e else "") for t, v, e in keys)
    return "      <li>\n        <target>%s</target><channel>%s</channel>\n        <keys>%s</keys>\n      </li>" % (target, channel, ks)


def points(target, keys):
    """keys (t, (x, y), ease)"""
    return [track(target, c, [(t, p[i], e) for t, p, e in keys]) for i, c in enumerate("xy")]


def clip(name, label, kind, length, tracks, events=(), variant=None, weight=1.0):
    ev = "\n".join("      <li><t>%g</t><name>%s</name></li>" % (round(t, 3), n) for t, n in events)
    return "\n".join(x for x in [
        "  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>",
        "    <defName>HDGA_M250_%s</defName>" % name, "    <label>%s</label>" % label, "    <family>M250</family>",
        "    <kind>%s</kind>" % kind, "    <variant>%s</variant>" % variant if variant else "",
        "    <length>%g</length>" % length, "    <weight>%g</weight>" % weight,
        "    <tracks>", *tracks, "    </tracks>",
        "    <events>\n%s\n    </events>" % ev if ev else "",
        "  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>"] if x)


def reload(name, label, variant, empty):
    s = 1.25 if empty else 0.0          # the empty gun is cocked first
    out, gone = s + 0.55, s + 1.1       # pouch off its latch, pouch out of sight
    fresh, seat = s + 1.5, s + 2.4      # fresh pouch in the hand, pouch on its latch
    take, push, fed = s + 2.55, s + 2.85, s + 3.15   # belt drawn from pouch, pushed into side slot, seated in feed tray
    end = s + 4.0
    old_pouch = [(out, (0, 0), LIN), (out + 0.2, (0, 130), E), (gone, AWAY, STEP)]
    new_pouch = [(fresh, AWAY, OUT_), (seat - 0.4, (0, 150), E), (seat - 0.1, (0, 24), LIN), (seat, (0, 0), LIN)]

    left = [(0, SUPPORT, E)]
    if empty:
        back = (HANDLE[0] - TRAVEL, HANDLE[1])
        left += [(0.4, HANDLE, E), (0.8, back, E), (0.9, back, E), (1.15, HANDLE, E)]
    left += [(t, (HOLD[0] + p[0], HOLD[1] + p[1]), e) for t, p, e in old_pouch + new_pouch]
    left += [(take, (HOLD[0], HOLD[1] - 110), OUT_), (push, (TAB[0], TAB[1] + 40), E), (fed, TAB, E), (fed + 0.12, TAB, E), (end - 0.1, SUPPORT, LIN)]

    tr = [track("weapon", "rot", [(0, 0, OUT_), (0.35, -4, E)] + ([(0.8, -5.5, E), (1.15, -4, E)] if empty else [])
                + [(seat - 0.05, -4, OUT_), (seat + 0.07, -5.5, E), (seat + 0.25, -4, E), (fed, -5, E), (end, 0, LIN)]),
          track("weapon", "y", [(0, 0, OUT_), (0.35, -8, E), (seat - 0.05, -8, OUT_), (seat + 0.07, -18, E), (seat + 0.25, -8, E), (end, 0, LIN)])]
    if empty:
        tr.append(track("weapon", "x", [(0, 0, LIN), (0.4, 0, E), (0.8, -20, E), (0.9, -20, E), (1.15, 10, E), (1.35, 0, LIN)]))
    tr += points("slot:magazine", [(0, (0, 0), LIN)] + old_pouch + [(seat, (0, 0), LIN)])
    tr.append(track("slot:magazine", "visible", [(0, 1, STEP), (gone, 0, STEP), (seat, 1, STEP)]))
    tr.append(track("spare:magazine", "visible", [(0, 0, STEP), (fresh, 1, STEP), (seat, 0, STEP)]))
    tr += points("spare:magazine", [(0, AWAY, STEP)] + new_pouch)
    # The belt is hidden while the pouch is swapped; once the fresh pouch is latched, the left hand pushes the belt up into the side feed window.
    tr += [track("slot:belt", "y", [(0, 0, LIN), (take, 140, OUT_), (push, 38, E), (fed, 0, LIN)]),
           track("slot:belt", "visible", [(0, 1, STEP), (out if empty else gone, 0, STEP), (take, 1, STEP)])]
    tr += points("hand:left", left) + [track("hand:left", "visible", [(0, 1, STEP), (gone, 0, STEP), (fresh, 1, STEP)])]
    tr += points("hand:right", [(0, GRIP, LIN)])
    if empty:
        tr += [track("pose", "handle", [(0, 0, LIN), (0.4, 0, E), (0.8, 1, E), (0.9, 1, E), (1.15, 0, LIN)]),
               track("pose", "carrier", [(0, 0, LIN), (0.4, 0, E), (0.8, 1, LIN), (end, 1, LIN)])]
    else:                               # the bolt stays on the sear, whatever the round count says meanwhile
        tr.append(track("pose", "carrier", [(0, 1, LIN), (end, 1, LIN)]))
    events = ([(0.8, "BoltRelease")] if empty else []) + [(out, "MagOut"), (seat, "MagIn"), (fed, "Refill")]
    return clip(name, label, "Reload", round(end, 2), tr, events, variant)


def rest():
    tr = [track("weapon", "rot", [(0, 0, E), (0.8, 8, E), (2.6, 9, E), (3.5, 0, LIN)]),
          track("weapon", "y", [(0, 0, E), (0.8, 24, E), (2.6, 26, E), (3.5, 0, LIN)])]
    return clip("LowRest", "M250 lowered rest", "Idle", 3.6, tr + points("hand:left", [(0, SUPPORT, LIN)]) + points("hand:right", [(0, GRIP, LIN)]), weight=0.8)


def main():
    clips = [reload("ReloadTactical", "M250 belt pouch change", "Tactical", False), reload("ReloadEmpty", "M250 loading from empty", "Empty", True), rest()]
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/M250Vector/build_anims.py. Edit the script, not this file. -->\n<Defs>\n'
                + "\n\n".join(clips) + "\n</Defs>\n")
    print("wrote", OUT)


if __name__ == "__main__":
    main()
