using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Ai;

/// <summary>出牌阶段行为树上下文。</summary>
public sealed class PlayPhaseContext
{
    public required BotBlackboard Blackboard { get; init; }
    public required PlayPhaseRequest Request { get; init; }
    public PlayerDecision? Decision { get; set; }

    public bool ChooseOption(PlayOption option)
    {
        Decision = PlayerDecision.Option(option.Id);
        Blackboard.RecordPlayAction();
        return true;
    }

    public PlayOption? FindSkillOption(string skillId) =>
        Request.Options.FirstOrDefault(o =>
            o.Kind == PlayOptionKind.UseSkill &&
            string.Equals(o.SkillId, skillId, StringComparison.Ordinal) &&
            !Blackboard.IsSkillBlocked(skillId));

    public IEnumerable<PlayOption> CardOptions() =>
        Request.Options.Where(o => o.Kind == PlayOptionKind.UseCard);
}

/// <summary>出牌阶段可复用行为树子树与叶节点库，由各模式专属 <see cref="IBotBehaviorProfile"/> 自由组合装配。</summary>
public static class PlayPhaseTreeBuilder
{
    public static IBtNode<PlayPhaseContext> CircuitBreakerNode() =>
        new BtAction<PlayPhaseContext>(TryCircuitBreakerEndPhase);

    public static IBtNode<PlayPhaseContext> SurvivalSubtree() =>
        new BtSelector<PlayPhaseContext>(
            new BtAction<PlayPhaseContext>(TryUsePeach),
            new BtAction<PlayPhaseContext>(TryUseQingnang),
            new BtAction<PlayPhaseContext>(TryUseJieyin),
            new BtAction<PlayPhaseContext>(TryUseTaoyuan),
            new BtAction<PlayPhaseContext>(TryUseRendeForHeal));

    public static IBtNode<PlayPhaseContext> DrawAndFilterSubtree(bool includeLordSkills)
    {
        var nodes = new List<IBtNode<PlayPhaseContext>>
        {
            new BtAction<PlayPhaseContext>(TryUseWuzhong),
            new BtAction<PlayPhaseContext>(TryUseZhiheng),
            new BtAction<PlayPhaseContext>(TryUseKurou),
            new BtAction<PlayPhaseContext>(TryUseZhijian),
            new BtAction<PlayPhaseContext>(TryUseWugu),
        };
        if (includeLordSkills)
        {
            nodes.Add(new BtAction<PlayPhaseContext>(TryUseHuangtian));
        }

        nodes.Add(new BtAction<PlayPhaseContext>(TryUseGongxin));
        nodes.Add(new BtAction<PlayPhaseContext>(TryUseTianyi));
        nodes.Add(new BtAction<PlayPhaseContext>(TryUseQuhu));
        nodes.Add(new BtAction<PlayPhaseContext>(TryUseDimeng));
        return new BtSelector<PlayPhaseContext>(nodes);
    }

    public static IBtNode<PlayPhaseContext> OffensiveEquipNode() =>
        new BtAction<PlayPhaseContext>(TryEquipOffensiveOrUpgrade);

    public static IBtNode<PlayPhaseContext> DefensiveEquipNode() =>
        new BtAction<PlayPhaseContext>(TryEquipDefensiveOrAnyUpgrade);

    public static IBtNode<PlayPhaseContext> ControlSubtree() =>
        new BtSelector<PlayPhaseContext>(
            new BtAction<PlayPhaseContext>(TryUseShunshouOrGuohe),
            new BtAction<PlayPhaseContext>(TryUseJixi),
            new BtAction<PlayPhaseContext>(TryUseLebuOrBingliang),
            new BtAction<PlayPhaseContext>(TryUseLijian),
            new BtAction<PlayPhaseContext>(TryUseFanjian),
            new BtAction<PlayPhaseContext>(TryUseTiaoxin),
            new BtAction<PlayPhaseContext>(TryUseTiesuoLink),
            new BtAction<PlayPhaseContext>(TryUseJiedao));

    public static IBtNode<PlayPhaseContext> BurstSubtree(
        bool includeLordSkills,
        Func<PlayPhaseContext, bool>? customAoeNode = null)
    {
        var nodes = new List<IBtNode<PlayPhaseContext>>
        {
            new BtAction<PlayPhaseContext>(TryUseWuqian),
            new BtAction<PlayPhaseContext>(TryUseShenfen),
            new BtAction<PlayPhaseContext>(TryUseYeyan),
            new BtAction<PlayPhaseContext>(TryUseLuanwu),
            new BtAction<PlayPhaseContext>(customAoeNode ?? TryUseAoeTrick),
            new BtAction<PlayPhaseContext>(TryUseDuel),
            new BtAction<PlayPhaseContext>(TryUseHuogong),
            new BtAction<PlayPhaseContext>(TryUseQiangxi),
            new BtAction<PlayPhaseContext>(TryUseJiuBeforeSlash),
            new BtAction<PlayPhaseContext>(TryUseBestSlash),
        };
        if (includeLordSkills)
        {
            nodes.Add(new BtAction<PlayPhaseContext>(TryUseJijiang));
        }

        nodes.Add(new BtAction<PlayPhaseContext>(TryUseShensu));
        return new BtSelector<PlayPhaseContext>(nodes);
    }

