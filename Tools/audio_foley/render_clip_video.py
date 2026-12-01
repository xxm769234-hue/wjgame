# -*- coding: utf-8 -*-
"""把战斗动画（本体 + 绑定特效 + 命中闪光的目标）按游戏内真实节奏渲染成 MP4，供混元 Foley 视频转音效使用。

放置规则按 BattleActionEffects.Sample 简化：投射物从施法点飞向目标、Enemy 类特效在目标身上、
Caster/Ally 类在施法者身上；特效帧号插值与引擎一致。时间轴使用 frameTimes / playbackDuration。
用法（需 PyAV，使用 ComfyUI 的 venv）：python render_clip_video.py <clip名> <输出.mp4> [--sheet 预览.png]
"""
import glob
import io
import json
import math
import os
import re
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
ANIM = os.path.join(ROOT, 'Assets', '_Project', 'Resources', 'BattleAnimations')
W, H, FPS = 640, 360, 25
GROUND = 300


# ------------------------------------------------------------------ 资源索引
def _build_index():
    cache = os.path.join(ROOT, 'Temp', 'foley_guid_index.json')
    if os.path.exists(cache):
        return json.load(open(cache, encoding='utf-8'))
    idx = {}
    for meta in glob.glob(os.path.join(ROOT, 'Assets', '**', '*.meta'), recursive=True):
        if not (meta.endswith('.png.meta') or meta.endswith('.asset.meta')):
            continue
        with io.open(meta, encoding='utf-8', errors='ignore') as f:
            head = f.read(120)
        m = re.search(r'guid: ([0-9a-f]{32})', head)
        if m:
            idx[m.group(1)] = meta[:-5]
    os.makedirs(os.path.dirname(cache), exist_ok=True)
    json.dump(idx, open(cache, 'w', encoding='utf-8'))
    return idx


GUID = _build_index()
_sprite_cache, _img_cache = {}, {}


def read(path):
    return io.open(path, encoding='utf-8', newline='').read().replace('\r\n', '\n')


def sprites_of(png):
    if png in _sprite_cache:
        return _sprite_cache[png]
    text = read(png + '.meta')
    ppu = float(re.search(r'spritePixelsToUnits: ([\d.]+)', text).group(1))
    out = {}
    for block in re.split(r'\n    - serializedVersion: 2\n', text)[1:]:
        rid = re.search(r'internalID: (-?\d+)', block)
        rect = re.search(r'rect:\s*\n\s*serializedVersion: 2\s*\n\s*x: ([\d.]+)\s*\n\s*y: ([\d.]+)\s*\n\s*width: ([\d.]+)\s*\n\s*height: ([\d.]+)', block)
        # pivot 有单行 {x:, y:} 与多行两种写法，都要识别；否则会退回底部中心，导致预览抖动
        pivot = re.search(r'pivot: \{x: ([-\d.e]+), y: ([-\d.e]+)\}', block) or re.search(r'pivot:\s*\n\s*x: ([-\d.e]+)\s*\n\s*y: ([-\d.e]+)', block)
        if rid and rect:
            x, y, w, h = (float(v) for v in rect.groups())
            px, py = (float(v) for v in pivot.groups()) if pivot else (0.5, 0.0)
            out[int(rid.group(1))] = (x, y, w, h, px, py)
    if re.search(r'^  spriteMode: 1\s*$', text, re.M):
        pv = re.search(r'spritePivot: \{x: ([-\d.e]+), y: ([-\d.e]+)\}', text)
        px, py = (float(v) for v in pv.groups()) if pv else (0.5, 0.0)
        w, h = Image.open(png).size
        out[21300000] = (0.0, 0.0, float(w), float(h), px, py)
    _sprite_cache[png] = (out, ppu)
    return _sprite_cache[png]


def sprite(ref):
    """返回 (RGBA 图, pivot 像素 x, pivot 像素 y(自上), ppu)。"""
    fid, guid = ref
    png = GUID.get(guid)
    if not png:
        return None
    rects, ppu = sprites_of(png)
    if fid not in rects:
        return None
    x, y, w, h, px, py = rects[fid]
    if png not in _img_cache:
        _img_cache[png] = Image.open(png).convert('RGBA')
        if len(_img_cache) > 40:
            _img_cache.pop(next(iter(_img_cache)))
    img = _img_cache[png]
    crop = img.crop((int(x), int(img.height - (y + h)), int(x + w), int(img.height - y)))
    return crop, px * w, (1 - py) * h, ppu


