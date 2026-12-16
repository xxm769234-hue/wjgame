"""Independent signal-quality and artifact checks for the battle audio release."""
import hashlib
import json
from pathlib import Path

import numpy as np

from balance_battle_audio import AUDIT, ROOT, SR, db, denoise, fade_edges, read_audio, true_peak


def main():
    report = json.loads((AUDIT / "audio-polish.json").read_text(encoding="utf-8"))
    checks = []
    for row in report["clips"]:
        source, output = ROOT / row["source"], ROOT / row["output"]
        assert hashlib.sha256(source.read_bytes()).hexdigest() == row["sourceSha256"]
        assert hashlib.sha256(output.read_bytes()).hexdigest() == row["sha256"]
        rate, samples = read_audio(output)
        assert rate == row["sampleRate"] and samples.shape == (row["samples"], row["channels"])
        assert np.all(samples[[0, -1]] == 0) and true_peak(samples) < .74
        checks.append("Hash, unchanged source, format, silent edges and peak: " + output.name)

    # A tone inside known quiet gaps verifies that denoising improves the
    # signal/noise ratio rather than simply lowering the whole waveform.
    rng = np.random.default_rng(20261203)
    t = np.arange(SR * 2) / SR
    signal = .2 * np.sin(2 * np.pi * 1200 * t)
    active = (t >= .4) & (t < 1.4)
    signal *= active
    noisy = signal + rng.normal(0, .003, len(t))
    stereo = np.stack((noisy, noisy * .7), axis=1)
    cleaned = denoise(stereo, SR)
    gap = (t > .05) & (t < .3)
    body = (t > .55) & (t < 1.25)
    noise_change = db(np.sqrt(np.mean(cleaned[gap, 0] ** 2) / np.mean(stereo[gap, 0] ** 2)))
    tone_change = db(np.sqrt(np.mean(cleaned[body, 0] ** 2) / np.mean(stereo[body, 0] ** 2)))
    # This deliberately mild filter must improve SNR without erasing sustained
    # magic tones. A 1 dB minimum separates real attenuation from roundoff.
    assert noise_change < -1 and abs(tone_change) < 1, (noise_change, tone_change)
    assert np.max(np.abs(cleaned[:, 1] - cleaned[:, 0] * .7)) < 1e-10
    checks.extend(("Known quiet gaps attenuated by more than 1 dB while tone stays within 1 dB", "Stereo channel ratio preserved by linked processing"))
    faded = fade_edges(cleaned, SR)
    assert faded.shape == stereo.shape and np.all(faded[[0, -1]] == 0)
    checks.append("Fade does not shift timing, samples or channel count")

    result = {"passed": True, "checks": checks, "syntheticNoiseChangeDb": noise_change,
              "syntheticToneChangeDb": tone_change, "clips": len(report["clips"])}
    (AUDIT / "audio-signal-check.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps({key: value for key, value in result.items() if key != "checks"}, indent=2))


if __name__ == "__main__":
    main()
