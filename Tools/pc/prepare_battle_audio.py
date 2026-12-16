import hashlib
import json
import re
import uuid
from pathlib import Path

import numpy as np
from scipy.io import wavfile
from scipy.ndimage import gaussian_filter
from scipy.signal import butter, istft, sosfiltfilt, stft

from audit_battle_assets import guid_index
from prepare_windows_release import ROOT


def clean(samples, rate):
    filtered = samples * .8 + .2 * sosfiltfilt(butter(2, 35, btype="highpass", fs=rate, output="sos"), samples, axis=0)
    channels = []
    for channel in filtered.T:
        _, _, spectrum = stft(channel, fs=rate, nperseg=1024, noverlap=768)
        power = np.abs(spectrum) ** 2
        floor = np.percentile(power, 15, axis=1, keepdims=True)
        gain = np.sqrt(np.maximum(.49, 1 - .35 * floor / np.maximum(power, 1e-12)))
        gain = gaussian_filter(gain, sigma=(1, 1))
        _, restored = istft(spectrum * gain, fs=rate, nperseg=1024, noverlap=768)
        channels.append(restored[:len(channel)])
    result = np.stack(channels, axis=1)
    result *= min(1, .98 / max(.98, float(np.abs(result).max())))
    return result


def main():
    index = guid_index()
    root = ROOT / "Assets/_Project/Resources/BattleAnimations"
    assets = sorted(asset for folder in ("Characters", "Enemies") for asset in (root / folder).rglob("*.asset"))
    references = {}
    for asset in assets:
        source = asset.read_text(encoding="utf-8-sig")
        for guid in re.findall(r"clip: \{fileID: 8300000, guid: ([0-9a-f]+)", source):
            path = index[guid]
            if "Polished20261203" not in str(path):
                references[guid] = path
    if not references:
        raise SystemExit("No unpolished audio references found; existing outputs and audit report were preserved.")
    destination = root / "Audio/Polished20261203"
    destination.mkdir(parents=True, exist_ok=True)
    records = []
    replacements = {}
    for guid, path in sorted(references.items()):
        rate, pcm = wavfile.read(path)
        samples = pcm.astype(np.float64)
        if np.issubdtype(pcm.dtype, np.integer):
            samples /= float(np.iinfo(pcm.dtype).max) + 1
        if samples.ndim == 1:
            samples = samples[:, None]
        polished = clean(samples, rate)
        output = destination / (path.stem + "_" + guid[:8] + ".wav")
        wavfile.write(output, rate, np.round(np.clip(polished, -1, 1) * 32767).astype(np.int16))
        new_guid = uuid.uuid5(uuid.NAMESPACE_URL, "bookdream-audio-polish-20261203/" + guid).hex
        metadata = Path(str(path) + ".meta").read_text(encoding="utf-8-sig")
        Path(str(output) + ".meta").write_text(metadata.replace("guid: " + guid, "guid: " + new_guid), encoding="utf-8")
        replacements[guid] = new_guid
        correlation = float(np.corrcoef(samples.ravel(), polished.ravel())[0, 1])
        if correlation < .94 or len(samples) != len(polished):
            raise RuntimeError("Audio preservation check failed: " + str(path))
        records.append({"source": path.relative_to(ROOT).as_posix(), "output": output.relative_to(ROOT).as_posix(),
                        "sampleRate": rate, "samples": len(samples), "channels": samples.shape[1], "correlation": correlation,
                        "rmsRatio": float(np.sqrt(np.mean(polished ** 2) / max(1e-15, np.mean(samples ** 2)))),
                        "sha256": hashlib.sha256(output.read_bytes()).hexdigest()})
    patch = ["*** Begin Patch"]
    for asset in assets:
        source = asset.read_text(encoding="utf-8-sig")
        changes = []
        for line in source.splitlines():
            if "clip: {fileID: 8300000" not in line:
                continue
            updated = line
            for previous, current in replacements.items():
                updated = updated.replace(previous, current)
            if updated != line:
                changes.extend(["@@", "-" + line, "+" + updated])
        if changes:
            patch.extend(["*** Update File: " + asset.relative_to(ROOT).as_posix(), *changes])
    patch.append("*** End Patch")
    audit = ROOT / "outputs/battle-polish-audit"
    audit.mkdir(parents=True, exist_ok=True)
    (audit / "audio-references.patch").write_text("\n".join(patch), encoding="utf-8")
    (audit / "audio-polish.json").write_text(json.dumps({"passed": True, "clips": records}, indent=2), encoding="utf-8")
    print(json.dumps({"clips": len(records), "minimumCorrelation": min(record["correlation"] for record in records)}, indent=2))


if __name__ == "__main__":
    main()
