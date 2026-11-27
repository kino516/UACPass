"""生成 UACPass 的 app.ico（多尺寸）。"""
from PIL import Image, ImageDraw
import math, os

S = 1024  # 超采样画布
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)

def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))

# 圆角方形底板（蓝色渐变）
r = int(S * 0.235)
pad = int(S * 0.045)
box = (pad, pad, S - pad, S - pad)
grad = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gd = ImageDraw.Draw(grad)
c1, c2 = (0x3E, 0x9B, 0xE8), (0x00, 0x4E, 0x8C)
for y in range(S):
    t = y / (S - 1)
    # 斜向：左上亮，右下深
    c = lerp(c1, c2, min(1.0, t * 1.35))
    gd.line([(0, y), (S, y)], fill=c + (255,))

mask = Image.new("L", (S, S), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle(box, radius=r, fill=255)
img.paste(grad, (0, 0), mask)

# 顶部高光
hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
hd = ImageDraw.Draw(hl)
hd.rounded_rectangle(box, radius=r, fill=(255, 255, 255, 30))
hl = hl.crop((0, 0, S, int(S * 0.45)))
img.paste(hl, (0, 0), hl)

# 盾牌
cx = S / 2
top = S * 0.235
w = S * 0.255
sh = [
    (cx, top),
    (cx + w, top + S * 0.085),
    (cx + w, S * 0.545),
    (cx, S * 0.795),
    (cx - w, S * 0.545),
    (cx - w, top + S * 0.085),
]
# 用平滑曲线替换：先画多边形，再用圆头连接
sd = ImageDraw.Draw(img)
sd.polygon(sh, fill=(255, 255, 255, 245))

# 勾
lw = int(S * 0.055)
pts = [
    (cx - S * 0.105, S * 0.500),
    (cx - S * 0.020, S * 0.588),
    (cx + S * 0.125, S * 0.410),
]
for i in range(len(pts) - 1):
    sd.line([pts[i], pts[i + 1]], fill=(0x00, 0x5F, 0xB8, 255), width=lw)
for p in pts:
    sd.ellipse([p[0] - lw / 2, p[1] - lw / 2, p[0] + lw / 2, p[1] + lw / 2],
               fill=(0x00, 0x5F, 0xB8, 255))

out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "app.ico")
img.resize((256, 256), Image.LANCZOS).save(
    out, format="ICO",
    sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("written:", out, os.path.getsize(out), "bytes")
