using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Ai;

/// <summary>
/// 基于「黑板 + 分层行为树」的电脑 AI 代理。
/// 仅通过按玩家过滤的 <see cref="GameView"/> 获取公开局势与自身手牌（防作弊），
/// 支持出牌阶段主动技能、多步技能计划缓存、回合外响应、智能弃牌与防死循环熔断。
/// </summary>
public sealed class BehaviorTreeBotAgent : IPlayerAgent
{
    private readonly int _decisionDelayMilliseconds;
    private readonly bool _hasExplicitProfile;
    private readonly BotBlackboard _blackboard;
    private IBotBehaviorProfile _profile;
    private IBtNode<PlayPhaseContext> _playPhaseTree;
    private IBtNode<ChooseCardsContext> _chooseCardsTree;
    private IBtNode<ChooseOptionContext> _chooseOptionTree;
    private IBtNode<ChooseTargetCardContext> _chooseTargetCardTree;

    private Func<int, GameView>? _viewProvider;

    public BehaviorTreeBotAgent(
        int decisionDelayMilliseconds = 0,
        Func<int, GameView>? viewProvider = null,
        GameMode mode = GameMode.Junzheng)
        : this(BotBehaviorProfileRegistry.Get(mode), decisionDelayMilliseconds, viewProvider, hasExplicitProfile: false)
    {
    }

    public BehaviorTreeBotAgent(
        IBotBehaviorProfile profile,
        int decisionDelayMilliseconds = 0,
        Func<int, GameView>? viewProvider = null)
        : this(profile, decisionDelayMilliseconds, viewProvider, hasExplicitProfile: true)
    {
    }

    private BehaviorTreeBotAgent(
        IBotBehaviorProfile profile,
        int decisionDelayMilliseconds,
        Func<int, GameView>? viewProvider,
        bool hasExplicitProfile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _decisionDelayMilliseconds = Math.Max(0, decisionDelayMilliseconds);
        _viewProvider = viewProvider;
        _hasExplicitProfile = hasExplicitProfile;
        _profile = profile;
        _blackboard = new BotBlackboard(profile.Evaluator);
        _playPhaseTree = profile.BuildPlayPhaseTree();
        _chooseCardsTree = profile.BuildChooseCardsTree();
        _chooseOptionTree = profile.BuildChooseOptionTree();
        _chooseTargetCardTree = profile.BuildChooseTargetCardTree();
    }

    /// <summary>当前生效的模式行为树套件。</summary>
    public IBotBehaviorProfile Profile => _profile;

    /// <summary>当前行为树对应的游戏模式。</summary>
    public GameMode Mode => _profile.Mode;

    /// <summary>暴露只读黑板以便单元测试与调试观测。</summary>
    public BotBlackboard Blackboard => _blackboard;

    /// <summary>切换当前代理使用的模式行为树套件与战术评估器。</summary>
    public void ApplyProfile(IBotBehaviorProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profile = profile;
        _blackboard.SetEvaluator(profile.Evaluator);
        _playPhaseTree = profile.BuildPlayPhaseTree();
        _chooseCardsTree = profile.BuildChooseCardsTree();
        _chooseOptionTree = profile.BuildChooseOptionTree();
        _chooseTargetCardTree = profile.BuildChooseTargetCardTree();
    }

    /// <summary>绑定按 viewerPlayerId 过滤的只读视野提供器。</summary>
    public void BindViewProvider(Func<int, GameView> viewProvider)
    {
        ArgumentNullException.ThrowIfNull(viewProvider);
        _viewProvider = viewProvider;
    }

    /// <summary>
    /// 直接绑定至 <see cref="GameEngine"/>，自动通过 <see cref="GameViewBuilder.Create"/> 过滤视野；
    /// 若未显式传入自定义套件，则自动按引擎的 <see cref="GameState.Mode"/> 装配对应模式的行为树。
    /// </summary>
    public void BindEngine(GameEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (!_hasExplicitProfile && engine.State.Mode != _profile.Mode)
        {
            ApplyProfile(BotBehaviorProfileRegistry.Get(engine.State.Mode));
        }

        _viewProvider = viewerPlayerId => GameViewBuilder.Create(engine.State, viewerPlayerId);
    }

    /// <summary>批量将字典/集合中的所有 <see cref="BehaviorTreeBotAgent"/> 绑定到指定引擎。</summary>
    public static void BindAll(IEnumerable<IPlayerAgent> agents, GameEngine engine)
    {
        ArgumentNullException.ThrowIfNull(agents);
        ArgumentNullException.ThrowIfNull(engine);
        foreach (var agent in agents)
        {
            if (agent is BehaviorTreeBotAgent bot)
            {
                bot.BindEngine(engine);
            }
        }
    }

