using Sanguosha.Core.Actions;
using Sanguosha.Core.Game;

namespace Sanguosha.Core.Skills.Triggers;

/// <summary>小乔·天香：当你受到伤害时，可弃置一张红桃手牌，将此伤害转移给一名其他角色并令其摸已损失体力值的牌。</summary>
public sealed class TianxiangSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DamageTaking];

    public override string Name => "天香";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        gameEvent.Amount > 0 &&
        owner.Hand.Count > 0;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var transferred = await engine.TryTianxiangAsync(
            owner,
            gameEvent.Source,
            gameEvent.Amount,
            gameEvent.Nature,
            gameEvent.CardId,
            cancellationToken);
        if (transferred)
        {
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>魏延·狂骨：锁定技，当你对距离为 1 的角色造成伤害后，你回复等量体力。</summary>
public sealed class KuangguSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.DamageDealt];

    public override string Name => "狂骨";
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Source, owner) &&
        gameEvent.Target is not null &&
        gameEvent.Target.Id != owner.Id &&
        gameEvent.DistanceAtDamage == 1 &&
        gameEvent.Amount > 0 &&
        engine.State.Winner == GameWinner.None;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        await engine.ExecuteAsync(new RecoverHpAction(owner.Id, gameEvent.Amount, owner.Id), cancellationToken);
        engine.State.Log.Add($"Player {owner.Id} uses [狂骨] and recovers HP after damaging an adjacent player.");
    }
}

/// <summary>庞统·涅槃（限定技）：当你处于濒死状态时，可弃置区域内所有牌，复原武将牌，摸三张牌，体力回复至 3 点。</summary>
public sealed class NiepanSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.Dying];

    public override string Name => "涅槃";
    public override int Priority => 20;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.Hp <= 0 &&
        !owner.Flags.Contains("涅槃已用");

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (await engine.TryNiepanAsync(owner, cancellationToken))
        {
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>周泰·不屈：当你处于濒死状态时，可将牌堆顶一张牌置于武将牌上作为“创”；若点数不重复则体力视为 1。</summary>
public sealed class BuquSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.Dying];

    public override string Name => "不屈";
    public override int Priority => 15;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        ReferenceEquals(gameEvent.Target, owner) &&
        owner.Hp <= 0;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        if (await engine.TryBuquAsync(owner, cancellationToken))
        {
            gameEvent.Cancel = true;
        }
    }
}

/// <summary>吴国太·补益：当一名角色进入濒死状态时，你可展示其一张手牌，若为非基本牌则弃置之并令其回复 1 点体力。</summary>
public sealed class BuyiSkill : Skill
{
    private static readonly GameEventType[] Events = [GameEventType.Dying];

    public override string Name => "补益";
    public override int Priority => 10;
    public override IReadOnlyCollection<GameEventType> TriggerEvents => Events;

    public override bool CanTrigger(GameEngine engine, PlayerState owner, GameEvent gameEvent) =>
        gameEvent.Target is { Alive: true, Hp: <= 0 } dying &&
        dying.Hand.Count > 0;

    public override async Task TriggerAsync(
        GameEngine engine,
        PlayerState owner,
        GameEvent gameEvent,
        CancellationToken cancellationToken)
    {
        var dying = gameEvent.Target!;
        await engine.TryBuyiForOwnerAsync(owner, dying, cancellationToken);
        if (!dying.Alive || dying.Hp > 0)
        {
            gameEvent.Cancel = true;
        }
    }
}
