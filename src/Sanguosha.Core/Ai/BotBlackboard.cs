using Sanguosha.Core.Ai.Modes;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;
using Sanguosha.Core.Generals;
using Sanguosha.Core.Net;

namespace Sanguosha.Core.Ai;

/// <summary>多步主动技能的执行计划，缓存于黑板，避免子步骤之间“失忆”。</summary>
public sealed class PendingSkillPlan
{
    public required string SkillId { get; init; }
    public int? PrimaryTargetId { get; init; }
    public int? SecondaryTargetId { get; init; }
    public IReadOnlyList<int> PlannedCardIds { get; init; } = Array.Empty<int>();
    public string? PlannedOptionId { get; init; }
}

/// <summary>
/// 行为树 AI 黑板：封装按玩家过滤的只读局势视野（防作弊）、身份/敌我评估、
/// 卡牌保留与获取估值、多步技能计划缓存以及防死循环熔断计数。
/// </summary>
public sealed class BotBlackboard
{
    public const int MaxPlayPhaseActionsPerTurn = 24;

    private static readonly HashSet<string> MasochismSkills =
    [
        "奸雄", "遗计", "反馈", "刚烈", "节命", "放逐", "恩怨",
    ];

    private static readonly Dictionary<string, int> WeaponPower = new(StringComparer.Ordinal)
    {
        ["zhuge"] = 95,
        ["qinggang"] = 76,
        ["guanshi"] = 75,
        ["hanbing"] = 74,
        ["guding"] = 72,
        ["zhuque"] = 70,
        ["qilin"] = 68,
        ["zhangba"] = 66,
        ["qinglong"] = 64,
        ["cixiong"] = 60,
        ["fangtian"] = 58,
    };

    private static readonly Dictionary<string, int> ArmorPower = new(StringComparer.Ordinal)
    {
        ["bagua"] = 84,
        ["renwang"] = 80,
        ["baiyin"] = 76,
        ["tengjia"] = 64,
    };

    private IBotTacticalEvaluator _evaluator;
    private int _trackedTurnNumber = -1;
    private int _trackedCurrentPlayerId = -1;

    public BotBlackboard(IBotTacticalEvaluator? evaluator = null)
    {
        _evaluator = evaluator ?? JunzhengTacticalEvaluator.Instance;
    }

    public IBotTacticalEvaluator Evaluator => _evaluator;