# ------------------------------------------------------------------ 序列与特效解析
def parse_sequence(path):
    t = read(path)
    head = t.split('  effects:')[0]
    frames_block = re.search(r'^  frames:\n((?:  - \{fileID: -?\d+, guid: [0-9a-f]+, type: 3\}\n)+)', head, re.M)
    frames = [(int(a), b) for a, b in re.findall(r'fileID: (-?\d+), guid: ([0-9a-f]+)', frames_block.group(1))] if frames_block else []
    num = lambda k, d=0.0: float(re.search(r'^  ' + k + r': ([-\d.e]+)\s*$', t, re.M).group(1)) if re.search(r'^  ' + k + r': ([-\d.e]+)\s*$', t, re.M) else d
    ft = re.search(r'^  frameTimes:\n((?:  - [-\d.e]+\n)+)', t, re.M)
    times = [float(v) for v in re.findall(r'- ([-\d.e]+)', ft.group(1))] if ft else None
    impacts = []
    im = re.search(r'^  impactFrames: ([0-9a-f]+)\s*$', t, re.M)
    if im:
        raw = bytes.fromhex(im.group(1))
        impacts = [int.from_bytes(raw[i:i + 4], 'little', signed=True) for i in range(0, len(raw), 4)]
    else:
        im = re.search(r'^  impactFrames:\n((?:  - -?\d+\n)+)', t, re.M)
        if im:
            impacts = [int(v) for v in re.findall(r'- (-?\d+)', im.group(1))]
    effects = []
    if '  effects:' in t:
        eblock = t.split('  effects:', 1)[1]
        eblock = re.split(r'\n  [a-zA-Z]', '\n' + eblock, maxsplit=1)[0] if False else eblock
        for b in eblock.split('  - effect: ')[1:]:
            stop = re.search(r'\n  [a-zA-Z]', b)
            if stop:
                b = b[:stop.start()]
            g = re.search(r'guid: (\w+)', b)
            f = lambda k, d=0.0: float(re.search(r'\n    ' + k + r': ([-\d.e]+)', b).group(1)) if re.search(r'\n    ' + k + r': ([-\d.e]+)', b) else d
            v2 = lambda k: tuple(float(x) for x in re.search(r'\n    ' + k + r': \{x: ([-\d.e]+), y: ([-\d.e]+)\}', b).groups()) if re.search(r'\n    ' + k + r': \{x', b) else (0.0, 0.0)
            keys = [(float(fr), float(x), float(y)) for fr, x, y in re.findall(r'- frame: ([-\d.e]+)\n\s+localPosition: \{x: ([-\d.e]+), y: ([-\d.e]+)\}', b)]
            effects.append(dict(guid=g.group(1) if g else None, placement=int(f('placement')), start=f('startFrame'), launch=f('launchFrame'),
                                contact=f('contactFrame'), end=f('endFrame'), first=f('firstEffectFrame'), launchE=f('launchEffectFrame'),
                                contactE=f('contactEffectFrame'), width=f('width', 3.0), preserve=int(f('preserveSourceScale')),
                                flip=int(f('flipX')), source=v2('sourceOffset'), keys=keys, tbody=v2('targetBodyOffset'),
                                toff=v2('targetOffset'), arc=f('arcHeight'), pdir=v2('projectileDirection'), pdist=f('projectileDistance')))
    return dict(frames=frames, frameRate=num('frameRate', 24), duration=num('playbackDuration', 0.0), times=times,
                impacts=impacts, effects=effects, approach=num('approachDistance'), audio_ref=num('audioReferenceDuration'))


def load_effect(guid):
    p = GUID.get(guid)
    if not p:
        return None
    t = read(p)
    sg = re.search(r'sequence: \{fileID: 11400000, guid: (\w+)', t)
    if not sg or sg.group(1) not in GUID:
        return None
    anchors = [(float(x), float(y)) for x, y in re.findall(r'  - \{x: ([-\d.e]+), y: ([-\d.e]+)\}', t.split('frameAnchors:')[1].split('\n  ' + 'projectileForward')[0])] if 'frameAnchors:' in t else []
    ref_w = float(re.search(r'referenceWidth: ([\d.e-]+)', t).group(1)) if 'referenceWidth' in t else 1.0
    seq = parse_sequence(GUID[sg.group(1)])
    return dict(name=os.path.basename(p), seq=seq, anchors=anchors, ref_w=ref_w)


def find_clip(name):
    hits = glob.glob(os.path.join(ANIM, '**', name + '.asset'), recursive=True)
    if not hits:
        raise SystemExit('clip not found: ' + name)
    return hits[0]


def entry_of(clip):
    t = read(os.path.join(ROOT, 'Assets', '_Project', 'Resources', 'BattleAnimationCatalog.asset'))
    for blk in t.split('  - key: ')[1:]:
        if re.search(r'- id: ' + re.escape(clip) + r'\n', blk) or ('/' + clip + '\n') in blk:
            sfr = re.search(r'sourceFacingRight: (\d)', blk)
            return dict(key=blk.split('\n')[0], facing_right=(sfr.group(1) == '1') if sfr else True)
    return dict(key='?', facing_right=True)


