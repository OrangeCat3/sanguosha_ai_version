# 架构说明

## 原则

1. **规则与引擎解耦**：`Sanguosha.Core` 是纯 .NET 类库（net8.0），不引用 Godot。Game 工程是 Godot 4.8 .NET（net10.0）。规则测试不启动游戏；将来同一套内核可以直接跑在无头服务器上。
2. **单线程、命令队列**：一局游戏的所有状态变化都经过一个串行的规则循环。遇到玩家选择就 `await` 挂起，绝不并发修改状态。
3. **房主权威**：房主运行完整规则内核；客户端只收到过滤后的视图，提交操作意图，由房主校验和结算。
4. **确定性**：随机数用带种子的自实现 PRNG；同一初始状态 + 同一操作序列可以重放，方便测试和复现 bug。
5. **表现层只读**：Godot 场景不持有规则状态，只负责把 ViewModel 画出来、把输入变成命令。

## 目录

```text
src/Sanguosha.Core/
  Cards/      卡牌定义与牌堆目录
  Generals/   武将元数据与（后续）技能实现
  Game/       状态模型、回合流程、时机系统
  Decisions/  玩家决策请求/响应、IPlayerAgent
tests/Sanguosha.Core.Tests/
game/         Godot 4.8 .NET 工程
```

## 规则内核

### 状态

- `PlayerState`：身份、武将、体力、手牌、装备区、判定区、存活、标记
- `GameState`：玩家、牌堆、弃牌堆、处理区、当前回合、阶段、胜负
- 卡牌是 `CardInstance`（实例 id + 定义 id + 花色 + 点数），同名牌的不同花色/点数互不混淆

### 回合流程

`Prepare → Judgment → Draw → Play → Discard → Finish`

每个阶段内再发时机事件。技能通过统一的事件/时机系统参与，不把技能逻辑硬编码进流程。

### 玩家决策

规则内核不直接碰 UI，而是向 `IPlayerAgent` 发起 `DecisionRequest`：

- `ChooseCardsRequest`：从候选牌中选 N 张（如弃牌、打出闪）
- `ChooseOptionRequest`：从选项中选择（如是否发动技能）
- 后续：`PlayPhaseRequest`、`ChoosePlayersRequest` 等

内核只接受在请求范围内的回答；不合法回答视为协议错误（测试里直接抛异常，联机时房主可判负/代打）。

`IPlayerAgent` 的实现：

- `ScriptedAgent`：测试用，按预设脚本回答并记录请求
- `LocalUiAgent`：Godot 本地玩家
- `RemoteAgent`：把请求通过网络发给对应客户端，等待回复
- `BotAgent`：简单 AI，用于跑自动化对局

### 时机 / 事件

后续实现统一的 `GameEvent` 与 `Skill` 触发：

- 事件例子：回合开始/结束、阶段开始/结束、造成伤害、受到伤害、濒死求桃、使用/打出牌、成为目标、判定牌生效前
- 技能声明自己关心的时机与优先级，由引擎按座次/优先级依次询问
- 需要打断并插入结算（无懈可击链、濒死求桃）时，通过异步事件栈处理

## 联机（TCP 直连 + 重连已实现；NAT 穿透/中继待做）

- **拓扑**：房主 + 客户端星型。房主跑 Core；客户端不跑权威规则。
- **传输**：`INetworkConnection` 抽象。`InMemoryConnectionPair` 用于确定性测试；`TcpJsonListener` / `TcpJsonClient` / `TcpJsonConnection` 实现换行分隔 JSON 的 TCP 直连。
- **协议**：`NetEnvelope { Type, Data }`。消息类型：`hello` / `welcome` / `state_view` / `decision_request` / `decision_response` / `error` / `game_over` / `reconnect`。`WelcomeMessage` 携带 `ReconnectToken`。
- **大厅**：`NetworkLobby.AcceptAsync` 读取 `Hello`、分配座位并回发 `Welcome`；开局后同一监听端口继续由 `AcceptReconnectAsync` 接受 `Reconnect` 握手，验证令牌后恢复原 `PlayerId`/`Name`。
- **会话**：`HostedGameSession` 持有权威 `GameEngine`；远程座位由 `RemotePlayerAgent` 驱动。每次决策前向每个远程座位广播单独裁剪的 `GameView`，再发送 `DecisionRequest`。
- **隐藏信息**：手牌、牌堆顺序、其他玩家的身份只在房主端存在。给每个玩家的 `GameView` 单独裁剪，绝不广播完整状态。
- **重连**：`RemotePlayerAgent(allowReconnect: true)` 在断线时保留待决策；`ReplaceConnectionAsync` 取消旧接收循环、释放旧连接并在新连接上重发待决 `DecisionRequest`。`HostedGameSession.ReconnectAsync` 更新座位连接并推送最新视图；`BroadcastViewsAsync` 对断线连接发送失败做容错。客户端 `RemoteGameClient.ReconnectAsync` 发送 `Reconnect`，Godot 客户端保存令牌并在主菜单提供「重连上一局」。
- **反作弊边界**：房主本身是玩家，好友局可接受房主作弊；若以后做排位，同一 Core 搬到服务器即可。

## 测试策略

- 规则单元测试（xUnit）：每条规则、每个武将技能的关键时机
- 场景回放测试：脚本化 agent 的完整对局，验证不变量（牌总数守恒、体力范围等）
- 机器人对局：大量随机种子跑完整局，找死循环、非法状态、未处理分支
- 联机前：纯逻辑测试通过后再接 Godot 与网络
