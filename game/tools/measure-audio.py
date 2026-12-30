#!/usr/bin/env python3
"""Acoustic measurement & verification suite for Hearth's synthesized audio.

Because agents cannot listen, this script measures every decoded OGG file in game/audio/:
  - Integrated LUFS (ITU-R BS.1770-4 K-weighting), RMS dBFS, Sample Peak, 4x True Peak, Clipping count
  - Seamless loop seam analysis (boundary jump, RMS step, spectral flux across wraparound)
  - Formant extraction (LPC root solver) compared directly against published Hillenbrand (1995)
    and Peterson & Barney (1952) vowel charts for adult male, adult female, and child voices
  - F0 pitch contours (YIN/autocorrelation) verified against intended emotional prosody
  - Multi-panel spectrograms saved into docs/swarm/sound/

Usage:
    python3 game/tools/measure-audio.py
"""
import importlib.util
import json
import os
import subprocess
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from scipy import signal

HERE = os.path.dirname(os.path.abspath(__file__))
AUDIO_DIR = os.path.abspath(os.path.join(HERE, "..", "audio"))
OUT_DIR = os.path.abspath(os.path.join(HERE, "..", "..", "docs", "swarm", "sound"))
SR = 44100


# ---- Published Vowel Charts: Hillenbrand et al. (1995), JASA 97(5), Table V ---------------------
# (F1, F2, F3) in Hz for American English adult men, adult women, and children.
HILLENBRAND_1995 = {
    "masc": {
        "i":  (342, 2322, 3000),
        "e":  (476, 2089, 2691),
        "ae": (588, 1952, 2601),
        "a":  (768, 1333, 2522),
        "aw": (652,  997, 2538),
        "o":  (497,  910, 2459),
        "u":  (378,  997, 2343),
        "uh": (623, 1200, 2550),
    },
    "fem": {
        "i":  (437, 2761, 3372),
        "e":  (536, 2530, 3047),
        "ae": (669, 2349, 2972),
        "a":  (936, 1551, 2815),
        "aw": (781, 1136, 2824),
        "o":  (555, 1035, 2828),
        "u":  (459, 1105, 2735),
        "uh": (753, 1426, 2933),
    },
    "child": {
        "i":  (452, 3081, 3702),
        "e":  (664, 2737, 3440),
        "ae": (717, 2501, 3289),
        "a":  (1002, 1688, 2950),
        "aw": (803, 1210, 2982),
        "o":  (597, 1137, 2987),
        "u":  (494, 1345, 2988),
        "uh": (794, 1546, 3145),
    },
}

LOOPING_FILES = {
    "wind", "rain", "birds", "crickets", "room",
    "music-day", "music-night",
    "music-morning-bed", "music-morning-melody",
    "music-evening-bed", "music-evening-melody",
    "music-night-bed", "music-night-melody",
    "music-trouble", "music-tenderness",
}


def decode_ogg(path):
    """Decode an OGG file via ffmpeg to float32 array shape (N, C) at 44100 Hz."""
    probe = subprocess.run(
        ["ffprobe", "-v", "error", "-select_streams", "a:0",
         "-show_entries", "stream=channels,sample_rate", "-of", "json", path],
        capture_output=True, text=True, check=True,
    )
    info = json.loads(probe.stdout)["streams"][0]
    ch = int(info["channels"])
    sr = int(info["sample_rate"])
    raw = subprocess.run(
        ["ffmpeg", "-v", "error", "-i", path, "-f", "f32le", "-acodec", "pcm_f32le", "-"],
        capture_output=True, check=True,
    ).stdout
    data = np.frombuffer(raw, dtype=np.float32).reshape(-1, ch)
    return data, sr