# ------------------------------------------------------------------ 渲染
def frame_at(seq, t):
    n = len(seq['frames'])
    dur = seq['duration'] if seq['duration'] > 0 else n / max(1.0, seq['frameRate'])
    if t >= dur:
        return float(n)
    if seq['times'] and len(seq['times']) == n:
        i = max(k for k in range(n) if seq['times'][k] <= t)
        end = seq['times'][i + 1] if i + 1 < n else dur
        return i + (t - seq['times'][i]) / max(1e-6, end - seq['times'][i])
    return t / dur * n


def paste(canvas, spr, foot_x, foot_y, scale, mirror, alpha=1.0, rot=0.0):
    img, pvx, pvy, ppu = spr
    s = scale / ppu
    w, h = max(1, int(img.width * s)), max(1, int(img.height * s))
    im = img.resize((w, h), Image.LANCZOS)
    pvx, pvy = pvx * s, pvy * s
    if mirror < 0:
        im = im.transpose(Image.FLIP_LEFT_RIGHT)
        pvx = w - pvx
    if alpha < 1.0:
        a = np.asarray(im).astype(np.float32)
        a[..., 3] *= alpha
        im = Image.fromarray(a.astype(np.uint8))
    canvas.alpha_composite(im, (int(foot_x - pvx), int(foot_y - pvy))) if 0 <= int(foot_x - pvx) and 0 <= int(foot_y - pvy) and int(foot_x - pvx) + w <= W and int(foot_y - pvy) + h <= H else canvas.paste(im, (int(foot_x - pvx), int(foot_y - pvy)), im)


def background():
    bg = Image.new('RGBA', (W, H), (0, 0, 0, 255))
    g = np.linspace(0, 1, H)[:, None]
    arr = np.zeros((H, W, 4), np.uint8)
    arr[..., 0] = (52 + 30 * g).astype(np.uint8)
    arr[..., 1] = (62 + 28 * g).astype(np.uint8)
    arr[..., 2] = (78 + 10 * g).astype(np.uint8)
    arr[..., 3] = 255
    arr[GROUND:, :, :3] = (70, 66, 58)
    return Image.fromarray(arr)


