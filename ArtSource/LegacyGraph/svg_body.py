"""Animation-only legacy guns: gather the parts that never move into one body group.

A legacy gun that is not moddable is brought over for its animation only. Its parts that never move
(receiver, frame, barrel, stock, grip, forend, sling bases) become one texture: their groups are moved,
in document order, into ``g_<family>_body`` at the place of ``anchor``, and renamed ``piece_<name>`` so
svg_extract no longer exports them on their own. Moving parts (trigger, bolt, cocking handle, magazine,
swinging sling loops) and what a moving part uncovers (the receiver's inside) keep their own groups.

Pieces drawn below a moving part in the legacy order are lifted above it inside the body; pick the
pieces so that they do not overlap that moving part.
"""

PART_PREFIX = "g_"


def merge_body(layer, family, pieces, anchor, q, ink_ns):
    """Move the groups of ``pieces`` into one body group placed where ``anchor`` was.

    Returns the part keys of ``layer`` in drawing order, bottom first, after the merge.
    """
    fam = family.lower()
    label = "{%s}label" % ink_ns
    groups = {g.get("id"): g for g in layer if g.tag == q("g")}
    keys = ["g_%s_%s" % (fam, p) for p in pieces]
    missing = [k for k in keys if k not in groups]
    if missing:
        raise SystemExit("body pieces not found: %s" % missing)
    children = list(layer)
    anchor_key = "g_%s_%s" % (fam, anchor)
    body_id = "g_%s_body" % fam
    body = layer.makeelement(q("g"), {"id": body_id, label: body_id})
    layer.insert(children.index(groups[anchor_key]), body)
    for child in children:
        key = child.get("id")
        if key in keys:
            layer.remove(child)
            name = "piece_" + key[len("g_%s_" % fam):]
            child.set("id", name)
            child.set(label, name)
            body.append(child)
    return [g.get("id") for g in layer if g.tag == q("g") and (g.get("id") or "").startswith(PART_PREFIX)]


def body_gaps(gaps, family, pieces):
    """allowGaps pairs with the merged pieces read as the body; pairs inside the body are dropped."""
    fam = family.lower()
    inside = {"g_%s_%s" % (fam, p) for p in pieces}
    body = "g_%s_body" % fam
    out = []
    for pair in gaps:
        mapped = sorted({body if k in inside else k for k in pair})
        if len(mapped) == 2 and mapped not in out:
            out.append(mapped)
    return out


def body_parts(parts, family, pieces, order):
    """dimensions.json ``parts`` for the merged layout: the pieces' notes folded into one body entry."""
    fam = family.lower()
    inside = ["g_%s_%s" % (fam, p) for p in pieces]
    out = {k: v for k, v in parts.items() if k not in inside}
    notes = "; ".join("%s: %s" % (k[len("g_%s_" % fam):], parts[k]["notes"]) for k in inside if k in parts)
    out["g_%s_body" % fam] = {"method": "K", "notes": "still parts merged (animation-only gun) - " + notes}
    return {k: out[k] for k in order if k in out}
