"""Generate P320 variant textures (M17 Tan color-shifts, 4.7" full-size & threaded extensions,
17/21/30rd magazine extensions) from the traced P320 RXP Compact PNGs, and adapt existing
Textures/Weapons/Modular/ accessory PNGs onto the 640x490 P320 canvas preserving original style.

Usage:
    python -I ArtSource/P320Vector/build_variants.py
"""
import json
import os
import numpy as np
from PIL import Image, ImageDraw

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
TEX_DIR = os.path.join(REPO, "Textures", "Weapons", "ModularGraph", "P320")
OLD_DIR = os.path.join(REPO, "Textures", "Weapons", "Modular")
MANIFEST = os.path.join(TEX_DIR, "manifest.json")


def recolor_ramp(src_path, dst_path, target_ramp):
    """Map dark-neutral luminance steps of src_path onto flat solid target_ramp RGB colors."""
    im = Image.open(src_path).convert("RGBA")
    arr = np.array(im, dtype=np.float32)
    alpha = arr[:, :, 3]
    mask = alpha > 0
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    vals = lum[mask]
    lo, hi = float(np.percentile(vals, 3)), float(np.percentile(vals, 97))
    span = max(hi - lo, 1.0)
    t = np.clip((lum - lo) / span, 0.0, 1.0)
    ramp = np.array(target_ramp, dtype=np.float32)
    # Piecewise linear mapping across the target palette (preserves exact existing anti-aliased edges)
    idx = t * (len(ramp) - 1)
    i0 = np.floor(idx).astype(np.int32)
    i1 = np.minimum(i0 + 1, len(ramp) - 1)
    frac = (idx - i0)[:, :, None]
    rgb = ramp[i0] * (1.0 - frac) + ramp[i1] * frac
    out = np.zeros_like(arr, dtype=np.uint8)
    out[:, :, :3] = np.clip(np.round(rgb), 0, 255).astype(np.uint8)
    out[:, :, 3] = np.round(alpha).astype(np.uint8)
    Image.fromarray(out, "RGBA").save(dst_path, optimize=True)


def extend_horizontal(src_path, dst_path, split_x, add_px):
    """Cleanly extend a horizontal part (slide/barrel) by duplicating a 1-px column slice at split_x."""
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
    """Append a 1/2x28 threaded muzzle tip to the right end of a P320 barrel."""
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    # Measure barrel muzzle vertical span at the rightmost opaque column
    arr = np.array(im)
    col = w - 2
    ys = np.where(arr[:, col, 3] > 128)[0]
    y0, y1 = int(ys.min()) + 2, int(ys.max()) - 2
    out = Image.new("RGBA", (w + thread_px, h), (0, 0, 0, 0))
    out.paste(im, (0, 0))
    draw = ImageDraw.Draw(out)
    # Flat-shaded threaded extension matching barrel steel
    draw.rectangle((w - 1, y0, w + thread_px - 1, y1), fill=(48, 53, 59, 255))
    draw.rectangle((w - 1, y0, w + thread_px - 1, y0 + 3), fill=(37, 41, 46, 255))
    draw.rectangle((w - 1, y1 - 3, w + thread_px - 1, y1), fill=(27, 30, 34, 255))
    for tx in range(w + 1, w + thread_px - 1, 3):
        draw.line((tx, y0 + 1, tx, y1 - 1), fill=(27, 30, 34, 255), width=1)
    out.save(dst_path, optimize=True)
    return out.size


def extend_magazine(src_path, dst_path, add_dy):
    """Extend P320 magazine downward along its 13.2-deg grip axis (dx/dy = -0.2345)."""
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    dx_per_dy = -0.2345
    shift_x = int(round(-add_dy * dx_per_dy))  # positive: top shifts right, bottom stays left
    out_w = w + shift_x
    out_h = h + add_dy
    out = Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    # Split magazine just above floorplate (y = h - 30)
    cut_y = h - 30
    top_part = im.crop((0, 0, w, cut_y))
    bot_part = im.crop((0, cut_y, w, h))
    # Draw angled extension body by repeating the row at cut_y - 2 shifted smoothly along dx/dy
    row_img = im.crop((0, cut_y - 2, w, cut_y - 1))
    out.alpha_composite(top_part, (shift_x, 0))
    for k in range(add_dy + 2):
        ox = int(round(shift_x + k * dx_per_dy))
        out.alpha_composite(row_img, (ox, cut_y - 1 + k))
    out.alpha_composite(bot_part, (0, cut_y + add_dy))
    out.save(dst_path, optimize=True)
    return out.size, shift_x


