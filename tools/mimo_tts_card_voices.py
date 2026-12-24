#!/usr/bin/env python3
"""Generate/extend the 冰糖 spoken-name voice set for non-equipment cards in CardCatalog.

Usage:
    set XIAOMI_API_KEY=...
    python tools/mimo_tts_card_voices.py

Existing game/assets/voice/<definitionId>.wav files are kept unless --force is used.
New clips are trimmed (leading/trailing silence removed) and written to game/assets/voice/.
Raw MiMo responses are kept in art/_source/mimo_tts_test/all_cards_raw/.
"""

from __future__ import annotations

import argparse
import base64
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request
import wave
from pathlib import Path

import numpy as np


API_URL = "https://api.xiaomimimo.com/v1/chat/completions"
MODEL = "mimo-v2.5-tts"
VOICE = "冰糖"
CATALOG = Path("src/Sanguosha.Core/Cards/CardCatalog.cs")
OUT_DIR = Path("game/assets/voice")
RAW_DIR = Path("art/_source/mimo_tts_test/all_cards_raw")


def parse_catalog() -> list[dict]:
    text = CATALOG.read_text(encoding="utf-8")
    pattern = re.compile(
        r'new\("([^"]+)",\s*"([^"]+)",\s*CardCategory\.(\w+)'
        r'(?:,\s*EquipSlot\.(\w+))?'
    )
    rows = []
    for match in pattern.finditer(text):
        rows.append(
            {
                "id": match.group(1),
                "name": match.group(2),
                "category": match.group(3),
                "slot": match.group(4),
            }
        )
    return rows


def prompt_for(card: dict) -> tuple[str, str]:
    name = card["name"]
    category = card["category"]
    slot = card["slot"]

    if name == "闪":
        # Single-syllable 闪 was previously rendered as an unclear/wrong syllable;
        # this prompt is verified with Whisper to produce a clear “闪”.
        return (
            "（短促 清晰）闪！",
            "活泼清脆的少女音色，响亮清晰地喊出“闪”字，注意是翘舌音 shǎn，"
            "干脆利落，不要拖音，不要加语气词。",
        )
    if name == "桃":
        # Single-syllable 桃 was previously rendered with a soft prompt that sounded
        # unclear/off-syllable; emphasize crisp second-tone táo articulation.
        return (
            "（清亮 清晰）桃！",
            "活泼清脆的少女音色，清亮清晰地喊出“桃”字，注意声母 t 和二声 táo，"
            "吐字圆润清楚，干脆利落，不要气声含糊，不要拖音，不要加语气词。",
        )
    if name in ("火杀", "雷杀"):
        return (
            f"（短促 凌厉）{name}！",
            "活泼清脆的少女音色，短促有力，带一点英气，语速快，不要停顿。",
        )
    if category in ("Trick", "DelayedTrick"):
        return (
            f"（清晰 利落）{name}！",
            "活泼清脆的少女音色，吐字清晰，节奏利落，带一点灵动的英气，不要停顿，不要拖长尾音。",
        )
    if category == "Equipment":
        if slot == "Weapon":
            return (
                f"（清脆 凌厉）{name}！",
                "活泼清脆的少女音色，清亮凌厉，带一点侠气与锋芒，短促报出武器名，不要停顿。",
            )
        if slot == "Armor":
            return (
                f"（清脆 坚定）{name}！",
                "活泼清脆的少女音色，吐字清楚，稳重坚定，短促报出防具名，不要停顿。",
            )
        if slot == "Treasure":
            return (
                f"（清亮 灵动）{name}！",
                "活泼清脆的少女音色，清亮灵动，带一点奇巧机关的惊喜感，吐字清晰利落地报出宝物名，不要停顿。",
            )
        return (
            f"（轻快 飒爽）{name}！",
            "活泼清脆的少女音色，轻快飒爽，干净利落地报出战马名，不要停顿。",
        )
    return (
        f"（短促 清亮）{name}！",
        "活泼清脆的少女音色，短促清亮，利落报出名字，不要停顿。",
    )


def synthesize(api_key: str, text: str, style: str) -> bytes:
    body = {
        "model": MODEL,
        "messages": [
            {"role": "user", "content": style},
            {"role": "assistant", "content": text},
        ],
        "audio": {"format": "wav", "voice": VOICE},
    }
    request = urllib.request.Request(
        API_URL,
        data=json.dumps(body, ensure_ascii=False).encode("utf-8"),
        headers={
            "Authorization": f"Bearer {api_key}",
            "Content-Type": "application/json",
        },
        method="POST",
    )
    try:
        with urllib.request.urlopen(request, timeout=180) as response:
            payload = json.loads(response.read())
    except urllib.error.HTTPError as error:
        raise RuntimeError(
            f"HTTP {error.code}: {error.read().decode('utf-8', 'replace')[:500]}"
        ) from error
    audio = payload["choices"][0]["message"]["audio"]
    encoded = audio["data"] if isinstance(audio, dict) else audio
    if not encoded:
        raise RuntimeError("MiMo response did not contain audio data")
    return base64.b64decode(encoded)


