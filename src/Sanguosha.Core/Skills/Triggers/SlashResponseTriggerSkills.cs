using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>孙策·激昂：当你使用【决斗】或红色【杀】指定目标后，或成为【决斗】或红色【杀】的目标后，你可以摸一张牌。</summary>
public sealed class JiangSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.SlashTargetConfirmed,
        GameEventType.DuelTargetConfirmed,
    ];

    public override string Name => "激昂";
    public override int Priority => 20;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        var isSource = ReferenceEquals(gameEvent.Source, owner);
        var isTarget = ReferenceEquals(gameEvent.Target, owner) && !isSource;
        if (!isSource && !isTarget)
        {
            return false;
        }

        if (gameEvent.Type == GameEventType.DuelTargetConfirmed)
        {
            return true;
        }

        return gameEvent.CardId is { } cardId &&
               engine.State.Cards.TryGetValue(cardId, out var slashCard) &&
               slashCard.Color == CardColor.Red;
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var isSource = ReferenceEquals(gameEvent.Source, owner);
        var prompt = gameEvent.Type == GameEventType.DuelTargetConfirmed
            ? (isSource ? "激昂：你使用了【决斗】，是否摸一张牌？" : "激昂：你成为【决斗】的目标，是否摸一张牌？")
            : (isSource ? "激昂：你使用了红色【杀】，是否摸一张牌？" : "激昂：你成为红色【杀】的目标，是否摸一张牌？");

        var accepted = await engine.AskYesNoAsync(owner, prompt, cancellationToken);
        if (accepted)
        {
            await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1), cancellationToken);
        }
    }
}

/// <summary>刘禅·享乐：锁定技，当你成为【杀】的目标时，使用者须弃置一张基本牌，否则此【杀】对你无效。</summary>
public sealed class XiangleSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashTargetConfirmed];

    public override string Name => "享乐";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        gameEvent.Source is { Alive: true };

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var source = gameEvent.Source!;
        var basics = source.Hand
            .Where(cardId => CardCatalog.Get(engine.State.Card(cardId).DefinitionId).Category == CardCategory.Basic)
            .ToArray();
        var continued = false;
        if (basics.Length > 0)
        {
            var paid = await engine.AskChooseCardsAsync(
                new ChooseCardsRequest
                {
                    PlayerId = source.Id,
                    Prompt = $"享乐：是否弃置一张基本牌？否则此【杀】对 {owner.Name} 无效",
                    CandidateCardIds = basics,
                    MinCount = 1,
                    MaxCount = 1,
                    AllowCancel = true,
                },
                cancellationToken);
            if (paid.Count == 1)
            {
                await engine.ExecuteAsync(
                    MoveCardsAction.DiscardFromHand(source.Id, [paid[0]]),
                    cancellationToken);
                continued = true;
            }
        }

        if (!continued)
        {
            engine.State.Log.Add($"Player {owner.Id}'s [享乐] invalidates player {source.Id}'s 杀.");
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>大乔·流离：当你成为【杀】的目标时，可弃置一张牌将此【杀】转移给你攻击范围内的另一名角色。</summary>
public sealed class LiuliSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashTargetConfirmed];

    public override string Name => "流离";
    public override int Priority => 5;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        gameEvent.Source is not null &&
        gameEvent.CardDefinition is not null &&
        gameEvent.CardId.HasValue &&
        (owner.Hand.Count > 0 || owner.Equipment.Count > 0);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var source = gameEvent.Source!;
        var definition = gameEvent.CardDefinition!;
        var causingCardId = gameEvent.CardId!.Value;
        var damageAmount = gameEvent.Amount;

        var attackRange = DistanceCalculator.AttackRange(engine.State, owner.Id);
        var redirectTargets = engine.State.AlivePlayers
            .Where(candidate =>
                candidate.Id != owner.Id &&
                candidate.Id != source.Id &&
                !engine.IsKongchengProtected(candidate) &&
                DistanceCalculator.Distance(engine.State, owner.Id, candidate.Id) <= attackRange)
            .OrderBy(candidate => candidate.Seat)
            .ToArray();
        if (redirectTargets.Length == 0)
        {
            return;
        }

        var useLiuli = await engine.AskYesNoAsync(
            owner,
            $"流离：{source.Name} 对你使用了【{definition.Name}】，是否弃置一张牌将此【杀】转移给攻击范围内的另一名角色？",
            cancellationToken);
        if (!useLiuli)
        {
            return;
        }

        var costCandidates = owner.Hand.Concat(owner.Equipment.Values).ToArray();
        var selected = await engine.AskChooseCardsAsync(
            new ChooseCardsRequest
            {
                PlayerId = owner.Id,
                Prompt = "流离：请弃置一张牌（手牌或装备）作为代价",
                CandidateCardIds = costCandidates,
                MinCount = 1,
                MaxCount = 1,
                AllowCancel = true,
            },
            cancellationToken);
        if (selected.Count != 1)
        {
            return;
        }

        var targetChoice = await engine.AskChoiceAsync(
            owner,
            "流离：选择转移给攻击范围内的另一名角色（不能是【杀】的使用者）",
            redirectTargets.Select(candidate => new DecisionOption(
                $"target:{candidate.Id}",
                $"{candidate.Name}（体力 {candidate.Hp}/{candidate.MaxHp}）")).ToArray(),
            cancellationToken);
        if (targetChoice is null)
        {
            return;
        }

        var newTarget = engine.State.Player(int.Parse(targetChoice["target:".Length..]));
        var costCardId = selected[0];
        if (owner.Hand.Contains(costCardId))
        {
            await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(owner.Id, [costCardId]), cancellationToken);
        }
        else if (owner.Equipment.Values.Contains(costCardId))
        {
            await engine.ExecuteAsync(
                new MoveCardsAction(
                    [costCardId],
                    CardZone.Equipment,
                    CardZone.DiscardPile,
                    fromPlayerId: owner.Id,
                    reason: CardMoveReason.Discard),
                cancellationToken);
        }
        else
        {
            return;
        }

        engine.State.Log.Add(
            $"Player {owner.Id} uses [流离], discards card {costCardId}, " +
            $"and redirects [{definition.Name}] to player {newTarget.Id}.");
        await engine.ResolveSlashAsync(source, newTarget, definition, causingCardId, damageAmount, cancellationToken);
        gameEvent.Cancel = true;
    }
}

