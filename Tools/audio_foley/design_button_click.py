import argparse
import hashlib
import json
from pathlib import Path

import numpy as np
from scipy import signal
from scipy.io import wavfile


ROOT = Path(__file__).resolve().parents[2]
SAMPLE_RATE = 48000


def envelope(time, attack, decay):
    return (1.0 - np.exp(-time / attack)) ** 2 * np.exp(-time / decay)


def filtered_noise(generator, length, lower, upper):
    coefficients = signal.butter(2, [lower, upper], btype="bandpass", fs=SAMPLE_RATE, output="sos")
    noise = signal.sosfilt(coefficients, generator.standard_normal(length))
    return noise / np.sqrt(np.mean(noise * noise))


def make_click():
    time = np.arange(round(SAMPLE_RATE * 0.16), dtype=np.float64) / SAMPLE_RATE
    generator = np.random.default_rng(20261207)
    body = np.zeros_like(time)
    for frequency, amplitude, decay in [(610, 0.53, 0.019), (1015, 0.24, 0.013), (1730, 0.10, 0.009)]:
        phase = 2.0 * np.pi * (frequency * time + 30.0 * 0.008 * (1.0 - np.exp(-time / 0.008)))
        body += amplitude * np.sin(phase) * envelope(time, 0.0007, decay)
    paper = filtered_noise(generator, len(time), 850, 5100) * envelope(time, 0.0006, 0.0075) * 0.16
    felt = filtered_noise(generator, len(time), 220, 1450) * envelope(time, 0.001, 0.014) * 0.055
    shimmer = (np.sin(2.0 * np.pi * 1568 * time) + 0.23 * np.sin(2.0 * np.pi * 2352 * time))
    shimmer *= envelope(time, 0.0025, 0.024) * 0.038
    sound = body + paper + felt + shimmer
    sound = signal.sosfilt(signal.butter(2, 120, btype="highpass", fs=SAMPLE_RATE, output="sos"), sound)
    sound = signal.sosfilt(signal.butter(3, 6000, fs=SAMPLE_RATE, output="sos"), sound)
    sound *= np.minimum(1.0, time / 0.0012) ** 2
    release = np.clip((time - 0.115) / 0.045, 0.0, 1.0)
    sound *= 0.5 + 0.5 * np.cos(np.pi * release)
    sound *= 10.0 ** (-8.0 / 20.0) / np.max(np.abs(sound))
    sound[0] = sound[-1] = 0.0
    return sound


def write_pcm(path, sound):
    wavfile.write(path, SAMPLE_RATE, np.rint(sound * 32767).astype(np.int16))


def inspect_audio(path):
    sample_rate, samples = wavfile.read(path)
    sound = samples.astype(np.float64) / 32768.0
    peak = float(np.max(np.abs(sound)))
    threshold = peak * 10.0 ** (-45.0 / 20.0)
    audible = np.flatnonzero(np.abs(sound) >= threshold)
    oversampled = signal.resample_poly(sound, 4, 1)
    report = {
        "file": path.name,
        "duration_ms": round(len(sound) * 1000.0 / sample_rate, 3),
        "sample_rate_hz": sample_rate,
        "channels": 1,
        "bit_depth": 16,
        "peak_dbfs": round(20.0 * np.log10(peak), 3),
        "estimated_true_peak_dbtp_4x": round(20.0 * np.log10(np.max(np.abs(oversampled))), 3),
        "rms_dbfs": round(20.0 * np.log10(np.sqrt(np.mean(sound * sound))), 3),
        "onset_ms_at_minus45db": round(int(audible[0]) * 1000.0 / sample_rate, 3),
        "last_active_ms_at_minus45db": round(int(audible[-1]) * 1000.0 / sample_rate, 3),
        "dc_offset": float(np.mean(sound)),
        "starts_and_ends_at_zero": bool(samples[0] == 0 and samples[-1] == 0),
        "clipped_samples": int(np.count_nonzero(np.abs(sound) >= 0.999)),
        "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
    }
    assert samples.ndim == 1 and samples.dtype == np.int16
    assert report["duration_ms"] == 160.0
    assert report["onset_ms_at_minus45db"] < 3.0
    assert report["estimated_true_peak_dbtp_4x"] < -6.0
    assert report["starts_and_ends_at_zero"] and report["clipped_samples"] == 0
    assert abs(report["dc_offset"]) < 0.0001
    return report


def make_preview(sound):
    preview = np.zeros(round(5.6 * SAMPLE_RATE), dtype=np.float64)
    for start in [0.25, 1.25, 2.35, 2.55, 2.75, 3.85, 3.97, 4.09, 4.21, 4.33]:
        offset = round(start * SAMPLE_RATE)
        preview[offset:offset + len(sound)] += sound
    assert np.max(np.abs(preview)) < 0.5
    return preview


def main():
    parser = argparse.ArgumentParser(description="Synthesize a short paper-and-wood UI click audition.")
    parser.add_argument("--output", type=Path, default=ROOT / "outputs/ui-button-click-20261207")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    click = make_click()
    path = args.output / "ButtonClick_PaperTap.wav"
    write_pcm(path, click)
    write_pcm(args.output / "ButtonClick_PaperTap_Preview.wav", make_preview(click))
    report = inspect_audio(path)
    (args.output / "audio-report.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