    public static IBtNode<PlayPhaseContext> CleanupSubtree(bool includeDefensiveEquip = true)
    {
        var nodes = new List<IBtNode<PlayPhaseContext>>();
        if (includeDefensiveEquip)
        {
            nodes.Add(new BtAction<PlayPhaseContext>(TryEquipDefensiveOrAnyUpgrade));
        }

        nodes.Add(new BtAction<PlayPhaseContext>(TryRecastTiesuo));
        nodes.Add(new BtAction<PlayPhaseContext>(TryUseRendeForExcessCards));
        nodes.Add(new BtAction<PlayPhaseContext>(TryUseFangquan));
        return new BtSelector<PlayPhaseContext>(nodes);
    }

    public static IBtNode<PlayPhaseContext> EndPhaseNode() =>
        new BtAction<PlayPhaseContext>(EndPhase);

    private static bool TryCircuitBreakerEndPhase(PlayPhaseContext ctx)
    {
        if (ctx.Blackboard.PlayActionsThisTurn < BotBlackboard.MaxPlayPhaseActionsPerTurn)
        {
            return false;
        }

        return EndPhase(ctx);
    }

    // ---------------------------------------------------------------------
    // 分支 2：生存与紧急回复
    // ---------------------------------------------------------------------

    private static bool TryUsePeach(PlayPhaseContext ctx)
    {
        var self = ctx.Blackboard.Self;
        if (self is not null && self.Hp >= self.MaxHp)
        {
            return false;
        }

        var peach = ctx.CardOptions().FirstOrDefault(o => IsCardEffect(ctx, o, "tao", "桃"));
        return peach is not null && ctx.ChooseOption(peach);
    }