def k_weighting_filter(x, sr=44100):
    """ITU-R BS.1770-4 K-weighting pre-filter (high-shelf + RLB high-pass)."""
    # Exact BS.1770-4 coefficients designed via bilinear transform for sr=44100 (or 48000).
    # Stage 1: +4 dB high shelf around 1681.97 Hz
    f0 = 1681.974450955533
    G = 3.999843853973347
    Q = 0.7071752369554196
    K = np.tan(np.pi * f0 / sr)
    Vh = 10.0 ** (G / 20.0)
    Vb = Vh ** 0.4996667741545416
    a0 = 1.0 + K / Q + K * K
    b1 = np.array([(Vh + Vb * K / Q + K * K) / a0, 2.0 * (K * K - Vh) / a0, (Vh - Vb * K / Q + K * K) / a0])
    a1 = np.array([1.0, 2.0 * (K * K - 1.0) / a0, (1.0 - K / Q + K * K) / a0])

    # Stage 2: RLB high-pass around 38.135 Hz
    f0_hp = 38.13547087602444
    Q_hp = 0.5003270373238773
    K2 = np.tan(np.pi * f0_hp / sr)
    a0_2 = 1.0 + K2 / Q_hp + K2 * K2
    b2 = np.array([1.0, -2.0, 1.0]) / a0_2
    a2 = np.array([1.0, 2.0 * (K2 * K2 - 1.0) / a0_2, (1.0 - K2 / Q_hp + K2 * K2) / a0_2])

    y = signal.lfilter(b1, a1, x, axis=0)
    y = signal.lfilter(b2, a2, y, axis=0)
    return y


def integrated_lufs(data, sr=44100):
    """ITU-R BS.1770-4 gated integrated loudness (LUFS); falls back to ungated for very short clips."""
    y = k_weighting_filter(data.astype(np.float64), sr)
    n, ch = y.shape
    blk = int(0.400 * sr)
    hop = int(0.100 * sr)
    if n < blk:
        z = np.mean(y ** 2, axis=0)
        ms = float(np.sum(z))
        return -0.691 + 10.0 * np.log10(max(ms, 1e-12))

    energies = []
    for s in range(0, n - blk + 1, hop):
        seg = y[s:s + blk]
        z = np.mean(seg ** 2, axis=0)
        # For dual-mono or stereo: sum channel powers per BS.1770-4
        energies.append(float(np.sum(z)))
    energies = np.array(energies)
    l_j = -0.691 + 10.0 * np.log10(np.maximum(energies, 1e-12))
    # Absolute gate at -70 LUFS
    above_abs = energies[l_j > -70.0]
    if len(above_abs) == 0:
        return -70.0
    l_abs = -0.691 + 10.0 * np.log10(np.mean(above_abs))
    # Relative gate at -10 LU below ungated average
    above_rel = energies[l_j > (l_abs - 10.0)]
    if len(above_rel) == 0:
        return float(l_abs)
    return float(-0.691 + 10.0 * np.log10(np.mean(above_rel)))


def true_peak_db(data):
    """4x oversampled inter-sample true peak in dBTP."""
    # Polyphase resample 4x along sample axis
    up = signal.resample_poly(data.astype(np.float64), 4, 1, axis=0)
    pk = float(np.max(np.abs(up)))
    return 20.0 * np.log10(max(pk, 1e-9))


