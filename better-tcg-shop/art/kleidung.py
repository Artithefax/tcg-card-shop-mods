"""Zeichnet die Textur fuer Weste und Klemmbrett. Aufruf: python3 kleidung.py ziel.gz vorschau.png"""
import gzip, sys
from PIL import Image, ImageDraw, ImageFont

BOLD = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
NEON, SILVER, INK = (214, 240, 30), (205, 210, 214), (24, 28, 34)
im = Image.new("RGB", (1024, 1024), NEON)
d = ImageDraw.Draw(im)
PX, PY = 512 / 0.46, 640 / 0.72      # Pixel je Meter quer und hoch
top = 0.10                            # Meter ueber dem Schultergelenk
y = lambda below: (top + below) * PY  # Meter unter dem Schultergelenk

def band(x0, x1, below, high):
    d.rectangle((x0, y(below) - 5, x1, y(below + high) + 5), fill=(240, 120, 20))
    d.rectangle((x0, y(below), x1, y(below + high)), fill=SILVER)

for side in (0, 512):
    band(side, side + 511, 0.30, 0.05); band(side, side + 511, 0.42, 0.05)
for x in (-0.105, 0.105):             # Traeger vorne
    cx = 256 + x * PX
    d.rectangle((cx - 0.02 * PX - 5, 0, cx + 0.02 * PX + 5, y(0.30)), fill=(240, 120, 20))
    d.rectangle((cx - 0.02 * PX, 0, cx + 0.02 * PX, y(0.30)), fill=SILVER)
d.rectangle((253, 0, 259, 640), fill=(70, 74, 60))    # Reissverschluss

# Untere Haelfte: Blatt, Holz, Metall
oy = 1024 - 378
d.rectangle((0, 640, 1023, 1023), fill=(122, 82, 48))
d.rectangle((500, 640, 1023, 1023), fill=(190, 194, 200))
d.rectangle((0, oy, 281, 1023), fill=(246, 245, 238))
f = ImageFont.truetype(BOLD, 26)
d.text((22, oy + 40), "Lagerliste", fill=INK, font=f)
for i in range(9):
    ly = oy + 92 + i * 29
    d.rectangle((22, ly, 40, ly + 18), outline=INK, width=2)
    if i < 6: d.line((25, ly + 9, 30, ly + 15, 40, ly - 1), fill=(30, 140, 60), width=4)
    d.rectangle((54, ly + 6, 54 + (150, 180, 120, 170, 140, 190, 130, 165, 110)[i], ly + 11), fill=(120, 124, 130))
im.save(sys.argv[2])
raw = im.transpose(Image.FLIP_TOP_BOTTOM).tobytes()   # Unity zaehlt von unten
open(sys.argv[1], "wb").write(gzip.compress(raw, 9, mtime=0))
