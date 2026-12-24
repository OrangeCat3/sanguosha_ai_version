using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Ai.Modes;

/// <summary>
/// 国战模式战术评估器：
/// 以势力阵营（魏/蜀/吴/群）为结盟基础，无主公/身份概念；
/// 动态统计场上各势力存活人数，对人数领先的“大国”施加额外集火压制权重，实现大国均衡。
/// </summary>
public sealed class GuozhanTacticalEvaluator : IBotTacticalEvaluator
{
    public static GuozhanTacticalEvaluator Instance { get; } = new();

    public int EvaluateFriendScore(BotBlackboard blackboard, int targetId)
    {
        if (targetId == blackboard.SelfPlayerId)
        {
            return 120;
        }

        var self = blackboard.Self;
        var target = blackboard.GetPlayer(targetId);
        if (self is null || target is null || blackboard.View is null)
        {
            return -15;
        }

        // 神势力或未知阵营在国战中按独立/野心家竞争对手处理
        if (self.Kingdom == (int)Kingdom.God || target.Kingdom == (int)Kingdom.God)
        {
            return -55;
        }

        // 同势力结盟
        if (self.Kingdom == target.Kingdom)
        {
            return 100;
        }

        // 异势力为敌，且对人数最多的“大国”势力仇恨更高（国战大国均衡原则）
        var targetFactionCount = CountAliveByKingdom(blackboard.View, target.Kingdom);
        var maxEnemyFactionCount = MaxAliveEnemyKingdomCount(blackboard.View, self.Kingdom);
        if (targetFactionCount >= 2 && targetFactionCount == maxEnemyFactionCount)
        {
            return -105;
        }

        return -60;
    }

    public int EvaluateEnemyPriority(BotBlackboard blackboard, int targetId)
    {
        var target = blackboard.GetPlayer(targetId);
        if (target is null || !target.Alive || targetId == blackboard.SelfPlayerId)
        {
            return int.MinValue / 4;
        }

        var friendScore = EvaluateFriendScore(blackboard, targetId);
        if (friendScore > 0)
        {
            return -500 - friendScore;
        }

        var score = -friendScore * 2;
        score += BotBlackboard.ScoreEnemyBaseThreat(target);

        // 大国均衡压制：人数领先的敌对大势力获得额外集火加权
        if (blackboard.View is not null && target.Kingdom != (int)Kingdom.God)
        {
            var factionCount = CountAliveByKingdom(blackboard.View, target.Kingdom);
            if (factionCount >= 2)
            {
                score += (factionCount - 1) * 35;
            }
        }

        return score;
    }

    public int EvaluateAllySupportPriority(BotBlackboard blackboard, int targetId, bool forHeal)
    {
        var target = blackboard.GetPlayer(targetId);
        if (target is null || !target.Alive)
        {
            return int.MinValue / 4;
        }

        var friendScore = EvaluateFriendScore(blackboard, targetId);
        if (friendScore < 20)
        {
            return -500;
        }

        if (forHeal && target.Hp >= target.MaxHp)
        {
            return -500;
        }

        // 国战无主公加权，纯粹按同势力队友的生存/手牌紧急度支援
        return friendScore + BotBlackboard.ScoreAllyBaseSupport(target, forHeal);
    }

    private static int CountAliveByKingdom(GameView view, int kingdom) =>
        view.Players.Count(p => p.Alive && p.Kingdom == kingdom);

    private static int MaxAliveEnemyKingdomCount(GameView view, int selfKingdom)
    {
        var max = 0;
        foreach (var group in view.Players
                     .Where(p => p.Alive && p.Kingdom != selfKingdom && p.Kingdom != (int)Kingdom.God)
                     .GroupBy(p => p.Kingdom))
        {
            var count = group.Count();
            if (count > max)
            {
                max = count;
            }
        }

        return max;
    }
}

/// <summary>
/// 国战模式专属行为树套件：
/// 1. 移除身份局主公技分支（黄天/激将）；
/// 2. 强调阵营拉锯与续航：防具/防御装备前置，先稳固防线再控场输出；
/// 3. 谨慎 AOE：南蛮/万箭要求更高净收益阈值且绝不误伤 1 血同势力队友；
/// 4. 响应树前置国战亮将（明置）策略节点。
/// </summary>
public sealed class GuozhanBehaviorProfile : IBotBehaviorProfile
{
    public GameMode Mode => GameMode.Guozhan;
    public string Name => "国战势力对抗行为树";
    public IBotTacticalEvaluator Evaluator => GuozhanTacticalEvaluator.Instance;