/// <summary>于禁·毅重：锁定技，若你的装备区没有防具牌，黑色【杀】对你无效。</summary>
public sealed class YizhongSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashTargetConfirmed];

    public override string Name => "毅重";
    public override int Priority => 0;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !owner.Equipment.ContainsKey(EquipSlot.Armor) &&
        gameEvent.CardId is { } cardId &&
        engine.State.Cards.TryGetValue(cardId, out var slashCard) &&
        slashCard.Color == CardColor.Black;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var cardName = gameEvent.CardDefinition?.Name ?? "杀";
        engine.State.Log.Add($"Player {owner.Id}'s [毅重] prevents the black [{cardName}].");
        gameEvent.Cancel = true;
        return Task.CompletedTask;
    }
}

/// <summary>马超·铁骑：当你使用【杀】指定目标后，可进行判定，若结果为红色，目标不能使用【闪】响应此【杀】。</summary>
public sealed class TiejiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashSpecified];

    public override string Name => "铁骑";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.Target is { Alive: true } &&
        !gameEvent.JinkProhibited;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var target = gameEvent.Target!;
        var useTieji = await engine.AskYesNoAsync(
            owner,
            $"铁骑：是否对 {target.Name} 进行判定？若为红色，{target.Name} 不能使用【闪】",
            cancellationToken);
        if (!useTieji)
        {
            return;
        }

        var judgment = await engine.ExecuteAsync(new JudgeAction(owner.Id, "铁骑"), cancellationToken);
        var effectiveSuit = engine.GetEffectiveSuit(owner, judgment.Suit);
        engine.DiscardJudgmentCardFromProcessing(owner, judgment.CardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [铁骑] judgment: {effectiveSuit} {judgment.Rank}.");
        if (effectiveSuit.Color() == CardColor.Red)
        {
            gameEvent.JinkProhibited = true;
        }
    }
}

/// <summary>黄忠·烈弓：当你使用【杀】指定目标后，若其手牌数 ≥ 你的体力值或 ≤ 你的攻击范围，可令其不能使用【闪】。</summary>
public sealed class LiegongSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashSpecified];

    public override string Name => "烈弓";
    public override int Priority => 5;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (!ReferenceEquals(gameEvent.Source, owner) ||
            gameEvent.Target is not { Alive: true } target ||
            gameEvent.JinkProhibited)
        {
            return false;
        }

        var attackRange = DistanceCalculator.AttackRange(engine.State, owner.Id);
        return target.Hand.Count >= owner.Hp || target.Hand.Count <= attackRange;
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var target = gameEvent.Target!;
        var accepted = await engine.AskYesNoAsync(
            owner,
            $"烈弓：是否令 {target.Name} 不能使用【闪】响应此【杀】？",
            cancellationToken);
        if (accepted)
        {
            gameEvent.JinkProhibited = true;
        }
    }
}

/// <summary>张角·雷击：当你使用或打出【闪】时，可令一名角色进行判定，若为黑桃，对其造成 2 点雷电伤害。</summary>
public sealed class LeijiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.JinkUsed];

    public override string Name => "雷击";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryLeijiAsync(owner, cancellationToken);
}

