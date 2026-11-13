"""Build posed game states of a vehicle (hatch / ramp open, TOW deployed) next to its rest build.

Each state is a full pipeline build of a copy of the profile with `pose` set to the listed rigs at
their `open_degrees`, written to <vehicle>/states/<state>/output (ignored by git: regenerable and
large). The camera framing is the rest framing, so all states line up in the game.

  python ArtSource/VehiclePipeline/render_states.py <vehicle.json> roof_open=ROOF_HATCH \
      ramp_open=REAR_RAMP all_open=ROOF_HATCH,REAR_RAMP,TOW_DEPLOY
"""
from pathlib import Path
import argparse
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
from pipeline import read_json, write_json


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("profile")
    parser.add_argument("states", nargs="+", help="name=RIG[,RIG...]")
    parser.add_argument("--blender")
    args = parser.parse_args()
    profile_path = Path(args.profile).resolve()
    profile = read_json(profile_path)
    rigs = {r["id"]: r for r in profile["rigs"]}
    for item in args.states:
        name, _, rig_list = item.partition("=")
        pose = {}
        for rig in filter(None, rig_list.split(",")):
            if rig not in rigs or "open_degrees" not in rigs[rig]:
                raise SystemExit(f"{rig}: unknown rig or no open_degrees in {profile_path}")
            pose[rig] = rigs[rig]["open_degrees"]
        folder = profile_path.parent/"states"/name
        folder.mkdir(parents=True, exist_ok=True)
        shutil.copy(profile_path.parent/profile["style"], folder/profile["style"])
        write_json(folder/"vehicle.json", {**profile, "pose": pose})
        command = [sys.executable, str(ROOT/"pipeline.py"), "build", str(folder/"vehicle.json")]
        if args.blender:
            command += ["--blender", args.blender]
        print(f"state {name}: {pose}", flush=True)
        subprocess.run(command, check=True)


if __name__ == "__main__":
    main()
