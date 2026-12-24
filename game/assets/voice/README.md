# 运行时卡牌语音（非装备牌）

`CardCatalog` 中 **21 个非装备牌定义**（基础牌 + 锦囊/延时锦囊）全部有冰糖语音；
**装备/防具/坐骑不朗读名字**，统一使用 `game/assets/sfx/` 的攻击音效（按用户反馈修正）。
音色由小米 MiMo-V2.5-TTS 生成，文件名为 `{DefinitionId}.wav`。

- 规格：24 kHz / 单声道 / 16-bit WAV，已裁掉首尾静音
- 裁剪后时长：0.48–1.14 秒，21 条均无 ≥0.45 秒的内部长停顿
- 火杀、雷杀各有独立语音，不再借用「杀」
- **「闪」已修正**：原先的单字短促版被 TTS 读成错误音节；2026-12-22 用翘舌音提示
  单独重生成（`（短促 清晰）闪！`，0.56s），用 Whisper medium 转录验证为「闪」。
- `manifest.json`：卡牌 id/name/category、提示词、时长和源文件信息
- 生成脚本：[`tools/mimo_tts_card_voices.py`](../../../tools/mimo_tts_card_voices.py)
- 试听与历史样本：[`art/_source/mimo_tts_test`](../../../art/_source/mimo_tts_test/)

运行时由 `LoadVoiceClips()` 遍历 `CardCatalog.All`，**跳过 `Category == Equipment`** 后
自动注册并按牌名播放。装备牌则走 `PlayEquipSfxForCardName()` 的攻击音效。

`art/_source/mimo_tts_test/all_cards_raw/` 里仍保留当时生成的装备牌名原始试音，仅作历史存档，
运行时不加载。

## 技能发动台词（141 条）

- **覆盖**：`GeneralCatalog` 当前 76 名武将的 138 个技能，外加由觉醒/限定技授予的
  `急袭`、`极略` 以及装备主动技能 `木牛流马`，共 **141/141** 条。
- **成品**：`game/assets/voice/skills/<技能名>.wav`，24 kHz / 单声道 / 16-bit，已裁掉首尾静音；
  裁剪后时长 **1.56–3.63 秒**（中位 2.25 秒），15 条有 0.45–0.59 秒的短句间停顿，无超长空档。
- **角色音色**：MiMo-V2.5-TTS 四个预置音色——白桦 50 条（豪迈男将）、苏打 71 条（沉稳谋士）、
  冰糖 12 条（温润女声）、茉莉 8 条（清冷女将）；按技能所属武将的性别/气质分配。
  每条台词均为本项目原创短句（非官方游戏录音），完整文本、音色、提示词、源文件路径见
  `game/assets/voice/skills/manifest.json`。
- **生成脚本**：[`tools/mimo_tts_skill_lines.py`](../../../tools/mimo_tts_skill_lines.py)；
  原始响应保存在 `art/_source/mimo_tts_test/skills_raw/<技能名>.wav`，
  支持断点续跑（已有成品默认跳过）、`--force`、`--only <技能名>`。
- **运行时**：`LoadSkillVoiceClips()` 按 `KnownSkillNames` 加载；独立 `_skillVoicePlayer`
  （-2 dB）与独立队列，最多排队 4 条，不打断卡牌报牌语音/装备音效。
  连续多条台词之间固定留 **0.45 秒气口**（从上一条播完开始计时），不会首尾贴死或重叠。
  - 人类点击主动技能按钮（`RenderSkillButtons`）或选择转化技出牌（`ExecutePlayOption`）时
    立即清队列并播报对应技能台词；转化技不再同时报牌名，避免两条语音叠放。
  - AI/被动/觉醒技由主循环 `ProcessNewLogPlays` 逐条扫描新日志中的 `[技能名]` 识别并播报；
    卡牌名不在技能集合中，不会误触发。同一技能 0.9 秒日志去抖 + 当前播放/排队去重，
    主动技按钮播报后 0.9 秒内到达的同一次引擎日志不会重复播报。
  - 日志触发的台词（包括人类自己的被动技）不会抢断正在播报的其他角色台词，只按顺序入队；
    只有玩家主动点击技能/转化技才会立即插播。
  - 新开对局清空技能台词队列/去抖表/间隔计时并停止播放器。
