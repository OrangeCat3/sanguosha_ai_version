# GUI v2 重做规划

参考：用户提供的《三国杀OL》身份局截图。目标不是把现有面板“美化一下”，而是做一套
**山水战场底图 + 环形武将座位 + 右侧聊天/日志 + 右下自己的武将牌 + 左下扇形手牌 + 中央出牌区**
的完整牌桌 GUI。继续使用当前配置的 Gemini 图像生成 API（用户已确认并补充额度）。

## 1. 当前版本还差什么

- 座位还是「将」字占位牌，没有武将立绘；没有势力色、座次朝向、阵亡/翻面/连环的图标语言
- 没有可点击的技能按钮栏；出牌/技能仍是纵向文字列表
- 没有牌堆/弃牌堆实体、抽牌/出牌/伤害/回复/回合开始等动画
- 没有参考图里的聊天频道标签、房间信息、装备栏图标与牌背
- 大厅 / 结算 / 选将仍是普通表单，没有统一的美术语言
- 现有布局仍是固定像素，窗口放大/缩小不自适应

## 2. 视觉规范

- 设计分辨率 **1600×900**；Godot 项目设置 `canvas_items` 拉伸，16:9 等比适配
- 主色：墨黑 `#0b1114`、黛青 `#17333b`、古金 `#d6b36a`、朱砂 `#9d2c22`
- 字体：标题用书法/宋体（系统字体或生成的字标图），正文用微软雅黑
- 原画方向：**写实厚涂水墨 + 青绿山水**（比当前黄昏暗调更接近参考图的青绿明亮山水）
- 所有生成图里不依赖 AI 写中文：文字一律由 Godot `Label` 叠加，避免错字

### 目标布局（1600×900）

```text
┌ 顶栏 0..44：标题/OMEN 回合/阶段/主菜单 ───────────────────────────────────┐
│ 56..280    [座位]   [座位]   [座位]（8人）      ┌右栏 1270..1580────────┐ │
│ 272..500 [座][座]  ┌ 中央出牌区 210..1060 ┐ [座][座] │ 牌堆/弃牌/轮次 信息框  │ │
│                    │ 合法行动/选牌/技能   │         │ 日志 · 聊天 标签栏    │ │
│                    └──────────────────────┘         ├────────────────────┤ │
│ 600..880  你的手牌区（卡牌扇形/可放大）              │ 自己的武将大卡      │ │
│                                                      │ 立绘+血条+技能按钮  │ │
└──────────────────────────────────────────────────────┴────────────────────┘
```

- **座位**：5 人 = 上 2 + 左右各 1；8 人 = 上 3 + 左右各 2；自己永远右下
- 每个对手牌：立绘头像（或势力色「将」字 fallback）+ 姓名 + 武将/势力 + 血条 + 手牌数 +
  装备/判定/连环/翻面/阵亡标记；当前回合金色呼吸边框
- 自己的牌：大号立绘 + 武将名 + 势力 + 血条 + 手牌数 + **独立技能按钮栏** + 装备栏
- 中央：当前提示文字 + 选项列表（图标化按钮）+ 目标高亮 + 读条/说明
- 右栏：牌堆/弃牌堆实体（牌背图 + 数字）+ 回合数 + 「房/会/私」风格聊天记录（用当前日志）

## 3. 资产清单（全部经 Gemini，先做小样再批量）

### A. 武将立绘（65 张，3:4 竖图）

- 文件：`game/assets/portraits/<general_id>.png`；512×680 或 640×800
- 提示词模板：*original Three Kingdoms-era Chinese [角色类型]，[性别/年龄/气质]，[服饰/兵器/道具]，
  半身胸像，写实厚涂水墨，青绿/朱砂/暗金配色，深色柔光背景，无文字、无边框、无水印、无血腥*
- 每个武将用 `GeneralCatalog` 的 name / kingdom / gender 生成差异化描述，保持画风同一套
- 先手生成 **8 张核心验证**：孙权、曹操、貂蝉、黄月英、诸葛亮、刘备、关羽、张飞
  （正好覆盖 5 人默认局），刷新桌面确认后再批量剩余 57 张
- 缺图 fallback 继续用「将」字牌，不阻塞游戏

### B. 界面件（约 15 张）

| 资产 | 用途 |
| --- | --- |
| `bg_table_day.jpg` | 青绿山水战场背景（1600×900，中央留空） |
| `bg_menu.jpg` / `bg_settlement.jpg` | 主菜单 / 结算底图 |
| `seat_frame.png` + `seat_frame_active.png` | 座位框（金边、角饰），当前角色高亮 |
| `self_panel.png` | 右下自己的大牌框 |
| `panel_command.png`（已有） | 中央出牌面板 9-slice |
| `panel_log.png` | 右侧聊天/日志 9-slice |
| `card_face.png`（已有，重生成更清晰版） | 卡面底图 9-slice |
| `card_back.png` | 牌堆/弃牌堆/牌背 |
| `button_normal/hover/pressed/disabled.png` | 按钮 4 态（可同图 modulate） |
| `hp_full.png` / `hp_empty.png` / `faction_{wei,shu,wu,qun,shen}.png` | 血条/势力图标 |
| `icon_skill_*.png`（8~12 张） | 攻击/防御/治疗/锦囊/装备等通用技能图标 |

### C. VFX 贴图（约 6 张）

`vfx_slash.png`（墨痕刀光）、`vfx_ink_splash.png`（受击墨溅）、`vfx_heal_glow.png`、
`vfx_ring.png`（回合/目标环）、`vfx_seal_win.png` / `vfx_seal_lose.png`

`art/_source/` 保留原图 + `manifest.json`（prompt、文件、生成时间），方便重生成/替换。

## 4. 动画清单

统一用 Godot `Tween`，0.15~0.45 秒；**不阻塞决策**，不延迟主机权威逻辑。

| 事件 | 表现 |
| --- | --- |
| 抽牌 | 牌背从牌堆飞出，翻面缩放到手牌位置；手牌依次淡入 |
| 出牌 | 选中手牌抬起（scale 1.08 + 上移），飞到中央后淡出/进弃牌堆 |
| 选牌 | 手牌 hover 抬起、选中加金色描边、确认后全部回落 |
| 选目标 | 可点座位金环呼吸 / hover 提亮；选择后目标环锁定 |
| 伤害 | 座位短促位移抖动 + 红色闪 + `-N` 浮字；血条 Tween 下降 |
| 回复 | 绿色光晕 + `+N` 浮字；血条 Tween 上升 |
| 回合切换 | 当前座位金框呼吸 1.2s；中央阶段徽标切换淡入 |
| 技能发动 | 技能按钮闪金 + 技能名浮字；可选墨圈扩散 |
| 濒死 | 屏幕边缘红色呼吸 + 计数/求桃提示脉冲 |
| 胜负 | 半透明墨色盖层 + 胜利/失败印章缩放砸下 + 结算清单逐行淡入 |
| 通用 | 按钮 hover/pressed 缩放 1.02；面板滑入/淡出；3D 虎符保留 |

## 5. 代码重构

当前 `Main.cs` 已超过 1500 行，继续堆会失控。拆为 partial/组件：

- `GameTableController`：座位位置、5/8 人布局、窗口 resize 自适应
- `SeatCardView`：对手/自己座位组件（立绘、血条、状态、目标高亮）
- `HandView`：手牌扇形、选中/悬停、出牌动画
- `PromptPanel`：决策文本、选项按钮、选牌/选目标
- `RightRail`：牌堆/弃牌/日志/聊天标签
- `Main.Animations.cs`：基于 `GameView` 前后 diff 的动画调度（hp、手牌数、当前玩家、胜者）
- `UiAssetCache`：加载 `res://assets/...`，缓存 Texture，缺图 fallback

约束：Core 只读；无论 UI 动画是否完成，`ResolveDecision` 的协议/时序不变。
动画只由 `GameView` 刷新触发，不依赖引擎内部私有状态，客户端同样生效。

## 6. 实施顺序

- **P0 本轮**：本规划 + 资产生成批次表 + 风格小样（不写新逻辑）
- **P1 骨架**：拆组件，落 1600×900 新布局，先继续用现有三张图；5/8 人截图验收
- **P2 资产**：先批 8 张核心立绘 + 座位框/牌背/按钮/血条/势力图标，接入选将页与牌桌；
  确认风格后批剩余 57 张立绘
- **P3 决策 UX**：技能按钮栏、目标座位高亮、选牌卡面高亮、牌堆/弃牌实体、聊天标签
- **P4 动画/VFX**：上表逐项 Tween + 浮字 + 墨痕 + 胜负印章
- **P5 大厅/结算**：菜单、主机大厅、客户端等待、结算统一换皮 + 窗口缩放验收

## 7. 验收标准

- 1600×900 与窗口缩放后：无文字截断/控件溢出；5 人与 8 人局座位、手牌、出牌区均可操作
- 主菜单、选将页、牌桌、结算页均使用同一套青绿水墨 + 古金 UI
- 每位出场的武将有独立立绘；缺图有「将」字 fallback
- 抽牌/出牌/选牌/伤害/回复/回合/胜负动画可重复触发，且 223 项规则测试与 TCP 联机测试仍全绿
- `dotnet build` 0 warning；`godot_run_headless` 退出码 0
- 产出 5 人 / 8 人 / 结算三张真实窗口截图，保存到 `docs/screenshots/`