def trim_wav(raw_path: Path, out_path: Path) -> dict:
    with wave.open(str(raw_path), "rb") as source:
        rate = source.getframerate()
        channels = source.getnchannels()
        width = source.getsampwidth()
        total = source.getnframes()
        data = source.readframes(total)
    if channels != 1 or width != 2:
        raise ValueError(f"unexpected WAV layout: {channels}ch/{width * 8}bit")
    samples = np.frombuffer(data, dtype="<i2").astype(np.float32) / 32768.0
    window = max(1, int(rate * 0.01))
    usable = len(samples) // window * window
    rms = np.sqrt(np.mean(samples[:usable].reshape(-1, window) ** 2, axis=1))
    threshold = max(0.008, float(rms.max()) * 0.02)
    active = np.where(rms > threshold)[0]
    start = max(0, int(active[0] * window - rate * 0.04))
    end = min(len(samples), int((active[-1] + 1) * window + rate * 0.08))
    trimmed = samples[start:end]
    with wave.open(str(out_path), "wb") as target:
        target.setnchannels(1)
        target.setsampwidth(2)
        target.setframerate(rate)
        target.writeframes((np.clip(trimmed, -1, 1) * 32767).astype("<i2").tobytes())

    silent = rms < threshold
    gaps = []
    i = 0
    while i < len(silent):
        if silent[i]:
            j = i
            while j < len(silent) and silent[j]:
                j += 1
            duration = (j - i) * window / rate
            if duration >= 0.45 and i > 0 and j < len(silent):
                gaps.append(round(float(duration), 2))
            i = j
        else:
            i += 1
    return {
        "seconds": round(total / rate, 2),
        "trim_seconds": round(len(trimmed) / rate, 2),
        "rate": rate,
        "internal_gaps": gaps,
    }


def wav_seconds(path: Path) -> float:
    with wave.open(str(path), "rb") as source:
        return round(source.getnframes() / source.getframerate(), 2)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--force", action="store_true", help="regenerate existing voices")
    parser.add_argument("--only", action="append", default=[], help="definition id(s) to (re)generate")
    args = parser.parse_args()

    api_key = os.environ.get("MIMO_API_KEY") or os.environ.get("XIAOMI_API_KEY")
    if not api_key and (args.force or args.only):
        print("ERROR: XIAOMI_API_KEY / MIMO_API_KEY is not set", file=sys.stderr)
        return 2

    cards = parse_catalog()
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    manifest_path = OUT_DIR / "manifest.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8")) if manifest_path.exists() else {}
    manifest_by_id = {entry["id"]: entry for entry in manifest.get("cards", [])}

    generated = 0
    for card in cards:
        card_id = card["id"]
        out_path = OUT_DIR / f"{card_id}.wav"
        raw_path = RAW_DIR / f"{card_id}.wav"
        text, style = prompt_for(card)
        wanted = args.force or card_id in args.only
        if wanted or not out_path.exists():
            if not wanted and raw_path.exists():
                print(f"trim existing raw {card_id} ({card['name']})")
                info = trim_wav(raw_path, out_path)
            else:
                if not api_key:
                    print("missing voice, no API key:", card_id, file=sys.stderr)
                    continue
                print(f"generate {card_id} ({card['name']}): {text}")
                raw_path.write_bytes(synthesize(api_key, text, style))
                info = trim_wav(raw_path, out_path)
                generated += 1
                time.sleep(0.35)
            manifest_by_id[card_id] = {
                **card,
                "text": text,
                "style": style,
                "voice": VOICE,
                "model": MODEL,
                **info,
            }
            print(
                f"  -> {out_path} raw {info['seconds']}s trim {info['trim_seconds']}s "
                f"gaps {info['internal_gaps']}"
            )
        else:
            entry = manifest_by_id.get(card_id, {**card})
            entry["trim_seconds"] = wav_seconds(out_path)
            manifest_by_id[card_id] = entry

    cards_manifest = [manifest_by_id[card["id"]] for card in cards if card["id"] in manifest_by_id]
    manifest = {
        "voice": VOICE,
        "model": MODEL,
        "generated_at": time.strftime("%Y-%m-%d %H:%M:%S"),
        "cards": cards_manifest,
    }
    manifest_path.write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )
    print(
        f"Done: {len(cards_manifest)}/{len(cards)} cards have voice; "
        f"generated {generated}."
    )
    missing = [card["id"] for card in cards if card["id"] not in manifest_by_id]
    if missing:
        print("Missing:", ", ".join(missing))
    return 0 if not missing else 1


if __name__ == "__main__":
    raise SystemExit(main())
