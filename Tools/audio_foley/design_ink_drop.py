import argparse
import hashlib
import json
from pathlib import Path

import numpy as np
from scipy import signal
from scipy.io import wavfile

from design_button_click import SAMPLE_RATE, envelope, filtered_noise, write_pcm


ROOT = Path(__file__).resolve().parents[2]
DURATION = 0.22


def make_ink_drop():
    generator = np.random.default_rng(2026120702)
    time = np.arange(round(SAMPLE_RATE * DURATION), dtype=np.float64) / SAMPLE_RATE
    contact = filtered_noise(generator, len(time), 450, 3900)
    contact *= envelope(time, 0.00065, 0.0048) * 0.32
    cushion = filtered_noise(generator, len(time), 150, 950)
    cushion *= envelope(time, 0.0018, 0.010) * 0.16

    liquid_time = np.maximum(time - 0.0018, 0.0)
    liquid_frequency = 1380.0 + 990.0 * (1.0 - np.exp(-liquid_time / 0.012))
    liquid_phase = 2.0 * np.pi * np.cumsum(liquid_frequency) / SAMPLE_RATE
    liquid = np.sin(liquid_phase + 0.16 * np.sin(liquid_phase * 1.47))
    liquid *= envelope(liquid_time, 0.0009, 0.0085) * 0.36
    liquid *= 0.85 + 0.15 * np.exp(-liquid_time / 0.006)

    spread_time = np.maximum(time - 0.007, 0.0)
    spread = filtered_noise(generator, len(time), 1150, 5800)
    spread *= envelope(spread_time, 0.003, 0.012) * 0.060
    fibers = filtered_noise(generator, len(time), 650, 3100)
    fiber_modulation = signal.sosfilt(signal.butter(2, 80, fs=SAMPLE_RATE, output="sos"),
                                    generator.standard_normal(len(time)))
    fiber_modulation /= max(np.max(np.abs(fiber_modulation)), 1e-12)
    fibers *= envelope(spread_time, 0.006, 0.025) * (1.0 + fiber_modulation * 0.24) * 0.020

    sound = contact + cushion + liquid + spread + fibers
    sound = signal.sosfilt(signal.butter(2, 180, btype="highpass", fs=SAMPLE_RATE, output="sos"), sound)
    sound = signal.sosfilt(signal.butter(3, 6200, fs=SAMPLE_RATE, output="sos"), sound)
    sound *= np.sin(np.minimum(time / 0.001, 1.0) * np.pi / 2.0) ** 2
    release = np.clip((time - 0.115) / 0.105, 0.0, 1.0)
    sound *= 0.5 + 0.5 * np.cos(np.pi * release)
    sound *= 10.0 ** (-8.0 / 20.0) / np.max(np.abs(sound))
    sound[0] = sound[-1] = 0.0
    return sound


def make_preview(sound):
    preview = np.zeros(round(6.0 * SAMPLE_RATE), dtype=np.float64)
    for start in [0.3, 1.4, 2.6, 2.94, 3.28, 4.4, 4.56, 4.72, 4.88, 5.04]:
        offset = round(start * SAMPLE_RATE)
        preview[offset:offset + len(sound)] += sound
    return preview


def inspect_audio(path):
    sample_rate, samples = wavfile.read(path)
    sound = samples.astype(np.float64) / 32768.0
    peak = float(np.max(np.abs(sound)))
    active = np.flatnonzero(np.abs(sound) >= peak * 10.0 ** (-45.0 / 20.0))
    true_peak = float(np.max(np.abs(signal.resample_poly(sound, 4, 1))))
    report = {
        "file": path.name,
        "sample_rate_hz": sample_rate,
        "channels": 1,
        "bit_depth": 16,
        "duration_ms": round(len(sound) * 1000 / sample_rate, 3),
        "peak_dbfs": round(20 * np.log10(peak), 3),
        "estimated_true_peak_dbtp_4x": round(20 * np.log10(true_peak), 3),
        "rms_dbfs": round(20 * np.log10(np.sqrt(np.mean(sound * sound))), 3),
        "onset_ms_at_minus45db": round(int(active[0]) * 1000 / sample_rate, 3),
        "last_active_ms_at_minus45db": round(int(active[-1]) * 1000 / sample_rate, 3),
        "dc_offset": float(np.mean(sound)),
        "zero_boundaries": bool(samples[0] == 0 and samples[-1] == 0),
        "clipped_samples": int(np.count_nonzero(np.abs(sound) >= 0.999)),
        "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
    }
    assert sample_rate == SAMPLE_RATE and samples.ndim == 1 and samples.dtype == np.int16
    assert report["zero_boundaries"] and report["clipped_samples"] == 0
    assert report["estimated_true_peak_dbtp_4x"] < -6
    assert abs(report["dc_offset"]) < 0.0001
    return report


def main():
    parser = argparse.ArgumentParser(description="Design a damped ink drop landing on absorbent paper.")
    parser.add_argument("--output", type=Path, default=ROOT / "outputs/ui-ink-drop-20261207")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    sound = make_ink_drop()
    single = args.output / "ButtonClick_InkDrop.wav"
    preview = args.output / "ButtonClick_InkDrop_Preview.wav"
    write_pcm(single, sound)
    write_pcm(preview, make_preview(sound))
    reports = [inspect_audio(path) for path in [single, preview]]
    assert reports[0]["duration_ms"] == DURATION * 1000
    assert reports[0]["onset_ms_at_minus45db"] < 3
    (args.output / "audio-report.json").write_text(json.dumps(reports, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(reports, indent=2))


if __name__ == "__main__":
    main()
