# 三国杀 · 桌面复刻（Sanguosha Desktop）

![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)
![.NET](https://img.shields.io/badge/.NET-8.0%20%7C%2010.0-512BD4.svg)
![Godot](https://img.shields.io/badge/Godot-4.8%20.NET-478CBF.svg)
![Tests](https://img.shields.io/badge/Tests-304%20Passed-brightgreen.svg)

基于 **Godot 4.8 (.NET)** 与纯 **C#** 规则内核打造的《三国杀OL》经典军争身份局桌面复刻版（非商业同人开源项目），支持 5 人 / 8 人单机人机对战、房主权威（Host-Authoritative）TCP 联机与断线重连。

---

## 实机预览

| 备战大厅与建房 | 5 人军争牌桌 |
| :---: | :---: |
| ![备战大厅](docs/screenshots/gui-v2-menu.png) | ![5人军争牌桌](docs/screenshots/gui-v2-5p.png) |

| 8 人军争牌桌 | 出牌、目标指引与桌面结算 |
| :---: | :---: |
| ![8人军争牌桌](docs/screenshots/gui-v2-8p.png) | ![牌桌结算](docs/screenshots/gui-v2-table-play.png) |

> 更多界面与特效截图见 [`docs/screenshots/`](docs/screenshots/)。

---

## 核心特性

### 1. 完整军争身份局规则与 161 张 OL 牌堆
- **模式与人数**：支持 **5 人局**（1 主 1 忠 2 反 1 内）与 **8 人局**（1 主 2 忠 4 反 1 内），含开局手气卡与可选出牌读条倒计时（15s / 20s / 30s 或无读条）。
- **161 张完整军争牌堆**：标准 104 + EX 4 + 军争 52 + 宝物牌【木牛流马】1 张。
- **全量卡牌机制**：
  - 基本牌（杀 / 火杀 / 雷杀 / 闪 / 桃 / 酒）与属性连环传导；
  - 锦囊牌（无懈可击链式反制、延时锦囊判定阶段无懈、决斗、过河拆桥、顺手牵羊、借刀杀人、火攻、铁索连环、五谷丰登亮牌弹窗等）；
  - 全部武器、防具、±1 坐骑与宝物【木牛流马】（含丈八蛇矛响应阶段两牌当杀、木牛流马储牌与转交）。

### 2. 76 名武将 · 140 个模块化独立技能
完整收录以下扩展包共 **76 名武将**，全部 **140 个技能**（含派生技【急袭】【极略】）均已实现并拆分为独立技能类：

| 扩展包 | 武将数 | 代表武将 |
| --- | ---: | --- |
| **标准包** | 25 | 曹操、司马懿、郭嘉、刘备、关羽、诸葛亮、孙权、周瑜、吕布、貂蝉 等 |
| **风包** | 8 + 2 神 | 夏侯渊、黄忠、小乔、周泰、张角、于吉、**神关羽**、**神吕蒙** |
| **火包** | 8 + 2 神 | 荀彧、庞统、卧龙诸葛亮、太史慈、袁绍、**神周瑜**、**神诸葛亮** |
| **林包** | 8 + 2 神 | 曹丕、徐晃、鲁肃、董卓、贾诩、**神曹操**、**神吕布** |
| **山包** | 8 + 2 神 | 张郃、邓艾、姜维、孙策、蔡文姬、左慈、**神司马懿**、**神赵云** |
| **一将成名 2011** | 11 | 曹植、张春华、于禁、徐庶、马谡、法正、凌统、吴国太、徐盛、高顺、陈宫 |

完整覆盖复杂 OL 细节机制：神司马懿【极略】耗忍与他回合【连破】、神周瑜【业炎】2+1 伤害分配、神诸葛亮【七星】开局换牌与【狂风/大雾】、邓艾【屯田】回合外失牌即时判定、左慈双【化身】牌切换与立绘预览、张角改判前先展示判定牌与【鬼道/雷击】连续判定等。

### 3. 三国杀 OL 风格牌桌与全量视听体验
- **牌桌交互**：常驻顶部局势栏（回合数、6 阶段指示灯、存活与剩余身份统计、实时读条倒计时）、直点手牌与目标座位出牌、未知身份点击标记猜测、中文战报日志、金色目标指引线自动淡出、专属判定/五谷/化身弹窗。
- **武将图鉴页面**：内置独立武将预览页，支持按势力、扩展包与关键字筛选全部 76 名武将，查看立绘、技能标签与派生技，并支持**台词试听**与一键设为出战武将。
- **全量原创视听素材**：
  - 76 / 76 武将立绘、44 / 44 全卡牌插画、3D 青铜虎符模型；
  - 44 / 44 全卡牌独立中文语音（含全部武器、防具、坐骑与木牛流马）；
  - 141 条原创武将技能台词（4 种音色区分武将气质）与独立的安装/发动分离装备音效、打击/回血音效。

### 4. 多模式行为树电脑 AI
- 基于 **「黑板（`BotBlackboard`）+ 分层行为树（`BehaviorTreeBotAgent`）」** 设计，仅读取按观察者过滤的 `GameView`（不偷看暗牌）。
- 支持按游戏模式独立装配策略套件（`IBotBehaviorProfile`），已内置**军争身份局**与**国战模式**两套行为树，可根据局势推理身份倾向、合理发动主动技/卖血技/改判技与无懈可击。

### 5. 房主权威 TCP 联机与断线重连
- 房主运行权威规则内核，客户端仅接收经过视野过滤的 `GameView` 与决策请求，天然防作弊。
- 支持备战大厅建房（自动探测外网/局域网 IP）、远程选将、未满席位自动随机补齐电脑、读条时长同步、房主离开通知，以及基于 `ReconnectToken` 的断线重连与待决策恢复。

---

## 架构概览

核心规则引擎（`Sanguosha.Core`）完全脱离 Godot 依赖，采用三层解耦设计：

1. **底层原子动作管线（`src/Sanguosha.Core/Actions/`）**  
   将从牌堆取牌（`TakeFromDrawPileAction`）、摸牌（`DrawCardsAction`）、批量移牌（`MoveCardsAction`）、伤害（`DealDamageAction`）、体力流失（`LoseHpAction`）、回复（`RecoverHpAction`）、判定（`JudgeAction`）、翻面/连环/标记/阵亡统一封装为原子动作，走 LIFO 结算栈与 `Before / After` 事件拦截（带递归深度保护）。
2. **模块化独立技能层（`src/Sanguosha.Core/Skills/`）**  
   140 个技能类按职责划分为四大基类并注册到 `SkillRegistry`，统一按优先级与当前回合座次调度：
   - `TriggerSkill`（事件触发技）
   - `ActiveSkill`（出牌阶段主动技）
   - `ViewAsSkill`（牌面转化技）
   - `RuleModifierSkill`（距离、手牌上限、出杀次数、目标禁止与花色/牌名覆写）
3. **客户端表现层（`game/`）**  
   Godot 4.8 .NET 项目只负责将 `GameView` 渲染为牌桌 UI、播放动画与音效，并把玩家点击转化为 `PlayerDecision`，单机、联机房主与联机客户端共用同一套界面逻辑。

### 目录结构

```text
├── src/Sanguosha.Core/          # 纯 C# 规则内核（net8.0，无 Godot 依赖）
│   ├── Actions/                 # 底层原子动作与区域/移动原因定义
│   ├── Ai/                      # 黑板 + 多模式行为树 AI（军争 / 国战）
│   ├── Cards/                   # 卡牌目录与 161 张 OL 军争牌堆
│   ├── Decisions/               # 决策请求/响应协议与 IPlayerAgent
│   ├── Game/                    # 引擎主调度、阶段流转、战斗与判定管线
│   ├── Generals/                # 76 名武将图鉴与扩展包定义
│   ├── Net/                     # GameView 视野过滤、TCP 联机大厅与断线重连
│   └── Skills/                  # 140 个模块化独立技能（Active / ViewAs / Modifiers / Triggers）
├── tests/Sanguosha.Core.Tests/  # xUnit 单元测试、联机集成测试与全武将跑局压力测试（304 项）
├── game/                        # Godot 4.8 .NET 客户端工程（net10.0）
│   ├── src/                     # 牌桌 UI、备战大厅、武将图鉴、特效与语音调度
│   ├── assets/                  # 立绘、卡面、语音、音效、UI 贴图与 3D 虎符模型
│   └── export_presets.cfg       # Windows / Linux 64 位导出预设
├── .github/workflows/           # CI 测试与跨平台自动打包发布工作流
├── docs/                        # 架构设计、规则范围、UI 说明与实机截图
└── tools/                       # 语音/音效离线生成脚本
```

---

## 快速开始

### 方式一：直接下载运行（推荐）

前往本仓库的 **Releases** 页面下载对应平台的预编译压缩包，解压后直接运行即可：
- **Windows (x86_64)**：`SanguoshaDesktop-<version>-windows-x64.zip`
- **Linux (x86_64)**：`SanguoshaDesktop-<version>-linux-x64.tar.gz`

### 方式二：从源码编译与运行

#### 环境要求
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（规则内核与测试）
- [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（Godot 客户端工程）
- [Godot 4.8-stable .NET](https://godotengine.org/download)（运行与导出客户端）

#### 编译与测试

```bash
# 还原并编译全部工程（Core + Game + Tests）
dotnet build Sanguosha.slnx --configuration Release

# 运行全部 304 项核心规则、行为树 AI 与 TCP 联机测试
dotnet test Sanguosha.slnx --configuration Release
```

#### 启动游戏
使用 **Godot 4.8 .NET** 编辑器打开 `game/project.godot` 并点击运行（或使用对应命令行加载 `game/` 项目）。

---

## 自动构建与发布（GitHub Actions）

仓库已配置完整的 CI/CD 工作流：

- **持续集成（`.github/workflows/ci.yml`）**：每次向 `main` / `master` 推送或提交 Pull Request 时，自动执行 Release 编译与全部 304 项测试。
- **自动打包与发版（`.github/workflows/release.yml`）**：
  - 推送 `v*` 标签（例如 `git tag v0.1.0 && git push origin v0.1.0`）时，自动构建并导出 Windows x64（`.zip`）与 Linux x64（`.tar.gz`）安装包，生成 `SHA256SUMS.txt` 并发布 GitHub Release；
  - 也可在仓库 **Actions → Build & Release → Run workflow** 中手动触发试打包并下载 Artifact。

---

## 相关文档

- [系统架构设计](docs/architecture.md)
- [军争规则范围说明](docs/rules-scope.md)
- [GUI v2 界面设计说明](docs/gui-redesign-v2.md)
- [阶段验收记录](docs/acceptance.md)

---

## 免责声明与许可证

- **非商业同人声明**：本项目为学习与兴趣驱动的非商业开源同人复刻项目，游戏玩法与规则体系致敬经典《三国杀》，不用于任何商业用途；项目中的美术立绘、卡牌插画、3D 模型与语音音效均由独立流程生成/制作，不包含商业游戏的原始资源文件。
- **开源协议**：本项目基于 [MIT License](LICENSE) 开源。
