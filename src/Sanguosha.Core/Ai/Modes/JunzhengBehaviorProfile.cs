using Sanguosha.Core.Game;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Ai.Modes;

/// <summary>
/// 军争身份局战术评估器：严格基于 <see cref="GameView"/> 公开身份与局势进行主/忠/反/内推理，
/// 包括反贼集火主公、内奸前期控场保主后期反水、忠臣/主公优先援助主公等身份局核心策略。
/// </summary>
public sealed class JunzhengTacticalEvaluator : IBotTacticalEvaluator
{
    public static JunzhengTacticalEvaluator Instance { get; } = new();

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
            return -10;
        }

        var selfIdentity = ParseIdentity(self.Identity);
        var targetIdentity = ParseIdentity(target.Identity);
        var aliveCount = blackboard.View.Players.Count(p => p.Alive);

        if (selfIdentity is Identity.Lord or Identity.Loyalist)
        {
            return targetIdentity switch
            {
                Identity.Lord => 110,
                Identity.Loyalist => 95,
                Identity.Rebel => -100,
                Identity.Renegade => -65,
                _ => target.IsLord ? 110 : -15,
            };
        }

        if (selfIdentity == Identity.Rebel)
        {
            return targetIdentity switch
            {
                Identity.Rebel => 90,
                Identity.Lord => -110,
                Identity.Loyalist => -95,
                Identity.Renegade => -35,
                _ => target.IsLord ? -110 : -10,
            };
        }

        if (selfIdentity == Identity.Renegade)
        {
            // 内奸前期避免主公过早阵亡，后期（存活<=3人）转攻主公。
            if (target.IsLord || targetIdentity == Identity.Lord)
            {
                if (aliveCount <= 2)
                {
                    return -110;
                }

                if (target.Hp <= 1 && aliveCount >= 4)
                {
                    return 45;
                }

                return aliveCount <= 3 ? -55 : 15;
            }

            return targetIdentity switch
            {
                Identity.Rebel => -50,
                Identity.Loyalist => -40,
                _ => -30,
            };
        }

        return -20;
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

        // 反贼对主公额外集火权重
        if (ParseIdentity(blackboard.Self?.Identity) == Identity.Rebel && target.IsLord)
        {
            score += 45;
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

        var score = friendScore;
        if (target.IsLord)
        {
            score += 40;
        }

        score += BotBlackboard.ScoreAllyBaseSupport(target, forHeal);
        return score;
    }

    private static Identity? ParseIdentity(string? raw) =>
        Enum.TryParse<Identity>(raw, ignoreCase: true, out var parsed) ? parsed : null;
}

/// <summary>
/// 军争身份局专属行为树套件：
/// 包含主公技（黄天/激将）、身份局激进输出节奏与完整的回合外响应树。
/// </summary>
public sealed class JunzhengBehaviorProfile : IBotBehaviorProfile
{
    public GameMode Mode => GameMode.Junzheng;
    public string Name => "军争身份局行为树";
    public IBotTacticalEvaluator Evaluator => JunzhengTacticalEvaluator.Instance;

    public IBtNode<PlayPhaseContext> BuildPlayPhaseTree() =>
        new BtSelector<PlayPhaseContext>(
            PlayPhaseTreeBuilder.CircuitBreakerNode(),
            PlayPhaseTreeBuilder.SurvivalSubtree(),
            PlayPhaseTreeBuilder.DrawAndFilterSubtree(includeLordSkills: true),
            PlayPhaseTreeBuilder.OffensiveEquipNode(),
            PlayPhaseTreeBuilder.ControlSubtree(),
            PlayPhaseTreeBuilder.BurstSubtree(includeLordSkills: true),
            PlayPhaseTreeBuilder.CleanupSubtree(includeDefensiveEquip: true),
            PlayPhaseTreeBuilder.EndPhaseNode());

    public IBtNode<ChooseCardsContext> BuildChooseCardsTree() =>
        ReactionTreeBuilder.BuildStandardChooseCardsTree();

    public IBtNode<ChooseOptionContext> BuildChooseOptionTree() =>
        ReactionTreeBuilder.BuildStandardChooseOptionTree();

    public IBtNode<ChooseTargetCardContext> BuildChooseTargetCardTree() =>
        ReactionTreeBuilder.BuildStandardChooseTargetCardTree();
}