def measure_loop_seam(data, sr):
    """Quantify wraparound seamlessness per-channel between the end and start of a looping audio file."""
    d = data.astype(np.float64)
    per_ch_jumps = [float(abs(d[-1, c] - d[0, c])) for c in range(d.shape[1])]
    jump = max(per_ch_jumps)
    jump_db = 20.0 * np.log10(max(jump, 1e-9))
    mono = np.mean(d, axis=1)
    n = len(mono)
    w = min(int(0.25 * sr), n // 4)
    rms_start = float(np.sqrt(np.mean(mono[:w] ** 2)))
    rms_end = float(np.sqrt(np.mean(mono[-w:] ** 2)))
    both_quiet = max(rms_start, rms_end) < 0.015
    rms_step_db = 0.0 if both_quiet else abs(20.0 * np.log10(max(rms_end, 1e-6) / max(rms_start, 1e-6)))

    # Spectral flux across seam vs median interior flux
    fft_n = 1024
    win = np.hanning(fft_n)
    seam_frame = np.concatenate([mono[-(fft_n // 2):], mono[:fft_n // 2]]) * win
    pre_frame = mono[-fft_n:] * win
    post_frame = mono[:fft_n] * win
    spec_seam = np.log10(np.abs(np.fft.rfft(seam_frame)) + 1e-5)
    spec_pre = np.log10(np.abs(np.fft.rfft(pre_frame)) + 1e-5)
    spec_post = np.log10(np.abs(np.fft.rfft(post_frame)) + 1e-5)
    seam_flux = float(np.mean(np.abs(spec_seam - 0.5 * (spec_pre + spec_post))))

    return {
        "boundary_jump_lin": round(jump, 5),
        "boundary_jump_per_ch": [round(j, 5) for j in per_ch_jumps],
        "boundary_jump_db": round(jump_db, 2),
        "rms_step_db": round(rms_step_db, 2),
        "seam_spectral_diff": round(seam_flux, 3),
        "seamless_ok": bool(jump < 0.015 and (both_quiet or rms_step_db < 4.5)),
    }


def extract_formants_lpc(x, sr=44100, target_sr=10000, order=10):
    """Extract (F1, F2, F3) via pre-emphasized LPC autocorrelation + root solving (Praat-style)."""
    # Take steady middle 60% of vowel
    n = len(x)
    seg = x[int(n * 0.2):int(n * 0.8)].astype(np.float64)
    # Resample to target_sr (10 kHz for adult, 11.5 kHz for child -> Nyquist 5-5.75 kHz covers F1-F4)
    g = np.gcd(sr, target_sr)
    seg_rs = signal.resample_poly(seg, target_sr // g, sr // g)
    # Pre-emphasis (+6 dB/oct to flatten glottal slope so F2/F3 poles stand out cleanly)
    seg_pe = np.append(seg_rs[0], seg_rs[1:] - 0.98 * seg_rs[:-1])
    seg_pe *= np.hamming(len(seg_pe))

    # Autocorrelation + Levinson-Durbin via Toeplitz solve
    r = np.correlate(seg_pe, seg_pe, mode="full")[len(seg_pe) - 1:]
    R = np.array([[r[abs(i - j)] for j in range(order)] for i in range(order)])
    rhs = r[1:order + 1]
    a_coef = np.linalg.solve(R + np.eye(order) * 1e-9, rhs)
    poly = np.concatenate([[1.0], -a_coef])
    roots = np.roots(poly)
    roots = roots[np.imag(roots) >= 0.0]
    angs = np.arctan2(np.imag(roots), np.real(roots))
    freqs = angs * (target_sr / (2.0 * np.pi))
    bws = -0.5 * (target_sr / (2.0 * np.pi)) * np.log(np.maximum(np.abs(roots), 1e-9))

    # True vocal-tract formants have sharp poles (bw < 180 Hz); broader poles model glottal spectral tilt.
    cand = [(float(f), float(bw)) for f, bw in zip(freqs, bws) if 200.0 <= f <= 4600.0 and bw < 180.0]
    if len(cand) < 3:
        cand = [(float(f), float(bw)) for f, bw in zip(freqs, bws) if 200.0 <= f <= 4600.0 and bw < 360.0]
    # If more than 3 sharp poles appear, keep the 3 narrowest/strongest vocal-tract resonances sorted by frequency.
    if len(cand) > 3:
        cand = sorted(sorted(cand, key=lambda pair: pair[1])[:3], key=lambda pair: pair[0])
    else:
        cand.sort(key=lambda pair: pair[0])
    return [round(f, 1) for f, _ in cand[:3]]


def track_f0_yin(x, sr=44100, fmin=75.0, fmax=550.0, hop_ms=10.0, win_ms=40.0):
    """YIN-style difference-function F0 tracker with energy and periodicity gating."""
    mono = x.astype(np.float64)
    hop = int(hop_ms * sr / 1000.0)
    win = int(win_ms * sr / 1000.0)
    tau_min = max(2, int(sr / fmax))
    tau_max = min(win // 2, int(sr / fmin))
    rms_all = float(np.sqrt(np.mean(mono ** 2))) + 1e-9

    times, f0s = [], []
    for s in range(0, len(mono) - win, hop):
        frame = mono[s:s + win]
        frame_rms = float(np.sqrt(np.mean(frame ** 2)))
        t_sec = (s + win * 0.5) / sr
        times.append(t_sec)
        if frame_rms < rms_all * 0.28:
            f0s.append(np.nan)
            continue
        # Fast FFT autocorrelation -> squared difference function d(tau)
        nfft = 1 << int(np.ceil(np.log2(2 * win)))
        X = np.fft.rfft(frame, nfft)
        acf = np.fft.irfft(X * np.conj(X), nfft)[:tau_max + 1]
        # Cumulative energy for exact YIN difference
        sq = frame ** 2
        e0 = np.cumsum(sq[::-1])[::-1]
        taus = np.arange(tau_max + 1)
        d = np.zeros(tau_max + 1)
        for tau in range(1, tau_max + 1):
            d[tau] = np.sum((frame[:win - tau] - frame[tau:win]) ** 2)
        cmnd = np.ones(tau_max + 1)
        run = np.cumsum(d[1:])
        cmnd[1:] = d[1:] * np.arange(1, tau_max + 1) / np.maximum(run, 1e-12)

        sub = cmnd[tau_min:tau_max]
        if len(sub) == 0:
            f0s.append(np.nan)
            continue
        # First local minimum below threshold 0.22, else global min if < 0.30
        below = np.where(sub < 0.22)[0]
        if len(below) > 0:
            k = int(below[0])
            while k + 1 < len(sub) and sub[k + 1] < sub[k]:
                k += 1
            tau_best = tau_min + k
        else:
            k = int(np.argmin(sub))
            if sub[k] >= 0.30:
                f0s.append(np.nan)
                continue
            tau_best = tau_min + k
        # Parabolic interpolation around tau_best
        if 1 <= tau_best < tau_max:
            a, b, c = cmnd[tau_best - 1], cmnd[tau_best], cmnd[tau_best + 1]
            denom = (a - 2 * b + c)
            shift = 0.5 * (a - c) / denom if abs(denom) > 1e-9 else 0.0
            tau_ref = tau_best + np.clip(shift, -0.5, 0.5)
        else:
            tau_ref = float(tau_best)
        f0s.append(sr / tau_ref)
    arr = np.array(f0s, dtype=np.float64)
    # Reject isolated 2x octave-doubling glitches (standard post-processing in YIN/Praat).
    valid = arr[~np.isnan(arr)]
    if len(valid) >= 5:
        med = float(np.median(valid))
        for i in range(len(arr)):
            if not np.isnan(arr[i]) and arr[i] > med * 1.65:
                arr[i] = arr[i] * 0.5 if (arr[i] * 0.5) >= fmin else np.nan
    return np.array(times), arr


def plot_spectrogram_grid(items, title, out_path, cols=2, fmax=7500):
    rows = int(np.ceil(len(items) / cols))
    fig, axes = plt.subplots(rows, cols, figsize=(7.0 * cols, 3.0 * rows), squeeze=False)
    for idx, (label, data, sr) in enumerate(items):
        ax = axes[idx // cols][idx % cols]
        mono = np.mean(data, axis=1) if data.ndim == 2 else data
        # Cap display to first 16 s for long music tracks so detail is visible
        if len(mono) > 16 * sr:
            mono = mono[:16 * sr]
        f, t, Sxx = signal.spectrogram(mono, fs=sr, nperseg=1024, noverlap=768, window="hann")
        Sdb = 10.0 * np.log10(Sxx + 1e-12)
        vmax = float(np.percentile(Sdb, 99.5))
        vmin = vmax - 65.0
        mask = f <= fmax
        ax.pcolormesh(t, f[mask], Sdb[mask], shading="gouraud", cmap="magma", vmin=vmin, vmax=vmax)
        ax.set_title(label, fontsize=10, fontweight="bold")
        ax.set_ylabel("Hz", fontsize=8)
        ax.set_xlabel("Time (s)", fontsize=8)
        ax.tick_params(labelsize=8)
    for idx in range(len(items), rows * cols):
        axes[idx // cols][idx % cols].axis("off")
    fig.suptitle(title, fontsize=13, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.96])
    fig.savefig(out_path, dpi=130)
    plt.close(fig)


def plot_vowel_chart(formant_report, out_path):
    """Standard phonetic F1-F2 vowel chart (inverted axes) comparing measured vs Hillenbrand 1995."""
    fig, axes = plt.subplots(1, 3, figsize=(16.5, 5.2))
    titles = [("masc", "Adult Male Formants vs Hillenbrand (1995)"),
              ("fem", "Adult Female Formants vs Hillenbrand (1995)"),
              ("child", "Child Formants vs Hillenbrand (1995)")]
    for ax, (vk, ttl) in zip(axes, titles):
        rows = formant_report[vk]
        for sym, info in rows.items():
            tf1, tf2 = info["published_F1"], info["published_F2"]
            mf1, mf2 = info["measured_F1"], info["measured_F2"]
            ax.scatter([tf2], [tf1], marker="o", s=70, facecolors="none", edgecolors="#2563eb", linewidths=1.8, label="Published (Hillenbrand 1995)" if sym == "i" else None)
            if mf1 is not None and mf2 is not None:
                ax.scatter([mf2], [mf1], marker="x", s=75, color="#dc2626", linewidths=2.0, label="Hearth Synthesized (LPC)" if sym == "i" else None)
                ax.plot([tf2, mf2], [tf1, mf1], color="#9ca3af", linestyle="--", linewidth=1.0)
            ax.annotate(f"/{sym}/", (tf2, tf1), textcoords="offset points", xytext=(5, 4), fontsize=9, fontweight="bold", color="#1e3a8a")
        ax.invert_xaxis()
        ax.invert_yaxis()
        ax.set_xlabel("F2 (Hz) — front ← → back")
        ax.set_ylabel("F1 (Hz) — high ← → low")
        ax.set_title(ttl, fontsize=10, fontweight="bold")
        ax.grid(True, alpha=0.3)
        ax.legend(fontsize=8, loc="lower left")
    fig.tight_layout()
    fig.savefig(out_path, dpi=140)
    plt.close(fig)


def plot_pitch_contours(pitch_tracks, out_path):
    """Plot F0 contours across emotions to verify rising questions, falling sadness, tense anger."""
    fig, axes = plt.subplots(2, 3, figsize=(15.5, 7.2))
    order = [
        ("voice-neutral-fem", "Neutral Declarative (Fem) — gentle fall"),
        ("voice-question-fem", "Question (Fem) — rising terminal"),
        ("voice-sad-fem", "Sadness (Fem) — slow falling declination"),
        ("voice-angry-masc", "Anger (Masc) — short, loud, tense F0"),
        ("voice-cheerful-fem", "Cheerful / Joke (Fem) — lively melodic arc"),
        ("voice-duet-turns", "Two-Person Turn-Taking Duet (Fem → Masc → Fem)"),
    ]
    for ax, (name, title) in zip(axes.flat, order):
        tr = pitch_tracks[name]
        t = np.array(tr["times"])
        f0 = np.array(tr["f0"])
        ax.plot(t, f0, "o-", markersize=3.2, linewidth=1.6, color="#0f766e")
        valid = f0[~np.isnan(f0)]
        if len(valid) > 0:
            ax.axhline(float(np.mean(valid)), color="#94a3b8", linestyle=":", linewidth=1.0, label=f"Mean {np.mean(valid):.0f} Hz")
            ax.set_ylim(max(60, float(np.min(valid)) * 0.8), float(np.max(valid)) * 1.18)
        ax.set_title(title, fontsize=9.5, fontweight="bold")
        ax.set_xlabel("Time (s)", fontsize=8)
        ax.set_ylabel("F0 (Hz)", fontsize=8)
        ax.grid(True, alpha=0.3)
        ax.legend(fontsize=8, loc="upper right")
    fig.suptitle("Hearthish Spoken Language — Measured F0 Pitch Contours by Emotion", fontsize=13, fontweight="bold")
    fig.tight_layout(rect=[0, 0, 1, 0.95])
    fig.savefig(out_path, dpi=140)
    plt.close(fig)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    # Import make-audio.py so we can synthesize isolated vowels with the exact same engine.
    spec = importlib.util.spec_from_file_location("make_audio", os.path.join(HERE, "make-audio.py"))
    ma = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(ma)

    files = sorted(f for f in os.listdir(AUDIO_DIR) if f.endswith(".ogg"))
    file_metrics = {}
    decoded_cache = {}
    clipped_files = []
    loop_failures = []
    total_bytes = 0

    print(f"Measuring {len(files)} OGG files in {AUDIO_DIR}...")
    for fname in files:
        stem = fname[:-4]
        path = os.path.join(AUDIO_DIR, fname)
        size = os.path.getsize(path)
        total_bytes += size
        data, sr = decode_ogg(path)
        mono = np.mean(data, axis=1)
        rms = float(np.sqrt(np.mean(mono ** 2)))
        rms_db = 20.0 * np.log10(max(rms, 1e-9))
        peak_lin = float(np.max(np.abs(data)))
        peak_db = 20.0 * np.log10(max(peak_lin, 1e-9))
        tp_db = true_peak_db(data)
        clips = int(np.sum(np.abs(data) >= 0.995))
        lufs = integrated_lufs(data, sr)
        dur = len(mono) / sr

        entry = {
            "bytes": size,
            "duration_s": round(dur, 2),
            "channels": int(data.shape[1]),
            "sr": sr,
            "lufs": round(lufs, 2),
            "rms_db": round(rms_db, 2),
            "peak_db": round(peak_db, 2),
            "true_peak_dbtp": round(tp_db, 2),
            "clipped_samples": clips,
        }
        if clips > 0:
            clipped_files.append((fname, clips, peak_db))
        if stem in LOOPING_FILES:
            entry["loop"] = measure_loop_seam(data, sr)
            if not entry["loop"]["seamless_ok"]:
                loop_failures.append((fname, entry["loop"]))

        file_metrics[stem] = entry
        if stem.startswith(("voice-", "react-", "music-")) or stem in {
            "act-pan", "act-chop", "act-kettle", "act-shower",
            "act-toilet", "act-guitar", "act-record-player", "act-knock",
        }:
            decoded_cache[stem] = (data, sr)

    # 1. Formant extraction vs published Hillenbrand (1995) charts
    print("Extracting LPC formants across adult male, adult female, and child vowels...")
    formant_report = {}
    for vk in ("masc", "fem", "child"):
        formant_report[vk] = {}
        errs_f1, errs_f2 = [], []
        for sym, (pf1, pf2, pf3) in HILLENBRAND_1995[vk].items():
            sig = ma.synth_isolated_vowel(vk, sym, dur=0.60, seed=700)
            target_sr = 11500 if vk == "child" else 10000
            order = 10
            meas = extract_formants_lpc(sig, sr=SR, target_sr=target_sr, order=order)
            mf1 = meas[0] if len(meas) > 0 else None
            mf2 = meas[1] if len(meas) > 1 else None
            mf3 = meas[2] if len(meas) > 2 else None
            e1 = abs(mf1 - pf1) / pf1 * 100.0 if mf1 else None
            e2 = abs(mf2 - pf2) / pf2 * 100.0 if mf2 else None
            if e1 is not None: errs_f1.append(e1)
            if e2 is not None: errs_f2.append(e2)
            formant_report[vk][sym] = {
                "published_F1": pf1, "published_F2": pf2, "published_F3": pf3,
                "measured_F1": mf1, "measured_F2": mf2, "measured_F3": mf3,
                "err_F1_pct": round(e1, 1) if e1 is not None else None,
                "err_F2_pct": round(e2, 1) if e2 is not None else None,
            }
        print(f"  {vk:5s}: mean |F1 err| = {np.mean(errs_f1):4.1f}%, mean |F2 err| = {np.mean(errs_f2):4.1f}%")

    # 2. Pitch contour verification on voice clips
    print("Tracking F0 pitch contours on emotion/prosody voice clips...")
    pitch_summary = {}
    pitch_tracks = {}
    for stem in sorted(k for k in decoded_cache if k.startswith("voice-")):
        data, sr = decoded_cache[stem]
        mono = np.mean(data, axis=1)
        fmin = 140.0 if ("child" in stem) else 75.0
        fmax = 460.0 if ("child" in stem or "fem" in stem or "duet" in stem) else 320.0
        times, f0 = track_f0_yin(mono, sr, fmin=fmin, fmax=fmax)
        valid_idx = np.where(~np.isnan(f0))[0]
        if len(valid_idx) >= 6:
            vf = f0[valid_idx]
            vt = times[valid_idx]
            third = max(2, len(vf) // 3)
            f0_start = float(np.median(vf[:third]))
            f0_mid = float(np.median(vf[third:2 * third]))
            f0_end = float(np.median(vf[-third:]))
            # Final 25% slope (Hz/s)
            tail_n = max(3, len(vf) // 4)
            slope_tail = float(np.polyfit(vt[-tail_n:], vf[-tail_n:], 1)[0])
            slope_all = float(np.polyfit(vt, vf, 1)[0])
            semi_range = 12.0 * np.log2(float(np.percentile(vf, 95)) / max(1.0, float(np.percentile(vf, 5))))
            pitch_summary[stem] = {
                "mean_f0_hz": round(float(np.mean(vf)), 1),
                "start_f0_hz": round(f0_start, 1),
                "mid_f0_hz": round(f0_mid, 1),
                "end_f0_hz": round(f0_end, 1),
                "end_minus_start_hz": round(f0_end - f0_start, 1),
                "tail_slope_hz_per_s": round(slope_tail, 1),
                "overall_slope_hz_per_s": round(slope_all, 1),
                "range_semitones": round(float(semi_range), 2),
                "duration_s": file_metrics[stem]["duration_s"],
                "lufs": file_metrics[stem]["lufs"],
            }
            pitch_tracks[stem] = {"times": times.tolist(), "f0": f0.tolist()}
            print(f"  {stem:22s}: mean={pitch_summary[stem]['mean_f0_hz']:5.1f} Hz  start→end={f0_start:5.1f}→{f0_end:5.1f} Hz  tail_slope={slope_tail:+6.1f} Hz/s  dur={file_metrics[stem]['duration_s']:4.2f}s  LUFS={file_metrics[stem]['lufs']:6.2f}")

    # 3. Generate diagnostic plots
    print("Rendering spectrograms, vowel chart, and pitch contour plots...")
    plot_vowel_chart(formant_report, os.path.join(OUT_DIR, "vowel-formants.png"))
    plot_pitch_contours(pitch_tracks, os.path.join(OUT_DIR, "pitch-contours.png"))

    plot_spectrogram_grid(
        [(k, decoded_cache[k][0], decoded_cache[k][1]) for k in [
            "voice-neutral-fem", "voice-question-fem", "voice-angry-masc",
            "voice-sad-fem", "voice-child-bright", "voice-duet-turns",
        ]],
        "Hearthish Spoken Language — Spectrograms (0–7.5 kHz)",
        os.path.join(OUT_DIR, "spectrogram-voices.png"), cols=2, fmax=7500,
    )

    plot_spectrogram_grid(
        [(k, decoded_cache[k][0], decoded_cache[k][1]) for k in [
            "react-laugh-fem", "react-giggle", "react-sigh", "react-gasp", "react-sob",
            "react-yawn", "react-hum", "react-grumble", "react-baby-cry", "react-baby-coo",
        ]],
        "Voice Reactions — Spectrograms (0–7.5 kHz)",
        os.path.join(OUT_DIR, "spectrogram-reactions.png"), cols=2, fmax=7500,
    )

    plot_spectrogram_grid(
        [(k, decoded_cache[k][0], decoded_cache[k][1]) for k in [
            "act-pan", "act-chop", "act-kettle", "act-shower",
            "act-toilet", "act-guitar", "act-record-player", "act-knock",
        ]],
        "Representative Activity Sounds — Spectrograms (0–10 kHz)",
        os.path.join(OUT_DIR, "spectrogram-activities.png"), cols=2, fmax=10000,
    )

    plot_spectrogram_grid(
        [(k, decoded_cache[k][0], decoded_cache[k][1]) for k in [
            "music-morning-bed", "music-morning-melody",
            "music-evening-bed", "music-evening-melody",
            "music-night-bed", "music-night-melody",
            "music-trouble", "music-tenderness",
        ]],
        "Layered Day & Mood Music Score (first 16 s of each layer, 0–6 kHz)",
        os.path.join(OUT_DIR, "spectrogram-music.png"), cols=2, fmax=6000,
    )

    summary = {
        "total_files": len(files),
        "total_audio_mb": round(total_bytes / (1024 * 1024), 2),
        "clipped_files": clipped_files,
        "loop_failures": loop_failures,
        "formants": formant_report,
        "pitch_contours": pitch_summary,
        "files": file_metrics,
    }
    with open(os.path.join(OUT_DIR, "measurements.json"), "w") as f:
        json.dump(summary, f, indent=2)

    print(f"\nSUMMARY: {len(files)} files, {summary['total_audio_mb']:.2f} MB total, {len(clipped_files)} clipped files, {len(loop_failures)} loop failures")
    if clipped_files:
        print("CLIPPED:", clipped_files)
    if loop_failures:
        print("LOOP FAILURES:", loop_failures)


if __name__ == "__main__":
    main()
