# 美术素材来源

## Google 图像生成（经用户确认）

当前接入的 Tripo Studio MCP 只有 3D 工作流，没有 2D 文生图工具。经用户确认，改用本会话已配置的
Google 图像模型（`google/gemini-3-pro-image-preview`）生成界面原图。原图保存在
`art/_source/concept/`，处理后接入 `game/assets/ui/`：

| 原图 | 用途 | 接入文件 |
| --- | --- | --- |
| `image-2685ebe9.jpg` | 16:9 水墨古战场背景（远山、战旗、红日、营火、中央留空） | `game/assets/ui/table_bg.jpg` |
| `image-33f6855f.jpg` | 16:9 黑漆金边云纹命令面板（9-slice 用在主菜单与出牌提示面板） | `game/assets/ui/command_panel.jpg` |
| `image-6c9b1b27.jpg` | 2:3 黑漆金边「水墨波纹」卡面；裁切 `(102,130)-(750,1112)` 为 648×982 | `game/assets/ui/card_face.jpg` |

说明：seat-frame 与 card-back 两张图生成时超时，未使用；仍以既有牌桌与无牌背的方式显示。

## Tripo 3D 资产

青铜虎符（`game/assets/models/tiger_tally.glb`）由 `tripo_text_to_model`（HD v3.1，
`texture=false`，`face_limit=5000`）生成；Tripo export 的 meshopt GLB 先用 Blender 5.2
转为未压缩 GLB。任务/模型/导出 ID 见 `docs/acceptance.md`。

## GUI v2 素材（Gemini，经用户确认继续使用）

### 首批核心 8 将立绘（3:4，裁切/缩放为 600×800）

