"""Read a family's dimensions.json and turn measured values into graph canvas pixels.

dimensions.json (one per family, ArtSource/<Family>Vector/dimensions.json):

{
  "family": "M1Rifle",
  "canvas_px": [2860, 620],
  "reference": {"overall_length": {"cm": 110.7}, "source": "..."},
  "legacy": {                                  # where the legacy art sits under the SVG
    "png": "Textures/Weapons/GreatWar/HD_m1garand.png",   # repo-relative, or absolute
    "span_px": [105, 1177],                    # legacy pixels covering the reference length
    "real": {"cm": 110.7},                     # real length of that span
    "anchor_legacy": [105, 640],               # a legacy pixel ...
    "anchor_canvas": "BUTT_X,BORE_Y"           # ... and the canvas point it lands on (datum names or numbers)
  },
  "datums": {                                  # names ending in _X are vertical lines, _Y horizontal
    "BUTT_X": 100,
    "MUZZLE_X": {"from": "BUTT_X", "cm": 110.7},
    "BORE_Y": {"px": 300, "source": "legacy"}
  },
  "edges": [                                   # outline edges that must sit on a datum (check_art)
    {"datum": "RECEIVER_TOP_Y", "side": "top", "parts": ["g_m1rifle_receiver", "g_m1rifle_handguard_rear"]},
    {"datum": "HANDGUARD_TOP_Y", "side": "top", "parts": ["g_m1rifle_receiver"], "span": [1309, 1360]}
  ],
  "cylinders": [                               # straight round sections drawn as side views
    {"part": "g_m1rifle_barrel", "x": [2300, 2650], "flatEnd": "right", "chamfer": 2}
  ],
  "poses": [                                   # animation end poses checked for holes
    {"name": "bolt_back", "move": {"g_m1rifle_bolt": [-80, 0]}, "rotate": {"g_m1rifle_trigger": [-13, 950, 300]}}
  ],
  "allowGaps": [["g_a", "g_b"]],               # part pairs allowed to show a gap between them
  "parts": {"g_m1rifle_receiver": {"method": "A", "notes": "..."}},
  "dims": {"bolt_travel": {"cm": 3.6, "source": "..."}}
}

A measured value is a number (canvas px) or a dict with one of px / cm / in / mm and optionally
"from" (another datum it is measured from) and "source" (where the number comes from;
"legacy" when it was read off the old art because no measurement was found).
"""
import json
import os

SCALE_PX_PER_CM = 24.04592
UNIT_CM = {"px": None, "cm": 1.0, "mm": 0.1, "in": 2.54}


def length_px(value):
    """Length of a measured value in canvas px (no 'from')."""
    if isinstance(value, (int, float)):
        return float(value)
    for unit, cm in UNIT_CM.items():
        if unit in value:
            return float(value[unit]) if cm is None else float(value[unit]) * cm * SCALE_PX_PER_CM
    raise ValueError("no length in %r" % (value,))


def scale_factor(span_px, real):
    """k: how much the legacy art must grow to reach the graph scale (24.04592 px/cm)."""
    legacy_px = abs(span_px[1] - span_px[0])
    return length_px(real) / legacy_px


class Dimensions:
    def __init__(self, path):
        self.path = path
        self.dir = os.path.dirname(os.path.abspath(path))
        with open(path, encoding="utf-8") as f:
            self.raw = json.load(f)
        self.family = self.raw["family"]
        self.canvas = tuple(self.raw["canvas_px"])
        self._datums = {}

    def datum(self, name):
        if name not in self._datums:
            spec = self.raw.get("datums", {})[name]
            if isinstance(spec, dict) and "from" in spec:
                base = self.datum(spec["from"])
                value = base + length_px({k: v for k, v in spec.items() if k != "from"})
            else:
                value = length_px(spec)
            self._datums[name] = value
        return self._datums[name]

    def datums(self):
        return {name: self.datum(name) for name in self.raw.get("datums", {})}

    def point(self, text):
        """'NAME_X,NAME_Y' or '12,34' -> canvas point."""
        x, y = [s.strip() for s in text.split(",")] if isinstance(text, str) else text
        return (self.datum(x) if isinstance(x, str) and not _number(x) else float(x),
                self.datum(y) if isinstance(y, str) and not _number(y) else float(y))

    def dim(self, name):
        return length_px(self.raw["dims"][name])

    def legacy_path(self, repo):
        png = self.raw["legacy"]["png"]
        return png if os.path.isabs(png) else os.path.normpath(os.path.join(repo, png))

    def legacy_placement(self):
        """(k, tx, ty): canvas = legacy * k + (tx, ty)."""
        leg = self.raw["legacy"]
        k = scale_factor(leg["span_px"], leg["real"])
        ax, ay = self.point(leg["anchor_canvas"])
        lx, ly = leg["anchor_legacy"]
        return k, ax - lx * k, ay - ly * k

    def part_meta(self):
        return self.raw.get("parts", {})


def _number(s):
    try:
        float(s)
        return True
    except ValueError:
        return False
