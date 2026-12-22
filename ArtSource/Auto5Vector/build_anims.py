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
    rx, ry, rr, rv = [], [], [], [(0, 0, "Step")]
    hx, hy = [(0, GRIP[0], "EaseInOut")], [(0, GRIP[1], "EaseInOut")]
    rot, wy = [(0, 0, "EaseOut")], [(0, 0, "EaseOut")]
    for i in range(SHELLS):
        t = i * STEP
        k = lambda u: round(t + u, 3)
        jump = empty and i == 0
        # the shell: out of the pouch, up into the port, forward into the tube
        rx += [(k(0.12), POUCH[0], "EaseInOut"), (k(0.45), PORT[0] - 10, "EaseInOut"), (k(0.62), PORT[0], "EaseIn"),
               (k(0.8), TUBE_X, "Step" if not jump else "EaseOut")]
        ry += [(k(0.12), POUCH[1], "EaseInOut"), (k(0.45), 256, "EaseInOut"), (k(0.62), PORT[1], "")]
        if not jump:
            ry.append((k(0.84), PORT[1], "Step"))   # level until it is out of sight
        rr += [(k(0.12), -24, "EaseInOut"), (k(0.45), -10, "EaseInOut"), (k(0.62), 0, ""), (k(1.18 if jump else 0.84), 0, "Step")]
        rv += [(k(0.12), 1, "Step"), (k(1.16 if jump else 0.82), 0, "Step")]
        # the hand under it: the thumb follows the shell to the front edge of the port and comes back
        hx += [(k(0.12), POUCH[0] - 30, "EaseInOut"), (k(0.45), PORT[0] - 35, "EaseInOut"), (k(0.62), PORT[0] - 20, "EaseIn"),
               (k(0.8), PORT[0] + 45, "EaseInOut")]
        hy += [(k(0.12), POUCH[1] + 32, "EaseInOut"), (k(0.45), 290, "EaseInOut"), (k(0.62), 228, ""), (k(0.8), 224, "EaseInOut")]
        if jump:
            # let go: back onto the carrier, lifted, and driven into the chamber by the closing bolt
            rx += [(k(0.92), LIFTED[0], ""), (k(1.04), LIFTED[0], "EaseIn"), (k(1.14), LIFTED[0] + 170, "Step")]
            ry += [(k(0.92), PORT[1], "EaseInOut"), (k(1.02), LIFTED[1], ""), (k(1.18), LIFTED[1], "Step")]
        if i < SHELLS - 1:
            hx.append((k(STEP), POUCH[0] - 30, "")), hy.append((k(STEP), POUCH[1] + 32, ""))
        else:
            hx.append((k(STEP), GRIP[0], "")), hy.append((k(STEP), GRIP[1], ""))
        a, b = (0.3, 0.45) if i == 0 else (0.0, 0.45)
        rot += [(k(a), -9, "EaseInOut"), (k(b), -9, "EaseOut"), (k(0.72), -7, "EaseInOut")]
        wy += [(k(a), -12, "EaseInOut"), (k(b), -12, "EaseOut"), (k(0.72), -18, "EaseInOut")]
        rot += [(k(1.0), -9, "EaseInOut")]
        wy += [(k(1.0), -12, "EaseInOut")]
        if jump:
            rot[-1:] = [(k(1.0), -9, "EaseOut"), (k(1.15), -6.5, "EaseInOut")]
    end = SHELLS * STEP
    rot.append((end, 0, "")), wy.append((end, 0, ""))
    tracks = [("weapon", "rot", rot), ("weapon", "y", wy), ("hand:right", "x", hx), ("hand:right", "y", hy),
              ("hand:left", "x", [(0, FORE[0], "")]), ("hand:left", "y", [(0, FORE[1], "")]),
              ("hand:round", "x", rx), ("hand:round", "y", ry), ("hand:round", "rot", rr), ("hand:round", "visible", rv)]
    events = []
    if empty:
        tracks.append(("weapon", "x", [(0, 0, ""), (1.06, 0, "EaseIn"), (1.14, 14, "EaseOut"), (1.4, 0, "")]))
        tracks.append(("pose", "carrier", [(0, HELD, "Step"), (1.04, HELD, "EaseIn"), (1.14, 0, "")]))
        events = [(1.04, "BoltRelease"), (1.14, "RoundChambered")]
    name, variant = ("ReloadEmpty", "Empty") if empty else ("ReloadTactical", "Tactical")
    label = "Auto-5 shotgun loading, bolt open" if empty else "Auto-5 shotgun topping up"
    s = ["  <%sGraphWeaponAnimDef>" % NS, "    <defName>HDGA_Auto5_%s</defName>" % name, "    <label>%s</label>" % label,
         "    <family>Auto5</family>", "    <kind>Reload</kind>", "    <variant>%s</variant>" % variant,
         "    <length>%g</length>" % end, "    <weight>1.0</weight>", "    <tracks>"]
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
