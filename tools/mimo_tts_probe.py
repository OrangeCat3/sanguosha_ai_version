#!/usr/bin/env python3
"""Generate short card-call samples with Xiaomi MiMo TTS.

Usage:
    set XIAOMI_API_KEY=...   (or MIMO_API_KEY)
    python tools/mimo_tts_probe.py [--only ID] [--out-dir DIR]

The API key is read only from the environment and is never written to disk.
"""

from __future__ import annotations

import argparse
import base64
import json
import os
import sys
import time
import urllib.error
import urllib.request
import wave
from pathlib import Path


API_URL = "https://api.xiaomimimo.com/v1/chat/completions"
MODEL = "mimo-v2.5-tts"

SAMPLES = [
    {
        "id": "sha_baihua",
        "voice": "白桦",
        "text": "杀！",
        "style": "粗犷豪迈的武将嗓音，短促有力，像在战场上怒喝，充满压迫感。",
    },
    {
        "id": "shan_baihua",
        "voice": "白桦",
        "text": "闪！",
        "style": "粗犷豪迈的武将嗓音，反应极快，短促利落地低喝一声。",
    },
    {
        "id": "jiu_baihua",
        "voice": "白桦",
        "text": "酒！",
        "style": "豪爽不羁的武将，带着几分痛快大笑的意味，豪迈洒脱地短喝一声。",
    },
    {
        "id": "wuxie_suda",
        "voice": "苏打",
        "text": "无懈可击！",
        "style": "沉稳冷静的谋士，声音低沉笃定，语速稍慢，从容而不容置疑。",
    },
    {
        "id": "sha_moli",
        "voice": "茉莉",
        "text": "杀！",
        "style": "清冷凌厉的女将，声音利落，短促喝出，带着锋芒。",
    },
    {
        "id": "shan_moli",
        "voice": "茉莉",
        "text": "闪！",
        "style": "灵动轻快的女将，短促敏捷地喊出，带一点俏皮。",
    },
    {
        "id": "tao_bingtang",
        "voice": "冰糖",
        "text": "桃！",
        "style": "温柔沉静的女声，轻柔而坚定，带安抚人心的感觉。",
    },
    {
        "id": "wuxie_bingtang",
        "voice": "冰糖",
        "text": "无懈可击！",
        "style": "清冷从容的女声，语气笃定，略带威严。",
    },
]


def synthesize(api_key: str, sample: dict) -> bytes:
    body = {
        "model": MODEL,
        "messages": [
            {"role": "user", "content": sample["style"]},
            {"role": "assistant", "content": sample["text"]},
        ],
        "audio": {"format": "wav", "voice": sample["voice"]},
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
            raw = response.read()
    except urllib.error.HTTPError as error:
        detail = error.read().decode("utf-8", "replace")[:600]
        raise RuntimeError(f"HTTP {error.code}: {detail}") from error

    payload = json.loads(raw)
    message = payload["choices"][0]["message"]
    audio = message.get("audio")
    if isinstance(audio, dict):
        encoded = audio.get("data")
    elif isinstance(audio, str):
        encoded = audio
    else:
        encoded = None
    if not encoded:
        raise RuntimeError(
            "No audio in response; message keys: "
            + ", ".join(sorted(message.keys()))
        )
    return base64.b64decode(encoded)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--only", action="append", default=[])
    parser.add_argument(
        "--out-dir",
        default="art/_source/mimo_tts_test",
        help="output directory (default: art/_source/mimo_tts_test)",
    )
    args = parser.parse_args()

    api_key = os.environ.get("MIMO_API_KEY") or os.environ.get("XIAOMI_API_KEY")
    if not api_key:
        print("ERROR: MIMO_API_KEY or XIAOMI_API_KEY is not set", file=sys.stderr)
        return 2

    selected = [s for s in SAMPLES if not args.only or s["id"] in args.only]
    if not selected:
        print("No matching sample id", file=sys.stderr)
        return 2

    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    manifest = []
    for index, sample in enumerate(selected):
        target = out_dir / f"{sample['id']}.wav"
        print(f"[{index + 1}/{len(selected)}] {sample['id']} ({sample['voice']}): {sample['text']}")
        data = synthesize(api_key, sample)
        target.write_bytes(data)
        try:
            with wave.open(str(target), "rb") as audio:
                seconds = round(audio.getnframes() / max(1, audio.getframerate()), 3)
                duration = {
                    "seconds": seconds,
                    "rate": audio.getframerate(),
                    "channels": audio.getnchannels(),
                }
        except wave.Error:
            duration = {}
        manifest.append({**sample, "file": str(target), "bytes": len(data), **duration})
        print(f"    -> {target} ({len(data)} bytes, {duration.get('seconds', '?')} s)")
        if index + 1 < len(selected):
            time.sleep(0.4)

    (out_dir / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )
    print(f"Done: {len(manifest)} sample(s) in {out_dir}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