| 武将 | 源图 | 游戏文件 |
| --- | --- | --- |
| 孙权 | `image-63ac7e8a.jpg` | `game/assets/portraits/sunquan.jpg` |
| 曹操 | `image-9c448049.jpg` | `game/assets/portraits/caocao.jpg` |
| 貂蝉 | `image-fd22c02c.jpg` | `game/assets/portraits/diaochan.jpg` |
| 黄月英 | `image-6a20645e.jpg` | `game/assets/portraits/huangyueying.jpg` |
| 诸葛亮 | `image-3311e62b.jpg`（裁掉白边） | `game/assets/portraits/zhugeliang.jpg` |
| 刘备 | `image-57a81337.jpg` | `game/assets/portraits/liubei.jpg` |
| 关羽 | `image-3a9330ed.jpg`（小幅内裁） | `game/assets/portraits/guanyu.jpg` |
| 张飞 | `image-1d6a5bf1.jpg` | `game/assets/portraits/zhangfei.jpg` |
| 司马懿 | `image-2a491e94.jpg` | `game/assets/portraits/simayi.jpg` |
| 夏侯惇 | `image-42b6dfb6.jpg`（裁掉纸边） | `game/assets/portraits/xiahoudun.jpg` |
| 张辽 | `image-ef9034a1.jpg` | `game/assets/portraits/zhangliao.jpg` |
| 许褚 | `image-3b11f140.jpg`（裁掉纸边） | `game/assets/portraits/xuchu.jpg` |
| 郭嘉 | `image-7b8f36c6.jpg`（裁掉纸边） | `game/assets/portraits/guojia.jpg` |
| 甄姬 | `image-1079244c.jpg`（裁掉纸边） | `game/assets/portraits/zhenji.jpg` |
| 赵云 | `image-56b38926.jpg`（裁掉底部白边） | `game/assets/portraits/zhaoyun.jpg` |
| 马超 | `image-785515bb.jpg`（裁掉底部白边） | `game/assets/portraits/machao.jpg` |
| 周瑜 | `image-ef4b568b.jpg` | `game/assets/portraits/zhouyu.jpg` |
| 大乔 | `image-56016f8f.jpg`（裁掉纸边） | `game/assets/portraits/daqiao.jpg` |
| 吕布 | `image-09d25fce.jpg` | `game/assets/portraits/lvbu.jpg` |
| 华佗 | `image-be6992e3.jpg`（裁掉底部白边） | `game/assets/portraits/huatuo.jpg` |
| 甘宁 | `image-b16b94e6.jpg`（裁掉纸边） | `game/assets/portraits/ganning.jpg` |
| 吕蒙 | `image-786a3169.jpg` | `game/assets/portraits/lvmeng.jpg` |
| 黄盖 | `image-966fe964.jpg` | `game/assets/portraits/huanggai.jpg` |
| 陆逊 | `image-c0f3f36f.jpg` | `game/assets/portraits/luxun.jpg` |
| 孙尚香 | `image-2ce436dc.jpg` | `game/assets/portraits/sunshangxiang.jpg` |
| 夏侯渊 | `image-ff79c9ad.jpg`（裁掉纸边） | `game/assets/portraits/xiahouyuan.jpg` |
| 曹仁 | `image-185f0c2e.jpg` | `game/assets/portraits/caoren.jpg` |
| 黄忠 | `image-af7b0f87.jpg` | `game/assets/portraits/huangzhong.jpg` |
| 魏延 | `image-064039f8.jpg` | `game/assets/portraits/weiyan.jpg` |
| 小乔 | `image-720a0513.jpg` | `game/assets/portraits/xiaoqiao.jpg` |
| 周泰 | `image-ba05799c.jpg` | `game/assets/portraits/zhoutai.jpg` |
| 张角 | `image-cc564e27.jpg`（裁掉纸边） | `game/assets/portraits/zhangjiao.jpg` |
| 于吉 | `image-d3873552.jpg`（裁掉纸边） | `game/assets/portraits/yuji.jpg` |
| 神关羽 | `image-c3915051.jpg`（裁掉纸边） | `game/assets/portraits/shenguanyu.jpg` |
| 神吕蒙 | `image-f013fb3a.jpg` | `game/assets/portraits/shenlvmeng.jpg` |
| 典韦 | `image-0ecd7245.jpg`（裁掉纸边） | `game/assets/portraits/dianwei.jpg` |
| 荀彧 | `image-5f1379fc.jpg`（裁掉纸边） | `game/assets/portraits/xunyu.jpg` |
| 庞统 | `image-8800a937.jpg`（裁掉纸边） | `game/assets/portraits/pangtong.jpg` |
| 卧龙诸葛亮 | `image-c8dd890a.jpg` | `game/assets/portraits/wolongzhugeliang.jpg` |
| 太史慈 | `image-6eb61444.jpg`（裁掉纸边） | `game/assets/portraits/taishici.jpg` |
| 袁绍 | `image-b8302695.jpg` | `game/assets/portraits/yuanshao.jpg` |
| 颜良&文丑 | `image-f92603f6.jpg`（双人立绘） | `game/assets/portraits/yanliangwenchou.jpg` |
| 庞德 | `image-abdc46d9.jpg`（裁掉底部白边） | `game/assets/portraits/pangde.jpg` |
| 神周瑜 | `image-712cb1cc.jpg` | `game/assets/portraits/shenzhouyu.jpg` |
| 神诸葛亮 | `image-b7988f5a.jpg` | `game/assets/portraits/shenzhugeliang.jpg` |
| 曹丕 | `image-8a4cc3f0.jpg` | `game/assets/portraits/caopi.jpg` |
| 徐晃 | `image-55214837.jpg` | `game/assets/portraits/xuhuang.jpg` |
| 孟获 | `image-92bd0a89.jpg` | `game/assets/portraits/menghuo.jpg` |
| 祝融 | `image-214fa99c.jpg` | `game/assets/portraits/zhurong.jpg` |
| 孙坚 | `image-70396ac4.jpg` | `game/assets/portraits/sunjian.jpg` |
| 鲁肃 | `image-67e6a2d4.jpg` | `game/assets/portraits/lusu.jpg` |
| 董卓 | `image-d168dc7f.jpg`（裁掉纸边） | `game/assets/portraits/dongzhuo.jpg` |
| 贾诩 | `image-e7729a60.jpg`（裁掉底部白边） | `game/assets/portraits/jiaxu.jpg` |
| 神曹操 | `image-ae896b54.jpg`（裁掉纸边） | `game/assets/portraits/shencaocao.jpg` |
| 神吕布 | `image-f0dcd679.jpg` | `game/assets/portraits/shenlvbu.jpg` |
| 张郃 | `image-24297e0b.jpg`（裁掉底部白边） | `game/assets/portraits/zhanghe.jpg` |
| 邓艾 | `image-fddbad2f.jpg` | `game/assets/portraits/dengai.jpg` |
| 姜维 | `image-317a1149.jpg`（裁掉纸边） | `game/assets/portraits/jiangwei.jpg` |
| 刘禅 | `image-a67aa861.jpg` | `game/assets/portraits/liushan.jpg` |
| 孙策 | `image-be1d3909.jpg` | `game/assets/portraits/sunce.jpg` |
| 张昭&张纮 | `image-eba9a2d9.jpg`（双人立绘，裁掉纸边） | `game/assets/portraits/zhangzhaozhanghong.jpg` |
| 蔡文姬 | `image-57d96c42.jpg`（裁掉纸边） | `game/assets/portraits/caiwenji.jpg` |
| 左慈 | `image-f5cc99a0.jpg` | `game/assets/portraits/zuoci.jpg` |
| 神司马懿 | `image-e771ecb9.jpg` | `game/assets/portraits/shensimayi.jpg` |
| 神赵云 | `image-226d25f2.jpg`（裁掉底部白边） | `game/assets/portraits/shenzhaoyun.jpg` |

