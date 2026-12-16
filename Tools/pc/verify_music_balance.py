import argparse
import hashlib
import json
import warnings
from pathlib import Path

import numpy as np
from scipy.io import wavfile

from balance_battle_audio import ROOT, db, loudness, true_peak


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    music = ROOT / "Assets/_Project/Resources/Audio/BackgroundMusic"
    click_rate, click_pcm = wavfile.read(ROOT / "Assets/_Project/Resources/Audio/UI/ButtonClick.wav")
    click = click_pcm.astype(np.float64).reshape(-1, 1) / 32768
    records = []
    for path in sorted(music.glob("*.wav")):
        if path.stem in {"Login", "Home", "Preparation", "Simulation"}:
            continue
        with warnings.catch_warnings():
            warnings.simplefilter("ignore", wavfile.WavFileWarning)
            rate, pcm = wavfile.read(path)
        samples = pcm.astype(np.float64) / 32768
        if samples.ndim == 1:
            samples = samples[:, None]
        gain = .40 if path.stem == "Battle" else .63
        original = loudness(samples, rate)
        effective = original + db(gain)
        button_level = effective + db(.62)
        peak_bound = true_peak(click) + true_peak(samples) * gain * .62
        assert -21.3 < effective < -20.5, (path.name, effective)
        assert -22.3 < effective + db(.90) < -21.3
        assert loudness(click, click_rate) - button_level > 8
        assert peak_bound < 1
        records.append({"asset": path.relative_to(ROOT).as_posix(), "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
                        "originalLufs": original, "musicGain": gain, "outputLufsAt100Percent": effective,
                        "duringAttacksLufs": effective + db(.90), "duringButtonLufs": button_level,
                        "musicAndButtonPeakBound": peak_bound})
    assert len(records) == 8
    report = {"passed": True, "musicTracks": records, "attackTargetLufs": -20,
              "buttonLufs": loudness(click, click_rate), "duckLayersMultiply": False,
              "scope": "Asset signal and runtime gain targets; excludes OS/device volume and user music preferences."}
    args.output.mkdir(parents=True, exist_ok=True)
    (args.output / "music-balance-check.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
    print(json.dumps({"passed": True, "musicTracks": len(records), "outputLufsRange": [min(item["outputLufsAt100Percent"] for item in records), max(item["outputLufsAt100Percent"] for item in records)]}))


if __name__ == "__main__":
    main()
