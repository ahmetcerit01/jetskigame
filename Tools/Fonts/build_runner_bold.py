#!/usr/bin/env python3
"""Builds Assets/Resources/Fonts/RunnerBold.ttf from Lilita One (SIL OFL 1.1), adding the Turkish letters it lacks:
Ğ ğ İ Ş ş. They are made from the font's own parts (the cedilla of Ç, the dot of i) and a breve drawn to match the
weight of the dieresis dots. Under the OFL a modified font may not keep the Reserved Font Name, so it is renamed.
  python3 Tools/Fonts/build_runner_bold.py <LilitaOne-Regular.ttf> <OFL.txt>
"""
import math, sys
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.pens.ttGlyphPen import TTGlyphPen
from fontTools.pens.recordingPen import RecordingPen
from fontTools.pens.transformPen import TransformPen
from fontTools.pens.boundsPen import BoundsPen

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Assets/Resources/Fonts"
FAMILY = "Runner Bold"

src, licence = sys.argv[1], sys.argv[2]
font = TTFont(src)
cmap = font.getBestCmap()
glyphs = font.getGlyphSet()
glyf, hmtx = font["glyf"], font["hmtx"]

def contours(name):
    """Each contour of a glyph as a list of drawing operations, with its bounds."""
    rec = RecordingPen(); glyphs[name].draw(rec)
    out, cur = [], []
    for op, args in rec.value:
        cur.append((op, args))
        if op in ("closePath", "endPath"): out.append(cur); cur = []
    result = []
    for c in out:
        b = BoundsPen(glyphs); [getattr(b, op)(*args) for op, args in c]
        result.append((c, b.bounds))
    return result

def bounds(name):
    b = BoundsPen(glyphs); glyphs[name].draw(b); return b.bounds

def replay(pen, ops, dx=0, dy=0):
    t = TransformPen(pen, (1, 0, 0, 1, dx, dy))
    for op, args in ops: getattr(t, op)(*args)

def name_of(ch): return cmap[ord(ch)]

new = {}
def add(char, glyph_name, draw):
    pen = TTGlyphPen(None); draw(pen)
    new[char] = (glyph_name, pen.glyph())

def centre_x(b): return (b[0] + b[2]) / 2

# Ş ş: the font's own cedilla, centred under the S and reaching as deep as it does under Ç / ç
cedilla = contours("cedilla")
cb = bounds("cedilla")
for upper, base, src_char in (("Ş", "S", "Ç"), ("ş", "s", "ç")):
    dx = centre_x(bounds(name_of(base))) - centre_x(cb)
    dy = bounds(name_of(src_char))[1] - cb[1]
    add(upper, "Scedilla" if upper == "Ş" else "scedilla",
        lambda pen, base=base, dx=dx, dy=dy: (replay(pen, sum((c for c, _ in contours(name_of(base))), [])), [replay(pen, c, dx, dy) for c, _ in cedilla]))

# İ: the dot of i, centred over I at the same height above the cap line as above the x-height
i_parts = contours(name_of("i"))
dot = max(i_parts, key=lambda c: c[1][1])
stem_top = min(i_parts, key=lambda c: c[1][1])[1][3]
I_b = bounds(name_of("I"))
add("İ", "Idotaccent", lambda pen: (replay(pen, sum((c for c, _ in contours(name_of("I"))), [])),
    replay(pen, dot[0], centre_x(I_b) - centre_x(dot[1]), I_b[3] - stem_top)))

# Ğ ğ: a breve as thick as the dieresis dots, in the band they occupy over O / o
def breve(pen, cx, y0, y1):
    thick = (y1 - y0) * .95
    rx_out, ry_out = (y1 - y0) * 1.25, (y1 - y0) * .95
    top = y1
    pts = []
    for k in range(13):
        a = math.pi + k * math.pi / 12
        pts.append((cx + rx_out * math.cos(a), top + ry_out * math.sin(a)))
    inner = []
    for k in range(12, -1, -1):
        a = math.pi + k * math.pi / 12
        inner.append((cx + (rx_out - thick * .75) * math.cos(a), top + (ry_out - thick * .55) * math.sin(a) + thick * .1))
    ring = pts + inner
    pen.moveTo(ring[0]); [pen.lineTo(p) for p in ring[1:]]; pen.closePath()

for upper, base, ref in (("Ğ", "G", "Ö"), ("ğ", "g", "ö")):
    plain = "O" if ref == "Ö" else "o"
    dots = [c for c in contours(name_of(ref)) if c[1][1] > bounds(name_of(plain))[3] - 5]
    y0, y1 = min(c[1][1] for c in dots), max(c[1][3] for c in dots)
    cx = centre_x(bounds(name_of(base)))
    add(upper, "Gbreve" if upper == "Ğ" else "gbreve",
        lambda pen, base=base, cx=cx, y0=y0, y1=y1: (replay(pen, sum((c for c, _ in contours(name_of(base))), [])), breve(pen, cx, y0, y1)))

order = font.getGlyphOrder()
for char, (gname, glyph) in new.items():
    if gname not in order: order.append(gname)
    glyf[gname] = glyph
    base = {"Ş": "S", "ş": "s", "İ": "I", "Ğ": "G", "ğ": "g"}[char]
    adv, _ = hmtx[name_of(base)]
    glyph.recalcBounds(glyf)
    hmtx[gname] = (adv, glyph.xMin if hasattr(glyph, "xMin") else 0)
font.setGlyphOrder(order)
for table in font["cmap"].tables:
    if table.isUnicode():
        for char, (gname, _) in new.items(): table.cmap[ord(char)] = gname
if "DSIG" in font: del font["DSIG"]   # the signature no longer matches
font["maxp"].numGlyphs = len(order)

names = font["name"]
for rec in list(names.names):
    if rec.nameID in (1, 3, 4, 6, 16, 17, 21, 22):
        names.removeNames(nameID=rec.nameID)
for nid, value in ((1, FAMILY), (2, "Regular"), (3, FAMILY + " Regular; built from Lilita One"), (4, FAMILY), (6, FAMILY.replace(" ", "") + "-Regular")):
    names.setName(value, nid, 3, 1, 0x409); names.setName(value, nid, 1, 0, 0)

OUT.mkdir(parents=True, exist_ok=True)
font.save(OUT / "RunnerBold.ttf")
text = Path(licence).read_text()
(OUT / "RunnerBold-OFL.txt").write_text(
    "Runner Bold is a modified version of Lilita One by Juan Montoreano, released under the SIL Open Font License 1.1.\n"
    "Changes: added Gbreve, gbreve, Idotaccent, Scedilla and scedilla built from the font's own parts; renamed as the\n"
    "licence requires for modified versions (Reserved Font Name: Lilita).\n\n" + text)
print("built", OUT / "RunnerBold.ttf", "with", len(new), "new glyphs")
