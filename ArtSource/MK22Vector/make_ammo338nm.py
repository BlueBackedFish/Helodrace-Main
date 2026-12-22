"""Draw the .338 Norma Magnum round, bundle, fired case and loading editor's copy with make_ammo300nm.py's setup.

Both cartridges come from the same shortened .416 Rigby case (rim 14.93, base 14.87, case 63.30, overall 93.50 mm), so
they share scale, base line and texture rectangle; the .338 has the wider neck and bullet.

    python -P ArtSource/MK22Vector/make_ammo338nm.py
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import make_ammo300nm as base  # noqa: E402

m = base.m
# mm: base 14.87, shoulder 14.50, neck 9.40, bullet 8.60. The neck length (8.6) and shoulder angle (22 degrees a side) are
# estimated: published only as slightly longer and slightly sharper than the .338 Lapua's.
m.P1, m.P2, m.H1, m.G1 = 14.87, 14.50, 9.40, 8.60
m.L2 = m.L3 - 8.6
m.L1 = m.L2 - (m.P2 - m.H1) / 2 / math.tan(math.radians(22))
m.CASE = [(0, m.R1 / 2 - m.chamf), (m.f, m.R1 / 2), (m.Rr, m.R1 / 2), (m.Rr, m.E1 / 2), (m.Rr + m.e, m.E1 / 2),
          (m.E, m.P1 / 2), (m.L1, m.P2 / 2), (m.L2, m.H1 / 2), (m.L3, m.H1 / 2)]

if __name__ == "__main__":
    base.main("338NM", "NM338")
