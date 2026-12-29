"""Shared writer for generated graph part Defs (GraphParts_<Family>.xml).

Build scripts declare their parts with ``L`` (draw layer), ``S`` (socket) and ``P`` (parent link)
and hand them to ``write_parts_xml`` together with the extraction manifest. The XML layout matches
what ArtSource/M14Vector/build_defs.py has always written, so moving a family onto this module
leaves its generated file unchanged.

Coordinates are pixels on the family's graph canvas (24.04592 px/cm, y down).
"""
import json
import os
from xml.sax.saxutils import escape

from publish_textures import game_rect


def L(part_key, role, motion=None, pivot=None, sourceRect=None, rotation=0.0, offsetAdjust=(0, 0), swing=None, travel=None):
    """One drawn layer: manifest key, draw-order role, optional motion, pivot, swing (degrees) and
    linear travel (canvas pixels, e.g. straight-pull trigger)."""
    return {
        "key": part_key, "role": role, "motion": motion, "pivot": pivot, "swing": swing, "travel": travel,
        "sourceRect": sourceRect, "rotation": rotation, "offsetAdjust": offsetAdjust,
    }


def S(type_, point, capacity=1, stepPixels=None, minStep=None, maxStep=None,
      railTrack=None, trackOriginStep=None, isStockTube=False, turn=None):
    """A socket the part offers to its children; ``turn`` degrees clockwise tilts what sits on it (a sloping buffer tube)."""
    return {
        "type": type_, "point": point, "capacity": capacity,
        "stepPixels": stepPixels, "minStep": minStep, "maxStep": maxStep,
        "railTrack": railTrack, "trackOriginStep": trackOriginStep,
        "isStockTube": isStockTube, "turn": turn,
    }


def P(type_, anchor=None, positions=False, loose=(), penalty=0.03, defaultStep=None,
      screws=(), clamp=None, body=None, fixedStep=False, otherRails=()):
    """A parent link. Rail mounts give their clamp screws, the clamp base along the rail (from, to)
    and, for parts standing off the rail, their body along it (from, to): canvas x as drawn.
    ``fixedStep`` keeps the part at its drawn rail position; ``otherRails`` names further rail
    sockets the same clamp fits."""
    return {
        "type": type_, "anchor": anchor, "positions": positions,
        "loose": list(loose), "penalty": penalty, "defaultStep": defaultStep,
        "screws": list(screws), "clamp": clamp, "body": body, "fixedStep": fixedStep,
        "otherRails": list(otherRails),
    }


# Roles the game asks a part for by name (GraphWeaponPartDef.Fills); a folded part hands them to the part it joins.
FILLS = ("bolt", "trigger_group", "barrel", "stock", "pistol_grip", "handguard")


def _balance(part):
    """Mass and centre of mass as ModularWeaponStatConverter sees them: a stock lies half its length behind its mount."""
    stock = part.get("stock")
    length = stock.get("retractedLengthMeters", stock["extendedLengthMeters"]) if stock else 0
    return part.get("massKg") or 0, part.get("internalStats", {}).get("massPositionMeters", 0) - length / 2


def fold(parts, prefix, into):
    """Join parts nobody sells a replacement for to the part that carries them (Docs/ModularWeapon_Tiers.md).

    ``into`` maps the carrying part's name to ``(folded names, changed fields)``; names go without ``prefix``. Layers, mass
    and stats add up so that the gun handles as before; sockets nothing fits any more go away."""
    named = {p["defName"][len(prefix):]: p for p in parts}
    gone = {n for names, _ in into.values() for n in names}
    out = {}
    for name, part in named.items():
        if name in gone:
            continue
        names, changes = into.get(name, ((), {}))
        if names:
            group = [part] + [named[n] for n in names]
            part = dict(part, layers=[lay for q in group for lay in q["layers"]])
            for field in ("sockets", "extraXml", "liftedLayers"):
                part[field] = [x for q in group for x in q.get(field, ())]
            tags = [x[1:].split(">")[0] for x in part["extraXml"]]
            assert len(set(tags)) == len(tags), (name, tags)
            acts = [r for q in group for r in [*q.get("actsAs", ()), q["slot"]] if r in FILLS and r != part["slot"]]
            part["actsAs"] = list(dict.fromkeys(acts))
            for q in group[1:]:
                for field, value in q.items():
                    if field in ("defName", "slot", "label", "description", "ko", "layers", "liftedLayers", "sockets", "parents", "extraXml",
                                 "actsAs", "massKg", "internalStats", "required", "requiredResearch", "default"):
                        continue
                    if field == "sight" and {part.get("sight"), value} == {"IronFront", "IronRear"}:
                        part.update(sight="IronFront", ironPair=True)
                    elif field in changes:
                        continue
                    else:
                        assert part.get(field) in (None, value), (name, q["defName"], field)
                        part[field] = value
            stats = {}
            for q in group:
                for key, value in q.get("internalStats", {}).items():
                    if not (q.get("stock") and key in ("recoilImpulse", "muzzleRise")):  # the game leaves a stock's out
                        stats[key] = stats.get(key, 0) + value
            assert not (part.get("stock") and {"recoilImpulse", "muzzleRise"} & set(stats)), (name, "a stock hides the recoil stats")
            balance = [_balance(q) for q in group]
            mass = sum(m for m, _ in balance)
            centre = sum(m * x for m, x in balance) / mass
            stats["massPositionMeters"] = centre - _balance(dict(stock=part.get("stock"), massKg=0))[1]
            stats["momentOfInertia"] = stats.get("momentOfInertia", 0) + sum(m * (x - centre) ** 2 for m, x in balance)
            part["massKg"] = round(mass, 3)
            part["internalStats"] = {k: round(v, 4) for k, v in stats.items() if round(v, 4)}
            assert not (part.get("liftedLayers") and "bolt" not in [part["slot"], *part["actsAs"]])
        out[name] = dict(part, **changes)
    dropped, wanted = ({link["type"] for p in group.values() for link in p.get("parents", ())} for group in (named, out))
    dropped -= wanted
    for part in out.values():
        if part.get("sockets"):
            part["sockets"] = [s for s in part["sockets"] if s["type"] not in dropped]
    return list(out.values())


