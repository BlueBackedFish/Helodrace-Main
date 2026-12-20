"""Generate P320 variant textures (flat-color M17 Tan, 4.7" full-size & threaded extensions,
17/21/30rd magazine extensions) and render Flux Raider + existing P320 accessories at native
high resolution directly from the original vector SVGs inside .texture/모듈무기/p320/p320.kra.

Usage:
    python -I ArtSource/P320Vector/build_variants.py
"""
import json
import os
import subprocess
import tempfile
import zipfile
import numpy as np
from PIL import Image, ImageDraw

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
TEX_DIR = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "P320")
KRA_PATH = os.path.abspath(os.path.join(REPO, "..", ".texture", "모듈무기", "p320", "p320.kra"))
MANIFEST = os.path.join(TEX_DIR, "manifest.json")
INKSCAPE = r"C:\Program Files\Inkscape\bin\inkscape.com"


def recolor_discrete(src_path, dst_path, color_map):
    """Exact nearest-color discrete remapping (zero gradients, preserves flat solid panels)."""
    im = Image.open(src_path).convert("RGBA")
    arr = np.array(im, dtype=np.int32)
    alpha = arr[:, :, 3]
    mask = alpha > 0
    src_keys = np.array(list(color_map.keys()), dtype=np.int32)
    dst_vals = np.array(list(color_map.values()), dtype=np.uint8)
    rgb = arr[mask, :3]
    # Squared Euclidean distance to each source palette entry
    d2 = ((rgb[:, None, :] - src_keys[None, :, :]) ** 2).sum(axis=2)
    nearest = np.argmin(d2, axis=1)
    out = np.zeros_like(arr, dtype=np.uint8)
    out[mask, :3] = dst_vals[nearest]
    out[:, :, 3] = alpha.astype(np.uint8)
    Image.fromarray(out, "RGBA").save(dst_path, optimize=True)


def extend_horizontal(src_path, dst_path, split_x, add_px):
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    out = Image.new("RGBA", (w + add_px, h), (0, 0, 0, 0))
    out.paste(im.crop((0, 0, split_x, h)), (0, 0))
    strip = im.crop((split_x, 0, split_x + 1, h)).resize((add_px, h), Image.NEAREST)
    out.paste(strip, (split_x, 0))
    out.paste(im.crop((split_x, 0, w, h)), (split_x + add_px, 0))
    out.save(dst_path, optimize=True)
    return out.size


def add_threaded_muzzle(src_path, dst_path, thread_px=12):
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    arr = np.array(im)
    ys = np.where(arr[:, w - 2, 3] > 128)[0]
    y0, y1 = int(ys.min()) + 2, int(ys.max()) - 2
    out = Image.new("RGBA", (w + thread_px, h), (0, 0, 0, 0))
    out.paste(im, (0, 0))
    draw = ImageDraw.Draw(out)
    draw.rectangle((w - 1, y0, w + thread_px - 1, y1), fill=(48, 53, 59, 255))
    draw.rectangle((w - 1, y0, w + thread_px - 1, y0 + 3), fill=(37, 41, 46, 255))
    draw.rectangle((w - 1, y1 - 3, w + thread_px - 1, y1), fill=(27, 30, 34, 255))
    for tx in range(w + 1, w + thread_px - 1, 3):
        draw.line((tx, y0 + 1, tx, y1 - 1), fill=(27, 30, 34, 255), width=1)
    out.save(dst_path, optimize=True)
    return out.size


def extend_magazine(src_path, dst_path, add_dy):
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    dx_per_dy = -0.2345
    shift_x = int(round(-add_dy * dx_per_dy))
    out = Image.new("RGBA", (w + shift_x, h + add_dy), (0, 0, 0, 0))
    cut_y = h - 30
    out.alpha_composite(im.crop((0, 0, w, cut_y)), (shift_x, 0))
    row_img = im.crop((0, cut_y - 2, w, cut_y - 1))
    for k in range(add_dy + 2):
        ox = int(round(shift_x + k * dx_per_dy))
        out.alpha_composite(row_img, (ox, cut_y - 1 + k))
    out.alpha_composite(im.crop((0, cut_y, w, h)), (0, cut_y + add_dy))
    out.save(dst_path, optimize=True)
    return out.size, shift_x


