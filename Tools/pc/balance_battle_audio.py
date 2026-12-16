"""Rebuild battle SFX from originals, then calibrate complete attacks at 1x speed.

Dependencies: numpy, scipy, PyYAML, pyloudnorm==0.1.1. No processing is stacked
on generated WAVs. The original sample count, rate, channels and cue times stay
unchanged. BS.1770 gated loudness uses 400 ms blocks (zero padding short clips).
"""
import hashlib
import json
import math
import re
import shutil
import uuid
from pathlib import Path

import numpy as np
import pyloudnorm as pyln
import yaml
from scipy.io import wavfile
from scipy.ndimage import gaussian_filter, gaussian_filter1d
from scipy.signal import butter, istft, resample_poly, sosfiltfilt, stft

from audit_battle_assets import guid_index
from prepare_windows_release import ROOT

ANIMATIONS = ROOT / "Assets/_Project/Resources/BattleAnimations"
AUDIT = ROOT / "outputs/battle-polish-audit"
DESTINATION = ANIMATIONS / "Audio/Polished20261203"
TARGET = -20.0
SR = 48000


def read_audio(path):
    rate, data = wavfile.read(path)
    samples = data.astype(np.float64)
    if np.issubdtype(data.dtype, np.integer):
        samples /= float(np.iinfo(data.dtype).max) + 1
    return rate, samples.reshape(len(samples), -1)


def loudness(samples, rate):
    samples = np.pad(samples, ((0, max(0, math.ceil(rate * .4) - len(samples))), (0, 0)))
    return float(pyln.Meter(rate).integrated_loudness(samples))


def true_peak(samples):
    return float(np.max(np.abs(resample_poly(samples, 4, 1, axis=0))))


def db(value):
    return float(20 * np.log10(max(value, 1e-12)))


def denoise(samples, rate):
    # A conservative, stereo-linked spectral subtraction: at most 9 dB
    # attenuation in stationary noise bins, without gating attack transients.
    filtered = sosfiltfilt(butter(2, 40, btype="highpass", fs=rate, output="sos"), samples, axis=0)
    spectra = np.stack([stft(channel, fs=rate, nperseg=1024, noverlap=768)[2] for channel in filtered.T])
    power = np.mean(np.abs(spectra) ** 2, axis=0)
    noise = np.percentile(power, 10, axis=1, keepdims=True)
    gain = np.sqrt(np.maximum(10 ** (-9 / 10), 1 - 1.1 * noise / np.maximum(power, 1e-15)))
    gain = gaussian_filter(gain, sigma=(1.2, 1.5))
    result = np.stack([istft(spectrum * gain, fs=rate, nperseg=1024, noverlap=768)[1][:len(samples)]
                       for spectrum in spectra], axis=1)
    # Quiet gaps get a smooth expansion, never a discontinuous gate.
    envelope = np.sqrt(gaussian_filter1d(np.mean(result ** 2, axis=1), rate * .008))
    threshold = max(1e-6, float(envelope.max()) * .012)
    expansion = np.clip(envelope / threshold, .25, 1)
    result *= gaussian_filter1d(expansion, rate * .005)[:, None]
    return result


