#!/usr/bin/env python3
"""Healing SFX generator for Sanguosha.

The shipped damage.wav is a real CC0 slap recording from Slap Alert (see
art/_source/sfx_downloads/slapalert/README.md); damage() below is only a
synthetic fallback kept for offline reuse. Running this script regenerates
heal.wav only, leaving damage.wav untouched.
"""

from __future__ import annotations

import wave
from pathlib import Path

import numpy as np


SR = 44100
OUT = Path("game/assets/sfx")
RNG = np.random.default_rng(20261222)


def smooth(x: np.ndarray, window: int) -> np.ndarray:
    return np.convolve(x, np.ones(window) / window, mode="same")


def add_at(target: np.ndarray, start: float, source: np.ndarray) -> None:
    i = int(start * SR)
    n = min(len(source), len(target) - i)
    if n > 0:
        target[i : i + n] += source[:n]


def write(
    name: str,
    data: np.ndarray,
    peak: float = 0.78,
    fade_in_seconds: float = 0.003,
    fade_out_seconds: float = 0.03,
) -> None:
    current = float(np.max(np.abs(data)))
    if current > 0:
        data = data / current * peak
    fade_in = int(fade_in_seconds * SR)
    fade_out = int(fade_out_seconds * SR)
    if len(data) > fade_in + fade_out:
        data[:fade_in] *= np.linspace(0, 1, fade_in)
        data[-fade_out:] *= np.linspace(1, 0, fade_out)
    OUT.mkdir(parents=True, exist_ok=True)
    path = OUT / name
    with wave.open(str(path), "wb") as target:
        target.setnchannels(1)
        target.setsampwidth(2)
        target.setframerate(SR)
        target.writeframes((np.clip(data, -1, 1) * 32767).astype("<i2").tobytes())
    print(f"{path}: {len(data) / SR:.2f}s, peak {np.max(np.abs(data)):.2f}")


def damage() -> None:
    """HP loss: dry, crisp OL-style slap ("啪") instead of a low punch/rumble.

    The character comes from a fast band-limited noise transient (palm slap),
    a tiny second contact 19ms later, and a very short ~180Hz thock for weight.
    There is no lingering low-frequency explosion tail.
    """
    rng = np.random.default_rng(20261224)
    duration = 0.26
    out = np.zeros(int(duration * SR))

    n = int(0.20 * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    hi_band = smooth(noise, 4) - smooth(noise, 18)
    mid_band = smooth(noise, 8) - smooth(noise, 36)
    hi_band /= max(1e-9, float(np.sqrt(np.mean(hi_band**2))))
    mid_band /= max(1e-9, float(np.sqrt(np.mean(mid_band**2))))
    attack = 1.0 - np.exp(-t / 0.0008)
    slap = hi_band * attack * np.exp(-t / 0.026) * 0.52
    body = mid_band * attack * np.exp(-t / 0.060) * 0.48

    # A barely delayed second palm contact gives the short two-part "pa" snap.
    n2 = int(0.12 * SR)
    t2 = np.arange(n2) / SR
    noise2 = rng.standard_normal(n2)
    second_band = smooth(noise2, 5) - smooth(noise2, 22)
    second_band /= max(1e-9, float(np.sqrt(np.mean(second_band**2))))
    second_slap = second_band * (1 - np.exp(-t2 / 0.0007)) * np.exp(-t2 / 0.018) * 0.38

    # Short mid-low thock gives a little weight without an explosion-like tail.
    freq = 185.0 * np.exp(-t / 0.14) + 105.0
    phase = 2 * np.pi * np.cumsum(freq) / SR
    thock = np.sin(phase) * np.exp(-t / 0.026) * np.minimum(1, t / 0.002) * 0.42

    add_at(out, 0.0, slap + body + thock)
    add_at(out, 0.019, second_slap)
    write(
        "damage.wav",
        out,
        peak=0.95,
        fade_in_seconds=0.0005,
        fade_out_seconds=0.025,
    )


def heal() -> None:
    duration = 0.78
    out = np.zeros(int(duration * SR))
    # soft ascending bell/chime arpeggio
    notes = [(0.00, 659.25, 0.5), (0.085, 783.99, 0.46), (0.17, 987.77, 0.45), (0.26, 1318.51, 0.55)]
    for at, freq, amp in notes:
        n = int(0.52 * SR)
        t = np.arange(n) / SR
        env = np.minimum(1, t / 0.02) * np.exp(-t / 0.22)
        tone = np.sin(2 * np.pi * freq * t) + 0.22 * np.sin(2 * np.pi * freq * 2.01 * t + 0.5)
        add_at(out, at, tone * env * amp * 0.42)
    # airy shimmer tail
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = RNG.standard_normal(n)
    shimmer = (noise - smooth(noise, 20)) * np.minimum(1, t / 0.1) * np.exp(-t / 0.34)
    out += shimmer * 0.055
    write("heal.wav", out, peak=0.6)


if __name__ == "__main__":
    # damage.wav is the CC0 Slap Alert recording; do not overwrite it with the
    # synthetic fallback unless damage() is explicitly called for experiments.
    heal()
