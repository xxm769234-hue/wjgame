import argparse
import hashlib
import json
from pathlib import Path

import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, resample_poly, sosfiltfilt, lfilter

from balance_battle_audio import ROOT, db, loudness, read_audio, true_peak


def match_level(samples, rate, target, softer=False):
    result = samples * 10 ** ((target - loudness(samples, rate)) / 20)
    knee = 10 ** ((-11 if softer else -8) / 20)
    ceiling = 10 ** ((-8 if softer else -5) / 20)
    passes = 0
    while true_peak(result) > 10 ** ((-7 if softer else -3.5) / 20) and passes < 24:
        magnitude = np.abs(result)
        excess = np.maximum(0, magnitude - knee)
        result = np.sign(result) * np.where(magnitude <= knee, magnitude,
            knee + (ceiling - knee) * np.tanh(excess / (ceiling - knee)))
        result *= 10 ** ((target - loudness(result, rate)) / 20)
        passes += 1
    return result, passes


def soften(samples, rate):
    # Broad dip around the liquid chirp; retain the lower, papery body.
    frequency, gain_db, quality = 2400.0, -6.0, .8
    amplitude = 10 ** (gain_db / 40)
    omega = 2 * np.pi * frequency / rate
    alpha = np.sin(omega) / (2 * quality)
    b = np.array([1 + alpha * amplitude, -2 * np.cos(omega), 1 - alpha * amplitude])
    a = np.array([1 + alpha / amplitude, -2 * np.cos(omega), 1 - alpha / amplitude])
    result = lfilter(b / a[0], a / a[0], samples, axis=0)
    return sosfiltfilt(butter(3, 4000, fs=rate, output='sos'), result, axis=0)


def spectrum(samples, rate):
    power = np.abs(np.fft.rfft(samples[:, 0])) ** 2
    frequency = np.fft.rfftfreq(len(samples), 1 / rate)
    total = np.sum(power)
    high = np.sum(power[(frequency >= 2000) & (frequency <= 8000)])
    return {'centroidHz': float(np.sum(frequency * power) / total),
            'harshBandRatioDb': float(10 * np.log10(high / total)),
            'maxSampleStep': float(np.max(np.abs(np.diff(samples[:, 0]))))}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('source', type=Path)
    parser.add_argument('--panel-gain-db', type=float, default=-3.0)
    parser.add_argument('--soften', action='store_true')
    parser.add_argument('--before', type=Path)
    args = parser.parse_args()
    original = ROOT / 'Assets/_Project/Resources/Audio/UI/ButtonClick.wav'
    source_hash = hashlib.sha256(args.source.read_bytes()).hexdigest()
    original_hash = hashlib.sha256(original.read_bytes()).hexdigest()
    original_rate, reference = read_audio(original)
    rate, supplied = read_audio(args.source)
    samples = supplied.mean(axis=1, keepdims=True)
    samples = sosfiltfilt(butter(2, 45, btype='highpass', fs=rate, output='sos'), samples, axis=0)
    if args.soften:
        samples = soften(samples, rate)
    fade_in_ms, fade_out_ms = (5, 18) if args.soften else (2, 12)
    attack, release = round(rate * fade_in_ms / 1000), round(rate * fade_out_ms / 1000)
    samples[:attack] *= (.5 - .5 * np.cos(np.linspace(0, np.pi, attack)))[:, None]
    samples[-release:] *= (.5 + .5 * np.cos(np.linspace(0, np.pi, release)))[:, None]
    target = loudness(reference, original_rate)
    matched, passes = match_level(samples, rate, target + (args.panel_gain_db if args.soften else 0), args.soften)
    if not -12 <= args.panel_gain_db <= 0:
        raise ValueError('Panel gain must be between -12 and 0 dB')
    if not args.soften:
        matched *= 10 ** (args.panel_gain_db / 20)
    pcm = np.rint(matched[:, 0] * 32767).astype(np.int16)
    destination = ROOT / 'Assets/_Project/Resources/Audio/UI/ButtonClickPanel.wav'
    before = args.before or destination
    previous_rate, previous = read_audio(before)
    previous_hash = hashlib.sha256(before.read_bytes()).hexdigest()
    wavfile.write(destination, rate, pcm)
    final = pcm.astype(np.float64).reshape(-1, 1) / 32768
    difference = loudness(final, rate) - target
    assert abs(difference - args.panel_gain_db) < .2
    assert true_peak(final) < 10 ** (-3.4 / 20)
    if args.soften:
        assert true_peak(final) < 10 ** (-6.9 / 20)
    assert pcm[0] == pcm[-1] == 0 and np.max(np.abs(final)) < .99
    output = ROOT / 'outputs/panel-button-audio'
    output.mkdir(parents=True, exist_ok=True)
    reference_resampled = resample_poly(reference[:, 0], rate, original_rate)
    preview = np.zeros(round(5.5 * rate))
    for start, sound in ((.25, reference_resampled), (1.5, final[:, 0]), (2.75, reference_resampled), (4, final[:, 0])):
        offset = round(start * rate)
        preview[offset:offset + len(sound)] += sound
    wavfile.write(output / 'navigation-panel-comparison.wav', rate, np.rint(preview * 32767).astype(np.int16))
    if args.soften:
        comparison = np.zeros(round(4 * rate))
        old = resample_poly(previous[:, 0], rate, previous_rate)
        for start, sound in ((.25, old), (1.25, final[:, 0]), (2.25, old), (3.25, final[:, 0])):
            offset = round(start * rate)
            comparison[offset:offset + len(sound)] += sound
        wavfile.write(output / 'panel-before-after.wav', rate, np.rint(comparison * 32767).astype(np.int16))
    report = {
        'passed': True, 'source': str(args.source), 'sourceSha256': source_hash,
        'referenceSha256': original_hash, 'outputSha256': hashlib.sha256(destination.read_bytes()).hexdigest(),
        'sampleRate': rate, 'seconds': len(final) / rate, 'channels': 1,
        'referenceLufs': target, 'suppliedLufs': loudness(supplied, rate), 'panelLufs': loudness(final, rate),
        'differenceLu': difference, 'panelGainDb': args.panel_gain_db, 'referenceTruePeakDbtp': db(true_peak(reference)),
        'panelTruePeakDbtp': db(true_peak(final)), 'softKneePasses': passes,
        'fadeInMs': fade_in_ms, 'fadeOutMs': fade_out_ms, 'clippedSamples': int(np.count_nonzero(np.abs(final) >= .999)),
        'softened': args.soften, 'beforeSha256': previous_hash,
        'beforeSpectrum': spectrum(previous, previous_rate), 'afterSpectrum': spectrum(final, rate),
        'equalization': {'bellHz': 2400, 'bellGainDb': -6, 'bellQ': .8, 'lowpassHz': 4000} if args.soften else None,
        'meter': 'BS.1770 integrated loudness; clips shorter than 400ms zero-padded to the measurement window',
        'previewOrder': ['navigation', 'panel', 'navigation', 'panel'],
    }
    assert hashlib.sha256(original.read_bytes()).hexdigest() == original_hash
    assert hashlib.sha256(args.source.read_bytes()).hexdigest() == source_hash
    (output / 'audio-match.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps(report, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