def fade_edges(samples, rate):
    result = samples.copy()
    window = max(1, round(rate * .005))
    levels = np.array([np.sqrt(np.mean(result[i:i + window] ** 2)) for i in range(0, len(result), window)])
    audible = np.flatnonzero(levels > max(1e-6, float(levels.max()) * .008))
    if not len(audible):
        return result
    start = max(0, int(audible[0]) * window - window)
    end = min(len(result), (int(audible[-1]) + 2) * window)
    span = end - start
    fade_in = min(round(rate * .025), span // 5)
    fade_out = min(round(rate * .16), span // 3)
    result[:start] = result[end:] = 0
    result[start:start + fade_in] *= (.5 - .5 * np.cos(np.linspace(0, np.pi, fade_in)))[:, None]
    result[end - fade_out:end] *= (.5 + .5 * np.cos(np.linspace(0, np.pi, fade_out)))[:, None]
    result[0] = result[-1] = 0
    return result


def level(samples, rate, target):
    result = samples * 10 ** ((target - loudness(samples, rate)) / 20)
    # A smooth saturation knee is used only for rare outlier peaks; there is
    # no hard clipping. Most clips require only a constant gain adjustment.
    knee = 10 ** (-5 / 20)
    ceiling = 10 ** (-3 / 20)
    for _ in range(6):
        magnitude = np.abs(result)
        excess = np.maximum(0, magnitude - knee)
        result = np.sign(result) * np.where(magnitude <= knee, magnitude,
                                            knee + (ceiling - knee) * np.tanh(excess / (ceiling - knee)))
        result *= 10 ** ((target - loudness(result, rate)) / 20)
        if true_peak(result) <= 10 ** (-2.8 / 20):
            break
    peak = true_peak(result)
    if peak > 10 ** (-2.8 / 20):
        result *= 10 ** (-2.8 / 20) / peak
    return result


def load_asset(path):
    source = path.read_text(encoding="utf-8-sig")
    source = re.sub(r"^(  impactFrames:) ([0-9a-f]+)$", r'\1 "\2"', source, flags=re.M)
    return yaml.load(re.sub(r"^%.*\n|^--- !u!.*\n", "", source, flags=re.M), Loader=yaml.CSafeLoader)["MonoBehaviour"]


def asset_guid(path):
    return re.search(r"^guid: (\w+)", Path(str(path) + ".meta").read_text(encoding="utf-8-sig"), re.M)[1]


def source_time(sequence, frame):
    count = len(sequence["frames"])
    duration = sequence.get("playbackDuration", 0) or count / sequence.get("frameRate", 24)
    if frame <= 0:
        return 0
    if frame >= count:
        return duration
    times = sequence.get("frameTimes")
    if times and len(times) == count:
        position = int(frame)
        return float(np.interp(frame, [position, position + 1], [times[position], times[position + 1] if position + 1 < count else duration]))
    return frame / count * duration


def smooth(value):
    value = np.clip(value, 0, 1)
    return value * value * (3 - 2 * value)


def impacts(sequence):
    value = sequence.get("impactFrames") or []
    if isinstance(value, str):
        return np.frombuffer(bytes.fromhex(value), dtype="<i4").tolist()
    return value


def render(sequence, profiles, clips, master=1):
    duration = source_time(sequence, len(sequence["frames"]))
    output = np.zeros((round((duration + .2) * SR), 2))
    cues = [cue for cue in (sequence.get("audioCues") or []) if cue.get("clip", {}).get("guid")]
    voices = []
    for cue in cues:
        guid = cue["clip"]["guid"]
        rate, samples = clips[guid]
        first, last = cue["startFrame"], min(len(sequence["frames"]), cue["endFrame"])
        start, end = source_time(sequence, first), source_time(sequence, last)
        span = end - start
        reference = sequence.get("audioReferenceDuration", 0)
        if not cue.get("preservePitch", False) and reference:
            span = (last - first) / len(sequence["frames"]) * reference
        pitch = 1 if cue.get("preservePitch", False) else len(samples) / rate / max(.001, span)
        voices.append((guid, start, end, cue.get("volume", .8), pitch, False))
    if not cues or not sequence.get("audioCuesIncludeImpacts", False):
        frames = impacts(sequence)
        sustain = set()
        for i in range(max(1, len(frames))):
            feedbacks = sequence.get("impactFeedback") or []
            profile = profiles.get(feedbacks[i].get("guid")) if i < len(feedbacks) else None
            profile = profile or profiles["default"]
            contact = source_time(sequence, frames[i] if i < len(frames) else len(sequence["frames"]) // 2)
            layers = [("contactSounds", contact, profile.get("contactGain", 1) * (.45 if cues else .78))]
            if not cues:
                layers += [("windupSounds", max(0, contact - profile.get("windupLead", .12)), .29), ("tailSounds", contact, .1375)]
            for key, start, gain in layers:
                choices = profile.get(key) or []
                if not choices:
                    continue
                guid = choices[i % len(choices)].get("guid")
                if not guid:
                    continue
                rate, samples = clips[guid]
                voices.append((guid, start, min(duration, start + len(samples) / rate), gain, 1, False))
            guid = (profile.get("sustainSound") or {}).get("guid")
            if not cues and guid and guid not in sustain:
                sustain.add(guid)
                end_frame = sequence.get("releaseFrame", 0)
                end = source_time(sequence, end_frame) if end_frame > (frames[i] if i < len(frames) else 0) else duration
                voices.append((guid, contact, end, .099, 1, True))
    max_gain = 0
    for guid, start, end, gain, pitch, looping in voices:
        rate, samples = clips[guid]
        if end <= start:
            continue
        max_gain = max(max_gain, gain * master)
        length = end - start if looping else min(end - start, len(samples) / rate / pitch)
        t = np.arange(round(length * SR)) / SR
        if not len(t):
            continue
        positions = t * rate * pitch
        if looping:
            positions %= len(samples)
        played = np.stack([np.interp(positions, np.arange(len(samples)), samples[:, ch]) for ch in range(samples.shape[1])], axis=1)
        if played.shape[1] == 1:
            played = np.repeat(played, 2, axis=1) / np.sqrt(2)  # Unity's centered 2D mono pan.
        envelope = smooth(t / max(.001, min(.035, length * .2))) * smooth((length - t) / max(.001, min(.18, length * .3)))
        offset = round(start * SR)
        count = min(len(t), len(output) - offset)
        output[offset:offset + count] += played[:count] * envelope[:count, None] * min(1, gain * master)
    return output, max_gain


def main():
    AUDIT.mkdir(exist_ok=True, parents=True)
    baseline = AUDIT / "audio-polish-before-balance.json"
    if not baseline.exists():
        shutil.copy2(AUDIT / "audio-polish.json", baseline)
    previous = json.loads(baseline.read_text(encoding="utf-8"))
    originals = {str((ROOT / row["output"]).resolve()): ROOT / row["source"] for row in previous["clips"]}
    source_manifest = AUDIT / "audio-balance-sources.json"
    if source_manifest.exists():
        originals.update({str((ROOT / row["output"]).resolve()): ROOT / row["source"]
                          for row in json.loads(source_manifest.read_text(encoding="utf-8"))})
    # Additional files remain recoverable on repeated runs.
    current = json.loads((AUDIT / "audio-polish.json").read_text(encoding="utf-8"))
    originals.update({str((ROOT / row["output"]).resolve()): ROOT / row["source"] for row in current["clips"]})
    index = guid_index()
    paths = sorted(path for folder in ("Characters", "Enemies", "Feedback") for path in (ANIMATIONS / folder).rglob("*.asset"))
    assets = {path: load_asset(path) for path in paths}
    sources, roles = {}, {}
    for path, data in assets.items():
        if path.parent.name == "Feedback":
            references = [(key, ref) for key in ("windupSounds", "contactSounds", "tailSounds") for ref in (data.get(key) or [])]
            references.append(("sustainSound", data.get("sustainSound") or {}))
        else:
            role = "attack" if data.get("action") in (2, 3) else "support"
            references = [(role, cue.get("clip") or {}) for cue in (data.get("audioCues") or [])]
        for role, reference in references:
            guid = reference.get("guid")
            if not guid:
                continue
            path = index[guid]
            sources[guid] = originals.get(str(path.resolve()), path)
            roles.setdefault(guid, set()).add(role)
    replacements, processed, before, records = {}, {}, {}, []
    provenance = []
    for path in sources.values():
        original_guid = asset_guid(path)
        provenance.append({"source": path.relative_to(ROOT).as_posix(),
                           "output": (DESTINATION / (path.stem + "_" + original_guid[:8] + ".wav")).relative_to(ROOT).as_posix()})
    source_manifest.write_text(json.dumps(provenance, indent=2), encoding="utf-8")
    for old_guid, path in sorted(sources.items()):
        rate, samples = read_audio(path)
        original_guid = asset_guid(path)
        output = DESTINATION / (path.stem + "_" + original_guid[:8] + ".wav")
        guid = uuid.uuid5(uuid.NAMESPACE_URL, "bookdream-audio-polish-20261203/" + original_guid).hex
        cleaned = denoise(samples, rate)
        faded = fade_edges(cleaned, rate)
        # Reactions/buffs keep their authored hierarchy. All attack sources,
        # including generic contacts, share one loudness reference.
        category = roles[old_guid]
        # The authored cue is normally mixed at 0.8 and may share one contact
        # layer. Leave enough headroom for that runtime gain while keeping the
        # complete attack at the common -20 LUFS reference below.
        target = -16 if category & {"attack", "contactSounds"} else min(-22, loudness(faded, rate))
        balanced = level(faded, rate, target)
        pcm = np.rint(np.clip(balanced, -1, 1) * 32767).astype(np.int16)
        wavfile.write(output, rate, pcm)
        metadata = Path(str(path) + ".meta").read_text(encoding="utf-8-sig")
        Path(str(output) + ".meta").write_text(metadata.replace("guid: " + original_guid, "guid: " + guid), encoding="utf-8")
        balanced = pcm.astype(np.float64) / 32768
        assert len(samples) == len(balanced) and balanced.shape == samples.shape
        assert np.max(np.abs(balanced[[0, -1]])) == 0
        assert true_peak(balanced) < 10 ** (-2.7 / 20)
        replacements[old_guid] = guid
        processed[guid] = (rate, balanced)
        before[guid] = read_audio(index[old_guid]) if index[old_guid] != output else (rate, samples)
        quiet = np.sqrt(gaussian_filter1d(np.mean(samples ** 2, axis=1), rate * .008))
        mask = (quiet > 1e-7) & (quiet < max(quiet.max() * .02, 1e-6))
        noise_change = db(np.sqrt(np.mean(cleaned[mask] ** 2)) / max(1e-12, np.sqrt(np.mean(samples[mask] ** 2)))) if mask.any() else None
        records.append({"source": path.relative_to(ROOT).as_posix(), "output": output.relative_to(ROOT).as_posix(),
                        "sampleRate": rate, "samples": len(samples), "channels": samples.shape[1], "roles": sorted(category),
                        "correlation": float(np.corrcoef(samples.ravel(), balanced.ravel())[0, 1]),
                        "beforeLufs": loudness(samples, rate), "afterLufs": loudness(balanced, rate),
                        "truePeakDbtp": db(true_peak(balanced)), "quietRegionChangeDbBeforeLeveling": noise_change,
                        "sha256": hashlib.sha256(output.read_bytes()).hexdigest(),
                        "sourceSha256": hashlib.sha256(path.read_bytes()).hexdigest()})
    # Replace GUIDs in either inline or expanded Unity YAML without rewriting
    # unrelated serialization or animation timing.
    for path in assets:
        source = path.read_text(encoding="utf-8-sig")
        for old_guid, guid in replacements.items():
            source = source.replace(old_guid, guid)
        if source != path.read_text(encoding="utf-8-sig"):
            path.write_text(source, encoding="utf-8")
    assets = {path: load_asset(path) for path in paths}
    profiles = {asset_guid(path): data for path, data in assets.items() if path.parent.name == "Feedback"}
    profiles["default"] = assets[ANIMATIONS / "Feedback/Medium.asset"]
    attacks, montage_before, montage_after = [], [], []
    for path, sequence in assets.items():
        if sequence.get("action") not in (2, 3):
            continue
        raw, _ = render(sequence, profiles, before)
        calibrated, _ = render(sequence, profiles, processed)
        gain = 10 ** ((TARGET - loudness(calibrated, SR)) / 20)
        final, max_gain = render(sequence, profiles, processed, gain)
        error = abs(loudness(final, SR) - TARGET)
        assert error < .15 and max_gain <= 1, (path, error, max_gain)
        assert true_peak(final) < .9, (path, db(true_peak(final)))
        text = path.read_text(encoding="utf-8-sig")
        line = "  audioMasterGain: " + format(gain, ".8f")
        text = re.sub(r"^  audioMasterGain:.*\n?", "", text, flags=re.M)
        text = re.sub(r"^(  sequenceId:.*)$", lambda match: match[1] + "\n" + line, text, count=1, flags=re.M)
        path.write_text(text, encoding="utf-8")
        attacks.append({"sequence": path.relative_to(ROOT).as_posix(), "beforeLufs": loudness(raw, SR),
                        "afterLufs": loudness(final, SR), "truePeakDbtp": db(true_peak(final)), "masterGain": gain})
        silence = np.zeros((round(SR * .4), 2))
        montage_before.extend((raw, silence))
        montage_after.extend((final, silence))
    for name, chunks in (("attacks-before", montage_before), ("attacks-after", montage_after)):
        pcm = np.rint(np.clip(np.concatenate(chunks), -1, 1) * 32767).astype(np.int16)
        wavfile.write(AUDIT / (name + ".wav"), SR, pcm)
    summary = {"clipCount": len(records), "attackCount": len(attacks), "targetAttackLufs": TARGET,
               "beforeAttackSpreadLu": max(row["beforeLufs"] for row in attacks) - min(row["beforeLufs"] for row in attacks),
               "afterAttackSpreadLu": max(row["afterLufs"] for row in attacks) - min(row["afterLufs"] for row in attacks),
               "maximumAttackTruePeakDbtp": max(row["truePeakDbtp"] for row in attacks)}
    report = {"passed": True, "processing": "battle-balance-v1", "summary": summary,
              "measurement": "BS.1770 gated LUFS; 4x oversampled true peak; modeled complete 1x-speed attacks, centered mono pan",
              "clips": records, "attacks": attacks}
    (AUDIT / "audio-polish.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
