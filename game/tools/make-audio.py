#!/usr/bin/env python3
"""Synthesize Hearth's sounds into game/audio/ (OGG Vorbis).

Everything here is made from numbers: no recordings, no samples, so the sounds carry no licence
beyond the project's own. The same seed gives the same files.

    python3 game/tools/make-audio.py          # needs numpy and ffmpeg (with libvorbis)

Beds (wind, rain, birds, crickets, room) and the two music tracks loop seamlessly: they are built
on a circle (noise shaped in the frequency domain, envelopes with whole cycles over the loop,
events and reverb tails wrapped round the end).
"""
import os
import subprocess
import sys
import tempfile
import wave

import numpy as np
from scipy import signal

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "audio")
rng = np.random.default_rng(20261219)


# ---- helpers ------------------------------------------------------------------------------------

def shaped_noise(n, shape):
    """Loopable noise of n samples whose spectrum is shape(freqs) (amplitude)."""
    f = np.fft.rfftfreq(n, 1 / SR)
    mag = shape(np.maximum(f, 1.0))
    phase = rng.uniform(0, 2 * np.pi, len(f))
    spec = mag * np.exp(1j * phase)
    spec[0] = 0
    x = np.fft.irfft(spec, n)
    return x / (np.max(np.abs(x)) + 1e-9)


def band(lo, hi, slope=2.0):
    """A soft band-pass magnitude between lo and hi Hz."""
    return lambda f: 1 / (1 + (lo / f) ** (2 * slope)) / (1 + (f / hi) ** (2 * slope))


def pink(f):
    return 1 / np.sqrt(f)


def periodic(n, cycles, phase=0.0):
    """A sine with a whole number of cycles over n samples (so a loop stays seamless)."""
    t = np.arange(n) / n
    return np.sin(2 * np.pi * cycles * t + phase)


def add_wrapped(buf, sig, at):
    """Add sig into buf from sample at, wrapping round the end (for loops). buf: (n,) or (n, 2)."""
    n = buf.shape[0]
    at %= n
    end = at + len(sig)
    if end <= n:
        buf[at:end] += sig
    else:
        first = n - at
        buf[at:] += sig[:first]
        rest = sig[first:]
        while len(rest) > 0:
            k = min(len(rest), n)
            buf[:k] += rest[:k]
            rest = rest[k:]


def add_at(buf, sig, at):
    """Add sig into buf from sample at, cut at the end (one-shots)."""
    end = min(buf.shape[0], at + len(sig))
    if end > at:
        buf[at:end] += sig[: end - at]


def pan(sig, p):
    """Mono to stereo, p from -1 (left) to 1 (right), equal power."""
    a = (p + 1) * np.pi / 4
    return np.stack([sig * np.cos(a), sig * np.sin(a)], axis=1)


def reverb_ir(seconds, decay, bright=6000, stereo=True):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    chans = []
    for _ in range(2 if stereo else 1):
        x = shaped_noise(n, band(120, bright, 1.0)) * np.exp(-t / decay)
        x[: int(0.004 * SR)] *= np.linspace(0, 1, int(0.004 * SR))
        chans.append(x)
    ir = np.stack(chans, axis=1) if stereo else chans[0]
    return ir / np.sqrt(np.sum(ir ** 2, axis=0) + 1e-9)


def convolve_circular(x, ir):
    """Circular convolution (the tail wraps to the start: a loop stays seamless)."""
    n = x.shape[0]
    if ir.shape[0] > n:
        ir = ir[:n]
    if x.ndim == 1:
        return np.fft.irfft(np.fft.rfft(x) * np.fft.rfft(ir, n), n)
    out = np.zeros_like(x)
    for c in range(x.shape[1]):
        h = ir[:, c] if ir.ndim == 2 else ir
        out[:, c] = np.fft.irfft(np.fft.rfft(x[:, c]) * np.fft.rfft(h, n), n)
    return out


def convolve_linear(x, ir):
    n = x.shape[0] + ir.shape[0]
    pad = np.zeros((n,) + x.shape[1:])
    pad[: x.shape[0]] = x
    return convolve_circular(pad, ir if x.ndim == ir.ndim else np.stack([ir, ir], axis=1))


def env(n, attack, release, curve=4.0):
    """Attack (s) then an exponential fall over the rest."""
    a = max(1, int(attack * SR))
    e = np.ones(n)
    e[:a] = np.linspace(0, 1, a) ** 1.5
    t = np.arange(n - a) / SR
    e[a:] = np.exp(-t * curve / max(release, 1e-3))
    return e


def lowpass(x, cutoff):
    n = x.shape[0]
    f = np.fft.rfftfreq(n, 1 / SR)
    h = 1 / np.sqrt(1 + (f / cutoff) ** 4)
    if x.ndim == 1:
        return np.fft.irfft(np.fft.rfft(x) * h, n)
    return np.stack([np.fft.irfft(np.fft.rfft(x[:, c]) * h, n) for c in range(x.shape[1])], axis=1)


def bandpass(x, lo, hi):
    n = x.shape[0]
    f = np.maximum(np.fft.rfftfreq(n, 1 / SR), 1.0)
    h = band(lo, hi, 1.5)(f)
    return np.fft.irfft(np.fft.rfft(x) * h, n)


def normalize(x, peak_db):
    peak = np.max(np.abs(x)) + 1e-9
    return x * (10 ** (peak_db / 20) / peak)


_HAS_LIBVORBIS = None


def _has_libvorbis():
    global _HAS_LIBVORBIS
    if _HAS_LIBVORBIS is None:
        r = subprocess.run(["ffmpeg", "-hide_banner", "-encoders"], capture_output=True, text=True)
        _HAS_LIBVORBIS = "libvorbis" in r.stdout
    return _HAS_LIBVORBIS


def write(name, x, quality=4):
    os.makedirs(OUT, exist_ok=True)
    x = np.clip(x, -1, 1)
    use_libvorbis = _has_libvorbis()
    if not use_libvorbis and x.ndim == 1:
        # Native ffmpeg vorbis encoder requires 2 channels.
        x = np.stack([x, x], axis=1)
    data = (x * 32767).astype(np.int16)
    chans = 1 if data.ndim == 1 else data.shape[1]
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
        path = tmp.name
    with wave.open(path, "wb") as w:
        w.setnchannels(chans)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(data.tobytes())
    out = os.path.join(OUT, name + ".ogg")
    if use_libvorbis:
        cmd = ["ffmpeg", "-y", "-loglevel", "error", "-i", path, "-c:a", "libvorbis", "-q:a", str(quality), out]
    else:
        q_nat = max(4, min(8, int(round(quality + 2))))
        cmd = ["ffmpeg", "-y", "-loglevel", "error", "-i", path, "-c:a", "vorbis", "-strict", "-2", "-q:a", str(q_nat), out]
    subprocess.run(cmd, check=True)
    os.unlink(path)
    print(f"{name}.ogg  {x.shape[0] / SR:5.1f} s  {os.path.getsize(out) // 1024} KiB")


# ---- ambience beds ------------------------------------------------------------------------------

def wind():
    n = 24 * SR
    low = shaped_noise(n, lambda f: band(60, 700, 1.2)(f) * pink(f))
    high = shaped_noise(n, lambda f: band(400, 2200, 1.5)(f) * pink(f))
    gust = 0.55 + 0.25 * periodic(n, 2, 0.3) + 0.15 * periodic(n, 5, 1.7) + 0.08 * periodic(n, 11, 2.9)
    whistle = np.clip(0.2 + 0.4 * periodic(n, 3, 0.9), 0, None)
    x = low * gust + high * gust * whistle * 0.5
    left = x
    right = np.roll(x, int(0.37 * SR)) * 0.9 + x * 0.1
    write("wind", normalize(np.stack([left, right], axis=1), -6))


