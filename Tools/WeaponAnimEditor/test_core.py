import math
import os
import sys
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import weapon_anim_core as core  # noqa: E402


class CoreTests(unittest.TestCase):
    def test_sampling_and_ease(self):
        keys = [{"t": 0, "v": 0, "ease": "linear"}, {"t": 1, "v": 10, "ease": "step"}, {"t": 2, "v": 20}]
        self.assertAlmostEqual(core.sample_keys(keys, 0.5, 0), 5)
        self.assertAlmostEqual(core.sample_keys(keys, 1.5, 0), 10)  # step holds
        self.assertAlmostEqual(core.sample_keys(keys, 9, 0), 20)
        self.assertEqual(core.sample_keys([], 1, 7), 7)

    def test_hierarchy_rotation_about_pivot(self):
        doc = core.new_document()
        doc["parts"] = [
            {"id": "a", "parent": "", "offset": [0, 0], "size": [10, 10], "pivot": [0, 0], "layer": 0},
            {"id": "b", "parent": "a", "offset": [10, 0], "size": [10, 10], "pivot": [0, 0], "layer": 0}]
        pose = {"a": {"x": 0, "y": 0, "rot": 90, "alpha": 1}, "b": {"x": 0, "y": 0, "rot": 0, "alpha": 0.5}}
        mats, alphas = core.world_matrices(doc, pose)
        x, y = core.mat_apply(mats["b"], 0, 0)  # clockwise on screen: +x axis turns to +y
        self.assertAlmostEqual(x, 0, places=6)
        self.assertAlmostEqual(y, 10, places=6)
        self.assertAlmostEqual(alphas["b"], 0.5)

    def test_matrix_inverse(self):
        m = (math.cos(0.3), math.sin(0.3), -math.sin(0.3), math.cos(0.3), 5, -2)
        p = core.mat_apply(core.mat_inv(m), *core.mat_apply(m, 3, 4))
        self.assertAlmostEqual(p[0], 3)
        self.assertAlmostEqual(p[1], 4)

    def test_sample_file_valid_and_roundtrip(self):
        path = os.path.join(HERE, "samples", "pistol_demo.hdanim.json")
        doc = core.load(path)
        self.assertEqual([i for i in core.validate(doc) if i[0] == "error"], [])
        xml = core.export_xml(doc)
        import xml.etree.ElementTree as ET
        root = ET.fromstring(xml)
        self.assertEqual(root.tag, "Defs")
        self.assertIn("<channel>z</channel>", xml)
        tmp = path + ".rt"
        core.save(doc, tmp)
        try:
            self.assertEqual(core.load(tmp), doc)
        finally:
            os.remove(tmp)

    def test_validation_catches_problems(self):
        doc = core.new_document()
        doc["clips"][0]["tracks"].append({"part": "ghost", "channel": "x", "keys": [{"t": 0, "v": 0}]})
        doc["parts"][0]["parent"] = "nope"
        msgs = " ".join(m for lvl, m in core.validate(doc) if lvl == "error")
        self.assertIn("ghost", msgs)
        self.assertIn("nope", msgs)
        warns = " ".join(m for lvl, m in core.validate(core.new_document()) if lvl == "warn")
        self.assertIn("ammo_refill", warns)

    def test_loop_pop_warning(self):
        doc = core.new_document()
        c = core.new_clip("i", "idle", 2)
        c["tracks"].append({"part": "body", "channel": "y", "keys": [{"t": 0, "v": 0}, {"t": 2, "v": 5}]})
        doc["clips"] = [c]
        self.assertTrue(any("pop" in m for _l, m in core.validate(doc)))


if __name__ == "__main__":
    unittest.main()