def render(clip, out_mp4, sheet=None):
    import av
    seq = parse_sequence(find_clip(clip))
    ent = entry_of(clip)
    n = len(seq['frames'])
    dur = seq['duration'] if seq['duration'] > 0 else n / max(1.0, seq['frameRate'])
    first = sprite(seq['frames'][0])
    bbox = first[0].getchannel('A').point(lambda v: 255 if v > 40 else 0).getbbox() or (0, 0, first[0].width, first[0].height)
    body_units = (bbox[3] - bbox[1]) / first[3]
    U = 170.0 / max(0.5, body_units)          # 1 单位 = U 像素，本体约 170px 高
    mirror = 1.0 if ent['facing_right'] else -1.0
    caster_x = 170
    melee = seq['approach'] > 0
    target_x = caster_x + (seq['approach'] * U + 0.9 * U if melee else 4.2 * U)
    target_x = min(W - 70, max(caster_x + 150, target_x))
    target_h = 150
    effects = [(b, load_effect(b['guid'])) for b in seq['effects']]
    effects = [(b, e) for b, e in effects if e and e['seq']['frames']]
    impacts = seq['impacts'] or ([int(n * 0.45)] if True else [])
    container = av.open(out_mp4, mode='w')
    stream = container.add_stream('libx264', rate=FPS)
    stream.width, stream.height, stream.pix_fmt = W, H, 'yuv420p'
    stream.options = {'crf': '18', 'preset': 'veryfast'}
    total = max(1, int(round(dur * FPS)))
    shots = []
    for k in range(total):
        t = k / FPS
        sf = frame_at(seq, t)
        fi = min(n - 1, int(sf))
        cv = background()
        d = ImageDraw.Draw(cv)
        # 目标：命中时白闪 + 轻微后仰
        flash = max([max(0.0, 1 - abs(sf - f) / 2.5) for f in impacts] + [0.0])
        tx = target_x + 6 * flash
        col = tuple(int(c + (255 - c) * flash) for c in (120, 112, 104))
        d.rounded_rectangle((tx - 32, GROUND - target_h, tx + 32, GROUND), 24, fill=col + (255,))
        d.ellipse((tx - 46, GROUND - 6, tx + 46, GROUND + 8), fill=(40, 38, 34, 255))
        # 地面特效（在本体之后画会被遮挡的放前面）
        layers = []
        for b, e in effects:
            if not (b['start'] <= sf < b['end']):
                continue
            en = len(e['seq']['frames'])
            if b['placement'] == 1 and sf < b['launch']:
                ef = interp(sf, b['start'], b['launch'], b['first'], b['launchE'])
            elif sf < b['contact']:
                ef = interp(sf, b['launch'] if b['placement'] == 1 else b['start'], b['contact'], b['launchE'] if b['placement'] == 1 else b['first'], b['contactE'])
            else:
                ef = interp(sf, b['contact'], b['end'], b['contactE'], en - 1)
            if b['preserve'] and b['start'] == 0 and b['contact'] == 0 and en == n:
                ef = sf
            efi = int(min(en - 1, max(0, ef)))
            spr = sprite(e['seq']['frames'][efi])
            if spr is None:
                continue
            scale = U if b['preserve'] else b['width'] * U / max(0.01, e['ref_w'])
            anchor = e['anchors'][efi] if efi < len(e['anchors']) else (0.0, 0.0)
            pl = b['placement']
            body_c = (tx, GROUND - target_h * 0.5 - b['tbody'][1] * target_h)
            if pl in (1, 12):
                if b['keys']:
                    kx, ky = key_at(b['keys'], min(sf, b['launch']))
                    ox, oy = caster_x + kx * U * mirror, GROUND - ky * U
                else:
                    ox, oy = caster_x + b['source'][0] * 170 * mirror, GROUND - b['source'][1] * 170
                if b['contact'] > b['launch']:
                    p = min(1.0, max(0.0, (sf - b['launch']) / (b['contact'] - b['launch']))) if sf >= b['launch'] else 0.0
                    p = p * (0.68 + 0.32 * p)
                    x = ox + (body_c[0] - ox) * p
                    y = oy + (body_c[1] - oy) * p - math.sin(p * math.pi) * b['arc'] * U
                else:
                    x, y = ox, oy
            elif pl in (0,):
                x, y = body_c
            elif pl in (2, 7):
                x, y = tx, GROUND
            elif pl == 4 or pl == 11:
                x, y = caster_x, GROUND - 190
            else:
                x, y = caster_x, GROUND
            fm = (-1 if b['flip'] else 1) * mirror
            x -= anchor[0] * scale * fm
            y += anchor[1] * scale
            tail = min(3.0, (b['end'] - b['contact']) * 0.3)
            alpha = 1.0
            if tail > 0:
                u = min(1.0, max(0.0, (b['end'] - sf) / tail))
                alpha = u * u * (3 - 2 * u)
            layers.append((pl in (2, 3, 6, 7, 8), spr, x, y, scale, fm, alpha))
        for ground, spr, x, y, s, fm, a in layers:
            if ground:
                paste(cv, spr, x, y, s, fm, a)
        paste(cv, sprite(seq['frames'][fi]), caster_x, GROUND, U, mirror)
        for ground, spr, x, y, s, fm, a in layers:
            if not ground:
                paste(cv, spr, x, y, s, fm, a)
        frame = av.VideoFrame.from_image(cv.convert('RGB'))
        for packet in stream.encode(frame):
            container.mux(packet)
        if sheet and k % max(1, total // 8) == 0 and len(shots) < 8:
            shots.append(cv.convert('RGB').resize((W // 2, H // 2)))
    for packet in stream.encode():
        container.mux(packet)
    container.close()
    if sheet and shots:
        s = Image.new('RGB', (W // 2 * 4, H // 2 * 2))
        for i, im in enumerate(shots):
            s.paste(im, (i % 4 * (W // 2), i // 4 * (H // 2)))
        s.save(sheet)
    return dict(clip=clip, duration=dur, frames=n, impacts=impacts, effects=[e['name'] for _, e in effects], entry=ent['key'],
                audio_ref=seq['audio_ref'], video_frames=total)


def interp(v, a, b, f, l):
    return f + (l - f) * (min(1.0, max(0.0, (v - a) / (b - a))) if b > a else 1.0)


def key_at(keys, f):
    off = keys[0][1:]
    for i in range(1, len(keys)):
        p, c = keys[i - 1], keys[i]
        u = min(1.0, max(0.0, (f - p[0]) / (c[0] - p[0]))) if c[0] > p[0] else 1.0
        off = (p[1] + (c[1] - p[1]) * u, p[2] + (c[2] - p[2]) * u)
        if f <= c[0]:
            break
    return off


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    clip, out = sys.argv[1], sys.argv[2]
    sheet = sys.argv[sys.argv.index('--sheet') + 1] if '--sheet' in sys.argv else None
    print(json.dumps(render(clip, out, sheet), ensure_ascii=False))