def render_kra_layers(layer_specs):
    """Render vector shapelayers from p320.kra directly at target pixel widths via Inkscape."""
    results = {}
    with zipfile.ZipFile(KRA_PATH) as z, tempfile.TemporaryDirectory() as td:
        all_names = z.namelist()
        actions = []
        raw_out = {}
        for key, (layer_id, exp_w) in layer_specs.items():
            suffix = f"/{layer_id}.shapelayer/content.svg"
            svg_member = next(n for n in all_names if n.endswith(suffix))
            ts = os.path.join(td, f"{key}.svg")
            tp = os.path.join(td, f"{key}.png")
            with open(ts, "wb") as f:
                f.write(z.read(svg_member))
            raw_out[key] = (tp, exp_w)
            actions.append(f"file-open:{ts};export-area-page;export-width:{exp_w};export-type:png;export-filename:{tp};export-do;file-close")
        subprocess.run([INKSCAPE, "--actions=" + ";".join(actions)], check=True, capture_output=True)
        for key, (tp, exp_w) in raw_out.items():
            im = Image.open(tp).convert("RGBA")
            bb = im.getbbox()
            results[key] = (im.crop(bb), bb, exp_w)
    return results


def main():
    with open(MANIFEST, encoding="utf-8") as f:
        man = json.load(f)
    parts = man["parts"]

    # ---- 1. Discrete flat-color M17 Coyote Tan recolors (ZERO gradients!)
    GRIP_TAN = {
        (24, 27, 30): (138, 106, 74),
        (28, 31, 35): (148, 114, 80),
        (30, 34, 38): (156, 121, 85),
        (37, 41, 46): (173, 134, 93),
        (45, 50, 56): (181, 142, 101),
        (50, 55, 61): (189, 150, 109),
    }
    SLIDE_TAN = {
        (48, 53, 59): (130, 97, 65),
        (50, 55, 62): (120, 89, 58),
        (51, 56, 64): (136, 102, 68),
        (58, 64, 72): (148, 112, 74),
        (62, 68, 76): (154, 117, 78),
        (74, 81, 90): (167, 128, 87),
    }

    for base_key, new_key, fname, cmap in [
        ("g_p320_grip", "g_p320_grip_m17tan", "HDG_P320_Grip_M17Tan.png", GRIP_TAN),
        ("g_p320_grip_inner", "g_p320_grip_inner_m17tan", "HDG_P320_GripInner_M17Tan.png", GRIP_TAN),
        ("g_p320_slide", "g_p320_slide_m17tan", "HDG_P320_Slide_M17Tan.png", SLIDE_TAN),
        ("g_p320_slide_inner", "g_p320_slide_inner_m17tan", "HDG_P320_SlideInner_M17Tan.png", SLIDE_TAN),
        ("g_p320_optic_cover", "g_p320_optic_cover_m17tan", "HDG_P320_OpticCover_M17Tan.png", SLIDE_TAN),
    ]:
        bp = parts[base_key]
        recolor_discrete(os.path.join(TEX_DIR, bp["file"]), os.path.join(TEX_DIR, fname), cmap)
        parts[new_key] = dict(bp, file=fname, notes="M17 Coyote Tan flat recolor of " + bp["file"])

    # ---- 2. 4.7-inch Full-Size Slide (+19 px) & Barrels (+19 px, +12 px threaded)
    EXT47 = 19
    for base_key, new_key, fname, split_x in [
        ("g_p320_slide", "g_p320_slide47", "HDG_P320_Slide47.png", 265),
        ("g_p320_slide_inner", "g_p320_slide47_inner", "HDG_P320_Slide47Inner.png", 265),
        ("g_p320_slide_m17tan", "g_p320_slide47_m17tan", "HDG_P320_Slide47_M17Tan.png", 265),
        ("g_p320_slide_inner_m17tan", "g_p320_slide47_inner_m17tan", "HDG_P320_Slide47Inner_M17Tan.png", 265),
    ]:
        bp = parts[base_key]
        nw, nh = extend_horizontal(os.path.join(TEX_DIR, bp["file"]), os.path.join(TEX_DIR, fname), split_x, EXT47)
        parts[new_key] = dict(bp, file=fname, w=nw, h=nh, notes="4.7-inch full-size extension of " + bp["file"])

    b39 = parts["g_p320_barrel"]
    nw, nh = add_threaded_muzzle(os.path.join(TEX_DIR, b39["file"]), os.path.join(TEX_DIR, "HDG_P320_Barrel39Threaded.png"), 12)
    parts["g_p320_barrel39_threaded"] = dict(b39, file="HDG_P320_Barrel39Threaded.png", w=nw, h=nh, notes="3.9-inch threaded barrel")

    nw, nh = extend_horizontal(os.path.join(TEX_DIR, b39["file"]), os.path.join(TEX_DIR, "HDG_P320_Barrel47.png"), 160, EXT47)
    parts["g_p320_barrel47"] = dict(b39, file="HDG_P320_Barrel47.png", w=nw, h=nh, notes="4.7-inch full-size barrel")

    nw, nh = add_threaded_muzzle(os.path.join(TEX_DIR, "HDG_P320_Barrel47.png"), os.path.join(TEX_DIR, "HDG_P320_Barrel47Threaded.png"), 12)
    parts["g_p320_barrel47_threaded"] = dict(b39, file="HDG_P320_Barrel47Threaded.png", w=nw, h=nh, notes="4.7-inch threaded barrel")

    # ---- 3. 17rd / 21rd / 30rd Extended Magazines
    m15 = parts["g_p320_magazine"]
    for new_key, fname, add_dy in [
        ("g_p320_mag17", "HDG_P320_Mag17.png", 14),
        ("g_p320_mag21", "HDG_P320_Mag21.png", 40),
        ("g_p320_mag30", "HDG_P320_Mag30.png", 92),
    ]:
        (nw, nh), shift_x = extend_magazine(os.path.join(TEX_DIR, m15["file"]), os.path.join(TEX_DIR, fname), add_dy)
        parts[new_key] = dict(m15, file=fname, x=m15["x"] - shift_x, w=nw, h=nh, notes=f"Extended magazine (+{add_dy}px)")

    # ---- 4. Native vector SVG renders from .texture/모듈무기/p320/p320.kra (zero pixelation!)
    S_FLUX = 2.55
    W_FLUX = int(round(512 * S_FLUX))  # 1306 px
    rendered = render_kra_layers({
        "trigger_flat": ("layer54", int(round(512 * 2.45))),
        "srd9": ("layer44", int(round(512 * 2.35))),
        "protector": ("layer45", int(round(512 * 1.85))),
        "rmr": ("layer9", int(round(512 * 2.60))),
        "x300": ("layer26", int(round(512 * 2.35))),
        "tlr7x": ("layer27", int(round(512 * 2.35))),
        "dbalpl": ("layer28", int(round(512 * 2.15))),
        "flux_down": ("layer33", W_FLUX),
        "flux_up": ("layer14", W_FLUX),
        "flux_stock": ("layer16", W_FLUX),
    })

    def save_vec(key, part_key, fname, x, y):
        im, _, _ = rendered[key]
        im.save(os.path.join(TEX_DIR, fname), optimize=True)
        parts[part_key] = {"file": fname, "x": x, "y": y, "w": im.width, "h": im.height, "method": "V", "notes": f"vector render from p320.kra ({key})"}

    save_vec("trigger_flat", "g_p320_trigger_flat", "HDG_P320_TriggerFlat.png", 291, 203)
    im_srd, _, _ = rendered["srd9"]
    save_vec("srd9", "g_p320_muzzle_srd9", "HDG_P320_Muzzle_SRD9.png", 540, 145 - im_srd.height // 2)
    im_pr, _, _ = rendered["protector"]
    save_vec("protector", "g_p320_muzzle_protector", "HDG_P320_Muzzle_ThreadProtector.png", 537, 145 - im_pr.height // 2)
    im_rmr, _, _ = rendered["rmr"]
    save_vec("rmr", "g_p320_optic_rmr", "HDG_P320_Optic_RMR.png", 239 - im_rmr.width // 2, 122 - im_rmr.height + 4)
    im_x3, _, _ = rendered["x300"]
    save_vec("x300", "g_p320_light_x300", "HDG_P320_Light_X300.png", 468 - int(im_x3.width * 0.42), 216)
    im_tl, _, _ = rendered["tlr7x"]
    save_vec("tlr7x", "g_p320_light_tlr7x", "HDG_P320_Light_TLR7X.png", 468 - int(im_tl.width * 0.45), 216)
    im_db, _, _ = rendered["dbalpl"]
    save_vec("dbalpl", "g_p320_laser_dbalpl", "HDG_P320_Laser_DBALPL.png", 468 - int(im_db.width * 0.42), 216)

    # Flux Raider Black: exact coordinate transform + cool charcoal P320 polymer color-adjustment + seamless UP/DOWN join
    FLUX_BLACK = {
        (28, 28, 28): (24, 27, 31),
        (42, 42, 42): (33, 37, 42),
        (58, 58, 58): (43, 48, 54),
        (74, 74, 74): (55, 61, 69),
        (96, 96, 96): (70, 77, 86),
    }
    for key, part_key, fname, dx_adj, dy_adj in [
        ("flux_down", "g_p320_flux_down", "HDG_P320_FluxRaider_Down.png", 0, 0),
        ("flux_up", "g_p320_flux_up", "HDG_P320_FluxRaider_Up.png", 0, 2),
        ("flux_stock", "g_p320_flux_stock", "HDG_P320_FluxStock.png", 0, 0),
    ]:
        im, bb, _ = rendered[key]
        nx = int(round(99 + (bb[0] - 159 * S_FLUX))) + dx_adj
        ny = int(round(169 + (bb[1] - 210 * S_FLUX))) + dy_adj
        save_vec(key, part_key, fname, nx, ny)
        if key in ("flux_down", "flux_up"):
            recolor_discrete(os.path.join(TEX_DIR, fname), os.path.join(TEX_DIR, fname), FLUX_BLACK)

    # Flux Raider Tan: generated directly by color-shifting the adjusted Flux Raider Black!
    FLUX_TAN = {
        (24, 27, 31): (132, 102, 70),
        (33, 37, 42): (152, 118, 82),
        (43, 48, 54): (173, 134, 93),
        (55, 61, 69): (187, 148, 107),
        (70, 77, 86): (197, 158, 117),
    }
    for src_k, dst_k, fname in [
        ("g_p320_flux_down", "g_p320_flux_tan_down", "HDG_P320_FluxRaiderTan_Down.png"),
        ("g_p320_flux_up", "g_p320_flux_tan_up", "HDG_P320_FluxRaiderTan_Up.png"),
    ]:
        bp = parts[src_k]
        recolor_discrete(os.path.join(TEX_DIR, bp["file"]), os.path.join(TEX_DIR, fname), FLUX_TAN)
        parts[dst_k] = dict(bp, file=fname, notes="M17 Tan flat recolor of adjusted Flux Black " + bp["file"])

    with open(MANIFEST, "w", encoding="utf-8") as f:
        json.dump(man, f, indent=2)
    print(f"Updated manifest.json with {len(parts)} crisp flat/vector P320 layers.")


if __name__ == "__main__":
    main()
