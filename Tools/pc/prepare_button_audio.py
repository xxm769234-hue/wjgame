import argparse
import hashlib
import json
import sys
from pathlib import Path

import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfiltfilt

from balance_battle_audio import ROOT, db, level, loudness, true_peak


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    args = parser.parse_args()
    sys.path.insert(0, str(ROOT / "Temp/button-audio-tools"))
    import soundfile
    samples, rate = soundfile.read(args.source, always_2d=True)
    original_hash = hashlib.sha256(args.source.read_bytes()).hexdigest()
    mono = np.mean(samples, axis=1, keepdims=True)
    mono = sosfiltfilt(butter(2, 65, btype="highpass", fs=rate, output="sos"), mono, axis=0)
    window = max(1, round(rate * .005))
    energy = np.array([np.sqrt(np.mean(mono[start:start + window] ** 2)) for start in range(0, len(mono), window)])
    audible = np.flatnonzero(energy > energy.max() * .015)
    start = max(0, int(audible[0]) * window - round(rate * .004))
    end = min(len(mono), (int(audible[-1]) + 1) * window + round(rate * .018))
    result = mono[start:end].copy()
    fade_in, fade_out = round(rate * .003), round(rate * .025)
    result[:fade_in] *= (.5 - .5 * np.cos(np.linspace(0, np.pi, fade_in)))[:, None]
    result[-fade_out:] *= (.5 + .5 * np.cos(np.linspace(0, np.pi, fade_out)))[:, None]
    result = level(result, rate, -16)
    pcm = np.rint(result[:, 0] * 32767).astype(np.int16)
    destination = ROOT / "Assets/_Project/Resources/Audio/UI/ButtonClick.wav"
    wavfile.write(destination, rate, pcm)
    final = pcm.reshape(-1, 1).astype(np.float64) / 32768
    assert np.all(pcm[[0, -1]] == 0) and true_peak(final) < .73
    assert abs(loudness(final, rate) + 16) < .3
    report = {"passed": True, "sourceName": args.source.name, "sourceSha256": original_hash,
              "outputSha256": hashlib.sha256(destination.read_bytes()).hexdigest(), "sampleRate": rate,
              "channels": 1, "originalSeconds": len(samples) / rate, "seconds": len(final) / rate,
              "trimStartSeconds": start / rate, "lufs": loudness(final, rate), "truePeakDbtp": db(true_peak(final)),
              "bytes": destination.stat().st_size, "fadeInMs": 3, "fadeOutMs": 25,
              "musicDuckGain": .22, "worstCaseMusicAndClickPeak": true_peak(final) + .22}
    audit = ROOT / "outputs/button-audio-audit"
    audit.mkdir(parents=True, exist_ok=True)
    (audit / "audio-check.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    assert hashlib.sha256(args.source.read_bytes()).hexdigest() == original_hash
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
