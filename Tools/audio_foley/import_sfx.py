# -*- coding: utf-8 -*-
"""把 Foley 生成的音效处理后导入工程，并绑定到对应战斗动画。

处理：取单声道 → 裁剪/补齐到动画实际时长 → 峰值归一化到 -1 dBFS → 末尾 0.2 秒淡出 → 48kHz 16-bit WAV。
绑定：动画 audioCues 替换为一条覆盖全片的音轨（startFrame 0 ~ 帧数），audioCuesIncludeImpacts = 1；
     音效按调整后的真实节奏生成，所以 audioReferenceDuration 置 0（音轨随 frameTimes 实际时长播放）。
旧音轨引用备份到 Tools/audio_foley/previous_cues.json，可据此还原。
用法：python import_sfx.py [clip ...]
"""
import hashlib
import io
import json
import os
import re
import sys
import wave

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT_DIR = os.path.join(ROOT, 'Assets', '_Project', 'Art', 'AnimationLibrary', 'BattleSfxFoley')
RAW = os.path.join(ROOT, 'Temp', 'foley', 'raw')
BACKUP = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'previous_cues.json')
VOLUME = 0.8
CLIP_VOLUMES = {'Priest_Buff_01': 0.55, 'Priest_Buff_02': 0.55}
TARGET_RMS = 0.16
HIT_SCORE_MIN = 1.8
META = '''fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 7
  defaultSettings:
    serializedVersion: 2
    loadType: 0
    sampleRateSetting: 0
    sampleRateOverride: 44100
    compressionFormat: 0
    quality: 1
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: 0
  normalize: 1
  loadInBackground: 0
  ambisonic: 0
  3D: 1
  userData:
  assetBundleName:
  assetBundleVariant:
'''


def read_wav(path):
    w = wave.open(path)
    sr, ch, sw, n = w.getframerate(), w.getnchannels(), w.getsampwidth(), w.getnframes()
    raw = w.readframes(n)
    if sw == 3:
        b = np.frombuffer(raw, np.uint8).reshape(-1, 3)
        v = (b[:, 0].astype(np.int32) | (b[:, 1].astype(np.int32) << 8) | (b[:, 2].astype(np.int32) << 16))
        v = np.where(v >= 1 << 23, v - (1 << 24), v) / float(1 << 23)
    elif sw == 2:
        v = np.frombuffer(raw, np.int16) / 32768.0
    else:
        v = np.frombuffer(raw, np.int32) / float(1 << 31)
    return sr, v.reshape(-1, ch).mean(1)


def write_wav(path, sr, v):
    pcm = np.clip(v * 32767.0, -32768, 32767).astype(np.int16)
    w = wave.open(path, 'wb')
    w.setnchannels(1)
    w.setsampwidth(2)
    w.setframerate(sr)
    w.writeframes(pcm.tobytes())
    w.close()


def guid_for(name):
    return hashlib.md5(('shuyu-battle-foley/' + name).encode('utf-8')).hexdigest()


