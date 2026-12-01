# -*- coding: utf-8 -*-
"""剑士斩击音效程序化合成（不依赖模型，可精确对齐命中帧）。

每一刀由四层组成，命中时刻取自动画 impactFrames（按 frameTimes 换算成秒）：
  1. 破空：带通噪声，中心频率从低往高扫（刀速越快越尖），在命中瞬间截止 —— "嗖"
  2. 刃鸣：几条非谐波高频正弦 + 微颤音，快速衰减 —— "铮"
  3. 斩入：瞬态咔声 + 中频噪声爆（肉体/皮甲劈砍感）+ 低频下滑正弦（重量感） —— "噗/咚"
  4. 火花：命中后 0.05~0.2 秒的随机细碎噼啪（重击才加）
最后整体过一个短房间混响和软限幅。参数随机种子固定，结果可复现。
用法：python synth_sword.py [输出目录]
"""
import os
import sys
import wave

import numpy as np
from scipy.signal import butter, sosfilt

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from render_clip_video import find_clip, parse_sequence

SR = 48000

# 每段动画：命中序号 → (破空长度秒, 重量 0~1, 是否火花, 特殊)
SPEC = {
    'Swordsman_NormalAttack_02': [(0.20, 0.55, False, None), (0.24, 0.80, True, None)],
    'Swordsman_SkillAttack_03': [(0.22, 0.60, False, 'spin'), (0.20, 0.65, False, 'spin'), (0.30, 1.00, True, None)],
    'Swordsman_SkillAttack_01': [(0.20, 0.60, False, None), (0.16, 0.80, True, 'thrust'), (0.34, 1.00, True, 'leap')],
}


def bp(x, lo, hi, order=2):
    sos = butter(order, [max(20, lo), min(SR / 2 - 100, hi)], btype='band', fs=SR, output='sos')
    return sosfilt(sos, x)


def lp(x, f, order=2):
    return sosfilt(butter(order, f, btype='low', fs=SR, output='sos'), x)


def hp(x, f, order=2):
    return sosfilt(butter(order, f, btype='high', fs=SR, output='sos'), x)


def whoosh(rng, length, weight, spin=False):
    n = int(length * SR)
    noise = rng.standard_normal(n)
    out = np.zeros(n)
    # 分块扫频带通：中心频率 400Hz → 3.5kHz（重刀略低），模拟刀刃加速
    blocks = 24
    edges = np.linspace(0, n, blocks + 1).astype(int)
    f0, f1 = 350 + 150 * (1 - weight), 2600 + 1400 * (1 - weight)
    for i in range(blocks):
        a, b = edges[i], edges[i + 1]
        u = (i + 0.5) / blocks
        fc = f0 * (f1 / f0) ** (u ** 1.6)
        seg = bp(noise[max(0, a - 256):b], fc * 0.55, fc * 1.6)[-(b - a):]
        out[a:b] = seg
    t = np.linspace(0, 1, n)
    env = t ** 2.2 * (1 - 0.15 * t)                 # 越来越响，命中处最强
    if spin:
        env *= 0.75 + 0.25 * np.sin(2 * np.pi * 9 * t * length)   # 旋转斩的气流起伏
    out *= env
    return out / (np.abs(out).max() + 1e-9) * (0.55 + 0.15 * weight)


def ring(rng, weight, length=0.45):
    n = int(length * SR)
    t = np.arange(n) / SR
    base = rng.uniform(2300, 2900) * (1 - 0.18 * weight)
    ratios = [1.0, 1.47, 2.09, 2.76, 3.61]
    out = np.zeros(n)
    for k, r in enumerate(ratios):
        f = base * r * (1 + 0.003 * np.sin(2 * np.pi * rng.uniform(5, 9) * t))
        out += np.sin(2 * np.pi * np.cumsum(f) / SR + rng.uniform(0, 6.28)) * np.exp(-t * (9 + 6 * k)) / (1 + 0.6 * k)
    return out / (np.abs(out).max() + 1e-9) * (0.32 + 0.12 * weight)


