# -*- coding: utf-8 -*-
"""把渲染好的动画视频逐个提交到本机 ComfyUI（混元 Foley XL），取回独立音效 WAV。

用法：python run_foley.py [clip ...]   （不带参数 = clips.txt 全部）
输出：Temp/foley/raw/<clip>_sfx.wav 与 Temp/foley/raw/<clip>.json（提示词、种子、参数）
"""
import json
import os
import shutil
import sys
import time
import urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from prompts import PROMPTS, NEG, PROMPTS_SWORD_V2, NEG_SWORD
if os.environ.get('FOLEY_SET') == 'sword2':
    PROMPTS, NEG = dict(PROMPTS, **PROMPTS_SWORD_V2), NEG_SWORD

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
COMFY = 'D:/Video/ComfyUI-master'
URL = 'http://127.0.0.1:8188'
SEED = int(os.environ.get('FOLEY_SEED', '20261126'))
STEPS = int(os.environ.get('FOLEY_STEPS', '30'))
CFG = float(os.environ.get('FOLEY_CFG', '4.5'))
RAW_DIR = os.environ.get('FOLEY_RAW', os.path.join('Temp', 'foley', 'raw'))


def post(path, data):
    req = urllib.request.Request(URL + path, data=json.dumps(data).encode('utf-8'), headers={'Content-Type': 'application/json'})
    return json.loads(urllib.request.urlopen(req, timeout=60).read())


def get(path):
    return json.loads(urllib.request.urlopen(URL + path, timeout=60).read())


def graph(video_name, prompt, prefix):
    return {
        '1': {'class_type': 'LoadVideo', 'inputs': {'file': video_name}},
        '2': {'class_type': 'VideoSoundFXClip', 'inputs': {'video': ['1', 0], 'start_seconds': 0.0, 'duration_seconds': 0.0}},
        '3': {'class_type': 'HunyuanModelLoader', 'inputs': {'model_name': 'hunyuanvideo_foley_xl.safetensors', 'precision': 'bf16', 'quantization': 'none'}},
        '4': {'class_type': 'HunyuanDependenciesLoader', 'inputs': {'vae_name': 'vae_128d_48k_fp16.safetensors', 'synchformer_name': 'synchformer_state_dict_fp16.safetensors'}},
        '5': {'class_type': 'HunyuanBlockSwap', 'inputs': {'blocks_to_swap': 24, 'use_non_blocking': False, 'prefetch_blocks': 0, 'block_swap_debug': False}},
        '6': {'class_type': 'VideoSoundFXGenerate', 'inputs': {'video_clip': ['2', 0], 'hunyuan_model': ['3', 0], 'hunyuan_deps': ['4', 0], 'block_swap_args': ['5', 0],
                                                               'prompt': prompt, 'negative_prompt': NEG, 'steps': STEPS, 'cfg_scale': CFG, 'seed': SEED, 'segment_seconds': 6.0}},
        '8': {'class_type': 'VideoSoundFXExport', 'inputs': {'video_clip': ['2', 0], 'audio': ['6', 0], 'sfx_volume': 1.0, 'original_volume': 0.0,
                                                             'audio_offset_seconds': 0.0, 'filename_prefix': prefix}},
    }


def run(clip):
    src = os.path.join(ROOT, 'Temp', 'foley', 'video', clip + '.mp4')
    name = 'foley_shuyu_' + clip + '.mp4'
    shutil.copyfile(src, os.path.join(COMFY, 'input', name))
    prefix = 'Video_SoundFX/ShuYu_%s_s%d' % (clip, SEED)
    resp = post('/prompt', {'prompt': graph(name, PROMPTS[clip], prefix), 'client_id': 'shuyu-foley'})
    pid = resp['prompt_id']
    t0 = time.time()
    while True:
        time.sleep(3)
        h = get('/history/' + pid)
        if pid in h:
            st = h[pid].get('status', {})
            if st.get('status_str') == 'error' or not st.get('completed', True):
                raise RuntimeError('%s failed: %s' % (clip, json.dumps(st)[:800]))
            break
        if time.time() - t0 > 900:
            raise RuntimeError(clip + ' timed out')
    out_dir = os.path.join(COMFY, 'output', 'Video_SoundFX')
    cands = sorted([f for f in os.listdir(out_dir) if f.startswith('ShuYu_%s_s%d' % (clip, SEED)) and f.endswith('_sfx.wav')],
                   key=lambda f: os.path.getmtime(os.path.join(out_dir, f)))
    if not cands:
        raise RuntimeError(clip + ': no wav produced')
    raw = os.path.join(ROOT, RAW_DIR)
    os.makedirs(raw, exist_ok=True)
    shutil.copyfile(os.path.join(out_dir, cands[-1]), os.path.join(raw, clip + '_sfx.wav'))
    mp4 = cands[-1].replace('_sfx.wav', '_.mp4')
    if os.path.exists(os.path.join(out_dir, mp4)):
        shutil.copyfile(os.path.join(out_dir, mp4), os.path.join(raw, clip + '_preview.mp4'))
    json.dump({'clip': clip, 'prompt': PROMPTS[clip], 'negative': NEG, 'seed': SEED, 'steps': STEPS, 'seconds': round(time.time() - t0, 1)},
              open(os.path.join(raw, clip + '.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    return time.time() - t0


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    clips = sys.argv[1:] or [l.strip() for l in open(os.path.join(os.path.dirname(__file__), 'clips.txt'), encoding='utf-8') if l.strip()]
    for c in clips:
        try:
            print('%s done in %.0fs' % (c, run(c)), flush=True)
        except Exception as e:
            print('FAIL', c, e, flush=True)
