"""Hand corrections to the traced ArtSource/M107Vector/m107.svg; run once after each wog_auto.py build.

* the nuts and washers of the bipod mount stand inside the receiver's cooling slots: left out;
* backing plates (in the colours of the parts they belong to) where two parts miss each other by one pixel:
  between the butt plate and the frame bar, under the rear sight's foot, and behind the first three lower slots;
* the levers under the bolt carrier are cut off at the receiver's lower edge: with the bolt drawn back they fold up
  into the carrier on the real rifle, and here they would hang below the receiver behind the grip.

    python -I ArtSource/M107Vector/finish_art.py
    python ArtSource/LegacyGraph/svg_extract.py M107        # an interpreter that can run Inkscape
    python -I ArtSource/M107Vector/build_defs.py
"""
import os
import re

SVG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "m107.svg")
DROP = ("yoke_mount_nut1", "yoke_mount_nut2", "yoke_mount_washer1", "yoke_mount_washer2")
# part group -> (id, object whose first colour it takes, x, y, width, height)
PLATES = {
    "g_m107_receiver_inner": [("frame_backing", "g_m107_receiver", "lower_near", 194, 468, 8, 120),
                              ("slot_backing", "g_m107_receiver_inner", "lower_far", 1752, 436, 200, 24)],
    "g_m107_upper_receiver_inner": [("sight_foot", "g_m107_upper_receiver", "rear_sight_body", 897, 326, 38, 14)],
}
LEVER_FLOOR = 464  # canvas y: just inside the receiver's lower edge (470)


def trim_levers(s):
    """Clip the carrier objects that reach below LEVER_FLOOR by a clip path in the same drawing."""
    names = []
    for m in re.finditer(r'<g id="(m107_bolt__\w+)"[^>]*>.*?</g>', s, re.S):
        if max(float(y) for y in re.findall(r"[ LMA]-?[\d.]+,(-?[\d.]+)", m.group(0)) or [0]) > LEVER_FLOOR:
            names.append(m.group(1))
    for name in names:
        s = s.replace('<g id="%s" ' % name, '<g id="%s" clip-path="url(#m107_lever_floor)" ' % name)
    if names and 'id="m107_lever_floor"' not in s:
        s = s.replace('  <g id="parts"', '  <defs id="m107_clips"><clipPath id="m107_lever_floor" clipPathUnits="userSpaceOnUse"><path d="M0,0 H3668 V%d H0 Z" /></clipPath></defs>\n  <g id="parts"' % LEVER_FLOOR, 1)
    print("trimmed", names)
    return s


def main():
    with open(SVG, encoding="utf-8") as f:
        s = f.read()
    for name in DROP:
        s, n = re.subn(r'\s*<g id="m107_bipod__%s".*?</g>' % name, "", s, flags=re.S)
        print("left out", name, n)
    for group, plates in PLATES.items():
        for pid, src, obj, x, y, w, h in plates:
            if 'id="m107_%s"' % pid in s:
                continue
            body = re.search(r'<g id="%s".*?inkscape:label="%s">(.*?)</g>' % (src, obj), s, re.S).group(1)
            colour = re.search(r"fill(?::|=\")(#[0-9a-fA-F]{6})", body).group(1)
            head = re.search(r'<g id="%s"[^>]*>' % group, s)
            s = s[:head.end()] + ('\n      <g id="m107_%s" inkscape:label="%s"><path d="M%d,%d H%d V%d H%d Z" style="fill:%s"/></g>'
                                  % (pid, pid, x, y, x + w, y + h, x, colour)) + s[head.end():]
            print(pid, colour)
    if "m107_lever_floor" not in s:
        s = trim_levers(s)
    with open(SVG, "w", encoding="utf-8", newline="\n") as f:
        f.write(s)


if __name__ == "__main__":
    main()
