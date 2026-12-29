"""Regenerates samples/pistol_demo.hdanim.json (a coloured-rectangle pistol with reload, tap-rack and idle clips)."""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import weapon_anim_core as core  # noqa: E402


def part(doc, pid, parent, offset, size, color, layer, pivot=None, label=None):
    p = core.new_part(pid, parent)
    p.update(label=label or pid, offset=list(offset), size=list(size), color=color, layer=layer,
             pivot=list(pivot) if pivot else [size[0] / 2, size[1] / 2])
    doc["parts"].append(p)


def keys(clip, pid, ch, pts, ease="ease_in_out"):
    tr = core.get_track(clip, pid, ch, create=True)
    for t, v in pts:
        tr["keys"].append({"t": t, "v": v, "ease": ease})


def ev(clip, t, name, value=None):
    e = {"t": t, "name": name}
    if value:
        e["value"] = value
    clip["events"].append(e)


def main():
    doc = core.new_document("PistolDemo")
    doc["parts"] = []
    doc["weapon"]["frameDef"] = "HDG_ExamplePistol"
    part(doc, "frame", "", (0, 0), (220, 70), "#4b5563", 0, label="Frame")
    part(doc, "slide", "frame", (8, -26), (204, 28), "#8794a3", 2, pivot=(0, 14), label="Slide")
    part(doc, "hammer", "frame", (204, -10), (14, 16), "#2f3944", 1, pivot=(7, 15), label="Hammer")
    part(doc, "magazine", "frame", (112, 58), (38, 76), "#2b2f36", -1, label="Magazine")
    part(doc, "mag_round", "magazine", (6, -6), (26, 8), "#c9a24a", 0, label="Top round")
    part(doc, "hand", "", (90, 150), (60, 44), "#d0a07a", 5, label="Support hand")
    clip_r = core.get_clip(doc, "reload_1")
    clip_r["id"] = "reload_tactical"
    clip_r["length"] = 2.2
    keys(clip_r, "hand", "y", [(0, 0), (0.35, -66), (0.9, -30), (1.2, 40), (1.55, -66), (2.0, 0)])
    keys(clip_r, "hand", "x", [(0, 0), (0.35, 20), (0.9, 20), (1.2, 22), (1.55, 20), (2.0, 0)])
    keys(clip_r, "magazine", "y", [(0, 0), (0.55, 0), (0.9, 90), (1.0, 140), (1.2, 140), (1.35, 20), (1.6, 0)], "ease_in")
    keys(clip_r, "magazine", "alpha", [(0, 1), (1.0, 1), (1.01, 0), (1.2, 0), (1.21, 1)], "step")
    keys(clip_r, "mag_round", "alpha", [(0, 1)])
    for t, n, v in ((0.55, "sound", "HD_Reload_MagRelease"), (0.9, "mag_out", None), (1.35, "mag_in", None),
                    (1.45, "sound", "HD_Reload_MagSeat"), (1.5, "ammo_refill", None)):
        ev(clip_r, t, n, v)
    clip_e = core.new_clip("reload_empty", "reload", 2.8)
    clip_e["variant"] = "empty"
    clip_e["tracks"] = core.clone(clip_r)["tracks"]
    clip_e["events"] = core.clone(clip_r)["events"]
    keys(clip_e, "slide", "x", [(0, -34), (1.8, -34), (2.0, -34), (2.15, 0)], "ease_in")
    keys(clip_e, "hammer", "rot", [(0, -35), (2.15, -35), (2.2, 0)], "step")
    ev(clip_e, 2.15, "sound", "HD_Reload_SlideRelease")
    ev(clip_e, 2.2, "round_chambered")
    clip_e["events"].sort(key=lambda e: e["t"])
    clip_e["length"] = 2.8
    clip_j = core.new_clip("clear_jam_tap_rack", "clear_jam", 1.6)
    clip_j["stoppage"] = "fail_to_feed"
    keys(clip_j, "hand", "y", [(0, 0), (0.2, -60), (0.4, -70), (0.55, -40), (0.9, -40), (1.0, -60), (1.6, 0)])
    keys(clip_j, "hand", "x", [(0, 0), (0.2, 70), (0.55, 76), (0.9, 150), (1.0, 150), (1.6, 0)])
    keys(clip_j, "magazine", "y", [(0, 0), (0.3, 0), (0.4, -6), (0.5, 0)])
    keys(clip_j, "slide", "x", [(0, 0), (0.9, 0), (1.05, -34), (1.2, 0)], "ease_out")
    keys(clip_j, "hammer", "rot", [(0, 0), (1.05, -35), (1.25, -35), (1.3, 0)], "step")
    for t, n, v in ((0.45, "sound", "HD_Jam_TapMag"), (1.05, "eject_casing", None), (1.05, "round_remove", None),
                    (1.2, "round_chambered", None), (1.25, "stoppage_clear", None)):
        ev(clip_j, t, n, v)
    clip_j["events"].sort(key=lambda e: e["t"])
    clip_i = core.new_clip("idle_sway", "idle", 3.0)
    keys(clip_i, "frame", "y", [(0, 0), (1.5, 3), (3.0, 0)])
    keys(clip_i, "frame", "rot", [(0, 0), (1.5, 1.2), (3.0, 0)])
    keys(clip_i, "hand", "y", [(0, 0), (1.5, 3), (3.0, 0)])
    doc["clips"] = [clip_r, clip_e, clip_j, clip_i]
    for c in doc["clips"]:
        core.normalize_clip(c)
    out = os.path.join(HERE, "samples", "pistol_demo.hdanim.json")
    core.save(doc, out)
    print("wrote", out)
    for lvl, m in core.validate(doc):
        print("[%s] %s" % (lvl, m))


if __name__ == "__main__":
    main()
