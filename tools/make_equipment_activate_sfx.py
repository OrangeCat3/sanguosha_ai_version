#!/usr/bin/env python3
"""Original synthesized equipment-effect activation SFX (distinct from installation sounds).

weapon_activate_fast.wav  — light/sharp weapon procs (Qinggang, Hanbing, Qilin, Zhuge, etc.)
weapon_activate_heavy.wav — heavy weapon procs (Guanshi, Guding, Fangtian, Zhangba)
armor_activate_guard.wav  — armor protection procs (Bagua, Renwang, Tengjia)
armor_activate_bless.wav  — Baiyin Shizi (Silver Lion) recovery proc

These are layered on top of the existing installation SFX; they never replace card voice lines.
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


def write(name: str, data: np.ndarray, peak: float = 0.7) -> None:
    current = float(np.max(np.abs(data)))
    if current > 0:
        data = data / current * peak
    fade_in = int(0.002 * SR)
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


def bell(freqs: list[float], duration: float, decay: float, amp: float = 1.0) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for i, f in enumerate(freqs):
        out += (0.88**i) * np.sin(2 * np.pi * f * t + i * 0.55) * np.exp(-t / (decay * (1 - i * 0.12)))
    return amp * out / max(1, len(freqs)) * np.minimum(1, t / 0.0015)


def thump(freq: float, duration: float, decay: float, amp: float = 1.0) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    phase = 2 * np.pi * np.cumsum(freq * np.exp(-t / 0.16) * 0.45 + freq * 0.55) / SR
    return amp * np.sin(phase) * np.exp(-t / decay) * np.minimum(1, t / 0.002) * np.minimum(1, (duration - t) / 0.012)


def swoosh(duration: float, f0: float, f1: float, amp: float, decay: float) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    freq = f0 * (f1 / f0) ** (t / duration)
    phase = 2 * np.pi * np.cumsum(freq) / SR
    tone = 0.20 * np.sin(phase) + 0.09 * np.sin(2 * np.pi * phase + 0.8)
    noise = RNG.standard_normal(n)
    air = normalize_band(smooth(noise, 3) - smooth(noise, 18)) * 0.42
    env = np.minimum(1, t / 0.012) * np.exp(-t / decay)
    return amp * (tone + air) * env


def weapon_fast() -> None:
    """Light weapon feedback: bright metallic 'shing' + fast slash air + tiny spark."""
    out = np.zeros(int(0.55 * SR))
    add_at(out, 0.0, swoosh(0.22, 900, 3600, 0.42, 0.07))
    n = int(0.42 * SR)
    t = np.arange(n) / SR
    ring = np.zeros(n)
    for i, f in enumerate((1840, 2760, 3920, 5230, 6650)):
        ring += (0.9 - i * 0.14) * np.sin(2 * np.pi * f * t + i * 0.5) * np.exp(-t / (0.095 - i * 0.012))
    add_at(out, 0.02, ring / 3.0 * 0.42)
    add_at(out, 0.085, bell([2349.32, 3135.96, 4698.64], 0.30, 0.11, 0.27))
    add_at(out, 0.0, thump(168, 0.11, 0.035, 0.18))
    write("weapon_activate_fast.wav", out, peak=0.68)


def weapon_heavy() -> None:
    """Heavy weapon feedback: deep metal ring + short decisive impact, no installation clank."""
    out = np.zeros(int(0.66 * SR))
    add_at(out, 0.0, swoosh(0.26, 320, 1600, 0.38, 0.085))
    add_at(out, 0.0, thump(92, 0.26, 0.09, 0.55))
    for at, freqs, dur, amp in (
        (0.025, [688.0, 1040.0, 1570.0, 2380.0], 0.50, 0.42),
        (0.105, [1032.0, 1560.0, 2340.0], 0.34, 0.24),
    ):
        add_at(out, at, bell(freqs, dur, 0.16, amp))
    n = int(0.30 * SR)
    t = np.arange(n) / SR
    noise = RNG.standard_normal(n)
    grit = normalize_band(smooth(noise, 4) - smooth(noise, 22)) * np.exp(-t / 0.065) * np.minimum(1, t / 0.003)
    add_at(out, 0.015, grit * 0.24)
    write("weapon_activate_heavy.wav", out, peak=0.72)


def armor_guard() -> None:
    """Armor protection: clear protective pulse/ward chime, distinct from the heavy install thud."""
    out = np.zeros(int(0.62 * SR))
    add_at(out, 0.0, swoosh(0.20, 1600, 760, 0.24, 0.08))
    for at, freqs, dur, amp in (
        (0.0, [392.0, 587.33, 880.0, 1174.66], 0.54, 0.44),
        (0.075, [659.25, 987.77, 1318.51], 0.40, 0.23),
    ):
        add_at(out, at, bell(freqs, dur, 0.17, amp))
    add_at(out, 0.0, thump(104, 0.19, 0.055, 0.25))
    n = int(0.36 * SR)
    t = np.arange(n) / SR
    shimmer = normalize_band(smooth(RNG.standard_normal(n), 5) - smooth(RNG.standard_normal(n), 28))
    add_at(out, 0.03, shimmer * np.minimum(1, t / 0.06) * np.exp(-t / 0.13) * 0.045)
    write("armor_activate_guard.wav", out, peak=0.66)


def armor_bless() -> None:
    """Silver Lion recovery proc: delicate ascending silver chime + soft bright tail."""
    out = np.zeros(int(0.78 * SR))
    for at, freqs, amp in (
        (0.0, [659.25, 1318.51, 1975.53], 0.32),
        (0.09, [830.61, 1661.22, 2489.02], 0.30),
        (0.19, [987.77, 1975.53, 2960.0], 0.28),
        (0.31, [1318.51, 2637.02], 0.22),
    ):
        add_at(out, at, bell(freqs, 0.46, 0.21, amp))
    n = int(0.65 * SR)
    t = np.arange(n) / SR
    sparkle = normalize_band(smooth(RNG.standard_normal(n), 4) - smooth(RNG.standard_normal(n), 22))
    add_at(out, 0.04, sparkle * np.minimum(1, t / 0.10) * np.exp(-t / 0.22) * 0.04)
    write("armor_activate_bless.wav", out, peak=0.6)


if __name__ == "__main__":
    weapon_fast()
    weapon_heavy()
    armor_guard()
    armor_bless()