    public void SetEvaluator(IBotTacticalEvaluator evaluator)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        _evaluator = evaluator;
    }

    public GameView? View { get; private set; }
    public PlayerView? Self { get; private set; }
    public int SelfPlayerId { get; private set; } = -1;

    public PendingSkillPlan? PendingPlan { get; set; }

    public int PlayActionsThisTurn { get; private set; }
    public HashSet<string> BlockedSkillsThisTurn { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> SkillAttemptsThisTurn { get; } = new(StringComparer.Ordinal);

    /// <summary>刷新当前回合视野并在切换回合时自动重置回合级防死循环计数。</summary>
    public void Refresh(int playerId, GameView? view)
    {
        SelfPlayerId = playerId;
        View = view;
        Self = view?.Players.FirstOrDefault(p => p.Id == playerId);

        if (view is null)
        {
            return;
        }

        if (view.TurnNumber != _trackedTurnNumber || view.CurrentPlayerId != _trackedCurrentPlayerId)
        {
            _trackedTurnNumber = view.TurnNumber;
            _trackedCurrentPlayerId = view.CurrentPlayerId;
            PlayActionsThisTurn = 0;
            BlockedSkillsThisTurn.Clear();
            SkillAttemptsThisTurn.Clear();
            PendingPlan = null;
        }
    }

    public void RecordPlayAction()
    {
        PlayActionsThisTurn++;
    }

    public int GetSkillAttempts(string skillId) =>
        SkillAttemptsThisTurn.TryGetValue(skillId, out var count) ? count : 0;

    public void RecordSkillAttempt(string skillId, bool blockForRestOfTurn = false)
    {
        SkillAttemptsThisTurn[skillId] = GetSkillAttempts(skillId) + 1;
        if (blockForRestOfTurn)
        {
            BlockedSkillsThisTurn.Add(skillId);
        }
    }

    public bool IsSkillBlocked(string skillId) => BlockedSkillsThisTurn.Contains(skillId);

    public PlayerView? GetPlayer(int playerId) =>
        View?.Players.FirstOrDefault(p => p.Id == playerId);

    public IEnumerable<PlayerView> AliveOthers() =>
        View?.Players.Where(p => p.Alive && p.Id != SelfPlayerId) ?? Enumerable.Empty<PlayerView>();

    public CardView? GetKnownCard(int cardId)
    {
        if (View is null)
        {
            return null;
        }

        return View.KnownCards.TryGetValue(cardId, out var card) ? card : null;
    }

    public bool SelfHasSkill(string skillName)
    {
        if (Self is null)
        {
            return false;
        }

        if (Self.Skills.Count > 0)
        {
            return Self.Skills.Contains(skillName);
        }

        return GeneralCatalog.TryGet(Self.GeneralId, out var general) &&
               general is not null &&
               general.Skills.Contains(skillName);
    }

    public bool SelfHasMasochismSkill()
    {
        if (Self is null)
        {
            return false;
        }

        if (Self.Skills.Count > 0)
        {
            return Self.Skills.Any(s => MasochismSkills.Contains(s));
        }

        return GeneralCatalog.TryGet(Self.GeneralId, out var general) &&
               general is not null &&
               general.Skills.Any(s => MasochismSkills.Contains(s));
    }

    public bool SelfHasAnyEquipSlot(EquipSlot slot)
    {
        if (Self is null)
        {
            return false;
        }

        var slotName = slot.ToString();
        return Self.Equipment.Any(eq => string.Equals(eq.Slot, slotName, StringComparison.Ordinal));
    }

    public CardView? GetEquippedCard(PlayerView player, EquipSlot slot)
    {
        var slotName = slot.ToString();
        return player.Equipment.FirstOrDefault(eq => string.Equals(eq.Slot, slotName, StringComparison.Ordinal));
    }

    public bool IsInOwnHand(int cardId) =>
        View?.Hand.Any(c => c.CardId == cardId) ?? false;

    public int CountHandCards(Func<CardView, bool> predicate) =>
        View?.Hand.Count(predicate) ?? 0;

    public int EstimateHandLimit()
    {
        if (Self is null || View is null)
        {
            return 2;
        }

        var limit = Math.Max(0, Self.Hp) + View.StarCards.Count;
        if (Self.IsLord && SelfHasSkill("血裔"))
        {
            limit += 2 * View.Players.Count(p => p.Alive && p.Id != Self.Id && p.Kingdom == (int)Kingdom.Qun);
        }

        if (SelfHasSkill("绝境"))
        {
            limit += 2;
        }

        return limit;
    }

    // ---------------------------------------------------------------------
    // 敌我、集火与援助评估（委托给当前模式专属的 IBotTacticalEvaluator）
    // ---------------------------------------------------------------------

    /// <summary>评估目标对自己的友方度：正值为友方，负值为敌方。</summary>
    public int EvaluateFriendScore(int targetId) =>
        _evaluator.EvaluateFriendScore(this, targetId);

    public bool IsAlly(int targetId) => EvaluateFriendScore(targetId) >= 30;

    public bool IsEnemy(int targetId) => EvaluateFriendScore(targetId) < 0;

    /// <summary>评估目标作为攻击/削弱对象的综合优先级（越高越值得优先集火）。</summary>
    public int EvaluateEnemyPriority(int targetId) =>
        _evaluator.EvaluateEnemyPriority(this, targetId);

    /// <summary>评估友方需要回复/援助的紧急度（越高越急需救治或补牌）。</summary>
    public int EvaluateAllySupportPriority(int targetId, bool forHeal) =>
        _evaluator.EvaluateAllySupportPriority(this, targetId, forHeal);

    /// <summary>各模式共用的基础敌方威胁分（残血收割、空城易命中、多手牌高威胁、连弩压制）。</summary>
    public static int ScoreEnemyBaseThreat(PlayerView target)
    {
        var score = 0;

        if (target.Hp <= 1)
        {
            score += 95;
        }
        else if (target.Hp == 2)
        {
            score += 50;
        }
        else
        {
            score += Math.Max(0, 25 - target.Hp * 4);
        }

        if (target.HandCount == 0)
        {
            score += 35;
        }
        else if (target.HandCount >= 5)
        {
            score += 20;
        }

        if (target.Equipment.Any(e => e.DefinitionId == "zhuge"))
        {
            score += 35;
        }

        return score;
    }

    /// <summary>各模式共用的基础友方援助分（掉血量、残血抢救、手牌匮乏补牌）。</summary>
    public static int ScoreAllyBaseSupport(PlayerView target, bool forHeal)
    {
        var score = 0;
        if (forHeal)
        {
            score += (target.MaxHp - target.Hp) * 35;
            if (target.Hp <= 1)
            {
                score += 80;
            }
            else if (target.Hp == 2)
            {
                score += 35;
            }
        }
        else
        {
            score += Math.Max(0, 4 - target.HandCount) * 18;
            if (target.Hp <= 2)
            {
                score += 20;
            }
        }

        return score;
    }

    // ---------------------------------------------------------------------
    // 卡牌估值（区分“保留价值”与“获取/拆迁价值”）
    // ---------------------------------------------------------------------

    /// <summary>
    /// 评估一张已知牌的价值。
    /// <paramref name="forKeep"/> 为 true 表示自己留在手中的保留价值；
    /// 为 false 表示从五谷/对手区抢夺或拆除的收益价值。
    /// </summary>
    public int EvaluateCardValue(CardView? card, bool forKeep)
    {
        if (card is null)
        {
            return 40;
        }

        var selfHp = Self?.Hp ?? 3;
        var selfMaxHp = Self?.MaxHp ?? 4;
        var isWounded = selfHp < selfMaxHp;
        var isLowHp = selfHp <= 2;

        var baseScore = card.DefinitionId switch
        {
            "tao" => isLowHp ? 115 : (isWounded ? 98 : 88),
            "wuxie" => 84,
            "wuzhong" => 90,
            "lebu" => 86,
            "shunshou" => 82,
            "guohe" => 76,
            "bingliang" => 74,
            "jiu" => isLowHp ? 88 : 66,
            "shan" => isLowHp ? 78 : 60,
            "huosha" => 58,
            "leisha" => 57,
            "sha" => 52,
            "juedou" => 65,
            "nanman" => 64,
            "wanjian" => 64,
            "huogong" => 60,
            "taoyuan" => isWounded ? 68 : 42,
            "wugu" => 55,
            "tiesuo" => 48,
            "jiedao" => 45,
            "shandian" => 26,
            _ => EvaluateEquipmentCardValue(card, forKeep),
        };

        if (forKeep)
        {
            // 重复装备在手中保留价值低（适合制衡换掉或弃牌）
            if (CardCatalog.TryGet(card.DefinitionId, out var def) &&
                def is { Category: CardCategory.Equipment, EquipSlot: { } slot } &&
                SelfHasAnyEquipSlot(slot))
            {
                var equipped = Self is not null ? GetEquippedCard(Self, slot) : null;
                if (equipped is not null && GetEquipPower(card.DefinitionId) <= GetEquipPower(equipped.DefinitionId))
                {
                    baseScore = Math.Min(baseScore, 24);
                }
            }

            // 闪过多时，多余的闪保留价值下降
            if (card.DefinitionId == "shan" && CountHandCards(c => c.DefinitionId == "shan") >= 3)
            {
                baseScore -= 18;
            }

            // 杀过多且没有连弩时，多余的普通杀保留价值下降
            if (card.DefinitionId == "sha" &&
                CountHandCards(c => IsSlashId(c.DefinitionId)) >= 3 &&
                !(Self?.Equipment.Any(e => e.DefinitionId == "zhuge") ?? false))
            {
                baseScore -= 16;
            }

            // 技能协同加分
            if (SelfHasSkill("鬼道") && IsBlackSuit(card.Suit))
            {
                baseScore += 10;
            }

            if (SelfHasSkill("雷击") && card.DefinitionId == "shan")
            {
                baseScore += 18;
            }

            if (SelfHasSkill("看破") && IsBlackSuit(card.Suit))
            {
                baseScore += 12;
            }

            if (SelfHasSkill("奇袭") && IsBlackSuit(card.Suit))
            {
                baseScore += 8;
            }
        }

        return baseScore;
    }

    public int GetEquipPower(string definitionId)
    {
        if (WeaponPower.TryGetValue(definitionId, out var weaponScore))
        {
            return weaponScore;
        }

        if (ArmorPower.TryGetValue(definitionId, out var armorScore))
        {
            return armorScore;
        }

        if (CardCatalog.TryGet(definitionId, out var def) && def is { Category: CardCategory.Equipment })
        {
            return def.EquipSlot switch
            {
                EquipSlot.DefensiveHorse => 78,
                EquipSlot.OffensiveHorse => 68,
                EquipSlot.Treasure => 76,
                _ => 55,
            };
        }

        return 0;
    }

    private int EvaluateEquipmentCardValue(CardView card, bool forKeep)
    {
        var power = GetEquipPower(card.DefinitionId);
        if (power == 0)
        {
            return 45;
        }

        // 作为手牌保留时略低于直接使用价值；作为拆迁目标价值很高
        return forKeep ? power - 6 : power + 8;
    }

    public static bool IsSlashId(string definitionId) =>
        definitionId is "sha" or "huosha" or "leisha";

    public static bool IsBlackSuit(int suit) =>
        suit == (int)Suit.Spade || suit == (int)Suit.Club;

    public static bool IsRedSuit(int suit) =>
        suit == (int)Suit.Heart || suit == (int)Suit.Diamond;

    public static Identity? ParseIdentity(string? identityText)
    {
        if (string.IsNullOrWhiteSpace(identityText))
        {
            return null;
        }

        return Enum.TryParse<Identity>(identityText, ignoreCase: true, out var parsed)
            ? parsed
            : null;
    }

    /// <summary>按保留价值从低到高排序候选牌（用于弃牌、制衡、代价弃牌等）。</summary>
    public List<int> OrderByLowestKeepValue(IEnumerable<int> candidateIds)
    {
        return candidateIds
            .OrderBy(id => EvaluateCardValue(GetKnownCard(id), forKeep: true))
            .ThenBy(id => IsInOwnHand(id) ? 0 : 1) // 优先不动已装上的好装备
            .ThenBy(id => id)
            .ToList();
    }

    /// <summary>按获取价值从高到低排序候选牌（用于五谷丰登等）。</summary>
    public List<int> OrderByHighestGainValue(IEnumerable<int> candidateIds)
    {
        return candidateIds
            .OrderByDescending(id => EvaluateCardValue(GetKnownCard(id), forKeep: false))
            .ThenBy(id => id)
            .ToList();
    }
}
