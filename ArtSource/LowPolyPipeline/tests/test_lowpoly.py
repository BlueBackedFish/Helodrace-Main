"""python -m unittest discover -s ArtSource/LowPolyPipeline/tests   (no Blender or source files needed)"""
import json
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import lowpoly  # noqa: E402
import lp_core as lp  # noqa: E402

SPEC = lp.read_json(lowpoly.SPEC)


def cube(lo, hi):
    v = np.array([[x, y, z] for x in (0, 1) for y in (0, 1) for z in (0, 1)], float) * (np.array(hi) - lo) + lo
    f = [(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)]
    return v, np.array(f)


def model(name, lo, hi, tone, scale=.875):
    v, f = cube(lo, hi)
    ch = lp.rebake(v, f, lambda i, b: ["paint", tone], SPEC)
    return {"schema": 1, "spec": SPEC["name"], "name": name, "source_scale": scale, "rigs": [],
            "parts": [{"id": name, "group": name, "role": "equip", "rig": None, "op": "box", "triangles": 12, "v": v.tolist(), "charts": ch}]}


class LowPoly(unittest.TestCase):
    def graft(self, **options):
        with tempfile.TemporaryDirectory() as d:
            d = Path(d)
            (d / "models").mkdir()
            lp.write_model(d / "host.json", model("host", [-2, -2, 0], [2, 2, 1], 4))
            lp.write_model(d / "donor.json", model("donor", [0, 0, 0], [.6, .4, .3], options.pop("tone", 4), options.pop("scale", .875)))
            g = {"id": "g", "from": {"model": "donor.json", "parts": "."}, "to": [0, 0], **options}
            lp.write_json(d / "job.json", {"name": "t", "base": "host.json", "grafts": [g]})
            old, lowpoly.HERE = lowpoly.HERE, d
            try:
                rep = lowpoly.graft(d / "job.json")
                return rep, lp.read_model(d / "models/job/model.json")["parts"][-1]
            finally:
                lowpoly.HERE = old

    def test_seated_scaled_and_separated_from_host(self):
        rep, p = self.graft(scale=1.75)
        self.assertEqual(rep["errors"], [])
        v = np.array(p["v"])
        self.assertAlmostEqual(v[:, 2].min(), 1, 3)
        self.assertAlmostEqual(np.ptp(v[:, 0]), .3, 1)      # donor stored at twice the shared scale
        self.assertEqual(abs(p["graft"]["tone_gap"]), 1)    # same tone as the roof is shifted by one step

    def test_far_tone_is_pulled_in(self):
        self.assertLessEqual(abs(self.graft(tone=9)[1]["graft"]["tone_gap"]), 3)

    def test_floating_and_buried_are_errors(self):
        self.assertTrue(any("떠 있음" in e for e in self.graft(**{"raise": .2})[0]["errors"]))
        self.assertTrue(any("묻힘" in e for e in self.graft(**{"raise": -.25})[0]["errors"]))

    def test_unknown_scale_is_refused(self):
        with self.assertRaises(SystemExit):
            self.graft(scale=None)

    def test_glb_round_trip_keeps_place_colour_and_density(self):
        with tempfile.TemporaryDirectory() as d:
            m = model("a", [.5, -1, .2], [1.5, -.5, .7], 7)
            lp.export_glb(Path(d) / "a.glb", m, SPEC)
            p = lp.load_gltf(Path(d) / "a.glb")[0]
        self.assertTrue(np.allclose([p["v"].min(0), p["v"].max(0)], [[.5, -1, .2], [1.5, -.5, .7]], atol=1e-5))
        self.assertEqual({tuple(c) for c in p["c"].tolist()}, {tuple(SPEC["palette"]["paint"][7])})
        self.assertTrue(np.allclose(p["uvdens"][:, 0], 16, atol=.01))
        n = np.cross(*(p["v"][p["f"]][:, k] - p["v"][p["f"]][:, 0] for k in (1, 2)))
        self.assertEqual(len(p["f"]), 12)
        self.assertTrue((np.linalg.norm(n, axis=1) > 0).all())


if __name__ == "__main__":
    unittest.main()