def adapt_old_png(rel_old, dst_name, scale):
    """Crop an existing Textures/Weapons/Modular/ PNG and upscale cleanly to P320 canvas scale."""
    src = os.path.join(OLD_DIR, rel_old)
    im = Image.open(src).convert("RGBA")
    bb = im.getbbox()
    crop = im.crop(bb)
    nw = max(1, int(round(crop.width * scale)))
    nh = max(1, int(round(crop.height * scale)))
    resized = crop.resize((nw, nh), Image.LANCZOS)
    # Keep crisp edges (no faint semi-transparent halo)
    arr = np.array(resized)
    arr[arr[:, :, 3] < 40, 3] = 0
    out = Image.fromarray(arr, "RGBA")
    out.save(os.path.join(TEX_DIR, dst_name), optimize=True)
    return (nw, nh), bb


def main():
    with open(MANIFEST, encoding="utf-8") as f:
        man = json.load(f)
    parts = man["parts"]

    # ---- 1. M17 Coyote Tan color-shifts (exact palette sampled from HD_Receiver_M17 & HD_Slide_M17_UP)
    M17_GRIP_RAMP = [
        (92, 70, 48),
        (118, 91, 64),
        (146, 113, 80),
        (173, 134, 93),
        (187, 148, 107),
        (197, 158, 117),
    ]
    M17_SLIDE_RAMP = [
        (76, 56, 36),
        (102, 76, 50),
        (128, 96, 64),
        (155, 116, 75),
        (161, 122, 81),
        (167, 128, 87),
    ]

    for base_key, new_key, fname, ramp in [
        ("g_p320_grip", "g_p320_grip_m17tan", "HDG_P320_Grip_M17Tan.png", M17_GRIP_RAMP),
        ("g_p320_grip_inner", "g_p320_grip_inner_m17tan", "HDG_P320_GripInner_M17Tan.png", M17_GRIP_RAMP),
        ("g_p320_slide", "g_p320_slide_m17tan", "HDG_P320_Slide_M17Tan.png", M17_SLIDE_RAMP),
        ("g_p320_slide_inner", "g_p320_slide_inner_m17tan", "HDG_P320_SlideInner_M17Tan.png", M17_SLIDE_RAMP),
        ("g_p320_optic_cover", "g_p320_optic_cover_m17tan", "HDG_P320_OpticCover_M17Tan.png", M17_SLIDE_RAMP),
    ]:
        bp = parts[base_key]
        recolor_ramp(os.path.join(TEX_DIR, bp["file"]), os.path.join(TEX_DIR, fname), ramp)
        parts[new_key] = dict(bp, file=fname, notes="M17 Coyote Tan color-shift of " + bp["file"])

    # ---- 2. 4.7-inch Full-Size Slide (+19 px = +0.8 in) & Barrels (+19 px, +12 px threaded)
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

    # Barrels: 3.9" threaded, 4.7" standard, 4.7" threaded
    b39 = parts["g_p320_barrel"]
    nw, nh = add_threaded_muzzle(os.path.join(TEX_DIR, b39["file"]), os.path.join(TEX_DIR, "HDG_P320_Barrel39Threaded.png"), 12)
    parts["g_p320_barrel39_threaded"] = dict(b39, file="HDG_P320_Barrel39Threaded.png", w=nw, h=nh, notes="3.9-inch threaded barrel")

    nw, nh = extend_horizontal(os.path.join(TEX_DIR, b39["file"]), os.path.join(TEX_DIR, "HDG_P320_Barrel47.png"), 160, EXT47)
    parts["g_p320_barrel47"] = dict(b39, file="HDG_P320_Barrel47.png", w=nw, h=nh, notes="4.7-inch full-size barrel")

    nw, nh = add_threaded_muzzle(os.path.join(TEX_DIR, "HDG_P320_Barrel47.png"), os.path.join(TEX_DIR, "HDG_P320_Barrel47Threaded.png"), 12)
    parts["g_p320_barrel47_threaded"] = dict(b39, file="HDG_P320_Barrel47Threaded.png", w=nw, h=nh, notes="4.7-inch threaded barrel")

    # ---- 3. 17rd / 21rd / 30rd Extended Magazines (extended along exact 13.2-deg grip axis)
    m15 = parts["g_p320_magazine"]
    for new_key, fname, add_dy in [
        ("g_p320_mag17", "HDG_P320_Mag17.png", 14),
        ("g_p320_mag21", "HDG_P320_Mag21.png", 40),
        ("g_p320_mag30", "HDG_P320_Mag30.png", 92),
    ]:
        (nw, nh), shift_x = extend_magazine(os.path.join(TEX_DIR, m15["file"]), os.path.join(TEX_DIR, fname), add_dy)
        parts[new_key] = dict(m15, file=fname, x=m15["x"] - shift_x, w=nw, h=nh, notes=f"Extended magazine (+{add_dy}px)")

    # ---- 4. Adapted existing accessory PNGs from Textures/Weapons/Modular/ (preserving original art style!)
    # Old 512x512 P320 scale -> new 640x490 P320 canvas: ~2.45x (bore y=207 -> 145, muzzle x=343 -> 538)
    S_ACC = 2.45
    # Trigger flat: align top of flat trigger blade to TRIGGER_SEAT (315.6, 207.8)
    (nw, nh), _ = adapt_old_png(r"Actions\HD_Trigger_P320Flat.png", "HDG_P320_TriggerFlat.png", 2.45)
    parts["g_p320_trigger_flat"] = {"file": "HDG_P320_TriggerFlat.png", "x": 291, "y": 203, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_Trigger_P320Flat.png"}

    # Muzzle devices (aligned to 3.9" threaded muzzle (549, 145); on 4.7" barrel socket shifts +19px automatically!)
    (nw, nh), _ = adapt_old_png(r"MuzzleDevices\HD_Supp_HelveticSRD9.png", "HDG_P320_Muzzle_SRD9.png", 2.35)
    parts["g_p320_muzzle_srd9"] = {"file": "HDG_P320_Muzzle_SRD9.png", "x": 540, "y": 145 - nh // 2, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_Supp_HelveticSRD9.png"}

    (nw, nh), _ = adapt_old_png(r"MuzzleDevices\HD_Muzzle_9mmThreadProtector.png", "HDG_P320_Muzzle_ThreadProtector.png", 1.85)
    parts["g_p320_muzzle_protector"] = {"file": "HDG_P320_Muzzle_ThreadProtector.png", "x": 537, "y": 145 - nh // 2, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_Muzzle_9mmThreadProtector.png"}

    # Lumicon RMR reflex sight (mounted on slide optic cut (239, 122))
    (nw, nh), _ = adapt_old_png(r"Optics\HD_Sight_LumiconRMR.png", "HDG_P320_Optic_RMR.png", 2.6)
    parts["g_p320_optic_rmr"] = {"file": "HDG_P320_Optic_RMR.png", "x": 239 - nw // 2, "y": 122 - nh + 4, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_Sight_LumiconRMR.png"}

    # Underbarrel Picatinny lights & laser (mounted on BOTTOM_RAIL_SEAT (468, 224))
    (nw, nh), _ = adapt_old_png(r"Tactical\HD_PicatinnyLOW_X300.png", "HDG_P320_Light_X300.png", 2.35)
    parts["g_p320_light_x300"] = {"file": "HDG_P320_Light_X300.png", "x": 468 - int(nw * 0.42), "y": 216, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_PicatinnyLOW_X300.png"}

    (nw, nh), _ = adapt_old_png(r"Tactical\HD_PicatinnyLOW_TLR7X.png", "HDG_P320_Light_TLR7X.png", 2.35)
    parts["g_p320_light_tlr7x"] = {"file": "HDG_P320_Light_TLR7X.png", "x": 468 - int(nw * 0.45), "y": 216, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_PicatinnyLOW_TLR7X.png"}

    (nw, nh), _ = adapt_old_png(r"Tactical\HD_PicatinnyLOW_DBALPL.png", "HDG_P320_Laser_DBALPL.png", 2.15)
    parts["g_p320_laser_dbalpl"] = {"file": "HDG_P320_Laser_DBALPL.png", "x": 468 - int(nw * 0.42), "y": 216, "w": nw, "h": nh, "method": "A", "notes": "adapted from HD_PicatinnyLOW_DBALPL.png"}

    # Flux Raider Chassis (Black & Tan) + Retractable Stock
    # Align old Flux Raider receiver (old bbox x=137..360, y=210..318 -> old grip bottom y=311 maps to 427, old top y=210 maps to 169)
    # Scale = (427 - 169) / (311 - 210) = 2.554; x_old=159 (grip rear) -> x_new=99
    S_FLUX = 2.55
    for old_rel, key, fname in [
        (r"Receivers\HD_Receiver_FluxRaiderKit_DOWN.png", "g_p320_flux_down", "HDG_P320_FluxRaider_Down.png"),
        (r"Receivers\HD_Receiver_FluxRaiderKit_UP.png", "g_p320_flux_up", "HDG_P320_FluxRaider_Up.png"),
        (r"Receivers\HD_Receiver_FluxRaiderKitTan_DOWN.png", "g_p320_flux_tan_down", "HDG_P320_FluxRaiderTan_Down.png"),
        (r"Receivers\HD_Receiver_FluxRaiderKitTan_UP.png", "g_p320_flux_tan_up", "HDG_P320_FluxRaiderTan_Up.png"),
        (r"Stocks\HD_Stock_FluxRaiderKit.png", "g_p320_flux_stock", "HDG_P320_FluxStock.png"),
    ]:
        (nw, nh), bb = adapt_old_png(old_rel, fname, S_FLUX)
        nx = int(round(99 + (bb[0] - 159) * S_FLUX))
        ny = int(round(169 + (bb[1] - 210) * S_FLUX))
        parts[key] = {"file": fname, "x": nx, "y": ny, "w": nw, "h": nh, "method": "A", "notes": "adapted from " + old_rel}

    with open(MANIFEST, "w", encoding="utf-8") as f:
        json.dump(man, f, indent=2)
    print(f"Updated manifest.json with {len(parts)} total P320 layers.")


if __name__ == "__main__":
    main()
