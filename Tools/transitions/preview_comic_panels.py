# -*- coding: utf-8 -*-
"""ComicPanels.shader（v2）+ ComicPanelTransition.Apply 的 numpy 复刻，用两张真实截图离线渲染预览。
用法：python preview_comic_panels.py 旧画面.png 新画面.png 输出.mp4 [--sheet 预览.jpg]"""
import math
import sys

import numpy as np
from PIL import Image

W, H, FPS, DUR = 960, 540, 30, 0.6
PANELS = [[(0, 1), (0.58, 1), (0.38, 0), (0, 0)],
          [(0.58, 1), (1, 1), (1, 0.56), (0.484, 0.52)],
          [(0.484, 0.52), (1, 0.56), (1, 0), (0.38, 0)]]
CENTERS = [(0.24, 0.5), (0.76, 0.77), (0.72, 0.27)]
DIRS = [(-1, -0.35), (0.55, 1), (0.8, -0.75)]
ANGLES = [-0.12, 0.10, 0.08]
DELAYS = [0, 0.07, 0.14]
INK = np.array([0.12, 0.09, 0.08])
PAPER = np.array([0.99, 0.97, 0.92])


def load(p):
    return np.asarray(Image.open(p).convert('RGB').resize((W, H), Image.LANCZOS), np.float32) / 255.0


def smooth(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def params(u):
    out = []
    for i in range(3):
        p = min(1, max(0, (u - DELAYS[i]) / 0.78))
        l = float(smooth(min(1, p / 0.3)))
        f = max(0.0, min(1.0, (p - 0.2) / 0.8)) ** 2.2
        d = np.array(DIRS[i]) / np.linalg.norm(DIRS[i])
        out.append((d * f * 1.6, ANGLES[i] * (0.25 * l + f), 1 - 0.045 * l, l))
    return out


def frame(old, new, u, asp):
    ys, xs = np.mgrid[0:H, 0:W]
    uvx, uvy = (xs + 0.5) / W, 1 - (ys + 0.5) / H
    acc_rgb, acc_a = new * 0, np.zeros((H, W))
    hp = np.stack([uvx * asp, uvy], -1) / 0.0085
    hp = np.stack([hp[..., 0] + hp[..., 1], hp[..., 1] - hp[..., 0]], -1) * 0.7071
    halftone = (np.linalg.norm(hp - np.floor(hp) - 0.5, axis=-1) <= 0.30).astype(np.float32)

    def to_src(i, off, ang, sc, extra):
        c = np.array(CENTERS[i]) * [asp, 1]
        qx = uvx * asp - c[0] - off[0] * asp - extra[0]
        qy = uvy - c[1] - off[1] - extra[1]
        s, co = math.sin(-ang), math.cos(-ang)
        rx, ry = (qx * co - qy * s) / sc + c[0], (qx * s + qy * co) / sc + c[1]
        return rx / asp, ry

    def dist(sx, sy, i):
        px, py = sx * asp, sy
        d = np.full(px.shape, 1e5)
        pts = PANELS[i]
        for k in range(4):
            ax, ay = pts[k][0] * asp, pts[k][1]
            bx, by = pts[(k + 1) % 4][0] * asp, pts[(k + 1) % 4][1]
            ex, ey = bx - ax, by - ay
            n = math.hypot(ey, ex)
            d = np.minimum(d, ((px - ax) * ey + (py - ay) * -ex) / n)
        return d

    for i, (off, ang, sc, lift) in enumerate(params(u)):
        sx, sy = to_src(i, off, ang, sc, (0.016 * lift, -0.024 * lift))
        m = (dist(sx, sy, i) > 0) & (lift > 0.001)
        sa = 0.38 * lift * halftone
        acc_rgb[m] *= (1 - sa[m])[:, None]
        acc_a[m] = sa[m] + acc_a[m] * (1 - sa[m])
        sx, sy = to_src(i, off, ang, sc, (0, 0))
        d = dist(sx, sy, i)
        m = d > 0
        rim, ink = 0.006 * lift, 0.0055 * lift
        cx = np.clip((sx * (W - 1)).astype(int), 0, W - 1)
        cy = np.clip(((1 - sy) * (H - 1)).astype(int), 0, H - 1)
        col = old[cy, cx]
        col = np.where((d < rim)[..., None], PAPER, np.where((d < rim + ink)[..., None], INK, col))
        acc_rgb[m] = col[m]
        acc_a[m] = 1
    return np.clip(acc_rgb + new * (1 - acc_a)[..., None], 0, 1)


def main():
    old, new, dst = load(sys.argv[1]), load(sys.argv[2]), sys.argv[3]
    n = int(DUR * FPS)
    frames = [old] * 10 + [frame(old, new, i / n, W / H) for i in range(n + 1)] + [new] * 15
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
        picks = [frames[10 + int(n * t)] for t in (0.1, 0.25, 0.4, 0.55, 0.7, 0.85)]
        sheet = Image.new('RGB', (W // 2 * 3, H // 2 * 2))
        for j, f in enumerate(picks):
            sheet.paste(Image.fromarray((f * 255).astype(np.uint8)).resize((W // 2, H // 2)), (j % 3 * (W // 2), j // 3 * (H // 2)))
        sheet.save(sys.argv[sys.argv.index('--sheet') + 1], quality=90)
    print('ok')


if __name__ == '__main__':
    main()
