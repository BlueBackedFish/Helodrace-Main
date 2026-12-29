"""Writes Defs/GreatWar/ModularGraph/Animations/GraphAnims_Auto5.xml: the Auto-5's tactical and empty loading.

    python -I -B ArtSource/Auto5Vector/build_anims.py

Canvas points are those of GraphParts_Auto5.xml (bore y 95, tube axis y 175). While shells are loaded one at a time the
game reads the clip at (rounds in the gun + share of the next) / capacity, so every shell has a quarter of the clip and
starts and ends with the hand at the pouch. Loose shells are drawn under the receiver and the fore-end
(loadRoundLayer), so they vanish into the loading port by themselves.

Empty (maker's manual, Auto-5 Magnum): the bolt stands open after the last shot; the first shell is thrust up into the
receiver and fully forward, jumps back onto the carrier when the thumb lets go, is lifted, and the bolt runs home
behind it. The other shells go into the tube, as they all do when a shell is still in the chamber.
"""
import os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Defs", "GreatWar", "ModularGraph", "Animations", "GraphAnims_Auto5.xml")
NS = "Helodrace.ModernWar.ModularGraph."
SHELLS, STEP = 4, 1.25                  # tube capacity, seconds of clip per shell
GRIP, FORE = (880, 211), (1720, 201)    # hands at rest
POUCH, PORT = (1225, 345), (1275, 175)  # shell in the hand below the gun; shell level with the tube, in the port
TUBE_X, LIFTED = 1450, (1262, 98)       # shell pushed into the tube; shell on the raised carrier behind the chamber
HELD = 0.85                             # GraphWeaponAnimator.HoldOpenTravel


def build(empty):
    # Per-round loading: 0..0.20 tilt into loading pose, 0.20..0.92 one shell into port (RoundIn at 0.72), 0.92..end return / bolt release
    hx = [(0, GRIP[0], "EaseInOut"), (0.20, POUCH[0] - 30, "EaseInOut"), (0.45, PORT[0] - 35, "EaseInOut"),
          (0.58, PORT[0] - 20, "EaseIn"), (0.72, PORT[0] + 45, "EaseInOut"), (0.92, POUCH[0] - 30, "EaseInOut")]
    hy = [(0, GRIP[1], "EaseInOut"), (0.20, POUCH[1] + 32, "EaseInOut"), (0.45, 290, "EaseInOut"),
          (0.58, 228, ""), (0.72, 224, "EaseInOut"), (0.92, POUCH[1] + 32, "EaseInOut")]
    rx = [(0.20, POUCH[0], "EaseInOut"), (0.45, PORT[0] - 10, "EaseInOut"), (0.58, PORT[0], "EaseIn"), (0.72, TUBE_X, "Step")]
    ry = [(0.20, POUCH[1], "EaseInOut"), (0.45, 256, "EaseInOut"), (0.58, PORT[1], ""), (0.74, PORT[1], "Step")]
    rr = [(0.20, -24, "EaseInOut"), (0.45, -10, "EaseInOut"), (0.58, 0, ""), (0.74, 0, "Step")]
    rv = [(0, 0, "Step"), (0.20, 1, "Step"), (0.72, 0, "Step")]
    rot = [(0, 0, "EaseOut"), (0.20, -9, "EaseInOut"), (0.58, -9, "EaseOut"), (0.72, -7, "EaseInOut"), (0.84, -9, "EaseInOut"), (0.92, -9, "EaseInOut")]
    wy = [(0, 0, "EaseOut"), (0.20, -12, "EaseInOut"), (0.58, -12, "EaseOut"), (0.72, -18, "EaseInOut"), (0.84, -12, "EaseInOut"), (0.92, -12, "EaseInOut")]
    events = [(0.72, "RoundIn")]
    extra = []
    if empty:
        end = 1.65
        hx += [(1.14, PORT[0] + 15, "EaseInOut"), (1.28, PORT[0] + 15, "EaseInOut"), (1.58, GRIP[0], "")]
        hy += [(1.14, 155, "EaseInOut"), (1.28, 155, "EaseInOut"), (1.58, GRIP[1], "")]
        rot += [(1.18, -9, "EaseOut"), (1.30, -6.2, "EaseInOut"), (end, 0, "")]
        wy += [(1.18, -12, "EaseOut"), (1.30, -8, "EaseInOut"), (end, 0, "")]
        extra.append(("weapon", "x", [(0, 0, ""), (1.18, 0, "EaseIn"), (1.28, 14, "EaseOut"), (1.55, 0, "")]))
        extra.append(("pose", "carrier", [(0, HELD, "Step"), (1.18, HELD, "EaseIn"), (1.28, 0, "")]))
        events += [(1.18, "BoltRelease"), (1.28, "RoundChambered")]
    else:
        end = 1.15
        hx.append((end, GRIP[0], ""))
        hy.append((end, GRIP[1], ""))
        rot.append((end, 0, ""))
        wy.append((end, 0, ""))
    tracks = [("weapon", "rot", rot), ("weapon", "y", wy)] + extra[:1] + [
              ("hand:right", "x", hx), ("hand:right", "y", hy),
              ("hand:left", "x", [(0, FORE[0], "")]), ("hand:left", "y", [(0, FORE[1], "")]),
              ("hand:round", "x", rx), ("hand:round", "y", ry), ("hand:round", "rot", rr), ("hand:round", "visible", rv)] + extra[1:]
    name, variant = ("ReloadEmpty", "Empty") if empty else ("ReloadTactical", "Tactical")
    label = "Auto-5 shotgun loading, bolt open" if empty else "Auto-5 shotgun topping up"
    s = ["  <%sGraphWeaponAnimDef>" % NS, "    <defName>HDGA_Auto5_%s</defName>" % name, "    <label>%s</label>" % label,
         "    <family>Auto5</family>", "    <kind>Reload</kind>", "    <variant>%s</variant>" % variant,
         "    <length>%g</length>" % end, "    <perRound>true</perRound>", "    <loopStart>0.2</loopStart>", "    <loopEnd>0.92</loopEnd>",
         "    <weight>1.0</weight>", "    <tracks>"]
    for target, channel, keys in tracks:
        ts = [q[0] for q in keys]
        assert ts == sorted(set(ts)), (name, target, channel, ts)
        s += ["      <li><target>%s</target><channel>%s</channel>" % (target, channel),
              "        <keys>%s</keys></li>" % "".join("<li>%g %g%s</li>" % (q[0], q[1], " " + q[2] if q[2] else "") for q in keys)]
    s.append("    </tracks>")
    if events:
        s += ["    <events>"] + ["      <li><t>%g</t><name>%s</name></li>" % e for e in events] + ["    </events>"]
    return "\n".join(s + ["  </%sGraphWeaponAnimDef>" % NS])


if __name__ == "__main__":
    text = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Written by ArtSource/Auto5Vector/build_anims.py: shells loaded one at a '
            'time through the port under the receiver; from empty, the first one goes to the chamber and the open bolt closes '
            'behind it. -->\n<Defs>\n%s\n\n%s\n</Defs>\n' % (build(False), build(True)))
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("wrote", os.path.normpath(OUT))