拼版预览：`art/_source/portraits_contact_sheet.jpg`。

### 一将成名 2011 补全（11 名，3:4，裁切/缩放为 600×800）

| 武将 | 源图 | 游戏文件 |
| --- | --- | --- |
| 曹植 | `image-be847da5.jpg` | `game/assets/portraits/caozhi.jpg` |
| 张春华 | `image-0a9249c8.jpg` | `game/assets/portraits/zhangchunhua.jpg` |
| 于禁 | `image-f69fac9f.jpg` | `game/assets/portraits/yujin.jpg` |
| 徐庶 | `image-95c507fe.jpg` | `game/assets/portraits/xushu.jpg` |
| 马谡 | `image-78f42d8c.jpg` | `game/assets/portraits/masu.jpg` |
| 法正 | `image-58085920.jpg` | `game/assets/portraits/fazheng.jpg` |
| 凌统 | `image-e8730631.jpg` | `game/assets/portraits/lingtong.jpg` |
| 吴国太 | `image-d7a76756.jpg` | `game/assets/portraits/wuguotai.jpg` |
| 徐盛 | `image-6bf9afad.jpg` | `game/assets/portraits/xusheng.jpg` |
| 高顺 | `image-1955d224.jpg` | `game/assets/portraits/gaoshun.jpg` |
| 陈宫 | `image-6bcc5827.jpg` | `game/assets/portraits/chengong.jpg` |

新扩展包映射与拼版预览：`art/_source/portraits_yjcm2011_manifest.json`、
`art/_source/portraits_yjcm2011_contact_sheet.jpg`；全量 76 将拼版见
`art/_source/portraits_contact_sheet.jpg`。

### 其他新增界面件

| 源图 | 用途 | 游戏文件 |
| --- | --- | --- |
| `image-e91f6163.jpg` / `gui_bg_day.jpg` | 青绿山水白天牌桌背景（全屏） | `game/assets/ui/table_bg_day.jpg` |
| `image-778e32da.jpg`（裁边并缩放到 400×600） | 红金龙纹牌背，用于牌堆与弃牌堆 | `game/assets/ui/card_back.jpg` |

### 完成情况

