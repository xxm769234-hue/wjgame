# -*- coding: utf-8 -*-
"""导入用户提供的音效（Temp/user_sfx/mono/<clip>.wav，已转 48kHz 单声道），对齐、裁剪后替换动画音轨。

对齐：攻击类在 -1.2~+0.6 秒内搜索整体平移量，使命中帧附近的能量尽量大、同时尽量少裁掉声音；
     增益/治疗类（无命中帧）从 0 秒开始。
处理：裁剪/补齐到动画时长、按平均响度归一（与其他战斗音效一致）、软限幅、首尾淡入淡出。
绑定：沿用 import_sfx.bind（覆盖全片一条音轨，audioCuesIncludeImpacts=1，旧引用已备份）。
"""
import json
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import import_sfx as I
from render_clip_video import find_clip, parse_sequence

ROOT = I.ROOT
SRC = os.path.join(ROOT, 'Temp', 'user_sfx', 'mono')
OUT = os.path.join(ROOT, 'Assets', '_Project', 'Art', 'AnimationLibrary', 'BattleSfxUser')


def env(v, sr, step=0.025):
    k = int(sr * step)
    return np.array([np.sqrt((v[i:i + k] ** 2).mean()) for i in range(0, len(v), k)]), step


def best_shift(v, sr, hits, dur):
    if not hits:
        return 0.0
    e, step = env(v, sr)
    total = (v ** 2).sum() + 1e-12
    med = np.median(e[e > 0]) + 1e-9
    best, best_s = None, 0.0
    for s in np.arange(-1.2, 0.61, 0.025):
        # 声音时间 t_snd = t_clip - s
        hs = []
        for h in hits:
            a, b = int((h - s - 0.05) / step), int((h - s + 0.15) / step) + 1
            seg = e[max(0, a):max(0, b)]
            hs.append(seg.max() / med if len(seg) else 0.0)
        a0, a1 = int(max(0.0, -s) * sr), int(min(len(v), (dur - s) * sr))
        kept = (v[a0:max(a0, a1)] ** 2).sum() / total
        score = float(np.mean(hs)) + 4.0 * kept
        if best is None or score > best:
            best, best_s = score, s
    return float(best_s)


def fit(v, sr, shift, dur):
    n = int(round(dur * sr))
    out = np.zeros(n)
    a = int(round(shift * sr))
    src0, dst0 = (0, a) if a >= 0 else (-a, 0)
    m = min(len(v) - src0, n - dst0)
    if m > 0:
        out[dst0:dst0 + m] = v[src0:src0 + m]
    out -= out.mean()
    rms = float(np.sqrt((out ** 2).mean()))
    if rms > 1e-5:
        out *= I.TARGET_RMS / rms
    c = 10 ** (-1 / 20)
    out = np.tanh(out / c) * c
    fi = int(0.006 * sr)
    out[:fi] *= np.linspace(0, 1, fi)
    fo = min(int(0.12 * sr), n // 5)
    out[-fo:] *= np.linspace(1, 0, fo) ** 2
    return out


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    os.makedirs(OUT, exist_ok=True)
    report = []
    for f in sorted(os.listdir(SRC)):
        clip = f[:-4]
        seq = parse_sequence(find_clip(clip))
        n = len(seq['frames'])
        dur = seq['duration'] if seq['duration'] > 0 else n / max(1.0, seq['frameRate'])
        T = lambda fr: seq['times'][min(fr, n - 1)] if seq['times'] else fr / n * dur
        hits = [T(fr) for fr in seq['impacts']]
        sr, v = I.read_wav(os.path.join(SRC, f))
        shift = best_shift(v, sr, hits, dur)
        out = fit(v, sr, shift, dur)
        path = os.path.join(OUT, clip + '.wav')
        I.write_wav(path, sr, out)
        meta = path + '.meta'
        if not os.path.exists(meta):
            open(meta, 'w', encoding='utf-8', newline='\n').write(I.META.format(guid=I.guid_for('user/' + clip)))
        import re
        g = re.search(r'guid: (\w+)', open(meta, encoding='utf-8').read()).group(1)
        I.bind(find_clip(clip), clip, g, n, True)
        report.append(dict(clip=clip, source_seconds=round(len(v) / sr, 2), clip_seconds=round(dur, 2), shift=round(shift, 3), hits=[round(h, 2) for h in hits]))
        print('%-26s src %.2fs clip %.2fs shift %+.2fs hits %s' % (clip, len(v) / sr, dur, shift, [round(h, 2) for h in hits]))
    json.dump(report, open(os.path.join(OUT, '_import_report.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
