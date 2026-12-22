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
TEX_DIR = os.path.join(REPO, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "P320")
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


def graft_kra_mag_extension(src_mag15_path, kra_mag_img, dst_path, kra_cut_y=266, steel_ext_dy=24):
    """Graft the EXACT curved/stepped lower polymer extension sleeve from p320.kra (layer55=21rd / layer56=30rd)
    onto HDG_P320_Mag15.png's steel body (preserving 100% of Mag15's top notch/holes/catch AND
    preserving the exact grip-magwell-matching curved shoulder silhouette of the polymer extension!)."""
    m15 = Image.open(src_mag15_path).convert("RGBA")
    m15_arr = np.array(m15)
    steel_cut = 216
    upper = m15.crop((0, 0, m15.width, steel_cut))
    u_xs = np.where(m15_arr[steel_cut - 2, :, 3] > 128)[0]
    u_cx = 0.5 * (u_xs[0] + u_xs[-1])

    # Extract ONLY the lower polymer sleeve + floorplate from p320.kra (y >= kra_cut_y),
    # skipping the upper vertical rib lines on the steel tube so the curved shoulder is razor-smooth!
    k_arr = np.array(kra_mag_img)
    ext_arr = k_arr[kra_cut_y:].copy()
    eh, ew = ext_arr.shape[:2]
    a = ext_arr[:, :, 3] > 128
    lum = ext_arr[:, :, :3].mean(axis=-1)

    # Find the solid polymer shoulder rows (where contiguous lum>=54 span is >= 40px wide, ignoring thin 6px steel ribs above it!)
    poly_mask = np.zeros((eh, ew), dtype=bool)
    row_has_shoulder = np.array([int((a[r] & (lum[r] >= 54.0)).sum()) >= 38 for r in range(eh)])
    shoulder_top = int(np.argmax(row_has_shoulder)) if row_has_shoulder.any() else 0
    for x in range(ew):
        ys = np.where(a[shoulder_top:, x] & (lum[shoulder_top:, x] >= 54.0))[0]
        if len(ys):
            y_start = shoulder_top + int(ys[0])
            poly_mask[y_start:, x] = a[y_start:, x]

    # Align horizontally to the extended steel tube center at (steel_cut + steel_ext_dy)
    dx_per_dy = -0.2345
    k_xs = np.where(a[shoulder_top])[0]
    k_cx = 0.5 * (k_xs[0] + k_xs[-1])

    # Recolor ONLY poly_mask pixels to our crisp 2-tone polymer palette (#24282e sleeve, #2c3138 inset panel, #1a1d22 floorplate)
    recol = np.zeros_like(ext_arr)
    recol[poly_mask, 3] = ext_arr[poly_mask, 3]
    recol[poly_mask & (lum >= 59), :3] = [26, 29, 34]              # bottom floorplate
    recol[poly_mask & (lum >= 53) & (lum < 59), :3] = [36, 40, 46] # curved polymer sleeve
    recol[poly_mask & (lum < 53), :3] = [44, 49, 56]               # inset grip panel
    ext_im = Image.fromarray(recol, "RGBA")

    # Extend Mag15 steel tube downward by (steel_ext_dy + 22) behind the curved shoulder so the shoulder sits right below the grip magwell!
    ext_y = steel_cut + steel_ext_dy - shoulder_top
    u_cx_at_shoulder = u_cx + (steel_ext_dy + 2) * dx_per_dy
    dx = int(round(u_cx_at_shoulder - k_cx))
    shift_x = max(0, -dx)
    out_w = max(m15.width + shift_x, ext_im.width + dx + shift_x)
    out_h = ext_y + ext_im.height
    out = Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    out.alpha_composite(upper, (shift_x, 0))
    row_img = m15.crop((0, steel_cut - 2, m15.width, steel_cut - 1))
    for k in range(steel_ext_dy + 22):
        ox = int(round(shift_x + k * dx_per_dy))
        out.alpha_composite(row_img, (ox, steel_cut - 1 + k))
    out.alpha_composite(ext_im, (dx + shift_x, ext_y))
    out.save(dst_path, optimize=True)
    return out.size, shift_x


def normalize_flux_bottom_rail(im, dx_canvas, dy_canvas):
    """Normalize Flux Raider's underbarrel rail teeth to exact AR15 24px Picatinny standard (12px tooth + 12px slot)."""
    arr = np.array(im)
    # Bottom rail teeth live at canvas y = 241..245, x >= 572
    y0 = 241 - dy_canvas
    y1 = min(arr.shape[0], 246 - dy_canvas)
    x_start = 572 - dx_canvas
    if y0 < 0 or x_start >= arr.shape[1]:
        return im
    # Sample tooth color from existing rail teeth
    sub = arr[y0:y1, x_start:]
    opaque = sub[sub[:, :, 3] > 200]
    if len(opaque) == 0:
        return im
    tooth_col = np.median(opaque[:, :3], axis=0).astype(np.uint8)
    # Clear existing irregular bottom teeth (21px tooth + 3px slot) and draw crisp 12px tooth + 12px slot at 24px pitch!
    arr[y0:y1, x_start:] = 0
    for tx_canvas in (576, 600, 624):
        lx0 = max(0, tx_canvas - dx_canvas)
        lx1 = min(arr.shape[1], lx0 + 12)
        arr[y0:y1, lx0:lx1, :3] = tooth_col
        arr[y0:y1, lx0:lx1, 3] = 255
    return Image.fromarray(arr, "RGBA")


