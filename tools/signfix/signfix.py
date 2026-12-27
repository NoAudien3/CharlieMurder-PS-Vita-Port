#!/usr/bin/env python3
# signfix.py: repaint the Xbox Y/X/A buttons on the hell-level signs (Content/gfx/hell.xnb) as PlayStation buttons.
# in: decompressed XNB body (xnbtex ... body); out: uncompressed XNB. Only the 4x4 DXT5 blocks under the new discs change.
import sys, struct, math, numpy as np, texture2ddecoder as t
from PIL import Image, ImageDraw, ImageFilter
body = bytearray(open(sys.argv[1], 'rb').read()); out = sys.argv[2]
W = H = 2048; L0 = W * H  # DXT5: 1 byte per pixel
lvl = len(body) - L0 - 0  # level-0 data is the tail of the body (mips=1)
assert struct.unpack_from('<i', body, lvl - 4)[0] == L0, "level-0 size field not found"
src = bytes(body[lvl:lvl + L0])
img = Image.frombytes('RGBA', (W, H), t.decode_bc3(src, W, H), 'raw', 'BGRA')
TEAL, PINK, BLUE = (64, 178, 150), (214, 118, 176), (92, 128, 205)
# (centre x, centre y, radius, symbol, painterly)
discs = [(62, 1042, 36, 'tri', 1), (65, 1182, 37, 'sq', 1), (61, 1312, 38, 'x', 1),
         (581, 1152, 35, 'sq', 0), (587, 1260, 35, 'tri', 0)]
col = {'tri': TEAL, 'sq': PINK, 'x': BLUE}
rng = np.random.default_rng(7)
S = 4
for cx, cy, r, sym, paint in discs:
    R = r + 3; size = 2 * R + 8; ox, oy = cx - size // 2, cy - size // 2
    big = Image.new('RGBA', (size * S, size * S), (0, 0, 0, 0)); d = ImageDraw.Draw(big)
    c = size * S / 2; rr = R * S
    d.ellipse([c - rr, c - rr, c + rr, c + rr], fill=col[sym] + (255,))
    wht = (245, 245, 240, 255); lw = int(r * 0.22 * S); k = r * 0.48 * S
    if sym == 'x':
        d.line([(c - k, c - k), (c + k, c + k)], fill=wht, width=lw); d.line([(c - k, c + k), (c + k, c - k)], fill=wht, width=lw)
    elif sym == 'sq':
        q = k * 0.85; d.rectangle([c - q, c - q, c + q, c + q], outline=wht, width=lw)
    else:
        q = k * 1.05; pts = [(c + q * math.sin(a), c - q * math.cos(a) + q * 0.12) for a in (0, 2.0944, 4.1888)]
        d.line(pts + [pts[0], pts[1]], fill=wht, width=lw, joint='curve')
    disc = big.resize((size, size), Image.LANCZOS)
    a = np.array(disc).astype(float)
    if paint:  # brush-stroke texture like the original sign paint: horizontal streaks
        streak = rng.normal(0, 1, (size, 1)) * 10 + rng.normal(0, 1, (size, size)) * 4
        from scipy.ndimage import gaussian_filter; streak = gaussian_filter(streak, 1)
        a[..., :3] = np.clip(a[..., :3] + streak[..., None], 0, 255)
    disc = Image.fromarray(a.astype(np.uint8), 'RGBA')
    img.alpha_composite(disc, (ox, oy))
# re-encode the touched 4x4 blocks (BC3: alpha min/max 8-level, colour along the min/max of the principal axis)
px = np.array(img).astype(np.int32); orig = np.array(Image.frombytes('RGBA', (W, H), t.decode_bc3(src, W, H), 'raw', 'BGRA')).astype(np.int32)
dst = bytearray(src); changed = 0
def c565(c): return ((int(c[0]) >> 3) << 11) | ((int(c[1]) >> 2) << 5) | (int(c[2]) >> 3)
def e565(v): return np.array([((v >> 11) & 31) * 255 // 31, ((v >> 5) & 63) * 255 // 63, (v & 31) * 255 // 31])
for by in range(H // 4):
    for bx in range(W // 4):
        blk = px[by*4:by*4+4, bx*4:bx*4+4].reshape(16, 4)
        if np.array_equal(blk, orig[by*4:by*4+4, bx*4:bx*4+4].reshape(16, 4)): continue
        changed += 1
        al = blk[:, 3]; a0, a1 = int(al.max()), int(al.min())
        if a0 == a1: a0 = min(255, a0 + 1) if a0 < 255 else a0; a1 = a1 if a0 != a1 else a1 - 1 if a1 > 0 else a1
        pal = [a0, a1] + [((7 - i) * a0 + i * a1) // 7 for i in range(1, 7)]
        ai = [int(np.argmin([abs(v - p) for p in pal])) for v in al]
        bits = 0
        for i, v in enumerate(ai): bits |= v << (3 * i)
        rgb = blk[:, :3].astype(float); m = rgb.mean(0)
        u, s, vt = np.linalg.svd(rgb - m); ax = vt[0]; pr = (rgb - m) @ ax
        hi, lo = m + ax * pr.max(), m + ax * pr.min()
        c0, c1 = c565(np.clip(hi, 0, 255)), c565(np.clip(lo, 0, 255))
        if c0 < c1: c0, c1 = c1, c0
        if c0 == c1: ci = [0] * 16
        else:
            p0, p1 = e565(c0), e565(c1); pal = [p0, p1, (2 * p0 + p1) / 3, (p0 + 2 * p1) / 3]
            ci = [int(np.argmin([((q - p) ** 2).sum() for p in pal])) for q in rgb]
        cb = 0
        for i, v in enumerate(ci): cb |= v << (2 * i)
        off = (by * (W // 4) + bx) * 16
        dst[off:off+16] = struct.pack('<BB', a0, a1) + bits.to_bytes(6, 'little') + struct.pack('<HHI', c0, c1, cb)
body[lvl:lvl + L0] = dst
xnb = b'XNBw' + bytes([5, 0x01]) + struct.pack('<I', 10 + len(body)) + bytes(body)
open(out, 'wb').write(xnb)
res = Image.frombytes('RGBA', (W, H), t.decode_bc3(bytes(dst), W, H), 'raw', 'BGRA')
for nm, box in (('p1', (0, 960, 300, 1380)), ('p2', (500, 1060, 820, 1370))):
    c = res.crop(box); bg = Image.new('RGBA', c.size, (60, 60, 60, 255)); bg.alpha_composite(c); bg.convert('RGB').resize((c.size[0]*2, c.size[1]*2)).save('/tmp/xt/' + nm + '.png')
print('blocks re-encoded', changed, 'xnb', len(xnb))
