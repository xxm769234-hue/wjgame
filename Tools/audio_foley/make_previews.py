"""Render the four polished battle clips and mux their authored SFX."""
from pathlib import Path
import re
import sys
import wave

import av
import numpy as np

from polish_battle_audio import OUTPUT, RECORD, ROOT, SR, read_pcm
from render_clip_video import find_clip, parse_sequence, render


PREVIEW = RECORD / '预览'


def sequence_time(sequence, frame):
    times = sequence['times']
    return times[frame] if times and frame < len(times) else frame / len(sequence['frames']) * sequence['duration']


def read_mono(path):
    sr, data = read_pcm(path)
    return sr, data.mean(axis=1) if data.ndim == 2 else data


def write_mix(path, samples):
    with wave.open(str(path), 'wb') as target:
        target.setnchannels(1)
        target.setsampwidth(2)
        target.setframerate(SR)
        target.writeframes(np.clip(np.rint(samples * 32768), -32768, 32767).astype('<i2').tobytes())


def smoothstep(value):
    value = np.clip(value, 0, 1)
    return value * value * (3 - 2 * value)


def mix_cues(clip):
    sequence = parse_sequence(find_clip(clip))
    mix = np.zeros(round(sequence['duration'] * SR))
    raw = Path(find_clip(clip)).read_text(encoding='utf-8')
    audio = raw.split('  audioCues:\n', 1)[1].split('\n  audioReferenceDuration:')[0]
    for block in audio.split('  - clip: ')[1:]:
        guid = re.search(r'guid: (\w+)', block).group(1)
        meta = next(path for path in OUTPUT.glob('*.wav.meta') if 'guid: ' + guid in path.read_text(encoding='utf-8'))
        sr, samples = read_mono(meta.with_suffix(''))
        start = sequence_time(sequence, int(re.search(r'startFrame: (\d+)', block).group(1)))
        end = sequence_time(sequence, int(re.search(r'endFrame: (\d+)', block).group(1)))
        volume = float(re.search(r'volume: ([\d.]+)', block).group(1))
        preserve_pitch = 'preservePitch: 1' in block
        pitch = 1 if preserve_pitch else len(samples) / sr / (end - start)
        duration = min(end - start, len(samples) / sr / pitch)
        first = round(start * SR)
        count = min(round(duration * SR), len(mix) - first)
        times = np.arange(count) / SR
        envelope = smoothstep(times / min(.025, duration * .2)) * smoothstep((duration - times) / min(.14, duration * .3))
        mix[first:first + count] += np.interp(times * sr * pitch, np.arange(len(samples)), samples) * envelope * volume
    return mix


def mux(video_path, audio_path, out_path):
    source = av.open(str(video_path))
    audio = av.open(str(audio_path))
    output = av.open(str(out_path), 'w')
    video_in = next(stream for stream in source.streams if stream.type == 'video')
    video_out = output.add_stream_from_template(video_in)
    audio_in = next(stream for stream in audio.streams if stream.type == 'audio')
    audio_out = output.add_stream('aac', rate=SR)
    audio_out.layout = 'mono'
    for packet in source.demux(video_in):
        if packet.dts is None:
            continue
        packet.stream = video_out
        output.mux(packet)
    for frame in audio.decode(audio_in):
        frame.pts = None
        for packet in audio_out.encode(frame):
            output.mux(packet)
    for packet in audio_out.encode():
        output.mux(packet)
    output.close()
    audio.close()
    source.close()


def main():
    sys.stdout.reconfigure(encoding='utf-8')
    PREVIEW.mkdir(parents=True, exist_ok=True)
    for clip in ('Cangqi_NormalAttack_01', 'Priest_NormalAttack_01', 'Elite04_Normal', 'Swordsman_SkillAttack_01'):
        mix_path = PREVIEW / (clip + '.wav')
        write_mix(mix_path, mix_cues(clip))
        silent = PREVIEW / (clip + '_silent.mp4')
        final = PREVIEW / (clip + '.mp4')
        render(clip, str(silent), str(PREVIEW / (clip + '_sheet.png')))
        mux(silent, mix_path, final)
        silent.unlink()
        print(final.relative_to(ROOT).as_posix())


if __name__ == '__main__':
    main()