def process(clip, duration):
    sr, v = read_wav(os.path.join(RAW, clip + '_sfx.wav'))
    n = int(round(duration * sr))
    v = v[:n] if len(v) >= n else np.concatenate([v, np.zeros(n - len(v))])
    v = v - v.mean()
    # 按平均响度归一（目标 RMS 0.16），再用软限幅把峰值压在 -1 dBFS 以内，避免持续铺底的音效比打击声还吵
    rms = float(np.sqrt((v ** 2).mean()))
    if rms > 1e-5:
        v = v * (TARGET_RMS / rms)
    ceiling = 10 ** (-1 / 20)
    v = np.tanh(v / ceiling) * ceiling
    fade = min(int(0.2 * sr), n // 4)
    if fade > 0:
        v[-fade:] *= np.linspace(1.0, 0.0, fade) ** 2
    os.makedirs(OUT_DIR, exist_ok=True)
    out = os.path.join(OUT_DIR, clip + '.wav')
    write_wav(out, sr, v)
    meta = out + '.meta'
    if not os.path.exists(meta):
        io.open(meta, 'w', encoding='utf-8', newline='\n').write(META.format(guid=guid_for(clip)))
    g = re.search(r'guid: (\w+)', io.open(meta, encoding='utf-8').read()).group(1)
    return g, float(np.sqrt((v ** 2).mean()))


def hit_score(clip, raw_dir):
    """命中后 0.25 秒内能量峰 / 全片中位能量，取各命中点最小值；越大说明打击声越突出。"""
    from render_clip_video import find_clip, parse_sequence
    seq = parse_sequence(find_clip(clip))
    n = len(seq['frames'])
    sr, v = read_wav(os.path.join(raw_dir, clip + '_sfx.wav'))
    k = int(sr * 0.05)
    env = np.array([np.sqrt((v[i:i + k] ** 2).mean()) for i in range(0, len(v), k)])
    med = max(1e-6, float(np.median(env)))
    scores = []
    for f in seq['impacts']:
        t = seq['times'][min(f, n - 1)] if seq['times'] else f / n * seq['duration']
        a = int(t / 0.05)
        scores.append(float(env[max(0, a - 1):a + 5].max()) / med)
    return min(scores) if scores else 0.0


def bind(asset, clip, guid, frames, include_impacts=True):
    raw = io.open(asset, encoding='utf-8', newline='').read()
    crlf = '\r\n' in raw
    t = raw.replace('\r\n', '\n')
    old = re.search(r'^  audioCues:(?: \[\])?\n((?:  - clip:.*\n(?:    .*\n)*)*)', t, re.M)
    cue = '  audioCues:\n  - clip: {fileID: 8300000, guid: %s, type: 3}\n    startFrame: 0\n    endFrame: %d\n    volume: %s\n' % (guid, frames, CLIP_VOLUMES.get(clip, VOLUME))
    backup = json.load(open(BACKUP, encoding='utf-8')) if os.path.exists(BACKUP) else {}
    if old:
        if clip not in backup:
            backup[clip] = old.group(0)
        t = t[:old.start()] + cue + t[old.end():]
    else:
        backup.setdefault(clip, '')
        t = re.sub(r'^(  effects:)', cue.replace('\\', '\\\\') + r'\1', t, count=1, flags=re.M) if re.search(r'^  effects:', t, re.M) else t.rstrip('\n') + '\n' + cue
    if re.search(r'^  audioCuesIncludeImpacts: \d', t, re.M):
        t = re.sub(r'^  audioCuesIncludeImpacts: \d', '  audioCuesIncludeImpacts: %d' % int(include_impacts), t, count=1, flags=re.M)
    else:
        t = t.replace(cue, cue + '  audioCuesIncludeImpacts: %d\n' % int(include_impacts), 1)
    t = re.sub(r'^  audioReferenceDuration: [-\d.e]+$', '  audioReferenceDuration: 0', t, count=1, flags=re.M)
    json.dump(backup, open(BACKUP, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    io.open(asset, 'w', encoding='utf-8', newline='').write(t.replace('\n', '\r\n') if crlf else t)


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    from render_clip_video import find_clip, parse_sequence
    clips = sys.argv[1:] or [l.strip() for l in open(os.path.join(os.path.dirname(__file__), 'clips.txt'), encoding='utf-8') if l.strip()]
    for c in clips:
        if not os.path.exists(os.path.join(RAW, c + '_sfx.wav')):
            print('skip (no wav)', c)
            continue
        asset = find_clip(c)
        seq = parse_sequence(asset)
        n = len(seq['frames'])
        dur = seq['duration'] if seq['duration'] > 0 else n / max(1.0, seq['frameRate'])
        score = hit_score(c, RAW)
        include = not seq['impacts'] or score >= HIT_SCORE_MIN   # 打击声不突出时叠加游戏原有命中音
        g, rms = process(c, dur)
        bind(asset, c, g, n, include)
        print('%-28s %.2fs frames=%d rms=%.3f hit=%.1f includeImpacts=%d' % (c, dur, n, rms, score, include))
