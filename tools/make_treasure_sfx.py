#!/usr/bin/env python3
"""Original synthesized SFX for treasure equipment (木牛流马).

equip_treasure.wav   — installation: wooden crate lands, ratchet tightens, bronze latch clicks.
treasure_activate.wav — activation: wooden gear crank whirs, rapid pawls, bright treasure chime.

44100 Hz / mono / 16-bit WAV, written to game/assets/sfx/. No external samples.
"""

from __future__ import annotations

import wave
from pathlib import Path

import numpy as np


SR = 44100
OUT = Path("game/assets/sfx")
RNG = np.random.default_rng(20261224)


def smooth(x: np.ndarray, window: int) -> np.ndarray:
    return np.convolve(x, np.ones(window) / window, mode="same")


def add_at(target: np.ndarray, start: float, source: np.ndarray) -> None:
    i = int(start * SR)
    n = min(len(source), len(target) - i)
    if n > 0:
        target[i : i + n] += source[:n]


def write(name: str, data: np.ndarray, peak: float = 0.74) -> None:
    current = float(np.max(np.abs(data)))
    if current > 0:
        data = data / current * peak
    fade_in = int(0.003 * SR)
    fade_out = int(0.03 * SR)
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


def normalize_band(x: np.ndarray) -> np.ndarray:
    return x / max(1e-9, float(np.sqrt(np.mean(x**2))))


def thump(freq: float, duration: float, decay: float, amp: float = 1.0) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    phase = 2 * np.pi * np.cumsum(freq * np.exp(-t / 0.14) * 0.45 + freq * 0.55) / SR
    return amp * np.sin(phase) * np.exp(-t / decay) * np.minimum(1, t / 0.002) * np.minimum(1, (duration - t) / 0.012)


def bell(freqs: list[float], duration: float, decay: float, amp: float = 1.0) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for i, f in enumerate(freqs):
        out += (0.9**i) * np.sin(2 * np.pi * f * t + i * 0.6) * np.exp(-t / (decay * (1 - i * 0.15)))
    return amp * out / max(1, len(freqs)) * np.minimum(1, t / 0.0015)


def click(freq: float, amp: float = 0.3) -> np.ndarray:
    """Short ratchet/pawl click: bright noise tick + tiny bronze ping."""
    n = int(0.055 * SR)
    t = np.arange(n) / SR
    noise = RNG.standard_normal(n)
    tick = normalize_band(smooth(noise, 2) - smooth(noise, 11)) * np.exp(-t / 0.006) * np.minimum(1, t / 0.0005)
    ping = np.sin(2 * np.pi * freq * t) * np.exp(-t / 0.016) + 0.35 * np.sin(2 * np.pi * freq * 1.62 * t) * np.exp(-t / 0.010)
    return amp * (tick * 0.55 + ping * 0.25)


def wood_knock(duration: float, decay: float, amp: float = 0.5, size: int = 9) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    noise = RNG.standard_normal(n)
    band = normalize_band(smooth(noise, size) - smooth(noise, size * 4))
    return amp * band * (1 - np.exp(-t / 0.0012)) * np.exp(-t / decay)


def install() -> None:
    """Wooden crate lands on the panel, ratchet tightens, bronze latch snaps shut."""
    duration = 0.66
    out = np.zeros(int(duration * SR))
    add_at(out, 0.0, thump(94, 0.26, 0.060, 0.95))
    add_at(out, 0.0, wood_knock(0.17, 0.036, 0.58, size=10))
    # Pawls tightening: four short rising clicks.
    for at, freq, amp in (
        (0.115, 1180.0, 0.26),
        (0.180, 1340.0, 0.30),
        (0.242, 1510.0, 0.34),
        (0.300, 1690.0, 0.42),
    ):
        add_at(out, at, click(freq, amp))
        add_at(out, at, thump(150 + (freq - 1180) * 0.08, 0.07, 0.025, 0.16))
    # Bronze latch clicks home and the wooden frame settles.
    add_at(out, 0.395, bell([640.0, 968.0, 1460.0, 2180.0], 0.25, 0.085, 0.52))
    add_at(out, 0.395, thump(112, 0.18, 0.045, 0.42))
    add_at(out, 0.395, wood_knock(0.12, 0.030, 0.30, size=8))
    write("equip_treasure.wav", out, peak=0.78)


def activate() -> None:
    """Gear crank whirs, rapid pawls tick, wooden box locks, small treasure shimmer."""
    duration = 0.88
    out = np.zeros(int(duration * SR))

    # Cranked gear: rising, slightly wobbling hum with a wooden air-whirr band above it.
    n = int(0.58 * SR)
    t = np.arange(n) / SR
    freq = 118.0 * (1.0 + 2.0 * (t / 0.58) ** 1.35)
    phase = 2 * np.pi * np.cumsum(freq) / SR
    wobble = 1.0 + 0.28 * np.sin(2 * np.pi * 17.0 * t + 0.4)
    hum = (0.30 * np.sin(phase) + 0.14 * np.sin(2.01 * phase + 0.5) + 0.06 * np.sin(3.03 * phase)) * wobble
    noise = RNG.standard_normal(n)
    air = normalize_band(smooth(noise, 7) - smooth(noise, 34)) * 0.17
    env = np.minimum(1, t / 0.04) * np.minimum(1, (0.58 - t) / 0.12)
    add_at(out, 0.0, (hum + air) * env * 0.72)
    add_at(out, 0.02, thump(126, 0.16, 0.04, 0.22))

    # Rapid pawl ticks ride the rising crank.
    for i in range(9):
        at = 0.045 + i * 0.050
        amp = 0.16 + i * 0.012
        freq = 1250.0 + i * 105.0
        add_at(out, at, click(freq, amp))

    # Wooden locking clack, then a brighter little treasure chime distinct from the install latch.
    add_at(out, 0.43, wood_knock(0.15, 0.032, 0.48, size=8))
    add_at(out, 0.43, thump(136, 0.17, 0.040, 0.38))
    for at, freqs, amp in (
        (0.455, [880.0, 1320.0, 1760.0], 0.30),
        (0.535, [1108.73, 1661.22, 2217.46], 0.24),
        (0.615, [1318.51, 1975.53, 2637.02], 0.18),
    ):
        add_at(out, at, bell(freqs, 0.32, 0.14, amp))
    sparkle_n = int(0.28 * SR)
    st = np.arange(sparkle_n) / SR
    sparkle_noise = RNG.standard_normal(sparkle_n)
    sparkle = normalize_band(smooth(sparkle_noise, 3) - smooth(sparkle_noise, 16))
    sparkle *= np.minimum(1, st / 0.06) * np.exp(-st / 0.10)
    add_at(out, 0.48, sparkle * 0.055)
    write("treasure_activate.wav", out, peak=0.74)


if __name__ == "__main__":
    install()
    activate()