def chop(rng, weight):
    n = int(0.5 * SR)
    t = np.arange(n) / SR
    click = np.zeros(n)
    click[:int(0.003 * SR)] = rng.standard_normal(int(0.003 * SR)) * np.linspace(1, 0, int(0.003 * SR))
    click = hp(click, 2500)
    flesh = bp(rng.standard_normal(n), 250, 2400) * np.exp(-t * (32 - 10 * weight))
    f = 115 * (1 - 0.35 * weight) * np.exp(-t * 6) + 45
    thump = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * (14 - 5 * weight))
    crunch = lp(rng.standard_normal(n), 900) * np.exp(-t * 55)
    out = 0.9 * click + (0.55 + 0.25 * weight) * flesh / (np.abs(flesh).max() + 1e-9) \
        + (0.45 + 0.55 * weight) * thump + 0.35 * weight * crunch / (np.abs(crunch).max() + 1e-9)
    return out / (np.abs(out).max() + 1e-9) * (0.8 + 0.2 * weight)


def sparks(rng, length=0.25):
    n = int(length * SR)
    out = np.zeros(n)
    for _ in range(rng.integers(14, 22)):
        p = int(rng.uniform(0.01, 0.9) ** 1.6 * n)
        m = int(rng.uniform(0.0005, 0.002) * SR)
        if p + m < n:
            out[p:p + m] += rng.standard_normal(m) * np.exp(-np.linspace(0, 5, m)) * rng.uniform(0.3, 1.0)
    return hp(out, 3500) * 0.5


def energy_burst(rng, length=0.35):
    n = int(length * SR)
    t = np.arange(n) / SR
    crack = hp(rng.standard_normal(n), 1800) * (rng.random(n) < 0.08) * np.exp(-t * 9)
    zap = np.sin(2 * np.pi * np.cumsum(900 - 600 * t / length) / SR) * np.exp(-t * 12)
    return (0.5 * crack / (np.abs(crack).max() + 1e-9) + 0.35 * zap)


def reverb(x, rng, length=0.35, mix=0.18):
    n = int(length * SR)
    ir = rng.standard_normal(n) * np.exp(-np.arange(n) / SR * 14)
    ir = lp(ir, 5000)
    wet = np.convolve(x, ir)[:len(x)]
    return x + mix * wet / (np.abs(wet).max() + 1e-9) * np.abs(x).max()


def place(buf, sig, start):
    a = int(start * SR)
    if a < 0:
        sig, a = sig[-a:], 0
    b = min(len(buf), a + len(sig))
    if b > a:
        buf[a:b] += sig[:b - a]


def synth(clip, seed=20261126):
    seq = parse_sequence(find_clip(clip))
    n = len(seq['frames'])
    dur = seq['duration'] if seq['duration'] > 0 else n / max(1.0, seq['frameRate'])
    T = lambda f: seq['times'][min(f, n - 1)] if seq['times'] else f / n * dur
    hits = [T(f) for f in seq['impacts']]
    rng = np.random.default_rng(seed)
    buf = np.zeros(int(dur * SR) + SR)
    for i, h in enumerate(hits):
        length, weight, spark, special = SPEC[clip][min(i, len(SPEC[clip]) - 1)]
        if i > 0:
            length = min(length, (h - hits[i - 1]) * 0.8)
        if special == 'leap':          # 起跳前的衣摆与预备破空
            place(buf, whoosh(rng, 0.35, 0.2) * 0.35, h - 0.62)
        place(buf, whoosh(rng, length, weight, spin=(special == 'spin')), h - length)
        place(buf, chop(rng, weight), h)
        place(buf, ring(rng, weight), h + 0.004)
        if spark:
            place(buf, sparks(rng), h + 0.03)
        if special == 'thrust':
            place(buf, energy_burst(rng), h - 0.05)
    out = reverb(buf, rng)[:int(round(dur * SR))]
    out = out / (np.abs(out).max() + 1e-9) * 0.97
    out = np.tanh(out * 1.4) / np.tanh(1.4)
    fade = int(0.15 * SR)
    out[-fade:] *= np.linspace(1, 0, fade) ** 2
    return out * 0.89


def write(path, v):
    pcm = np.clip(v * 32767, -32768, 32767).astype(np.int16)
    w = wave.open(path, 'wb')
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(SR)
    w.writeframes(pcm.tobytes())
    w.close()


if __name__ == '__main__':
    out_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.join('Temp', 'foley', 'sword_synth')
    os.makedirs(out_dir, exist_ok=True)
    for clip in SPEC:
        write(os.path.join(out_dir, clip + '_sfx.wav'), synth(clip))
        print('ok', clip)