def variant(parts, base, name, **changes):
    """Another version of the part ``base``: the same but for ``changes``."""
    return dict(next(p for p in parts if p["defName"] == base), defName=name, **changes)


def ar15_grip(texture, seat):
    """An AR-15 pistol grip fitted to another family's rifle: its image file and top-left corner on that rifle's canvas, with
    the grip mount (700,330 on the AR-15 canvas) at ``seat``."""
    repo = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
    with open(os.path.join(repo, "ArtSource", "AR15Vector", "manifest.json"), encoding="utf-8") as f:
        entry = next(p for p in json.load(f)["parts"] if p["texture"] == texture)
    path = os.path.join(repo, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15", texture + ".png")
    return path, (entry["x"] + seat[0] - 700, entry["y"] + seat[1] - 330)


def fmt_pt(p):
    return f"{p[0]:g},{p[1]:g}"


def _span(s):
    return f"{s[0]:g}~{s[1]:g}"


def _write_layers(lines, field, layers, manifest_parts, tex, layer_order):
    """<layers> or <liftedLayers>: each drawn layer's texture, place, draw order and motion."""
    if not layers:
        return
    lines.append(f'    <{field}>')
    for lay in layers:
        mp = manifest_parts[lay["key"]]
        tex_name = os.path.splitext(mp["file"])[0]
        sr = lay.get("sourceRect")
        adj = lay.get("offsetAdjust", (0, 0))
        ox = (mp["x"] + sr[0] if sr else mp["x"]) + adj[0]
        oy = (mp["y"] + sr[1] if sr else mp["y"]) + adj[1]
        ow = sr[2] if sr else mp["w"]
        oh = sr[3] if sr else mp["h"]
        lines.append('      <li>')
        lines.append(f'        <texPath>{tex}{tex_name}</texPath>')
        lines.append(f'        <offset>{ox:g},{oy:g}</offset>')
        lines.append(f'        <size>{ow:g},{oh:g}</size>')
        lines.append(f'        <layer>{layer_order[lay["role"]]:g}</layer>')
        if lay.get("rotation"):
            lines.append(f'        <rotation>{lay["rotation"]:g}</rotation>')
        if sr:
            sr = game_rect(sr)
            lines.append(f'        <sourceRect>{sr[0]:g},{sr[1]:g},{sr[2]:g},{sr[3]:g}</sourceRect>')
        if lay.get("motion"):
            lines.append(f'        <motion>{lay["motion"]}</motion>')
        if lay.get("pivot"):
            lines.append(f'        <pivot>{fmt_pt(lay["pivot"])}</pivot>')
        if lay.get("swing"):
            lines.append(f'        <swing>{lay["swing"]:g}</swing>')
        if lay.get("travel"):
            lines.append(f'        <travel>{lay["travel"]:g}</travel>')
        lines.append('      </li>')
    lines.append(f'    </{field}>')


def write_parts_xml(parts, manifest_parts, *, out, tex, family, layer_order, generator, round_stack=None):
    """Write ``parts`` as GraphWeaponPartDefs.

    manifest_parts: manifest ``parts`` mapping (key -> file, x, y, w, h).
    tex: texture folder prefix ending in '/', e.g. 'Weapons/ModularGraph/M14/'.
    layer_order: draw-order value per layer role.
    generator: repo path of the calling script, named in the header comment.
    round_stack: dict(draw_size, rotation, source_rect) for parts with ``magazineStackSpec``.
    """
    lines = [
        '<?xml version="1.0" encoding="utf-8"?>',
        f'<!-- Generated by {generator} from manifest.json. Edit the script, not this file. -->',
        '<Defs>',
    ]

    for part in parts:
        lines.append('  <Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef>')
        lines.append(f'    <defName>{part["defName"]}</defName>')
        lines.append(f'    <label>{escape(part["label"])}</label>')
        lines.append(f'    <description>{escape(part["description"])}</description>')
        lines.append(f'    <family>{family}</family>')
        if part.get("shared"):
            lines.append('    <shared>true</shared>')
        lines.append(f'    <slot>{part["slot"]}</slot>')
        if part.get("actsAs"):
            lines.append('    <actsAs>' + "".join(f"<li>{a}</li>" for a in part["actsAs"]) + '</actsAs>')
        if part.get("requiredResearch"):
            req = "".join(f"<li>{r}</li>" for r in part["requiredResearch"])
            lines.append(f'    <requiredResearch>{req}</requiredResearch>')
        if part.get("massKg"):
            lines.append(f'    <massKg>{part["massKg"]:g}</massKg>')
        if part.get("barrelLengthInches"):
            lines.append(f'    <barrelLengthInches>{part["barrelLengthInches"]:g}</barrelLengthInches>')
        if part.get("gasDrive"):
            lines.append(f'    <gasDrive>{part["gasDrive"]:g}</gasDrive>')
        if part.get("bufferMass"):
            lines.append(f'    <bufferMass>{part["bufferMass"]:g}</bufferMass>')
        if part.get("gasSystem"):
            lines.append('    <gasSystem>true</gasSystem>')
        if part.get("blowback"):
            lines.append('    <blowback>true</blowback>')
        if part.get("openBolt"):
            lines.append('    <openBolt>true</openBolt>')
        if part.get("adjustableGas"):
            lines.append('    <adjustableGas>true</adjustableGas>')
        if part.get("speedloader"):
            lines.append('    <speedloader>true</speedloader>')
        if part.get("detachableMagazine"):
            lines.append('    <detachableMagazine>true</detachableMagazine>')
        if part.get("reloadTimeFactor") is not None and part.get("reloadTimeFactor") != 1.0:
            lines.append(f'    <reloadTimeFactor>{part["reloadTimeFactor"]:g}</reloadTimeFactor>')
        if part.get("hideOnWeapon"):
            lines.append('    <hideOnWeapon>true</hideOnWeapon>')
        if "burst" in part:
            lines.append(f'    <burst>{part["burst"]}</burst>')
        if part.get("capacity"):
            lines.append(f'    <capacity>{part["capacity"]}</capacity>')
        if part.get("required"):
            lines.append('    <required>true</required>')
        if part.get("ejectionPort"):
            lines.append(f'    <ejectionPort>{fmt_pt(part["ejectionPort"])}</ejectionPort>')
        if part.get("chamberRound"):
            lines.append(f'    <chamberRound>{fmt_pt(part["chamberRound"])}</chamberRound>')
        if part.get("muzzle"):
            lines.append(f'    <muzzle>{fmt_pt(part["muzzle"])}</muzzle>')
        if part.get("magazineRound"):
            lines.append(f'    <magazineRound>{fmt_pt(part["magazineRound"])}</magazineRound>')
        if part.get("sight"):
            pair = '<ironPair>true</ironPair>' if part.get("ironPair") else ''
            lines.append(f'    <sight><kind>{part["sight"]}</kind>{pair}</sight>')
        if part.get("firingHand"):
            lines.append(f'    <firingHand>{fmt_pt(part["firingHand"])}</firingHand>')
        if part.get("muzzleDevice"):
            md = part["muzzleDevice"]
            lines.append('    <muzzleDevice>')
            lines.append(f'      <flashSuppression>{md["flashSuppression"]:g}</flashSuppression>')
            lines.append(f'      <coneSpread>{md["coneSpread"]:g}</coneSpread>')
            lines.append(f'      <blastGainDb>{md["blastGainDb"]:g}</blastGainDb>')
            if md.get("baffled"):
                lines.append('      <baffled>true</baffled>')
            if md.get("brake"):
                lines.append('      <brake>true</brake>')
            if md.get("jets"):
                lines.append('      <jets>')
                for angle, strength in md["jets"]:
                    lines.append(f'        <li><angle>{angle:g}</angle><strength>{strength:g}</strength></li>')
                lines.append('      </jets>')
            lines.append('    </muzzleDevice>')
        if part.get("stock"):
            st = part["stock"]
            inner = "".join(f"<{k}>{str(v).lower() if isinstance(v, bool) else f'{v:g}'}</{k}>" for k, v in st.items())
            lines.append(f'    <stock>{inner}</stock>')
        if part.get("internalStats"):
            inner = "".join(f"<{k}>{v:g}</{k}>" for k, v in part["internalStats"].items())
            lines.append(f'    <internalStats>{inner}</internalStats>')
        # Raw extra fields a family needs before its own writer support exists (one XML line each).
        for raw in part.get("extraXml", ()):
            lines.append('    ' + raw)

        # Straight-line magazine stack: rounds evenly spaced from the top centre to the bottom centre.
        if part.get("magazineStackSpec"):
            spec = part["magazineStackSpec"]
            tx, ty = spec["top_center"]
            bx, by = spec["bottom_center"]
            ang = spec.get("angle", 0.0)
            cap = part["capacity"]
            size, rotation, rect = round_stack["draw_size"], round_stack["rotation"], round_stack["source_rect"]
            lines.append('    <magazineStack>')
            if spec.get("single"):
                lines.append('      <singleStack>true</singleStack>')
            lines.append(f'      <roundSize>{size[0]},{size[1]}</roundSize>')
            lines.append(f'      <roundRotation>{rotation}</roundRotation>')
            lines.append(f'      <roundSourceRect>{rect[0]},{rect[1]},{rect[2]},{rect[3]}</roundSourceRect>')
            lines.append('      <rounds>')
            for k in range(cap):
                t = k / (cap - 1) if cap > 1 else 0.0
                px = tx + (bx - tx) * t
                py = ty + (by - ty) * t
                lines.append(f'        <li>{px:.1f},{py:.1f},{ang:.2f}</li>')
            lines.append('      </rounds>')
            lines.append('    </magazineStack>')

        for field in ("layers", "liftedLayers"):
            if field == "liftedLayers" and not part.get(field):
                continue
            _write_layers(lines, field, part[field], manifest_parts, tex, layer_order)

        if part.get("parents"):
            lines.append('    <parents>')
            for par in part["parents"]:
                lines.append('      <li>')
                lines.append(f'        <type>{par["type"]}</type>')
                if par.get("positions"):
                    lines.append('        <positions>true</positions>')
                if par.get("anchor"):
                    lines.append(f'        <anchor>{fmt_pt(par["anchor"])}</anchor>')
                if par.get("loose"):
                    lt = "".join(f"<li>{x}</li>" for x in par["loose"])
                    lines.append(f'        <looseTypes>{lt}</looseTypes>')
                    lines.append(f'        <loosePenalty>{par["penalty"]:g}</loosePenalty>')
                if par.get("screws"):
                    sc = "".join(f"<li>{fmt_pt(p)}</li>" for p in par["screws"])
                    lines.append(f'        <screws>{sc}</screws>')
                if par.get("clamp"):
                    lines.append(f'        <clamp>{_span(par["clamp"])}</clamp>')
                if par.get("body"):
                    lines.append(f'        <body>{_span(par["body"])}</body>')
                if par.get("fixedStep"):
                    lines.append('        <fixedStep>true</fixedStep>')
                if par.get("defaultStep") is not None:
                    lines.append(f'        <defaultStep>{par["defaultStep"]}</defaultStep>')
                if par.get("otherRails"):
                    rails = "".join(f"<li>{t}</li>" for t in par["otherRails"])
                    lines.append(f'        <otherRails>{rails}</otherRails>')
                lines.append('      </li>')
            lines.append('    </parents>')

        if part.get("sockets"):
            lines.append('    <sockets>')
            for sock in part["sockets"]:
                extra = ""
                if sock.get("capacity", 1) != 1:
                    extra += f'<capacity>{sock["capacity"]}</capacity>'
                if sock.get("stepPixels"):
                    extra += f'<stepPixels>{sock["stepPixels"]:g}</stepPixels>'
                if sock.get("minStep") is not None:
                    extra += f'<minStep>{sock["minStep"]}</minStep>'
                if sock.get("maxStep") is not None:
                    extra += f'<maxStep>{sock["maxStep"]}</maxStep>'
                if sock.get("railTrack"):
                    extra += f'<railTrack>{sock["railTrack"]}</railTrack>'
                if sock.get("trackOriginStep") is not None:
                    extra += f'<trackOriginStep>{sock["trackOriginStep"]}</trackOriginStep>'
                if sock.get("isStockTube"):
                    extra += '<isStockTube>true</isStockTube>'
                if sock.get("turn"):
                    extra += f'<turn>{sock["turn"]:g}</turn>'
                lines.append(f'      <li><type>{sock["type"]}</type><point>{fmt_pt(sock["point"])}</point>{extra}</li>')
            lines.append('    </sockets>')

        lines.append('  </Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef>')
        lines.append('')

    lines.append('</Defs>')
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print(f"Wrote {len(parts)} {family} parts to {out}")