## 8. 批次与风险

- 生图按 4 张以内小批请求，失败只重试该张；超时不无限重试
- 先 8 张立绘锁风格，用户确认后再批量 57 张；原图/裁切图都保留
- Gemini 生成中文不可靠：字标/标题采用 Godot 字体叠加或单独生成无字印章
- 65 张立绘 + 15 界面件 + 6 VFX 的耗时取决于 API 排队；如果超时，先保证 UI 件与核心 8 将，
  其余立绘分批补齐（fallback 永远可用）

## 9. 实施结果（已落地）

- **立绘 65 / 65**：`game/assets/portraits/<generalId>.jpg`，统一 600×800；已与
  `GeneralCatalog` 的 65 个 id 自动校验一一对应，缺图 fallback 保留。原图与映射见
  `art/_source/concept/`、`art/README.md`。
- **牌桌美术**：青绿山水白天背景 `table_bg_day.jpg`、红金龙纹 `card_back.jpg`（牌堆/弃牌）、
  黑金 9-slice `command_panel.jpg` 与 `card_face.jpg`；主菜单、牌桌、结算均复用同一套山水 +
  古金面板。
- **布局**：1600×900；5 人 = 上 2 + 左右各 1，8 人 = 上 3 + 左右各 2，自己在右下大牌；
  右栏为牌堆、弃牌、牌局记录；手牌区在左下；`window/stretch/mode=canvas_items` +
  `aspect=keep`。
- **决策**：自己座位内嵌独立技能按钮栏（仅出牌阶段合法技能，可 hover 放大）；选牌行有
  勾选 + 金色高亮；牌堆/弃牌数量实时刷新；当前行动者高亮。
- **Tween / VFX**：手牌入场淡入放大、手牌与技能 hover、出牌飞牌、当前回合脉冲、
  受伤抖屏 + 红闪 + `-N` 浮字、回复绿光 + `+N` 浮字、1 点体力红色呼吸、胜利横幅。
- **验收截图**（1600×900 真实窗口）：[主菜单](screenshots/gui-v2-menu.png)、
  [5 人牌桌](screenshots/gui-v2-5p.png)、[8 人牌桌](screenshots/gui-v2-8p.png)、
  [选牌高亮](screenshots/gui-v2-selection.png)。
- **自动验证**：`dotnet build` 0 warning / 0 error；`dotnet test` 223/223 通过；
  `godot_run_headless` exit 0。

### 实现方式差异 / 后续可选增强

- 没有单独生成 seat_frame / button / hp / faction / icon / VFX 贴图：座位框、按钮、血条、
  技能按钮、伤害红闪与墨色反馈改用 `StyleBoxFlat` / `StyleBoxTexture` + Godot `Tween`
  程序化实现，减少外部依赖；视觉与功能不受影响。
- `Main.cs` 仍为单文件（未拆成多个 partial / 组件文件），但 Core 保持只读、
  `ResolveDecision` 协议与时序未改。
- 当前目标选择仍以当前合法行动的文本选项呈现，未单独做「点击目标座位 + 目标金环」；
  聊天频道切换（房/会/私）未实现，保留牌局记录栏。

## 10. 第二轮：布局再优化 + 直接出牌（已完成）

### 布局

- 出牌阶段隐藏原来 890×380 的中央选项面板，改为顶部一条紧凑的出牌提示条（阶段提示、
  选牌/目标状态、上下文操作）；只有非出牌阶段决策（响应、弃牌、结算等）才展开原面板。
- 手牌放大为 110×152 并水平居中，底部增加半透明手牌托盘；自己大牌加高到 324×470，
  日志栏压缩到 324×356，山水牌桌中央留空。

### 直接出牌（出牌阶段不再显示出牌选项列表）

- 点击手牌选牌：被选手牌金框 + 放大提亮；非法的牌在顶部提示「这张牌现在不能使用」。
- 无需目标的牌（装备、无中生有、桃等）单击即直接使用。
- 需要目标的牌会在可选座位画绿框/「可选目标」，点击座位：单目标卡立即出牌；
  多目标卡（铁索连环等）可勾选多名目标后点「出牌」确认。
- 同一张牌有多个合法形态时，顶部显示少量上下文切换按钮（如朱雀羽扇·火杀、铁索重铸、
  武圣/龙胆等），点击切换形态；「重铸」「取消选牌」「结束出牌阶段」也在出牌条中。
- 技能仍走自己座位的独立技能按钮栏；`ChooseCards` / `ChooseOption` 等非出牌阶段响应
  仍使用原决策面板（尚未改为直接点手牌）。
- 截图更新：[新布局 5 人](screenshots/gui-v2-5p.png)、[新布局 8 人](screenshots/gui-v2-8p.png)、
  [选中手牌 + 目标座位高亮](screenshots/gui-v2-selection.png)。

## 11. 手牌表现优化（已完成）

> 注：用户在 §12 反馈不要扇形弧线、要像三国杀 OL 一样横向排列并显示牌面插画；本节扇形效果已被 §12 取代。

- 手牌按数量形成轻微**扇形弧线**（最多 ±5°），外侧略向下沉，保持文字可读；空槽也固定命中区，
  悬停时不会因为卡片移动导致鼠标进出抖动。
- **悬停**：手牌从槽内平滑上浮 17px、回正、放大 1.08 倍并浮现亮金描边，同时提到相邻手牌之上；
  移出后平滑回到扇形位置。截图：[手牌悬停](screenshots/gui-v2-hand-hover.png)。
- **选中**：再上浮 22px、回正到 1.14 倍、金框 + 暖色提亮，与未选手牌区分明显；
  随后绿框/「可选目标」座位照常出现。
- **入场**：新抽到的牌依次错峰 35ms，自下方旋转淡入并 Back 回弹到扇形位；选中的牌不重复播放入场。
- 弧线和旋转下卡片尺寸保持 110×152，容器裁剪/换行问题已修复（延迟固定尺寸）。

## 12. 手牌改回横向平铺 + 43 张牌面插画（按用户反馈）

- **取消扇形/旋转**：手牌严格水平一字排开、居中；只保留槽内悬停上浮 + 金边发光、
  选中上浮金框 + 暖色提亮、新牌 35ms 错峰淡入回弹。
- **43 / 43 种牌都有独立 Gemini 插画**：覆盖 `CardCatalog` 全部定义（杀/闪/桃/火杀/雷杀/酒、
  全部锦囊与延时锦囊、全部武器/防具/坐骑）。原始 3:4 图在 `art/_source/concept/image-*.jpg`，
  裁切为 384×528 的成品在 `game/assets/cards/<definitionId>.jpg`；对应表见
  `art/_source/cards_manifest.json`，总览见 `art/_source/cards_contact_sheet.jpg`。
- 手牌按 `CardView.DefinitionId` 懒加载插画并缓存；牌面为「插画 + 古金边框 + 左上花色点数 +
  底部牌名」；缺图时回退到原 `card_face.jpg`。出牌飞牌动画也复用同一牌面。
- 截图更新：[5 人 · 横向插画手牌](screenshots/gui-v2-5p.png)、
  [8 人 · 横向插画手牌](screenshots/gui-v2-8p.png)、
  [悬停上浮 + 金边](screenshots/gui-v2-hand-hover.png)、
  [选中 + 目标高亮](screenshots/gui-v2-selection.png)。

## 13. 放大手牌 + 左下头像与数值（按用户反馈）

- 手牌由 110×152 放大到 **148×204**（线性 +35%），牌名 24 号、花色点数 16 号、古金边框 3px。
- 手牌仍是横向一字排开、居中；7 张以上按可用宽度收紧间距并允许重叠，保持全部可见；
  悬停/选中的牌通过 ZIndex 提到最上层完整显示。
- 已做 14 张临时压力测试（inject 到 `GameView.Hand`）：间距约 61.8px、14 张全部落在手牌区内，
  悬停被叠住的牌会上浮并完整提到最前；最小间距由 58 降到 36，约 23 张以内仍可完整排入一行。
- 玩家自己的**头像与数值区移到手牌区左边**（`(8,548)`，248×284）：头像 + 名称/身份、
  武将名、`体力 hp/max`、`手牌 n`、装备/判定一行摘要、技能按钮栏；详细装备/判定/技能在 tooltip。
- 右侧栏改为全高牌局记录（牌堆/弃牌 + 可滚动记录区域）；下方左右各两名对手座位
  上移，给底部大卡与左下头像让位；手牌标题只保留「手牌 · n 张 · 点击出牌」。
- 截图更新：[5 人 · 放大手牌与左下头像](screenshots/gui-v2-5p.png)、
  [8 人](screenshots/gui-v2-8p.png)、[悬停](screenshots/gui-v2-hand-hover.png)、
  [选中 + 目标高亮](screenshots/gui-v2-selection.png)。

## 14. 出牌条贴近手牌 + 花色图标（按用户反馈）

- 出牌条从中央移到**手牌区正上方**（与手牌区同宽 952px 的单行条）：左侧显示阶段/选牌提示，
  右侧依次放「重铸」「出牌」「取消选牌」「结束出牌阶段」等操作；原手牌标题隐藏，手牌张数
  并入条内提示「出牌阶段 · 手牌 n 张 · …」。