/// <summary>庞德·猛进：当你使用的【杀】被【闪】抵消时，你可以弃置目标角色的一张牌。</summary>
public sealed class MengjinSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashDodged];

    public override string Name => "猛进";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.Target is { Alive: true } target &&
        GameEngine.HasAnyZoneCards(target);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var target = gameEvent.Target!;
        var useMengjin = await engine.AskYesNoAsync(
            owner,
            $"猛进：是否弃置 {target.Name} 的一张牌？",
            cancellationToken);
        if (!useMengjin || !GameEngine.HasAnyZoneCards(target))
        {
            return;
        }

        var chosen = await engine.AskTargetCardAsync(owner, target, cancellationToken);
        var takenCardId = engine.TakeTargetCard(target, chosen);
        engine.State.DiscardPile.Add(takenCardId);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [猛进] and discards card {takenCardId} from player {target.Id}.");
    }
}

/// <summary>徐盛·破军：当你使用【杀】造成伤害后，可令目标摸 X 张牌（X 为其当前体力值，至多 5）并翻面。</summary>
public sealed class PojunSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashDamaged];

    public override string Name => "破军";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.Target is { Alive: true } &&
        engine.State.Winner == GameWinner.None;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var target = gameEvent.Target!;
        var drawCount = Math.Clamp(target.Hp, 1, 5);
        var use = await engine.AskYesNoAsync(
            owner,
            $"破军：是否令 {target.Name} 摸 {drawCount} 张牌并将其武将牌翻面？",
            cancellationToken);
        if (!use)
        {
            return;
        }

        await engine.ExecuteAsync(new DrawCardsAction(target.Id, drawCount), cancellationToken);
        await engine.ExecuteAsync(new TurnOverAction(target.Id), cancellationToken);
        engine.State.Log.Add(
            $"Player {owner.Id} uses [破军] on player {target.Id}: draws {drawCount} and flips general card.");
    }
}

/// <summary>蔡文姬·悲歌：当一名角色受到【杀】造成的伤害后，你可弃置一张牌令其判定并结算花色效果。</summary>
public sealed class BeigeSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashDamaged];

    public override string Name => "悲歌";
    public override int Priority => 5;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.Target is { Alive: true } &&
        gameEvent.Source is not null &&
        (owner.Hand.Count > 0 || owner.Equipment.Count > 0) &&
        engine.State.Winner == GameWinner.None;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryBeigeForOwnerAsync(owner, gameEvent.Target!, gameEvent.Source!, cancellationToken);
}

/// <summary>祝融·烈刃：当你使用【杀】造成伤害后，可与目标拼点；若你赢，你获得其一张牌。</summary>
public sealed class LierenSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.SlashDamaged];

    public override string Name => "烈刃";
    public override int Priority => 0;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.Target is { Alive: true } target &&
        owner.Hand.Count > 0 &&
        target.Hand.Count > 0 &&
        GameEngine.HasAnyZoneCards(target) &&
        engine.State.Winner == GameWinner.None;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryLierenAsync(owner, gameEvent.Target!, cancellationToken);
}

/// <summary>神吕布·无谋：锁定技，当你使用普通锦囊牌时，须弃置 1 枚“暴怒”标记或失去 1 点体力。</summary>
public sealed class WumouSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.TrickUsed];

    public override string Name => "无谋";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var choice = "hp";
        if (owner.RageMarks > 0)
        {
            var chosen = await engine.AskChoiceAsync(
                owner,
                "无谋：请选择发动代价（弃置 1 枚暴怒标记或失去 1 点体力）",
                [
                    new DecisionOption("mark", "弃置 1 枚暴怒标记"),
                    new DecisionOption("hp", "失去 1 点体力"),
                ],
                cancellationToken);
            if (chosen == "mark")
            {
                choice = "mark";
            }
        }

        if (choice == "mark")
        {
            await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Rage, -1), cancellationToken);
        }
        else
        {
            await engine.ExecuteAsync(new LoseHpAction(owner.Id, 1), cancellationToken);
        }

        engine.State.Log.Add($"Player {owner.Id} pays for [无谋] ({choice}).");
        if (!owner.Alive || engine.State.Winner != GameWinner.None)
        {
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>黄月英·集智：当你使用普通锦囊牌时，你可以摸一张牌。</summary>
public sealed class JizhiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.TrickUsed];

    public override string Name => "集智";
    public override int Priority => 0;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        engine.State.Winner == GameWinner.None;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var use = await engine.AskYesNoAsync(owner, "集智：是否摸一张牌？", cancellationToken);
        if (!use)
        {
            return;
        }

        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1), cancellationToken);
        engine.State.Log.Add($"Player {owner.Id} uses [集智] and draws 1 card.");
    }
}