    private static bool TryUseQingnang(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("青囊");
        var view = ctx.Blackboard.View;
        if (option is null || view is null || view.Hand.Count == 0)
        {
            return false;
        }

        var bestAlly = view.Players
            .Where(p => p.Alive && p.Hp < p.MaxHp && ctx.Blackboard.IsAlly(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateAllySupportPriority(p.Id, forHeal: true))
            .FirstOrDefault();
        if (bestAlly is null)
        {
            return false;
        }

        var orderedCards = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId));
        var discardId = orderedCards[0];
        var discardVal = ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(discardId), forKeep: true);

        // 避免拿桃换1血（除非救1血危殆主公/核心队友且自己满血）
        if (ctx.Blackboard.GetKnownCard(discardId)?.DefinitionId == "tao" && bestAlly.Id == ctx.Blackboard.SelfPlayerId)
        {
            return false;
        }

        if (discardVal > 78 && bestAlly.Hp >= 2)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "青囊",
            PrimaryTargetId = bestAlly.Id,
            PlannedCardIds = [discardId],
        };
        ctx.Blackboard.RecordSkillAttempt("青囊", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseJieyin(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("结姻");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null || view.Hand.Count < 2)
        {
            return false;
        }

        var bestMaleAlly = view.Players
            .Where(p => p.Alive &&
                        p.Hp < p.MaxHp &&
                        !GeneralCatalog.IsFemale(p.GeneralId) &&
                        ctx.Blackboard.IsAlly(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateAllySupportPriority(p.Id, forHeal: true))
            .FirstOrDefault();
        if (bestMaleAlly is null)
        {
            return false;
        }

        var orderedCards = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId));
        var costCards = orderedCards.Take(2).ToArray();
        var totalCost = costCards.Sum(id => ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(id), forKeep: true));

        // 自己也受伤时回 2 血收益巨大，门槛放宽；否则避免弃两张极高价值牌
        var maxAcceptableCost = self.Hp < self.MaxHp ? 165 : (bestMaleAlly.Hp <= 1 ? 155 : 120);
        if (totalCost > maxAcceptableCost)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "结姻",
            PrimaryTargetId = bestMaleAlly.Id,
            PlannedCardIds = costCards,
        };
        ctx.Blackboard.RecordSkillAttempt("结姻", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseTaoyuan(PlayPhaseContext ctx)
    {
        var option = ctx.CardOptions().FirstOrDefault(o => IsCardEffect(ctx, o, "taoyuan", "桃园结义"));
        if (option is null)
        {
            return false;
        }

        var view = ctx.Blackboard.View;
        if (view is null)
        {
            return ctx.ChooseOption(option);
        }

        var netBenefit = 0;
        foreach (var player in view.Players.Where(p => p.Alive && p.Hp < p.MaxHp))
        {
            var weight = player.Hp <= 1 ? 3 : 2;
            if (ctx.Blackboard.IsAlly(player.Id))
            {
                netBenefit += weight;
            }
            else
            {
                netBenefit -= weight;
            }
        }

        return netBenefit > 0 && ctx.ChooseOption(option);
    }

    private static bool TryUseRendeForHeal(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("仁德");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        if (self.Hp >= self.MaxHp || view.Hand.Count < 2 || ctx.Blackboard.GetSkillAttempts("仁德") >= 1)
        {
            return false;
        }

        var bestAlly = view.Players
            .Where(p => p.Alive && p.Id != self.Id && ctx.Blackboard.IsAlly(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateAllySupportPriority(p.Id, forHeal: false))
            .FirstOrDefault();
        if (bestAlly is null)
        {
            return false;
        }

        var cards = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId)).Take(2).ToArray();
        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "仁德",
            PrimaryTargetId = bestAlly.Id,
            PlannedCardIds = cards,
        };
        ctx.Blackboard.RecordSkillAttempt("仁德", blockForRestOfTurn: false);
        return ctx.ChooseOption(option);
    }

    // ---------------------------------------------------------------------
    // 分支 3：高收益过牌、换牌与增益技能
    // ---------------------------------------------------------------------

    private static bool TryUseWuzhong(PlayPhaseContext ctx)
    {
        var option = ctx.CardOptions().FirstOrDefault(o => IsCardEffect(ctx, o, "wuzhong", "无中生有"));
        return option is not null && ctx.ChooseOption(option);
    }

    private static bool TryUseZhiheng(PlayPhaseContext ctx)
    {
        var skillId = "制衡";
        var option = ctx.FindSkillOption("制衡");
        if (option is null)
        {
            option = ctx.FindSkillOption("极略·制衡");
            skillId = "极略·制衡";
        }

        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        var toReplace = new List<int>();
        foreach (var card in view.Hand)
        {
            var value = ctx.Blackboard.EvaluateCardValue(card, forKeep: true);
            // 保留桃、无中、无懈、乐不思蜀、顺手牵羊等高价值核心牌，其余低价值牌全部制衡换牌
            if (value < 68)
            {
                toReplace.Add(card.CardId);
            }
        }

        // 已装备中如果有较弱武器或不需要的装备（如藤甲且血危）也可考虑换，但默认保住强力装备
        foreach (var eq in self.Equipment)
        {
            if (eq.DefinitionId is "fangtian" or "cixiong" && view.Hand.Count >= 3)
            {
                toReplace.Add(eq.CardId);
            }
        }

        // 如果全手牌都很优质但手牌较多，且手里没有杀或桃，也可至少换掉价值最低的一张搏上限（仅免费制衡）
        if (skillId == "制衡" && toReplace.Count == 0 && view.Hand.Count >= 3)
        {
            var lowest = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId)).First();
            if (ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(lowest), forKeep: true) <= 78)
            {
                toReplace.Add(lowest);
            }
        }

        var minNeeded = skillId == "极略·制衡" ? 2 : 1;
        if (toReplace.Count < minNeeded)
        {
            ctx.Blackboard.RecordSkillAttempt(skillId, blockForRestOfTurn: true);
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = skillId,
            PlannedCardIds = toReplace,
        };
        ctx.Blackboard.RecordSkillAttempt(skillId, blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseKurou(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("苦肉");
        var self = ctx.Blackboard.Self;
        var view = ctx.Blackboard.View;
        if (option is null || self is null || view is null)
        {
            return false;
        }

        // 防自杀与防死循环硬约束
        var attempts = ctx.Blackboard.GetSkillAttempts("苦肉");
        if (attempts >= 3)
        {
            ctx.Blackboard.RecordSkillAttempt("苦肉", blockForRestOfTurn: true);
            return false;
        }

        var hasPeach = view.Hand.Any(c => c.DefinitionId == "tao");
        var hasZhuge = self.Equipment.Any(e => e.DefinitionId == "zhuge");

        var safeToKurou = self.Hp >= 3 ||
                          (self.Hp == 2 && (hasPeach || (hasZhuge && view.Hand.Count <= 3)));
        if (!safeToKurou)
        {
            return false;
        }

        ctx.Blackboard.RecordSkillAttempt("苦肉", blockForRestOfTurn: false);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseZhijian(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("直谏");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        // 优先把手中重复装备或低需装备送给空槽位友方并摸1张牌
        foreach (var card in view.Hand)
        {
            if (!CardCatalog.TryGet(card.DefinitionId, out var def) ||
                def is not { Category: CardCategory.Equipment, EquipSlot: { } slot })
            {
                continue;
            }

            // 如果自己该槽位空且装备很强，优先自己装，不送人（除非手里已有同类装备）
            if (!ctx.Blackboard.SelfHasAnyEquipSlot(slot) && ctx.Blackboard.GetEquipPower(card.DefinitionId) >= 75)
            {
                continue;
            }

            var ally = view.Players
                .Where(p => p.Alive && p.Id != self.Id && ctx.Blackboard.IsAlly(p.Id) &&
                            ctx.Blackboard.GetEquippedCard(p, slot) is null)
                .OrderByDescending(p => ctx.Blackboard.EvaluateAllySupportPriority(p.Id, forHeal: false))
                .FirstOrDefault();
            if (ally is null)
            {
                continue;
            }

            ctx.Blackboard.PendingPlan = new PendingSkillPlan
            {
                SkillId = "直谏",
                PrimaryTargetId = ally.Id,
                PlannedCardIds = [card.CardId],
            };
            ctx.Blackboard.RecordSkillAttempt("直谏", blockForRestOfTurn: ctx.Blackboard.GetSkillAttempts("直谏") >= 2);
            return ctx.ChooseOption(option);
        }

        return false;
    }

    private static bool TryUseWugu(PlayPhaseContext ctx)
    {
        var option = ctx.CardOptions().FirstOrDefault(o => IsCardEffect(ctx, o, "wugu", "五谷丰登"));
        if (option is null)
        {
            return false;
        }

        var view = ctx.Blackboard.View;
        if (view is null)
        {
            return ctx.ChooseOption(option);
        }

        // 自己先选占先手优势；仅在敌方人数远大于友方且自己手牌充裕时略谨慎
        var allies = view.Players.Count(p => p.Alive && ctx.Blackboard.IsAlly(p.Id));
        var enemies = view.Players.Count(p => p.Alive && ctx.Blackboard.IsEnemy(p.Id));
        if (allies + 1 >= enemies || view.Hand.Count <= 2)
        {
            return ctx.ChooseOption(option);
        }

        return false;
    }

    private static bool TryUseHuangtian(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("黄天");
        var view = ctx.Blackboard.View;
        if (option is null || view is null)
        {
            return false;
        }

        var lord = view.Players.FirstOrDefault(p => p.Alive && p.IsLord);
        if (lord is null || !ctx.Blackboard.IsAlly(lord.Id))
        {
            ctx.Blackboard.RecordSkillAttempt("黄天", blockForRestOfTurn: true);
            return false;
        }

        // 优先给闪电；闪至少有2张或自身满血时给主公张角
        var shandian = view.Hand.FirstOrDefault(c => c.DefinitionId == "shandian");
        var shanCards = view.Hand.Where(c => c.DefinitionId == "shan").ToList();
        int? chosenId = shandian?.CardId;
        if (chosenId is null && (shanCards.Count >= 2 || (shanCards.Count == 1 && (ctx.Blackboard.Self?.Hp ?? 0) >= 3)))
        {
            chosenId = shanCards[0].CardId;
        }

        if (chosenId is null)
        {
            ctx.Blackboard.RecordSkillAttempt("黄天", blockForRestOfTurn: true);
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "黄天",
            PrimaryTargetId = lord.Id,
            PlannedCardIds = [chosenId.Value],
        };
        ctx.Blackboard.RecordSkillAttempt("黄天", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseGongxin(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("攻心");
        var view = ctx.Blackboard.View;
        if (option is null || view is null)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => p.HandCount > 0 && ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id) + p.HandCount * 10)
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "攻心",
            PrimaryTargetId = enemy.Id,
        };
        ctx.Blackboard.RecordSkillAttempt("攻心", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseTianyi(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("天义");
        var view = ctx.Blackboard.View;
        if (option is null || view is null || view.Hand.Count < 2)
        {
            return false;
        }

        // 只有手里有较大点数牌（>=9）且手里有杀时拼点才划算
        var highCard = view.Hand.OrderByDescending(c => c.Rank).FirstOrDefault();
        var hasSlash = view.Hand.Any(c => BotBlackboard.IsSlashId(c.DefinitionId));
        if (highCard is null || highCard.Rank < 9 || !hasSlash)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => p.HandCount > 0 && ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "天义",
            PrimaryTargetId = enemy.Id,
            PlannedCardIds = [highCard.CardId],
        };
        ctx.Blackboard.RecordSkillAttempt("天义", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseQuhu(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("驱虎");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null || view.Hand.Count == 0)
        {
            return false;
        }

        var highCard = view.Hand.OrderByDescending(c => c.Rank).FirstOrDefault();
        if (highCard is null || highCard.Rank < 10)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => p.HandCount > 0 && p.Hp > self.Hp && ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "驱虎",
            PrimaryTargetId = enemy.Id,
            PlannedCardIds = [highCard.CardId],
        };
        ctx.Blackboard.RecordSkillAttempt("驱虎", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseDimeng(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("缔盟");
        var view = ctx.Blackboard.View;
        if (option is null || view is null)
        {
            return false;
        }

        var allies = ctx.Blackboard.AliveOthers().Where(p => ctx.Blackboard.IsAlly(p.Id)).ToList();
        var enemies = ctx.Blackboard.AliveOthers().Where(p => ctx.Blackboard.IsEnemy(p.Id)).ToList();
        if (allies.Count == 0 || enemies.Count == 0)
        {
            return false;
        }

        // 寻找手牌最少的友方与手牌最多的敌方交换，且弃牌代价可接受
        var bestPair = (
            from ally in allies
            from enemy in enemies
            let diff = enemy.HandCount - ally.HandCount
            where diff >= 2 && diff <= view.Hand.Count
            orderby diff descending
            select (ally, enemy, diff)).FirstOrDefault();

        if (bestPair.ally is null)
        {
            return false;
        }

        var discardCards = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId))
            .Take(bestPair.diff)
            .ToArray();

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "缔盟",
            PrimaryTargetId = bestPair.ally.Id,
            SecondaryTargetId = bestPair.enemy.Id,
            PlannedCardIds = discardCards,
        };
        ctx.Blackboard.RecordSkillAttempt("缔盟", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    // ---------------------------------------------------------------------
    // 分支 4：关键装备（先装武器/进攻马扩大攻击范围）
    // ---------------------------------------------------------------------

    private static bool TryEquipOffensiveOrUpgrade(PlayPhaseContext ctx)
    {
        return TryEquipMatching(ctx, slot => slot is EquipSlot.Weapon or EquipSlot.OffensiveHorse);
    }

    private static bool TryEquipDefensiveOrAnyUpgrade(PlayPhaseContext ctx)
    {
        return TryEquipMatching(ctx, _ => true);
    }

    private static bool TryEquipMatching(PlayPhaseContext ctx, Func<EquipSlot, bool> slotFilter)
    {
        var self = ctx.Blackboard.Self;
        PlayOption? bestOption = null;
        var bestGain = 0;

        foreach (var option in ctx.CardOptions())
        {
            if (option.CardId is not { } cardId)
            {
                continue;
            }

            var card = ctx.Blackboard.GetKnownCard(cardId);
            if (card is null || !CardCatalog.TryGet(card.DefinitionId, out var def) ||
                def is not { Category: CardCategory.Equipment, EquipSlot: { } slot } ||
                !slotFilter(slot))
            {
                continue;
            }

            var newPower = ctx.Blackboard.GetEquipPower(card.DefinitionId);
            var existing = self is not null ? ctx.Blackboard.GetEquippedCard(self, slot) : null;
            var existingPower = existing is not null ? ctx.Blackboard.GetEquipPower(existing.DefinitionId) : 0;

            // 已有装备时必须明显升级才顶替，防止弱武器覆盖连弩等好装备
            var gain = existing is null ? newPower : (newPower - existingPower - 10);
            if (gain > bestGain)
            {
                bestGain = gain;
                bestOption = option;
            }
        }

        return bestOption is not null && ctx.ChooseOption(bestOption);
    }

    // ---------------------------------------------------------------------
    // 分支 5：控制、拆迁与削弱
    // ---------------------------------------------------------------------

    private static bool TryUseShunshouOrGuohe(PlayPhaseContext ctx)
    {
        var bestScore = 0;
        PlayOption? bestOption = null;

        foreach (var option in ctx.CardOptions())
        {
            var isShun = IsCardEffect(ctx, option, "shunshou", "顺手牵羊");
            var isChai = IsCardEffect(ctx, option, "guohe", "过河拆桥");
            if ((!isShun && !isChai) || option.TargetIds.Count != 1)
            {
                continue;
            }

            var targetId = option.TargetIds[0];
            var target = ctx.Blackboard.GetPlayer(targetId);
            if (target is null)
            {
                continue;
            }

            int score;
            if (ctx.Blackboard.IsAlly(targetId))
            {
                // 只在队友判定区有乐不思蜀/兵粮寸断时帮队友拆/顺解控
                var hasBadJudge = target.JudgmentArea.Any(j => j.DefinitionId is "lebu" or "bingliang");
                if (!hasBadJudge)
                {
                    continue;
                }

                score = 135 + (isShun ? 20 : 0);
            }
            else
            {
                // 避免拆掉只剩判定区乐/兵的敌人（帮敌人解控）
                var hasNonJudgeCards = target.HandCount > 0 || target.Equipment.Count > 0;
                if (!hasNonJudgeCards)
                {
                    continue;
                }

                score = ctx.Blackboard.EvaluateEnemyPriority(targetId) + (isShun ? 35 : 10);
                if (target.Equipment.Count > 0)
                {
                    score += 25;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption is not null && ctx.ChooseOption(bestOption);
    }

    private static bool TryUseJixi(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("急袭");
        if (option is null || ctx.Blackboard.GetSkillAttempts("急袭") >= 3)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => ctx.Blackboard.IsEnemy(p.Id) && (p.HandCount > 0 || p.Equipment.Count > 0))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "急袭",
            PrimaryTargetId = enemy.Id,
        };
        ctx.Blackboard.RecordSkillAttempt("急袭", blockForRestOfTurn: false);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseLebuOrBingliang(PlayPhaseContext ctx)
    {
        PlayOption? bestOption = null;
        var bestScore = 0;

        foreach (var option in ctx.CardOptions())
        {
            var isLebu = IsCardEffect(ctx, option, "lebu", "乐不思蜀");
            var isBing = IsCardEffect(ctx, option, "bingliang", "兵粮寸断");
            if ((!isLebu && !isBing) || option.TargetIds.Count != 1)
            {
                continue;
            }

            var targetId = option.TargetIds[0];
            if (!ctx.Blackboard.IsEnemy(targetId))
            {
                continue;
            }

            var target = ctx.Blackboard.GetPlayer(targetId);
            if (target is null)
            {
                continue;
            }

            var score = ctx.Blackboard.EvaluateEnemyPriority(targetId) + (isLebu ? 45 : 25);
            if (isLebu && target.HandCount >= 3)
            {
                score += 25;
            }

            if (isBing && target.HandCount <= 2)
            {
                score += 20;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption is not null && ctx.ChooseOption(bestOption);
    }

    private static bool TryUseLijian(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("离间");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        var enemyMales = ctx.Blackboard.AliveOthers()
            .Where(p => !GeneralCatalog.IsFemale(p.GeneralId) && ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .ToList();
        if (enemyMales.Count < 2)
        {
            return false;
        }

        var costCandidates = view.Hand.Select(c => c.CardId).ToList();
        if (costCandidates.Count == 0)
        {
            return false;
        }

        var costCardId = ctx.Blackboard.OrderByLowestKeepValue(costCandidates)[0];
        if (ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(costCardId), forKeep: true) > 78)
        {
            return false;
        }

        // 让敌方手牌较少/威胁高者互殴，主目标优先挑残血敌男
        var targetMale = enemyMales[0];
        var userMale = enemyMales[1];

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "离间",
            PrimaryTargetId = userMale.Id,
            SecondaryTargetId = targetMale.Id,
            PlannedCardIds = [costCardId],
        };
        ctx.Blackboard.RecordSkillAttempt("离间", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseFanjian(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("反间");
        var view = ctx.Blackboard.View;
        if (option is null || view is null || view.Hand.Count == 0)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        var costCardId = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId))[0];
        if (ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(costCardId), forKeep: true) > 72)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "反间",
            PrimaryTargetId = enemy.Id,
            PlannedCardIds = [costCardId],
        };
        ctx.Blackboard.RecordSkillAttempt("反间", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseTiaoxin(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("挑衅");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        // 自己有闪或血量健康时挑衅敌人更安全
        var hasShan = view.Hand.Any(c => c.DefinitionId == "shan");
        if (!hasShan && self.Hp <= 2)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => ctx.Blackboard.IsEnemy(p.Id) && (p.HandCount > 0 || p.Equipment.Count > 0))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "挑衅",
            PrimaryTargetId = enemy.Id,
        };
        ctx.Blackboard.RecordSkillAttempt("挑衅", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseTiesuoLink(PlayPhaseContext ctx)
    {
        PlayOption? bestOption = null;
        var bestScore = 0;

        foreach (var option in ctx.CardOptions())
        {
            if (!IsCardEffect(ctx, option, "tiesuo", "铁索连环") || option.TargetIds.Count == 0)
            {
                continue;
            }

            var score = 0;
            var allValid = true;
            foreach (var targetId in option.TargetIds)
            {
                var target = ctx.Blackboard.GetPlayer(targetId);
                if (target is null)
                {
                    allValid = false;
                    break;
                }

                // 敌人未横置 -> 连上得分；友方已横置 -> 解开得分
                if (ctx.Blackboard.IsEnemy(targetId) && !target.IsChained)
                {
                    score += 45;
                }
                else if (ctx.Blackboard.IsAlly(targetId) && target.IsChained)
                {
                    score += 55;
                }
                else
                {
                    score -= 60;
                }
            }

            if (allValid && score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption is not null && bestScore >= 70 && ctx.ChooseOption(bestOption);
    }

    private static bool TryUseJiedao(PlayPhaseContext ctx)
    {
        PlayOption? bestOption = null;
        var bestScore = 0;

        foreach (var option in ctx.CardOptions())
        {
            if (!IsCardEffect(ctx, option, "jiedao", "借刀杀人") || option.TargetIds.Count < 2)
            {
                continue;
            }

            var holderId = option.TargetIds[0];
            var victimId = option.TargetIds[1];
            if (!ctx.Blackboard.IsEnemy(holderId) || !ctx.Blackboard.IsEnemy(victimId))
            {
                continue;
            }

            var score = ctx.Blackboard.EvaluateEnemyPriority(holderId) + ctx.Blackboard.EvaluateEnemyPriority(victimId);
            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption is not null && ctx.ChooseOption(bestOption);
    }

    // ---------------------------------------------------------------------
    // 分支 6：爆发与输出
    // ---------------------------------------------------------------------

    private static bool TryUseWuqian(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("无前");
        if (option is null)
        {
            return false;
        }

        // 只有在手里能出杀/决斗打敌人时才开无前
        var slashTarget = FindBestSlashOption(ctx);
        if (slashTarget is null || slashTarget.TargetIds.Count == 0)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "无前",
            PrimaryTargetId = slashTarget.TargetIds[0],
        };
        ctx.Blackboard.RecordSkillAttempt("无前", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseShenfen(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("神愤");
        if (option is null || EvaluateGlobalDamageBenefit(ctx) <= 0)
        {
            return false;
        }

        ctx.Blackboard.RecordSkillAttempt("神愤", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseYeyan(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("业炎");
        if (option is null)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "业炎",
            PrimaryTargetId = enemy.Id,
            PlannedOptionId = "small",
        };
        ctx.Blackboard.RecordSkillAttempt("业炎", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseLuanwu(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("乱武");
        if (option is null)
        {
            return false;
        }

        if (EvaluateGlobalDamageBenefit(ctx) < 2)
        {
            return false;
        }

        ctx.Blackboard.RecordSkillAttempt("乱武", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseAoeTrick(PlayPhaseContext ctx) =>
        TryUseAoeTrickWithMinBenefit(ctx, minBenefit: 1, avoidHurtingCriticalAlly: false);

    public static bool TryUseAoeTrickWithMinBenefit(
        PlayPhaseContext ctx,
        int minBenefit,
        bool avoidHurtingCriticalAlly)
    {
        var aoe = ctx.CardOptions().FirstOrDefault(o =>
            IsCardEffect(ctx, o, "nanman", "南蛮入侵") ||
            IsCardEffect(ctx, o, "wanjian", "万箭齐发"));
        if (aoe is null)
        {
            return false;
        }

        if (avoidHurtingCriticalAlly &&
            ctx.Blackboard.AliveOthers().Any(p => p.Hp <= 1 && ctx.Blackboard.IsAlly(p.Id)))
        {
            return false;
        }

        return EvaluateGlobalDamageBenefit(ctx) >= minBenefit && ctx.ChooseOption(aoe);
    }

    private static int EvaluateGlobalDamageBenefit(PlayPhaseContext ctx)
    {
        var view = ctx.Blackboard.View;
        if (view is null)
        {
            return 1;
        }

        var score = 0;
        foreach (var player in ctx.Blackboard.AliveOthers())
        {
            var weight = player.Hp <= 1 ? 3 : 1;
            if (ctx.Blackboard.IsEnemy(player.Id))
            {
                score += weight;
            }
            else if (ctx.Blackboard.IsAlly(player.Id))
            {
                score -= player.Hp <= 1 ? 5 : 2;
            }
        }

        return score;
    }

    private static bool TryUseDuel(PlayPhaseContext ctx)
    {
        var self = ctx.Blackboard.Self;
        var mySlashCount = ctx.Blackboard.CountHandCards(c => BotBlackboard.IsSlashId(c.DefinitionId));
        PlayOption? bestOption = null;
        var bestScore = 0;

        foreach (var option in ctx.CardOptions())
        {
            if (!IsCardEffect(ctx, option, "juedou", "决斗") || option.TargetIds.Count != 1)
            {
                continue;
            }

            var targetId = option.TargetIds[0];
            if (!ctx.Blackboard.IsEnemy(targetId))
            {
                continue;
            }

            var target = ctx.Blackboard.GetPlayer(targetId);
            if (target is null)
            {
                continue;
            }

            // 自身濒危且没杀时不要跟满手牌敌人决斗送死
            if (self is not null && self.Hp <= 1 && mySlashCount == 0 && target.HandCount >= 2)
            {
                continue;
            }

            var score = ctx.Blackboard.EvaluateEnemyPriority(targetId) + mySlashCount * 20 - target.HandCount * 10;
            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption is not null && ctx.ChooseOption(bestOption);
    }

    private static bool TryUseHuogong(PlayPhaseContext ctx)
    {
        var view = ctx.Blackboard.View;
        if (view is null || view.Hand.Count < 2)
        {
            return false;
        }

        PlayOption? bestOption = null;
        var bestScore = 0;

        foreach (var option in ctx.CardOptions())
        {
            if (!IsCardEffect(ctx, option, "huogong", "火攻") || option.TargetIds.Count != 1)
            {
                continue;
            }

            var targetId = option.TargetIds[0];
            if (!ctx.Blackboard.IsEnemy(targetId))
            {
                continue;
            }

            var target = ctx.Blackboard.GetPlayer(targetId);
            if (target is null || target.HandCount == 0)
            {
                continue;
            }

            var score = ctx.Blackboard.EvaluateEnemyPriority(targetId);
            if (target.Equipment.Any(e => e.DefinitionId == "tengjia"))
            {
                score += 65;
            }

            if (target.IsChained)
            {
                score += 30;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption is not null && ctx.ChooseOption(bestOption);
    }

    private static bool TryUseQiangxi(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("强袭");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null)
        {
            return false;
        }

        // 查找手牌中的武器牌，优先弃手牌武器而不自损体力
        var handWeapon = view.Hand.FirstOrDefault(c =>
            CardCatalog.TryGet(c.DefinitionId, out var def) &&
            def is { Category: CardCategory.Equipment, EquipSlot: EquipSlot.Weapon });
        if (handWeapon is not null)
        {
            ctx.Blackboard.PendingPlan = new PendingSkillPlan
            {
                SkillId = "强袭",
                PrimaryTargetId = enemy.Id,
                PlannedOptionId = "weapon",
                PlannedCardIds = [handWeapon.CardId],
            };
            ctx.Blackboard.RecordSkillAttempt("强袭", blockForRestOfTurn: true);
            return ctx.ChooseOption(option);
        }

        // 无手牌武器时，仅在血量安全（Hp>=3）或敌方1血可收割且自己Hp>=2时自损发动
        if (self.Hp >= 3 || (self.Hp >= 2 && enemy.Hp <= 1))
        {
            ctx.Blackboard.PendingPlan = new PendingSkillPlan
            {
                SkillId = "强袭",
                PrimaryTargetId = enemy.Id,
                PlannedOptionId = "losehp",
            };
            ctx.Blackboard.RecordSkillAttempt("强袭", blockForRestOfTurn: true);
            return ctx.ChooseOption(option);
        }

        return false;
    }

    private static bool TryUseJiuBeforeSlash(PlayPhaseContext ctx)
    {
        var jiu = ctx.CardOptions().FirstOrDefault(o => IsCardEffect(ctx, o, "jiu", "酒"));
        if (jiu is null)
        {
            return false;
        }

        // 只有当前确实有合法杀目标时才喝酒爆发，绝不空喝酒
        var bestSlash = FindBestSlashOption(ctx);
        return bestSlash is not null && ctx.ChooseOption(jiu);
    }

    private static bool TryUseBestSlash(PlayPhaseContext ctx)
    {
        var bestSlash = FindBestSlashOption(ctx);
        return bestSlash is not null && ctx.ChooseOption(bestSlash);
    }

    private static PlayOption? FindBestSlashOption(PlayPhaseContext ctx)
    {
        PlayOption? bestOption = null;
        var bestScore = 0;
        var self = ctx.Blackboard.Self;
        var hasQinggang = self?.Equipment.Any(e => e.DefinitionId == "qinggang") ?? false;

        foreach (var option in ctx.CardOptions())
        {
            if (!IsSlashOption(ctx, option) || option.TargetIds.Count == 0)
            {
                continue;
            }

            var targetId = option.TargetIds[0];
            if (!ctx.Blackboard.IsEnemy(targetId))
            {
                continue;
            }

            var target = ctx.Blackboard.GetPlayer(targetId);
            if (target is null)
            {
                continue;
            }

            var score = ctx.Blackboard.EvaluateEnemyPriority(targetId);
            var card = option.CardId is { } cid ? ctx.Blackboard.GetKnownCard(cid) : null;
            var isFire = option.Variant == "fire" ||
                         option.CardName == "火杀" ||
                         card?.DefinitionId == "huosha";
            var isThunder = option.CardName == "雷杀" || card?.DefinitionId == "leisha";
            var isNormalSlash = !isFire && !isThunder;

            if (!hasQinggang)
            {
                var armor = ctx.Blackboard.GetEquippedCard(target, EquipSlot.Armor);
                if (armor?.DefinitionId == "tengjia")
                {
                    if (isFire)
                    {
                        score += 80;
                    }
                    else if (isNormalSlash)
                    {
                        // 普通杀打藤甲无效
                        score -= 400;
                    }
                }
                else if (armor?.DefinitionId == "renwang" && card is not null && BotBlackboard.IsBlackSuit(card.Suit))
                {
                    // 黑杀打仁王盾无效
                    score -= 400;
                }
            }

            if (target.IsChained && (isFire || isThunder))
            {
                score += 35;
            }

            // 丈八蛇矛消耗两张手牌，检查代价是否值得
            if (option.ExtraCardIds.Count > 0)
            {
                var usedIds = option.ExtraCardIds.ToList();
                if (option.CardId is { } mainId && !usedIds.Contains(mainId))
                {
                    usedIds.Add(mainId);
                }

                var cost = usedIds.Sum(id => ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(id), forKeep: true));
                if (cost > 135 && target.Hp > 1)
                {
                    continue;
                }

                score -= cost / 3;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestOption = option;
            }
        }

        return bestOption;
    }

    private static bool TryUseJijiang(PlayPhaseContext ctx)
    {
        var option = ctx.Request.Options
            .Where(o => o.Kind == PlayOptionKind.UseSkill &&
                        string.Equals(o.SkillId, "激将", StringComparison.Ordinal) &&
                        !ctx.Blackboard.IsSkillBlocked("激将") &&
                        o.TargetIds.Count > 0 &&
                        ctx.Blackboard.IsEnemy(o.TargetIds[0]))
            .OrderByDescending(o => ctx.Blackboard.EvaluateEnemyPriority(o.TargetIds[0]))
            .FirstOrDefault();
        if (option is null)
        {
            return false;
        }

        ctx.Blackboard.RecordSkillAttempt("激将", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseShensu(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("神速");
        var self = ctx.Blackboard.Self;
        if (option is null || self is null || self.Equipment.Count == 0)
        {
            return false;
        }

        var enemy = ctx.Blackboard.AliveOthers()
            .Where(p => ctx.Blackboard.IsEnemy(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateEnemyPriority(p.Id))
            .FirstOrDefault();
        if (enemy is null || enemy.Hp > 2)
        {
            return false;
        }

        var cheapestEquip = ctx.Blackboard.OrderByLowestKeepValue(self.Equipment.Select(e => e.CardId)).First();
        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "神速",
            PrimaryTargetId = enemy.Id,
            PlannedCardIds = [cheapestEquip],
        };
        ctx.Blackboard.RecordSkillAttempt("神速", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    // ---------------------------------------------------------------------
    // 分支 7：收尾辅助与结束出牌
    // ---------------------------------------------------------------------

    private static bool TryRecastTiesuo(PlayPhaseContext ctx)
    {
        var recast = ctx.CardOptions().FirstOrDefault(o =>
            IsCardEffect(ctx, o, "tiesuo", "铁索连环") && o.TargetIds.Count == 0);
        return recast is not null && ctx.ChooseOption(recast);
    }

    private static bool TryUseRendeForExcessCards(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("仁德");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null)
        {
            return false;
        }

        var excess = view.Hand.Count - ctx.Blackboard.EstimateHandLimit();
        if (excess <= 0 || ctx.Blackboard.GetSkillAttempts("仁德") >= 2)
        {
            return false;
        }

        var bestAlly = view.Players
            .Where(p => p.Alive && p.Id != self.Id && ctx.Blackboard.IsAlly(p.Id))
            .OrderByDescending(p => ctx.Blackboard.EvaluateAllySupportPriority(p.Id, forHeal: false))
            .FirstOrDefault();
        if (bestAlly is null)
        {
            return false;
        }

        var giveCards = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId))
            .Take(excess)
            .ToArray();

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "仁德",
            PrimaryTargetId = bestAlly.Id,
            PlannedCardIds = giveCards,
        };
        ctx.Blackboard.RecordSkillAttempt("仁德", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool TryUseFangquan(PlayPhaseContext ctx)
    {
        var option = ctx.FindSkillOption("放权");
        var view = ctx.Blackboard.View;
        var self = ctx.Blackboard.Self;
        if (option is null || view is null || self is null || view.Hand.Count == 0)
        {
            return false;
        }

        var bestAlly = view.Players
            .Where(p => p.Alive && p.Id != self.Id && ctx.Blackboard.IsAlly(p.Id))
            .OrderByDescending(p => p.HandCount * 15 + p.Hp * 10 + (p.IsLord ? 25 : 0))
            .FirstOrDefault();
        if (bestAlly is null)
        {
            return false;
        }

        var discardId = ctx.Blackboard.OrderByLowestKeepValue(view.Hand.Select(c => c.CardId))[0];
        if (ctx.Blackboard.EvaluateCardValue(ctx.Blackboard.GetKnownCard(discardId), forKeep: true) > 78 &&
            view.Hand.Count <= ctx.Blackboard.EstimateHandLimit())
        {
            return false;
        }

        ctx.Blackboard.PendingPlan = new PendingSkillPlan
        {
            SkillId = "放权",
            PrimaryTargetId = bestAlly.Id,
            PlannedCardIds = [discardId],
        };
        ctx.Blackboard.RecordSkillAttempt("放权", blockForRestOfTurn: true);
        return ctx.ChooseOption(option);
    }

    private static bool EndPhase(PlayPhaseContext ctx)
    {
        var end = ctx.Request.Options.FirstOrDefault(o => o.Kind == PlayOptionKind.EndPhase)
            ?? ctx.Request.Options[^1];
        ctx.Decision = PlayerDecision.Option(end.Id);
        return true;
    }

    // ---------------------------------------------------------------------
    // 工具函数
    // ---------------------------------------------------------------------

    private static bool IsCardEffect(PlayPhaseContext ctx, PlayOption option, string definitionId, string cardName)
    {
        if (string.Equals(option.CardName, cardName, StringComparison.Ordinal))
        {
            return true;
        }

        if (option.CardId is { } cardId)
        {
            var known = ctx.Blackboard.GetKnownCard(cardId);
            if (known is not null && string.Equals(known.DefinitionId, definitionId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSlashOption(PlayPhaseContext ctx, PlayOption option)
    {
        if (option.CardName is "杀" or "火杀" or "雷杀")
        {
            return true;
        }

        if (option.CardId is { } cardId)
        {
            var known = ctx.Blackboard.GetKnownCard(cardId);
            if (known is not null && BotBlackboard.IsSlashId(known.DefinitionId))
            {
                return true;
            }
        }

        return false;
    }
}
