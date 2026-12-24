using System.Text.RegularExpressions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Ai;

/// <summary>选牌请求行为树上下文。</summary>
public sealed class ChooseCardsContext
{
    public required BotBlackboard Blackboard { get; init; }
    public required ChooseCardsRequest Request { get; init; }
    public PlayerDecision? Decision { get; set; }
}

/// <summary>选项请求行为树上下文。</summary>
public sealed class ChooseOptionContext
{
    public required BotBlackboard Blackboard { get; init; }
    public required ChooseOptionRequest Request { get; init; }
    public PlayerDecision? Decision { get; set; }
}

/// <summary>选择目标区域牌请求行为树上下文。</summary>
public sealed class ChooseTargetCardContext
{
    public required BotBlackboard Blackboard { get; init; }
    public required ChooseTargetCardRequest Request { get; init; }
    public PlayerDecision? Decision { get; set; }
}

/// <summary>
/// 回合外响应与多步技能交互行为树：
/// 涵盖濒死求桃、无懈可击、出闪/出杀与卖血技协同、改判（鬼才/鬼道）、
/// 五谷选牌、弃牌保核心牌、目标筛选、以及拆顺区域优先级。
/// </summary>
public static partial class ReactionTreeBuilder
{
    private static readonly string[] BeneficialTargetPromptKeywords =
    [
        "青囊", "结姻", "仁德", "遗计", "节命", "放权", "直谏", "补益", "急救", "黄天", "天香",
    ];

    private static readonly string[] AlwaysAcceptYesNoKeywords =
    [
        "八卦阵", "奸雄", "遗计", "闭月", "英姿", "集智", "洛神", "激昂", "铁骑",
        "激将", "护驾", "反馈", "烈弓", "狂骨", "连营", "克己", "突袭", "枭姬",
        "屯田", "观星", "再起", "红颜", "英魂", "志继", "化身", "新生",
    ];

    private static readonly string[] HarmfulTrickNames =
    [
        "乐不思蜀", "兵粮寸断", "过河拆桥", "顺手牵羊", "决斗",
        "南蛮入侵", "万箭齐发", "火攻", "借刀杀人", "闪电",
    ];

    private static readonly string[] BeneficialTrickNames =
    [
        "无中生有", "五谷丰登", "桃园结义",
    ];

    // ---------------------------------------------------------------------
    // 1. ChooseCardsRequest 行为树
    // ---------------------------------------------------------------------

    public static IBtNode<ChooseCardsContext> BuildStandardChooseCardsTree(
        params IBtNode<ChooseCardsContext>[] modeSpecificPrefixNodes)
    {
        var nodes = new List<IBtNode<ChooseCardsContext>>(modeSpecificPrefixNodes);
        nodes.AddRange(
        [
            new BtAction<ChooseCardsContext>(TryConsumePlannedCards),
            new BtAction<ChooseCardsContext>(TryHandleDyingRescue),
            new BtAction<ChooseCardsContext>(TryHandleNullification),
            new BtAction<ChooseCardsContext>(TryHandleJudgeReplacementCards),
            new BtAction<ChooseCardsContext>(TryHandleWuguPick),
            new BtAction<ChooseCardsContext>(TryHandleCombatResponseCards),
            new BtAction<ChooseCardsContext>(TryHandleHuogongCards),
            new BtAction<ChooseCardsContext>(TryHandleDiscardOrRequiredCards),
            new BtAction<ChooseCardsContext>(FallbackChooseCards),
        ]);
        return new BtSelector<ChooseCardsContext>(nodes);
    }

    private static bool TryConsumePlannedCards(ChooseCardsContext ctx)
    {
        var plan = ctx.Blackboard.PendingPlan;
        if (plan is null || plan.PlannedCardIds.Count == 0)
        {
            return false;
        }

        if (!ctx.Request.Prompt.Contains(plan.SkillId, StringComparison.Ordinal))
        {
            return false;
        }

        var candidateSet = ctx.Request.CandidateCardIds.ToHashSet();
        var valid = plan.PlannedCardIds.Where(candidateSet.Contains).Distinct().ToList();
        if (valid.Count >= ctx.Request.MinCount && valid.Count <= ctx.Request.MaxCount)
        {
            ctx.Decision = PlayerDecision.Cards(valid.ToArray());
            return true;
        }

        return false;
    }

