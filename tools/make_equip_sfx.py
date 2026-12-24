#!/usr/bin/env python3
"""Original synthesized equipment SFX for Sanguosha (weapon / armor / horses).

Outputs 4 short WAVs under game/assets/sfx/. No external audio assets required.
"""

from __future__ import annotations

import wave
from pathlib import Path

import numpy as np


SR = 44100
OUT = Path("game/assets/sfx")
RNG = np.random.default_rng(20261221)


def smooth(x: np.ndarray, window: int) -> np.ndarray:
    return np.convolve(x, np.ones(window) / window, mode="same")


def add_at(target: np.ndarray, start: float, source: np.ndarray) -> None:
    i = int(start * SR)
    n = min(len(source), len(target) - i)
    if n > 0:
        target[i : i + n] += source[:n]


def decay_env(count: int, attack: float, decay: float, release: float = 0.01) -> np.ndarray:
    t = np.arange(count) / SR
    env = (1 - np.exp(-t / max(attack, 0.0001))) * np.exp(-t / decay)
    rel = np.minimum(1.0, (np.arange(count)[::-1] / max(1.0, release * SR)))
    return env * rel


def thud(freq: float, duration: float, decay: float, amp: float = 1.0) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    phase = 2 * np.pi * freq * t
    body = np.sin(phase) * np.exp(-t / decay)
    click = smooth(RNG.standard_normal(n), 35) * 2.2 * np.exp(-t / 0.028)
    return amp * (body + click) * np.minimum(1, t / 0.003) * np.minimum(1, (duration - t) / 0.02)


def metallic(freqs: list[float], duration: float, decay: float, amp: float = 1.0) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    out = np.zeros(n)
    for i, f in enumerate(freqs):
        beating = 1 + 0.18 * np.sin(2 * np.pi * (2.5 + i * 1.3) * t + i)
        out += (1 - i * 0.12) * np.sin(2 * np.pi * f * t + i * 0.6) * beating
    return amp * out / len(freqs) * np.exp(-t / decay) * np.minimum(1, t / 0.002)


def write(name: str, data: np.ndarray, peak: float = 0.72) -> None:
    peak_now = float(np.max(np.abs(data)))
    if peak_now > 0:
        data = data / peak_now * peak
    # short de-click fades
    fade_in = int(0.004 * SR)
    fade_out = int(0.025 * SR)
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


def weapon() -> None:
    duration = 0.64
    out = np.zeros(int(duration * SR))
    # metallic draw: fast rising ring with inharmonic partials
    n = int(0.55 * SR)
    t = np.arange(n) / SR
    ring = np.zeros(n)
    for i, f in enumerate([1580, 2340, 3180, 4460, 5920]):
        glide = 1 + 0.055 * np.exp(-t / 0.05)
        ring += (0.9 - i * 0.13) * np.sin(2 * np.pi * f * t * glide + i) * np.exp(-t / (0.065 + i * 0.02))
    # bright scrape noise
    noise = RNG.standard_normal(n)
    scrape = (noise - smooth(noise, 12)) * np.exp(-t / 0.065)
    # clank land
    clank = metallic([890, 1370, 2130, 3370], 0.28, 0.045) * 0.5
    add_at(out, 0.005, ring * 0.28 + scrape * 0.12)
    add_at(out, 0.05, thud(125, 0.15, 0.05, 0.2))
    add_at(out, 0.15, clank)
    write("equip_weapon.wav", out)


def armor() -> None:
    duration = 0.52
    out = np.zeros(int(duration * SR))
    # heavy plate falls into place
    add_at(out, 0.01, thud(72, 0.22, 0.085, 1.0))
    add_at(out, 0.01, thud(132, 0.14, 0.05, 0.35))
    add_at(out, 0.035, metallic([310, 520, 870, 1290], 0.32, 0.095, 0.5))
    # leather/plate rattle
    n = int(0.24 * SR)
    t = np.arange(n) / SR
    rattle = smooth(RNG.standard_normal(n), 18) * 1.5 * np.exp(-t / 0.07)
    add_at(out, 0.06, rattle * 0.5)
    add_at(out, 0.17, metallic([470, 760, 1180], 0.22, 0.055, 0.28))
    write("equip_armor.wav", out)


def hoof(freq: float, duration: float, amp: float) -> np.ndarray:
    n = int(duration * SR)
    t = np.arange(n) / SR
    thump = np.sin(2 * np.pi * freq * t) * np.exp(-t / 0.035)
    dust = smooth(RNG.standard_normal(n), 28) * 2.0 * np.exp(-t / 0.025)
    return amp * (thump + dust) * np.minimum(1, t / 0.002)


def offensive_horse() -> None:
    duration = 0.58
    out = np.zeros(int(duration * SR))
    # quick gallop
    for i, (at, amp) in enumerate([(0.02, 0.75), (0.15, 0.6), (0.28, 0.85), (0.41, 0.7)]):
        add_at(out, at, hoof(105 + i * 4, 0.12, amp))
    # harness jingle after the beat
    add_at(out, 0.045, metallic([1900, 2650, 3600], 0.16, 0.045, 0.22))
    add_at(out, 0.30, metallic([1800, 2440, 3300], 0.18, 0.05, 0.18))
    write("equip_offensive_horse.wav", out)


def defensive_horse() -> None:
    duration = 0.72
    out = np.zeros(int(duration * SR))
    # slower, heavier hoofbeats
    for at, amp in [(0.04, 0.8), (0.29, 0.9), (0.53, 0.55)]:
        add_at(out, at, hoof(72, 0.18, amp))
        add_at(out, at + 0.008, thud(58, 0.16, 0.06, 0.5))
    # gentle harness bells
    add_at(out, 0.07, metallic([1320, 1760, 2640], 0.4, 0.13, 0.22))
    add_at(out, 0.33, metallic([1320, 1760, 2640], 0.36, 0.1, 0.16))
    write("equip_defensive_horse.wav", out)


def weapon_bow() -> None:
    duration = 0.82
    out = np.zeros(int(duration * SR))
    # bowstring release: low body + plucked overtones
    n = int(0.16 * SR)
    t = np.arange(n) / SR
    twang = (
        np.sin(2 * np.pi * 155 * t) * np.exp(-t / 0.07)
        + 0.55 * np.sin(2 * np.pi * 310 * t + 0.3) * np.exp(-t / 0.045)
        + 0.32 * np.sin(2 * np.pi * 545 * t + 0.8) * np.exp(-t / 0.03)
    )
    add_at(out, 0.005, twang * 0.9)
    add_at(out, 0.0, smooth(RNG.standard_normal(n), 6) * 0.3 * np.exp(-t / 0.018))

    # arrow flight: swept airy noise
    n = int(0.22 * SR)
    t = np.arange(n) / SR
    noise = RNG.standard_normal(n)
    airy = noise - smooth(noise, 9)
    envelope = np.sin(np.pi * np.clip(t / 0.22, 0, 1)) ** 1.3
    add_at(out, 0.09, airy * 0.17 * envelope)

    # arrow impact
    add_at(out, 0.25, thud(105, 0.2, 0.06, 0.8))
    add_at(out, 0.25, metallic([420, 660, 980], 0.2, 0.06, 0.25))

    # the struck horse: two hurried hoofbeats after the hit
    add_at(out, 0.38, hoof(82, 0.14, 0.45))
    add_at(out, 0.52, hoof(76, 0.15, 0.36))
    write("equip_weapon_bow.wav", out)


if __name__ == "__main__":
    weapon()
    weapon_bow()
    armor()
    offensive_horse()
    defensive_horse()
