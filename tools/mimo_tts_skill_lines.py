#!/usr/bin/env python3
"""Generate original MiMo TTS voice lines for every skill activation.

Usage:
    set XIAOMI_API_KEY=...
    python tools/mimo_tts_skill_lines.py [--workers 3] [--force] [--only 制衡]

Outputs trimmed 24 kHz mono WAV clips under game/assets/voice/skills/<skill>.wav
and keeps raw responses under art/_source/mimo_tts_test/skills_raw/.
The script skips existing finished clips unless --force is passed, so it can
be re-run safely after an interrupted batch.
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
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

import numpy as np


API_URL = "https://api.xiaomimimo.com/v1/chat/completions"
MODEL = "mimo-v2.5-tts"
GENERAL_CATALOG = Path("src/Sanguosha.Core/Generals/GeneralCatalog.cs")
OUT_DIR = Path("game/assets/voice/skills")
RAW_DIR = Path("art/_source/mimo_tts_test/skills_raw")
MANIFEST = OUT_DIR / "manifest.json"


# One original line per skill. Kept short so the clip lands within the action
# pacing of the game; no official game recordings are used.
LINES: dict[str, str] = {
    "奸雄": "乱世奸雄，舍我其谁！",
    "护驾": "众将听令，护驾！",
    "反馈": "以彼之道，还施彼身。",
    "鬼才": "天命无常，唯我谋算。",
    "刚烈": "宁折不弯，刚烈如铁！",
    "突袭": "趁其不备，直取要害！",
    "裸衣": "卸甲而战，一往无前！",
    "天妒": "天意如此，正合我意。",
    "遗计": "此身虽去，遗计犹存。",
    "倾国": "一顾倾人城，再顾倾人国。",
    "洛神": "翩若惊鸿，婉若游龙。",
    "仁德": "以德服人，天下归心。",
    "激将": "汉室兴亡，在此一举！",
    "武圣": "关某在此，谁敢一战！",
    "咆哮": "燕人张飞，纳命来！",
    "观星": "星移斗转，尽在掌中。",
    "空城": "城中无兵，心中自有百万。",
    "龙胆": "一身是胆，七进七出！",
    "马术": "铁骑所至，纵横千里。",
    "铁骑": "西凉铁骑，踏阵而来！",
    "集智": "奇思妙想，源源不绝。",
    "奇才": "巧夺天工，不在话下。",
    "制衡": "权衡天下，制衡在我！",
    "救援": "江东子弟，同舟共济。",
    "奇袭": "锦帆夜渡，奇袭敌营！",
    "克己": "沉得住气，方能一击制胜。",
    "苦肉": "愿受皮肉之苦，换我军大胜！",
    "英姿": "羽扇纶巾，英姿勃发。",
    "反间": "反间之计，你可看得出来？",
    "国色": "国色天香，自有妙用。",
    "流离": "乱世流离，身不由己。",
    "谦逊": "谦谦君子，温润如玉。",
    "连营": "连营百里，灯火不息。",
    "结姻": "结为姻亲，共御外敌。",
    "枭姬": "巾帼枭姬，不让须眉！",
    "急救": "莫慌，尚有一线生机。",
    "青囊": "青囊妙手，药到病除。",
    "无双": "天下无双，唯我吕布！",
    "离间": "一笑倾城，再笑离间。",
    "闭月": "明月羞闭，暗香浮动。",
    "神速": "兵贵神速，出其不意！",
    "据守": "稳守坚城，寸步不让。",
    "烈弓": "百步穿杨，老当益壮！",
    "狂骨": "越战越勇，狂骨难驯！",
    "天香": "天香袅袅，移花接木。",
    "红颜": "红颜一笑，万物生辉。",
    "不屈": "遍体鳞伤，亦不屈服！",
    "雷击": "苍天已死，雷击当临！",
    "鬼道": "阴阳鬼道，听我号令。",
    "黄天": "黄天在上，佑我太平！",
    "蛊惑": "真真假假，你可分得清？",
    "武神": "武神降世，万军辟易！",
    "武魂": "武魂不灭，忠义长存！",
    "涉猎": "博览群书，涉猎百家。",
    "攻心": "攻心为上，不战而胜。",
    "强袭": "古之恶来，强袭破阵！",
    "驱虎": "驱虎吞狼，坐收其利。",
    "节命": "秉节守命，鞠躬尽瘁。",
    "连环": "铁索连环，一荣俱荣。",
    "涅槃": "浴火涅槃，更胜从前！",
    "八阵": "八阵既成，鬼神莫测。",
    "火计": "火计已成，东风助我！",
    "看破": "一眼看破，休想瞒我。",
    "天义": "大丈夫生于天地，当行天义！",
    "乱击": "万箭齐发，乱击破敌！",
    "血裔": "四世三公，血脉相承。",
    "双雄": "颜良文丑在此，谁敢争锋！",
    "猛进": "白马猛进，死不旋踵！",
    "琴音": "一曲琴音，动人心魄。",
    "业炎": "业火燎原，焚尽八荒！",
    "七星": "七星灯起，续命回天。",
    "狂风": "狂风大作，飞沙走石！",
    "大雾": "大雾弥漫，敌影难辨。",
    "行殇": "山河行殇，万物归寂。",
    "放逐": "贬黜放逐，岂容你放肆。",
    "颂威": "魏王之威，天下称颂。",
    "断粮": "断其粮道，不战自溃！",
    "祸首": "南蛮之地，唯我祸首！",
    "再起": "卷土重来，再起东山！",
    "巨象": "巨象踏阵，蛮兵随行！",
    "烈刃": "烈刃出鞘，百战不殆！",
    "英魂": "江东猛虎，英魂长存！",
    "好施": "乐善好施，广结善缘。",
    "缔盟": "合纵缔盟，共抗强敌。",
    "酒池": "酒池肉林，快哉快哉！",
    "肉林": "肉林之中，谁与争锋！",
    "崩坏": "大厦将倾，崩坏在即！",
    "暴虐": "顺我者昌，逆我者亡！",
    "完杀": "斩草除根，绝不留情。",
    "乱武": "乱武之世，生死由天。",
    "帷幕": "重重帷幕，岂容窥探。",
    "归心": "天下归心，众望所归。",
    "飞影": "飞影无踪，来去自如。",
    "狂暴": "怒火滔天，狂暴降临！",
    "无谋": "有勇无谋，又有何妨！",
    "无前": "挡我者死，一往无前！",
    "神愤": "神魔共愤，天地变色！",
    "巧变": "随机应变，巧变无穷。",
    "屯田": "屯田积粮，以图长远。",
    "凿险": "凿山开道，险中求胜！",
    "挑衅": "大将军在此，谁敢应战！",
    "志继": "丞相遗志，由我继承！",
    "享乐": "此间乐，不思蜀也。",
    "放权": "权且交由你，替我分忧。",
    "若愚": "大智若愚，方能长久。",
    "激昂": "江东小霸王，激昂奋发！",
    "魂姿": "虎父无犬子，魂姿觉醒！",
    "制霸": "江东霸业，由我开创！",
    "直谏": "忠言直谏，虽死无憾。",
    "固政": "固本培元，辅政安邦。",
    "悲歌": "一曲悲歌，动乱人心。",
    "断肠": "柔肠寸断，此恨绵绵。",
    "化身": "千变万化，见我本相。",
    "新生": "破而后立，万象新生。",
    "忍戒": "忍一时风平浪静，戒躁戒骄。",
    "拜印": "受印拜将，执掌乾坤！",
    "连破": "势如破竹，连战连破！",
    "绝境": "绝境之中，方显龙胆！",
    "龙魂": "龙魂不灭，护我山河！",
    "落英": "落英缤纷，皆入我怀。",
    "酒诗": "斗酒诗百篇，放浪天地间。",
    "绝情": "绝情断念，莫怪我手辣。",
    "伤逝": "逝者如斯，伤怀难抑。",
    "毅重": "毅重如山，军法无情。",
    "无言": "默默无言，心中自有计较。",
    "举荐": "举贤荐能，振兴汉室。",
    "心战": "攻心为上，不战而屈人。",
    "挥泪": "挥泪别君，此心可鉴。",
    "恩怨": "恩怨分明，有恩必还，有仇必报。",
    "眩惑": "巧言眩惑，乱你心神。",
    "旋风": "双刃如风，旋斩敌阵！",
    "甘露": "甘露普降，福泽江东。",
    "补益": "补益元气，护你周全。",
    "破军": "破军之势，锐不可当！",
    "陷阵": "陷阵之志，有进无退！",
    "禁酒": "军中禁酒，军纪如山！",
    "明策": "良策在胸，明断自若。",
    "智迟": "后发制人，智迟而不迟。",
    # Gained / equipment skills that can appear in active-skill logs.
    "急袭": "轻装急袭，直捣黄龙！",
    "极略": "极略在心，万象皆明。",
    "木牛流马": "木牛流马，粮草先行！",
}


FEMALE_SOFT = {"daqiao", "xiaoqiao", "diaochan", "caiwenji", "huangyueying", "wuguotai"}
FEMALE_SHARP = {"zhenji", "sunshangxiang", "zhurong", "zhangchunhua"}
MALE_WARRIOR = {
    "caocao", "xiahoudun", "zhangliao", "xuchu", "machao", "pangde", "guanyu", "zhangfei",
    "zhaoyun", "ganning", "huanggai", "lvbu", "xiahouyuan", "caoren", "huangzhong", "weiyan",
    "dianwei", "taishici", "yuanshao", "yanliangwenchou", "shenguanyu", "shenlvbu", "menghuo",
    "dongzhuo", "sunjian", "sunce", "jiangwei", "xuhuang", "lingtong", "xusheng", "gaoshun",
    "yujin", "shenzhaoyun", "zhoutai",
}

VOICE_STYLES = {
    # Keep these prompts short: long dramatic instructions made MiMo insert
    # 1s+ pauses between phrases (a 10-character line became 7s).
    "白桦": "粗犷豪迈的武将嗓音，语速稍快，短促有力，不拖音，不要旁白。",
    "苏打": "沉稳清朗的谋士嗓音，语速稍快，干净利落，不拖音，不要旁白。",
    "冰糖": "清亮温润的年轻女声，语速稍快，清晰利落，不拖音，不要旁白。",
    "茉莉": "清冷凌厉的女将嗓音，语速稍快，干脆有力，不拖音，不要旁白。",
}


def parse_catalog() -> tuple[dict[str, list[str]], list[str]]:
    text = GENERAL_CATALOG.read_text(encoding="utf-8")
    owners: dict[str, list[str]] = {}
    general_ids: list[str] = []
    pattern = re.compile(
        r'Add(?:God)?\(list,\s*"([^"]+)",\s*"([^"]+)",'
        r'(?:\s*Kingdom\.\w+,\s*\d+,\s*GeneralPack\.\w+|\s*\d+,\s*GeneralPack\.\w+),\s*(.+?)\);'
    )
    for match in pattern.finditer(text):
        gid = match.group(1)
        general_ids.append(gid)
        for skill in re.findall(r'"([^"]+)"', match.group(3)):
            owners.setdefault(skill, []).append(gid)
    return owners, general_ids


def voice_for_general(gid: str) -> str:
    if gid in FEMALE_SOFT:
        return "冰糖"
    if gid in FEMALE_SHARP:
        return "茉莉"
    if gid in MALE_WARRIOR:
        return "白桦"
    return "苏打"


def voice_for_skill(skill: str, owners: dict[str, list[str]]) -> str:
    if skill == "急袭":
        return voice_for_general("dengai")
    if skill == "极略":
        return voice_for_general("shensimayi")
    if skill == "木牛流马":
        return voice_for_general("zhugeliang")
    owned = owners.get(skill)
    return voice_for_general(owned[0]) if owned else "苏打"


def synthesize(api_key: str, text: str, style: str, voice: str) -> bytes:
    body = {
        "model": MODEL,
        "messages": [
            {"role": "user", "content": style},
            {"role": "assistant", "content": text},
        ],
        "audio": {"format": "wav", "voice": voice},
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
    with urllib.request.urlopen(request, timeout=180) as response:
        payload = json.loads(response.read())
    audio = payload["choices"][0]["message"].get("audio")
    encoded = audio.get("data") if isinstance(audio, dict) else audio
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
    out_path.parent.mkdir(parents=True, exist_ok=True)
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


def generate_one(item: tuple[str, dict], api_key: str) -> tuple[str, dict]:
    skill, entry = item
    out_path = OUT_DIR / f"{skill}.wav"
    raw_path = RAW_DIR / f"{skill}.wav"
    if out_path.exists() and not FORCE:
        existing = dict(entry)
        existing["trim_seconds"] = wav_seconds(out_path)
        existing["cached"] = True
        return skill, existing

    last_error: Exception | None = None
    for attempt in range(1, 5):
        try:
            print(f"[{attempt}] generate {skill} ({entry['voice']}): {entry['text']}", flush=True)
            raw = synthesize(api_key, entry["text"], entry["style"], entry["voice"])
            raw_path.parent.mkdir(parents=True, exist_ok=True)
            raw_path.write_bytes(raw)
            info = trim_wav(raw_path, out_path)
            result = dict(entry)
            result.update(info)
            result["raw"] = str(raw_path).replace("\\", "/")
            result["file"] = str(out_path).replace("\\", "/")
            print(f"  -> {out_path} {info['trim_seconds']}s gaps {info['internal_gaps']}", flush=True)
            return skill, result
        except Exception as error:  # noqa: BLE001 - CLI should report and retry transient failures
            last_error = error
            print(f"  retry {skill}: {error}", flush=True)
            time.sleep(2.0 * attempt)
    raise RuntimeError(f"failed to synthesize {skill}: {last_error}")


def main() -> int:
    global FORCE
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--force", action="store_true", help="regenerate existing clips")
    parser.add_argument("--only", action="append", default=[], help="only regenerate selected skill(s)")
    parser.add_argument("--workers", type=int, default=3, help="parallel TTS requests")
    args = parser.parse_args()
    FORCE = args.force or bool(args.only)
    api_key = os.environ.get("MIMO_API_KEY") or os.environ.get("XIAOMI_API_KEY")
    if not api_key:
        print("ERROR: XIAOMI_API_KEY / MIMO_API_KEY is not set", file=sys.stderr)
        return 2

    owners, _ = parse_catalog()
    entries: dict[str, dict] = {}
    for skill, text in LINES.items():
        owners_list = owners.get(skill, [])
        voice = voice_for_skill(skill, owners)
        entries[skill] = {
            "skill": skill,
            "text": text,
            "voice": voice,
            "style": VOICE_STYLES[voice],
            "owners": owners_list,
            "source": "original line written for this fan remake",
        }
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    RAW_DIR.mkdir(parents=True, exist_ok=True)

    results: dict[str, dict] = {}
    if MANIFEST.exists() and not args.force:
        try:
            old = json.loads(MANIFEST.read_text(encoding="utf-8"))
            for item in old.get("skills", []):
                if isinstance(item, dict) and item.get("skill"):
                    results[item["skill"]] = item
        except Exception:
            results = {}

    selected = [(skill, entry) for skill, entry in entries.items() if (not args.only or skill in args.only)]
    workers = max(1, min(args.workers, 6))
    print(f"skills={len(entries)} selected={len(selected)} workers={workers}", flush=True)
    failures: list[str] = []
    with ThreadPoolExecutor(max_workers=workers) as pool:
        futures = {pool.submit(generate_one, item, api_key): item[0] for item in selected}
        for future in as_completed(futures):
            skill = futures[future]
            try:
                _, result = future.result()
                results[skill] = result
            except Exception as error:  # noqa: BLE001
                failures.append(skill)
                print(f"FAILED {skill}: {error}", flush=True)
            manifest = {
                "model": MODEL,
                "voice_profiles": list(VOICE_STYLES.keys()),
                "generated_at": time.strftime("%Y-%m-%d %H:%M:%S"),
                "skills": [results[s] for s in LINES if s in results],
            }
            MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")

    missing = [skill for skill in LINES if not (OUT_DIR / f"{skill}.wav").exists()]
    print(f"Done: {len(LINES) - len(missing)}/{len(LINES)} skill voice clips; failed {failures}", flush=True)
    if missing:
        print("Missing:", ", ".join(missing), flush=True)
    return 0 if not missing else 1


FORCE = False


if __name__ == "__main__":
    raise SystemExit(main())
