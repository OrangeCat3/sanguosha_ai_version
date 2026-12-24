# 第一阶段验收报告（Round 40）

## 结论

本阶段目标——Godot 4.8 .NET/C# 桌面版三国杀复刻的**项目骨架、架构文档与规则内核第一阶段**——已完成并有自动化验证：

- 规则内核是独立 net8.0 纯 C# 类库，不引用 Godot，可用 xUnit 独立测试
- 标准包 + 风包 + 火包 + 林包 + 山包：**65 名武将 / 119 个技能**全部实现基础版
- 身份模式 5 人 / 8 人
- 房主权威联机：TCP JSON-lines 直连、按观察者过滤视图、断线重连、房主离开通知
- Godot 4.8 本地单机 / 主机 / 客户端三模式 UI，2D 牌桌、选将、5/8 人、结算、文字日志
- 原创程序化音效（运行时合成）与 1 件 Tripo MCP 生成的 3D 藏品

## 自动化验证证据

| 项目 | 结果 |
| --- | --- |
| `dotnet build Sanguosha.slnx` | 0 warning / 0 error |
| `dotnet test tests/Sanguosha.Core.Tests/...` | **223 / 223** passed |
| `godot_run_headless --quit-after 30` | exit 0（含菜单 3D 模型加载） |
| 5 人全武将随机完整对局 fuzz | 3000 局无异常 |
| 8 人全武将随机完整对局 fuzz | 600 局无异常 |
| 真实 TCP 远程单座位回合 | 通过 |
| 真实 TCP 决策中掉线 → 令牌重连 → 重发决策 → 完成回合 | 通过 |
| 真实 TCP 双远程 + 主机 bot 的 5 人整局 | 通过（两个远程客户端均有视图与决策） |
| 真实窗口 UI 冒烟 | 主菜单选将/人数下拉、8 人牌桌、3D 虎符自转预览均已截图确认 |

## 联机协议摘要

- 消息：`hello` / `welcome` / `state_view` / `decision_request` / `decision_response` / `error` / `game_over` / `reconnect`
- `WelcomeMessage.ReconnectToken`：首连发放、`ReconnectMessage` 换新 TCP 连接恢复原座位
- `RemotePlayerAgent(allowReconnect: true)`：断线时保留待决策，`ReplaceConnectionAsync` 在新连接重发
- `HostedGameSession.ReconnectAsync`：换绑连接并推送最新过滤视图
- `HostedGameSession.NotifyHostLeavingAsync`：房主退出运行中对局前通知客户端
- 客户端 `HelloMessage.GeneralId`：远程玩家选将在开局座位创建时生效

## 资产来源（Tripo 只经 MCP）

- 工具：`tripo_text_to_model` → HD v3.1，`texture=false`，`face_limit=5000`
- 生成任务：`01a293d8-0fc5-7bcc-9f50-3770bb12999a`，结果模型 `01a293d8-e10b-7c98-80be-fbdc9c890f66`
- 导出：`tripo_export_model` GLB，export id `01a293d9-25dd-7c79-aeed-6a508524c05e`
- Tripo GLB 的 meshopt / KHR_mesh_quantization 扩展在 Godot 4.8 运行时不支持，故用 Blender 5.2 转为未压缩 GLB：
  `game/assets/models/tiger_tally.glb`（88 KB，2412 顶点 / 4836 面）
- Godot 运行时 `GltfDocument` 加载，覆盖青铜 PBR 材质并在主菜单自动旋转展示

## 已知限制 / 后续工作

- 联机是 TCP 直连（局域网或可直连的公网地址），**尚未实现 NAT 穿透 / 中继**；重连、视图、房主权威均已覆盖
- 真实双开 Godot 窗口的整局 / 断线重连未做自动化 UI 验收；其底层 TCP 与规则链路已被集成测试覆盖
- 部分技能为简化版（详见 `README.md` 的各包「简化」条目）；无手牌交互的模糊规则按常见规则简化
- 机器人仍是简单策略（首张合法牌 / 首个选项），非正式 AI
- 美术：程序化 UI、合成音效、1 件 Tripo 3D 藏品，以及经用户确认用 Google 图像生成的水墨战场背景 / 金边命令面板 / 卡面（见 `art/README.md`）；尚未做完整角色立绘 / 动画 / 技能特效