    public IBtNode<PlayPhaseContext> BuildPlayPhaseTree() =>
        new BtSelector<PlayPhaseContext>(
            PlayPhaseTreeBuilder.CircuitBreakerNode(),
            PlayPhaseTreeBuilder.SurvivalSubtree(),
            PlayPhaseTreeBuilder.DrawAndFilterSubtree(includeLordSkills: false),
            // 国战重防线与续航：优先装齐进攻与防御装备，再打控场与输出
            PlayPhaseTreeBuilder.OffensiveEquipNode(),
            PlayPhaseTreeBuilder.DefensiveEquipNode(),
            PlayPhaseTreeBuilder.ControlSubtree(),
            PlayPhaseTreeBuilder.BurstSubtree(
                includeLordSkills: false,
                customAoeNode: TryUseGuozhanAoeTrick),
            PlayPhaseTreeBuilder.CleanupSubtree(includeDefensiveEquip: false),
            PlayPhaseTreeBuilder.EndPhaseNode());

    public IBtNode<ChooseCardsContext> BuildChooseCardsTree() =>
        ReactionTreeBuilder.BuildStandardChooseCardsTree();

    public IBtNode<ChooseOptionContext> BuildChooseOptionTree() =>
        ReactionTreeBuilder.BuildStandardChooseOptionTree(
            new BtAction<ChooseOptionContext>(TryHandleGuozhanRevealOption));

    public IBtNode<ChooseTargetCardContext> BuildChooseTargetCardTree() =>
        ReactionTreeBuilder.BuildStandardChooseTargetCardTree();

    /// <summary>
    /// 国战谨慎 AOE 节点：避免在同势力队友残血时释放南蛮/万箭，
    /// 且要求敌我净收益至少 >= 2（防止拉满全桌嘲讽成为众矢之的）。
    /// </summary>
    private static bool TryUseGuozhanAoeTrick(PlayPhaseContext ctx) =>
        PlayPhaseTreeBuilder.TryUseAoeTrickWithMinBenefit(
            ctx,
            minBenefit: 2,
            avoidHurtingCriticalAlly: true);

    /// <summary>
    /// 国战亮将/明置选项决策：
    /// 当场上已有同势力队友或自身体力健康（Hp >= 3）时积极亮将建立阵营联动；
    /// 孤立且低血（Hp <= 2 且场上无同势力）时保持暗置苟活，避免成为集火目标。
    /// </summary>
    private static bool TryHandleGuozhanRevealOption(ChooseOptionContext ctx)
    {
        var prompt = ctx.Request.Prompt;
        if (!prompt.Contains("亮将", StringComparison.Ordinal) &&
            !prompt.Contains("明置", StringComparison.Ordinal))
        {
            return false;
        }

        var revealOption = ctx.Request.Options.FirstOrDefault(o =>
            o.Id is "yes" or "reveal" or "mingzhi" ||
            o.Id.StartsWith("reveal:", StringComparison.Ordinal));
        var hideOption = ctx.Request.Options.FirstOrDefault(o =>
            o.Id is "no" or "keep_hidden" or "hide");

        if (revealOption is null)
        {
            return false;
        }

        var self = ctx.Blackboard.Self;
        var hasAliveSameKingdomAlly = ctx.Blackboard.AliveOthers().Any(p => ctx.Blackboard.IsAlly(p.Id));
        var shouldReveal = hasAliveSameKingdomAlly || (self?.Hp ?? 3) >= 3;

        if (shouldReveal)
        {
            ctx.Decision = PlayerDecision.Option(revealOption.Id);
            return true;
        }

        if (hideOption is not null)
        {
            ctx.Decision = PlayerDecision.Option(hideOption.Id);
            return true;
        }

        if (ctx.Request.AllowCancel)
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        ctx.Decision = PlayerDecision.Option(revealOption.Id);
        return true;
    }
}
