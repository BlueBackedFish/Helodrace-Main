"""Cross-checks the Helod Facial Animation expressions in Compat/FacialAnimation.

- every XML parses, no FaceAnimationDef defName is duplicated (also against Facial Animation's own);
- every referenced shape def exists in Facial Animation or in our shape-def patch, and every
  Helod texture variant folder of that layer has its texture (known fallbacks are listed);
- the shapes SmokingFacialPatch.cs sets from code pass the same shape and texture checks;
- HelodConditionDef faces pass the same checks, and their hediffs, stages, needs and mental states exist;
- every targetJobs / targetThoughtDefs entry exists in RimWorld (all DLC) or Helodrace.

Usage: python verify_facial_animations.py [--rimworld PATH] [--facial PATH] [--blancas PATH]
"""
import argparse
import glob
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
COMPAT = os.path.join(ROOT, "Compat", "FacialAnimation")
HELOD_TEX = os.path.join(COMPAT, "Textures", "Things", "Pawn", "Helod")

# frame field -> (shape def type, texture folder, texture layer suffixes; any one is enough)
LAYERS = {
    "headShapeDef": ("HeadShapeDef", "Heads_Blank", ["_cover"]),
    "browShapeDef": ("BrowShapeDef", "Brows", [""]),
    # A closed lid has no bottom layer, so only the cover is required.
    "lidShapeDef": ("LidShapeDef", "Lids", ["_cover"]),
    "lidOptionShapeDef": ("LidOptionShapeDef", "LidOptions", [""]),
    # The heart eyeball is drawn only as a highlight layer.
    "eyeballShapeDef": ("EyeballShapeDef", "Eyes", ["", "_highlight"]),
    "mouthShapeDef": ("MouthShapeDef", "Mouth", [""]),
    "emotionShapeDef": ("EmotionShapeDef", "Emotions", [""]),
}
# The base face carries no overlay texture for these shapes.
TEXTURELESS = {("headShapeDef", "normal"), ("lidOptionShapeDef", "normal"), ("emotionShapeDef", "normal")}
# Variants that resolve through an altShapeDef fallback instead of their own texture.
FALLBACKS = {
    ("mouthShapeDef", "down", "Normal0"),  # MouthShapeDef down falls back to normal
}
# Jobs from optional mods kept from Facial Animation's own Lovin expression.
OPTIONAL_JOBS = {"MLI_Jobs_MassLoveIn", "MLI_Jobs_SingleLoveIn"}
OFFSET = re.compile(r"^\(\s*-?[\d.]+\s*,\s*-?[\d.]+\s*,\s*-?[\d.]+\s*\)$")


def defs_in(paths, tag):
    found = {}
    for path in paths:
        try:
            root = ET.parse(path).getroot()
        except ET.ParseError:
            continue
        for el in root.iter(tag):
            name = el.findtext("defName")
            if name:
                found.setdefault(name, path)
    return found


def xml_files(*roots):
    files = []
    for r in roots:
        files += glob.glob(os.path.join(r, "**", "*.xml"), recursive=True)
    return files


