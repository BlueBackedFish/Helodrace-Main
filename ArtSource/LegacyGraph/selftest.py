"""Self-test for the legacy conversion tools (Docs/ModularWeapon_LegacyConversion_M1_P320.md, Step 1).

Builds a small made-up family in a temporary folder and runs the whole chain on it:
dimensions -> svg_scaffold -> trace_regions draft -> part groups -> svg_extract -> check_art.

The "bad" drawing carries the faults legacy art has: a 1 px gap between receiver and barrel, a barrel
whose top line slopes with a rounded (perspective) muzzle end, a stock whose top line steps 2 px off
the receiver's, and a receiver with nothing drawn under the moving bolt. check_art must report all
four kinds; the corrected drawing must pass. Also checks the scale factor, the draft layer being left
out of the export, and a nested part group being exported apart from its parent.

Usage:
    python -I ArtSource/LegacyGraph/selftest.py
"""
import json
import os
import sys
import tempfile
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import check_art  # noqa: E402
import trace_regions  # noqa: E402
from dimensions import Dimensions, scale_factor  # noqa: E402
from svg_extract import INK_NS, extract_family, label, q  # noqa: E402
from svg_scaffold import scaffold  # noqa: E402

FAMILY = "SelfTest"
RECEIVER = "#555555"
BOLT = "#999999"

PARTS = {
    "bad": """
  <g id="g_selftest_stock" inkscape:label="g_selftest_stock"><rect x="5" y="42" width="16" height="38" fill="#6a4430"/></g>
  <g id="g_selftest_receiver" inkscape:label="g_selftest_receiver">
    <path d="M20,40 H200 V80 H20 Z M120,44 H160 V56 H120 Z" fill="{r}" fill-rule="evenodd"/>
    <g id="g_selftest_bolt" inkscape:label="g_selftest_bolt"><rect x="120" y="44" width="40" height="12" fill="{b}"/></g>
  </g>
  <g id="g_selftest_barrel" inkscape:label="g_selftest_barrel">
    <path d="M201,50 L366,52 L366,68 L201,70 Z" fill="#393939"/><ellipse cx="366" cy="60" rx="6" ry="8" fill="#393939"/>
  </g>""",
    "good": """
  <g id="g_selftest_stock" inkscape:label="g_selftest_stock"><rect x="5" y="40" width="16" height="40" fill="#6a4430"/></g>
  <g id="g_selftest_receiver" inkscape:label="g_selftest_receiver">
    <rect x="20" y="40" width="180" height="40" fill="{r}"/>
    <g id="g_selftest_bolt" inkscape:label="g_selftest_bolt"><rect x="120" y="44" width="40" height="12" fill="{b}"/></g>
  </g>
  <g id="g_selftest_barrel" inkscape:label="g_selftest_barrel"><rect x="199" y="50" width="173" height="20" fill="#393939"/></g>""",
}

DIMS = {
    "family": FAMILY,
    "canvas_px": [400, 120],
    "reference": {"overall_length": {"px": 250}, "source": "made up for the self-test"},
    "legacy": {"png": None, "span_px": [10, 110], "real": {"px": 250},
               "anchor_legacy": [10, 20], "anchor_canvas": "BUTT_X,TOP_Y"},
    "datums": {"BUTT_X": 5, "TOP_Y": 40, "BORE_Y": {"from": "TOP_Y", "px": 20}},
    "edges": [{"datum": "TOP_Y", "side": "top", "parts": ["g_selftest_stock", "g_selftest_receiver"]}],
    "cylinders": [{"part": "g_selftest_barrel", "x": [215, 355], "flatEnd": "right", "chamfer": 0}],
    "poses": [{"name": "bolt_back", "move": {"g_selftest_bolt": [-30, 0]}}],
    "parts": {"g_selftest_stock": {"method": "A"}, "g_selftest_receiver": {"method": "A"},
              "g_selftest_bolt": {"method": "C"}, "g_selftest_barrel": {"method": "A", "notes": "test"}},
}


