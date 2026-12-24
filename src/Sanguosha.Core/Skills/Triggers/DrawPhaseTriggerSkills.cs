using Sanguosha.Core.Actions;
using Sanguosha.Core.Decisions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>张郃·巧变：你可以弃置一张手牌跳过判定、摸牌、出牌或弃牌阶段，并触发对应效果。</summary>
public sealed class QiaobianSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.JudgmentPhaseStart,
        GameEventType.DrawPhase,
        GameEventType.PlayPhaseStart,
        GameEventType.DiscardPhaseStart,
    ];

    public override string Name => "巧变";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !gameEvent.Cancel &&
        owner.Hand.Count > 0 &&
        (gameEvent.Type != GameEventType.JudgmentPhaseStart || owner.JudgmentArea.Count > 0);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        switch (gameEvent.Type)
        {
            case GameEventType.JudgmentPhaseStart:
            {
                var accepted = await engine.AskYesNoAsync(
                    owner,
                    "巧变：是否弃置一张手牌并跳过判定阶段？",
                    cancellationToken);
                if (!accepted)
                {
                    return;
                }

                var selected = await engine.AskChooseCardsAsync(
                    new ChooseCardsRequest
                    {
                        PlayerId = owner.Id,
                        Prompt = "巧变：请弃置一张手牌作为代价",
                        CandidateCardIds = owner.Hand.ToArray(),
                        MinCount = 1,
                        MaxCount = 1,
                        AllowCancel = true,
                    },
                    cancellationToken);
                if (selected.Count == 1)
                {
                    await engine.ExecuteAsync(MoveCardsAction.DiscardFromHand(owner.Id, selected), cancellationToken);
                    engine.State.Log.Add($"Player {owner.Id} uses [巧变] to skip the judgment phase.");
                    gameEvent.Cancel = true;
                }

                break;
            }
            case GameEventType.DrawPhase:
                if (await engine.TryUseQiaobianDrawAsync(owner, cancellationToken))
                {
                    gameEvent.Cancel = true;
                }

                break;
            case GameEventType.PlayPhaseStart:
                if (await engine.TryUseQiaobianPlayAsync(owner, cancellationToken))
                {
                    gameEvent.Cancel = true;
                }

                break;
            case GameEventType.DiscardPhaseStart:
                if (await engine.TryUseQiaobianDiscardAsync(owner, cancellationToken))
                {
                    gameEvent.Cancel = true;
                }

                break;
        }
    }
}

/// <summary>孟获·再起：摸牌阶段若你已受伤，可改为亮出牌堆顶 X 张牌，红桃各回复 1 点体力。</summary>
public sealed class ZaiqiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase];

    public override string Name => "再起";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && !gameEvent.Cancel && owner.Hp < owner.MaxHp;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (await engine.TryUseZaiqiAsync(owner, cancellationToken))
        {
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>神吕蒙·涉猎：摸牌阶段可改为亮出牌堆顶 5 张牌，获得其中每种花色的牌各一张。</summary>
public sealed class ShelieSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase];

    public override string Name => "涉猎";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && !gameEvent.Cancel;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (await engine.TryUseSheLieAsync(owner, cancellationToken))
        {
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>张辽·突袭：摸牌阶段可改为随机获得至多两名其他角色各一张手牌。</summary>
public sealed class TuxiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase];

    public override string Name => "突袭";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        !gameEvent.Cancel &&
        engine.State.AlivePlayers.Any(candidate => candidate.Id != owner.Id && candidate.Hand.Count > 0);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var use = await engine.AskYesNoAsync(
            owner,
            "突袭：是否放弃摸牌，改为随机获得至多两名其他角色各一张手牌？",
            cancellationToken);
        if (!use)
        {
            return;
        }

        var alreadyTakenFrom = new HashSet<int>();
        for (var count = 0; count < 2; count++)
        {
            var eligible = engine.State.AlivePlayers
                .Where(candidate =>
                    candidate.Id != owner.Id &&
                    candidate.Hand.Count > 0 &&
                    !alreadyTakenFrom.Contains(candidate.Id))
                .OrderBy(candidate => candidate.Seat)
                .ToArray();
            if (eligible.Length == 0)
            {
                break;
            }

            var options = eligible
                .Select(target => new DecisionOption(
                    $"take:{target.Id}",
                    $"{target.Name}（手牌 {target.Hand.Count} 张）"))
                .Append(new DecisionOption("done", "不再获得更多手牌"))
                .ToArray();
            var choice = await engine.AskChoiceAsync(
                owner,
                "突袭：选择一名其他角色，随机获得其一张手牌",
                options,
                cancellationToken);
            if (choice is null || choice == "done")
            {
                break;
            }

            if (!choice.StartsWith("take:", StringComparison.Ordinal))
            {
                throw new InvalidDecisionException(owner.Id, $"Unexpected 突袭 option '{choice}'.");
            }

            var targetId = int.Parse(choice["take:".Length..]);
            var target = engine.State.Player(targetId);
            if (target.Hand.Count == 0 || alreadyTakenFrom.Contains(targetId))
            {
                continue;
            }

            var index = engine.State.Random.NextInt(target.Hand.Count);
            var cardId = target.Hand[index];
            await engine.ExecuteAsync(
                MoveCardsAction.GiveCards(targetId, owner.Id, [cardId]),
                cancellationToken);
            alreadyTakenFrom.Add(targetId);
            engine.State.Log.Add($"Player {owner.Id} uses [突袭] to take a hand card from player {targetId}.");
        }

        gameEvent.Cancel = true;
    }
}