def extend_magazine(src_path, dst_path, add_dy):
    """Extend P320 magazine along its 13.2-deg axis, preserving the original L-shaped basepad 100% intact."""
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    dx_per_dy = -0.2345
    shift_x = int(round(-add_dy * dx_per_dy))
    out = Image.new("RGBA", (w + shift_x, h + add_dy), (0, 0, 0, 0))
    cut_y = h - 55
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

    # ---- 3. Native vector SVG renders from .texture/모듈무기/p320/p320.kra locked to EXACT FCU scale!
    # Old HD_FCU_P320 width = 96 px (bbox x=171..267, y=208..240 on 512x512 canvas)
    # New HDG_P320_FCU width = 270 px (canvas x=118..388, top rail y=159) -> S_FCU = 270 / 96 = 2.8125x!
    S_FCU = 270.0 / 96.0
    W_FCU = int(round(512 * S_FCU))  # 1440 px
    rendered = render_kra_layers({
        "trigger_flat": ("layer54", W_FCU),
        "srd9": ("layer44", W_FCU),
        "protector": ("layer45", W_FCU),
        "x300": ("layer26", W_FCU),
        "tlr7x": ("layer27", W_FCU),
        "dbalpl": ("layer28", W_FCU),
        "flux_down": ("layer33", W_FCU),
        "flux_up": ("layer14", W_FCU),
        "flux_stock": ("layer16", W_FCU),
        "t2_optic": ("layer8", W_FCU),
        "t2_mount": ("layer6", W_FCU),
        "kra_mag21": ("layer55", W_FCU),
        "kra_mag30": ("layer56", W_FCU),
    })

    # ---- 4. 17rd / 21rd / 30rd Extended Magazines (21rd & 30rd graft exact lower extension shape from p320.kra!)
    m15 = parts["g_p320_magazine"]
    (nw17, nh17), sx17 = extend_magazine(os.path.join(TEX_DIR, m15["file"]), os.path.join(TEX_DIR, "HDG_P320_Mag17.png"), 14)
    parts["g_p320_mag17"] = dict(m15, file="HDG_P320_Mag17.png", x=m15["x"] - sx17, w=nw17, h=nh17, notes="17-round magazine (+14px)")

    (nw21, nh21), sx21 = graft_kra_mag_extension(os.path.join(TEX_DIR, m15["file"]), rendered["kra_mag21"][0], os.path.join(TEX_DIR, "HDG_P320_Mag21.png"), kra_cut_y=260, steel_ext_dy=22)
    parts["g_p320_mag21"] = dict(m15, file="HDG_P320_Mag21.png", x=m15["x"] - sx21, w=nw21, h=nh21, notes="21-round magazine with p320.kra curved lower polymer extension")

    (nw30, nh30), sx30 = graft_kra_mag_extension(os.path.join(TEX_DIR, m15["file"]), rendered["kra_mag30"][0], os.path.join(TEX_DIR, "HDG_P320_Mag30.png"), kra_cut_y=260, steel_ext_dy=22)
    parts["g_p320_mag30"] = dict(m15, file="HDG_P320_Mag30.png", x=m15["x"] - sx30, w=nw30, h=nh30, notes="30-round magazine with p320.kra curved lower polymer extension")

    # Front spare magazines for Flux Raider forward magwell: 0-degree rotation (same angle as rear mag, exact p320.kra layer57 offset dx=+236, dy=+55!)
    for src_k, dst_k, fname in [
        ("g_p320_mag17", "g_p320_front_mag17", "HDG_P320_FrontMag17.png"),
        ("g_p320_mag21", "g_p320_front_mag21", "HDG_P320_FrontMag21.png"),
        ("g_p320_mag30", "g_p320_front_mag30", "HDG_P320_FrontMag30.png"),
    ]:
        sp = parts[src_k]
        sm = Image.open(os.path.join(TEX_DIR, sp["file"])).convert("RGBA")
        sm.save(os.path.join(TEX_DIR, fname), optimize=True)
        parts[dst_k] = {"file": fname, "x": sp["x"] + 236, "y": sp["y"] + 55, "w": sm.width, "h": sm.height, "method": "A", "notes": "Flux Raider forward spare magazine (exact p320.kra layer57 alignment)"}

    # Remove deprecated duplicate P320 RMR if still present in manifest
    parts.pop("g_p320_optic_rmr", None)
    rmr_file = os.path.join(TEX_DIR, "HDG_P320_Optic_RMR.png")
    if os.path.exists(rmr_file):
        os.remove(rmr_file)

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

    # PointSight T2 split into separate low Picatinny mount (layer6 -> optic_mount) + T2 optic body (layer8 -> optic)!
    im_t2m, _, _ = rendered["t2_mount"]
    save_vec("t2_mount", "g_p320_optic_mount_t2", "HDG_P320_OpticMount_T2Low.png", 72 - im_t2m.width // 2, 73 - im_t2m.height + 6)
    im_t2, _, _ = rendered["t2_optic"]
    save_vec("t2_optic", "g_p320_optic_t2", "HDG_P320_Optic_T2.png", 72 - im_t2.width // 2, 55 - im_t2.height + 8)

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
        if key == "flux_down":
            im_fd = Image.open(os.path.join(TEX_DIR, fname)).convert("RGBA")
            normalize_flux_bottom_rail(im_fd, nx, ny).save(os.path.join(TEX_DIR, fname), optimize=True)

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