- 手牌整体下移留出上浮空间，悬停/选中的牌不会盖住出牌条。
- 牌面的花色改为图标显示：`♠ ♥ ♣ ♦` + 点数（红桃/方片红系，黑桃/梅花浅金）；
  出牌条选牌文字、选牌列表等 `CardLabel` 同步使用花色图标。
- 截图更新：[5 人](screenshots/gui-v2-5p.png)、[8 人](screenshots/gui-v2-8p.png)、
  [悬停](screenshots/gui-v2-hand-hover.png)、[选中](screenshots/gui-v2-selection.png)。

## 15. 出牌全流程去选项化（按用户反馈）

- **ChooseCards（选牌/响应/弃牌）**：不再弹选项列表。直接在手牌区点击候选牌即可勾选/取消
  （被选手牌上浮 + 金框 + 提亮，候选牌亮边、非候选牌压暗）；自己的装备/判定候选会以
  真实牌面追加显示在手牌区右侧。确认/清空/取消都在下方出牌条；`1~1` 的单张选择点击即生效。
  截图：[制衡选牌直接点手牌](screenshots/gui-v2-choose-cards.png)。
- **ChooseOption**：目标是玩家的选项（`target:*`）直接高亮可点座位；花色/是否发动/短选项
  变成出牌条上的图形动作按钮；较长或多选分支才用 2 列面板按钮（不再是一列文字选项）。
- **ChooseTargetCard**：目标玩家的手牌以牌背卡牌呈现，装备/判定区以真实牌面卡牌呈现，
  点击牌面直接选取，tooltip 显示完整区域名称。
- 手牌点击分发统一到 `OnHandCardClicked`；玩法内核与 223 项规则测试未改动。

## 16. 勾玉体力 + 装备/判定槽位 + 对手信息重排（按用户反馈）

- 所有座位去掉红色进度条。**体力上限 ≤5 只显示勾玉**（`magatama_full.png` /
  `magatama_empty.png`，青玉满勾玉、暗色空勾玉）；自己头像区只留小字「体力」标签，不再叠加数字。
  **体力上限 >5 才用数字**（如董卓 `体力 8 / 8`、主公董卓 `9 / 9`），此时不画勾玉。
  勾玉为程序绘制的 256×256 PNG，位于 `game/assets/ui/`。
- 自己头像区是 108×146 完整头像 + `你 · 身份` / 武将 / 体力（勾玉或 >5 数字）/ `手牌 n`，
  下方是 3 列装备判定槽：**武器、防具、进攻马、防御马、判定**；有牌显示牌名并亮起金边，
  空槽显示暗色 `—`；完整信息仍在 tooltip。
- 其他玩家紧凑牌改成**横向布局**：左上角 `名字 + 身份` 一行；左侧 81×108 的 3:4 完整头像
  （不再把 126×74 的宽框裁成“只露脸”），右侧窄列显示 `手牌 n` / `横置` / `已阵亡`；
  头像下方是勾玉（或 >5 的数字）+ 5 个小槽位标签（武器/防具/攻马/守马/判定，有牌时高亮），
  tooltip 带完整装备与判定名。
- 延迟固定座位尺寸（142×174 / 248×284），确保新增槽位不会把座位/牌桌撑开；8 人两列座位不重叠。
- 截图更新：[5 人](screenshots/gui-v2-5p.png)、[8 人](screenshots/gui-v2-8p.png)、
  [5 人董卓 8/8 数字体力](screenshots/gui-v2-hp-over-5.png)。

## 17. 无懈可击「本轮不出」+ 牌桌式出牌展示

- **无懈可击询问**（`ChooseCardsRequest`，选 1 张、可取消、Prompt 含 `【无懈可击】`）在
  原有「取消」旁新增 **「本轮不出」** 按钮（tooltip：本回合内不再询问，下个回合恢复）。
  点击后记录 `_skipNullificationTurnNumber = view.TurnNumber`；本回合后续出现的无懈
  询问在 `RenderPrompt` 里直接 `Cancel` 并显示“本轮不再询问…等待结算…”，不再弹按钮。
  `TurnNumber` 变化（进入下一位玩家的回合）时自动清除。
  实测：卧龙诸葛亮（看破）用【无中生有】→ 第一次询问点「本轮不出」→ 诸葛亮出【无懈可击】
  后再一次询问自动取消，回到正常出牌阶段。
  截图：[无懈可击询问与“本轮不出”](screenshots/gui-v2-nullification.png)。
- **牌桌展示**：牌桌中央新增半透明「牌桌」区域（`_tableStage`，680×250）和
  `_tableCardLayer`。出牌/装备/响应时，牌面从手牌区（自己）或对应座位（其他玩家）
  飞向牌桌，带「玩家 · 牌名 → 目标」说明。**同一个回合内牌桌上的牌不再清理**；
  新增牌时全部当前回合的牌自动重排（最多按 4 张并排的间距，5 张起收紧间距并重叠，
  标题宽度跟着列宽裁剪，避免文字互相覆盖）。`TurnNumber` 变化（进入下一位玩家的回合）
  时才调用 `ClearTableCards()` 清空牌桌。
  本地/主机模式用新增日志（`uses/equips/recasts/plays/answers`）驱动其他玩家的出牌展示，
  并跳过人类自身日志避免重播；当 UI 跨多个回合才收到一批日志时，用
  `SkipLogsBeforeCurrentTurn()` 定位当前回合的 `Turn N starts:` 日志，不再把旧回合的牌
  补放到新回合牌桌上。牌桌布局 tween 按 holder 单独保存并 kill 旧的，避免连续出牌时
  多个 tween 抢同一个 position；客户端模式仍保留人类动作的即时牌桌展示。
  截图：[诸葛亮打出无懈可击的牌桌展示](screenshots/gui-v2-table-play.png)。
- 顺带修复卧龙诸葛亮「火计」模式下模式按钮与动作按钮都叫「使用【无中生有】」的重复问题：
  选中的模式若已有直接动作按钮，就不再重复渲染该模式的模式按钮。
- 语音接入见 §18（冰糖 5 条已接入运行时）。

## 18. 全卡牌冰糖语音 + 装备音效 + 电脑出牌节奏 + 日志显示名字

- **21/21 非装备牌语音齐全**：`game/assets/voice/{DefinitionId}.wav`（如 `sha.wav`、
  `huosha.wav`、`leisha.wav`、`guohe.wav`、`wuzhong.wav`），全部为
  `冰糖` 音色、24kHz / 单声道 / 16-bit；裁剪后 0.48–1.14s，21 条均无 ≥0.45s 内部长停顿。
  `manifest.json` 记录卡牌 id、名字、类别、提示词与时长；生成脚本
  `tools/mimo_tts_card_voices.py`。火杀、雷杀现在各有独立语音，不再借用「杀」。
  **装备/防具/坐骑按用户反馈不朗读名字**（22 个装备牌名原始试音只留档在
  `art/_source/mimo_tts_test/all_cards_raw/`，运行时文件已移除）。
- `BuildAudio()` 遍历 `CardCatalog.All` 并跳过 `CardCategory.Equipment`，用
  `AudioStreamWav.LoadFromFile()` 自动注册语音（缺文件会跳过），`_voicePlayer`（-1 dB）
  与按键/受伤/胜利提示音分开；
  人类出牌 `AnimateCardPlay()` / 响应 `AnimateResponseCard()` 立即播放（看破黑牌当无懈
  仍按提示播放「无懈可击」）；电脑的出牌由 `TryShowLoggedPlay()` 入队（最多 3 条），
  人类语音会清掉队列立即插播；新开对局清空队列。
- **电脑出牌最小间隙**：`SimpleBotAgent` 增加 `decisionDelayMilliseconds` 构造参数，
  本地/主机机器人使用 `AiDecisionDelayMs = 900`；`Main._Process` 在非人类决策等待期间
  每 0.12s 用当前引擎状态重建 `GameView` 并渲染（`AiUiRefreshInterval`），
  因此电脑每次出牌/决策至少相隔 0.9 秒，牌飞入、语音、日志逐步出现，不再瞬间跳完。
- **装备牌攻击音效（不是名称朗读）**：`game/assets/sfx/equip_weapon.wav`（近战挥斩）、
  `equip_weapon_bow.wav`（**麒麟弓/诸葛连弩专用**：弓弦 + 箭矢破风 + 命中 + 受惊马蹄，
  即用户说的“麒麟弓射马”）、`equip_armor.wav`（格挡）、`equip_offensive_horse.wav`
  （进攻马冲锋）、`equip_defensive_horse.wav`（防御马踏地），由 `tools/make_equip_sfx.py`
  程序合成（44.1kHz 单声道，0.52–0.82s）。
  `_equipSfxPlayer`（-6 dB）独立于语音；`PlayEquipSfxForCardName()` 用
  `CardDefinition.Category/EquipSlot/Id` 选择音效，人类出装备与电脑日志出装备都会播；
  装备牌不触发任何名称 TTS。
  试听：[装备攻击音效预览](../art/_source/equip_sfx_preview.html)。
- **日志显示名字**：`_logLabel` 显示前经 `FormatLogLineForDisplay()`：把 `Player N`、
  `player N`、`on N` 替换为 `PlayerName(view, N)`（`你` / `电脑·曹操` 等），
  `Player N's` → `名字 的`，并把回合开始日志里重复的括号名字收成一次。
  例：`Player 4 plays [无懈可击]` → `电脑·诸葛亮 plays [无懈可击]`；
  `Player 3 uses [杀] on 2.` → `电脑·黄月英 uses [杀] on 电脑·貂蝉.`
