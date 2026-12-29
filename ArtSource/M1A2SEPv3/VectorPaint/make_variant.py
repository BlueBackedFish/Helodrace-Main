"""M1A2 SEPv3 trial in the VectorTrace colour rules (user request 2026-11-19).

Copies ../vehicle.json (same parts, exceptions, rigs, imported CROWS) and ../style.json, and adds
the style `vector_paint` block (ArtSource/VehiclePipeline/blender_build.py `vector_values`):
painted parts (paint / hatch / equipment) take the VectorTrace height-over-roof TAN tones with
neighbour harmonisation; exception parts keep their existing rules (rubber, track, metal, optics,
recess roles, highlight accents, grille patterns). The approved ../output is left untouched.

  python ArtSource/M1A2SEPv3/VectorPaint/make_variant.py
  python ArtSource/VehiclePipeline/pipeline.py build ArtSource/M1A2SEPv3/VectorPaint/vehicle.json
"""
from pathlib import Path
import json

HERE = Path(__file__).resolve().parent
BASE = HERE.parent


def main():
    profile = json.loads((BASE/"vehicle.json").read_text(encoding="utf-8"))
    style = json.loads((BASE/profile["style"]).read_text(encoding="utf-8"))
    for spec in profile.get("imported_models", []):
        if not Path(spec["blend"]).is_absolute():
            spec["blend"] = "../"+spec["blend"]
    profile["name"] = profile.get("name", "M1A2 SEPv3")+" (VectorTrace paint trial)"
    style["name"] = style["name"]+"_vector_paint"
    style["description"] = ("VectorTrace colour rules on the M1A2 SEPv3 painted parts (trial, not approved). "
                            "Exception parts keep the base style: "+style["description"])
    style["vector_paint"] = {
        "roles": ["paint", "hatch", "equipment"],
        "crease_deg": 15,
        "min_area_m2": 60/50.3**2,
        # User request 2026-11-19 (2nd pass): hull and turret painted separately, each with its own
        # roof height and neighbour graph. Barrel and loader MG belong to the turret.
        "groups": {"hull": ["hull"], "turret": ["turret", "barrel", "loader_mg"]},
        # User request 2026-11-19 (2nd pass): use a wider brightness range so surfaces separate.
        # The 19 hand-trace TAN fills (luminance ~93-131) map linearly onto 112-240 (was x1.82 -> 174-230).
        "value_range": [112, 240],
        "roof_value": style["planes"]["roof"],
        "reason": "User request 2026-11-19: colour the M1A2 SEPv3 with the VectorTrace (MH-60 hand-trace) rules; "
                  "exception parts by the existing rules"}
    # User request 2026-11-19 (2nd pass): no outlines. Part boundary lines off here; review images
    # are the plain renders (no outline_review black outline).
    style["boundary_lines"] = {**style.get("boundary_lines", {}), "enabled": False}
    (HERE/"vehicle.json").write_text(json.dumps(profile, indent=2, ensure_ascii=False)+"\n", encoding="utf-8")
    (HERE/"style.json").write_text(json.dumps(style, indent=2, ensure_ascii=False)+"\n", encoding="utf-8")
    print("wrote", HERE/"vehicle.json", HERE/"style.json")


if __name__ == "__main__":
    main()