def has_texture(folder, name, suffix):
    # Textures sit in <variant>/<gender>/<shape><suffix>_<rotation>.png.
    for rotation in ("south", "east", "north", "west"):
        if glob.glob(os.path.join(folder, "**", name + suffix + "_" + rotation + ".png"), recursive=True):
            return True
    return False


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--rimworld", default=os.environ.get(
        "RimWorldPath", r"C:\Program Files (x86)\Steam\steamapps\common\RimWorld"))
    parser.add_argument("--facial", default=None)
    parser.add_argument("--blancas", default=os.path.join(ROOT, "..", "Helodrace-blancasdrugs"))
    args = parser.parse_args()
    facial = args.facial or os.path.join(args.rimworld, "..", "..", "workshop", "content",
                                         "294100", "1635901197", "1.7")
    errors = []

    anim_dir = os.path.join(COMPAT, "Defs", "AnimationDefs", "Helod")
    if os.path.exists(os.path.join(anim_dir, "Expressions.xml")):
        errors.append("Expressions.xml must be replaced by the split files")
    anim_files = sorted(glob.glob(os.path.join(anim_dir, "*.xml")))
    animations = []
    for path in anim_files:
        try:
            root = ET.parse(path).getroot()
        except ET.ParseError as e:
            errors.append(f"{os.path.basename(path)}: {e}")
            continue
        for el in root.findall("FacialAnimation.FaceAnimationDef"):
            animations.append((os.path.basename(path), el))

    # Duplicates: ours, and against Facial Animation's own expressions.
    fa_anims = defs_in(xml_files(os.path.join(facial, "Defs")), "FacialAnimation.FaceAnimationDef")
    seen = {}
    for file, el in animations:
        name = el.findtext("defName")
        if name in seen:
            errors.append(f"duplicate defName {name} in {file} and {seen[name]}")
        seen[name] = file
        if name in fa_anims:
            errors.append(f"{name} collides with Facial Animation's own def")

    # Shape defs: Facial Animation's own plus the nomatch additions of our patch.
    shape_sources = xml_files(os.path.join(facial, "Defs"))
    patch_text = open(os.path.join(COMPAT, "Patches", "FacialAnimationShapeDefs_Helod.xml"), encoding="utf-8").read()
    shapes = {}
    for field, (type_name, _, _) in LAYERS.items():
        names = set(defs_in(shape_sources, "FacialAnimation." + type_name))
        names |= set(re.findall(r"FacialAnimation\." + type_name + r'\[defName="([^"]+)"\]', patch_text))
        shapes[field] = names

    game_defs = xml_files(*glob.glob(os.path.join(args.rimworld, "Data", "*", "Defs")), os.path.join(ROOT, "Defs"))
    jobs = defs_in(game_defs, "JobDef")
    thoughts = defs_in(game_defs, "ThoughtDef")
    if "Ingest" not in jobs:
        errors.append("RimWorld JobDefs not found; pass --rimworld")

    used_shapes = set()
    for file, el in animations:
        name = el.findtext("defName")
        where = f"{file}:{name}"
        if el.findtext("raceName") != "Helod":
            errors.append(f"{where}: raceName must be Helod")
        try:
            int(el.findtext("priority") or "0")
        except ValueError:
            errors.append(f"{where}: priority is not an int")
        frames = el.findall("animationFrames/li")
        if not frames:
            errors.append(f"{where}: no frames")
        for i, frame in enumerate(frames):
            duration = frame.findtext("duration")
            if not duration or int(duration) <= 0:
                errors.append(f"{where} frame {i}: duration must be positive")
            for child in frame:
                if child.tag in LAYERS:
                    value = (child.text or "").strip()
                    used_shapes.add((child.tag, value))
                    if value not in shapes[child.tag]:
                        errors.append(f"{where} frame {i}: {child.tag} '{value}' is not a defined shape")
                elif child.tag.endswith("Offset") or child.tag.endswith("OffsetL") or child.tag.endswith("OffsetR"):
                    if not OFFSET.match((child.text or "").strip()):
                        errors.append(f"{where} frame {i}: bad offset {child.tag}={child.text}")
                elif child.tag != "duration":
                    errors.append(f"{where} frame {i}: unknown frame field {child.tag}")
        for job in el.findall("targetJobs/li"):
            if job.text not in jobs and job.text not in OPTIONAL_JOBS:
                errors.append(f"{where}: JobDef {job.text} does not exist")
        for thought in el.findall("targetThoughtDefs/li"):
            if thought.text not in thoughts:
                errors.append(f"{where}: ThoughtDef {thought.text} does not exist")

    # Shapes the smoking face sets from code (Brow("x"), Lid("x"), Mouth("x")).
    smoking = os.path.join(ROOT, "Source", "HelodraceFacial", "SmokingFacialPatch.cs")
    code_fields = {"Brow": "browShapeDef", "Lid": "lidShapeDef", "Mouth": "mouthShapeDef"}
    code_shapes = re.findall(r'\b(Brow|Lid|Mouth)\("([^"]+)"\)', open(smoking, encoding="utf-8").read())
    if not code_shapes:
        errors.append("SmokingFacialPatch.cs: no shape names found")
    for kind, value in code_shapes:
        field = code_fields[kind]
        used_shapes.add((field, value))
        if value not in shapes[field]:
            errors.append(f"SmokingFacialPatch.cs: {field} '{value}' is not a defined shape")

    # Condition faces (HelodConditionDef) name shapes in the main mod's Defs, applied by ConditionFacialPatch.cs.
    hediff_stages = {}
    blancas_defs = xml_files(os.path.join(args.blancas, "Defs"))
    if not blancas_defs:
        errors.append("Blanca's Drugs Defs not found; pass --blancas")
    for path in game_defs + blancas_defs:
        try:
            root = ET.parse(path).getroot()
        except ET.ParseError:
            continue
        for el in root.iter("HediffDef"):
            if el.findtext("defName"):
                hediff_stages[el.findtext("defName")] = max(1, len(el.findall("stages/li")))
    mental_states = defs_in(game_defs, "MentalStateDef")
    needs = defs_in(game_defs, "NeedDef")
    body_fields = {"bend", "sway", "swaySeconds", "stagger", "shiver", "jerk"}
    strike_fields = {"back", "bend", "ears", "face"}
    appendage_fields = {"tailBias", "earBias", "amplitude", "tailAmplitude", "twitches", "speed", "tremor", "spasmSeconds", "spasmDegrees"}
    event_fields = {"seconds", "ticks", "bend", "ears", "beats", "oneEar", "face"}
    face_flags = {"dullEyes", "fewBlinks"}
    face_fields = {"head": "headShapeDef", "brow": "browShapeDef", "lid": "lidShapeDef", "mouth": "mouthShapeDef",
                   "eyeball": "eyeballShapeDef"}
    conditions = {}
    work_jobs = {}
    for path in xml_files(os.path.join(ROOT, "Defs"), os.path.join(ROOT, "Compat")):
        try:
            root = ET.parse(path).getroot()
        except ET.ParseError as e:
            errors.append(f"{path}: {e}")
            continue
        for el in root.findall("Helodrace.HelodConditionDef") + root.findall("Helodrace.HelodWorkMotionDef"):
            name = el.findtext("defName")
            if el.tag.endswith("WorkMotionDef"):
                for job in el.findall("jobs/li"):
                    if job.text not in jobs:
                        errors.append(f"{name}: JobDef {job.text} does not exist")
                    if job.text in work_jobs:
                        errors.append(f"{name}: {job.text} already belongs to {work_jobs[job.text]}")
                    work_jobs[job.text] = name
            if name in conditions:
                errors.append(f"duplicate condition {name}")
            conditions[name] = el
            blancas = os.path.join("Compat", "BlancasDrugs") in path
            if el.findtext("need") and el.findtext("need") not in needs:
                errors.append(f"{name}: NeedDef {el.findtext('need')} does not exist")
            for hediff in el.findall("hediffs/li"):
                stages = hediff_stages.get(hediff.text)
                if stages is None:
                    errors.append(f"{name}: HediffDef {hediff.text} does not exist")
                elif hediff.text.startswith("BD_") and not blancas:
                    errors.append(f"{name}: {hediff.text} belongs in Compat/BlancasDrugs")
                elif int(el.findtext("criteria/minStage") or 0) >= stages:
                    errors.append(f"{name}: {hediff.text} has only {stages} stages")
            for state in el.findall("mentalStates/li"):
                if state.text not in mental_states:
                    errors.append(f"{name}: MentalStateDef {state.text} does not exist")
            for block, known in ((el.find("body"), body_fields), (el.find("strike"), strike_fields), (el.find("appendages"), appendage_fields),
                                 *((e, event_fields) for e in el.findall("faceEvents/li"))):
                for child in block if block is not None else ():
                    if child.tag not in known:
                        errors.append(f"{name}: unknown {block.tag} field {child.tag}")
            for face in el.findall("face") + el.findall("faceEvents/li/face") + el.findall("strike/face"):
                for child in face:
                    if child.tag in face_flags:
                        if child.text not in ("true", "false"):
                            errors.append(f"{name}: {child.tag} must be true or false")
                        continue
                    field = face_fields.get(child.tag)
                    if field is None:
                        errors.append(f"{name}: unknown face field {child.tag}")
                        continue
                    used_shapes.add((field, child.text))
                    if child.text not in shapes[field]:
                        errors.append(f"{name}: {field} '{child.text}' is not a defined shape")
    if not conditions:
        errors.append("no HelodConditionDef found")
    if not work_jobs:
        errors.append("no HelodWorkMotionDef found")

    # Every Helod variant folder of a layer must carry each used shape's texture.
    for field, value in sorted(used_shapes):
        if (field, value) in TEXTURELESS:
            continue
        _, folder, suffixes = LAYERS[field]
        layer = os.path.join(HELOD_TEX, folder)
        variants = [d for d in sorted(os.listdir(layer)) if os.path.isdir(os.path.join(layer, d))]
        for variant in variants:
            if (field, value, variant) in FALLBACKS:
                continue
            variant_dir = os.path.join(layer, variant)
            # Heads_Blank variants without any overlay (e.g. ghoul) never show head shapes.
            if folder == "Heads_Blank" and not glob.glob(os.path.join(variant_dir, "**", "*_cover_*.png"), recursive=True):
                continue
            if not any(has_texture(variant_dir, value, suffix) for suffix in suffixes):
                errors.append(f"texture {folder}/{variant}/{value}{'|'.join(suffixes)} missing for {field}")

    print(f"{len(conditions)} conditions and works checked, {len(work_jobs)} work jobs")
    print(f"{len(animations)} expressions in {len(anim_files)} files, {len(used_shapes)} shapes, "
          f"{len({j.text for _, e in animations for j in e.findall('targetJobs/li')})} jobs checked")
    if errors:
        for e in errors:
            print("FAIL: " + e)
        sys.exit(1)
    print("PASS: Helod facial expressions parse, are unique, and reference existing shapes, textures, jobs and thoughts.")


if __name__ == "__main__":
    main()
