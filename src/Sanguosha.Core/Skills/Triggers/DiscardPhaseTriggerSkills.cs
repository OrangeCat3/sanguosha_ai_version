using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>神司马懿·忍戒：锁定技，当你受到伤害或于弃牌阶段内弃置手牌后，你获得等量的“忍”标记。</summary>
public sealed class RenjieSkill : Skill
{
    private static readonly GameEventType[] Events =
    [
        GameEventType.Damaged,
        GameEventType.DiscardPhaseFinished,
    ];

    public override string Name => "忍戒";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && gameEvent.Amount > 0;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        await engine.ExecuteAsync(new ChangeMarkAction(owner.Id, MarkKind.Ren, gameEvent.Amount), cancellationToken);
        engine.State.Log.Add($"Player {owner.Id} gains {gameEvent.Amount} [忍] mark(s) from [忍戒].");
    }
}

/// <summary>张昭&amp;张纮·固政：其他角色的弃牌阶段结束时，你可以将其中一张弃牌交还给该角色，然后获得其余的弃牌。</summary>
public sealed class GuzhengSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DiscardPhaseFinished];

    public override string Name => "固政";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.Target is { } discarder &&
        discarder.Id != owner.Id &&
        gameEvent.CardIds is { Count: > 0 };

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryUseGuzhengForOwnerAsync(owner, gameEvent.Target!, gameEvent.CardIds!, cancellationToken);
}

/// <summary>神周瑜·琴音：弃牌阶段内你弃置至少两张手牌后，你可以令所有角色各回复 1 点或各失去 1 点体力。</summary>
public sealed class QinyinSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DiscardPhaseFinished];

    public override string Name => "琴音";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && gameEvent.Amount >= 2;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryUseQinyinAsync(owner, gameEvent.Amount, cancellationToken);
}

/// <summary>凌统·旋风：当你于弃牌阶段内弃置至少两张手牌后（或失去装备区里的牌后），你可以弃置至多两名其他角色的共计至多两张牌。</summary>
public sealed class XuanfengSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DiscardPhaseFinished];

    public override string Name => "旋风";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && gameEvent.Amount >= 2;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryXuanfengAsync(owner, cancellationToken);
}