- 规则内核未改；`dotnet build` 0 警告、223 项测试通过、headless 启动 exit 0。

## 19. 火攻展示牌 + 掉血/回血音效

- **火攻展示牌**：`TryShowLoggedPlay()` 现在先匹配
  `Player N reveals card <id> (<Suit>).` 日志。用 `FindRevealedCardView()` 拿牌：
  自己手牌从 `view.KnownCards` 取；其他玩家被展示的牌从 `_engine.State.Card(id)` 取
  （构建 CardView：definitionId/name/suit/rank），把牌面按牌桌效果飞出来，标题为
  `玩家 · 展示【牌名】`。不会朗读牌名、也不会触发装备音效；与出牌同回合保留在牌桌上。
  实测思路：AI 使用火攻 → 我方 `火攻：请展示一张手牌` 点手牌（自动解析）→
  reveal 日志进入 `ProcessNewLogPlays` → 牌桌出现展示牌。
  实机截图（卧龙火计→无懈→反无懈→曹操展示【乐不思蜀】）：
  [火攻展示牌](screenshots/gui-v2-fireattack-reveal.png)。
- **掉血/回血音效**：新增 `game/assets/sfx/damage.wav`（0.48s，低频冲击 + 裂响）与
  `heal.wav`（0.78s，上行铃音 + 轻 shimmer），由 `tools/make_combat_sfx.py` 合成；
  独立 `_hpSfxPlayer`（-3 dB）；`Render()` 检测到 HP 减少/增加时分别播放。
  `_damageSound` 仅在没有 `damage.wav` 时作为 fallback。
  覆盖桃、桃园结义、濒死回复和伤害；与语音/装备音效互不打断。
- 试听：[掉血/回血/装备攻击音效预览](../art/_source/equip_sfx_preview.html)。

## 20. 座位按出牌顺序逆时针排列（按用户反馈修正）

- `RenderSeatCards()` 从「你」之后开始按座位 id 循环取对手：
  `对手顺序 = 你之后的逆时针座次`（自己不在 0 号位时同样成立）。
- 5 人局位置：**右（曹操）→ 上方偏右（貂蝉）→ 上方偏左（黄月英）→ 左（诸葛亮）**，
  即从自己的左下角座位出发，逆时针绕桌一圈。
- 8 人局位置：右下→右上→上排三席（右→左）→左上→左下；出牌顺序沿桌逆时针推进。
- 当前行动座位仍有 `▶` 和金框脉冲，牌桌飞牌的起点也取自对应座位面板，所以视觉与
  规则引擎的 action order 一致。
- 截图更新：[5 人](screenshots/gui-v2-5p.png)、[8 人](screenshots/gui-v2-8p.png)。

## 21. 出牌目标指引线

- 牌桌卡牌现在会显示一条**金色箭头指引线**指向使用对象（可同时指多个目标）。
- 人类出牌直接使用 `PlayOption.TargetIds`；电脑出牌从日志里解析 `on player N` /
  多目标 `on 1, 2` / 借刀杀人的两个 target id，`SpawnTableCardEffect` 接收 targetIds。
- 指引线在独立的 `TableGuideLayer` 上 `_Draw`：卡牌中心 → 目标座位中心，金色主线
  2.6px + 深色描边 + 三角箭头；每帧 QueueRedraw 跟随牌桌重排 tween 与飞牌动画。
  目标座位由 id 通过 `SeatLookup` 实时查 `_seatPanels`，所以重新渲染后仍指向新座位面板。
- **只跟随“有目标的出牌”**（用户反馈）：仅当 `targetIds.Count > 0` 时才
  `ClearGuides()` 并给这张牌画线（新目标牌替换旧目标牌的线）。
  无目标的牌（如【无懈可击】【闪】）以及火攻「展示牌」既不画线，也**不会**清掉之前
  那张有目标牌的指引；所以【铁索连环】被【无懈可击】响应时，仍保留原来指向曹操的线。
  `ClearTableCards()` 换回合时仍然全部清除。
- 截图：[铁索连环 → 电脑·曹操](screenshots/gui-v2-target-guide.png)。

## 22. 逆时针方向修正 + 判定翻牌显示 + 去掉牌桌底板

- **方向**：§20 的顺时针布局按用户反馈改为**逆时针**；5/8 人局截图已重拍。
- **判定显示**：`GameEngine.JudgeAsync()` 现在每次判定统一追加一条
  `Player N reveals judgment card [牌名] Suit Rank.` 日志（覆盖延时锦囊判定阶段、
  八卦阵、铁骑、悲歌、双雄、武魂、雷击、屯田等所有走 `JudgeAsync` 的判定）。
  `Main.TryShowLoggedPlay()` 解析该日志，按牌名查 `CardCatalog` 生成 CardView，
  在牌桌上以真实牌面 +「玩家 · 判定牌」标题显示；不朗读、不出装备音效，也不动现有指引线。
  判定牌和其他牌桌牌一样同一回合保留。截图：[5 人局判定牌](screenshots/gui-v2-judgment.png)。
- **牌桌底板移除**：按用户反馈删掉中间半透明的 `tableStage` 面板和「— 牌桌 —」标签；
  出牌卡面/展示牌/判定牌/指引线直接浮在背景上，位置和重排逻辑不变。
- 规则内核只新增了判定日志文本（不改判定逻辑）；`dotnet build` 0 警告、223 测试通过。

## 23. 悬浮武将预览（全显示）+ OL 式头像技能按钮 + 技能说明（旧版交互，见 §26 改为点击拆分）