- ✅ **76 / 76 名武将立绘全部生成并校验**（标准/风/火/林/山 + 一将成名 2011 共 76 个 `GeneralCatalog` id 与 `game/assets/portraits/<generalId>.jpg` 一一对应；缺图「将」字牌回退仅作兼容保留）
- 后续可选增强：座位框、技能图标等尚未单独生成贴图；当前用 `StyleBoxFlat` / `StyleBoxTexture` 古金边框与 Godot `Tween` 动画程序化实现。

### 手牌牌面插画（44 / 44 种牌）

- 使用 Gemini 3:4 生成，按 `CardCatalog` 的 44 个 definition id 逐张对应；原图 896×1200，成品裁切/统一为 384×528。
- 成品：`game/assets/cards/<definitionId>.jpg`；原图：`art/_source/concept/image-*.jpg`。
- 映射表：`art/_source/cards_manifest.json`；总览拼版：`art/_source/cards_contact_sheet.jpg`。
- 覆盖：杀/闪/桃/火杀/雷杀/酒，全部锦囊、延时锦囊，全部武器、防具、坐骑，以及新装备【木牛流马】
  （`muniu`，源图 `image-99210783.jpg`，裁掉画面四周黑边后统一为 384×528）。

### 勾玉体力图标

- `game/assets/ui/magatama_full.png`、`magatama_empty.png`：用 Python/Pillow 程序绘制的青玉勾玉（256×256，带孔、描边、渐变高光），不占用 Gemini 生图额度。

### MiMo TTS 试音

- `art/_source/mimo_tts_test/`：MiMo-V2.5-TTS 初版试音（主预览为最终选用的冰糖 5 条；历史对比共 16 条）、裁剪版、manifest 和自包含的 `preview.html` 试听页（音频 Base64 内嵌）。生成脚本 `tools/mimo_tts_probe.py`，说明见该目录 README。全套 21 条非装备卡牌语音已接入 `game/assets/voice/`。

### 装备 / 防具 / 坐骑安装音效与全套卡牌语音

- 运行时卡牌语音：`game/assets/voice/` 下 21 个非装备牌 definition id 对应的冰糖 WAV + `manifest.json`；由 `tools/mimo_tts_card_voices.py` 批量生成/补齐。装备牌不朗读名字。
- 战斗音效：`game/assets/sfx/equip_*.wav`（近战斩击/弓箭射击/防具格挡/进攻马冲锋/防御马踏地）+ `damage.wav` / `heal.wav`（掉血/回血），程序合成原创，含麒麟弓专用弓箭音效；试听页 [equip_sfx_preview.html](_source/equip_sfx_preview.html)。

### 技能发动台词（MiMo TTS，141 条）

- **成品**：`game/assets/voice/skills/<技能名>.wav`；141 条 = `GeneralCatalog` 当前 76 名武将的
  138 个技能 + `急袭` / `极略` / `木牛流马`。24 kHz / 单声道 / 16-bit，裁后 1.56–3.63 秒
  （中位 2.25 秒），无超长停顿。
- **音色**：MiMo-V2.5-TTS 四个预置音色：白桦 50、苏打 71、冰糖 12、茉莉 8；按技能所属武将
  的性别与气质分配（豪迈男将 / 沉稳谋士 / 温润女声 / 清冷女将）。全部为本项目原创短句，
  未使用官方游戏语音。
- **映射/提示词**：`game/assets/voice/skills/manifest.json`（逐条含 skill、text、voice、style、
  owners、raw、file、时长与停顿）；原始响应：`art/_source/mimo_tts_test/skills_raw/<技能名>.wav`。
- **生成脚本**：`tools/mimo_tts_skill_lines.py`（支持断点续跑 / `--force` / `--only` / `--workers`）。
  提示词保持简短，避免长风格描述导致 TTS 在句间插入 1 秒以上停顿；首次试生成时「制衡」7.2 秒，
  改短风格后 2.43 秒。
