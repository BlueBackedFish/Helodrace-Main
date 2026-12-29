"""M1874: the loading clip (Defs/WildWest/ModularGraph/Animations/GraphAnims_M1874.xml), computed from the model's action.

    python -I -B ArtSource/M1874Vector/build_anims.py

A falling-block single shot has nothing to work between shots: every shot is followed by the whole of this clip.
Hammer from the firing pin to half cock, finger lever swung down (the block drops, the case is thrown out at the end),
a cartridge slid nose down over the block into the chamber, lever up, hammer to full cock.

The breechblock is the part in the ``magazine`` slot, so that a ``slot:magazine`` track can drop it straight down its
mortise; its height follows the lever through the link, solved from the model's pins. The hammer is a BoltHandle layer
drawn at full cock and turned forward by ``lift`` (1 = down on the firing pin): the engine's Hammer motion always turns
90 degrees, and this hammer only 51.
"""
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(REPO, "Defs", "WildWest", "ModularGraph", "Animations", "GraphAnims_M1874.xml")

PX = 24.05
LEVER_DEG = 95.0             # the block's top (19.96 cm up) then just clears the case rim's lower edge (17.32)
HALF_COCK = 37.0 / 51.0      # lift: half cock stands 14 degrees off the firing pin, full cock 51
PIVOT, LOWER, UPPER = (0.2942, 14.4763), (1.5143, 15.9426), (2.7215, 16.8466)   # lever pin, link pins (model cm)


def canvas(x, up):
    return 100 + (44.8268 - x) * PX, 182 + (18.1624 - up) * PX


def block_drop(deg):
    """Canvas px the breechblock has dropped with the lever swung down ``deg``: its link pin stays in the mortise."""
    t = math.radians(-deg)
    x, y = LOWER[0] - PIVOT[0], LOWER[1] - PIVOT[1]
    lx, ly = PIVOT[0] + x * math.cos(t) - y * math.sin(t), PIVOT[1] + x * math.sin(t) + y * math.cos(t)
    link = math.hypot(UPPER[0] - LOWER[0], UPPER[1] - LOWER[1])
    return max(0.0, UPPER[1] - (ly + math.sqrt(link ** 2 - (UPPER[0] - lx) ** 2))) * PX


def smooth(x):
    return x * x * (3 - 2 * x)


GRIP, SPUR, BOW, FOREND = (872, 312), (925, 160), (950, 390), (1500, 262)
LP = canvas(*PIVOT)


def on_lever(share):
    a = math.radians(-LEVER_DEG * share)
    x, y = BOW[0] - LP[0], BOW[1] - LP[1]
    return LP[0] + x * math.cos(a) - y * math.sin(a), LP[1] + x * math.sin(a) + y * math.cos(a)


OPEN, SHUT = (0.18, 0.30), (0.70, 0.81)
lever, drop, hand = [(0, 0)], [(0, 0)], [(0, *GRIP, "EaseInOut"), (0.05, *SPUR, "EaseInOut"), (0.11, 912, 172, "EaseInOut")]
for (t0, t1), closing in ((OPEN, False), (SHUT, True)):
    n = 10
    for i in range(n + 1):
        s = smooth(i / n)
        s = 1 - s if closing else s
        t = t0 + (t1 - t0) * i / n
        lever.append((t, s))
        drop.append((t, block_drop(LEVER_DEG * s)))
        hand.append((t, *on_lever(s), "EaseInOut" if i == n else ""))
    if not closing:
        # to the belt for a cartridge, up to the breech, along the block into the chamber, back to the lever
        hand += [(0.40, 960, 430, "EaseInOut"), (0.50, 1008, 112, "EaseInOut"), (0.56, 1028, 153, "EaseIn"), (0.62, 1118, 158, "EaseOut")]
hand += [(0.86, 912, 172, "EaseInOut"), (0.92, 890, 190, "EaseInOut"), (1, *GRIP, "")]
#        t, centre of the cartridge, nose-down turn
ROUND = [(0.40, 990, 420, 0, "EaseInOut"), (0.50, 1058, 118, 28, "EaseInOut"), (0.56, 1086, 162, 14, "EaseIn"), (0.62, 1219, 182, 0, "")]


def track(target, channel, keys):
    body = "".join("<li>%g %g%s</li>" % (round(k[0], 4), round(k[1], 3), " " + k[2] if len(k) > 2 and k[2] else "") for k in keys)
    return "      <li><target>%s</target><channel>%s</channel>\n        <keys>%s</keys></li>\n" % (target, channel, body)


def main():
    tracks = track("hand:right", "x", [(t, x, e) for t, x, y, e in hand]) + track("hand:right", "y", [(t, y, e) for t, x, y, e in hand])
    tracks += track("hand:left", "x", [(0, FOREND[0])]) + track("hand:left", "y", [(0, FOREND[1])])
    for i, ch in enumerate(("x", "y", "rot")):
        tracks += track("hand:round", ch, [(k[0], k[1 + i], k[4]) for k in ROUND])
    tracks += track("hand:round", "visible", [(0, 0, "Step"), (0.40, 1, "Step"), (0.62, 0, "Step")])
    tracks += track("pose", "lift", [(0, 1), (0.06, 1, "EaseInOut"), (0.12, HALF_COCK), (0.86, HALF_COCK, "EaseInOut"), (0.92, 0)])
    tracks += track("pose", "lever", lever) + track("slot:magazine", "y", drop)
    tracks += track("weapon", "rot", [(0, 0, "EaseOut"), (0.06, -8, "EaseInOut"), (0.30, -10.5, "EaseInOut"), (0.40, -8, "EaseInOut"),
                                      (0.62, -6.5, "EaseInOut"), (0.70, -8, "EaseInOut"), (0.81, -4.5, "EaseOut"), (0.88, -7, "EaseInOut"), (1, 0)])
    tracks += track("weapon", "y", [(0, 0, "EaseOut"), (0.06, -10, "EaseInOut"), (0.30, -14, "EaseInOut"), (0.40, -10, "EaseInOut"),
                                    (0.62, -13, "EaseInOut"), (0.81, -6, "EaseOut"), (0.88, -9, "EaseInOut"), (1, 0)])
    xml = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Written by ArtSource/M1874Vector/build_anims.py: half cock, lever down (the '
           'breechblock drops, the case is thrown out), a round into the chamber, lever up, full cock. -->\n<Defs>\n'
           '  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>\n    <defName>HDGA_M1874_Reload</defName>\n'
           '    <label>M1874 loading</label>\n    <family>M1874</family>\n    <kind>Reload</kind>\n    <length>1</length>\n'
           '    <tracks>\n%s    </tracks>\n    <events>\n      <li><t>0.29</t><name>Eject</name></li>\n'
           '      <li><t>0.62</t><name>RoundIn</name></li>\n      <li><t>0.81</t><name>RoundChambered</name></li>\n    </events>\n'
           '  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>\n</Defs>\n' % tracks)
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as f:
        f.write(xml)
    print("block drop %.1f px, lever pin %.1f,%.1f" % (block_drop(LEVER_DEG), *LP))


if __name__ == "__main__":
    main()
