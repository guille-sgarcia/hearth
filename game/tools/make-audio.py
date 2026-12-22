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


def write(name, x, quality=4):
    os.makedirs(OUT, exist_ok=True)
    x = np.clip(x, -1, 1)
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
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", path, "-c:a", "libvorbis", "-q:a", str(quality), out], check=True)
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


def main():
    if "--only" in sys.argv:
        names = sys.argv[sys.argv.index("--only") + 1].split(",")
    else:
        names = ["wind", "rain", "birds", "crickets", "room", "steps", "doors", "interface", "pops", "music"]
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


if __name__ == "__main__":
    main()