def rain():
    n = 16 * SR
    hiss = shaped_noise(n, lambda f: band(900, 9000, 1.0)(f) * f ** -0.25)
    body = shaped_noise(n, lambda f: band(150, 900, 1.2)(f) * pink(f))
    st = np.stack([hiss * 0.55 + body * 0.25, np.roll(hiss, SR // 3) * 0.55 + np.roll(body, SR // 5) * 0.25], axis=1)
    # Drops: short ticks on leaves, roofs and puddles.
    for _ in range(1400):
        f = rng.uniform(1800, 6500)
        m = int(rng.uniform(0.004, 0.02) * SR)
        t = np.arange(m) / SR
        tick = np.sin(2 * np.pi * f * t * (1 - t * 8)) * np.exp(-t / rng.uniform(0.002, 0.006))
        add_wrapped(st, pan(tick * rng.uniform(0.05, 0.35), rng.uniform(-0.9, 0.9)), int(rng.uniform(0, n)))
    for _ in range(90):
        # A heavier drop in a puddle: a pitched "plip".
        m = int(0.06 * SR)
        t = np.arange(m) / SR
        f0 = rng.uniform(900, 1600)
        plip = np.sin(2 * np.pi * (f0 + 2400 * t) * t) * np.exp(-t / 0.012)
        add_wrapped(st, pan(plip * rng.uniform(0.1, 0.3), rng.uniform(-0.8, 0.8)), int(rng.uniform(0, n)))
    write("rain", normalize(st, -6))


def chirp(kind):
    """One bird call (mono)."""
    if kind == "whistle":
        d = rng.uniform(0.12, 0.3)
        m = int(d * SR)
        t = np.arange(m) / SR
        f0, f1 = rng.uniform(2300, 3200), rng.uniform(3200, 4600)
        f = f0 + (f1 - f0) * (t / d) ** rng.uniform(0.5, 2) + 60 * np.sin(2 * np.pi * 28 * t)
        ph = 2 * np.pi * np.cumsum(f) / SR
        e = np.sin(np.pi * t / d) ** 1.5
        return (np.sin(ph) + 0.15 * np.sin(2 * ph)) * e
    if kind == "trill":
        notes = rng.integers(5, 11)
        f0 = rng.uniform(3000, 4300)
        step = rng.uniform(0.045, 0.07)
        out = np.zeros(int((notes * step + 0.1) * SR))
        for i in range(notes):
            m = int(step * 0.8 * SR)
            t = np.arange(m) / SR
            f = f0 * (1 + 0.15 * (t / (step * 0.8))) * (1 - 0.01 * i)
            ph = 2 * np.pi * np.cumsum(f) / SR
            add_at(out, np.sin(ph) * np.sin(np.pi * t / (step * 0.8)) * (1 - i / notes * 0.5), int(i * step * SR))
        return out
    # "tee-oo": two notes, the second lower.
    out = np.zeros(int(0.55 * SR))
    for i, (f, d) in enumerate([(rng.uniform(3400, 4000), 0.16), (rng.uniform(2500, 2900), 0.22)]):
        m = int(d * SR)
        t = np.arange(m) / SR
        fr = f * (1 - 0.06 * t / d)
        ph = 2 * np.pi * np.cumsum(fr) / SR
        add_at(out, np.sin(ph) * np.sin(np.pi * t / d) ** 1.2, int(i * 0.24 * SR))
    return out


def birds():
    n = 32 * SR
    leaves = shaped_noise(n, lambda f: band(1500, 7000, 1.0)(f) * pink(f)) * (0.5 + 0.3 * periodic(n, 3))
    st = np.stack([leaves, np.roll(leaves, SR)], axis=1) * 0.05
    ir = reverb_ir(1.2, 0.35, 7000)
    calls = np.zeros((n, 2))
    # A few birds, each with its own call and spot, calling in bouts.
    for bird in range(6):
        kind = ["whistle", "trill", "teeoo"][bird % 3]
        where, loud = rng.uniform(-0.9, 0.9), rng.uniform(0.25, 0.8)
        t = rng.uniform(0, 4)
        while t < 32:
            bout = rng.integers(1, 4)
            for _ in range(bout):
                c = chirp(kind) * loud
                add_wrapped(calls, pan(c, where), int(t * SR))
                t += len(c) / SR + rng.uniform(0.15, 0.5)
            t += rng.uniform(3.5, 9)
    wet = convolve_circular(calls, ir)
    st += calls * 0.6 + wet * 0.35
    write("birds", normalize(st, -6))


def crickets():
    n = 24 * SR
    air = shaped_noise(n, lambda f: band(80, 1200, 1.0)(f) * pink(f)) * 0.04
    st = np.stack([air, np.roll(air, SR // 2)], axis=1)
    for k in range(5):
        f = rng.uniform(4200, 5200)
        where, loud = rng.uniform(-0.9, 0.9), rng.uniform(0.2, 0.7)
        rate = rng.uniform(0.55, 0.95)        # seconds between chirps
        pulses, pulse = int(rng.integers(2, 5)), rng.uniform(0.018, 0.026)
        chirps = int(24 / rate)
        rate = 24 / chirps                    # a whole number of chirps per loop
        m = int((pulses * pulse * 1.6 + 0.02) * SR)
        t = np.arange(m) / SR
        tone = np.sin(2 * np.pi * f * t) + 0.25 * np.sin(2 * np.pi * 2 * f * t)
        gate = np.zeros(m)
        for p in range(pulses):
            a, b = int(p * pulse * 1.6 * SR), int((p * pulse * 1.6 + pulse) * SR)
            gate[a:b] = np.sin(np.linspace(0, np.pi, b - a))
        one = tone * gate
        offset = rng.uniform(0, rate)
        for i in range(chirps):
            jitter = rng.uniform(-0.02, 0.02)
            add_wrapped(st, pan(one * loud * rng.uniform(0.85, 1), where), int((offset + i * rate + jitter) * SR))
    wet = convolve_circular(st, reverb_ir(0.8, 0.25, 8000))
    write("crickets", normalize(st * 0.75 + wet * 0.25, -8))


def room():
    n = 12 * SR
    x = shaped_noise(n, lambda f: band(40, 400, 1.0)(f) / f) * 0.6
    t = np.arange(n) / SR
    hum = (np.sin(2 * np.pi * 120 * t) * 0.03 + np.sin(2 * np.pi * 240 * t) * 0.012) * (0.7 + 0.3 * periodic(n, 2))
    write("room", normalize(x + hum, -14), quality=2)


# ---- footsteps, doors, the interface ------------------------------------------------------------

def step(surface, i):
    m = int(0.32 * SR)
    t = np.arange(m) / SR
    out = np.zeros(m)
    if surface == "floor":
        f = rng.uniform(80, 110)
        out += np.sin(2 * np.pi * f * t) * np.exp(-t / 0.035) * 0.9
        out += np.sin(2 * np.pi * rng.uniform(190, 240) * t) * np.exp(-t / 0.02) * 0.35
        click = bandpass(rng.normal(size=m), 900, 3200) * np.exp(-t / 0.008)
        out += click * 0.5
    elif surface == "street":
        out += np.sin(2 * np.pi * rng.uniform(70, 95) * t) * np.exp(-t / 0.025) * 0.6
        click = bandpass(rng.normal(size=m), 1800, 6500) * np.exp(-t / 0.012)
        out += click * 0.9
        scuff = bandpass(rng.normal(size=m), 600, 3000) * np.exp(-((t - 0.05) / 0.03) ** 2)
        out += scuff * 0.25
    else:  # grass
        rustle = bandpass(rng.normal(size=m), 1800, 7500)
        gate = (rng.random(m) < 0.25) * 1.0
        gate = np.convolve(gate, np.ones(80) / 80, mode="same")
        out += rustle * gate * np.exp(-t / 0.07) * np.clip(t / 0.01, 0, 1) * 1.2
        out += np.sin(2 * np.pi * 65 * t) * np.exp(-t / 0.03) * 0.3
    out *= np.clip((m - np.arange(m)) / (0.05 * SR), 0, 1)
    write(f"step-{surface}-{i}", normalize(out, -3), quality=3)


def doors():
    # Opening: the latch, then a short, soft creak of the hinge.
    m = int(1.0 * SR)
    t = np.arange(m) / SR
    out = np.zeros(m)
    latch = bandpass(rng.normal(size=m), 1500, 5000) * np.exp(-t / 0.006)
    out += latch * 0.7
    add_at(out, bandpass(rng.normal(size=m), 1200, 4000) * np.exp(-t / 0.004) * 0.5, int(0.05 * SR))
    # Stick-slip friction: a pulse train at a wandering rate, through two wooden resonances.
    creak = np.zeros(m)
    at = 0.12
    rate = 170.0
    while at < 0.75:
        rate *= np.exp(rng.normal(0, 0.03))
        rate = np.clip(rate + 60 * (at - 0.12), 120, 300)
        add_at(creak, np.array([1.0, -0.5]), int(at * SR))
        at += 1 / rate * rng.uniform(0.9, 1.1)
    creak = bandpass(creak, 400, 2600)
    creak *= np.sin(np.clip((t - 0.12) / 0.63, 0, 1) * np.pi) ** 0.7
    out += creak * 1.6
    write("door-open", normalize(convolve_linear(out, reverb_ir(0.4, 0.08, 6000, False))[:m], -6), quality=3)

    # Closing: a soft thud of the leaf and the latch catching.
    m = int(0.7 * SR)
    t = np.arange(m) / SR
    thud = np.sin(2 * np.pi * 68 * t) * np.exp(-t / 0.07) + lowpass(rng.normal(size=m), 400) * np.exp(-t / 0.03) * 0.6
    out = thud
    add_at(out, bandpass(rng.normal(size=m), 1500, 5500) * np.exp(-t / 0.005) * 0.6, int(0.012 * SR))
    write("door-close", normalize(convolve_linear(out, reverb_ir(0.4, 0.09, 5000, False))[:m], -6), quality=3)


def interface():
    m = int(0.09 * SR)
    t = np.arange(m) / SR
    click = (np.sin(2 * np.pi * 1850 * t) * 0.7 + np.sin(2 * np.pi * 2780 * t) * 0.3) * np.exp(-t / 0.012)
    click += bandpass(rng.normal(size=m), 3000, 9000) * np.exp(-t / 0.0015) * 0.3
    write("ui-click", normalize(click, -6), quality=3)
    m = int(1.1 * SR)
    t = np.arange(m) / SR
    chime = np.zeros(m)
    for f, d, at in [(880, 0.5, 0.0), (1318.5, 0.7, 0.11)]:
        k = int(at * SR)
        tt = t[: m - k]
        bell = (np.sin(2 * np.pi * f * tt) + 0.3 * np.sin(2 * np.pi * f * 2.76 * tt) * np.exp(-tt / 0.08)) * np.exp(-tt / d)
        chime[k:] += bell * np.clip(tt / 0.004, 0, 1)
    write("ui-notice", normalize(chime, -8), quality=3)


def pops():
    """The short sounds of the HUD's lines over people. (No noise and no rng: they do not disturb the rest.)"""
    def notes(name, parts, dur, peak):
        m = int(dur * SR)
        t = np.arange(m) / SR
        out = np.zeros(m)
        for f, decay, at, amp in parts:
            k = int(at * SR)
            tt = t[: m - k]
            bell = (np.sin(2 * np.pi * f * tt) + 0.18 * np.sin(2 * np.pi * f * 3.01 * tt) * np.exp(-tt / 0.03)) * np.exp(-tt / decay)
            out[k:] += amp * bell * np.clip(tt / 0.003, 0, 1)
        out *= np.clip((dur - t) / 0.05, 0, 1)
        write(name, normalize(out, peak), quality=3)

    notes("ui-up", [(659.3, 0.10, 0.0, 0.8), (880.0, 0.16, 0.07, 1.0)], 0.5, -10)
    notes("ui-down", [(440.0, 0.12, 0.0, 1.0), (349.2, 0.18, 0.08, 0.8)], 0.5, -10)
    notes("ui-coin", [(1975.5, 0.05, 0.0, 0.7), (2637.0, 0.14, 0.05, 1.0)], 0.4, -12)
    notes("ui-goal", [(523.3, 0.35, 0.0, 0.8), (659.3, 0.35, 0.10, 0.8), (784.0, 0.4, 0.20, 0.9), (1046.5, 0.6, 0.32, 1.0)], 1.5, -8)
    notes("ui-alert", [(587.3, 0.16, 0.0, 1.0), (587.3, 0.2, 0.18, 0.9)], 0.6, -9)


# ---- music --------------------------------------------------------------------------------------

def note_hz(midi):
    return 440.0 * 2 ** ((midi - 69) / 12)


def keys_voice(f, dur, bright=1.0, trem=0.0):
    """A soft electric-piano/kalimba voice: a few partials, each fading at its own rate."""
    m = int((dur + 2.5) * SR)
    t = np.arange(m) / SR
    x = np.zeros(m)
    for k, (amp, dec) in enumerate([(1.0, 1.6), (0.32 * bright, 0.7), (0.12 * bright, 0.35), (0.05 * bright, 0.18)]):
        detune = 1 + rng.normal(0, 0.0008)
        x += amp * np.sin(2 * np.pi * f * (k + 1) * detune * t) * np.exp(-t / dec)
    x += 0.08 * bright * np.sin(2 * np.pi * f * 4.2 * t) * np.exp(-t / 0.03)  # the tine's knock
    x *= np.clip(t / 0.004, 0, 1)
    if trem:
        x *= 1 - trem * (0.5 + 0.5 * np.sin(2 * np.pi * 4.8 * t))
    release = np.clip((dur + 0.4 - t) / 0.4, 0, 1)
    return x * np.maximum(release, np.exp(-t / 1.2) * 0.0)


def pad_voice(freqs, dur, cutoff):
    m = int((dur + 1.5) * SR)
    t = np.arange(m) / SR
    x = np.zeros(m)
    for f in freqs:
        for k in range(1, 6):
            for det in (-0.003, 0.003):
                x += np.sin(2 * np.pi * f * k * (1 + det) * t + rng.uniform(0, 6.28)) / k ** 1.3
    shape = np.clip(t / 1.2, 0, 1) * np.clip((dur + 1.5 - t) / 1.5, 0, 1)
    return lowpass(x * shape, cutoff)


def music(name, bpm, chords, register, density, bright, trem, reverb, cutoff, seed):
    global rng
    rng = np.random.default_rng(seed)
    beat = 60 / bpm
    bars = len(chords) * 2
    n = int(round(bars * 4 * beat * SR))
    mix = np.zeros((n, 2))
    pads = np.zeros((n, 2))
    for ci, chord in enumerate(chords):
        start = ci * 8 * beat
        root = chord[0]
        tones = [root + i for i in chord[1:]]
        # Pad: the chord held for two bars, low and soft.
        p = pad_voice([note_hz(register - 12 + i) for i in chord[1:4]], 8 * beat, cutoff)
        add_wrapped(pads, pan(p * 0.05, 0), int(start * SR))
        # Bass: the root on the first and the third beat of each bar.
        for b in range(2):
            for beat_in in (0, 2) if rng.random() < 0.7 else (0,):
                bass = keys_voice(note_hz(register - 24 + root), beat * 1.8, bright=0.2)
                add_wrapped(mix, pan(bass * 0.32, -0.1), int((start + (b * 4 + beat_in) * beat) * SR))
        # Melody and arpeggio: chord tones and a pentatonic neighbour, on eighths, sparse.
        pool = sorted(set([register + root + i for i in chord[1:]] + [register + root + i + 12 for i in chord[1:3]]))
        last = pool[len(pool) // 2]
        for eighth in range(16):
            if rng.random() > density * (1.3 if eighth % 2 == 0 else 0.7):
                continue
            # Small steps, mostly.
            options = sorted(pool, key=lambda q: abs(q - last) + rng.uniform(0, 5))
            midi = options[0] if rng.random() < 0.6 else options[min(1, len(options) - 1)]
            last = midi
            vel = rng.uniform(0.5, 0.9) * (1.0 if eighth % 4 == 0 else 0.8)
            v = keys_voice(note_hz(midi), beat * rng.choice([0.5, 1, 1.5, 2]), bright, trem) * vel
            swing = 0.06 * beat if eighth % 2 else 0
            add_wrapped(mix, pan(v * 0.22, rng.uniform(-0.35, 0.35)), int((start + eighth * beat / 2 + swing + rng.normal(0, 0.006)) * SR))
    dry = mix + pads
    wet = convolve_circular(dry, reverb_ir(3.5, reverb, 5000))
    out = dry * 0.7 + wet * 0.5
    write(name, normalize(out, -3), quality=4)


def soft_limit(x, peak_db=-3.5):
    """Peak-normalize with gentle tanh safety headroom so OGG Vorbis encode never clips."""
    peak = np.max(np.abs(x)) + 1e-9
    target = 10 ** (peak_db / 20)
    y = x * (target / peak)
    y = np.tanh(y * 1.05) / np.tanh(1.05) * target
    return np.clip(y, -0.96, 0.96)


# ---- formant speech & voice reactions (Hillenbrand 1995 / Peterson & Barney 1952) ---------------

# Adult-male reference vowel chart (Hz): (F1, F2, F3, F4, B1, B2, B3, B4)
VOWELS = {
    "i":  (342, 2322, 3000, 3650,  60,  90, 140, 220),  # heed
    "e":  (476, 2089, 2691, 3550,  68,  95, 145, 220),  # head / hayed
    "ae": (588, 1952, 2601, 3550,  78, 105, 150, 220),  # had
    "a":  (768, 1333, 2522, 3500,  85, 100, 150, 220),  # hod
    "aw": (652,  997, 2538, 3450,  80,  92, 145, 220),  # hawed
    "o":  (497,  910, 2459, 3400,  72,  88, 140, 220),  # hoed
    "u":  (378,  997, 2343, 3350,  65,  88, 140, 220),  # who'd
    "uh": (550, 1350, 2480, 3500,  75,  95, 145, 220),  # hud / schwa
}

VOICES_PRESET = {
    "fem":   dict(f0=206.0, scale=1.18, f1_scale=1.22, oq=0.63, tilt=0.40, breath=0.095, jitter=0.0055, shimmer=0.020, warmth=0.52, vib_d=0.008, vib_r=5.3),
    "masc":  dict(f0=114.0, scale=1.00, f1_scale=1.00, oq=0.55, tilt=0.33, breath=0.068, jitter=0.0055, shimmer=0.020, warmth=0.66, vib_d=0.008, vib_r=5.1),
    "child": dict(f0=268.0, scale=1.41, f1_scale=1.45, oq=0.64, tilt=0.40, breath=0.085, jitter=0.0050, shimmer=0.018, warmth=0.42, vib_d=0.006, vib_r=5.6),
    "elder": dict(f0=125.0, scale=0.99, f1_scale=0.99, oq=0.61, tilt=0.44, breath=0.115, jitter=0.0125, shimmer=0.032, warmth=0.68, vib_d=0.017, vib_r=4.8),
    "baby":  dict(f0=420.0, scale=1.72, f1_scale=1.76, oq=0.62, tilt=0.36, breath=0.100, jitter=0.0085, shimmer=0.026, warmth=0.35, vib_d=0.014, vib_r=6.4),
}


def _klatt_coeffs(freq, bw, sr=SR):
    r = np.exp(-np.pi * max(20.0, bw) / sr)
    c = -r * r
    b = 2.0 * r * np.cos(2.0 * np.pi * min(sr * 0.44, max(40.0, freq)) / sr)
    a0 = 1.0 - b - c
    return np.array([a0], dtype=np.float64), np.array([1.0, -b, -c], dtype=np.float64)


def _glottal_excitation(f0_arr, voice, breath_arr, tension_arr, local_rng):
    """Rosenberg-B smooth asymmetric glottal flow derivative with jitter, shimmer & breath."""
    n = len(f0_arr)
    t = np.arange(n, dtype=np.float64) / SR
    vib = 1.0 + voice["vib_d"] * np.sin(2.0 * np.pi * voice["vib_r"] * t)
    # Slow band-limited jitter & shimmer walks (eliminates robotic periodicity).
    step = max(1, int(0.008 * SR))
    m = n // step + 2
    j_knots = local_rng.normal(0.0, voice["jitter"], m)
    s_knots = local_rng.normal(0.0, voice["shimmer"], m)
    idx = np.linspace(0, m - 1, n)
    jitter = np.clip(1.0 + np.interp(idx, np.arange(m), j_knots), 0.94, 1.06)
    shimmer = np.clip(1.0 + np.interp(idx, np.arange(m), s_knots), 0.88, 1.12)

    inst_f0 = np.clip(f0_arr * vib * jitter, 55.0, 720.0)
    phase = np.cumsum(inst_f0 / SR) % 1.0

    oq = np.clip(voice["oq"] / np.sqrt(np.maximum(0.4, tension_arr)), 0.36, 0.82)
    tp = oq * 0.72
    g = np.zeros(n, dtype=np.float64)
    open_m = phase < tp
    close_m = (~open_m) & (phase < oq)
    g[open_m] = 0.5 * (1.0 - np.cos(np.pi * phase[open_m] / np.maximum(1e-4, tp[open_m])))
    g[close_m] = np.cos(0.5 * np.pi * (phase[close_m] - tp[close_m]) / np.maximum(1e-4, oq[close_m] - tp[close_m]))

    dg = np.diff(g, prepend=0.0) * (SR / np.maximum(120.0, inst_f0) * 0.08) * shimmer

    # Spectral tilt low-pass (preserves crisp F2/F3 front vowels while staying warm).
    mean_tension = float(np.mean(tension_arr))
    tilt_cut = float(np.clip(4400.0 * mean_tension / max(0.30, voice["tilt"] * 1.9), 1800.0, 7800.0))
    b_t, a_t = signal.butter(1, tilt_cut / (SR * 0.5), btype="low")
    dg = signal.lfilter(b_t, a_t, dg)

    asp = local_rng.normal(0.0, 0.35, n) * breath_arr * (0.45 + 0.55 * g)
    return dg + asp


def _cascade_tract(exc, f1, f2, f3, f4, b1, b2, b3, b4, nasal=None, f1_scale=1.0, warmth=0.55):
    """4-formant Klatt cascade vocal tract processed in 3 ms sub-blocks with continuous IIR state."""
    n = len(exc)
    out = np.zeros(n, dtype=np.float64)
    blk = int(0.003 * SR)  # ~132 samples = 3 ms smooth co-articulation
    zi1 = np.zeros(2); zi2 = np.zeros(2); zi3 = np.zeros(2); zi4 = np.zeros(2); zin = np.zeros(2)
    for start in range(0, n, blk):
        end = min(n, start + blk)
        mid = (start + end) // 2
        chunk = exc[start:end]
        bb1, aa1 = _klatt_coeffs(float(f1[mid]), float(b1[mid]))
        bb2, aa2 = _klatt_coeffs(float(f2[mid]), float(b2[mid]))
        bb3, aa3 = _klatt_coeffs(float(f3[mid]), float(b3[mid]))
        bb4, aa4 = _klatt_coeffs(float(f4[mid]), float(b4[mid]))
        y, zi1 = signal.lfilter(bb1, aa1, chunk, zi=zi1)
        y, zi2 = signal.lfilter(bb2, aa2, y, zi=zi2)
        y, zi3 = signal.lfilter(bb3, aa3, y, zi=zi3)
        y, zi4 = signal.lfilter(bb4, aa4, y, zi=zi4)
        if nasal is not None and float(nasal[mid]) > 0.01:
            nm = float(nasal[mid])
            bbn, aan = _klatt_coeffs(275.0 * f1_scale, 75.0)
            yn, zin = signal.lfilter(bbn, aan, chunk, zi=zin)
            y = y * (1.0 - nm * 0.72) + yn * 1.4 * nm
        out[start:end] = y

    # Gentle chest warmth + soft 6.4 kHz rolloff + DC blocker (preserves F2/F3 vowel definition).
    b_w, a_w = signal.butter(1, 220.0 / (SR * 0.5), btype="low")
    out = out + signal.lfilter(b_w, a_w, out) * (warmth * 0.08)
    b_hp, a_hp = signal.butter(1, 55.0 / (SR * 0.5), btype="high")
    b_lp, a_lp = signal.butter(2, 6400.0 / (SR * 0.5), btype="low")
    out = signal.lfilter(b_lp, a_lp, signal.lfilter(b_hp, a_hp, out))
    return out


def _voice_room(x, wet=0.14):
    if wet <= 0:
        return x
    ir = np.zeros(int(0.05 * SR))
    ir[0] = 1.0
    for d_ms, g in [(11, 0.45), (19, 0.32), (31, 0.22)]:
        ir[int(d_ms * SR / 1000)] = g * wet
    return signal.lfilter(ir, [1.0], x)


def synth_isolated_vowel(voice_key, vowel_sym, dur=0.55, seed=100):
    """Synthesize a clean isolated vowel (also used by measure-audio.py for formant chart verification)."""
    v = VOICES_PRESET[voice_key]
    vt = VOWELS[vowel_sym]
    n = int(dur * SR)
    lrng = np.random.default_rng(seed)
    f0 = np.full(n, v["f0"], dtype=np.float64)
    breath = np.full(n, v["breath"] * 0.65, dtype=np.float64)
    tension = np.ones(n, dtype=np.float64)
    exc = _glottal_excitation(f0, v, breath, tension, lrng)
    f1 = np.full(n, vt[0] * v["f1_scale"])
    f2 = np.full(n, vt[1] * v["scale"])
    f3 = np.full(n, vt[2] * v["scale"])
    f4 = np.full(n, vt[3] * v["scale"])
    b1 = np.full(n, vt[4]); b2 = np.full(n, vt[5]); b3 = np.full(n, vt[6]); b4 = np.full(n, vt[7])
    y = _cascade_tract(exc, f1, f2, f3, f4, b1, b2, b3, b4, warmth=v["warmth"])
    a = int(0.025 * SR); r = int(0.04 * SR)
    y[:a] *= np.linspace(0, 1, a)
    y[-r:] *= np.linspace(1, 0, r)
    return soft_limit(y, -3.5)


def synth_utterance(voice_key, prosody, seed, syllables_override=None):
    """Synthesize an invented-language Hearthish utterance with consonants and emotion-matched prosody."""
    v = VOICES_PRESET[voice_key]
    lrng = np.random.default_rng(seed)

    warm_onsets = ["m", "n", "l", "r", "v", "w", "y", "h", "b", "d", "g", "p", "t", "k", "s", "f", "sh", "", ""]
    crisp_onsets = ["k", "t", "p", "d", "g", "b", "s", "sh", "r", "n", "m", "f"]
    codas = ["", "", "", "", "n", "m", "l", "r", "s"]
    vpool = (["i", "e", "a", "ae", "o", "e", "i", "a"] if prosody in ("cheerful", "surprised")
             else ["o", "u", "aw", "uh", "a", "o", "uh"] if prosody in ("sad", "tender")
             else ["a", "o", "e", "u", "i", "aw", "uh", "a", "e", "o"])

    cfg = {
        "neutral":  dict(n=(6, 8), rate=1.00, gain=0.95, breath=1.00, tension=1.00, peak=-5.0),
        "question": dict(n=(5, 7), rate=1.00, gain=0.98, breath=1.00, tension=1.02, peak=-4.8),
        "angry":    dict(n=(4, 5), rate=1.26, gain=1.28, breath=0.65, tension=1.45, peak=-3.0),
        "sad":      dict(n=(5, 7), rate=0.76, gain=0.74, breath=1.55, tension=0.65, peak=-8.0),
        "cheerful": dict(n=(6, 8), rate=1.10, gain=1.08, breath=0.95, tension=1.08, peak=-4.2),
        "tender":   dict(n=(5, 6), rate=0.84, gain=0.82, breath=1.55, tension=0.72, peak=-7.0),
        "gossip":   dict(n=(6, 8), rate=1.18, gain=0.74, breath=2.10, tension=0.80, peak=-8.5),
    }[prosody]

    count = syllables_override if syllables_override else int(lrng.integers(cfg["n"][0], cfg["n"][1] + 1))
    onsets = crisp_onsets if prosody == "angry" else warm_onsets

    # Build timeline arrays at SR.
    specs = []
    word_left = int(lrng.integers(1, 4))
    prev_v = ""
    for i in range(count):
        frac = i / max(1, count - 1)
        last = (i == count - 1)
        stressed = (word_left == 1 and not last) or (i == 0 and count <= 3) or (last and prosody in ("question", "angry"))
        on = str(lrng.choice(onsets))
        if i == 0 and prosody in ("tender", "sad") and on in ("s", "sh", "k"):
            on = "m"
        vw = str(lrng.choice(vpool))
        if vw == prev_v:
            vw = str(lrng.choice(vpool))
        prev_v = vw
        glide = None
        if (stressed or last) and lrng.random() < 0.25:
            glide = {"a": "i", "e": "i", "o": "u", "aw": "i"}.get(vw)
        coda = str(lrng.choice(codas)) if (last or word_left <= 1) and lrng.random() < 0.42 else ""
        base_dur = float(lrng.uniform(0.165, 0.215) if stressed else lrng.uniform(0.115, 0.155))
        if last:
            base_dur *= {"sad": 1.40, "tender": 1.32, "question": 1.26, "angry": 0.90}.get(prosody, 1.20)
        dur = base_dur / cfg["rate"]
        pause = 0.0
        if not last:
            word_left -= 1
            if word_left <= 0:
                word_left = int(lrng.integers(2, 4))
                pause = float(lrng.uniform(0.08, 0.15) if prosody == "sad" else lrng.uniform(0.03, 0.06) if prosody == "angry" else lrng.uniform(0.05, 0.11))
            else:
                pause = 0.015

        j = float(lrng.uniform(-0.025, 0.025))
        if prosody == "question":
            if last:
                p = (0.98 + j, 1.18 + j, 1.42 + j)
            elif frac > 0.72:
                p = (0.96 + j, 1.05 + j, 1.10 + j)
            else:
                p = (1.02 + j, 1.09 + j, 1.00 + j) if stressed else (0.97 + j, 1.00 + j, 0.96 + j)
        elif prosody == "angry":
            p = (1.26 + j, 1.32 + j, 1.02 + j) if last else ((1.24 + j, 1.35 + j, 1.13 + j) if stressed else (1.14 + j, 1.19 + j, 1.10 + j))
        elif prosody == "sad":
            dec = 1.04 - 0.28 * frac
            p = (dec + 0.01, dec - 0.02, max(0.68, dec - 0.12)) if last else (dec + 0.03, dec + 0.01, dec - 0.03)
        elif prosody == "cheerful":
            w = 1.08 + 0.09 * np.sin(frac * np.pi * 2.2)
            p = (1.08 + j, 1.24 + j, 1.15 + j) if last else ((w + j, w + 0.15 + j, w + 0.03 + j) if stressed else (w - 0.04, w + 0.02, w - 0.05))
        elif prosody == "tender":
            w = 0.97 - 0.07 * frac
            p = (w + 0.03, w + 0.06, w - 0.04) if last else (w, w + 0.06, w + 0.01)
        elif prosody == "gossip":
            p = (1.00 + j, 1.13 + j, 1.19 + j) if last else ((1.03 + j, 1.11 + j, 1.02 + j) if stressed else (0.97, 1.01, 0.98))
        else:
            bl = 1.06 - 0.15 * frac
            p = (bl + 0.02 + j, bl - 0.01 + j, max(0.80, bl - 0.10 + j)) if last else ((bl + j, bl + 0.09 + j, bl + 0.01 + j) if stressed else (bl - 0.02, bl + 0.02, bl - 0.03))
        loud = (1.0 if stressed else 0.78) * (0.68 if last and prosody == "sad" else 1.12 if last and prosody == "angry" else 1.0)
        specs.append((on, vw, glide, coda, dur, pause, p, loud))

    total_sec = sum(s[4] + s[5] for s in specs) + 0.14
    n = int(total_sec * SR)
    f0_arr = np.full(n, v["f0"], dtype=np.float64)
    f1_arr = np.full(n, 550.0 * v["f1_scale"]); f2_arr = np.full(n, 1350.0 * v["scale"])
    f3_arr = np.full(n, 2480.0 * v["scale"]); f4_arr = np.full(n, 3500.0 * v["scale"])
    b1_arr = np.full(n, 85.0); b2_arr = np.full(n, 105.0); b3_arr = np.full(n, 150.0); b4_arr = np.full(n, 225.0)
    amp_arr = np.zeros(n, dtype=np.float64)
    breath_arr = np.full(n, v["breath"] * cfg["breath"], dtype=np.float64)
    tension_arr = np.full(n, cfg["tension"], dtype=np.float64)
    nasal_arr = np.zeros(n, dtype=np.float64)
    fric_buf = np.zeros(n, dtype=np.float64)

    def _smooth(u):
        u = np.clip(u, 0.0, 1.0)
        return u * u * (3.0 - 2.0 * u)

    cur = int(0.03 * SR)
    for on, vw, glide, coda, dur, pause, (ps, pp, pe), loud in specs:
        vt = VOWELS[vw]
        gt = VOWELS[glide] if glide else vt
        vf1, vf2, vf3, vf4 = vt[0] * v["f1_scale"], vt[1] * v["scale"], vt[2] * v["scale"], vt[3] * v["scale"]
        gf1, gf2, gf3, gf4 = gt[0] * v["f1_scale"], gt[1] * v["scale"], gt[2] * v["scale"], gt[3] * v["scale"]
        syl_n = max(128, int(dur * SR))
        on_n = 0 if not on else min(syl_n // 3, int((0.056 if on in ("s", "sh", "f", "v") else 0.048) * SR))
        co_n = 0 if not coda else min(syl_n // 4, int(0.044 * SR))
        vw_n = max(96, syl_n - on_n - co_n)

        # Onset consonant
        if on_n > 0 and cur + on_n < n:
            u = np.linspace(0, 1, on_n)
            sl = slice(cur, cur + on_n)
            f0_arr[sl] = v["f0"] * ps
            if on in ("p", "t", "k"):
                # Stop closure + burst + brief aspiration
                burst_i = int(on_n * 0.58); asp_i = int(on_n * 0.76)
                cf = {"p": 900.0, "t": 3600.0, "k": 2100.0}[on]
                noise = bandpass(lrng.normal(size=on_n), cf * 0.6, min(9000.0, cf * 1.5))
                env_b = np.zeros(on_n)
                env_b[burst_i:asp_i] = np.sin(np.linspace(0, np.pi, max(1, asp_i - burst_i))) * 0.45
                env_b[asp_i:] = np.linspace(0.28, 0.08, max(1, on_n - asp_i))
                fric_buf[sl] += noise * env_b * loud * cfg["gain"]
                f1_arr[sl] = vf1; f2_arr[sl] = vf2; f3_arr[sl] = vf3; f4_arr[sl] = vf4
            elif on in ("b", "d", "g"):
                burst_i = int(on_n * 0.68)
                amp_arr[cur:cur + burst_i] = 0.22 * loud
                nasal_arr[cur:cur + burst_i] = 0.70
                f1_arr[cur:cur + burst_i] = 230.0; f2_arr[cur:cur + burst_i] = 950.0 * v["scale"]
                t2 = _smooth(np.linspace(0, 1, max(1, on_n - burst_i)))
                loc2 = {"b": 850.0, "d": 1720.0, "g": min(2300.0, vf2 * 1.12)}[on] * v["scale"]
                amp_arr[cur + burst_i:cur + on_n] = (0.35 + 0.55 * t2) * loud
                f1_arr[cur + burst_i:cur + on_n] = 260.0 + (vf1 - 260.0) * t2
                f2_arr[cur + burst_i:cur + on_n] = loc2 + (vf2 - loc2) * t2
                f3_arr[sl] = vf3; f4_arr[sl] = vf4
            elif on in ("s", "sh", "f", "v"):
                lo, hi, g = {"s": (4200, 7800, 0.24), "sh": (2200, 4800, 0.26), "f": (2000, 6800, 0.16), "v": (1800, 5600, 0.14)}[on]
                fric_buf[sl] += bandpass(lrng.normal(size=on_n), lo, hi) * np.sin(u * np.pi) * g * loud * cfg["gain"]
                if on == "v":
                    amp_arr[sl] = 0.52 * np.sin(u * np.pi) * loud
                    nasal_arr[sl] = 0.35
                f1_arr[sl] = vf1; f2_arr[sl] = vf2; f3_arr[sl] = vf3; f4_arr[sl] = vf4
            elif on == "h":
                fric_buf[sl] += bandpass(lrng.normal(size=on_n), 450, 3400) * np.sin(u * np.pi) * 0.22 * loud * cfg["gain"]
                f1_arr[sl] = vf1; f2_arr[sl] = vf2; f3_arr[sl] = vf3; f4_arr[sl] = vf4
            elif on in ("m", "n"):
                amp_arr[sl] = 0.72 * np.sqrt(np.clip(u / 0.25, 0, 1)) * loud
                nasal_arr[sl] = 0.82
                f1_arr[sl] = 270.0 * v["f1_scale"]
                f2_arr[sl] = (1050.0 if on == "m" else 1650.0) * v["scale"]
                f3_arr[sl] = 2350.0 * v["scale"]; f4_arr[sl] = 3400.0 * v["scale"]
            else:  # l, r, w, y
                t_g = _smooth(u)
                cf1 = {"w": 320, "y": 300, "l": 360, "r": 420}[on] * v["f1_scale"]
                cf2 = {"w": 720, "y": 2250, "l": 1050, "r": 1280}[on] * v["scale"]
                cf3 = (1680 if on == "r" else 2550) * v["scale"]
                amp_arr[sl] = (0.55 + 0.45 * t_g) * loud
                f1_arr[sl] = cf1 + (vf1 - cf1) * t_g
                f2_arr[sl] = cf2 + (vf2 - cf2) * t_g
                f3_arr[sl] = cf3 + (vf3 - cf3) * t_g
                f4_arr[sl] = vf4
            cur += on_n

        # Vowel nucleus
        if cur + vw_n < n:
            u = np.linspace(0, 1, vw_n)
            sl = slice(cur, cur + vw_n)
            p_curve = np.where(u < 0.38, ps + (pp - ps) * _smooth(u / 0.38), pp + (pe - pp) * _smooth((u - 0.38) / 0.62))
            f0_arr[sl] = v["f0"] * p_curve
            gu = _smooth(np.clip((u - 0.35) / 0.55, 0, 1)) if glide else np.zeros(vw_n)
            tf1 = vf1 + (gf1 - vf1) * gu
            tf2 = vf2 + (gf2 - vf2) * gu
            tf3 = vf3 + (gf3 - vf3) * gu
            tf4 = vf4 + (gf4 - vf4) * gu
            # Smooth co-articulation from onset consonant over first 30 ms
            if on:
                tr = min(vw_n // 3, int(0.030 * SR))
                tu = _smooth(np.linspace(0, 1, tr))
                l1 = min(vf1, 300.0) if on in ("p", "b", "m", "t", "d", "n", "k", "g") else vf1
                l2 = (850.0 if on in ("p", "b", "m", "w", "f", "v") else 1720.0 if on in ("t", "d", "n", "s", "l") else vf2) * v["scale"]
                tf1[:tr] = l1 + (tf1[:tr] - l1) * tu
                tf2[:tr] = l2 + (tf2[:tr] - l2) * tu
            f1_arr[sl] = tf1; f2_arr[sl] = tf2; f3_arr[sl] = tf3; f4_arr[sl] = tf4
            b1_arr[sl] = vt[4] * (1.0 + v["breath"] * cfg["breath"])
            b2_arr[sl] = vt[5]; b3_arr[sl] = vt[6]; b4_arr[sl] = vt[7]
            att = np.clip(np.arange(vw_n) / max(1, int(0.018 * SR)), 0, 1)
            rel = np.clip(np.arange(vw_n - 1, -1, -1) / max(1, int(0.026 * SR)), 0, 1)
            amp_arr[sl] = np.sqrt(att * rel) * loud
            cur += vw_n

        # Coda consonant
        if co_n > 0 and cur + co_n < n:
            u = np.linspace(0, 1, co_n)
            sl = slice(cur, cur + co_n)
            f0_arr[sl] = v["f0"] * pe
            if coda == "s":
                fric_buf[sl] += bandpass(lrng.normal(size=co_n), 4200, 7800) * np.sin(u * np.pi) * 0.20 * loud * cfg["gain"]
            elif coda in ("m", "n"):
                amp_arr[sl] = 0.62 * np.sqrt(np.clip((1.0 - u) / 0.35, 0, 1)) * loud
                nasal_arr[sl] = 0.80
                f1_arr[sl] = 270.0 * v["f1_scale"]; f2_arr[sl] = (1050.0 if coda == "m" else 1650.0) * v["scale"]
                f3_arr[sl] = 2350.0 * v["scale"]; f4_arr[sl] = 3400.0 * v["scale"]
            else:  # l, r
                t_g = _smooth(u)
                amp_arr[sl] = 0.68 * (1.0 - 0.5 * u) * loud
                f1_arr[sl] = gf1 + (380.0 * v["f1_scale"] - gf1) * t_g
                f2_arr[sl] = gf2 + (1150.0 * v["scale"] - gf2) * t_g
                f3_arr[sl] = gf3 + ((1680.0 if coda == "r" else 2550.0) * v["scale"] - gf3) * t_g
                f4_arr[sl] = gf4
            cur += co_n

        cur += int(pause * SR)

    exc = _glottal_excitation(f0_arr, v, breath_arr, tension_arr, lrng) * amp_arr * cfg["gain"]
    voiced = _cascade_tract(exc, f1_arr, f2_arr, f3_arr, f4_arr, b1_arr, b2_arr, b3_arr, b4_arr, nasal=nasal_arr, f1_scale=v["f1_scale"], warmth=v["warmth"])
    mix = _voice_room(voiced + fric_buf * 0.55, wet=0.14)
    return soft_limit(mix, cfg["peak"])


def voices():
    """Synthesize representative Hearthish spoken-language clips across prosodies, voices, and turn-taking."""
    clips = [
        ("voice-neutral-fem",  "fem",   "neutral",  101),
        ("voice-neutral-masc", "masc",  "neutral",  102),
        ("voice-question-fem", "fem",   "question", 103),
        ("voice-question-masc","masc",  "question", 104),
        ("voice-angry-masc",   "masc",  "angry",    105),
        ("voice-angry-fem",    "fem",   "angry",    106),
        ("voice-sad-fem",      "fem",   "sad",      107),
        ("voice-sad-masc",     "masc",  "sad",      108),
        ("voice-cheerful-fem", "fem",   "cheerful", 109),
        ("voice-tender-masc",  "masc",  "tender",   110),
        ("voice-gossip-fem",   "fem",   "gossip",   111),
        ("voice-child-bright", "child", "cheerful", 112),
        ("voice-elder-warm",   "elder", "neutral",  113),
    ]
    for name, vk, pros, seed in clips:
        write(name, synth_utterance(vk, pros, seed), quality=4)

    # Two-person turn-taking duet: feminine question -> natural gap -> masculine warm reply -> feminine cheerful follow-up.
    q = synth_utterance("fem", "question", 201, syllables_override=6)
    gap1 = np.zeros(int(0.32 * SR))
    ans = synth_utterance("masc", "neutral", 202, syllables_override=7)
    gap2 = np.zeros(int(0.28 * SR))
    rep = synth_utterance("fem", "cheerful", 203, syllables_override=5)
    duet = np.concatenate([q, gap1, ans, gap2, rep])
    write("voice-duet-turns", soft_limit(duet, -3.5), quality=4)


def reactions():
    """Synthesize all 10 non-verbal voice reactions: laugh, giggle, sigh, gasp, sob, yawn, hum, grumble, baby cry, baby coo."""
    def _laugh(name, vk, giggle, seed):
        v = VOICES_PRESET[vk]
        lrng = np.random.default_rng(seed)
        bouts = 6 if giggle else 5
        p_dur = 0.095 if giggle else 0.155
        g_dur = 0.050 if giggle else 0.068
        total = bouts * (p_dur + g_dur) + 0.18
        n = int(total * SR)
        f0 = np.full(n, v["f0"]); amp = np.zeros(n); asp = np.zeros(n)
        vt = VOWELS["i" if giggle else "a"]
        f1 = np.full(n, vt[0] * v["f1_scale"]); f2 = np.full(n, vt[1] * v["scale"])
        f3 = np.full(n, vt[2] * v["scale"]); f4 = np.full(n, vt[3] * v["scale"])
        b1 = np.full(n, vt[4] * 1.15); b2 = np.full(n, vt[5]); b3 = np.full(n, vt[6]); b4 = np.full(n, vt[7])
        cur = int(0.02 * SR)
        for b in range(bouts):
            frac = b / max(1, bouts - 1)
            f0_b = v["f0"] * ((1.42 - 0.18 * frac) if giggle else (1.28 - 0.30 * frac))
            loud = 1.0 - 0.34 * frac
            p_n = int(p_dur * SR); h_n = min(p_n // 3, int(0.032 * SR)); g_n = int(g_dur * SR)
            if cur + h_n < n:
                asp[cur:cur + h_n] = 0.55 * loud * np.sin(np.linspace(0, np.pi, h_n))
            cur += h_n
            v_n = p_n - h_n
            if cur + v_n < n:
                u = np.linspace(0, 1, v_n)
                f0[cur:cur + v_n] = f0_b * (1.06 - 0.16 * u + (0.14 * u if giggle and b == bouts - 1 else 0.0))
                amp[cur:cur + v_n] = np.sin((u ** 0.7) * np.pi) * loud
            cur += v_n
            if cur + g_n < n:
                asp[cur:cur + g_n] = 0.08 * loud
            cur += g_n
        exc = _glottal_excitation(f0, v, np.full(n, 0.22), np.full(n, 1.06), lrng) * amp + lrng.normal(0, 0.28, n) * asp
        y = _voice_room(_cascade_tract(exc, f1, f2, f3, f4, b1, b2, b3, b4, warmth=v["warmth"]), 0.16)
        write(name, soft_limit(y, -4.0), quality=4)

    _laugh("react-laugh-fem", "fem", False, 301)
    _laugh("react-laugh-masc", "masc", False, 302)
    _laugh("react-giggle", "fem", True, 303)

    # Sigh: soft inhale then long falling breathy exhale.
    v = VOICES_PRESET["fem"]; lrng = np.random.default_rng(304)
    n = int(1.20 * SR); inh = int(0.18 * SR)
    u = np.linspace(0, 1, n - inh)
    f0 = np.full(n, v["f0"]); f0[inh:] = v["f0"] * (1.02 - 0.36 * (u ** 0.8))
    vt = VOWELS["uh"]
    f1 = np.full(n, vt[0] * v["f1_scale"]); f1[inh:] *= (1.05 - 0.15 * u)
    f2 = np.full(n, vt[1] * v["scale"]); f3 = np.full(n, vt[2] * v["scale"]); f4 = np.full(n, vt[3] * v["scale"])
    amp = np.zeros(n); amp[inh:] = np.sin(np.minimum(1.0, u * 1.35) * np.pi) * np.exp(-u * 1.1)
    air = np.zeros(n); air[:inh] = 0.20 * np.sin(np.linspace(0, np.pi, inh)); air[inh:] = 0.55 * np.sin((u ** 0.65) * np.pi) * np.exp(-u * 0.7)
    exc = _glottal_excitation(f0, v, np.full(n, 0.45), np.full(n, 0.62), lrng) * amp * 0.65 + lrng.normal(0, 0.30, n) * air
    y = _voice_room(_cascade_tract(exc, f1, f2, f3, f4, np.full(n, 130.0), np.full(n, 150.0), np.full(n, 195.0), np.full(n, 250.0), warmth=v["warmth"]), 0.18)
    write("react-sigh", soft_limit(y, -7.0), quality=4)

    # Gasp: sharp rising breathy intake with sudden catch.
    v = VOICES_PRESET["fem"]; lrng = np.random.default_rng(305)
    n = int(0.42 * SR); u = np.linspace(0, 1, n)
    env_g = (np.sin(np.minimum(1.0, u * 1.15) * np.pi) ** 0.7) * np.where(u > 0.80, np.maximum(0.0, (1.0 - u) / 0.20), 1.0)
    vt = VOWELS["a"]
    f0 = v["f0"] * (1.10 + 0.48 * u)
    exc = (_glottal_excitation(f0, v, np.full(n, 0.60), np.full(n, 1.15), lrng) * 0.45 + lrng.normal(0, 0.36, n) * 0.85) * env_g
    y = _voice_room(_cascade_tract(exc, np.full(n, vt[0] * v["f1_scale"] * 1.05), np.full(n, vt[1] * v["scale"]), np.full(n, vt[2] * v["scale"]), np.full(n, vt[3] * v["scale"]),
                                   np.full(n, 135.0), np.full(n, 155.0), np.full(n, 195.0), np.full(n, 250.0), warmth=v["warmth"]), 0.15)
    write("react-gasp", soft_limit(y, -5.5), quality=4)

    # Sob: 3 trembling sniff-wail cycles with 6.5 Hz vocal tremor & falling pitch.
    v = VOICES_PRESET["fem"]; lrng = np.random.default_rng(306)
    cyc = 3; hitch_n = int(0.16 * SR); wail_n = int(0.42 * SR); rest_n = int(0.07 * SR)
    n = cyc * (hitch_n + wail_n + rest_n) + int(0.14 * SR)
    f0 = np.full(n, v["f0"]); amp = np.zeros(n); air = np.zeros(n); nasal = np.full(n, 0.28)
    vt = VOWELS["uh"]
    f1 = np.full(n, vt[0] * v["f1_scale"]); f2 = np.full(n, vt[1] * v["scale"] * 0.92)
    f3 = np.full(n, vt[2] * v["scale"]); f4 = np.full(n, vt[3] * v["scale"])
    cur = int(0.02 * SR)
    for c in range(cyc):
        air[cur:cur + hitch_n] = 0.42 * np.sin(np.linspace(0, np.pi, hitch_n))
        cur += hitch_n
        u = np.linspace(0, 1, wail_n); t = np.arange(wail_n) / SR
        f0[cur:cur + wail_n] = v["f0"] * (1.18 - 0.36 * u) * (1.0 + 0.045 * np.sin(2.0 * np.pi * 6.5 * t))
        amp[cur:cur + wail_n] = np.sin((u ** 0.65) * np.pi) * (1.0 - 0.14 * c)
        f1[cur:cur + wail_n] *= (0.95 - 0.10 * u)
        cur += wail_n + rest_n
    exc = _glottal_excitation(f0, v, np.full(n, 0.30), np.full(n, 0.85), lrng) * amp + lrng.normal(0, 0.28, n) * air
    y = _voice_room(_cascade_tract(exc, f1, f2, f3, f4, np.full(n, 105.0), np.full(n, 125.0), np.full(n, 175.0), np.full(n, 235.0), nasal=nasal, f1_scale=v["f1_scale"], warmth=v["warmth"]), 0.18)
    write("react-sob", soft_limit(y, -5.5), quality=4)

    # Yawn: wide slow stretching /aw/ -> /a/ -> /uh/ with falling gentle groan.
    v = VOICES_PRESET["masc"]; lrng = np.random.default_rng(307)
    n = int(1.50 * SR); u = np.linspace(0, 1, n); stretch = np.sin(u * np.pi)
    va, vaw = VOWELS["a"], VOWELS["aw"]
    f0 = v["f0"] * (0.96 + 0.24 * np.sin(u * np.pi * 0.9) - 0.32 * (u ** 1.6))
    f1 = (vaw[0] * 0.85 + (va[0] * 1.12 - vaw[0] * 0.85) * stretch) * v["f1_scale"]
    f2 = (vaw[1] + (va[1] * 0.92 - vaw[1]) * stretch) * v["scale"]
    f3 = np.full(n, va[2] * v["scale"]); f4 = np.full(n, va[3] * v["scale"])
    env_y = stretch ** 0.75
    exc = (_glottal_excitation(f0, v, np.full(n, 0.42), np.full(n, 0.70), lrng) * 0.80 + lrng.normal(0, 0.26, n) * 0.35) * env_y
    y = _voice_room(_cascade_tract(exc, f1, f2, f3, f4, np.full(n, 118.0), np.full(n, 135.0), np.full(n, 185.0), np.full(n, 245.0), warmth=v["warmth"]), 0.16)
    write("react-yawn", soft_limit(y, -6.0), quality=4)

    # Hum: warm closed-lip 4-note pentatonic melody.
    v = VOICES_PRESET["fem"]; lrng = np.random.default_rng(308)
    notes = [1.0, 1.122, 1.260, 1.059]; nd = 0.38
    n = int((len(notes) * nd + 0.18) * SR); t = np.arange(n) / SR
    f0 = np.zeros(n)
    for i in range(n):
        pos = t[i] / nd; ni = min(len(notes) - 1, int(pos)); nxt = min(len(notes) - 1, ni + 1); nf = pos - ni
        r = notes[ni] + (notes[nxt] - notes[ni]) * (max(0.0, (nf - 0.78) / 0.22) ** 2 * (3 - 2 * max(0.0, (nf - 0.78) / 0.22))) if nf > 0.78 else notes[ni]
        f0[i] = v["f0"] * 1.05 * r
    env_h = np.clip(t / 0.06, 0, 1) * np.clip((n / SR - t) / 0.15, 0, 1)
    exc = _glottal_excitation(f0, v, np.full(n, 0.06), np.full(n, 0.78), lrng) * env_h
    y = _voice_room(_cascade_tract(exc, np.full(n, 280.0 * v["f1_scale"]), np.full(n, 1080.0 * v["scale"]), np.full(n, 2250.0 * v["scale"]), np.full(n, 3300.0 * v["scale"]),
                                   np.full(n, 70.0), np.full(n, 140.0), np.full(n, 220.0), np.full(n, 280.0), nasal=np.full(n, 0.85), f1_scale=v["f1_scale"], warmth=v["warmth"]), 0.18)
    write("react-hum", soft_limit(y, -7.0), quality=4)

    # Grumble: low muttered two-pulse "hmm-mrr" with rougher fold closure.
    v = VOICES_PRESET["masc"]; lrng = np.random.default_rng(309)
    n = int(0.76 * SR); u = np.linspace(0, 1, n)
    bump = np.where(u < 0.42, np.sin(u / 0.42 * np.pi), 0.85 * np.sin((u - 0.42) / 0.58 * np.pi))
    f0 = v["f0"] * (0.86 - 0.16 * u + 0.06 * bump)
    vt = VOWELS["uh"]
    nasal = np.where(u < 0.35, 0.65, 0.35)
    exc = _glottal_excitation(f0, v, np.full(n, 0.10), np.full(n, 1.25), lrng) * bump
    y = _voice_room(_cascade_tract(exc, np.full(n, vt[0] * 0.82 * v["f1_scale"]), np.full(n, vt[1] * 0.88 * v["scale"]), np.full(n, vt[2] * v["scale"]), np.full(n, vt[3] * v["scale"]),
                                   np.full(n, 90.0), np.full(n, 120.0), np.full(n, 180.0), np.full(n, 240.0), nasal=nasal, f1_scale=v["f1_scale"], warmth=v["warmth"]), 0.14)
    write("react-grumble", soft_limit(y, -5.5), quality=4)

    # Baby cry: infant vocal tract (420 Hz, 1.72x formants) arched wail cycles + catch-breaths.
    v = VOICES_PRESET["baby"]; lrng = np.random.default_rng(310)
    wails = 3; w_n = int(0.66 * SR); b_n = int(0.22 * SR)
    n = wails * (w_n + b_n) + int(0.14 * SR)
    f0 = np.full(n, v["f0"]); amp = np.zeros(n); air = np.zeros(n)
    vt = VOWELS["ae"]
    f1 = np.full(n, vt[0] * 0.96 * v["f1_scale"]); f2 = np.full(n, vt[1] * 0.95 * v["scale"])
    f3 = np.full(n, vt[2] * v["scale"]); f4 = np.full(n, vt[3] * v["scale"])
    cur = int(0.02 * SR)
    for _ in range(wails):
        u = np.linspace(0, 1, w_n); t = np.arange(w_n) / SR
        su1 = (np.clip(u / 0.22, 0, 1) ** 2) * (3 - 2 * np.clip(u / 0.22, 0, 1))
        su2 = (np.clip((u - 0.22) / 0.78, 0, 1) ** 2) * (3 - 2 * np.clip((u - 0.22) / 0.78, 0, 1))
        arc = np.where(u < 0.22, 0.92 + 0.26 * su1, 1.18 - 0.30 * su2)
        f0[cur:cur + w_n] = v["f0"] * arc * (1.0 + 0.022 * np.sin(2.0 * np.pi * 6.8 * t))
        amp[cur:cur + w_n] = np.minimum(1.0, u / 0.10) * np.minimum(1.0, (1.0 - u) / 0.15)
        cur += w_n
        air[cur:cur + b_n] = 0.26 * np.sin(np.linspace(0, np.pi, b_n))
        cur += b_n
    exc = _glottal_excitation(f0, v, np.full(n, 0.12), np.full(n, 1.18), lrng) * amp + lrng.normal(0, 0.25, n) * air
    y = _voice_room(_cascade_tract(exc, f1, f2, f3, f4, np.full(n, 110.0), np.full(n, 140.0), np.full(n, 200.0), np.full(n, 280.0), nasal=np.full(n, 0.14), f1_scale=v["f1_scale"], warmth=v["warmth"]), 0.18)
    write("react-baby-cry", soft_limit(y, -4.5), quality=4)

    # Baby coo: warm gentle infant melodic "oo-aa ... goo" glides.
    v = VOICES_PRESET["baby"]; lrng = np.random.default_rng(311)
    n = int(1.25 * SR); f0 = np.full(n, v["f0"]); amp = np.zeros(n)
    vu, va = VOWELS["u"], VOWELS["a"]
    f1 = np.full(n, vu[0] * v["f1_scale"]); f2 = np.full(n, vu[1] * v["scale"])
    f3 = np.full(n, vu[2] * v["scale"]); f4 = np.full(n, vu[3] * v["scale"])
    for start_s, dur_s, plo, phi, open_up in [(0.06, 0.44, 0.90, 1.18, True), (0.64, 0.42, 0.96, 1.24, False)]:
        s0 = int(start_s * SR); ln = int(dur_s * SR)
        u = np.linspace(0, 1, ln); g = (u * u * (3 - 2 * u)) if open_up else (1.0 - u * u * (3 - 2 * u))
        f1[s0:s0 + ln] = (vu[0] + (va[0] - vu[0]) * g) * v["f1_scale"]
        f2[s0:s0 + ln] = (vu[1] + (va[1] - vu[1]) * g) * v["scale"]
        f3[s0:s0 + ln] = (vu[2] + (va[2] - vu[2]) * g) * v["scale"]
        f4[s0:s0 + ln] = (vu[3] + (va[3] - vu[3]) * g) * v["scale"]
        f0[s0:s0 + ln] = v["f0"] * 0.95 * (plo + (phi - plo) * np.sin(u * np.pi * 0.85))
        amp[s0:s0 + ln] = np.sin(u * np.pi)
    exc = _glottal_excitation(f0, v, np.full(n, 0.16), np.full(n, 0.72), lrng) * amp
    y = _voice_room(_cascade_tract(exc, f1, f2, f3, f4, np.full(n, 98.0), np.full(n, 125.0), np.full(n, 180.0), np.full(n, 255.0), warmth=v["warmth"]), 0.18)
    write("react-baby-coo", soft_limit(y, -6.0), quality=4)


# ---- 30 physically-modeled activity sounds ------------------------------------------------------

def _pluck_string(freq, dur, bright=0.65, damping=0.996, lrng=None):
    """Karplus-Strong plucked acoustic guitar / harp string with warm wooden body filter."""
    lrng = lrng or rng
    n = int(dur * SR)
    delay = max(2, int(round(SR / freq)))
    # Filtered burst excitation (warm finger pluck rather than harsh white noise).
    exc = lrng.normal(0.0, 1.0, delay)
    b_e, a_e = signal.butter(1, min(0.9, (1200 + 4000 * bright) / (SR * 0.5)), btype="low")
    buf = signal.lfilter(b_e, a_e, exc)
    buf -= np.mean(buf)
    out = np.zeros(n, dtype=np.float64)
    # Fast vectorized Karplus-Strong by delay-period blocks.
    pos = 0
    while pos < n:
        k = min(delay, n - pos)
        out[pos:pos + k] = buf[:k]
        # Two-point averaging low-pass + damping per period.
        nxt = np.empty_like(buf)
        nxt[0] = damping * (0.5 * buf[0] + 0.5 * buf[-1])
        nxt[1:] = damping * (0.5 * buf[1:] + 0.5 * buf[:-1])
        buf = nxt
        pos += k
    # Gentle acoustic guitar body resonance (~110 Hz air mode + ~230 Hz top plate).
    b1, a1 = _klatt_coeffs(112.0, 45.0)
    b2, a2 = _klatt_coeffs(235.0, 75.0)
    body = signal.lfilter(b1, a1, out) * 0.18 + signal.lfilter(b2, a2, out) * 0.12
    env_end = np.clip(np.arange(n - 1, -1, -1) / max(1, int(0.08 * SR)), 0, 1)
    return (out + body) * env_end


def _modal_ring(modes, dur, decay_scale=1.0, strike_ms=2.0, lrng=None):
    """Sum of exponentially decaying modal partials (metal, ceramic, coins, wood)."""
    lrng = lrng or rng
    n = int(dur * SR)
    t = np.arange(n, dtype=np.float64) / SR
    y = np.zeros(n, dtype=np.float64)
    for freq, amp, dec in modes:
        y += amp * np.sin(2.0 * np.pi * freq * t + lrng.uniform(0, 6.28)) * np.exp(-t / max(0.004, dec * decay_scale))
    att = np.clip(t / (strike_ms / 1000.0), 0, 1)
    rel = np.clip((dur - t) / 0.04, 0, 1)
    return y * att * rel


def activities():
    """Synthesize 30 distinct household & town activity sounds into game/audio/act-*.ogg."""
    lrng = np.random.default_rng(20261229)
    room_sm = reverb_ir(0.35, 0.08, 5500, stereo=False)
    bath_ir = reverb_ir(0.55, 0.16, 7000, stereo=False)

    # 1. act-pan: sizzling frying pan
    n = int(3.2 * SR); t = np.arange(n) / SR
    sizzle = shaped_noise(n, lambda f: band(2200, 10500, 1.2)(f)) * (0.65 + 0.35 * np.sin(2 * np.pi * 0.7 * t))
    warm = shaped_noise(n, lambda f: band(350, 1800, 1.2)(f) * pink(f)) * 0.25
    pops = np.zeros(n)
    for _ in range(180):
        at = int(lrng.uniform(0.05, 3.05) * SR)
        m = int(lrng.uniform(0.006, 0.022) * SR); tt = np.arange(m) / SR
        p = bandpass(lrng.normal(size=m), 1800, 8500) * np.exp(-tt / lrng.uniform(0.002, 0.007))
        add_at(pops, p * lrng.uniform(0.3, 1.2), at)
    y = (sizzle * 0.55 + warm + pops * 0.75) * np.clip(t / 0.12, 0, 1) * np.clip((3.2 - t) / 0.25, 0, 1)
    write("act-pan", soft_limit(y, -5.5), quality=3)

    # 2. act-chop: rhythmic knife chopping on wooden cutting board
    n = int(2.4 * SR); y = np.zeros(n)
    times = [0.12, 0.42, 0.71, 1.02, 1.31, 1.62, 1.94]
    for at_s in times:
        m = int(0.14 * SR); tt = np.arange(m) / SR
        wood = _modal_ring([(240 * lrng.uniform(0.95, 1.05), 0.9, 0.022), (590, 0.5, 0.015), (1240, 0.25, 0.009)], 0.14, lrng=lrng)
        cut = bandpass(lrng.normal(size=m), 2400, 7500) * np.exp(-tt / 0.006) * 0.65
        add_at(y, (wood + cut) * lrng.uniform(0.8, 1.05), int(at_s * SR))
    write("act-chop", soft_limit(convolve_linear(y, room_sm)[:n], -4.5), quality=3)

    # 3. act-stir: wooden spoon stirring soup/stew + gentle pot clink
    n = int(2.6 * SR); t = np.arange(n) / SR
    swish = shaped_noise(n, lambda f: band(260, 1900, 1.3)(f) * pink(f))
    cyc = 0.35 + 0.65 * (0.5 + 0.5 * np.sin(2 * np.pi * 1.15 * t))
    y = swish * cyc * 0.7
    for at_s in [0.45, 1.32, 2.15]:
        tap = _modal_ring([(880, 0.5, 0.045), (1890, 0.3, 0.028), (3120, 0.15, 0.015)], 0.18, lrng=lrng)
        add_at(y, tap * 0.35, int(at_s * SR))
    y *= np.clip(t / 0.15, 0, 1) * np.clip((2.6 - t) / 0.25, 0, 1)
    write("act-stir", soft_limit(convolve_linear(y, room_sm)[:n], -5.5), quality=3)

    # 4. act-kettle: bubbling boil + gentle rising warm steam whistle
    n = int(3.4 * SR); t = np.arange(n) / SR
    steam = shaped_noise(n, lambda f: band(1800, 7800, 1.2)(f)) * np.clip(t / 0.6, 0, 1) * 0.30
    rumble = shaped_noise(n, lambda f: band(90, 480, 1.3)(f) * pink(f)) * 0.35
    u = t / 3.4
    wf = 1880.0 + 180.0 * np.sin(u * np.pi * 0.85) + 14.0 * np.sin(2 * np.pi * 6.5 * t)
    w_env = np.sin(u * np.pi) ** 1.4
    whistle = (np.sin(2 * np.pi * np.cumsum(wf) / SR) + 0.12 * np.sin(4 * np.pi * np.cumsum(wf) / SR)) * w_env * 0.24
    y = (steam + rumble + whistle) * np.clip(t / 0.2, 0, 1) * np.clip((3.4 - t) / 0.35, 0, 1)
    write("act-kettle", soft_limit(y, -6.5), quality=3)

    # 5. act-cutlery: fork & knife clinking delicately on porcelain plate
    n = int(2.1 * SR); y = np.zeros(n)
    for at_s, scale in [(0.18, 1.0), (0.62, 0.72), (1.35, 0.90), (1.58, 0.55)]:
        ring = _modal_ring([(2680, 0.8, 0.12), (4310, 0.55, 0.08), (6180, 0.30, 0.045), (1420, 0.25, 0.09)], 0.42, lrng=lrng)
        add_at(y, ring * scale, int(at_s * SR))
    write("act-cutlery", soft_limit(convolve_linear(y, room_sm)[:n], -5.5), quality=3)

    # 6. act-tap: running faucet stream into basin
    n = int(3.0 * SR); t = np.arange(n) / SR
    stream = shaped_noise(n, lambda f: band(450, 5600, 1.1)(f) * pink(f)) * 0.65
    basin = shaped_noise(n, lambda f: band(200, 950, 1.4)(f)) * (0.4 + 0.25 * np.sin(2 * np.pi * 3.1 * t)) * 0.35
    y = stream + basin
    for _ in range(95):
        at = int(lrng.uniform(0.08, 2.85) * SR); m = int(0.035 * SR); tt = np.arange(m) / SR
        f0 = lrng.uniform(750, 2100)
        bub = np.sin(2 * np.pi * (f0 + 1800 * tt) * tt) * np.exp(-tt / 0.008)
        add_at(y, bub * lrng.uniform(0.08, 0.24), at)
    y *= np.clip(t / 0.18, 0, 1) * np.clip((3.0 - t) / 0.28, 0, 1)
    write("act-tap", soft_limit(convolve_linear(y, bath_ir)[:n], -5.5), quality=3)

    # 7. act-shower: steady lush warm shower spray in tiled bathroom
    n = int(4.0 * SR); t = np.arange(n) / SR
    spray = shaped_noise(n, lambda f: band(650, 8800, 1.0)(f) * (f ** -0.22)) * 0.72
    tile = shaped_noise(n, lambda f: band(180, 900, 1.2)(f) * pink(f)) * 0.30
    y = (spray + tile) * (0.92 + 0.08 * np.sin(2 * np.pi * 0.5 * t))
    y = convolve_linear(y, bath_ir)[:n] * np.clip(t / 0.25, 0, 1) * np.clip((4.0 - t) / 0.35, 0, 1)
    write("act-shower", soft_limit(y, -5.5), quality=3)

    # 8. act-toilet: handle click -> water rush -> vortex pitch drop -> quiet refill hiss
    n = int(4.0 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    # Lever click at t=0.05
    m = int(0.06 * SR); tt = np.arange(m) / SR
    click = bandpass(lrng.normal(size=m), 1400, 4800) * np.exp(-tt / 0.007) + np.sin(2 * np.pi * 320 * tt) * np.exp(-tt / 0.015) * 0.4
    add_at(y, click * 0.7, int(0.04 * SR))
    # Main flush rush (0.12 - 2.3 s) with descending resonant cavity sweep
    rush = shaped_noise(n, lambda f: band(120, 3800, 1.1)(f) * pink(f))
    rush_env = np.clip((t - 0.10) / 0.18, 0, 1) * np.exp(-np.maximum(0, t - 0.55) / 0.95)
    vortex_f = 420.0 * np.exp(-np.maximum(0, t - 0.35) * 0.55) + 95.0
    vortex = np.sin(2 * np.pi * np.cumsum(vortex_f) / SR) * np.clip((t - 0.3) / 0.2, 0, 1) * np.exp(-np.maximum(0, t - 0.8) / 0.65) * 0.20
    # Refill hiss (1.8 - 3.9 s)
    refill = shaped_noise(n, lambda f: band(2200, 7600, 1.2)(f)) * np.clip((t - 1.5) / 0.4, 0, 1) * np.clip((3.95 - t) / 0.4, 0, 1) * 0.22
    y += rush * rush_env * 0.85 + vortex + refill
    write("act-toilet", soft_limit(convolve_linear(y, bath_ir)[:n], -5.0), quality=3)

    # 9. act-keys: mechanical/desk keyboard typing burst
    n = int(2.4 * SR); y = np.zeros(n)
    at = 0.08
    for idx in range(18):
        if at > 2.25: break
        space = (idx % 6 == 5)
        m = int(0.055 * SR); tt = np.arange(m) / SR
        lo, hi = (750, 2600) if space else (1800, 6200)
        clack = bandpass(lrng.normal(size=m), lo, hi) * np.exp(-tt / (0.009 if space else 0.005))
        thock = np.sin(2 * np.pi * (165 if space else lrng.uniform(260, 380)) * tt) * np.exp(-tt / 0.011) * 0.45
        add_at(y, (clack + thock) * lrng.uniform(0.65, 1.0), int(at * SR))
        at += lrng.uniform(0.075, 0.145) + (0.07 if space else 0.0)
    write("act-keys", soft_limit(convolve_linear(y, room_sm)[:n], -5.0), quality=3)

    # 10. act-page-turn: crisp paper slide & soft page settle
    n = int(0.95 * SR); t = np.arange(n) / SR
    p1 = shaped_noise(n, lambda f: band(1100, 6500, 1.2)(f)) * np.exp(-((t - 0.26) / 0.11) ** 2) * 0.85
    p2 = shaped_noise(n, lambda f: band(600, 3200, 1.3)(f)) * np.exp(-((t - 0.54) / 0.14) ** 2) * 0.55
    write("act-page-turn", soft_limit(p1 + p2, -6.5), quality=3)

    # 11. act-pen: fountain/ballpoint pen writing strokes on paper
    n = int(2.2 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    scratch = shaped_noise(n, lambda f: band(1800, 7400, 1.2)(f))
    strokes = [(0.12, 0.34), (0.56, 0.48), (1.16, 0.32), (1.58, 0.44)]
    for s0, sd in strokes:
        i0 = int(s0 * SR); ln = int(sd * SR)
        tt = np.arange(ln) / SR
        mod = np.sin(np.linspace(0, np.pi, ln)) * (0.55 + 0.45 * np.sin(2 * np.pi * lrng.uniform(7, 11) * tt))
        y[i0:i0 + ln] += scratch[i0:i0 + ln] * mod
    write("act-pen", soft_limit(y, -7.5), quality=3)

    # 12. act-sweep: 3 broom bristle swishes across wooden floorboards
    n = int(2.6 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    bristle = shaped_noise(n, lambda f: band(900, 5600, 1.1)(f) * pink(f))
    floor_r = shaped_noise(n, lambda f: band(160, 620, 1.3)(f)) * 0.3
    for s0, sd in [(0.15, 0.58), (1.02, 0.62), (1.88, 0.55)]:
        i0 = int(s0 * SR); ln = int(sd * SR)
        env_s = np.sin(np.linspace(0, np.pi, ln)) ** 1.3
        y[i0:i0 + ln] += (bristle[i0:i0 + ln] + floor_r[i0:i0 + ln]) * env_s
    write("act-sweep", soft_limit(convolve_linear(y, room_sm)[:n], -5.5), quality=3)

    # 13. act-guitar: warm fingerpicked acoustic guitar phrase (Karplus-Strong)
    n = int(4.2 * SR); y = np.zeros(n)
    # Warm Dmaj9 -> Gmaj7 fingerpicked arpeggio
    arp = [(0.05, 50, 2.2), (0.35, 57, 2.0), (0.65, 62, 1.9), (0.95, 66, 1.8), (1.30, 69, 2.0),
           (1.90, 43, 2.1), (2.20, 50, 2.0), (2.50, 59, 1.9), (2.82, 62, 1.8), (3.15, 66, 1.6)]
    for at_s, midi, dur in arp:
        s = _pluck_string(note_hz(midi), dur, bright=0.62, damping=0.9965, lrng=lrng)
        add_at(y, s * lrng.uniform(0.35, 0.52), int(at_s * SR))
    y = convolve_linear(y, reverb_ir(1.1, 0.32, 4800, stereo=False))[:n]
    write("act-guitar", soft_limit(y, -4.5), quality=4)

    # 14. act-record-player: needle drop + warm vinyl crackle + lo-fi cozy waltz chord bar
    n = int(5.4 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    # Needle drop thump + warm vinyl noise floor
    m = int(0.08 * SR); tt = np.arange(m) / SR
    add_at(y, np.sin(2 * np.pi * 92 * tt) * np.exp(-tt / 0.018) * 0.45 + bandpass(lrng.normal(size=m), 800, 3200) * np.exp(-tt / 0.008) * 0.25, int(0.08 * SR))
    crackle = shaped_noise(n, lambda f: band(2000, 8000, 1.2)(f)) * 0.035
    for _ in range(70):
        at = int(lrng.uniform(0.15, 5.2) * SR); y[at:at + 8] += lrng.uniform(-0.14, 0.14) * np.exp(-np.arange(8) / 2.0)
    # Cozy muffled jazz piano waltz snippet (Fmaj7 -> Em7 -> Dm9)
    for ch_at, chord in [(0.45, [53, 57, 60, 64, 67]), (2.15, [52, 55, 59, 62, 67]), (3.70, [50, 53, 57, 60, 64])]:
        for k, midi in enumerate(chord):
            v_n = keys_voice(note_hz(midi), 1.45, bright=0.38, trem=0.12)
            add_at(y, v_n * 0.14, int((ch_at + k * 0.035) * SR))
    y = bandpass(y, 180, 3600) + crackle
    y *= np.clip(t / 0.08, 0, 1) * np.clip((5.4 - t) / 0.45, 0, 1)
    write("act-record-player", soft_limit(y, -5.5), quality=3)

    # 15. act-bed: soft mattress spring creak + warm linen duvet rustle
    n = int(1.6 * SR); t = np.arange(n) / SR
    linen = shaped_noise(n, lambda f: band(350, 2600, 1.2)(f) * pink(f)) * np.sin(np.clip(t / 1.5, 0, 1) * np.pi) * 0.65
    # Gentle metallic spring groan
    sp_f = 285.0 - 55.0 * (t / 1.6) + 18.0 * np.sin(2 * np.pi * 4.5 * t)
    spring = (np.sin(2 * np.pi * np.cumsum(sp_f) / SR) + 0.35 * np.sin(4 * np.pi * np.cumsum(sp_f) / SR)) * np.exp(-((t - 0.52) / 0.22) ** 2) * 0.18
    thud = np.sin(2 * np.pi * 62 * t) * np.exp(-((t - 0.35) / 0.12) ** 2) * 0.35
    write("act-bed", soft_limit(linen + spring + thud, -6.0), quality=3)

    # 16. act-chair: wooden chair sliding gently on floor + timber joint creak
    n = int(1.1 * SR); t = np.arange(n) / SR
    slide = shaped_noise(n, lambda f: band(140, 1100, 1.3)(f) * pink(f)) * np.exp(-((t - 0.32) / 0.16) ** 2) * 0.75
    creak_f = 420.0 + 90.0 * np.sin(2 * np.pi * 2.1 * t)
    creak = bandpass(np.sin(2 * np.pi * np.cumsum(creak_f) / SR) + 0.5 * np.sin(6 * np.pi * np.cumsum(creak_f) / SR), 350, 2400) * np.exp(-((t - 0.42) / 0.18) ** 2) * 0.30
    settle = _modal_ring([(135, 0.7, 0.04), (310, 0.35, 0.025)], 0.25, lrng=lrng)
    y = slide + creak
    add_at(y, settle * 0.55, int(0.62 * SR))
    write("act-chair", soft_limit(convolve_linear(y, room_sm)[:n], -5.5), quality=3)

    # 17. act-coins: handful of brass/silver coins clinking together
    n = int(1.4 * SR); y = np.zeros(n)
    for at_s in [0.06, 0.16, 0.24, 0.38, 0.52, 0.71, 0.88]:
        f_base = lrng.uniform(3800, 5600)
        coin = _modal_ring([(f_base, 0.8, 0.085), (f_base * 1.48, 0.55, 0.060), (f_base * 2.12, 0.30, 0.035)], 0.32, lrng=lrng)
        add_at(y, coin * lrng.uniform(0.45, 0.95), int(at_s * SR))
    write("act-coins", soft_limit(convolve_linear(y, room_sm)[:n], -5.5), quality=3)

    # 18. act-knock: three warm knuckle knocks on solid wooden door
    n = int(1.35 * SR); y = np.zeros(n)
    for at_s, scale in [(0.12, 0.92), (0.40, 1.00), (0.69, 0.88)]:
        knock = _modal_ring([(148, 1.0, 0.048), (335, 0.65, 0.030), (760, 0.32, 0.016), (1450, 0.15, 0.008)], 0.22, lrng=lrng)
        add_at(y, knock * scale, int(at_s * SR))
    write("act-knock", soft_limit(convolve_linear(y, room_sm)[:n], -4.5), quality=3)

    # 19. act-brush-teeth: rhythmic soft toothbrush bristle strokes
    n = int(2.2 * SR); t = np.arange(n) / SR
    br = shaped_noise(n, lambda f: band(1600, 7200, 1.2)(f))
    mod = (0.5 + 0.5 * np.sin(2 * np.pi * 4.2 * t)) ** 1.6
    y = br * mod * np.clip(t / 0.1, 0, 1) * np.clip((2.2 - t) / 0.2, 0, 1)
    write("act-brush-teeth", soft_limit(convolve_linear(y, bath_ir)[:n], -7.0), quality=3)

    # 20. act-bath-splash: warm bathwater slosh
    n = int(2.4 * SR); t = np.arange(n) / SR
    slosh = shaped_noise(n, lambda f: band(180, 2600, 1.1)(f) * pink(f))
    env_b = np.exp(-((t - 0.55) / 0.26) ** 2) + 0.75 * np.exp(-((t - 1.45) / 0.32) ** 2)
    y = slosh * env_b
    for _ in range(35):
        at = int(lrng.uniform(0.2, 2.0) * SR); m = int(0.04 * SR); tt = np.arange(m) / SR
        add_at(y, np.sin(2 * np.pi * (lrng.uniform(600, 1400) + 1500 * tt) * tt) * np.exp(-tt / 0.01) * 0.18, at)
    write("act-bath-splash", soft_limit(convolve_linear(y, bath_ir)[:n], -6.0), quality=3)

    # 21. act-fridge-open: magnetic seal pop + soft cool air hum + door thud
    n = int(1.8 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    seal = shaped_noise(n, lambda f: band(260, 2200, 1.3)(f)) * np.exp(-((t - 0.18) / 0.06) ** 2) * 0.8
    hum = (np.sin(2 * np.pi * 120 * t) * 0.18 + np.sin(2 * np.pi * 240 * t) * 0.08) * np.clip((t - 0.2) / 0.1, 0, 1) * np.clip((1.35 - t) / 0.12, 0, 1)
    shut = np.sin(2 * np.pi * 78 * t) * np.exp(-((t - 1.40) / 0.055) ** 2) * 0.75
    write("act-fridge-open", soft_limit(seal + hum + shut, -6.0), quality=3)

    # 22. act-washer: rhythmic washing machine tumble & water slosh
    n = int(3.6 * SR); t = np.arange(n) / SR
    hum = (np.sin(2 * np.pi * 110 * t) * 0.18 + shaped_noise(n, lambda f: band(80, 340, 1.2)(f)) * 0.35)
    tumble = shaped_noise(n, lambda f: band(220, 1600, 1.2)(f) * pink(f)) * (0.35 + 0.65 * (0.5 + 0.5 * np.sin(2 * np.pi * 0.85 * t)) ** 2)
    y = (hum + tumble * 0.7) * np.clip(t / 0.2, 0, 1) * np.clip((3.6 - t) / 0.3, 0, 1)
    write("act-washer", soft_limit(y, -6.5), quality=3)

    # 23. act-cloth-fold: crisp linen cloth shake & fold
    n = int(1.6 * SR); t = np.arange(n) / SR
    cloth = shaped_noise(n, lambda f: band(260, 3200, 1.1)(f) * pink(f))
    env_c = np.exp(-((t - 0.35) / 0.14) ** 2) + 0.65 * np.exp(-((t - 1.05) / 0.18) ** 2)
    write("act-cloth-fold", soft_limit(cloth * env_c, -6.0), quality=3)

    # 24. act-water-plant: watering can gentle pour onto soil
    n = int(2.4 * SR); t = np.arange(n) / SR
    pour = shaped_noise(n, lambda f: band(900, 6200, 1.1)(f) * pink(f)) * np.clip(t / 0.22, 0, 1) * np.clip((2.4 - t) / 0.32, 0, 1)
    y = pour * 0.65
    for _ in range(70):
        at = int(lrng.uniform(0.15, 2.15) * SR); m = int(0.025 * SR); tt = np.arange(m) / SR
        add_at(y, np.sin(2 * np.pi * (lrng.uniform(1100, 2600) + 1800 * tt) * tt) * np.exp(-tt / 0.006) * 0.16, at)
    write("act-water-plant", soft_limit(y, -6.5), quality=3)

    # 25. act-switch: crisp double-snap light switch click
    n = int(0.32 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    for at_s, f_c, scale in [(0.04, 2400, 0.7), (0.068, 3600, 1.0)]:
        m = int(0.04 * SR); tt = np.arange(m) / SR
        add_at(y, (bandpass(lrng.normal(size=m), f_c * 0.6, f_c * 1.8) * np.exp(-tt / 0.003) + np.sin(2 * np.pi * f_c * tt) * np.exp(-tt / 0.004) * 0.4) * scale, int(at_s * SR))
    write("act-switch", soft_limit(y, -6.0), quality=3)

    # 26. act-phone-ring: cozy dual-tone classic house telephone ring
    n = int(2.6 * SR); t = np.arange(n) / SR; y = np.zeros(n)
    for s0 in [0.15, 1.40]:
        i0 = int(s0 * SR); ln = int(0.75 * SR); tt = np.arange(ln) / SR
        bell = (np.sin(2 * np.pi * 1240 * tt) * 0.6 + np.sin(2 * np.pi * 1560 * tt) * 0.5 + np.sin(2 * np.pi * 2480 * tt) * 0.2)
        warble = 0.55 + 0.45 * np.sin(2 * np.pi * 18.0 * tt)
        env_r = np.clip(tt / 0.02, 0, 1) * np.clip((0.75 - tt) / 0.06, 0, 1)
        y[i0:i0 + ln] += bell * warble * env_r
    write("act-phone-ring", soft_limit(convolve_linear(y, room_sm)[:n], -6.5), quality=3)

    # 27. act-tv-chatter: soft muffled warm television murmur from across the room
    n = int(3.8 * SR); t = np.arange(n) / SR
    murmur = shaped_noise(n, lambda f: band(220, 1500, 1.4)(f) * pink(f))
    cadence = (0.35 + 0.65 * (0.5 + 0.5 * np.sin(2 * np.pi * 2.7 * t)) * (0.6 + 0.4 * np.sin(2 * np.pi * 0.7 * t + 0.8)))
    chords = (np.sin(2 * np.pi * 261.6 * t) + np.sin(2 * np.pi * 329.6 * t) + np.sin(2 * np.pi * 392.0 * t)) * 0.04
    y = (murmur * cadence * 0.65 + chords) * np.clip(t / 0.3, 0, 1) * np.clip((3.8 - t) / 0.4, 0, 1)
    write("act-tv-chatter", soft_limit(y, -8.5), quality=3)

    # 28. act-dig: garden trowel cutting into soil & pebbles
    n = int(2.0 * SR); y = np.zeros(n)
    for s0 in [0.18, 1.05]:
        m = int(0.62 * SR); tt = np.arange(m) / SR
        earth = bandpass(lrng.normal(size=m), 180, 1800) * np.sin(np.linspace(0, np.pi, m)) ** 1.1 * 0.85
        grit = bandpass(lrng.normal(size=m), 2200, 6800) * (lrng.random(m) < 0.22) * np.exp(-tt / 0.22) * 1.4
        add_at(y, earth + grit, int(s0 * SR))
    write("act-dig", soft_limit(y, -5.5), quality=3)

    # 29. act-hammer-mend: light handyman tinkering (wooden/metal taps & ratchet)
    n = int(2.2 * SR); y = np.zeros(n)
    for at_s, scale in [(0.15, 0.9), (0.52, 1.0), (0.90, 0.82), (1.42, 0.65), (1.56, 0.72), (1.70, 0.68)]:
        hit = _modal_ring([(320, 0.7, 0.03), (940, 0.55, 0.025), (2180, 0.35, 0.018)], 0.16, lrng=lrng)
        add_at(y, hit * scale, int(at_s * SR))
    write("act-hammer-mend", soft_limit(convolve_linear(y, room_sm)[:n], -5.0), quality=3)

    # 30. act-clap: warm small-group friendly applause bursts
    n = int(2.2 * SR); y = np.zeros(n)
    for p in range(3):
        t_c = 0.10 + p * 0.05
        while t_c < 1.95:
            m = int(0.065 * SR); tt = np.arange(m) / SR
            clap = bandpass(lrng.normal(size=m), 950, 4200) * np.exp(-tt / 0.014) * (1.0 + 0.4 * np.exp(-((tt - 0.006) / 0.003) ** 2))
            add_at(y, clap * lrng.uniform(0.35, 0.75), int(t_c * SR))
            t_c += lrng.uniform(0.18, 0.27)
    write("act-clap", soft_limit(convolve_linear(y, room_sm)[:n], -5.5), quality=3)


# ---- 8-layer dynamic day & mood music score (morning, evening, night, trouble, tenderness) ------

def _felt_piano(f, dur, vel=0.8, warm=1.0, lrng=None):
    """Intimate warm felt piano: muted hammer thump, soft odd/even partials, natural decay."""
    lrng = lrng or rng
    m = int((dur + 2.8) * SR); t = np.arange(m) / SR
    x = np.zeros(m)
    partials = [(1, 1.0, 2.2), (2, 0.26 * warm, 1.15), (3, 0.09 * warm, 0.55), (4, 0.03 * warm, 0.25)]
    for k, amp, dec in partials:
        det = 1.0 + lrng.normal(0, 0.0005)
        x += amp * np.sin(2.0 * np.pi * f * k * det * t) * np.exp(-t / dec)
    # Soft felt hammer knock (low-passed thump)
    x += 0.05 * np.sin(2.0 * np.pi * min(180.0, f * 0.5) * t) * np.exp(-t / 0.018)
    x *= np.clip(t / 0.012, 0, 1) * np.clip((dur + 2.6 - t) / 0.65, 0, 1)
    return x * vel


def _bowed_string(f, dur, vel=0.6, bright=0.6, lrng=None):
    """Warm chamber cello / viola sustained note with gentle bow attack & subtle vibrato."""
    lrng = lrng or rng
    m = int((dur + 1.4) * SR); t = np.arange(m) / SR
    vib = 1.0 + 0.0045 * np.sin(2.0 * np.pi * 4.8 * t) * np.clip(t / 0.6, 0, 1)
    ph = 2.0 * np.pi * np.cumsum(np.full(m, f) * vib) / SR
    x = np.zeros(m)
    for k in range(1, 7):
        x += (np.sin(k * ph + lrng.uniform(0, 6.28)) / (k ** (1.35 + (1.0 - bright) * 0.5)))
    env_s = np.clip(t / 0.48, 0, 1) ** 1.3 * np.clip((dur + 1.2 - t) / 0.95, 0, 1)
    return lowpass(x * env_s, 1100 + 1800 * bright) * vel


def _wood_flute(f, dur, vel=0.55, lrng=None):
    """Soft breathy wooden flute / recorder voice for sparse morning & evening melodies."""
    lrng = lrng or rng
    m = int((dur + 0.9) * SR); t = np.arange(m) / SR
    vib = 1.0 + 0.005 * np.sin(2.0 * np.pi * 5.2 * t) * np.clip(t / 0.45, 0, 1)
    ph = 2.0 * np.pi * np.cumsum(np.full(m, f) * vib) / SR
    tone = np.sin(ph) + 0.20 * np.sin(2 * ph) + 0.05 * np.sin(3 * ph)
    breath = bandpass(lrng.normal(size=m), max(300, f * 0.7), min(5000, f * 2.5)) * 0.06
    env_f = np.clip(t / 0.09, 0, 1) ** 1.2 * np.clip((dur + 0.6 - t) / 0.45, 0, 1) * np.exp(-t / max(1.4, dur * 1.6))
    return (tone + breath) * env_f * vel


def _celesta(f, dur, vel=0.55, lrng=None):
    """Delicate warm celesta / vibraphone bell tone for night & tenderness sparkle."""
    lrng = lrng or rng
    m = int((dur + 2.4) * SR); t = np.arange(m) / SR
    x = (np.sin(2 * np.pi * f * t) * np.exp(-t / 1.8)
         + 0.16 * np.sin(2 * np.pi * f * 2.002 * t) * np.exp(-t / 0.65)
         + 0.06 * np.sin(2 * np.pi * f * 3.98 * t) * np.exp(-t / 0.16))
    trem = 1.0 - 0.14 * (0.5 + 0.5 * np.sin(2 * np.pi * 4.2 * t))
    return x * trem * np.clip(t / 0.006, 0, 1) * np.clip((dur + 2.2 - t) / 0.5, 0, 1) * vel


def _render_layer(name, bpm, bars, chords, mode, seed, reverb_decay=1.35, peak_db=-6.5):
    """Render one long seamless stereo music layer wrapped cleanly on a circle (zero seam click)."""
    lrng = np.random.default_rng(seed)
    bar_sec = 4.0 * 60.0 / bpm
    n = int(round(bars * bar_sec * SR))
    mix = np.zeros((n, 2), dtype=np.float64)
    # Offset every bar by +0.35 s inside the circular buffer so no chord strike slams onto sample 0
    # (keeps the wraparound seam energy smooth and click-free).
    seam_offset = 0.35

    for b in range(bars):
        start = b * bar_sec + seam_offset
        chord = chords[b % len(chords)]
        root = chord[0]
        tones = chord[1:]

        if mode == "bed":
            # Soft evolving felt-piano chord arpeggio + gentle pad glue for seamless wraparound.
            p_pad = pad_voice([note_hz(root + i) for i in tones[:3]], bar_sec * 1.15, cutoff=950)
            add_wrapped(mix, pan(p_pad * 0.018, 0.0), int((b * bar_sec) * SR))
            if b % 2 == 0 or lrng.random() < 0.65:
                for idx, interval in enumerate(tones[:4]):
                    midi = root + interval
                    off = idx * (bar_sec * 0.045) + lrng.normal(0, 0.008)
                    vel = lrng.uniform(0.24, 0.36) * (0.85 if idx == 0 else 0.72)
                    v = _felt_piano(note_hz(midi), bar_sec * 1.85, vel=vel, warm=0.85, lrng=lrng)
                    add_wrapped(mix, pan(v, lrng.uniform(-0.45, 0.45)), int((start + max(0, off)) * SR))
            # Warm bowed bass/cello fifth every 2 bars.
            if b % 2 == 0:
                bass = _bowed_string(note_hz(root - 12), bar_sec * 1.95, vel=0.14, bright=0.35, lrng=lrng)
                add_wrapped(mix, pan(bass, -0.18), int(start * SR))
            # Gentle warm plucked harp harmonic accent (low-passed so it blends smoothly with felt piano).
            if lrng.random() < 0.45:
                iv = int(lrng.choice(tones))
                pl = lowpass(_pluck_string(note_hz(root + iv + 12), 2.4, bright=0.30, damping=0.996, lrng=lrng), 2400) * 0.09
                add_wrapped(mix, pan(pl, lrng.uniform(-0.6, 0.6)), int((start + bar_sec * lrng.choice([0.5, 0.75])) * SR))

        elif mode == "melody_morning":
            # Sparse lyrical phrases with 1-2 bar rests so the score breathes!
            if (b % 4) in (0, 1, 2) and lrng.random() < 0.72:
                pool = [root + i + 12 for i in tones]
                notes_in_bar = int(lrng.choice([1, 2, 2, 3]))
                beats = sorted(lrng.choice([0.0, 0.5, 1.0, 1.5, 2.0, 2.5, 3.0], size=notes_in_bar, replace=False))
                for bt in beats:
                    midi = int(lrng.choice(pool))
                    dur = (60.0 / bpm) * float(lrng.choice([1.2, 1.8, 2.4]))
                    v = (_wood_flute(note_hz(midi), dur, vel=lrng.uniform(0.18, 0.28), lrng=lrng) if lrng.random() < 0.55
                         else _felt_piano(note_hz(midi), dur, vel=lrng.uniform(0.24, 0.34), warm=1.0, lrng=lrng))
                    add_wrapped(mix, pan(v, lrng.uniform(-0.42, 0.42)), int((start + bt * 60.0 / bpm) * SR))

        elif mode == "melody_evening":
            # Amber twilight phrases: warm nylon guitar + mellow flute with generous silence.
            if (b % 5) not in (3,) and lrng.random() < 0.68:
                pool = [root + i + 12 for i in tones]
                notes_in_bar = int(lrng.choice([1, 2, 2]))
                beats = sorted(lrng.choice([0.0, 1.0, 1.5, 2.0, 3.0], size=notes_in_bar, replace=False))
                for bt in beats:
                    midi = int(lrng.choice(pool))
                    dur = (60.0 / bpm) * float(lrng.choice([1.5, 2.2, 2.8]))
                    v = (lowpass(_pluck_string(note_hz(midi), dur + 0.8, bright=0.38, damping=0.9965, lrng=lrng), 2600) * 0.22 if lrng.random() < 0.48
                         else _wood_flute(note_hz(midi), dur, vel=lrng.uniform(0.16, 0.25), lrng=lrng))
                    add_wrapped(mix, pan(v, lrng.uniform(-0.5, 0.5)), int((start + bt * 60.0 / bpm) * SR))

        elif mode == "melody_night":
            # Very sparse nocturnal celesta/felt raindrops floating over quiet darkness.
            if (b % 3) != 2 and lrng.random() < 0.58:
                pool = [root + i + 12 for i in tones] + [root + tones[0] + 24]
                bt = float(lrng.choice([0.0, 1.0, 2.0, 2.5]))
                midi = int(lrng.choice(pool))
                v = _celesta(note_hz(midi), (60.0 / bpm) * 2.6, vel=lrng.uniform(0.16, 0.26), lrng=lrng)
                add_wrapped(mix, pan(v, lrng.uniform(-0.55, 0.55)), int((start + bt * 60.0 / bpm) * SR))
                if lrng.random() < 0.45:
                    midi2 = int(lrng.choice(pool))
                    v2 = _felt_piano(note_hz(midi2 - 12), (60.0 / bpm) * 2.2, vel=0.18, warm=0.65, lrng=lrng)
                    add_wrapped(mix, pan(v2, lrng.uniform(-0.35, 0.35)), int((start + (bt + 1.5) % 4 * 60.0 / bpm) * SR))

        elif mode == "trouble":
            # Restrained minor cello pulse & muted low piano intervals (dramatic, never loud/harsh).
            for bt in (0.0, 2.0):
                c_low = _bowed_string(note_hz(root - 12), bar_sec * 0.52, vel=0.22 if bt == 0 else 0.16, bright=0.30, lrng=lrng)
                add_wrapped(mix, pan(c_low, -0.12), int((start + bt * 60.0 / bpm) * SR))
            if b % 2 == 0:
                iv = tones[1]  # minor 3rd or suspended 4th/5th
                ten = _bowed_string(note_hz(root + iv), bar_sec * 1.9, vel=0.13, bright=0.45, lrng=lrng)
                add_wrapped(mix, pan(ten, 0.28), int(start * SR))
            if lrng.random() < 0.55:
                midi = root + int(lrng.choice(tones))
                p_n = _felt_piano(note_hz(midi), bar_sec * 0.9, vel=0.22, warm=0.55, lrng=lrng)
                add_wrapped(mix, pan(p_n, lrng.uniform(-0.3, 0.3)), int((start + lrng.choice([1.0, 3.0]) * 60.0 / bpm) * SR))

        elif mode == "tenderness":
            # Intimate warm strings, harp harmonics & gentle felt piano countermelody.
            if b % 2 == 0:
                pad_lo = _bowed_string(note_hz(root - 12), bar_sec * 1.95, vel=0.15, bright=0.40, lrng=lrng)
                pad_hi = _bowed_string(note_hz(root + tones[2]), bar_sec * 1.95, vel=0.12, bright=0.48, lrng=lrng)
                add_wrapped(mix, pan(pad_lo, -0.25), int(start * SR))
                add_wrapped(mix, pan(pad_hi, 0.30), int(start * SR))
            for k, iv in enumerate(tones[:3]):
                if lrng.random() < 0.70:
                    hp = _pluck_string(note_hz(root + iv + 12), 2.5, bright=0.42, damping=0.9965, lrng=lrng) * 0.14
                    add_wrapped(mix, pan(hp, -0.35 + k * 0.35), int((start + (k * 1.0 + 0.5) * 60.0 / bpm) * SR))
            if (b % 3) != 2:
                midi = root + int(lrng.choice(tones)) + 12
                mel = _felt_piano(note_hz(midi), bar_sec * 1.2, vel=0.24, warm=0.90, lrng=lrng)
                add_wrapped(mix, pan(mel, lrng.uniform(-0.25, 0.25)), int((start + lrng.choice([0.0, 2.0]) * 60.0 / bpm) * SR))

    wet = convolve_circular(mix, reverb_ir(3.8, reverb_decay, 4600))
    out = mix * 0.65 + wet * 0.55
    # 6 ms cosine micro-taper at loop boundaries so both L and R channels meet cleanly at 0.0000
    # across Vorbis MDCT framing (eliminates per-channel boundary jumps without audible dip).
    fade = min(int(0.006 * SR), n // 8)
    ramp = 0.5 * (1.0 - np.cos(np.linspace(0.0, np.pi, fade)))
    out[:fade] *= ramp[:, None]
    out[-fade:] *= ramp[::-1, None]
    write(name, soft_limit(out, peak_db), quality=3.5)


def music_layers():
    """Synthesize the 8-layer dynamic day & mood score with coprime bed/melody lengths (25-29 min LCM)."""
    # Morning (D major / Lydian warmth, 75 BPM: 21-bar bed + 26-bar melody -> 29.1 min non-repeating cycle!)
    morning_chords = [
        (50, 0, 4, 7, 11, 14),  # Dmaj9
        (57, 0, 4, 7, 9),       # A6
        (55, 0, 4, 7, 11, 14),  # Gmaj9
        (59, 0, 3, 7, 10),      # Bm7
        (54, 0, 3, 7, 10),      # F#m7
        (55, 0, 4, 7, 9),       # G6
        (52, 0, 3, 7, 10, 14),  # Em9
        (57, 0, 5, 7, 10),      # A7sus4
    ]
    _render_layer("music-morning-bed",    75, 21, morning_chords, "bed",            seed=501, reverb_decay=1.25, peak_db=-7.0)
    _render_layer("music-morning-melody", 75, 26, morning_chords, "melody_morning", seed=502, reverb_decay=1.45, peak_db=-6.5)

    # Evening (G major / E minor golden hour, 68 BPM: 19-bar bed + 24-bar melody -> 26.8 min cycle!)
    evening_chords = [
        (55, 0, 4, 7, 11, 14),  # Gmaj9
        (52, 0, 3, 7, 10, 14),  # Em9
        (48, 0, 4, 7, 11, 14),  # Cmaj9
        (50, 0, 4, 7, 9),       # D6
        (57, 0, 3, 7, 10),      # Am7
        (52, 0, 3, 7, 10),      # Em7
        (48, 0, 4, 7, 9),       # C6
        (50, 0, 5, 7, 10),      # D7sus4
    ]
    _render_layer("music-evening-bed",    68, 19, evening_chords, "bed",            seed=503, reverb_decay=1.45, peak_db=-7.0)
    _render_layer("music-evening-melody", 68, 24, evening_chords, "melody_evening", seed=504, reverb_decay=1.60, peak_db=-6.5)

    # Night (A minor / Dorian stillness, 60 BPM: 17-bar bed + 22-bar melody -> 24.9 min cycle!)
    night_chords = [
        (57, 0, 3, 7, 10, 14),  # Am9
        (53, 0, 4, 7, 11),      # Fmaj7
        (48, 0, 4, 7, 11, 14),  # Cmaj9
        (52, 0, 3, 7, 10),      # Em7
        (50, 0, 3, 7, 10, 14),  # Dm9
        (57, 0, 3, 7, 10),      # Am7
        (53, 0, 4, 7, 11, 14),  # Fmaj9
        (52, 0, 5, 7, 10),      # E7sus4
    ]
    _render_layer("music-night-bed",    60, 17, night_chords, "bed",          seed=505, reverb_decay=1.75, peak_db=-7.5)
    _render_layer("music-night-melody", 60, 22, night_chords, "melody_night", seed=506, reverb_decay=1.95, peak_db=-7.0)

    # Trouble (D minor / A open shadow, 66 BPM, 18 bars = 65.5 s)
    trouble_chords = [
        (50, 0, 3, 7, 10),      # Dm7
        (57, 0, 5, 7, 10),      # Asus7
        (55, 0, 3, 7, 10),      # Gm7
        (50, 0, 3, 7, 14),      # Dm(add9)
        (52, 0, 3, 7, 10),      # Em7
        (57, 0, 3, 7, 10),      # Am7
    ]
    _render_layer("music-trouble", 66, 18, trouble_chords, "trouble", seed=507, reverb_decay=1.55, peak_db=-7.0)

    # Tenderness (D / G open consonant major 9ths, 64 BPM, 18 bars = 67.5 s)
    tenderness_chords = [
        (50, 0, 4, 7, 11, 14),  # Dmaj9
        (55, 0, 4, 7, 11, 14),  # Gmaj9
        (59, 0, 3, 7, 10, 14),  # Bm9
        (57, 0, 4, 7, 9),       # A6
        (55, 0, 4, 7, 9),       # G6
        (50, 0, 4, 7, 14),      # Dadd9
    ]
    _render_layer("music-tenderness", 64, 18, tenderness_chords, "tenderness", seed=508, reverb_decay=1.80, peak_db=-7.0)


def main():
    if "--only" in sys.argv:
        names = sys.argv[sys.argv.index("--only") + 1].split(",")
    else:
        names = ["wind", "rain", "birds", "crickets", "room", "steps", "doors", "interface", "pops", "music",
                 "voices", "reactions", "activities", "music_layers"]
    if "wind" in names: wind()
    if "rain" in names: rain()
    if "birds" in names: birds()
    if "crickets" in names: crickets()
    if "room" in names: room()
    if "steps" in names:
        for surface in ("floor", "street", "grass"):
            for i in range(4):
                step(surface, i)
    if "doors" in names: doors()
    if "interface" in names: interface()
    if "pops" in names: pops()
    if "music" in names:
        # Day: a warm, unhurried loop in C (Cmaj9, Am7, Fmaj7, G6, Em7, Am9, Dm9, Gsus).
        day = [(0, 0, 4, 7, 11, 14), (9, 0, 3, 7, 10), (5, 0, 4, 7, 11), (7, 0, 4, 7, 9),
               (4, 0, 3, 7, 10), (9, 0, 3, 7, 10, 14), (2, 0, 3, 7, 10, 14), (7, 0, 5, 7, 10)]
        music("music-day", 76, day, 60, 0.42, 1.0, 0.0, 0.9, 1800, 11)
        # Night: slower, lower and sparser, a vibraphone shimmer (Am9, Fmaj7, Cmaj7, Em7, Dm9, Am7, Fmaj9, E7sus).
        night = [(9, 0, 3, 7, 10, 14), (5, 0, 4, 7, 11), (0, 0, 4, 7, 11), (4, 0, 3, 7, 10),
                 (2, 0, 3, 7, 10, 14), (9, 0, 3, 7, 10), (5, 0, 4, 7, 11, 14), (4, 0, 5, 7, 10)]
        music("music-night", 60, night, 55, 0.28, 0.6, 0.25, 1.6, 1200, 23)
    if "voices" in names: voices()
    if "reactions" in names: reactions()
    if "activities" in names: activities()
    if "music_layers" in names: music_layers()


if __name__ == "__main__":
    main()