- **头像旁技能按钮（参考三国杀OL）**：参考[三国杀OL 官方操作介绍](https://www.sanguosha.com/news/20150717_5658_5714)
  的界面截图（技能按钮在人物头像旁，不叠在头像画面上）与浏览器可见的 OL 攻略描述
  “点右下角人物头像下的技能按钮”。不再把技能名叠在头像下半部：
  自己的技能在头像右侧信息栏（“手牌”下方）用 `HFlowContainer` 横向并排；
  对手的技能在头像右侧窄信息栏（“手牌”下方）用 `VBoxContainer` 竖向排列（和 OL 截图里
  凤魄/马术两个技能按钮竖排相同）；所有技能常显、按钮深底金边，2 字名完整显示，4 技能
  的神吕布也放得下。`BuildPortraitFrame()` 的 `showSkillChips` 与 `AddPortraitSkillChips()`
  已删除；新 `BuildSkillChipButton()` 支持悬停/点击打开完整武将预览。
- **悬浮武将预览（全显示，按用户反馈重做）**：参考[三国杀OL WIKI 的武将悬浮窗](https://wiki.biligame.com/sgsol/模板:武将/悬浮)——
  悬浮窗一次性列出武将名、体力、**全部技能名**和**完整技能说明**，不折叠。悬停任意武将头像或
  头像技能名 → `ShowGeneralPreview(playerId)` 显示 520px 宽的 `GeneralPreview` 面板：
  武将名 + 势力/体力/扩展包 → **完整 3:4 原画**（152×202 外框、1px 边距，内容 150×200 恰为
  600×800 源图的 3:4，不再裁剪）→ 头像下方并列的全部技能名 chip（HFlow）→ 分隔线 →
  **每个技能一段【技能名】+完整说明全部同时显示** → 当前体力/手牌/装备/判定摘要。
  双技能（曹操）与四技能（神吕布）均验证，面板尺寸约 520×495 / 520×616px，无滚动、无截断。
  新 `GeneralPreviewData.cs` 为全部 119 个技能名提供短说明（脚本校验 119/119，无缺漏）。
- **位置与悬停交互**：`ZIndex=200`；预览以被悬停 seat 面板为锚点，优先显示在座位下方，
  放不下就显示在上方并限制在屏幕内；不再跟着鼠标跑。离开头像/预览后 0.4 秒延迟隐藏
  （鼠标进入预览或 seat 面板会取消），换局 `BeginNewSession()` 强制隐藏；
  移除原 seat 面板原生 TooltipText 以免与预览重叠，装备/判定信息已并入预览底部摘要。
- 截图：[曹操悬浮预览](screenshots/gui-v2-general-hover.png)、
  [神吕布 4 技能完整预览](screenshots/gui-v2-general-hover-4skills.png)、
  [5 人局技能显示](screenshots/gui-v2-5p.png)、[8 人局](screenshots/gui-v2-8p.png)。

## 24. 修正「闪」语音

- 原因：单字「闪」的旧 TTS 提示词（`（短促 清亮）闪！`）被 MiMo 读成了错误音节。
  用 Whisper medium 对旧 `shan.wav` 转录得「叠 / 呃 / 天」等（非「闪」），而「杀」可正常
  转成「杀」，确认是这一条音频内容本身的问题，不是播放映射。
- 修正：`tools/mimo_tts_card_voices.py` 为「闪」加专用提示词
  `（短促 清晰）闪！` + “注意是翘舌音 shǎn”；只重新生成 `shan`（缓存 raw 在
  `art/_source/mimo_tts_test/all_cards_raw/shan.wav`）。新时长 0.56s；
  用 Whisper medium（`--initial_prompt 闪、闪避、杀、桃、酒。`）转录结果为「闪」。
- 只替换了 `game/assets/voice/shan.wav` 与 manifest 对应条目；其它 20 条语音未改。

## 25. 真实 IP + 军争己方分割线 + 放大对手面板 + 开局 3 张手气卡（IP 部分已被 §29 修正为外网 IP）

- **创建界面真实 IP**：`Main.RoomAndTopBar.cs` 新增 `DetectLocalLanIpv4Addresses()` /
  `GetPrimaryLanIpv4()`：遍历 `NetworkInterface`，仅取 Up 的物理以太网/无线网卡且排除
  Loopback/Tunnel/APIPA（169.254.*）/虚拟网卡（WSL、Hyper-V、VMware 等降级为次选），
  无网卡结果时用 UDP Socket 探测兜底，最终回退 `127.0.0.1`。创建房间「局域网联机房间」中
  显示 `本机真实 IP：x.x.x.x` 与全部 IP；新增 **填入本机IP / 复制联机地址 / 刷新IP**；
  房间地址默认改为真实 `IP:7777`，建房提示使用 `FormatHostShareAddress(port)`。
  截图：`screenshots/gui-v2-create-room-ip.png`（本机实测 192.168.31.64）。
- **军争「自己的部分」分割线**：`BuildLayout()` 增加横跨牌桌与己方操作区的古铜金
  水平分割带（X 6..1234，Y 544..547，带暗影与柔和反光线）；`selfCard`(X 8..256) 与
  `handTray`(X 260..1232) 之间增加竖向金线（X 257..259，Y 548..832）；横竖交界处加
  45° 金色菱形节点；`BuildSelfHeroPanel()` 内头像/信息区、装备/判定栏、主动技能栏之间
  各加 1px 内部分割线（装备格高度 32→30，保证 248×284 不溢出）。
- **放大其他玩家面板**：`OpponentSeatSize = 184×214`（原 142×174），`SelfSeatSize = 248×284`；
  立绘 81×108 → **102×136**（3:4），名称 13→15、手牌 12→14、距离 11→12 并新增 `攻X`
  范围提示、技能按钮 10→12/高 21、勾玉 18→20、装备槽 18→22/字号 11。5 人局槽位
  `(1044,180) → (680,6) → (372,6) → (8,180)`；8 人局顶排 `(242,2),(526,2),(810,2)`，
  左列 `(8,100),(8,324)`，右列 `(1044,100),(1044,324)`，仍按逆时针出牌顺序且互不重叠。
  出牌舞台调整为 left=230 / width=776 / top=268，弹窗 `(206,222) 824×300`；目标遮罩、
  受伤/回血飘字均改用常量与动态居中。
- **开局 3 张手气卡**：
  - `GameSetup.LuckCardCount`（默认 **0**，原有 223 个确定性测试零影响）；
    `CreateSeatSetup` 里 UI 传 `LuckCardCount = 3`。
  - `GameEngine.RunOpeningLuckCardsAsync()`：按座位向存活玩家发出
    `ChooseOptionRequest`（`use_luck` / `keep_hand`），每人最多使用 3 次；使用时把手牌
    放回牌堆→洗混→重摸等量牌并写入 `Player X uses a luck card (N left) and redraws M cards.`
    日志；`PlayTurnAsync()` 在未显式执行时兜底调用一次（幂等）；`HostedGameSession.RunAsync`
    在主循环前执行并广播；`SimpleBotAgent` 遇到 `keep_hand` 直接 0 延迟返回，避免电脑
    拖慢开局；读条超时也优先 `keep_hand`。
  - UI 的 `RenderChooseOptionPrompt` 强制将手气卡请求放在手牌上方快捷操作栏，只显示
    「使用手气卡（剩 N 张）」「保留当前手牌」；使用时有独立轻快洗牌音效；日志汉化
    `· 你 使用了【手气卡】重摸 4 张起始手牌（剩余 2 张）`。
  - 新增 `tests/Sanguosha.Core.Tests/LuckCardTests.cs`（5 个测试）：默认不询问、3 次后不再询问、
    保留立即结束、PlayTurn 兜底只触发一次、无效选项抛 `InvalidDecisionException`。
- **验证**：`dotnet build Sanguosha.slnx` 0 警告 0 错误；`dotnet test` **229/229** 通过。
  实机验证：创建界面的本机 IP 显示；5/8 人局的新面板与分割线；开局手气卡 3→2 使用一次后
  「保留当前手牌」进入第 1 回合，战报显示重摸日志；`godot_run_headless` exit 0。
  截图：`screenshots/gui-v2-create-room-ip.png`、`screenshots/gui-v2-luck-cards.png`、
  `screenshots/gui-v2-5p.png`、`screenshots/gui-v2-8p.png`。
- **实现协作**：本轮由 Gemini 4 Carbon 主编排/规划与审查，3 个 DeepSeek-V4.1-Flash
  子智能体并行实现（`core-luck-cards`、`room-ip-and-bot`、`battle-ui-layout`）。

## 26. 预览拆分（鼠标悬浮）：头像只预览大头像 + 技能单独预览说明

- **触发方式为鼠标悬浮**（按用户最后确认）：`BuildPortraitFrame()` 注册
  `MouseEntered → ShowAvatarPreview(player.Id)` / `MouseExited → ScheduleHideGeneralPreview()`；
  技能按钮 `BuildSkillChipButton()` 注册
  `MouseEntered → ShowSkillPreview(player.Id, skill)` / `MouseExited → ScheduleHideGeneralPreview()`。
  点击头像或技能按钮不再触发/关闭预览（之前的 `_Input` 点击关闭和面板 `GuiInput` 已移除）。
- **头像预览（整体预览）**：`ShowAvatarPreview()` 只显示武将名 + 大头像（外框 302×402、
  1px 边距 → 300×400 完整 3:4 原画，不裁剪）；不包含任何技能名、
  技能说明、体力/手牌/装备/判定摘要。
- **技能预览（单独）**：`ShowSkillPreview()` 只显示 `【技能名】` + `技能预览` 标签 +
  分隔线 + 该技能的完整说明（来自 `GeneralPreviewData.Describe`），不带头像，也不带其他技能。
- **关闭方式**：鼠标移开头像/技能后延迟 0.4 秒隐藏；鼠标停在预览面板或该武将座位面板内会保持，
  移入预览可继续阅读；悬浮到另一个头像/技能直接切换；换局 `BeginNewSession()` 强制关闭。
  预览锚点仍按被悬浮武将的座位计算，放不下时上下翻转并限制在屏幕内。
- **验证**：Build 0 警告；实机悬浮测试：鼠标移入曹操头像出现 `336×463` 大头像预览
  （仅「曹操」「魏」，无技能/摘要）；移到「奸雄」按钮出现 `380×92` 独立技能预览
  （「【奸雄】」「技能预览」+ 说明，无头像）；移到空白处 0.6s 后预览隐藏。
- 截图：`screenshots/gui-v2-avatar-preview.png`（悬浮头像的大头像预览）、
  `screenshots/gui-v2-skill-preview.png`（悬浮技能「奸雄」的单独说明预览）。

## 27. 新扩展（一将成名 2011）图片资源补全

- **审计结果**：`GeneralCatalog` 已扩充到 **76 名武将**（原 65 + 一将成名 2011 的 11 名），
  `CardCatalog` 已扩充到 **44 种牌**（新增装备【木牛流马】`muniu`）。
  审计前缺 11 张武将立绘与 1 张卡牌插画：曹植 `caozhi`、张春华 `zhangchunhua`、
  于禁 `yujin`、徐庶 `xushu`、马谡 `masu`、法正 `fazheng`、凌统 `lingtong`、
  吴国太 `wuguotai`、徐盛 `xusheng`、高顺 `gaoshun`、陈宫 `chengong`，以及
  木牛流马 `muniu`。
- **生成**：用当前配置的 Google 图像模型 `gemini-3-pro-image-preview` 按 3:4 生成 12 张原图
  （`art/_source/concept/image-*.jpg`，896×1200）。武将立绘统一裁切/缩放到 **600×800**，
  卡牌插画裁掉四周黑边后统一为 **384×528**；风格沿用国风厚涂 + 墨青/暗金氛围、无文字无水印。
- **落盘**：11 张立绘 → `game/assets/portraits/<id>.jpg`；木牛流马 →
  `game/assets/cards/muniu.jpg`。`art/_source/cards_manifest.json` 补齐到 44 项；
  新建 `art/_source/portraits_yjcm2011_manifest.json`（11 项源图映射）。
- **防回归校验**：脚本重新解析 `GeneralCatalog` 与 `CardCatalog`，对照文件系统确认
  **76/76 武将立绘**、**44/44 卡牌插画** 一一对应，无缺图；图片尺寸全部符合。
- **总览拼版**：`art/_source/portraits_contact_sheet.jpg`（76 将全量，8 列，带中文名）、
  `art/_source/portraits_yjcm2011_contact_sheet.jpg`（新增 11 将特写）、
  `art/_source/cards_contact_sheet.jpg`（44 张全量，含木牛流马）。
- **实机校验**：创建房间界面选择【魏·一将2011】曹植时新立绘正常显示，截图见
  `screenshots/gui-v2-yjcm-general.png`；运行时直接读取新立绘/木牛流马均为预期尺寸。

## 28. 技能发动台词（MiMo TTS，141 条）

- **需求**：发动技能时要有角色台词（用户明确：不是音效，是台词）。
- **覆盖**：`GeneralCatalog` 当前 76 名武将的 **138 个技能** + 由觉醒/限定技授予的
  `急袭`、`极略` + 装备主动技能 `木牛流马` = **141 条**。全部为本项目原创短句
  （非官方游戏录音），逐条文本/音色/提示词/时长见 `game/assets/voice/skills/manifest.json`。
- **音色分配**：MiMo-V2.5-TTS 预置音色四选一——白桦 50 条（豪迈男将）、苏打 71 条（沉稳谋士）、
  冰糖 12 条（温润女声）、茉莉 8 条（清冷女将）；按技能第一位所属武将的性别/气质决定。
  每条成品 24 kHz / 单声道 / 16-bit，裁后 **1.56–3.63 秒**（中位 2.25 秒），无超长停顿。
- **生成**：`tools/mimo_tts_skill_lines.py`（`--workers` 并发、断点续跑、`--force`、`--only`）；
  原响 `art/_source/mimo_tts_test/skills_raw/<技能名>.wav`，成品
  `game/assets/voice/skills/<技能名>.wav`。初始长风格提示词让「制衡」产生 7.2 秒与 1.26 秒停顿，
  改短风格后为 2.43 秒且无句间长停顿；一次 `眩惑` 生成出 160 秒静音异常，单独重生成后 2.67 秒。
  全部 141 条重新审计：无缺失、无 >4.1 秒、无 >1 秒停顿。
- **运行时**：
  - 新增独立 `_skillVoicePlayer`（-2 dB）、`_skillVoiceClips`、`_skillVoiceQueue`（上限 4）、
    `_lastSkillVoiceAtMs`、`_currentSkillVoiceName`；`LoadSkillVoiceClips()` 按 `KnownSkillNames`
    加载 `res://assets/voice/skills/<技能名>.wav`，缺文件自动跳过。
  - 人类点击左下主动技能按钮（`RenderSkillButtons`）或确认转化技（`ExecutePlayOption` →
    `PlaySkillVoiceForPlayOption`）时立即播报；转化技（武圣/龙胆/武神/奇袭/国色/连环/火计/
    双雄/断粮/酒池/乱击/龙魂/蛊惑）在 `AnimateCardPlay` 中跳过牌名语音，避免两路语音叠放。
  - AI、被动触发与觉醒技：`ProcessNewLogPlays` 对每条新日志调用 `TryPlaySkillVoiceFromLog`，
    只匹配 `KnownSkillNames` 中的 `[技能名]`；卡牌名不在集合中不会误触发。日志发声者若是人类
    则即时插播，否则在空闲时播放/入队。
  - 去重：同一技能当前正在播放/已排队时不再入队；日志侧 0.9 秒去抖，主动技按钮已即时播报的
    0.9 秒内同一次引擎日志不再叠播；新开对局清空队列/去抖表并停止播放器。
- **验证**：Build 0 警告 0 错误；实机点击孙权「制衡」后 `AudioStreamPlayer` 末位（技能台词）
  `playing=true`、流长 2.43 秒（制衡.wav）；调用日志识别入口输入
  `Player 2 uses [奸雄] to obtain card 123.` 后技能播放器播放 3.59 秒（奸雄.wav）。

## 31. 多角色技能台词间隔（0.45 秒气口 + 日志台词不抢断）

- **检查发现（修改前）**：`_skillVoicePlayer` 播完后 `Finished` 立即播下一条，多条台词间隔为 **0**；
  日志触发的人类被动技也走 `isHuman` 分支，会清空队列并 `Stop()` 掉正在播报的其他角色台词；队列上限 3。
- **修改**：
  - 新增 `SkillVoiceGapSeconds = 0.45`、`_skillVoiceGapPending`、`_skillVoiceGapSerial`；
    上一条自然播完后置 `_skillVoiceGapPending=true`，用 SceneTreeTimer 等待 0.45 秒再播下一条；
    间隔期间新到的台词只入队，不会绕过节流。
  - 只有真正的玩家主动操作（`isHuman && !fromLog`，主动技能按钮/转化技出牌）才会清队列并立即插播；
    日志触发（包括人类自己的被动技）一律排队，不抢断其他角色的台词。
  - 队列上限从 3 提高到 **4**（当前正在播的 1 条 + 最多 4 条等待）；同技能去重与 0.9 秒日志去抖保留。
  - 开新对局/中断插播时递增 `_skillVoiceGapSerial` 使旧计时器失效，避免上一局延迟的台词串到新一局。
- **实测时间线**（菜单态直接调用日志入口依次触发「奸雄(曹操/白桦 3.59s) → 反馈(司马懿/苏打 1.64s) →
  制衡(孙权/苏打 2.43s)」，其中反馈故意用 `Player 0` 模拟人类日志，记录技能播放器状态）：
  - 0.046s 奸雄开始 → 3.619s 结束；
  - **4.069s** 反馈开始（与上一条间隔 **450ms**）→ 5.676s 结束；
  - **6.126s** 制衡开始（间隔 **450ms**）→ 8.583s 结束。
  三条台词完整播完，无抢断、无重叠，日志触发的 `Player 0` 反馈没有打断曹操台词。
- 验证：`dotnet build` 0 警告 0 错误；Core 测试 253/253；`godot_run_headless` exit 0。

## 32. 扣血音效改为 OL 风格「啪一下」

- **需求**：扣血音效要用 OL 那种短促清脆的「啪一下」，替代原来 0.48 秒的低频冲击 + 裂响 + 余震。
- **最终采用（按用户「或者你去搜下音效」）**：搜索并下载了 **Slap Alert 的 CC0 真实拍击录音「Slap」**，
  原样作为 `game/assets/sfx/damage.wav`（不是合成的，也不是 OL 原音频拷贝）。
  - 来源页面：https://slapalert.com/sounds/slap；原始 WAV：
    https://slapalert.com/assets/sounds/slap.3deb4c00.wav
  - 页面许可：**CC0 1.0 Universal**（公共领域，可商用、可修改、无需署名；
    “Made by the Slap Alert app and released under CC0 1.0.”），页面描述
    “A sharp crack and a low thump.” / 0.18 seconds / no speech。
  - 存档：`art/_source/sfx_downloads/slapalert/slap.CC0.wav`（SHA-256
    `3DEB4C00B7A32732BFAAAD85751D581A793F2CBF8832666B6A2C72A6455671E5`），
    来源/许可见 `art/_source/sfx_downloads/slapalert/README.md`。
  - 规格：**0.18s**，44100 Hz / 单声道 / 16-bit PCM，峰值 0.92，RMS 0.123，频谱质心约 6.65 kHz；
    前 5 个 10ms 窗的 RMS 依次为 0.39、0.27、0.17、0.11、0.07——非常短促的拍击瞬态，
    约 80ms 内衰减到静音，没有原版 0.48 秒低频余震长尾。
- **工具调整**：`game/assets/sfx/damage.wav` 为 CC0 外部录音，不再由
  `tools/make_combat_sfx.py` 生成；脚本默认只生成 `heal.wav`（未改动，仍为合成上行铃音），
  旧的 `damage()` 合成函数仅作为离线后备保留、不会自动运行。运行时仍由
  `_hpSfxPlayer`（-3 dB）在 HP 减少时播放 `damage.wav`、HP 增加时播放 `heal.wav`。
- **验证**：实机调用 `PlayHpSfx(true)` 后 `_hpSfxPlayer` 正在播放、流长 **0.18 秒**；
  `dotnet build` 0 警告 0 错误；Core 测试 253/253；`godot_run_headless` exit 0。
  （在最终采用 CC0 录音前还试做过 0.26s 的合成掌击版，最终版以真实 CC0 拍击为准。）

## 29. 创建界面「真实 IP」改为外网出口 IP（修正 §25）

- **需求修正**：用户指出「真实 IP」应是外网 IP，而不是局域网 IP。主标签、默认房间地址、
  `填入外网IP`、`复制联机地址`、`FormatHostShareAddress()` 与建房成功文案均改用外网 IP；
  局域网 IP 降为第二行辅助信息（同一局域网玩家可直接使用），不再冒充主 IP。
- **探测实现**（`Main.RoomAndTopBar.cs`）：
  - 静态 `PublicIpHttpClient`（`HttpClientHandler.UseProxy=false`，避免系统 HTTP 代理/VPN 出口
    造成误判；取的是游戏对外 TCP 监听实际使用的公网出口）+ 7 个回显服务，国内优先、国际回退：
    `myip.ipip.net/json`（解析 ip/location）→ `ip.3322.net` → `ipv4.ddnspod.com` →
    `api.ipify.org` → `ipv4.icanhazip.com` → `ifconfig.me/ip` → `ipinfo.io/ip`。
  - 每个请求 2.6 秒超时、整体 9 秒上限；校验 IPv4 且排除回环/私网/保留地址；全部失败时
    主标签显示「外网 IP：获取失败（暂用局域网）」，按钮/地址自动回退局域网 IP。
  - 后台 `Task.Run` 请求 → `Callable.From(...).CallDeferred()` 回到主线程更新 UI，带递增
    generation 丢弃过期结果，不阻塞界面；打开面板/切换回菜单即刷新；`刷新IP` 按钮异步重测并显示
    「检测中… → 外网 IP：...（归属）」。如果地址框仍是上一次的分享 IP，则自动替换成新 IP，用户
    手动输入的其他地址不会覆盖。
- **界面布局**（同一卡片，未增高）：主行 `外网 IP：175.8.36.179`（暖金色），副行
  `局域网 IP：192.168.31.64 / 192.168.31.30`（绿色）；按钮改为
  **填入外网IP / 复制联机地址 / 刷新IP**；房间地址默认 `175.8.36.179:7777`。
  卡片标题改为「联机房间（外网 / 局域网）」，说明文案明确：外网加入需在路由器把房间端口
  （默认 7777/TCP）转发到本机局域网 IP；同一局域网可直接填 `局域网IP:端口`。建房/主机开启/
  有玩家加入提示同步改为外网地址 + 端口转发提醒。
- **实机验证**（本机）：主标签显示 `外网 IP：175.8.36.179`（IPIP 归属：中国 湖南 长沙 电信），
  副标签 `局域网 IP：192.168.31.64 / 192.168.31.30`，房间地址默认 `175.8.36.179:7777`；
  `刷新IP` 立即显示「外网 IP：检测中… / 正在刷新外网 IP…」，约 1 秒后变为
  `外网 IP：175.8.36.179` + `已刷新外网 IP：175.8.36.179（中国 湖南 长沙 电信）`；
  把地址改成 `1.1.1.1:9999` 后点 `填入外网IP` → `175.8.36.179:9999`；
  点击 `复制联机地址` 剪贴板得到 `175.8.36.179:9999`。
  截图：`screenshots/gui-v2-room-public-ip.png`（旧 `gui-v2-create-room-ip.png` 仅保留作 §25 历史）。

## 30. 收牌技能飞牌动画

- **需求**：收牌的技能（获得/收取牌）要有收牌动画，不能只让手牌数量静默变化。
- **统一日志驱动**：`ProcessNewLogPlays` 对每条新日志调用 `TryShowCollectCardEffect(view, text)`，
  识别以下实际引擎日志格式（`正则分组`）：
  - 已知牌面：`uses [技能] ... to obtain/obtains (judgment/black judgment/club/heart) card <id> (from player <id>)`
    → 奸雄、反馈、天妒、归心、洛神、双雄、落英、烈刃。
  - 眩惑：`takes card <id> from player <src> via [眩惑] and gives it to player <dest>` → 动画终点是收牌的 `dest`。
  - 急袭：`obtains card <id> from player <src> via [急袭]`；突袭：`uses [突袭] to take a hand card from player <src>`（随机暗牌 → 背面）。
  - 制霸（`obtains card <id> from them`）、祸首/巨象（`obtains the [南蛮入侵] ...`）。
  - 一次多张：行殇/固政/涉猎/心战 的 `obtains N ... card(s)` → 背面牌逐张错峰飞入（最多同时显示 5 张，标题标 `×N`）。
- **起点/终点**：
  - 若这张牌还在牌桌舞台（`_tableCardHolders` 按牌 id 记录），先从桌面摘除并 `LayoutTableCards()` 重排其余牌，
    再从该牌在桌面的实际位置起飞（奸雄拿走造成伤害的牌时尤其明显）。
  - 从角色收牌时从来源角色的座位/手牌区中心起飞；目标为人类时落在底部手牌区中心，目标为电脑时落在其座位面板中心。
  - 已知牌面（`view.KnownCards` / 自己手牌 / 桌面公开牌或自己获得的牌）显示真实卡面；未知的他人手牌显示牌背。
- **动画表现**：148×204 卡面 + 顶部「玩家 · 技能 收牌」金色小标题；从起点沿一条向上拱起的二次折线飞到终点，
  0.54 秒左右完成：alpha 0→1 淡入、scale 0.86→1.0→0.42 收束、轻微旋转回正，到达后淡出并 `QueueFree`；
  多张按 0.075 秒错峰。动画挂在 `_tableCardLayer` 下、`MouseFilter=Ignore`，不阻挡任何点击；
  节点自带的 Tween 随节点释放，换回合 `ClearTableCards()` 也会清理。
- **验证**：实机选张辽，抽牌阶段发动【突袭】选择曹操手牌，日志「你 uses 【突袭】 to take a hand card from 电脑·曹操.」
  触发 `你 · 突袭 收牌` 卡背从曹操座位飞向手牌区（截图 `screenshots/gui-v2-collect-cards.png`），
  约 1 秒后动画节点与标题自动清除；Godot 调试输出无报错。17 条日志样本的正则解析全部通过单元脚本校验。

## 33. 宝物【木牛流马】：安装 / 发动分离音效 + 专属动画 + 宝物槽

- **问题**：此前 `EquipSlot.Treasure` 直接复用 `equip_armor.wav`（防具音）；发动木牛流马只有技能台词，没有
  专属机关音与视觉反馈；自己和对手的装备/槽位区只显示武/防/两马/判定，**装上木牛流马界面上看不到**。
- **新音效**（`tools/make_treasure_sfx.py` 原创合成，44100 Hz / 单声道 / 16-bit，无外部采样）：
  - `game/assets/sfx/equip_treasure.wav`｜**安装**｜0.66s / 峰值 0.78｜木箱落地低 thump + 木质敲击，
    随后 4 声渐高棘轮「嗒、嗒、嗒、嗒」收紧，青铜门闩 at 0.395s 金属「咔哒」+ 木框沉稳收尾。
  - `game/assets/sfx/treasure_activate.wav`｜**发动**｜0.88s / 峰值 0.74｜118Hz→约 354Hz 升调齿轮绞盘
    带 17Hz 抖动 + 9 声快速棘轮 + 0.43s 木锁声 + 三连上行清亮铃音（880/1109/1319Hz）与细碎 shimmer；
    与安装音在音色和节奏上均不同。
  - `EquipSlot.Treasure` 在 `LoadEquipClips()` 中改用 `equip_treasure.wav`：人类出牌 `AnimateCardPlay` 与
    AI 日志 `TryShowLoggedPlay` 的 `PlayEquipSfxForCardName("木牛流马")` 都会自动播放安装音。
  - 发动音由 `Main.TreasureFx.cs` 的 `PlayTreasureActivateSfx()` 懒加载到独立 `_treasureActivatePlayer`
    （-4 dB）；`TryHandleTreasureLog()` 解析日志
    `Player N tucks card C under [木牛流马] (K tucked).` 后播放（人类与 AI 统一走日志，避免抢播/漏播）。
- **专属动画**（`game/src/Main.TreasureFx.cs`，挂 `_tableCardLayer`、`MouseFilter=Ignore`、Tween 绑定节点自动释放）：
  - 新增金色古董齿轮图标 `game/assets/ui/treasure_gear.png`（`tools/make_treasure_gear.py` 用 Pillow 超采样绘制 160×160 RGBA 铜金齿轮）。
  - **安装** `PlayTreasureInstallEffect(playerId)`：木牛流马卡面从座位上方落到位置中心，边旋转的齿轮从背后放大显现，
    卡面缩入齿轮后一同淡出；金色标题「木牛流马 · 已装备」，约 1.1s。人类出牌在 `AnimateCardPlay` 触发，
    AI 在 `TryShowLoggedPlay` 识别到 `木牛流马` 卡牌日志后触发。
  - **发动·储牌** `TryHandleTreasureLog` → `PlayTreasureTuckEffect`：一张牌从发动者手牌区（人类）/座位上方向
    座位中心的旋转齿轮飞去，缩小淡入齿轮，标题「你 · 木牛流马 储牌（N）」（AI 显示其名字），约 0.9s；
    已知牌显示卡面，未知牌显示牌背。
  - **转交** `PlayTreasureMoveEffect`：解析 `Player N moves [木牛流马] (with K tucked card(s)) to player M.`，
    齿轮带标题「A → B · 木牛流马 转运 ×K」沿上拱弧线从来源座位飞到目标座位并旋转淡出，约 0.6s。
  - 动画层在换回合/新开对局时由 `ClearTableCards()` 统一清理。
- **宝物槽显示**：`BuildSelfEquipmentGrid()` 3 列 6 格（原 5 格 + 空位）新增「宝物」；`BuildCompactSlotChips()`
  对手底部新增第 6 个「宝 / 木牛」槽；`SlotName("Treasure")` → 「宝物」。已装备木牛流马时显示
  `FormatSelfEquipDisplay`（短名「木牛」+ tooltip 全名/Hook 说明）。
- **实机验证**：本地对局中直接触发入口：
  - `PlayEquipSfxForCardName("木牛流马")` → `_equipSfxPlayer` 正在播放、流长 **0.66 秒**（不是防具 0.52s）；
  - `PlayTreasureInstallEffect(0)` → 标题「木牛流马 · 已装备」、Gold gear 出现并旋转，约 1.1s 自动清理；
  - `TryHandleTreasureLog("Player 0 tucks card 123 under [木牛流马] (1 tucked).")` → 独立发动
    `AudioStreamPlayer` 正在播放、流长 **0.88 秒**；标题「你 · 木牛流马 储牌（1）」；约 1 秒后清除；
  - `PlayTreasureMoveEffect(0,1,1)` → 标题「你 → 曹操 · 木牛流马 转运 ×1」；
  - Godot 调试输出无异常；`dotnet build` 0 警告 0 错误；Core 测试 253/253；`godot_run_headless` exit 0。
  - 截图（直接触发动画的测试帧）：`screenshots/gui-v2-treasure-install.png`、
    `screenshots/gui-v2-treasure-activate.png`。

## 34. 其他装备 / 武器的安装 / 发动分离音效与动画

- **需求**：把木牛流马的「安装 / 发动各自不同音效 + 动画」推广到其他装备与武器。
- **装备盘点**：`CardCatalog` 此时共 **23 种装备** = 11 种武器（诸葛连弩、雌雄双股剑、青釭剑、
  青龙偃月刀、丈八蛇矛、贯石斧、方天画戟、麒麟弓、寒冰剑、朱雀羽扇、古锭刀）+ 4 种防具
  （八卦阵、仁王盾、藤甲、白银狮子）+ 7 种坐骑（赤兔、大宛、紫骍、的卢、绝影、爪黄飞电、骅骝）
  + 宝物木牛流马。
- **安装音**（保留且分类独立）：`EquipSlot.Weapon` → `equip_weapon.wav`（麒麟弓/诸葛连弩仍用
  `equip_weapon_bow.wav`）、`Armor` → `equip_armor.wav`、`OffensiveHorse` →
  `equip_offensive_horse.wav`、`DefensiveHorse` → `equip_defensive_horse.wav`、
  `Treasure` → `equip_treasure.wav`。人类出牌与 AI `equips [牌名]` 日志都会走同一入口播放。
- **发动音**（新增 `tools/make_equipment_activate_sfx.py` 原创合成，44100 Hz / 单声道 / 16-bit）：
  - `weapon_activate_fast.wav`（0.55s）：青釭剑、青龙偃月刀、麒麟弓、寒冰剑、朱雀羽扇、
    诸葛连弩、雌雄双股剑——清亮金属「铮」+ 快速 slash 风声 + 小 spark，无安装时的落地 clank；
  - `weapon_activate_heavy.wav`（0.66s）：贯石斧、古锭刀、方天画戟、丈八蛇矛——低频冲击 +
    深金属余振 + 粗粝气流；
  - `armor_activate_guard.wav`（0.62s）：八卦阵、仁王盾、藤甲——保护罩脉动 + 双段清亮护符铃音；
  - `armor_activate_bless.wav`（0.78s）：白银狮子失去回血——上行星银铃音 + 细 shimmer。
  - 独立懒加载 `_equipmentActivatePlayer`（-4 dB）与片段缓存；每件装备应用 **0.78–1.18**
    的音高倍率（例如方天画戟 0.78、贯石斧 0.82、青龙 0.96、寒冰 1.14、白银狮子 1.12），
    使同类别内不同装备也可区分，且不会打断卡牌报牌语音。
- **装备效果触发（覆盖 11 武器 + 4 防具）**：`Main.EquipmentFx.cs` `TryHandleEquipmentActivationLog`
  扫描新增引擎日志：
  - 八卦阵 `uses 八卦阵 judgment:`、仁王盾 `'s 仁王盾 prevents`、藤甲 `'s 藤甲 prevents`、
    白银狮子 `loses 白银狮子 and recovers 1 HP.`、古锭刀 `'s 古锭刀 increases damage`、
    青龙偃月刀 `uses 青龙偃月刀 to play another`、贯石斧 `discards 2 cards for 贯石斧;`、
    寒冰剑 `uses 寒冰剑 to prevent damage`、麒麟弓 `uses 麒麟弓 to discard player`、
    丈八蛇矛 `uses 丈八蛇矛...` / `answers ...丈八蛇矛`。
  - 无独立日志的武器由 `TryPlayEquippedWeaponUseEffects` 在「使用杀/火杀/雷杀」时结合当前装备与目标推断：
    诸葛连弩（每次出杀）、雌雄双股剑（异性目标）、青釭剑（目标有防具）、方天画戟（≥2 目标）、
    朱雀羽扇（`variant=fire` / 火杀）、丈八蛇矛（`variant=zhangba`）。
  - 人类：`AnimateCardPlay` 对装备牌调用安装动画，对出杀调用武器效果推断；AI：`TryShowLoggedPlay`
    对装备日志调用安装动画、对出杀调用武器效果推断；`ProcessNewLogPlays` 再统一调用装备发动日志解析。
  - 同一装备 250ms 内去重；`TriggerEquipmentActivation(playerId, equipmentId, actionLabel)` 统一播
    SFX + 动画。纯被动坐骑没有离散的「发动」时刻，保留专属安装音/安装动画（其距离加成为常驻被动）。
- **安装动画**：`PlayEquipmentInstallEffect(playerId, definitionId)` 对所有非宝物装备：在拥有者座位
  居中显示按部位着色的圆形「武 / 防 / 骑」印章（圆框、金色文字、深铜底），装备牌卡面从上方落入，
  印章放大旋转，卡面缩入印章后二者淡出；标题「{装备名} · 已装备」，约 1.1s。宝物继续使用 §33 的齿轮版。
- **发动动画**：`PlayEquipmentActivateEffect(playerId, equipmentId, actionLabel)` 在拥有者座位显示
  与部位同色的扩散光环（scale 0.55→1.75 + 淡出）、「武/防」圆形印章放大回弹后淡出，标题
  「玩家 · 装备名 · 效果」（如「你 · 八卦阵 · 判定」「你 · 寒冰剑 · 寒冰」「你 · 白银狮子 · 回复」），
  约 0.68s。与安装的「落牌入印」形态明显不同；同样挂在 `_tableCardLayer`、不拦截鼠标、自动清理。
- **实机验证**（本地对局直接入口；Godot 无报错）：
  - `PlayEquipSfxForCardName("青龙偃月刀")` → `_equipSfxPlayer` 流长 **0.64s**，同时
    `PlayEquipmentInstallEffect(0,"qinglong")` 显示「青龙偃月刀 · 已装备」+ 落牌入印章；
  - `TryHandleEquipmentActivationLog("Player 0 uses 八卦阵 judgment: Heart 5.")` → 音效播放器
    流长 **0.62s**、音高 **0.95**、标题「你 · 八卦阵 · 判定」（蓝金「防」印章 + 光环）；
  - 寒冰剑日志 → 流长 **0.55s**、音高 **1.14**、标题「你 · 寒冰剑 · 寒冰」；
  - 白银狮子日志 → 流长 **0.78s**、音高 **1.12**、标题「你 · 白银狮子 · 回复」；13 条装备日志样例
    正则全部匹配通过；`dotnet build` 0 警告 0 错误；Core 测试 253/253；`godot_run_headless` exit 0。
  - 截图：`screenshots/gui-v2-equip-install.png`（青龙偃月刀安装帧）、
    `screenshots/gui-v2-equip-activate.png`（八卦阵发动印章帧）。

## 35. 电脑局武将随机

- **需求**：创建电脑局（单机）时，电脑武将不能总是固定阵容，要随机。
- **原行为**：`Main.GeneralBySeat` 硬编码 `["sunquan","caocao","diaochan","huangyueying","zhugeliang","liubei","guanyu","zhangfei"]`，
  `CreateSeatSetup` 对座位 1..N 直接取 `GeneralBySeat[seat]`，所以选孙权时每次对手固定是曹操/貂蝉/黄月英/诸葛亮；
  人类选的武将如果与固定表重复（例如选曹操），还会出现两个曹操。
- **实现**（`Main.cs` `CreateSeatSetup`）：
  - 移除 `GeneralBySeat` 固定表。人类座位 0 仍保留你在「点将台 · 选择你的武将」点选的 `_selectedGeneralId`。
  - 先把真人客户端已选且合法的 `GeneralId` 锁定到对应座位并加入 `usedGenerals`；电脑补位及未选将客户端的座位
    从 `GeneralCatalog.All`（全部 76 名）排除 `usedGenerals` 后，用 `Random.Shared` 洗牌随机抽取不重复的武将。
    每局创建时重新抽取，首局在各次启动间也不固定；最多 8 个座位远小于将池，另留有将池耗尽的防御性兜底。
  - 电脑名称仍为 `电脑·{GeneralCatalog.Get(generalId).Name}`；单机与联机主机补位共用同一 `CreateSeatSetup`，
    因此两者都会随机。联机真人客户端自己选的武将不变。
  - 菜单文案同步：单机按钮 → 「单机开局（你 + 电脑·随机武将）」；菜单说明加入「电脑武将每局随机且互不重复」，
    大厅空位提示 → 「{seat}号 空位（开局电脑随机补齐）」。
- **实测**：
  - 默认人类孙权点击「单机开局（你 + 电脑·随机武将）」：对手为 马超、于禁、甄姬、司马懿（4 人互不重复，
    不含孙权）；直接重开多局出现 神周瑜、袁绍、高顺、吕蒙 等不同阵容，不再固定为曹操/貂蝉/黄月英/诸葛亮。
  - 主菜单选将下拉改选曹操（下拉共 76 项）后开局：对手为 刘备、关羽、于吉、邓艾，4 人互不重复且不含曹操。
  - Godot 调试输出无报错；`dotnet build` 0 警告 0 错误；Core 测试 253/253；`godot_run_headless` exit 0。
