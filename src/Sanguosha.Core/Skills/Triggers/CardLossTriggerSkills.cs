using Sanguosha.Core.Actions;
using Sanguosha.Core.Cards;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>曹植·落英：其他角色的梅花牌因弃置或判定置入弃牌堆时，你可获得之（简化为自动获得）。</summary>
public sealed class LuoyingSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.AfterCardsMoved];

    public override string Name => "落英";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.ToZone == CardZone.DiscardPile &&
        gameEvent.MoveReason is CardMoveReason.Discard or CardMoveReason.Judge &&
        gameEvent.CardIds is { Count: > 0 } &&
        (gameEvent.Source is null || gameEvent.Source.Id != owner.Id);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        foreach (var cardId in gameEvent.CardIds!)
        {
            if (engine.State.Card(cardId).Suit != Suit.Club)
            {
                continue;
            }

            if (engine.State.DiscardPile.Remove(cardId))
            {
                owner.Hand.Add(cardId);
                engine.State.Log.Add($"Player {owner.Id} uses [落英] and obtains club card {cardId}.");
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>张春华·伤逝：手牌数小于已损失体力值时，将手牌补至已损失体力值。</summary>
public sealed class ShangshiSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.AfterCardsMoved,
        GameEventType.Damaged,
        GameEventType.AfterLoseHp,
    ];

    public override string Name => "伤逝";
    public override int Priority => 5;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent)
    {
        if (engine.State.Winner != GameWinner.None)
        {
            return false;
        }

        var relevant = gameEvent.Type == GameEventType.AfterCardsMoved
            ? ReferenceEquals(gameEvent.Source, owner) && gameEvent.FromZone == CardZone.Hand
            : ReferenceEquals(gameEvent.Target, owner);
        if (!relevant)
        {
            return false;
        }

        var lostHp = Math.Max(0, owner.MaxHp - owner.Hp);
        return lostHp > owner.Hand.Count;
    }

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var lostHp = Math.Max(0, owner.MaxHp - owner.Hp);
        var need = lostHp - owner.Hand.Count;
        if (need <= 0)
        {
            return;
        }

        var available = engine.State.DrawPile.Count + engine.State.DiscardPile.Count;
        var toDraw = Math.Min(need, available);
        if (toDraw > 0)
        {
            await engine.ExecuteAsync(
                new DrawCardsAction(owner.Id, toDraw, reason: CardMoveReason.Draw),
                cancellationToken);
        }

        engine.State.Log.Add($"Player {owner.Id} uses [伤逝] and draws {need} card(s) up to lost HP ({lostHp}).");
    }
}

/// <summary>陆逊·连营：失去最后一张手牌时摸一张牌（简化：自动发动，不询问）。</summary>
public sealed class LianyingSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.AfterCardsMoved];

    public override string Name => "连营";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.FromZone == CardZone.Hand &&
        owner.Hand.Count == 0 &&
        engine.State.Winner == GameWinner.None;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        engine.State.Log.Add($"Player {owner.Id} uses [连营] and draws 1 card.");
        await engine.ExecuteAsync(
            new DrawCardsAction(owner.Id, 1, reason: CardMoveReason.Draw),
            cancellationToken);
    }
}

/// <summary>孙尚香·枭姬：当你失去装备区里的一张牌时，你摸两张牌。</summary>
public sealed class XiaojiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.AfterCardsMoved];

    public override string Name => "枭姬";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.FromZone == CardZone.Equipment &&
        gameEvent.Amount > 0 &&
        engine.State.Winner == GameWinner.None;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (gameEvent.CardIds is { Count: > 0 } lostIds)
        {
            foreach (var cardId in lostIds)
            {
                if (!owner.Alive || engine.State.Winner != GameWinner.None)
                {
                    break;
                }

                await engine.ExecuteAsync(
                    new DrawCardsAction(owner.Id, 2, reason: CardMoveReason.Draw),
                    cancellationToken);
                engine.State.Log.Add($"Player {owner.Id} uses [枭姬] and draws 2 cards after losing equipment {cardId}.");
            }
        }
        else
        {
            for (var i = 0; i < gameEvent.Amount && owner.Alive && engine.State.Winner == GameWinner.None; i++)
            {
                await engine.ExecuteAsync(
                    new DrawCardsAction(owner.Id, 2, reason: CardMoveReason.Draw),
                    cancellationToken);
                engine.State.Log.Add($"Player {owner.Id} uses [枭姬] and draws 2 cards after losing equipment.");
            }
        }
    }
}