    private static bool TryHandleDyingRescue(ChooseCardsContext ctx)
    {
        if (!ctx.Request.Prompt.Contains("濒死", StringComparison.Ordinal))
        {
            return false;
        }

        var target = FindMentionedPlayer(ctx.Blackboard, ctx.Request.Prompt);
        var shouldSave = target is null ||
                         target.Id == ctx.Blackboard.SelfPlayerId ||
                         ctx.Blackboard.IsAlly(target.Id);
        if (!shouldSave && ctx.Request.AllowCancel)
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        // 自己濒死时优先用【酒】保命，省下【桃】
        if (target?.Id == ctx.Blackboard.SelfPlayerId)
        {
            var jiu = ctx.Request.CandidateCardIds.FirstOrDefault(id =>
                ctx.Blackboard.GetKnownCard(id)?.DefinitionId == "jiu");
            if (jiu != 0)
            {
                ctx.Decision = PlayerDecision.Cards(jiu);
                return true;
            }
        }

        var chosen = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds)
            .Take(ctx.Request.MinCount)
            .ToArray();
        ctx.Decision = PlayerDecision.Cards(chosen);
        return true;
    }

    private static bool TryHandleNullification(ChooseCardsContext ctx)
    {
        if (!ctx.Request.Prompt.Contains("无懈可击", StringComparison.Ordinal))
        {
            return false;
        }

        var prompt = ctx.Request.Prompt;
        // 抵消上一张无懈可击：简单保守策略，避免双方互刷无懈耗尽手牌
        if (prompt.Contains("上一张【无懈可击】", StringComparison.Ordinal))
        {
            if (ctx.Request.AllowCancel)
            {
                ctx.Decision = PlayerDecision.Cancel();
                return true;
            }

            return false;
        }

        var trickName = ExtractNullifiedTrickName(prompt);
        var target = FindMentionedPlayer(ctx.Blackboard, prompt);
        var shouldNullify = false;

        if (trickName is not null)
        {
            if (HarmfulTrickNames.Contains(trickName))
            {
                // 负面锦囊指向友方（或自己）时才无懈
                shouldNullify = target is not null && ctx.Blackboard.IsAlly(target.Id);
            }
            else if (BeneficialTrickNames.Contains(trickName))
            {
                // 正面锦囊指向敌方时才无懈（如敌方无中生有）
                if (target is not null)
                {
                    shouldNullify = ctx.Blackboard.IsEnemy(target.Id);
                }
                else if (ctx.Blackboard.View is { } view)
                {
                    shouldNullify = ctx.Blackboard.IsEnemy(view.CurrentPlayerId);
                }
            }
        }

        if (!shouldNullify && ctx.Request.AllowCancel)
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        var cardId = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds)[0];
        ctx.Decision = PlayerDecision.Cards(cardId);
        return true;
    }

    private static bool TryHandleJudgeReplacementCards(ChooseCardsContext ctx)
    {
        if (!ctx.Request.Prompt.Contains("代替当前判定牌", StringComparison.Ordinal))
        {
            return false;
        }

        // 优先选择保留价值最低的手牌进行改判
        var ordered = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds);
        if (ordered.Count == 0 && ctx.Request.AllowCancel)
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        var bestId = ordered[0];
        // 若最便宜的牌都是桃且允许取消，放弃改判
        if (ctx.Request.AllowCancel && ctx.Blackboard.GetKnownCard(bestId)?.DefinitionId == "tao")
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        ctx.Decision = PlayerDecision.Cards(bestId);
        return true;
    }

    private static bool TryHandleWuguPick(ChooseCardsContext ctx)
    {
        if (!ctx.Request.Prompt.Contains("五谷丰登", StringComparison.Ordinal))
        {
            return false;
        }

        var best = ctx.Blackboard.OrderByHighestGainValue(ctx.Request.CandidateCardIds)
            .Take(ctx.Request.MinCount)
            .ToArray();
        ctx.Decision = PlayerDecision.Cards(best);
        return true;
    }

    private static bool TryHandleCombatResponseCards(ChooseCardsContext ctx)
    {
        var prompt = ctx.Request.Prompt;
        var isJinkAsk = prompt.Contains("【闪】", StringComparison.Ordinal);
        var isSlashAsk = prompt.Contains("【杀】", StringComparison.Ordinal);
        if (!isJinkAsk && !isSlashAsk)
        {
            return false;
        }

        // 青龙偃月刀追杀：仅对敌方追杀
        if (prompt.Contains("青龙偃月刀", StringComparison.Ordinal))
        {
            var target = FindMentionedPlayer(ctx.Blackboard, prompt);
            if (target is not null && !ctx.Blackboard.IsEnemy(target.Id) && ctx.Request.AllowCancel)
            {
                ctx.Decision = PlayerDecision.Cancel();
                return true;
            }
        }

        // 卖血技协同：拥有奸雄/遗计/反馈/刚烈/节命/放逐且血量健康(>=3)且仅剩1张闪时，
        // 策略性卖血不闪，保留最后一张闪并赚取卖血收益
        var self = ctx.Blackboard.Self;
        if (isJinkAsk &&
            ctx.Request.AllowCancel &&
            self is not null &&
            self.Hp >= 3 &&
            ctx.Blackboard.SelfHasMasochismSkill() &&
            ctx.Request.CandidateCardIds.Count == 1 &&
            !prompt.Contains("雷击", StringComparison.Ordinal))
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        var chosen = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds)
            .Take(ctx.Request.MinCount)
            .ToArray();
        ctx.Decision = PlayerDecision.Cards(chosen);
        return true;
    }

    private static bool TryHandleHuogongCards(ChooseCardsContext ctx)
    {
        if (!ctx.Request.Prompt.Contains("火攻", StringComparison.Ordinal))
        {
            return false;
        }

        var ordered = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds);
        if (ctx.Request.AllowCancel)
        {
            // 火攻弃置同花色手牌：如果必须弃桃且敌方非残血则取消
            var candidate = ordered[0];
            if (ctx.Blackboard.GetKnownCard(candidate)?.DefinitionId == "tao")
            {
                ctx.Decision = PlayerDecision.Cancel();
                return true;
            }
        }

        ctx.Decision = PlayerDecision.Cards(ordered.Take(ctx.Request.MinCount).ToArray());
        return true;
    }

    private static bool TryHandleDiscardOrRequiredCards(ChooseCardsContext ctx)
    {
        if (ctx.Request.AllowCancel && ctx.Request.MinCount == 0)
        {
            return false;
        }

        // 改判选牌（鬼道 / 鬼才 / 极略·鬼才）：基于当前翻开的判定牌与判定原因精准挑牌
        if (ctx.Request.Prompt.Contains("鬼道", StringComparison.Ordinal) ||
            ctx.Request.Prompt.Contains("鬼才", StringComparison.Ordinal))
        {
            var candidateViews = ctx.Request.CandidateCardIds
                .Select(id => ctx.Blackboard.GetKnownCard(id))
                .Where(card => card is not null)
                .Select(card => card!)
                .ToList();
            var bestCard = PickBestJudgmentReplacementCard(ctx.Blackboard, candidateViews);
            if (bestCard is not null)
            {
                ctx.Decision = PlayerDecision.Cards(bestCard.CardId);
                return true;
            }

            if (ctx.Request.AllowCancel)
            {
                ctx.Decision = PlayerDecision.Cancel();
                return true;
            }
        }

        // 必选弃牌、拼点、或明确需要选牌时：
        // 拼点选点数最大的低价值牌；其余弃牌选保留价值最低的牌
        if (ctx.Request.Prompt.Contains("拼点", StringComparison.Ordinal))
        {
            var pick = ctx.Request.CandidateCardIds
                .OrderByDescending(id => ctx.Blackboard.GetKnownCard(id)?.Rank ?? 0)
                .ThenBy(id => ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(id), forKeep: true))
                .Take(ctx.Request.MinCount)
                .ToArray();
            ctx.Decision = PlayerDecision.Cards(pick);
            return true;
        }

        if (!ctx.Request.AllowCancel)
        {
            var pick = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds)
                .Take(ctx.Request.MinCount)
                .ToArray();
            ctx.Decision = PlayerDecision.Cards(pick);
            return true;
        }

        return false;
    }

    private static bool FallbackChooseCards(ChooseCardsContext ctx)
    {
        // 可选且非前述明确场景：默认取消以避免无脑乱弃关键牌
        if (ctx.Request.AllowCancel)
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        var count = Math.Clamp(ctx.Request.MinCount, 0, ctx.Request.CandidateCardIds.Count);
        var picked = ctx.Blackboard.OrderByLowestKeepValue(ctx.Request.CandidateCardIds)
            .Take(count)
            .ToArray();
        ctx.Decision = PlayerDecision.Cards(picked);
        return true;
    }

    // ---------------------------------------------------------------------
    // 2. ChooseOptionRequest 行为树
    // ---------------------------------------------------------------------

    public static IBtNode<ChooseOptionContext> BuildStandardChooseOptionTree(
        params IBtNode<ChooseOptionContext>[] modeSpecificPrefixNodes)
    {
        var nodes = new List<IBtNode<ChooseOptionContext>>
        {
            new BtAction<ChooseOptionContext>(TryHandleLuckCard),
            new BtAction<ChooseOptionContext>(TryConsumePlannedOption),
        };
        nodes.AddRange(modeSpecificPrefixNodes);
        nodes.AddRange(
        [
            new BtAction<ChooseOptionContext>(TryHandleTargetSelectionOption),
            new BtAction<ChooseOptionContext>(TryHandleYesNoOption),
            new BtAction<ChooseOptionContext>(TryHandleSuitGuessOption),
            new BtAction<ChooseOptionContext>(TryHandleSpecialOption),
            new BtAction<ChooseOptionContext>(FallbackChooseOption),
        ]);
        return new BtSelector<ChooseOptionContext>(nodes);
    }

    private static bool TryHandleLuckCard(ChooseOptionContext ctx)
    {
        if (ctx.Request.Options.Any(o => o.Id == "keep_hand"))
        {
            ctx.Decision = PlayerDecision.Option("keep_hand");
            return true;
        }

        return false;
    }

    private static bool TryConsumePlannedOption(ChooseOptionContext ctx)
    {
        var plan = ctx.Blackboard.PendingPlan;
        if (plan is null || !ctx.Request.Prompt.Contains(plan.SkillId, StringComparison.Ordinal))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(plan.PlannedOptionId))
        {
            var matched = ctx.Request.Options.FirstOrDefault(o => o.Id == plan.PlannedOptionId);
            if (matched is not null)
            {
                ctx.Decision = PlayerDecision.Option(matched.Id);
                return true;
            }
        }

        // 匹配 user:{id} / target:{id} / player:{id}
        if (plan.PrimaryTargetId is { } primaryId)
        {
            var direct = FindOptionForPlayerId(ctx.Request.Options, primaryId);
            if (direct is not null)
            {
                // 如果选项全是 target:{id} 且存在 SecondaryTargetId（例如离间第二步），按 prompt 区分
                if (plan.SecondaryTargetId is { } secondaryId &&
                    ctx.Request.Prompt.Contains("目标", StringComparison.Ordinal))
                {
                    var second = FindOptionForPlayerId(ctx.Request.Options, secondaryId);
                    if (second is not null)
                    {
                        ctx.Decision = PlayerDecision.Option(second.Id);
                        return true;
                    }
                }

                ctx.Decision = PlayerDecision.Option(direct.Id);
                return true;
            }
        }

        if (plan.SecondaryTargetId is { } fallbackSecondId)
        {
            var second = FindOptionForPlayerId(ctx.Request.Options, fallbackSecondId);
            if (second is not null)
            {
                ctx.Decision = PlayerDecision.Option(second.Id);
                return true;
            }
        }

        return false;
    }

    private static bool TryHandleTargetSelectionOption(ChooseOptionContext ctx)
    {
        var playerOptions = ctx.Request.Options
            .Select(o => (Option: o, PlayerId: TryParseOptionPlayerId(o.Id)))
            .Where(pair => pair.PlayerId.HasValue)
            .Select(pair => (pair.Option, PlayerId: pair.PlayerId!.Value))
            .ToList();

        if (playerOptions.Count == 0)
        {
            return false;
        }

        var isBeneficial = BeneficialTargetPromptKeywords.Any(k =>
            ctx.Request.Prompt.Contains(k, StringComparison.Ordinal));
        var isHeal = ctx.Request.Prompt.Contains("回复", StringComparison.Ordinal);

        if (isBeneficial)
        {
            var bestAlly = playerOptions
                .Where(pair => ctx.Blackboard.IsAlly(pair.PlayerId))
                .OrderByDescending(pair => ctx.Blackboard.EvaluateAllySupportPriority(pair.PlayerId, forHeal: isHeal))
                .FirstOrDefault();

            if (bestAlly.Option is not null)
            {
                ctx.Decision = PlayerDecision.Option(bestAlly.Option.Id);
                return true;
            }

            if (ctx.Request.AllowCancel)
            {
                ctx.Decision = PlayerDecision.Cancel();
                return true;
            }
        }
        else
        {
            var bestEnemy = playerOptions
                .Where(pair => ctx.Blackboard.IsEnemy(pair.PlayerId))
                .OrderByDescending(pair => ctx.Blackboard.EvaluateEnemyPriority(pair.PlayerId))
                .FirstOrDefault();

            if (bestEnemy.Option is not null)
            {
                ctx.Decision = PlayerDecision.Option(bestEnemy.Option.Id);
                return true;
            }

            // 场上只剩友方且允许取消时，坚决不伤害队友
            if (ctx.Request.AllowCancel)
            {
                ctx.Decision = PlayerDecision.Cancel();
                return true;
            }
        }

        ctx.Decision = PlayerDecision.Option(playerOptions[0].Option.Id);
        return true;
    }

    private static bool TryHandleYesNoOption(ChooseOptionContext ctx)
    {
        var yes = ctx.Request.Options.FirstOrDefault(o => o.Id == "yes");
        var no = ctx.Request.Options.FirstOrDefault(o => o.Id == "no");
        if (yes is null || no is null)
        {
            return false;
        }

        var prompt = ctx.Request.Prompt;

        // 1. 改判技（鬼才 / 鬼道 / 极略·鬼才）：根据当前已翻开的判定牌与判定原因评估是否值得改判
        if (prompt.Contains("鬼才", StringComparison.Ordinal) || prompt.Contains("鬼道", StringComparison.Ordinal))
        {
            var view = ctx.Blackboard.View;
            if (view is null)
            {
                ctx.Decision = PlayerDecision.Option("no");
                return true;
            }

            var isGuidao = prompt.Contains("鬼道", StringComparison.Ordinal);
            var selfEquip = ctx.Blackboard.Self?.Equipment ?? [];
            var candidates = isGuidao
                ? view.Hand.Concat(selfEquip).Where(c => BotBlackboard.IsBlackSuit(c.Suit)).ToList()
                : view.Hand;
            var best = PickBestJudgmentReplacementCard(ctx.Blackboard, candidates);
            ctx.Decision = PlayerDecision.Option(best is not null ? "yes" : "no");
            return true;
        }

        // 2. 伤害/削弱类触发技（刚烈、放逐、反馈、寒冰剑、贯石斧、雌雄双股剑、麒麟弓等）：避免误伤友方
        if (prompt.Contains("刚烈", StringComparison.Ordinal) ||
            prompt.Contains("放逐", StringComparison.Ordinal) ||
            prompt.Contains("反馈", StringComparison.Ordinal) ||
            prompt.Contains("寒冰剑", StringComparison.Ordinal) ||
            prompt.Contains("贯石斧", StringComparison.Ordinal) ||
            prompt.Contains("雌雄双股剑", StringComparison.Ordinal) ||
            prompt.Contains("麒麟弓", StringComparison.Ordinal))
        {
            var mentioned = FindMentionedPlayer(ctx.Blackboard, prompt);
            if (mentioned is not null && ctx.Blackboard.IsAlly(mentioned.Id))
            {
                ctx.Decision = PlayerDecision.Option("no");
                return true;
            }

            // 贯石斧要弃2张牌，仅当手牌/装备较多(>=3)时才强命
            if (prompt.Contains("贯石斧", StringComparison.Ordinal) &&
                (ctx.Blackboard.View?.Hand.Count ?? 0) < 3)
            {
                ctx.Decision = PlayerDecision.Option("no");
                return true;
            }

            ctx.Decision = PlayerDecision.Option("yes");
            return true;
        }

        // 3. 蛊惑质疑：保守，默认不盲目质疑送对方摸牌
        if (prompt.Contains("蛊惑", StringComparison.Ordinal) && prompt.Contains("质疑", StringComparison.Ordinal))
        {
            ctx.Decision = PlayerDecision.Option("no");
            return true;
        }

        // 4. 正面无损收益技能
        if (AlwaysAcceptYesNoKeywords.Any(k => prompt.Contains(k, StringComparison.Ordinal)))
        {
            ctx.Decision = PlayerDecision.Option("yes");
            return true;
        }

        // 其余未特化的 yes/no：默认 yes（保持大部分技能活性）
        ctx.Decision = PlayerDecision.Option("yes");
        return true;
    }

    private static CardView? PickBestJudgmentReplacementCard(
        BotBlackboard bb,
        IReadOnlyList<CardView> candidates)
    {
        var view = bb.View;
        if (view?.PendingJudgmentCard is not { } current || candidates.Count == 0)
        {
            return null;
        }

        var subjectId = view.PendingJudgmentPlayerId ?? -1;
        var isSubjectFriendly = subjectId == view.ViewerPlayerId || bb.IsAlly(subjectId);
        var reason = view.PendingJudgmentReason ?? string.Empty;

        static bool IsLightningHit(CardView card) =>
            (Suit)card.Suit == Suit.Spade && card.Rank is >= 2 and <= 9;

        Func<CardView, bool>? desiredPredicate = reason switch
        {
            "雷击" => !isSubjectFriendly
                ? c => (Suit)c.Suit == Suit.Spade
                : c => (Suit)c.Suit != Suit.Spade,
            "闪电" => isSubjectFriendly
                ? c => !IsLightningHit(c)
                : IsLightningHit,
            "乐不思蜀" => isSubjectFriendly
                ? c => (Suit)c.Suit == Suit.Heart
                : c => (Suit)c.Suit != Suit.Heart,
            "兵粮寸断" => isSubjectFriendly
                ? c => (Suit)c.Suit == Suit.Club
                : c => (Suit)c.Suit != Suit.Club,
            "八卦阵" or "铁骑" => isSubjectFriendly
                ? c => !BotBlackboard.IsBlackSuit(c.Suit)
                : c => BotBlackboard.IsBlackSuit(c.Suit),
            "洛神" => isSubjectFriendly
                ? c => BotBlackboard.IsBlackSuit(c.Suit)
                : c => !BotBlackboard.IsBlackSuit(c.Suit),
            "刚烈" => isSubjectFriendly
                ? c => (Suit)c.Suit != Suit.Heart
                : c => (Suit)c.Suit == Suit.Heart,
            "暴虐" => isSubjectFriendly
                ? c => (Suit)c.Suit == Suit.Spade
                : c => (Suit)c.Suit != Suit.Spade,
            _ => null,
        };

        if (desiredPredicate is null)
        {
            return null;
        }

        // 当前翻开的判定牌已经满足期望结果时，不需要浪费牌改判
        if (desiredPredicate(current))
        {
            return null;
        }

        // 筛选能逆转判定结果的候选牌，优先打出保留价值最低的牌；闪电救命/雷击劈敌允许打出更高价值牌
        var highPriority = reason is "闪电" or "雷击";
        var maxSpendValue = highPriority ? 95 : 68;
        return candidates
            .Where(desiredPredicate)
            .Where(c => bb.EvaluateCardValue(c, forKeep: true) <= maxSpendValue)
            .OrderBy(c => bb.EvaluateCardValue(c, forKeep: true))
            .FirstOrDefault();
    }

    private static bool TryHandleSuitGuessOption(ChooseOptionContext ctx)
    {
        if (!ctx.Request.Options.All(o => o.Id.StartsWith("suit:", StringComparison.Ordinal)))
        {
            return false;
        }

        // 反间猜花色：尽量避开自己已知弃牌堆中最多的花色，提高猜中概率
        var counts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["suit:Spade"] = 0,
            ["suit:Heart"] = 0,
            ["suit:Club"] = 0,
            ["suit:Diamond"] = 0,
        };

        if (ctx.Blackboard.View is { } view)
        {
            foreach (var card in view.KnownCards.Values)
            {
                var key = $"suit:{(Suit)card.Suit}";
                if (counts.ContainsKey(key))
                {
                    counts[key]++;
                }
            }
        }

        var best = ctx.Request.Options
            .OrderBy(o => counts.TryGetValue(o.Id, out var c) ? c : 0)
            .First();
        ctx.Decision = PlayerDecision.Option(best.Id);
        return true;
    }

    private static bool TryHandleSpecialOption(ChooseOptionContext ctx)
    {
        // 雌雄双股剑应对：若自己手牌充裕且有低价值牌则弃1张，否则让对方摸1张
        if (ctx.Request.Options.Any(o => o.Id == "discard") &&
            ctx.Request.Options.Any(o => o.Id == "draw"))
        {
            var view = ctx.Blackboard.View;
            var hasCheap = view is not null && view.Hand.Any(c =>
                ctx.Blackboard.EvaluateCardValue(c, forKeep: true) <= 55);
            ctx.Decision = PlayerDecision.Option(hasCheap ? "discard" : "draw");
            return true;
        }

        // 麒麟弓选马：优先弃防御马(+1马)
        var defHorse = ctx.Request.Options.FirstOrDefault(o =>
            string.Equals(o.Id, nameof(EquipSlot.DefensiveHorse), StringComparison.Ordinal));
        if (defHorse is not null)
        {
            ctx.Decision = PlayerDecision.Option(defHorse.Id);
            return true;
        }

        // 左慈·化身选技：准备阶段优先进攻/过牌/主动技，回合结束后优先防御/卖血技
        if (ctx.Request.Options.Count > 0 &&
            ctx.Request.Options.All(o => o.Id.StartsWith("huashen:", StringComparison.Ordinal)))
        {
            var isOffTurnDefense = ctx.Blackboard.View?.Phase == (int)Game.GamePhase.None &&
                                   ctx.Blackboard.View?.TurnNumber > 0;
            var bestHuashen = ctx.Request.Options
                .OrderByDescending(o => ScoreHuashenOption(o.Id, isOffTurnDefense))
                .First();
            ctx.Decision = PlayerDecision.Option(bestHuashen.Id);
            return true;
        }

        return false;
    }

    private static int ScoreHuashenOption(string optionId, bool isOffTurnDefense)
    {
        var parts = optionId.Split(':', 3);
        var skill = parts.Length == 3 ? parts[2] : string.Empty;
        if (isOffTurnDefense)
        {
            return skill switch
            {
                "遗计" or "归心" or "八阵" or "空城" => 95,
                "奸雄" or "放逐" or "节命" or "天香" or "倾国" => 88,
                "反馈" or "刚烈" or "龙胆" or "雷击" or "享乐" or "流离" => 82,
                "伤逝" or "毅重" or "智迟" or "急救" or "固政" or "悲歌" or "补益" => 76,
                "帷幕" or "谦逊" or "飞影" or "连营" or "枭姬" or "落英" => 70,
                _ => 40,
            };
        }

        return skill switch
        {
            "制衡" or "观星" or "洛神" or "涉猎" or "英姿" => 95,
            "突袭" or "离间" or "反间" or "缔盟" or "攻心" or "仁德" => 88,
            "闭月" or "英魂" or "好施" or "再起" or "举荐" or "明策" or "直谏" => 82,
            "咆哮" or "武圣" or "龙胆" or "无双" or "铁骑" or "烈弓" or "强袭" or "挑衅" or "陷阵" or "破军" => 78,
            "连营" or "集智" or "奇袭" or "国色" or "火计" or "双雄" or "断粮" or "甘露" or "眩惑" => 74,
            "青囊" or "结姻" or "苦肉" or "巧变" => 68,
            _ => 45,
        };
    }

    private static bool FallbackChooseOption(ChooseOptionContext ctx)
    {
        if (ctx.Request.Options.Count == 0)
        {
            ctx.Decision = PlayerDecision.Cancel();
            return true;
        }

        ctx.Decision = PlayerDecision.Option(ctx.Request.Options[0].Id);
        return true;
    }

    // ---------------------------------------------------------------------
    // 3. ChooseTargetCardRequest 行为树（过河拆桥 / 顺手牵羊 / 反馈等）
    // ---------------------------------------------------------------------

    public static IBtNode<ChooseTargetCardContext> BuildStandardChooseTargetCardTree(
        params IBtNode<ChooseTargetCardContext>[] modeSpecificPrefixNodes)
    {
        var nodes = new List<IBtNode<ChooseTargetCardContext>>(modeSpecificPrefixNodes);
        nodes.AddRange(
        [
            new BtAction<ChooseTargetCardContext>(TryPickAllyJudgmentCard),
            new BtAction<ChooseTargetCardContext>(TryPickBestEnemyCard),
            new BtAction<ChooseTargetCardContext>(FallbackPickTargetCard),
        ]);
        return new BtSelector<ChooseTargetCardContext>(nodes);
    }

    private static bool TryPickAllyJudgmentCard(ChooseTargetCardContext ctx)
    {
        if (!ctx.Blackboard.IsAlly(ctx.Request.TargetPlayerId))
        {
            return false;
        }

        // 对友方：优先拆/顺其判定区中的乐不思蜀/兵粮寸断/闪电
        var judgeOption = ctx.Request.Options
            .Where(o => o.Zone == TargetCardZone.Judgment)
            .OrderByDescending(o =>
            {
                var defId = o.CardId is { } cid ? ctx.Blackboard.GetKnownCard(cid)?.DefinitionId : null;
                return defId switch
                {
                    "lebu" => 100,
                    "bingliang" => 90,
                    "shandian" => 80,
                    _ => 50,
                };
            })
            .FirstOrDefault();

        if (judgeOption is not null)
        {
            ctx.Decision = PlayerDecision.Option(judgeOption.Id);
            return true;
        }

        return false;
    }

    private static bool TryPickBestEnemyCard(ChooseTargetCardContext ctx)
    {
        TargetCardOption? bestOption = null;
        var bestScore = int.MinValue;

        foreach (var option in ctx.Request.Options)
        {
            int score;
            if (option.Zone == TargetCardZone.Judgment)
            {
                // 绝不帮敌人拆掉他自己判定区里的乐不思蜀/兵粮寸断！
                var defId = option.CardId is { } cid ? ctx.Blackboard.GetKnownCard(cid)?.DefinitionId : null;
                score = defId is "lebu" or "bingliang" ? -500 : 10;
            }
            else if (option.Zone == TargetCardZone.Equipment)
            {
                var card = option.CardId is { } cid ? ctx.Blackboard.GetKnownCard(cid) : null;
                score = card is not null ? ctx.Blackboard.EvaluateCardValue(card, forKeep: false) : 70;
            }
            else
            {
                // 手牌区：稳定中等偏高收益
                score = 68;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        if (bestOption is not null)
        {
            ctx.Decision = PlayerDecision.Option(bestOption.Id);
            return true;
        }

        return false;
    }

    private static bool FallbackPickTargetCard(ChooseTargetCardContext ctx)
    {
        ctx.Decision = PlayerDecision.Option(ctx.Request.Options[0].Id);
        return true;
    }

    // ---------------------------------------------------------------------
    // 辅助解析方法
    // ---------------------------------------------------------------------

    private static PlayerView? FindMentionedPlayer(BotBlackboard blackboard, string prompt)
    {
        if (blackboard.View is null || string.IsNullOrWhiteSpace(prompt))
        {
            return null;
        }

        // 按名字长度降序匹配，避免短名字误匹配长名字子串
        foreach (var player in blackboard.View.Players.OrderByDescending(p => p.Name.Length))
        {
            if (!string.IsNullOrEmpty(player.Name) && prompt.Contains(player.Name, StringComparison.Ordinal))
            {
                return player;
            }
        }

        return null;
    }

    private static string? ExtractNullifiedTrickName(string prompt)
    {
        var match = NullifiedTrickRegex().Match(prompt);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static DecisionOption? FindOptionForPlayerId(IReadOnlyList<DecisionOption> options, int playerId)
    {
        var suffix = $":{playerId}";
        return options.FirstOrDefault(o =>
            o.Id.EndsWith(suffix, StringComparison.Ordinal) &&
            (o.Id.StartsWith("target:", StringComparison.Ordinal) ||
             o.Id.StartsWith("user:", StringComparison.Ordinal) ||
             o.Id.StartsWith("player:", StringComparison.Ordinal)));
    }

    private static int? TryParseOptionPlayerId(string optionId)
    {
        foreach (var prefix in new[] { "target:", "user:", "player:" })
        {
            if (optionId.StartsWith(prefix, StringComparison.Ordinal) &&
                int.TryParse(optionId[prefix.Length..], out var id))
            {
                return id;
            }
        }

        return null;
    }

    [GeneratedRegex("抵消【([^】]+)】")]
    private static partial Regex NullifiedTrickRegex();
}
