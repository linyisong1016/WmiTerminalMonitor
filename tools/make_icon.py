# -*- coding: utf-8 -*-
"""生成应用图标：圆角方块 + 显示器 + 心电脉冲 + 齿轮，输出多尺寸 .ico 与 png。"""
import math
import os
from PIL import Image, ImageDraw, ImageFilter

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
draw = ImageDraw.Draw(img)

# 1) 圆角方块背景：蓝→青绿对角渐变
radius = 200
mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle([16, 16, S - 16, S - 16], radius=radius, fill=255)
grad = Image.new("RGBA", (S, S))
gd = ImageDraw.Draw(grad)
c1, c2 = (15, 108, 205), (0, 178, 148)  # #0F6CBD -> #00B294
for y in range(S):
    t = y / S
    gd.line([(0, y), (S, y)], fill=(int(c1[0] + (c2[0] - c1[0]) * t),
                                    int(c1[1] + (c2[1] - c1[1]) * t),
                                    int(c1[2] + (c2[2] - c1[2]) * t), 255))
img.paste(grad, (0, 0), mask)

# 2) 显示器外框（白色圆角矩形描边）
mon = [170, 200, 854, 660]
draw.rounded_rectangle(mon, radius=70, outline=(255, 255, 255, 255), width=44)
# 屏幕深色底
draw.rounded_rectangle([mon[0] + 30, mon[1] + 30, mon[2] - 30, mon[3] - 30],
                       radius=48, fill=(10, 40, 70, 120))
# 支架
draw.rounded_rectangle([452, 660, 572, 760], radius=20, fill=(255, 255, 255, 255))
draw.rounded_rectangle([330, 750, 694, 806], radius=28, fill=(255, 255, 255, 255))

# 3) 心电脉冲线（亮绿，折线加粗 + 微光）
pulse = [(230, 430), (350, 430), (400, 350), (450, 520), (510, 300),
         (570, 560), (620, 430), (790, 430)]
glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
gd2 = ImageDraw.Draw(glow)
gd2.line(pulse, fill=(110, 231, 183, 255), width=64, joint="curve")
glow = glow.filter(ImageFilter.GaussianBlur(22))
img.alpha_composite(glow)
draw.line(pulse, fill=(140, 240, 190, 255), width=34, joint="curve")
for p in pulse:
    draw.ellipse([p[0] - 16, p[1] - 16, p[0] + 16, p[1] + 16], fill=(140, 240, 190, 255))

# 4) 右下角齿轮（白色，象征驱动管理）：圆形主体 + 梯形齿，完整收进圆角内
gx, gy = 856, 828
body_r, tooth_len, tooth_half_w = 96, 42, 25
for i in range(8):
    ang = math.pi / 4 * i + math.pi / 8
    ux, uy = math.cos(ang), math.sin(ang)
    px, py = -uy, ux
    r0, r1 = body_r - 10, body_r + tooth_len
    p1 = (gx + ux * r0 + px * tooth_half_w, gy + uy * r0 + py * tooth_half_w)
    p2 = (gx + ux * r0 - px * tooth_half_w, gy + uy * r0 - py * tooth_half_w)
    p3 = (gx + ux * r1 - px * (tooth_half_w - 8), gy + uy * r1 - py * (tooth_half_w - 8))
    p4 = (gx + ux * r1 + px * (tooth_half_w - 8), gy + uy * r1 + py * (tooth_half_w - 8))
    draw.polygon([p1, p2, p3, p4], fill=(255, 255, 255, 255))
draw.ellipse([gx - body_r, gy - body_r, gx + body_r, gy + body_r], fill=(255, 255, 255, 255))
draw.ellipse([gx - 46, gy - 46, gx + 46, gy + 46], fill=(16, 128, 168, 255))
draw.ellipse([gx - 24, gy - 24, gx + 24, gy + 24], fill=(255, 255, 255, 255))

# 5) 输出
out_dir = os.path.join(os.path.dirname(__file__), "..", "src", "Wtm.App", "Assets")
os.makedirs(out_dir, exist_ok=True)
png_path = os.path.abspath(os.path.join(out_dir, "app_icon.png"))
ico_path = os.path.abspath(os.path.join(out_dir, "app_icon.ico"))
img.save(png_path)
sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
img.save(ico_path, format="ICO", sizes=sizes)
print("PNG:", png_path, os.path.getsize(png_path))
print("ICO:", ico_path, os.path.getsize(ico_path))