    public async ValueTask<PlayerDecision> DecideAsync(
        DecisionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 开局手气卡询问立即作答，不阻塞开局演出
        if (request is ChooseOptionRequest optionRequest &&
            optionRequest.Options.Any(candidate => candidate.Id == "keep_hand"))
        {
            return PlayerDecision.Option("keep_hand");
        }

        if (_decisionDelayMilliseconds > 0)
        {
            await Task.Delay(_decisionDelayMilliseconds, cancellationToken);
        }

        var view = _viewProvider?.Invoke(request.PlayerId);
        _blackboard.Refresh(request.PlayerId, view);

        return request switch
        {
            PlayPhaseRequest play => DecidePlayPhase(play),
            ChooseCardsRequest chooseCards => DecideChooseCards(chooseCards),
            ChooseOptionRequest chooseOption => DecideChooseOption(chooseOption),
            ChooseTargetCardRequest targetCard => DecideChooseTargetCard(targetCard),
            _ => throw new InvalidOperationException($"Unsupported decision request {request.GetType().Name}."),
        };
    }

    private PlayerDecision DecidePlayPhase(PlayPhaseRequest request)
    {
        // 回到新的出牌选择点时清理旧的跨步计划
        _blackboard.PendingPlan = null;

        var ctx = new PlayPhaseContext
        {
            Blackboard = _blackboard,
            Request = request,
        };
        _playPhaseTree.Tick(ctx);

        if (ctx.Decision is { Canceled: false, OptionId: { Length: > 0 } id } &&
            request.Options.Any(o => o.Id == id))
        {
            return ctx.Decision;
        }

        var fallback = request.Options.FirstOrDefault(o => o.Kind == PlayOptionKind.EndPhase)
            ?? request.Options[0];
        return PlayerDecision.Option(fallback.Id);
    }

    private PlayerDecision DecideChooseCards(ChooseCardsRequest request)
    {
        var ctx = new ChooseCardsContext
        {
            Blackboard = _blackboard,
            Request = request,
        };
        _chooseCardsTree.Tick(ctx);

        return ValidateChooseCards(request, ctx.Decision);
    }

    private PlayerDecision DecideChooseOption(ChooseOptionRequest request)
    {
        var ctx = new ChooseOptionContext
        {
            Blackboard = _blackboard,
            Request = request,
        };
        _chooseOptionTree.Tick(ctx);

        return ValidateChooseOption(request, ctx.Decision);
    }

    private PlayerDecision DecideChooseTargetCard(ChooseTargetCardRequest request)
    {
        if (request.Options.Count == 0)
        {
            throw new InvalidOperationException("Target-card request has no options.");
        }

        var ctx = new ChooseTargetCardContext
        {
            Blackboard = _blackboard,
            Request = request,
        };
        _chooseTargetCardTree.Tick(ctx);

        if (ctx.Decision is { Canceled: false, OptionId: { Length: > 0 } id } &&
            request.Options.Any(o => o.Id == id))
        {
            return ctx.Decision;
        }

        return PlayerDecision.Option(request.Options[0].Id);
    }

    private PlayerDecision ValidateChooseCards(ChooseCardsRequest request, PlayerDecision? decision)
    {
        if (decision is not null)
        {
            if (decision.Canceled)
            {
                if (request.AllowCancel)
                {
                    return decision;
                }
            }
            else
            {
                var candidateSet = request.CandidateCardIds.ToHashSet();
                var distinct = decision.CardIds.Distinct().Where(candidateSet.Contains).ToArray();
                if (distinct.Length == decision.CardIds.Count &&
                    distinct.Length >= request.MinCount &&
                    distinct.Length <= request.MaxCount)
                {
                    return decision;
                }
            }
        }

        if (request.AllowCancel)
        {
            return PlayerDecision.Cancel();
        }

        var count = Math.Clamp(request.MinCount, 0, request.CandidateCardIds.Count);
        var fallbackCards = _blackboard.OrderByLowestKeepValue(request.CandidateCardIds).Take(count).ToArray();
        return PlayerDecision.Cards(fallbackCards);
    }

    private static PlayerDecision ValidateChooseOption(ChooseOptionRequest request, PlayerDecision? decision)
    {
        if (decision is not null)
        {
            if (decision.Canceled)
            {
                if (request.AllowCancel)
                {
                    return decision;
                }
            }
            else if (!string.IsNullOrEmpty(decision.OptionId) &&
                     request.Options.Any(o => o.Id == decision.OptionId))
            {
                return decision;
            }
        }

        if (request.Options.Count == 0 || request.AllowCancel)
        {
            return request.Options.Count > 0 && !request.AllowCancel
                ? PlayerDecision.Option(request.Options[0].Id)
                : PlayerDecision.Cancel();
        }

        return PlayerDecision.Option(request.Options[0].Id);
    }
}
