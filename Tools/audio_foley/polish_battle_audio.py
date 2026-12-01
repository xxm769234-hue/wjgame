"""Align the latest missile and repeated sword waves, then soften battle SFX edges.

Original audio and the four original cue blocks are kept outside Assets. Running
again uses those originals, so fades never accumulate. No release package is read
or modified. Audio envelopes preserve sample counts and animation timing.
"""
import hashlib
import json
import math
from pathlib import Path
import re
import shutil
import sys
import wave

import av
import numpy as np
from scipy.signal import resample_poly

from import_sfx import META, read_wav, write_wav
from render_clip_video import find_clip, parse_sequence

ROOT = Path(__file__).resolve().parents[2]
RECORD = ROOT / 'Docs/音效/衔接调整'
BACKUP = RECORD / 'originals'
OUTPUT = ROOT / 'Assets/_Project/Art/AnimationLibrary/BattleSfxUser'
SR = 48000


def original(path):
    relative = path.resolve().relative_to(ROOT)
    backup = BACKUP / relative
    backup.parent.mkdir(parents=True, exist_ok=True)
    if not backup.exists():
        shutil.copy2(path, backup)
    return backup


def mono(path):
    sr, samples = read_wav(str(path))
    if sr != SR:
        divisor = math.gcd(sr, SR)
        samples = resample_poly(samples, SR // divisor, sr // divisor)
    return samples


def read_pcm(path):
    """Keep the channels of existing battle assets while applying one envelope."""
    with wave.open(str(path)) as source:
        if source.getsampwidth() != 2:
            raise ValueError('Expected 16-bit battle asset: ' + str(path))
        return source.getframerate(), np.frombuffer(source.readframes(source.getnframes()), '<i2').astype(np.float64).reshape(-1, source.getnchannels()) / 32768.0


def write_pcm(path, sr, samples):
    samples = samples.reshape(len(samples), -1)
    with wave.open(str(path), 'wb') as target:
        target.setnchannels(samples.shape[1])
        target.setsampwidth(2)
        target.setframerate(sr)
        target.writeframes(np.clip(np.rint(samples * 32768), -32768, 32767).astype('<i2').tobytes())


def stretch(samples, seconds):
    """Pitch-preserving tempo change; tiny excess is trimmed at a zeroed join."""
    count = max(1, round(seconds * SR))
    ratio = len(samples) / count
    graph = av.filter.Graph()
    source = graph.add_abuffer(sample_rate=SR, format='fltp', layout='mono', time_base='1/48000')
    last = source
    while ratio < .5 or ratio > 2:
        step = .5 if ratio < .5 else 2
        node = graph.add('atempo', str(step))
        last.link_to(node)
        last = node
        ratio /= step
    node = graph.add('atempo', str(ratio))
    last.link_to(node)
    sink = graph.add('abuffersink')
    node.link_to(sink)
    graph.configure()
    chunks = []
    for start in range(0, len(samples), 4096):
        frame = av.AudioFrame.from_ndarray(samples[None, start:start + 4096].astype(np.float32), format='fltp', layout='mono')
        frame.sample_rate = SR
        frame.pts = start
        source.push(frame)
        while True:
            try:
                chunks.append(sink.pull().to_ndarray().reshape(-1))
            except av.error.BlockingIOError:
                break
    source.push(None)
    while True:
        try:
            chunks.append(sink.pull().to_ndarray().reshape(-1))
        except (av.error.EOFError, av.error.BlockingIOError):
            break
    result = np.concatenate(chunks) if chunks else np.zeros(count)
    return np.pad(result, (0, max(0, count - len(result))))[:count]


def fade_edges(samples, sr=SR, fade_in=.03, fade_out=.18):
    samples = samples.copy()
    # Locate the sound itself; fading silent padding does not soften an onset.
    window = max(1, round(sr * .005))
    energy = np.array([np.sqrt(np.mean(samples[i:i + window] ** 2)) for i in range(0, len(samples), window)])
    audible = np.flatnonzero(energy > max(1e-5, float(energy.max()) * .008))
    if not len(audible):
        return samples
    start = max(0, int(audible[0]) * window - window)
    end = min(len(samples), (int(audible[-1]) + 2) * window)
    span = end - start
    fi = min(round(fade_in * sr), span // 5)
    fo = min(round(fade_out * sr), span // 3)
    if fi > 1:
        envelope = .5 - .5 * np.cos(np.linspace(0, np.pi, fi))
        samples[start:start + fi] *= envelope[:, None] if samples.ndim == 2 else envelope
    if fo > 1:
        envelope = .5 + .5 * np.cos(np.linspace(0, np.pi, fo))
        samples[end - fo:end] *= envelope[:, None] if samples.ndim == 2 else envelope
    samples[:start] = 0
    samples[end:] = 0
    samples[0] = samples[-1] = 0
    return samples


def audio_guid(path):
    meta = Path(str(path) + '.meta')
    if not meta.exists():
        guid = hashlib.md5(('shuyu-battle-polish/' + path.stem).encode()).hexdigest()
        meta.write_text(META.format(guid=guid), encoding='utf-8')
    return re.search(r'guid: (\w+)', meta.read_text(encoding='utf-8')).group(1)


def time_at(seq, frame):
    n = len(seq['frames'])
    return seq['times'][frame] if seq['times'] and frame < n else frame / n * seq['duration']


def closest_frame(seq, time):
    return min(range(len(seq['frames']) + 1), key=lambda f: abs(time_at(seq, f) - time))


def bind(name, cues):
    path = Path(find_clip(name))
    original(path)
    raw = path.read_bytes()
    text = raw.decode('utf-8-sig').replace('\r\n', '\n')
    block = '  audioCues:\n'
    for guid, first, last, preserve in cues:
        block += (f'  - clip: {{fileID: 8300000, guid: {guid}, type: 3}}\n'
                  f'    startFrame: {first}\n    endFrame: {last}\n    volume: 0.8\n'
                  f'    preservePitch: {int(preserve)}\n')
    text, changed = re.subn(r'^  audioCues:(?: \[\])?\n(?:  - clip:.*\n(?:    .*\n)*)*', lambda _: block, text, count=1, flags=re.M)
    assert changed == 1, name
    text = re.sub(r'^  audioCuesIncludeImpacts: \d+', '  audioCuesIncludeImpacts: 1', text, flags=re.M)
    text = re.sub(r'^  audioReferenceDuration: [\d.e-]+', '  audioReferenceDuration: 0', text, flags=re.M)
    path.write_bytes(text.replace('\n', '\r\n').encode('utf-8') if b'\r\n' in raw else text.encode('utf-8'))


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    RECORD.mkdir(parents=True, exist_ok=True)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    missile_source = BACKUP / 'MagicMissile_Source.wav'
    if not missile_source.exists():
        mapping = json.loads((ROOT / 'Tools/audio_foley/user_sfx_map.json').read_text(encoding='utf-8-sig'))
        source = next(Path(path) for path, clip in mapping.items() if clip == 'Elite04_Normal')
        missile_source.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, missile_source)
    missile = mono(missile_source)
    generated, records = {}, []
    for name in ('Cangqi_NormalAttack_01', 'Priest_NormalAttack_01', 'Elite04_Normal'):
        seq = parse_sequence(find_clip(name))
        launch = time_at(seq, int(seq['effects'][0]['launch']))
        impact = time_at(seq, seq['impacts'][0])
        out = np.zeros(round(seq['duration'] * SR))
        # First burst is the launch; the second burst at .30 s is the impact.
        flight = stretch(missile[round(.09 * SR):round(.30 * SR)], impact - launch)
        flight = fade_edges(flight, fade_in=.03, fade_out=.012)
        hit = missile[round(.30 * SR):round(.90 * SR)]
        remaining = min(.60, seq['duration'] - impact - .015)
        # Preserve the 60 ms impact transient and shorten only its decay.
        transient = round(.06 * SR)
        hit = np.concatenate([hit[:transient], stretch(hit[transient:], remaining - .06)])
        hit[:round(.008 * SR)] *= np.linspace(0, 1, round(.008 * SR))
        for sound, start in ((flight, launch), (hit, impact)):
            first = round(start * SR)
            count = min(len(sound), len(out) - first)
            out[first:first + count] += sound[:count]
        rms = np.sqrt(np.mean(out[out != 0] ** 2))
        out *= min(1.8, .16 / max(1e-6, rms))
        out = np.clip(out, -.88, .88)
        path = OUTPUT / (name + '.wav')
        if path.exists(): original(path)
        generated[path] = (SR, out)
        write_wav(str(path), SR, out)
        bind(name, [(audio_guid(path), 0, len(seq['frames']), False)])
        records.append(dict(sequence=name, source='MagicMissile_Source.wav', launchSeconds=launch, impactSeconds=impact))

    # The existing track has one wave followed by silence: reuse its full audible
    # .70–1.50 s event for all three attacks, preserving identical timbre/pitch.
    sword_name = 'Swordsman_SkillAttack_01'
    sword_original = original(ROOT / 'Assets/_Project/Art/AnimationLibrary/BattleSfxFoley/Swordsman_SkillAttack_01.wav')
    wave = mono(sword_original)[round(.70 * SR):round(1.50 * SR)]
    path = OUTPUT / 'Swordsman_Wave.wav'
    generated[path] = (SR, wave)
    write_wav(str(path), SR, wave)
    guid = audio_guid(path)
    seq = parse_sequence(find_clip(sword_name))
    cues = []
    for impact_frame in seq['impacts']:
        hit = time_at(seq, impact_frame)
        first = closest_frame(seq, hit - .15)
        last = closest_frame(seq, time_at(seq, first) + len(wave) / SR)
        cues.append((guid, first, last, True))
    bind(sword_name, cues)
    records.append(dict(sequence=sword_name, source='Swordsman_SkillAttack_01.wav [0.70, 1.50]',
                        cueFrames=[[c[1], c[2]] for c in cues], impactSeconds=[time_at(seq, f) for f in seq['impacts']]))

    # Include contact, windup and sustained feedback as well as authored tracks.
    paths = {}
    for meta in (ROOT / 'Assets').rglob('*.wav.meta'):
        paths[re.search(r'guid: (\w+)', meta.read_text(encoding='utf-8')).group(1)] = meta.with_suffix('')
    referenced, loops = set(), set()
    for asset in (ROOT / 'Assets/_Project/Resources/BattleAnimations').rglob('*.asset'):
        text = asset.read_text(encoding='utf-8-sig')
        text = re.sub(r'^  environmentMusic:.*$', '', text, flags=re.M)
        referenced.update(re.findall(r'fileID: 8300000, guid: (\w+)', text))
        loops.update(re.findall(r'sustainSound: \{fileID: 8300000, guid: (\w+)', text))
    report = []
    for guid in sorted(referenced):
        if guid not in paths:
            raise RuntimeError('Missing WAV for battle audio: ' + guid)
        path = paths[guid]
        sr, source = generated[path] if path in generated else read_pcm(original(path))
        result = fade_edges(source, sr, .005 if guid in loops else .03, .005 if guid in loops else .18)
        write_pcm(path, sr, result)
        report.append(dict(path=path.relative_to(ROOT).as_posix(), samples=len(result), sampleRate=sr,
                           channels=1 if result.ndim == 1 else result.shape[1], loop=guid in loops,
                           first=float(np.max(np.abs(result[0]))), last=float(np.max(np.abs(result[-1]))),
                           peak=float(np.max(np.abs(result))), sha256=hashlib.sha256(path.read_bytes()).hexdigest()))
    (RECORD / 'audio-validation.json').write_text(json.dumps(dict(mappings=records, sounds=report), ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps(dict(mappings=records, softenedClips=len(report)), ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
