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


def add_threaded_muzzle(src_path, dst_path, thread_px=18):
    """Append a solid flat-color 1/2x28 threaded muzzle tip (slightly darker than barrel, NO vertical lines)."""
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    arr = np.array(im)
    ys = np.where(arr[:, w - 2, 3] > 128)[0]
    y0, y1 = int(ys.min()) + 2, int(ys.max()) - 2
    out = Image.new("RGBA", (w + thread_px, h), (0, 0, 0, 0))
    out.paste(im, (0, 0))
    draw = ImageDraw.Draw(out)
    # Single flat solid color slightly darker than the barrel (#262a30)
    draw.rectangle((w - 1, y0, w + thread_px - 1, y1), fill=(38, 42, 48, 255))
    out.save(dst_path, optimize=True)
    return out.size


def extend_magazine(src_path, dst_path, add_dy, sleeve_px=0):
    """Extend P320 magazine along its 13.2-deg axis, preserving the original L-shaped basepad intact,
    with an optional polymer lower sleeve (for 21rd/30rd extended mags)."""
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    dx_per_dy = -0.2345
    shift_x = int(round(-add_dy * dx_per_dy))
    out = Image.new("RGBA", (w + shift_x, h + add_dy), (0, 0, 0, 0))
    # Cut cleanly ABOVE the L-shaped basepad (which starts at h - 49) so the basepad is 100% intact!
    cut_y = h - 55
    out.alpha_composite(im.crop((0, 0, w, cut_y)), (shift_x, 0))
    row_img = im.crop((0, cut_y - 2, w, cut_y - 1))
    # Build extended lower polymer sleeve row (matching L-basepad polymer tone #24282e, slightly wider by 2px)
    r_arr = np.array(row_img)
    xs = np.where(r_arr[0, :, 3] > 128)[0]
    x_l, x_r = int(xs[0]), int(xs[-1])
    s_arr = np.zeros_like(r_arr)
    sl_l, sl_r = max(0, x_l - 2), min(w - 1, x_r + 2)
    s_arr[0, sl_l:sl_r + 1] = [36, 40, 46, 255]
    # Subtle inner recessed panel on the sleeve (like old 21/30rd P320 mags)
    if sl_r - sl_l > 16:
        s_arr[0, sl_l + 6:sl_r - 5] = [44, 49, 56, 255]
    sleeve_row = Image.fromarray(s_arr, "RGBA")
    rim_arr = np.zeros_like(r_arr)
    rim_arr[0, sl_l:sl_r + 1] = [36, 40, 46, 255]
    rim_row = Image.fromarray(rim_arr, "RGBA")
    sleeve_start = max(0, add_dy - sleeve_px)
    for k in range(add_dy + 2):
        ox = int(round(shift_x + k * dx_per_dy))
        if sleeve_px > 0 and k >= sleeve_start:
            use_row = rim_row if k < sleeve_start + 5 else sleeve_row
        else:
            use_row = row_img
        out.alpha_composite(use_row, (ox, cut_y - 1 + k))
    # For extended sleeve mags (21/30rd), continue the polymer sleeve seamlessly all the way into the L-basepad (zero gap!)
    if sleeve_px > 0:
        for k in range(add_dy + 2, add_dy + 46):
            ox = int(round(shift_x + k * dx_per_dy))
            use_row = rim_row if k > add_dy + 34 else sleeve_row
            out.alpha_composite(use_row, (ox, cut_y - 1 + k))
        # Overlay ONLY the polymer basepad pixels from bottom crop so the L-shaped basepad sits cleanly at the bottom
        bot = np.array(im.crop((0, cut_y, w, h)))
        # Keep non-steel (polymer basepad) pixels where brightness < 55
        lum = bot[:, :, :3].mean(axis=-1)
        keep = (bot[:, :, 3] > 0) & (lum < 55)
        bot_pad = bot.copy()
        bot_pad[~keep] = 0
        out.alpha_composite(Image.fromarray(bot_pad, "RGBA"), (0, cut_y + add_dy))
    else:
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
        (23, 26, 30): (130, 99, 68),
        (27, 30, 34): (145, 111, 77),
        (30, 34, 38): (152, 118, 82),
        (32, 36, 41): (158, 123, 86),
        (37, 41, 46): (173, 134, 93),
        (45, 50, 56): (183, 144, 103),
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
    nw, nh = add_threaded_muzzle(os.path.join(TEX_DIR, b39["file"]), os.path.join(TEX_DIR, "HDG_P320_Barrel39Threaded.png"), 18)
    parts["g_p320_barrel39_threaded"] = dict(b39, file="HDG_P320_Barrel39Threaded.png", w=nw, h=nh, notes="3.9-inch threaded barrel")

    nw, nh = extend_horizontal(os.path.join(TEX_DIR, b39["file"]), os.path.join(TEX_DIR, "HDG_P320_Barrel47.png"), 160, EXT47)
    parts["g_p320_barrel47"] = dict(b39, file="HDG_P320_Barrel47.png", w=nw, h=nh, notes="4.7-inch full-size barrel")

    nw, nh = add_threaded_muzzle(os.path.join(TEX_DIR, "HDG_P320_Barrel47.png"), os.path.join(TEX_DIR, "HDG_P320_Barrel47Threaded.png"), 18)
    parts["g_p320_barrel47_threaded"] = dict(b39, file="HDG_P320_Barrel47Threaded.png", w=nw, h=nh, notes="4.7-inch threaded barrel")

    # ---- 3. 17rd / 21rd / 30rd Extended Magazines (with distinct polymer basepad / lower extension sleeve!)
    m15 = parts["g_p320_magazine"]
    for new_key, fname, add_dy, sleeve_px in [
        ("g_p320_mag17", "HDG_P320_Mag17.png", 14, 0),
        ("g_p320_mag21", "HDG_P320_Mag21.png", 40, 32),
        ("g_p320_mag30", "HDG_P320_Mag30.png", 92, 74),
    ]:
        (nw, nh), shift_x = extend_magazine(os.path.join(TEX_DIR, m15["file"]), os.path.join(TEX_DIR, fname), add_dy, sleeve_px)
        parts[new_key] = dict(m15, file=fname, x=m15["x"] - shift_x, w=nw, h=nh, notes=f"Extended magazine (+{add_dy}px, sleeve={sleeve_px}px)")

    # Front spare magazines for Flux Raider forward angled magwell (rotated slightly forward -24 deg to match Flux magwell!)
    for src_k, dst_k, fname in [
        ("g_p320_mag17", "g_p320_front_mag17", "HDG_P320_FrontMag17.png"),
        ("g_p320_mag21", "g_p320_front_mag21", "HDG_P320_FrontMag21.png"),
        ("g_p320_mag30", "g_p320_front_mag30", "HDG_P320_FrontMag30.png"),
    ]:
        sm = Image.open(os.path.join(TEX_DIR, parts[src_k]["file"])).convert("RGBA")
        # Rotate +24 deg CCW (PIL positive = CCW) so magazine aligns cleanly with Flux Raider's front magwell!
        rot = sm.rotate(24, resample=Image.BICUBIC, expand=True)
        bb = rot.getbbox()
        rot = rot.crop(bb)
        rot.save(os.path.join(TEX_DIR, fname), optimize=True)
        # Anchor rotated spare mag centered inside Flux Raider front magwell
        parts[dst_k] = {"file": fname, "x": 362, "y": 236, "w": rot.width, "h": rot.height, "method": "A", "notes": "Flux Raider forward spare magazine"}

    # ---- 4. Native vector SVG renders from .texture/모듈무기/p320/p320.kra locked to EXACT FCU scale!
    # Old HD_FCU_P320 width = 96 px (bbox x=171..267, y=208..240 on 512x512 canvas)
    # New HDG_P320_FCU width = 270 px (canvas x=118..388, top rail y=159) -> S_FCU = 270 / 96 = 2.8125x!
    S_FCU = 270.0 / 96.0
    W_FCU = int(round(512 * S_FCU))  # 1440 px
    rendered = render_kra_layers({
        "trigger_flat": ("layer54", W_FCU),
        "srd9": ("layer44", W_FCU),
        "protector": ("layer45", W_FCU),
        "rmr": ("layer9", W_FCU),
        "x300": ("layer26", W_FCU),
        "tlr7x": ("layer27", W_FCU),
        "dbalpl": ("layer28", W_FCU),
        "flux_down": ("layer33", W_FCU),
        "flux_up": ("layer14", W_FCU),
        "flux_stock": ("layer16", W_FCU),
        "t2_optic": ("layer8", W_FCU),
        "t2_mount": ("layer6", W_FCU),
    })

    def save_vec(key, part_key, fname, x, y):
        im, _, _ = rendered[key]
        im.save(os.path.join(TEX_DIR, fname), optimize=True)
        parts[part_key] = {"file": fname, "x": x, "y": y, "w": im.width, "h": im.height, "method": "V", "notes": f"FCU-scaled (2.8125x) vector render from p320.kra ({key})"}

    # Exact FCU-anchored positions (old FCU top-left (171, 208) -> new FCU top-left (118, 159))
    def fcu_pos(bb, dx_adj=0, dy_adj=0):
        return int(round(118 + bb[0] - 171 * S_FCU)) + dx_adj, int(round(159 + bb[1] - 208 * S_FCU)) + dy_adj

    # Trigger flat anchored to TRIGGER_SEAT (315.6, 207.8)
    im_tf, bb_tf, _ = rendered["trigger_flat"]
    save_vec("trigger_flat", "g_p320_trigger_flat", "HDG_P320_TriggerFlat.png", 287, 200)

    # Muzzle devices aligned to 3.9" threaded muzzle (538..556, bore y=145)
    im_srd, _, _ = rendered["srd9"]
    save_vec("srd9", "g_p320_muzzle_srd9", "HDG_P320_Muzzle_SRD9.png", 538, 145 - im_srd.height // 2)
    im_pr, _, _ = rendered["protector"]
    save_vec("protector", "g_p320_muzzle_protector", "HDG_P320_Muzzle_ThreadProtector.png", 536, 145 - im_pr.height // 2)

    # Lumicon RMR seated on P320 slide optic cut (239, 122)
    im_rmr, _, _ = rendered["rmr"]
    save_vec("rmr", "g_p320_optic_rmr", "HDG_P320_Optic_RMR.png", 239 - im_rmr.width // 2, 122 - im_rmr.height + 4)

    # PointSight T2 + low Picatinny mount for Flux Raider top rail (picatinny_receiver_front at (72, 73))
    im_t2, bb_t2, _ = rendered["t2_optic"]
    im_t2m, bb_t2m, _ = rendered["t2_mount"]
    x0 = min(bb_t2[0], bb_t2m[0]); y0 = min(bb_t2[1], bb_t2m[1])
    x1 = max(bb_t2[2], bb_t2m[2]); y1 = max(bb_t2[3], bb_t2m[3])
    t2_comb = Image.new("RGBA", (x1 - x0, y1 - y0), (0, 0, 0, 0))
    t2_comb.alpha_composite(im_t2m, (bb_t2m[0] - x0, bb_t2m[1] - y0))
    t2_comb.alpha_composite(im_t2, (bb_t2[0] - x0, bb_t2[1] - y0))
    t2_comb.save(os.path.join(TEX_DIR, "HDG_P320_Optic_T2.png"), optimize=True)
    parts["g_p320_optic_t2"] = {"file": "HDG_P320_Optic_T2.png", "x": 72 - t2_comb.width // 2, "y": 73 - t2_comb.height + 7, "w": t2_comb.width, "h": t2_comb.height, "method": "V", "notes": "FCU-scaled PointSight T2 + low mount for Flux Raider top rail"}

    # Underbarrel Picatinny lights & laser seated on BOTTOM_RAIL_SEAT (468, 224)
    im_x3, _, _ = rendered["x300"]
    save_vec("x300", "g_p320_light_x300", "HDG_P320_Light_X300.png", 468 - int(im_x3.width * 0.42), 215)
    im_tl, _, _ = rendered["tlr7x"]
    save_vec("tlr7x", "g_p320_light_tlr7x", "HDG_P320_Light_TLR7X.png", 468 - int(im_tl.width * 0.45), 215)
    im_db, _, _ = rendered["dbalpl"]
    save_vec("dbalpl", "g_p320_laser_dbalpl", "HDG_P320_Laser_DBALPL.png", 468 - int(im_db.width * 0.42), 215)

    # Flux Raider Black: exact FCU-anchored transform (1-to-1 with 270px FCU!) + 5-tone rail bevel preservation
    FLUX_BLACK = {
        (36, 36, 36): (22, 25, 29),
        (49, 49, 49): (30, 34, 39),
        (55, 55, 55): (37, 41, 46),
        (63, 63, 63): (46, 51, 58),
        (71, 71, 71): (56, 62, 70),
    }
    for key, part_key, fname, dx_adj, dy_adj in [
        ("flux_down", "g_p320_flux_down", "HDG_P320_FluxRaider_Down.png", 0, -4),
        ("flux_up", "g_p320_flux_up", "HDG_P320_FluxRaider_Up.png", 0, -2),
        ("flux_stock", "g_p320_flux_stock", "HDG_P320_FluxStock.png", 0, -4),
    ]:
        _, bb, _ = rendered[key]
        nx, ny = fcu_pos(bb, dx_adj, dy_adj)
        save_vec(key, part_key, fname, nx, ny)
        if key in ("flux_down", "flux_up"):
            recolor_discrete(os.path.join(TEX_DIR, fname), os.path.join(TEX_DIR, fname), FLUX_BLACK)

    # Flux Raider Tan: exact 1-to-1 5-tone recolor of the adjusted Flux Raider Black (preserves every rail bevel!)
    FLUX_TAN = {
        (22, 25, 29): (124, 94, 64),
        (30, 34, 39): (145, 111, 77),
        (37, 41, 46): (163, 126, 88),
        (46, 51, 58): (179, 140, 99),
        (56, 62, 70): (195, 155, 113),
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
