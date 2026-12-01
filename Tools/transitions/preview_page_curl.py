# -*- coding: utf-8 -*-
"""PageCurl.shader 的逐像素 numpy 复刻，用两张图离线渲染翻页预览（与游戏内着色器同一套公式与参数）。
用法：python preview_page_curl.py 旧页.png 新页.png 输出.mp4 [--sheet 预览.jpg]
需要 PyAV（ComfyUI venv 里有）。"""
import sys

import numpy as np
from PIL import Image

W, H = 960, 540
DUR, FPS = 0.9, 30
RADIUS = 0.12
DIR = np.array([0.94, -0.34]) / np.linalg.norm([0.94, -0.34])
PAPER = np.array([0.95, 0.91, 0.82])
INK, SHADOW = 0.22, 0.45


def load(p):
    return np.asarray(Image.open(p).convert('RGB').resize((W, H), Image.LANCZOS), np.float32) / 255.0


def sample(img, px, py, aspect):
    # px,py：页面坐标（x∈[0,aspect]，y∈[0,1]，y 向上）
    u = np.clip((px / aspect) * (W - 1), 0, W - 1).astype(int)
    v = np.clip((1 - py) * (H - 1), 0, H - 1).astype(int)
    return img[v, u]


def frame(old, new, fold, aspect):
    ys, xs = np.mgrid[0:H, 0:W]
    qx = (xs + 0.5) / W * aspect
    qy = 1 - (ys + 0.5) / H
    s = qx * DIR[0] + qy * DIR[1]
    r = RADIUS
    out = new.copy()
    inside = lambda px, py: (px >= 0) & (px <= aspect) & (py >= 0) & (py <= 1)

    def back(px, py, shade):
        ink = sample(old, px, py, aspect)
        lum = ink @ np.array([0.299, 0.587, 0.114])
        paper = PAPER[None, :] * (1 + (lum * 0.6 + 0.4 - 1)[:, None] * INK)
        return paper * shade[:, None]

    # 区域 1：s < fold
    m1 = s < fold
    s0 = 2 * fold + np.pi * r - s
    p0x, p0y = qx + (s0 - s) * DIR[0], qy + (s0 - s) * DIR[1]
    flat_back = m1 & inside(p0x, p0y)
    near = np.clip((fold - s) / (r * 1.5), 0, 1)
    out[flat_back] = back(p0x[flat_back], p0y[flat_back], 0.82 + 0.18 * near[flat_back])
    front_flat = m1 & ~flat_back
    shadow = 1 - 0.18 * np.exp(-(fold - s) / (r * 0.6))
    out[front_flat] = old[front_flat] * shadow[front_flat][:, None]

    # 区域 2：圆柱
    m2 = (s >= fold) & (s <= fold + r)
    a = np.arcsin(np.clip((s - fold) / r, 0, 1))
    tx, ty = qx + (fold + (np.pi - a) * r - s) * DIR[0], qy + (fold + (np.pi - a) * r - s) * DIR[1]
    top = m2 & inside(tx, ty)
    out[top] = back(tx[top], ty[top], 0.72 + 0.28 * np.sin(a[top]))
    bx, by = qx + (fold + a * r - s) * DIR[0], qy + (fold + a * r - s) * DIR[1]
    bot = m2 & ~top & inside(bx, by)
    k = a[bot] / (np.pi * 0.5)
    shade = 1.0 + (0.55 - 1.0) * k
    rim = np.clip((k - 0.85) / 0.15, 0, 1)
    rim = rim * rim * (3 - 2 * rim) * 0.25
    out[bot] = sample(old, bx[bot], by[bot], aspect) * shade[:, None] + rim[:, None]

    # 区域 3：露出新页面，带投影
    rest = ~(m1) & ~(top | bot)
    ex, ey = qx + (fold + np.pi * 0.5 * r - s) * DIR[0], qy + (fold + np.pi * 0.5 * r - s) * DIR[1]
    alpha = np.where(inside(ex, ey), SHADOW * np.exp(-np.maximum(0, s - fold - r) / (r * 0.7)), 0.0)
    out[rest] = new[rest] * (1 - alpha[rest])[:, None]
    return np.clip(out, 0, 1)


def main():
    old, new, dst = load(sys.argv[1]), load(sys.argv[2]), sys.argv[3]
    aspect = W / H
    corners = np.array([[0, 0], [0, 1], [aspect, 0], [aspect, 1]]) @ DIR
    f0, f1 = corners.max() + RADIUS, corners.min() - np.pi * RADIUS * 0.5 - 0.03
    frames = [old] * 8
    n = int(DUR * FPS)
    for i in range(n + 1):
        u = i / n
        e = 4 * u ** 3 if u < 0.5 else 1 - (-2 * u + 2) ** 3 / 2
        frames.append(frame(old, new, f0 + (f1 - f0) * e, aspect))
    frames += [new] * 12
    import av
    out = av.open(dst, 'w')
    vs = out.add_stream('libx264', rate=FPS)
    vs.width, vs.height, vs.pix_fmt = W, H, 'yuv420p'
    for f in frames:
        for p in vs.encode(av.VideoFrame.from_ndarray((f * 255).astype(np.uint8), format='rgb24')):
            out.mux(p)
    for p in vs.encode():
        out.mux(p)
    out.close()
    if '--sheet' in sys.argv:
        picks = [frames[8 + int(n * t)] for t in (0.15, 0.3, 0.45, 0.55, 0.7, 0.85)]
        sheet = Image.new('RGB', (W // 2 * 3, H // 2 * 2))
        for j, f in enumerate(picks):
            sheet.paste(Image.fromarray((f * 255).astype(np.uint8)).resize((W // 2, H // 2)), (j % 3 * (W // 2), j // 3 * (H // 2)))
        sheet.save(sys.argv[sys.argv.index('--sheet') + 1], quality=90)
    print('ok', len(frames), 'frames')


if __name__ == '__main__':
    main()