def legacy_png(path):
    """A rough little 'rifle' with a baked black outline, like the legacy single textures."""
    im = Image.new("RGBA", (120, 50), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rectangle((10, 20, 50, 36), fill=(0, 0, 0, 255))
    d.rectangle((12, 22, 48, 34), fill=(85, 85, 85, 255))
    d.rectangle((50, 24, 109, 30), fill=(0, 0, 0, 255))
    d.rectangle((50, 26, 107, 28), fill=(57, 57, 57, 255))
    im.save(path)


def make_svg(base_svg, out_svg, body):
    tree = ET.parse(base_svg)
    root = tree.getroot()
    parts = next(g for g in root.findall(q("g")) if label(g) == "parts")
    for child in list(parts):
        parts.remove(child)
    frag = ET.fromstring('<g xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="%s">%s</g>'
                         % (INK_NS, body.replace("{r}", RECEIVER).replace("{b}", BOLT)))
    for child in frag:
        parts.append(child)
    tree.write(out_svg, xml_declaration=True, encoding="utf-8")


def expect(cond, what):
    print(("ok   " if cond else "FAIL ") + what)
    return 0 if cond else 1


def main():
    errors = 0
    errors += expect(abs(scale_factor([105, 1177], {"cm": 110.7}) - 2.4832) < 1e-3, "M1 legacy scale factor k = 2.48")
    with tempfile.TemporaryDirectory() as tmp:
        png = os.path.join(tmp, "legacy.png")
        legacy_png(png)
        dims = dict(DIMS)
        dims["legacy"] = dict(DIMS["legacy"], png=png)
        dims_path = os.path.join(tmp, "dimensions.json")
        with open(dims_path, "w", encoding="utf-8") as f:
            json.dump(dims, f)
        d = Dimensions(dims_path)
        errors += expect(d.datum("BORE_Y") == 60, "datum measured from another datum")
        k, tx, ty = d.legacy_placement()
        errors += expect(abs(k - 2.5) < 1e-9 and abs(tx - (5 - 25)) < 1e-9 and abs(ty - (40 - 50)) < 1e-9,
                         "legacy art placed at k=2.5 on the anchor")

        base = os.path.join(tmp, "selftest.svg")
        scaffold(FAMILY, base, dims_path)
        scaffold(FAMILY, base, dims_path)  # refreshing must not duplicate layers or groups
        root = ET.parse(base).getroot()
        names = [label(g) for g in root.findall(q("g"))]
        errors += expect(names == ["ref_legacy", "ref_photo", "datums", "parts"], "scaffold layers %s" % names)

        rgba = trace_regions.strip_outline(trace_regions.load_rgba(png), 2)
        opaque = rgba[..., 3] >= 128
        pad = np.pad(opaque, 1, constant_values=False)
        rim = opaque & ~(pad[:-2, 1:-1] & pad[2:, 1:-1] & pad[1:-1, :-2] & pad[1:-1, 2:])
        # Inner black lines (where two legacy parts meet) stay, so a few dark pixels remain where such a line
        # reaches the stripped edge; the silhouette outline itself must be gone.
        dark = (rgba[..., :3][rim].max(axis=1) <= 40).mean() if rim.any() else 1.0
        errors += expect(dark < 0.05, "baked black outline stripped from the rim (%.1f%% of the rim still dark)" % (dark * 100))
        centres, _ = trace_regions.palette([rgba], 4)
        shapes = trace_regions.trace(rgba, centres)
        errors += expect(len(shapes) >= 2, "draft traced %d colour regions" % len(shapes))
        tree = ET.parse(base)
        trace_regions.write_draft(tree.getroot(), "legacy", shapes, k, tx, ty)
        tree.write(base, xml_declaration=True, encoding="utf-8")
        with open(os.path.join(tmp, "palette.json"), "w", encoding="utf-8") as f:
            json.dump({"colors": [{"hex": c} for c in (RECEIVER, BOLT, "#6a4430", "#393939")]}, f)

        results = {}
        for name, body in PARTS.items():
            svg = os.path.join(tmp, name + ".svg")
            make_svg(base, svg, body)
            out = os.path.join(tmp, name)
            manifest = extract_family(FAMILY, svg, out, os.path.join(out, "manifest.json"), dims_path=dims_path)
            print("--- check_art on the %s drawing" % name)
            results[name] = (manifest, check_art.run(FAMILY, os.path.join(out, "manifest.json"), dims_path,
                                                     os.path.join(out, "review")))

        manifest, bad = results["bad"]
        errors += expect(sorted(manifest["parts"]) == sorted(DIMS["parts"]), "every part group exported, drafts left out")
        errors += expect(manifest["legacyScale"] == 2.5 and manifest["parts"]["g_selftest_barrel"].get("notes") == "test",
                         "manifest carries the legacy scale and part notes")
        errors += expect(any(f.startswith("seam g_selftest_barrel | g_selftest_receiver") or
                             f.startswith("seam g_selftest_receiver | g_selftest_barrel") for f in bad), "1 px seam gap caught")
        errors += expect(any(f.startswith("edge TOP_Y top: g_selftest_stock") for f in bad), "stepped top line caught")
        errors += expect(any("not parallel" in f for f in bad), "sloping barrel line caught")
        errors += expect(any("end face" in f for f in bad), "rounded muzzle end caught")
        errors += expect(any(f.startswith("pose bolt_back") for f in bad), "hole under the moving bolt caught")
        errors += expect(not any("g_selftest_receiver" in f and f.startswith("edge") for f in bad),
                         "receiver on its datum not reported")

        manifest, good = results["good"]
        errors += expect(not good, "corrected drawing passes (%d failures)" % len(good))
        rec = manifest["parts"]["g_selftest_receiver"]
        image = Image.open(os.path.join(tmp, "good", rec["file"])).convert("RGBA")
        pixel = image.getpixel((140 - rec["x"], 50 - rec["y"]))
        errors += expect(pixel[:3] == (0x55, 0x55, 0x55), "nested bolt left out of the receiver image (pixel %s)" % (pixel,))
    print("selftest: %d failure(s)" % errors)
    sys.exit(1 if errors else 0)


if __name__ == "__main__":
    main()