/// <summary>周瑜·英姿：摸牌阶段你额外摸一张牌。</summary>
public sealed class YingziSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase];

    public override string Name => "英姿";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && !gameEvent.Cancel;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        gameEvent.Amount += 1;
        engine.State.Log.Add($"Player {owner.Id} triggers [英姿] (+1 draw).");
        return Task.CompletedTask;
    }
}

/// <summary>许褚·裸衣：摸牌阶段你可以少摸一张牌，令本回合内你使用【杀】或【决斗】造成的伤害 +1。</summary>
public sealed class LuoyiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase];

    public override string Name => "裸衣";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && !gameEvent.Cancel;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var accepted = await engine.AskYesNoAsync(
            owner,
            "裸衣：是否少摸一张牌，令本回合内你使用【杀】或【决斗】造成的伤害 +1？",
            cancellationToken);
        if (!accepted)
        {
            return;
        }

        gameEvent.Amount = Math.Max(0, gameEvent.Amount - 1);
        owner.Flags.Add("裸衣");
        engine.State.Log.Add($"Player {owner.Id} uses [裸衣] and draws one fewer card this turn.");
    }
}

/// <summary>鲁肃·好施：摸牌阶段可多摸两张牌；若摸牌后手牌数大于 5，将一半手牌交给手牌最少的一名其他角色。</summary>
public sealed class HaoshiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DrawPhase, GameEventType.AfterDrawPhase];

    public override string Name => "好施";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        (gameEvent.Type == GameEventType.DrawPhase
            ? !gameEvent.Cancel
            : owner.Flags.Contains("好施发动"));

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.DrawPhase)
        {
            var accepted = await engine.AskYesNoAsync(
                owner,
                "好施：是否额外摸两张牌？若摸牌后手牌数大于 5，须将一半手牌交给手牌最少的一名其他角色。",
                cancellationToken);
            if (accepted)
            {
                gameEvent.Amount += 2;
                owner.Flags.Add("好施发动");
                engine.State.Log.Add($"Player {owner.Id} triggers [好施] (+2 draw).");
            }

            return;
        }

        owner.Flags.Remove("好施发动");
        await engine.ResolveHaoshiGiftAsync(owner, cancellationToken);
    }
}

/// <summary>神诸葛亮·七星：游戏开始发完起始手牌后，将牌堆顶 7 张牌扣置为“星”并可立即交换手牌；摸牌阶段结束时，你可以用任意张手牌替换等量的“星”。</summary>
public sealed class QixingSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.InitialHandsDealt,
        GameEventType.MatchStart,
        GameEventType.AfterDrawPhase,
    ];

    public override string Name => "七星";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.Type switch
        {
            GameEventType.InitialHandsDealt => owner.Alive,
            GameEventType.MatchStart => owner.Alive && owner.StarCards.Count > 0 && owner.Hand.Count > 0,
            _ => ReferenceEquals(gameEvent.Target, owner) && owner.StarCards.Count > 0 && owner.Hand.Count > 0,
        };

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.Type == GameEventType.InitialHandsDealt)
        {
            engine.ExecuteTakeFromDrawPileSync(
                TakeFromDrawPileAction.ToZone(
                    7,
                    CardZone.StarCards,
                    destinationPlayerId: owner.Id,
                    sourceId: owner.Id,
                    reason: CardMoveReason.SpecialZone,
                    autoRefill: false,
                    throwIfExhausted: false));

            return Task.CompletedTask;
        }

        return engine.TryUseQixingSwapAsync(
            owner,
            cancellationToken,
            isOpening: gameEvent.Type == GameEventType.MatchStart);
    }
}
