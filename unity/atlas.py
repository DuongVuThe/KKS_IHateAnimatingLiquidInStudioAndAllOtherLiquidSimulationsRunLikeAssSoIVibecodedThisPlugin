# String Goo 0.11.0 rain atlas: 16 splash frames (128x64) in rows 0-3, two splatters (128x128) below. White RGB for frames.
import sys, os
from PIL import Image
src, out = sys.argv[1], sys.argv[2]
rd = os.path.join(src, 'michael dashow raindrops'); sd = os.path.join(src, 'applesplosion watercolor splatter')
A = Image.new('RGBA', (512, 512), (255, 255, 255, 0))
frames = []
for f, n in [('michael_dashow_wet_drop.png', 6), ('michael_dashow_dry_drop1.png', 5), ('michael_dashow_dry_drop2.png', 5)]:
    im = Image.open(os.path.join(rd, f)).convert('RGBA')
    for k in range(n): frames.append(im.crop((0, k * 150, 300, (k + 1) * 150)).split()[3])
for i, a in enumerate(frames):
    a = a.resize((128, 64), Image.LANCZOS)
    cell = Image.merge('RGBA', (Image.new('L', a.size, 255),) * 3 + (a,))
    A.paste(cell, ((i % 4) * 128, (i // 4) * 64))
for v, f in enumerate(['applesplosion_splatter1.png', 'applesplosion_splatter2.png']):
    im = Image.open(os.path.join(sd, f)).convert('RGBA')
    w, h = im.size; s = max(w, h)
    sq = Image.new('RGBA', (s, s), (0, 0, 0, 0)); sq.paste(im, ((s - w) // 2, (s - h) // 2))
    # brightness in RGB (grey shades of the blot), alpha its shape; transparent pixels get the blot's mean so mips do not darken
    px = [p for p in sq.getdata() if p[3] > 128]
    m = tuple(sum(p[c] for p in px) // len(px) for c in range(3))
    sq = Image.composite(sq, Image.new('RGBA', (s, s), m + (0,)), sq.split()[3].point(lambda x: 255 if x > 0 else 0))
    sq = sq.resize((120, 120), Image.LANCZOS)
    A.paste(sq, (v * 128 + 4, 256 + 4))
A.save(out)
print('ok', len(frames))
