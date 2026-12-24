using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>曹仁·据守：结束阶段你可以摸三张牌，然后将武将牌翻面。</summary>
public sealed class JushouSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.FinishPhase];

    public override string Name => "据守";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var useJushou = await engine.AskYesNoAsync(
            owner,
            "据守：是否摸三张牌，然后翻面（跳过你的下一个回合）？",
            cancellationToken);
        if (!useJushou)
        {
            return;
        }

        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 3), cancellationToken);
        await engine.ExecuteAsync(new TurnOverAction(owner.Id), cancellationToken);
        engine.State.Log.Add($"Player {owner.Id} uses [据守], draws 3 cards and is flipped face down.");
    }
}

/// <summary>貂蝉·闭月：结束阶段你可以摸一张牌。</summary>
public sealed class BiyueSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.FinishPhase];

    public override string Name => "闭月";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var useBiyue = await engine.AskYesNoAsync(owner, "闭月：是否摸一张牌？", cancellationToken);
        if (!useBiyue)
        {
            return;
        }

        await engine.ExecuteAsync(new DrawCardsAction(owner.Id, 1), cancellationToken);
        engine.State.Log.Add($"Player {owner.Id} uses [闭月] and draws 1 card.");
    }
}

/// <summary>董卓·崩坏：锁定技，结束阶段若你不是体力值最小的角色，你失去 1 点体力。</summary>
public sealed class BenghuaiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.FinishPhase];

    public override string Name => "崩坏";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        engine.State.AlivePlayers.Any(other => other.Id != owner.Id && other.Hp < owner.Hp);

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        engine.State.Log.Add($"Player {owner.Id}'s [崩坏] triggers: they are not at the lowest HP.");
        await engine.ExecuteAsync(new LoseHpAction(owner.Id, 1), cancellationToken);
    }
}

/// <summary>神诸葛亮·狂风：结束阶段可弃一张“星”并选择一名角色，直到你下回合开始，该角色受到火焰伤害 +1。</summary>
public sealed class KuangfengSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.FinishPhase];

    public override string Name => "狂风";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && owner.StarCards.Count > 0;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryUseKuangfengAsync(owner, cancellationToken);
}

/// <summary>神诸葛亮·大雾：结束阶段可弃任意张“星”并选择等量角色，直到你下回合开始，防止其受到的非雷电伤害。</summary>
public sealed class DawuSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.FinishPhase];

    public override string Name => "大雾";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) && owner.StarCards.Count > 0;

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryUseDawuAsync(owner, cancellationToken);
}

/// <summary>徐庶·举荐：结束阶段可弃置一张非基本牌，令一名其他角色摸两张牌、回复 1 点体力或重置武将牌。</summary>
public sealed class JujianSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.FinishPhase];

    public override string Name => "举荐";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner);

    public override Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken) =>
        engine.TryUseJujianAsync(owner, cancellationToken);
}
