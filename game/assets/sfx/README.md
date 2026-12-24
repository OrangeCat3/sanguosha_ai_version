# 战斗音效：掉血 / 回血 / 装备牌攻击

装备牌**不再朗读名字**，打出时改为播放攻击/格挡/坐骑音效；由
[`tools/make_equip_sfx.py`](../../../tools/make_equip_sfx.py) 程序合成的原创短音效，
无外部素材版权问题；44100 Hz / 单声道 / 16-bit WAV。

| 文件 | 用于 | 听感设计 | 时长 |
| --- | --- | --- | ---: |
| `equip_weapon.wav` | 其余近战武器 | 挥斩 + 金属命中 | 0.64s |
| `equip_weapon_bow.wav` | **麒麟弓、诸葛连弩** | 弓弦释放 + 箭矢破风 + 命中 + 受惊马蹄（麒麟弓射马） | 0.82s |
| `equip_armor.wav` | 防具 | 厚重格挡 + 甲片闷响 | 0.52s |
| `equip_offensive_horse.wav` | 进攻马 | 快速四连蹄声 + 轻铃（冲锋） | 0.58s |
| `equip_defensive_horse.wav` | 防御马 | 慢而重的三连蹄声 + 马铃（踏地） | 0.72s |
| `equip_treasure.wav` | **宝物【木牛流马】安装** | 木箱落位 + 四声棘轮收紧 + 青铜门闩「咔哒」+ 木框沉稳 | 0.66s |

**宝物专属**：`EquipSlot.Treasure` 使用 `equip_treasure.wav`（安装）；发动木牛流马技能时额外播放
独立的 `treasure_activate.wav`（0.88s，**发动**：升调齿轮绞盘声 + 9 记棘轮急响 + 木锁 + 清亮宝物铃音与
细碎 shimmer），与安装音明显不同；两者均由 `tools/make_treasure_sfx.py` 原创合成，44100 Hz / 单声道 /
16-bit，不占用外部素材。木牛流马安装/储牌/转运动画使用 `game/assets/ui/treasure_gear.png`
（`tools/make_treasure_gear.py` 生成）。

### 其他装备 / 武器的发动音（与安装音分离）

安装音沿用上表分类音（武器/弓/防具/两马）；装备效果真正发动时改播独立的发动音，
由 `tools/make_equipment_activate_sfx.py` 原创合成，44100 Hz / 单声道 / 16-bit：

| 文件 | 用于 | 听感设计 | 时长 |
| --- | --- | --- | ---: |
| `weapon_activate_fast.wav` | 青釭剑、青龙偃月刀、麒麟弓、寒冰剑、朱雀羽扇、诸葛连弩、雌雄双股剑 | 清亮金属「铮」+ 快速 slash 风声 + 小 spark，无落地 clank | 0.55s |
| `weapon_activate_heavy.wav` | 贯石斧、古锭刀、方天画戟、丈八蛇矛 | 低频冲击 + 深金属余振 + 粗粝气流 | 0.66s |
| `armor_activate_guard.wav` | 八卦阵、仁王盾、藤甲 | 保护罩脉动 + 清亮双段护符铃音 + 轻微低 pulse | 0.62s |
| `armor_activate_bless.wav` | 白银狮子（失去回血） | 上行星银铃音（4 组泛音）+ 细 shimmer | 0.78s |

每件装备在基础音色上应用 **0.78–1.18 的音高倍率**（如方天画戟 0.78、贯石斧 0.82、寒冰剑 1.14、
白银狮子 1.12），进一步区分同一类武器/防具；独立 `_equipmentActivatePlayer`（-4 dB）不打断报牌语音。
纯被动坐骑（赤兔/大宛/紫骍/的卢/绝影/爪黄飞电/骅骝）没有离散的发动日志，安装时播对应马匹
安装音并播放「骑」印章落座动画；其距离效果为常驻被动。发动动画统一为座位上的「武/防」印章扩散 +
光环 + 金标题，与安装时的「卡面落入旋转印章」区分。

另有 `damage.wav`（**0.18s，掉血 / 扣血：OL 风格的干脆「啪」一下**）与 `heal.wav`（0.78s，回血：上行铃音 +
轻 shimmer）；`_hpSfxPlayer`（-3 dB）在 HP 减少/增加时播放。

- `damage.wav` 为 **Slap Alert 的 CC0 真实拍击录音「Slap」原样文件**（sharp crack + low thump，
  0.18s，44100 Hz / 单声道 / 16-bit PCM，峰值 0.92）；不是 OL 原音频拷贝，也非合成音。
  来源与许可见 `art/_source/sfx_downloads/slapalert/README.md`；CC0 1.0，无需署名。
  `tools/make_combat_sfx.py` 默认只生成 `heal.wav`，不会再覆盖 `damage.wav`；
  脚本里的 `damage()` 合成函数仅作为离线后备保留。

装备音效通过 `CardDefinition.Id / EquipSlot` 选择；人类出装备与电脑出装备都会播放；
独立于语音播放器，不打断对白。试听：`art/_source/equip_sfx_preview.html`。
